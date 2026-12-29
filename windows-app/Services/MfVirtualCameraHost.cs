using System.Runtime.InteropServices;

namespace SnapCam.Windows.Services;

/// <summary>
/// Creates the Windows 11 Media Foundation virtual camera ("SnapCam Camera")
/// via MFCreateVirtualCamera so Windows Camera and other MF apps see it.
/// Session lifetime: the camera exists while SnapCam is running. The media
/// source itself lives in SnapCamMfVirtualCam.dll, loaded by Frame Server.
/// </summary>
public sealed class MfVirtualCameraHost : IDisposable
{
    public event EventHandler<string>? LogMessage;
    private volatile bool _isStarted;
    public bool IsStarted { get => _isStarted; private set => _isStarted = value; }
    public string? LastError { get; private set; }

    private IntPtr _virtualCamera;
    private IntPtr _swDevice;
    // Buffers + context handle handed to SwDeviceCreate stay rooted for the
    // whole device lifetime and are freed only after SwDeviceClose in
    // Cleanup. Freeing them in a finally right after the create call (the
    // v1.0.3 crash build) left native code / a late callback touching freed
    // memory -> AccessViolation that no managed catch can contain.
    private readonly List<IntPtr> _swBuffers = new();
    private GCHandle _swContextHandle;
    private readonly ManualResetEventSlim _swCreated = new(false);
    private volatile int _swCreateResult;
    private readonly object _gate = new();
    public string PathLabel { get; private set; } = "Media Foundation";
    private volatile bool _isDeviceInterfacePresent;
    public bool IsDeviceInterfacePresent { get => _isDeviceInterfacePresent; private set => _isDeviceInterfacePresent = value; }
    private bool _mfStarted;
    private bool _cameraStarted;
    private bool _disposed;

    // MFVirtualCameraType / Lifetime / Access (mfvirtualcamera.h)
    private const int TypeSoftwareCameraSource = 0;
    private const int LifetimeSession = 0;
    private const int AccessCurrentUser = 0;

    // IMFVirtualCamera vtable slots: IUnknown (0-2), IMFAttributes (3-32;
    // IMFAttributes has 30 methods), AddDeviceSourceInfo (33),
    // AddProperty (34), AddRegistryEntry (35), Start (36), Stop (37),
    // Remove (38), GetMediaSource (39), SendCameraProperty (40),
    // CreateSyncEvent (41), CreateSyncSemaphore (42), Shutdown (43).
    // NOTE: v1.0.2 used 35/36/42 (off by one), which called
    // AddRegistryEntry/Start/CreateSyncSemaphore with wrong signatures
    // and crashed the process with AccessViolationException on startup.
    private const int SlotStart = 36;
    private const int SlotStop = 37;
    private const int SlotShutdown = 43;

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int VirtualCameraStartDelegate(IntPtr self, IntPtr callback);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int VirtualCameraNoArgDelegate(IntPtr self);

