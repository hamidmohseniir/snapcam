using System.Runtime.InteropServices;

namespace SnapCam.Windows.Services;

/// <summary>
/// Single process-wide owner of the Media Foundation platform lifetime.
/// MFStartup/MFShutdown are process-global: if the H.264 decoder and the
/// virtual-camera host each call them independently, one component's
/// teardown can shut the platform down under the other (MF_E_SHUTDOWN,
/// 0xC00D3E85). Every MF user Acquires a reference here; MFShutdown runs
/// only when the last reference is released.
/// </summary>
public static class MediaFoundationPlatform
{
    private static readonly object Gate = new();
    private static int _refCount;

    private const uint MfVersion = 0x00020070; // MF_VERSION

    [DllImport("mfplat.dll", ExactSpelling = true)]
    private static extern int MFStartup(uint version, uint dwFlags);

    [DllImport("mfplat.dll", ExactSpelling = true)]
    private static extern int MFShutdown();

    /// <summary>Starts MF on first use. Returns HRESULT (0 = S_OK).</summary>
    public static int Acquire()
    {
        lock (Gate)
        {
            if (_refCount > 0)
            {
                _refCount++;
                return 0;
            }
            int hr = MFStartup(MfVersion, 0);
            if (hr >= 0) _refCount = 1;
            return hr;
        }
    }

    public static void Release()
    {
        lock (Gate)
        {
            if (_refCount <= 0) return;
            _refCount--;
            if (_refCount == 0)
            {
                try { MFShutdown(); }
                catch (Exception ex) { CrashLog.Write("MediaFoundation", "MFShutdown failed", ex); }
            }
        }
    }
}
