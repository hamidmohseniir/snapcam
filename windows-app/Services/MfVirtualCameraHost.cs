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
    private const int SlotRemove = 38;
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
            if (!NativeLibrary.TryLoad("mfsensorgroup.dll", out IntPtr lib)) return false;
            try { return NativeLibrary.TryGetExport(lib, "MFCreateVirtualCamera", out _); }
            finally { NativeLibrary.Free(lib); }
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
            int hr = _mfStarted ? 0 : MediaFoundationPlatform.Acquire();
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
                // No supported fallback exists here: SwDeviceCreate needs
                // Administrator and a signed stub-driver package for the
                // Frame Server custom-source contract, so an unelevated
                // SwDevice attempt only ever failed with E_ACCESSDENIED
                // and hid the real state. Report honestly; DirectShow
                // (OBS/Chrome) keeps working.
                LastError = "MFCreateVirtualCamera در این ویندوز در دسترس نیست";
                CrashLog.Write("MfVirtualCamera", "MFCreateVirtualCamera export missing");
                LogMessage?.Invoke(this,
                    "دوربین Windows Camera روی این نسخه ویندوز پشتیبانی نمی‌شود؛ مسیر DirectShow فعال است.");
                return;
            }

            // MFCreateVirtualCamera is the documented path (Win11 22000+,
            // CurrentUser needs no admin, nullptr categories registers
            // KSCATEGORY_VIDEO_CAMERA/VIDEO/CAPTURE). MF_E_SHUTDOWN from
            // Start means the keyed camera object was previously shut
            // down -- our own earlier builds called Shutdown() in cleanup,
            // which poisons the keyed registration. Recovery below
            // Removes the stale registration and recreates once.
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
                    "MFCreateVirtualCamera unavailable", ex);
                LastError = $"MFCreateVirtualCamera unavailable ({ex.GetType().Name})";
                return;
            }
            if (hr < 0 || _virtualCamera == IntPtr.Zero)
            {
                CrashLog.Write("MfVirtualCamera",
                    $"MFCreateVirtualCamera failed HRESULT=0x{hr:X8}");
                LastError = $"MFCreateVirtualCamera 0x{hr:X8}"; CleanupCameraOnly();
                return;
            }

            var start = GetVtableMethod<VirtualCameraStartDelegate>(_virtualCamera, SlotStart);
            CrashLog.Write("MfVirtualCamera", "Calling IMFVirtualCamera::Start");
            hr = start(_virtualCamera, IntPtr.Zero);
            CrashLog.Write("MfVirtualCamera", $"IMFVirtualCamera::Start returned HRESULT=0x{hr:X8}");
            if (hr == unchecked((int)0xC00D3E85)) // MF_E_SHUTDOWN
            {
                // MFCreateVirtualCamera is keyed by its parameters: same
                // params re-open the existing camera (Microsoft Learn).
                // A camera left in shutdown state by a previous session
                // returns MF_E_SHUTDOWN from Start forever. Principled
                // recovery: Remove the stale registration, release, create
                // fresh and Start once more.
                CrashLog.Write("MfVirtualCamera",
                    "Start MF_E_SHUTDOWN; removing stale keyed camera and recreating once");
                CleanupCameraOnly(); // Stop(if started) -> Remove -> Release
                hr = MFCreateVirtualCamera(
                    TypeSoftwareCameraSource, LifetimeSession, AccessCurrentUser,
                    "SnapCam Camera", DriverSetupService.MfVirtualCamClsid,
                    IntPtr.Zero, 0, out _virtualCamera);
                CrashLog.Write("MfVirtualCamera",
                    $"MFCreateVirtualCamera (recreate) HRESULT=0x{hr:X8}");
                if (hr >= 0 && _virtualCamera != IntPtr.Zero)
                {
                    start = GetVtableMethod<VirtualCameraStartDelegate>(_virtualCamera, SlotStart);
                    hr = start(_virtualCamera, IntPtr.Zero);
                    CrashLog.Write("MfVirtualCamera",
                        $"IMFVirtualCamera::Start (recreate) HRESULT=0x{hr:X8}");
                }
            }
            if (hr < 0)
            {
                CrashLog.Write("MfVirtualCamera",
                    $"IMFVirtualCamera::Start failed HRESULT=0x{hr:X8}");
                LastError = $"IMFVirtualCamera::Start 0x{hr:X8}";
                LogMessage?.Invoke(this,
                    $"فعال‌سازی دوربین Windows Camera ناموفق بود: 0x{hr:X8}؛ مسیر DirectShow فعال است.");
                CleanupCameraOnly();
                return;
            }

            _cameraStarted = true;
            IsStarted = true;
            // Start() success is not enumeration proof; only a real
            // device-interface check may set this. UI must not claim
            // Windows Camera visibility from the HRESULT alone.
            IsDeviceInterfacePresent = false;
            LastError = null;
            CrashLog.Write("MfVirtualCamera", "Active via MFCreateVirtualCamera (Windows 11 path)");
            LogMessage?.Invoke(this,
                "دوربین مجازی SnapCam Camera برای Windows Camera و برنامه‌های Media Foundation فعال شد.");
        }
        catch (DllNotFoundException ex)
        {
            CrashLog.Write("MfVirtualCamera", "mfsensorgroup.dll not found", ex);
            LastError = "mfsensorgroup.dll یافت نشد";
            CleanupCameraOnly();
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
        // Remove, never Shutdown: Shutdown on the keyed camera poisons
        // the registration and makes the next Start return
        // MF_E_SHUTDOWN (VCamSample cleanup is Remove-only for the
        // same reason -- double Shutdown breaks media-source teardown).
        try
        {
            int hrRemove = GetVtableMethod<VirtualCameraNoArgDelegate>(camera, SlotRemove)(camera);
            CrashLog.Write("MfVirtualCamera", $"IMFVirtualCamera::Remove HRESULT=0x{hrRemove:X8}");
        }
        catch (Exception ex) { CrashLog.Write("MfVirtualCamera", "Remove failed", ex); }
        try { Marshal.Release(camera); }
        catch (Exception ex) { CrashLog.Write("MfVirtualCamera", "Release failed", ex); }
    }

    private void Cleanup()
    {
        // Idempotent and null-safe: take ownership of the pointer first so a
        // second call (Dispose after a failed Start) is a no-op and the COM
        // object can never be released twice.
        CleanupCameraOnly();
        // The MF platform reference is held for the app lifetime:
        // MFShutdown/MFStartup cycling on every Restart is what left
        // keyed camera objects in shutdown state. Release only on
        // Dispose via Cleanup(final: true) path below.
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


    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            Cleanup();
            if (_mfStarted)
            {
                _mfStarted = false;
                MediaFoundationPlatform.Release();
            }
        }
    }
}