    [DllImport("mfsensorgroup.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int MFCreateVirtualCamera(
        int type, int lifetime, int access,
        string friendlyName, string sourceId,
        IntPtr categories, uint categoryCount,
        out IntPtr virtualCamera);


    // Build number alone is NOT a capability check: Windows 10 build
    // 26300 is > 22000 yet has no MFCreateVirtualCamera (Win11 API in
    // mfsensorgroup.dll; QA verified export missing). Probe the export.
    public static bool HasWin11VirtualCameraApi()
    {
        try
        {
            return NativeLibrary.TryLoad("mfsensorgroup.dll", out IntPtr lib)
                && NativeLibrary.TryGetExport(lib, "MFCreateVirtualCamera", out _);
        }
        catch { return false; }
    }
    public static bool IsSupported => OperatingSystem.IsWindows();

    public void Start(DriverSetupService driverSetup)
    {
      lock (_gate) { StartLocked(driverSetup); }
    }

    private void StartLocked(DriverSetupService driverSetup)
    {
        if (_disposed || IsStarted) return;
        if (!driverSetup.IsMfVirtualCamRegistered())
        {
            LastError = "DLL دوربین Media Foundation ثبت نشده است";
            LogMessage?.Invoke(this,
                "دوربین Windows Camera هنوز ثبت نشده است؛ از صفحه درایورها «تعمیر و ثبت مجدد» را بزنید.");
            return;
        }
        try
        {
            int hr = MediaFoundationPlatform.Acquire();
            if (hr < 0)
            {
                LastError = $"MFStartup 0x{hr:X8}";
                CrashLog.Write("MfVirtualCamera", $"MFStartup failed HRESULT=0x{hr:X8}");
                LogMessage?.Invoke(this, $"راه‌اندازی Media Foundation ناموفق بود: 0x{hr:X8}");
                return;
            }
            _mfStarted = true;

            if (!HasWin11VirtualCameraApi())
            {
                CrashLog.Write("MfVirtualCamera",
                    "MFCreateVirtualCamera export missing; using SwDevice path");
                StartSwDevice();
                return;
            }

            // The export existing is NOT proof the path works: on Hamid's
            // Windows 11 Pro 26H2 build 26300 the object is created but
            // IMFVirtualCamera::Start fails 0xC00D3E85 (MF_E_SHUTDOWN)
            // because the MSVCam driver infrastructure is absent. Any
            // Create/Start failure therefore tears the IMFVirtualCamera
            // object down completely and falls back to the SwDevice path
            // in this same Start call, so a device interface is created
            // either way and Windows Camera can enumerate the camera.
            PathLabel = "Windows 11 (MFCreateVirtualCamera)";
            try
            {
                CrashLog.Write("MfVirtualCamera", "Calling MFCreateVirtualCamera");
                hr = MFCreateVirtualCamera(
                    TypeSoftwareCameraSource, LifetimeSession, AccessCurrentUser,
                    "SnapCam Camera", DriverSetupService.MfVirtualCamClsid,
                    IntPtr.Zero, 0, out _virtualCamera);
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
            {
                CrashLog.Write("MfVirtualCamera",
                    "MFCreateVirtualCamera unavailable; falling back to SwDevice", ex);
                FallbackToSwDevice($"MFCreateVirtualCamera unavailable ({ex.GetType().Name})");
                return;
            }
            if (hr < 0 || _virtualCamera == IntPtr.Zero)
            {
                CrashLog.Write("MfVirtualCamera",
                    $"MFCreateVirtualCamera failed HRESULT=0x{hr:X8}; falling back to SwDevice");
                FallbackToSwDevice($"MFCreateVirtualCamera 0x{hr:X8}");
                return;
            }

            var start = GetVtableMethod<VirtualCameraStartDelegate>(_virtualCamera, SlotStart);
            CrashLog.Write("MfVirtualCamera", "Calling IMFVirtualCamera::Start");
            hr = start(_virtualCamera, IntPtr.Zero);
            CrashLog.Write("MfVirtualCamera", $"IMFVirtualCamera::Start returned HRESULT=0x{hr:X8}");
            if (hr < 0)
            {
                CrashLog.Write("MfVirtualCamera",
                    $"IMFVirtualCamera::Start failed HRESULT=0x{hr:X8}; falling back to SwDevice");
                FallbackToSwDevice($"IMFVirtualCamera::Start 0x{hr:X8}");
                return;
            }

            _cameraStarted = true;
            IsStarted = true;
            IsDeviceInterfacePresent = true;
            LastError = null;
            CrashLog.Write("MfVirtualCamera", "Active via MFCreateVirtualCamera (Windows 11 path)");
            LogMessage?.Invoke(this,
                "دوربین مجازی SnapCam Camera برای Windows Camera و برنامه‌های Media Foundation فعال شد.");
        }
        catch (DllNotFoundException ex)
        {
            CrashLog.Write("MfVirtualCamera", "mfsensorgroup.dll not found; falling back to SwDevice", ex);
            FallbackToSwDevice("mfsensorgroup.dll یافت نشد");
        }
        catch (Exception ex)
        {
            CrashLog.Write("MfVirtualCamera", "Start failed; DirectShow-only fallback", ex);
            LastError = ex.Message;
            LogMessage?.Invoke(this, $"خطای دوربین مجازی Windows Camera: {ex.Message}");
            Cleanup();
        }
    }

    private static T GetVtableMethod<T>(IntPtr comObject, int slot) where T : Delegate
    {
        IntPtr vtable = Marshal.ReadIntPtr(comObject);
        IntPtr method = Marshal.ReadIntPtr(vtable, slot * IntPtr.Size);
        return Marshal.GetDelegateForFunctionPointer<T>(method);
    }

    /// <summary>Win11 path failed: tear the IMFVirtualCamera object down
    /// completely (Stop only if Start had succeeded, then Shutdown +
    /// Release) and immediately create the camera via SwDevice in the
    /// same Start call. The MF platform reference is kept: SwDevice
    /// fallback must not run after MFShutdown.</summary>
    private void FallbackToSwDevice(string win11Failure)
    {
        CleanupCameraOnly();
        LogMessage?.Invoke(this,
            $"مسیر دوربین مجازی Windows 11 ناموفق بود ({win11Failure})؛ فعال‌سازی از مسیر دستگاه نرم‌افزاری ادامه دارد.");
        StartSwDevice();
        if (!IsStarted && LastError is not null)
            LastError = $"{win11Failure}؛ SwDevice: {LastError}";
    }

    private void CleanupCameraOnly()
    {
        IntPtr camera = _virtualCamera;
        bool wasStarted = _cameraStarted;
        _virtualCamera = IntPtr.Zero;
        _cameraStarted = false;
        IsStarted = false;
        IsDeviceInterfacePresent = false;
        if (camera == IntPtr.Zero) return;
        if (wasStarted)
            try { GetVtableMethod<VirtualCameraNoArgDelegate>(camera, SlotStop)(camera); }
            catch (Exception ex) { CrashLog.Write("MfVirtualCamera", "Stop failed", ex); }
        try { GetVtableMethod<VirtualCameraNoArgDelegate>(camera, SlotShutdown)(camera); }
        catch (Exception ex) { CrashLog.Write("MfVirtualCamera", "Shutdown failed", ex); }
        try { Marshal.Release(camera); }
        catch (Exception ex) { CrashLog.Write("MfVirtualCamera", "Release failed", ex); }
    }

    private void Cleanup()
    {
        // Idempotent and null-safe: take ownership of the pointer first so a
        // second call (Dispose after a failed Start) is a no-op and the COM
        // object can never be released twice.
        if (_swDevice != IntPtr.Zero)
        {
            CrashLog.Write("MfVirtualCamera", "Calling SwDeviceClose");
            try { SwDeviceClose(_swDevice); } catch (Exception ex) { CrashLog.Write("MfVirtualCamera", "SwDeviceClose failed", ex); }
            _swDevice = IntPtr.Zero;
            CrashLog.Write("MfVirtualCamera", "SwDeviceClose returned");
        }
        foreach (IntPtr b in _swBuffers) Marshal.FreeHGlobal(b);
        _swBuffers.Clear();
        if (_swContextHandle.IsAllocated) _swContextHandle.Free();
        CleanupCameraOnly();
        if (_mfStarted)
        {
            _mfStarted = false;
            MediaFoundationPlatform.Release();
        }
    }

    /// <summary>Full teardown + fresh camera object, e.g. after driver
    /// repair, so no app restart is needed and a shutdown object is
    /// never Started again.</summary>
    public void Restart(DriverSetupService driverSetup)
    {
        lock (_gate)
        {
            if (_disposed) return;
            Cleanup();
            StartLocked(driverSetup);
        }
    }


    // ---- SwDevice path (Windows 10, and fallback when the Win11
    // MFCreateVirtualCamera path fails Create/Start, e.g. MSVCam absent) ----
    // Pattern follows smourier/VCamSample: SwDeviceCreate a software
    // device exposing the video-capture device interface so Camera
    // Frame Server enumerates it and loads our IMFActivate CLSID
    // (CustomCaptureSourceClsid) in its own process.
    // GUIDs: KSCATEGORY_VIDEO_CAMERA {E5323777-F976-4F5B-9B55-B94699C46E44},
    // KSCATEGORY_CAPTURE / MF capture interface class
    // {65E8773D-8F56-4617-9374-6A4C9C9E1F0E}. DEVPKEY_Device_FriendlyName
    // fmtid {A45C254E-DF1C-4EFD-8020-67D146A850E0} pid 14 (devpkey.h).
    // UNCERTAINTY: exact DEVPROPKEY for CustomCaptureSourceClsid on the
    // interface is not in public headers; we pass it as a string device
    // property AND the repair flow writes it under DeviceClasses
    // Device Parameters, which is where Frame Server reads it for
    // software capture devices. Needs on-device verification.
    private const uint SwCapabilitiesRemovable = 0x1;
    private const uint SwCapabilitiesSilentInstall = 0x2;
    private const uint DevPropTypeString = 0x12;

    // swdevice.h: VOID WINAPI callback(HSWDEVICE, HRESULT, PVOID,
    // PCWSTR pszDeviceInstanceId) -- FOUR arguments. The crash build
    // declared three.
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate void SwDeviceCreateCallback(
        IntPtr device, int createResult, IntPtr context, IntPtr deviceInstanceId);

    // Static delegate: rooted for the process lifetime, never GC'd while
    // native code may still invoke it. Instance state travels via the
    // GCHandle context, freed only after SwDeviceClose.
    private static readonly SwDeviceCreateCallback s_swCallback = OnSwDeviceCreated;

    private static void OnSwDeviceCreated(IntPtr device, int createResult, IntPtr context, IntPtr deviceInstanceId)
    {
        CrashLog.Write("MfVirtualCamera", $"SwDeviceCreate callback HRESULT=0x{createResult:X8}");
        if (context == IntPtr.Zero) return;
        if (GCHandle.FromIntPtr(context).Target is MfVirtualCameraHost host)
        {
            host._swCreateResult = createResult;
            host._swCreated.Set();
        }
    }

    // swdevice.h SwDeviceCreate has NINE parameters:
    //   (pCreateInfo, pszParentDeviceInstance, cPropertyCount, pProperties,
    //    cInterfaceCount, pInterfaces, pCallback, pContext, phSwDevice)
    // ROOT CAUSE of the 2026-12-29 crash build: the P/Invoke declared only
    // eight, omitting pszParentDeviceInstance and swapping count/array
    // order, so native code read the DEVPROPERTY pointer as a parent
    // instance-id string, the interface array as properties, the callback
    // thunk as interfaces, and the out-pointer from garbage stack ->
    // AccessViolation ~1-2s after launch, UI frozen first because Start
    // also ran on the UI thread.
    [DllImport("cfgmgr32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int SwDeviceCreate(
        IntPtr createInfo, IntPtr parentDeviceInstance,
        uint propertyCount, IntPtr properties,
        uint interfaceCount, IntPtr interfaces,
        SwDeviceCreateCallback callback, IntPtr context, out IntPtr device);

    [DllImport("cfgmgr32.dll", ExactSpelling = true)]
    private static extern void SwDeviceClose(IntPtr device);

    private void StartSwDevice()
    {
        PathLabel = "مسیر دستگاه نرم‌افزاری (SwDevice / Frame Server)";
        IntPtr Alloc(int bytes) { IntPtr p = Marshal.AllocHGlobal(bytes); _swBuffers.Add(p); return p; }
        IntPtr AllocString(string v) { IntPtr p = Marshal.StringToHGlobalUni(v); _swBuffers.Add(p); return p; }
        try
        {
            // SW_DEVICE_CREATE_INFO: ULONG cbSize; PCWSTR pszInstanceId;
            // PCWSTR pszzHardwareIds; PCWSTR pszzCompatibleIds; GUID* pContainerId;
            // ULONG CapabilityFlags; PCWSTR pszDeviceDescription;
            // PCWSTR pszDeviceLocation; SECURITY_DESCRIPTOR* pSecurityDescriptor;
            int ptr = IntPtr.Size;
            int infoSize = 4 + ptr * 7 + 4 + ptr; // padded below via offsets
            IntPtr info = Alloc(128);
            for (int i = 0; i < 128; i++) Marshal.WriteByte(info, i, 0);
            Marshal.WriteInt32(info, 0, 8 + ptr * 8); // cbSize (x64: 72)
            Marshal.WriteIntPtr(info, 8, AllocString("SnapCamCamera"));
            Marshal.WriteIntPtr(info, 8 + ptr, AllocString("ROOT\\MEDIA\\SnapCamCamera\0\0"));
            Marshal.WriteIntPtr(info, 8 + ptr * 2, AllocString("ROOT\\MEDIA\\SnapCamCamera\0\0"));
            Marshal.WriteIntPtr(info, 8 + ptr * 3, IntPtr.Zero); // container id
            Marshal.WriteInt32(info, 8 + ptr * 4, (int)(SwCapabilitiesRemovable | SwCapabilitiesSilentInstall));
            Marshal.WriteIntPtr(info, 16 + ptr * 4, AllocString("SnapCam Camera"));
            Marshal.WriteIntPtr(info, 16 + ptr * 5, AllocString("SnapCam Virtual Camera"));

            // DEVPROPERTY: DEVPROPKEY{fmtid,pid} DEVPROPTYPE ULONG BufferSize PVOID Buffer
            IntPtr MakeProperty(string fmtid, uint pid, string value)
            {
                int size = 16 + 4 + 4 + 4 + ptr + 8;
                IntPtr prop = Alloc(size);
                for (int i = 0; i < size; i++) Marshal.WriteByte(prop, i, 0);
                byte[] g = Guid.Parse(fmtid).ToByteArray();
                Marshal.Copy(g, 0, prop, 16);
                Marshal.WriteInt32(prop, 16, (int)pid);
                Marshal.WriteInt32(prop, 20, (int)DevPropTypeString);
                Marshal.WriteInt32(prop, 24, (value.Length + 1) * 2);
                Marshal.WriteIntPtr(prop, 32, AllocString(value));
                return prop;
            }
            IntPtr friendly = MakeProperty("{A45C254E-DF1C-4EFD-8020-67D146A850E0}", 14, "SnapCam Camera");

            // SW_DEVICE_INTERFACE_INFO: PCWSTR pszDeviceInterface;
            // DEVPROPERTY* pProperties; ULONG PropertyCount;
            IntPtr MakeInterface(string guid, IntPtr props, uint count)
            {
                IntPtr iface = Alloc(ptr * 3);
                Marshal.WriteIntPtr(iface, 0, AllocString(guid));
                Marshal.WriteIntPtr(iface, ptr, props);
                Marshal.WriteInt32(iface, ptr * 2, (int)count);
                return iface;
            }
            IntPtr ifaces = Alloc(ptr * 3 * 2);
            IntPtr i1 = MakeInterface("{65E8773D-8F56-4617-9374-6A4C9C9E1F0E}", friendly, 1);
            IntPtr i2 = MakeInterface("{E5323777-F976-4F5B-9B55-B94699C46E44}", friendly, 1);
            for (int i = 0; i < ptr * 3; i++)
            {
                Marshal.WriteByte(ifaces, i, Marshal.ReadByte(i1, i));
                Marshal.WriteByte(ifaces, ptr * 3 + i, Marshal.ReadByte(i2, i));
            }

            _swCreated.Reset();
            _swCreateResult = unchecked((int)0x80004005); // E_FAIL until callback reports
            if (_swContextHandle.IsAllocated) _swContextHandle.Free();
            _swContextHandle = GCHandle.Alloc(this);
            CrashLog.Write("MfVirtualCamera", "Calling SwDeviceCreate");
            int hr = SwDeviceCreate(info, IntPtr.Zero, 1, friendly, 2, ifaces,
                s_swCallback, GCHandle.ToIntPtr(_swContextHandle), out _swDevice);
            CrashLog.Write("MfVirtualCamera", $"SwDeviceCreate returned HRESULT=0x{hr:X8}");
            if (hr < 0 || _swDevice == IntPtr.Zero)
            {
                LastError = $"SwDeviceCreate 0x{hr:X8}";
                CrashLog.Write("MfVirtualCamera", $"SwDeviceCreate failed HRESULT=0x{hr:X8}");
                LogMessage?.Invoke(this, $"ساخت دستگاه دوربین مجازی ناموفق بود: SwDeviceCreate 0x{hr:X8}");
                Cleanup();
                return;
            }
            bool callbackArrived = _swCreated.Wait(TimeSpan.FromSeconds(10));
            if (!callbackArrived)
            {
                // Native creation may still complete and invoke the callback
                // later. Do NOT close/free anything here: buffers, context
                // handle and device handle stay rooted until Cleanup/Dispose,
                // so a late callback can never touch freed memory. Degrade
                // to DirectShow-only; the app stays alive.
                LastError = "SwDeviceCreate callback timeout";
                CrashLog.Write("MfVirtualCamera",
                    "SwDeviceCreate callback timeout after 10s; keeping buffers rooted, DirectShow-only");
                LogMessage?.Invoke(this, "فعال‌سازی دستگاه دوربین مجازی پاسخ نداد؛ مسیر DirectShow فعال است.");
                return;
            }
            if (_swCreateResult < 0)
            {
                LastError = $"SwDeviceCreate callback 0x{_swCreateResult:X8}";
                CrashLog.Write("MfVirtualCamera", $"SwDeviceCreate callback failed HRESULT=0x{_swCreateResult:X8}");
                LogMessage?.Invoke(this, $"فعال‌سازی دستگاه دوربین مجازی ناموفق بود: 0x{_swCreateResult:X8}");
                Cleanup();
                return;
            }
            _cameraStarted = true;
            IsStarted = true;
            IsDeviceInterfacePresent = true;
            LastError = null;
            CrashLog.Write("MfVirtualCamera", "Active via SwDevice path (device interface created)");
            LogMessage?.Invoke(this,
                "دوربین مجازی SnapCam Camera فعال شد — مسیر دستگاه نرم‌افزاری (SwDevice) برای Windows Camera.");
        }
        catch (Exception ex)
        {
            CrashLog.Write("MfVirtualCamera", "SwDeviceCreate exception", ex);
            LastError = $"SwDeviceCreate: {ex.Message}";
            LogMessage?.Invoke(this, $"خطای دوربین مجازی: {ex.Message}");
            Cleanup();
        }
        // No finally-free: _swBuffers are freed in Cleanup after
        // SwDeviceClose, never while native code may reference them.
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            Cleanup();
        }
    }
}
