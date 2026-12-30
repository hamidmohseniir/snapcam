using System.Runtime.InteropServices;

namespace SnapCam.Windows.Services;

/// <summary>
/// Creates the Media Foundation virtual camera ("SnapCam Camera") via
/// MFCreateVirtualCamera so Windows Camera and other MF apps can see it.
/// Session lifetime: the camera exists while SnapCam is running. The media
/// source itself lives in SnapCamMfVirtualCam.dll, loaded by Frame Server.
///
/// Windows 1.0.8 deliberately has no SwDevice fallback. The rolled-back
/// 1.0.7 code called SwDeviceCreate with a shifted/wrong ABI (the real API
/// starts with pszEnumeratorName and pszParentDeviceInstance), a wrong
/// callback signature, wrong DEVPROPERTY layout and a wrong capture GUID;
/// Microsoft also requires Administrator access for SwDeviceCreate. That
/// path could corrupt memory, freeze the UI thread and crash the app a
/// second or two after launch, so it must never run again. On systems
/// without MFCreateVirtualCamera (for example Windows 10) SnapCam reports
/// DirectShow-only honestly instead of pretending Windows Camera works.
/// </summary>
public sealed class MfVirtualCameraHost : IDisposable
{
    public event EventHandler<string>? LogMessage;
    public bool IsStarted { get; private set; }
    public string? LastError { get; private set; }
    public string PathLabel { get; private set; } = "Media Foundation";

    /// <summary>Null until probed; false means MFCreateVirtualCamera is not
    /// available on this Windows installation.</summary>
    public bool? IsApiAvailable { get; private set; }

    /// <summary>Kept for status reporting. Start success alone is not proof
    /// of enumeration, so this is not set true without a real enumeration
    /// check; Windows Camera/OBS/Chrome screenshots remain the evidence.</summary>
    public bool IsDeviceInterfacePresent { get; private set; }

    private readonly object _gate = new();
    private IntPtr _virtualCamera;
    private bool _mfStarted;
    private bool _cameraStarted;
    private bool _disposed;

    // MFVirtualCameraType / Lifetime / Access (mfvirtualcamera.h)
    private const int TypeSoftwareCameraSource = 0;
    private const int LifetimeSession = 0;
    private const int AccessCurrentUser = 0;
    private const int MfEShutdown = unchecked((int)0xC00D3E85);

    // IMFVirtualCamera vtable slots: IUnknown (0-2), IMFAttributes (3-32;
    // IMFAttributes has 30 methods), AddDeviceSourceInfo (33),
    // AddProperty (34), AddRegistryEntry (35), Start (36), Stop (37),
    // Remove (38), GetMediaSource (39), SendCameraProperty (40),
    // CreateSyncEvent (41), CreateSyncSemaphore (42), Shutdown (43).
    // Cleanup uses Stop + Remove, never Shutdown: Microsoft documents that
    // MFCreateVirtualCamera is keyed by its parameters and reopens the
    // existing camera for the same parameters, while objects obtained from
    // a shut-down IMFVirtualCamera return MF_E_SHUTDOWN. Remove is the
    // documented way to unregister that keyed camera before recreating it.
    private const int SlotStart = 36;
    private const int SlotStop = 37;
    private const int SlotRemove = 38;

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

    // Build number alone is NOT a capability check: a Windows 10 machine can
    // report a build above 22000 yet have no MFCreateVirtualCamera export.
    // Probe the actual export in mfsensorgroup.dll instead.
    public static bool HasWin11VirtualCameraApi()
    {
        IntPtr lib = IntPtr.Zero;
        try
        {
            return NativeLibrary.TryLoad("mfsensorgroup.dll", out lib)
                && NativeLibrary.TryGetExport(lib, "MFCreateVirtualCamera", out _);
        }
        catch { return false; }
        finally
        {
            if (lib != IntPtr.Zero) NativeLibrary.Free(lib);
        }
    }

    public void Start(DriverSetupService driverSetup)
    {
        lock (_gate)
        {
            if (_disposed || IsStarted) return;
            StartInternal(driverSetup);
        }
    }

