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
    public bool IsStarted { get; private set; }
    public string? LastError { get; private set; }

    private IntPtr _virtualCamera;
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


    public static bool IsSupported =>
        OperatingSystem.IsWindows() && Environment.OSVersion.Version.Build >= 22000;

    public void Start(DriverSetupService driverSetup)
    {
        if (_disposed || IsStarted) return;
        if (!IsSupported)
        {
            LastError = "Windows 11 لازم است";
            LogMessage?.Invoke(this, "دوربین Media Foundation فقط روی Windows 11 فعال می‌شود؛ مسیر DirectShow فعال است.");
            return;
        }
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
                LogMessage?.Invoke(this, $"راه‌اندازی Media Foundation ناموفق بود: 0x{hr:X8}");
                return;
            }
            _mfStarted = true;

            hr = MFCreateVirtualCamera(
                TypeSoftwareCameraSource, LifetimeSession, AccessCurrentUser,
                "SnapCam Camera", DriverSetupService.MfVirtualCamClsid,
                IntPtr.Zero, 0, out _virtualCamera);
            if (hr < 0 || _virtualCamera == IntPtr.Zero)
            {
                LastError = $"MFCreateVirtualCamera 0x{hr:X8}";
                LogMessage?.Invoke(this, $"ساخت دوربین مجازی Windows Camera ناموفق بود: 0x{hr:X8}");
                Cleanup();
                return;
            }

            var start = GetVtableMethod<VirtualCameraStartDelegate>(_virtualCamera, SlotStart);
            hr = start(_virtualCamera, IntPtr.Zero);
            if (hr < 0)
            {
                LastError = $"IMFVirtualCamera::Start 0x{hr:X8}";
                LogMessage?.Invoke(this, hr == unchecked((int)0xC00D3E85)
                    ? $"شروع دوربین مجازی Windows Camera ناموفق بود: IMFVirtualCamera::Start 0x{hr:X8} (MF_E_SHUTDOWN)؛ ثبت DLL سالم است و تعمیر لازم نیست. معمولاً نمونه دیگری از SnapCam در حال اجراست یا session قبلی دوربین هنوز آزاد نشده؛ نمونه‌های دیگر را ببندید و SnapCam را یک‌بار کامل ببندید و باز کنید."
                    : $"شروع دوربین مجازی Windows Camera ناموفق بود: IMFVirtualCamera::Start 0x{hr:X8}.");
                Cleanup();
                return;
            }

            _cameraStarted = true;
            IsStarted = true;
            LastError = null;
            LogMessage?.Invoke(this,
                "دوربین مجازی SnapCam Camera برای Windows Camera و برنامه‌های Media Foundation فعال شد.");
        }
        catch (DllNotFoundException ex)
        {
            CrashLog.Write("MfVirtualCamera", "mfsensorgroup.dll not found", ex);
            LastError = "mfsensorgroup.dll یافت نشد";
            LogMessage?.Invoke(this, "کتابخانه دوربین مجازی ویندوز یافت نشد؛ مسیر DirectShow فعال است.");
            Cleanup();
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

    private void Cleanup()
    {
        // Idempotent and null-safe: take ownership of the pointer first so a
        // second call (Dispose after a failed Start) is a no-op and the COM
        // object can never be released twice.
        IntPtr camera = _virtualCamera;
        bool wasStarted = _cameraStarted;
        _virtualCamera = IntPtr.Zero;
        _cameraStarted = false;
        IsStarted = false;
        if (camera != IntPtr.Zero)
        {
            if (wasStarted)
            try { GetVtableMethod<VirtualCameraNoArgDelegate>(camera, SlotStop)(camera); }
            catch (Exception ex) { CrashLog.Write("MfVirtualCamera", "Stop failed", ex); }
            try { GetVtableMethod<VirtualCameraNoArgDelegate>(camera, SlotShutdown)(camera); }
            catch (Exception ex) { CrashLog.Write("MfVirtualCamera", "Shutdown failed", ex); }
            try { Marshal.Release(camera); }
            catch (Exception ex) { CrashLog.Write("MfVirtualCamera", "Release failed", ex); }
        }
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
        if (_disposed) return;
        Cleanup();
        Start(driverSetup);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Cleanup();
    }
}