    /// <summary>Recreate the camera after driver repair. The MF platform
    /// reference is intentionally kept across Restart so Restart cannot cycle
    /// MFShutdown/MFStartup underneath the decoder or the next camera.</summary>
    public void Restart(DriverSetupService driverSetup)
    {
        lock (_gate)
        {
            if (_disposed) return;
            CleanupCameraOnly("restart");
            StartInternal(driverSetup);
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            CleanupCameraOnly("dispose");
            if (_mfStarted)
            {
                _mfStarted = false;
                MediaFoundationPlatform.Release();
            }
        }
    }

    private void StartInternal(DriverSetupService driverSetup)
    {
        IsStarted = false;
        IsDeviceInterfacePresent = false;

        if (!driverSetup.IsMfVirtualCamRegistered())
        {
            LastError = "DLL دوربین Media Foundation ثبت نشده یا با نسخه همراه برنامه یکی نیست";
            CrashLog.Write("MfVirtualCamera",
                $"Start skipped: MF DLL registration/freshness check failed. " +
                $"registered={driverSetup.RegisteredMfDllPath() ?? "<none>"} " +
                $"installed={driverSetup.InstalledMfDllPath()} bundled={driverSetup.ResolveMfDllPath()}");
            LogMessage?.Invoke(this,
                "دوربین Windows Camera هنوز ثبت نشده است؛ از صفحه درایورها «تعمیر و ثبت مجدد» را بزنید.");
            return;
        }

        IsApiAvailable = HasWin11VirtualCameraApi();
        CrashLog.Write("MfVirtualCamera",
            $"Start probe: os={Environment.OSVersion.VersionString} " +
            $"process64={Environment.Is64BitProcess} MFCreateVirtualCameraExport={IsApiAvailable}");
        if (IsApiAvailable != true)
        {
            PathLabel = "فقط DirectShow — MFCreateVirtualCamera در این ویندوز موجود نیست";
            LastError = "MFCreateVirtualCamera موجود نیست؛ Windows Camera در این نسخه ویندوز پشتیبانی نمی‌شود";
            LogMessage?.Invoke(this,
                "این ویندوز MFCreateVirtualCamera ندارد؛ دوربین مجازی فقط از مسیر DirectShow در برنامه‌های سازگار دیده می‌شود و Windows Camera پشتیبانی نمی‌شود.");
            return;
        }

        if (!_mfStarted)
        {
            int platformHr = MediaFoundationPlatform.Acquire();
            CrashLog.Write("MfVirtualCamera", $"MFStartup HRESULT=0x{platformHr:X8}");
            if (platformHr < 0)
            {
                LastError = $"MFStartup 0x{platformHr:X8}";
                LogMessage?.Invoke(this, $"راه‌اندازی Media Foundation ناموفق بود: 0x{platformHr:X8}");
                return;
            }
            _mfStarted = true;
        }

        PathLabel = "Windows 11 (MFCreateVirtualCamera)";

        // At most two attempts, and the second only for the exact
        // MF_E_SHUTDOWN stale-keyed-camera recovery: Remove the keyed
        // registration, release the object, recreate with the same
        // parameters and Start once more. Every HRESULT is logged so the
        // real-device result discriminates stale state from a Frame Server
        // source/registration failure instead of guessing at the OS.
        for (int attempt = 1; attempt <= 2; attempt++)
        {
            int hr;
            try
            {
                CrashLog.Write("MfVirtualCamera",
                    $"MFCreateVirtualCamera attempt={attempt} name='SnapCam Camera' sourceId={DriverSetupService.MfVirtualCamClsid}");
                hr = MFCreateVirtualCamera(
                    TypeSoftwareCameraSource, LifetimeSession, AccessCurrentUser,
                    "SnapCam Camera", DriverSetupService.MfVirtualCamClsid,
                    IntPtr.Zero, 0, out _virtualCamera);
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
            {
                IsApiAvailable = false;
                PathLabel = "فقط DirectShow — MFCreateVirtualCamera در این ویندوز موجود نیست";
                LastError = $"MFCreateVirtualCamera unavailable ({ex.GetType().Name})";
                CrashLog.Write("MfVirtualCamera", "MFCreateVirtualCamera unavailable", ex);
                LogMessage?.Invoke(this,
                    "MFCreateVirtualCamera در این ویندوز در دسترس نیست؛ مسیر DirectShow فعال می‌ماند.");
                return;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                CrashLog.Write("MfVirtualCamera", $"MFCreateVirtualCamera attempt={attempt} exception", ex);
                LogMessage?.Invoke(this, $"خطای دوربین مجازی Windows Camera: {ex.Message}");
                CleanupCameraOnly("create-exception");
                return;
            }

            CrashLog.Write("MfVirtualCamera",
                $"MFCreateVirtualCamera attempt={attempt} HRESULT=0x{hr:X8} object={(_virtualCamera != IntPtr.Zero)}");
            if (hr < 0 || _virtualCamera == IntPtr.Zero)
            {
                LastError = $"MFCreateVirtualCamera 0x{hr:X8}";
                CleanupCameraOnly("create-failed");
                LogMessage?.Invoke(this,
                    $"ساخت دوربین مجازی Windows Camera ناموفق بود: MFCreateVirtualCamera 0x{hr:X8}؛ مسیر DirectShow فعال می‌ماند.");
                return;
            }

            try
            {
                var start = GetVtableMethod<VirtualCameraStartDelegate>(_virtualCamera, SlotStart);
                hr = start(_virtualCamera, IntPtr.Zero);
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                CrashLog.Write("MfVirtualCamera", $"IMFVirtualCamera::Start attempt={attempt} exception", ex);
                LogMessage?.Invoke(this, $"خطای فعال‌سازی دوربین مجازی Windows Camera: {ex.Message}");
                CleanupCameraOnly("start-exception");
                return;
            }

            CrashLog.Write("MfVirtualCamera",
                $"IMFVirtualCamera::Start attempt={attempt} HRESULT=0x{hr:X8}");
            if (hr >= 0)
            {
                _cameraStarted = true;
                IsStarted = true;
                // Enumeration is verified on the real device (Windows
                // Camera/OBS/Chrome), not inferred from Start alone.
                IsDeviceInterfacePresent = false;
                LastError = null;
                LogMessage?.Invoke(this,
                    "دوربین مجازی SnapCam Camera از مسیر Media Foundation شروع شد؛ دیده‌شدن آن باید در Windows Camera بررسی شود.");
                return;
            }

            LastError = $"IMFVirtualCamera::Start 0x{hr:X8}";
            bool recoverFromShutdown = hr == MfEShutdown && attempt == 1;
            CleanupCameraOnly(recoverFromShutdown ? "mf-e-shutdown-recovery" : "start-failed");
            if (recoverFromShutdown)
            {
                CrashLog.Write("MfVirtualCamera",
                    "MF_E_SHUTDOWN on first Start; removed keyed camera and retrying create/start once");
                continue;
            }

            LogMessage?.Invoke(this,
                $"فعال‌سازی دوربین مجازی Windows Camera ناموفق بود: IMFVirtualCamera::Start 0x{hr:X8}؛ مسیر DirectShow فعال می‌ماند.");
            return;
        }
    }

    private static T GetVtableMethod<T>(IntPtr comObject, int slot) where T : Delegate
    {
        IntPtr vtable = Marshal.ReadIntPtr(comObject);
        IntPtr method = Marshal.ReadIntPtr(vtable, slot * IntPtr.Size);
        return Marshal.GetDelegateForFunctionPointer<T>(method);
    }

    private void CleanupCameraOnly(string reason)
    {
        IntPtr camera = _virtualCamera;
        bool wasStarted = _cameraStarted;
        _virtualCamera = IntPtr.Zero;
        _cameraStarted = false;
        IsStarted = false;
        IsDeviceInterfacePresent = false;
        if (camera == IntPtr.Zero) return;

        if (wasStarted)
        {
            try
            {
                int hr = GetVtableMethod<VirtualCameraNoArgDelegate>(camera, SlotStop)(camera);
                CrashLog.Write("MfVirtualCamera", $"IMFVirtualCamera::Stop reason={reason} HRESULT=0x{hr:X8}");
            }
            catch (Exception ex) { CrashLog.Write("MfVirtualCamera", $"Stop failed reason={reason}", ex); }
        }

        try
        {
            int hr = GetVtableMethod<VirtualCameraNoArgDelegate>(camera, SlotRemove)(camera);
            CrashLog.Write("MfVirtualCamera", $"IMFVirtualCamera::Remove reason={reason} HRESULT=0x{hr:X8}");
        }
        catch (Exception ex) { CrashLog.Write("MfVirtualCamera", $"Remove failed reason={reason}", ex); }

        try { Marshal.Release(camera); }
        catch (Exception ex) { CrashLog.Write("MfVirtualCamera", $"Release failed reason={reason}", ex); }
    }
}
