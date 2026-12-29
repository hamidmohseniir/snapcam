using System.Collections.ObjectModel;
using SnapCam.Windows.Models;
using SnapCam.Windows.Services;

namespace SnapCam.Windows;

/// <summary>
/// Shared runtime state connecting non-UI services with WIN-01..WIN-05 views
/// (plus clean hooks for future WIN-06 Updater, WIN-07 About/GitHub, and WIN-08 Live/Reconnect).
/// </summary>
public sealed class AppState : IDisposable
{
    public SettingsService SettingsService { get; } = new();
    public AppConfig Config { get; }
    public AppSettings Settings { get; }
    public VirtualCamWriter VirtualCam { get; } = new();
    public LanReceiverService LanReceiver { get; }
    public UsbAdbService UsbAdb { get; } = new();
    public InternetSignalingService Signaling { get; }
    public FrameTransformPipeline TransformPipeline { get; } = new();
    public DriverSetupService DriverSetup { get; } = new();
    public MfVirtualCameraHost MfVirtualCamera { get; } = new();
    public GitHubUpdaterService Updater { get; }
    public H264DecoderService H264Decoder { get; } = new();

    public ObservableCollection<string> Logs { get; } = new();
    public bool IsPhoneConnected { get; private set; }
    public bool IsPaused { get; set; }
    public string ConnectedDeviceName { get; private set; } = "در انتظار گوشی";

    public event EventHandler? StatusChanged;
    public event EventHandler<(byte[] Bgra, int Width, int Height)>? PreviewFrameReady;

    public AppState()
    {
        Config = SettingsService.LoadAppConfig();
        Settings = SettingsService.LoadSettings();
        LanReceiver = new LanReceiverService(Config.DefaultPort);
        Signaling = new InternetSignalingService(Config.SignalingWorkerUrl);
        Updater = new GitHubUpdaterService(Config);

        LanReceiver.LogMessage += (_, msg) => AddLog(msg);
        LanReceiver.ListeningChanged += (_, _) => StatusChanged?.Invoke(this, EventArgs.Empty);
        UsbAdb.LogMessage += (_, msg) => AddLog(msg);
        Signaling.LogMessage += (_, msg) => AddLog(msg);
        H264Decoder.LogMessage += (_, msg) => AddLog(msg);
        MfVirtualCamera.LogMessage += (_, msg) => AddLog(msg);

        H264Decoder.ExpectedWidth = Settings.Width;
        H264Decoder.ExpectedHeight = Settings.Height;
        LanReceiver.ControlReceived += (_, envelope) =>
        {
            if (envelope.Type == ControlMessageTypes.Hello &&
                envelope.Payload is { } payload)
            {
                if (payload.TryGetProperty("width", out var widthEl) && widthEl.TryGetInt32(out int helloWidth) &&
                    payload.TryGetProperty("height", out var heightEl) && heightEl.TryGetInt32(out int helloHeight) &&
                    helloWidth > 0 && helloHeight > 0)
                {
                    H264Decoder.ExpectedWidth = helloWidth;
                    H264Decoder.ExpectedHeight = helloHeight;
                }
                string codec = payload.TryGetProperty("codec", out var codecEl) ? codecEl.GetString() ?? "?" : "?";
                AddLog($"hello گوشی دریافت شد: codec={codec}، اندازه مورد انتظار {H264Decoder.ExpectedWidth}×{H264Decoder.ExpectedHeight}");
                if (payload.TryGetProperty("deviceName", out var nameEl) &&
                    nameEl.GetString() is { Length: > 0 } deviceName)
                {
                    ConnectedDeviceName = deviceName;
                }
                StatusChanged?.Invoke(this, EventArgs.Empty);
            }
            else if (envelope.Type == ControlMessageTypes.Ping)
            {
                _ = LanReceiver.SendControlAsync(new ControlEnvelope { Type = ControlMessageTypes.Pong });
            }
        };
        LanReceiver.FramePacketReceived += (_, packet) => HandleFramePacket(packet);
        LanReceiver.ConnectionStateChanged += (_, connected) =>
        {
            IsPhoneConnected = connected;
            if (connected)
            {
                _framePacketsHandled = 0;
                _decodedFramesPublished = 0;
                _noDecodedFrameReported = false;
            }
            ConnectedDeviceName = connected ? "دستگاه اندروید متصل" : "در انتظار گوشی";
            VirtualCam.SetStateFlags(connected, IsPaused);
            if (!connected) H264Decoder.Reset();
            AddLog(connected ? "اتصال Wi-Fi با گوشی برقرار شد." : "اتصال Wi-Fi با گوشی قطع شد.");
            StatusChanged?.Invoke(this, EventArgs.Empty);
        };
    }

    // Frame dispatch: Annex-B start code => H.264 (decoded via Media
    // Foundation); otherwise the raw BGRA32/RGB24 test path at the
    // configured resolution. Unknown payloads are dropped and logged once.
    private int _lastRejectedFrameSize = -1;
    private long _framePacketsHandled;
    private long _decodedFramesPublished;
    private bool _noDecodedFrameReported;

    private void HandleFramePacket(ReadOnlyMemory<byte> packet)
    {
        try { HandleFramePacketCore(packet); }
        catch (Exception ex)
        {
            CrashLog.Write("AppState", "Frame packet handling failed", ex);
            AddLog($"خطای پردازش فریم ثبت شد (crash.log): {ex.Message}");
        }
    }

    private void HandleFramePacketCore(ReadOnlyMemory<byte> packet)
    {
        if (IsPaused) return;
        _framePacketsHandled++;
        bool annexB = H264DecoderService.LooksLikeAnnexB(packet.Span);
        if (_framePacketsHandled == 1)
        {
            string head = Convert.ToHexString(packet.Span[..Math.Min(8, packet.Length)]);
            AddLog($"اولین بسته فریم پردازش می‌شود: {(annexB ? "H.264 Annex-B" : "خام/ناشناخته")}، {packet.Length} بایت، شروع={head}");
        }
        if (annexB)
        {
            var frames = H264Decoder.Decode(packet);
            TransformPipeline.RecordEncodedInput(
                packet.Length, frames.Count, H264Decoder.Width, H264Decoder.Height);
            if (_framePacketsHandled == 1 || (_decodedFramesPublished == 0 && frames.Count > 0))
            {
                AddLog($"نتیجه دیکودر برای بسته #{_framePacketsHandled}: {frames.Count} فریم خروجی، اندازه دیکودر {H264Decoder.Width}×{H264Decoder.Height}");
            }
            if (_framePacketsHandled >= 90 && _decodedFramesPublished == 0 && frames.Count == 0 &&
                !_noDecodedFrameReported)
            {
                _noDecodedFrameReported = true;
                AddLog("هشدار: ۹۰ بسته H.264 رسید اما دیکودر هنوز هیچ فریمی خروجی نداده است.");
            }
            foreach (var frame in frames)
            {
                _decodedFramesPublished++;
                if (_decodedFramesPublished == 1)
                    AddLog($"اولین فریم دیکودشده منتشر شد: {frame.Width}×{frame.Height}");
                PublishBgraFrame(frame.Bgra, frame.Width, frame.Height);
            }
            return;
        }
        HandleRawFrame(packet);
    }

    private void PublishBgraFrame(byte[] bgra, int w, int h)
    {
        if (w <= 0 || h <= 0 || bgra.Length < (long)w * h * 4) return;
        byte[] transformed = FrameTransformPipeline.TransformBgra32(
            bgra, w, h, Settings.RotationDegrees, Settings.MirrorHorizontal,
            out int outW, out int outH);
        if (outW <= VirtualCamWriter.MaxWidth && outH <= VirtualCamWriter.MaxHeight)
        {
            try
            {
                VirtualCam.WriteFrame(transformed, (uint)outW, (uint)outH, (uint)(outW * 4),
                    VirtualCamWriter.PixelFormat.Bgra32, IsPhoneConnected, IsPaused, Settings.MirrorHorizontal);
            }
            catch (Exception ex) { AddLog($"خطای نوشتن فریم دوربین مجازی: {ex.Message}"); }
        }
        try { PreviewFrameReady?.Invoke(this, (transformed, outW, outH)); }
        catch (Exception ex) { CrashLog.Write("AppState", "Preview publish failed", ex); }
    }

    private void HandleRawFrame(ReadOnlyMemory<byte> packet)
    {
        if (IsPaused) return;
        int w = Settings.Width, h = Settings.Height;
        long pixels = (long)w * h;
        byte[]? bgra = null;
        if (packet.Length == pixels * 4) bgra = packet.ToArray();
        else if (packet.Length == pixels * 3)
        {
            bgra = new byte[pixels * 4];
            var src = packet.Span;
            for (int i = 0; i < pixels; i++)
            {
                bgra[i * 4 + 0] = src[i * 3 + 0];
                bgra[i * 4 + 1] = src[i * 3 + 1];
                bgra[i * 4 + 2] = src[i * 3 + 2];
                bgra[i * 4 + 3] = 255;
            }
        }
        if (bgra == null)
        {
            if (_lastRejectedFrameSize != packet.Length)
            {
                _lastRejectedFrameSize = packet.Length;
                AddLog($"فریم با اندازه ناشناخته ({packet.Length} بایت) رد شد؛ فقط H.264 با شروع Annex-B یا فریم خام BGRA32/RGB24 در رزولوشن تنظیم‌شده پشتیبانی می‌شود.");
            }
            TransformPipeline.RecordFrameStats(packet.Length, null, w, h, dropped: true);
            return;
        }
        TransformPipeline.RecordFrameStats(packet.Length, null, w, h);
        PublishBgraFrame(bgra, w, h);
    }

    public void StartServices()
    {
        try
        {
            VirtualCam.Initialize();
            AddLog("بافر حافظه مشترک دوربین مجازی آماده است.");
        }
        catch (Exception ex)
        {
            AddLog($"هشدار حافظه مشترک: {ex.Message}");
        }

        try
        {
            LanReceiver.Start();
        }
        catch (Exception ex)
        {
            AddLog($"خطا در راه‌اندازی شنود LAN: {ex.Message}");
        }

        UsbAdb.StartMonitoring();
    }

    /// <summary>
    /// Starts the Windows Camera / Media Foundation virtual camera.
    /// Called only after the main window is shown, and fully fault-isolated:
    /// any MF failure is logged and the app keeps running DirectShow-only.
    /// </summary>
    private int _mfStartInFlight;

    // MF start (incl. SwDeviceCreate + up to 10s callback wait) runs on a
    // background thread: it must never block the UI thread / freeze buttons,
    // and any MF failure degrades to DirectShow-only with the app alive.
    public void StartMfVirtualCamera() => _ = StartMfVirtualCameraAsync();

    private async Task StartMfVirtualCameraAsync()
    {
        if (Interlocked.Exchange(ref _mfStartInFlight, 1) == 1) return;
        try
        {
            await Task.Run(() => MfVirtualCamera.Start(DriverSetup));
        }
        catch (Exception ex)
        {
            CrashLog.Write("MfVirtualCamera", "Start failed; DirectShow-only fallback", ex);
            AddLog($"خطای دوربین مجازی Windows Camera: {ex.Message}؛ مسیر DirectShow فعال است.");
        }
        finally
        {
            Interlocked.Exchange(ref _mfStartInFlight, 0);
            RaiseStatusChanged();
        }
    }

    /// <summary>After driver repair: recreate the MF camera in-process
    /// instead of telling the user to restart the app.</summary>
    public async Task RestartMfVirtualCamera()
    {
        if (Interlocked.Exchange(ref _mfStartInFlight, 1) == 1) return;
        try
        {
            await Task.Run(() => MfVirtualCamera.Restart(DriverSetup));
        }
        catch (Exception ex)
        {
            CrashLog.Write("MfVirtualCamera", "Restart after repair failed", ex);
            AddLog($"خطای دوربین مجازی Windows Camera: {ex.Message}؛ مسیر DirectShow فعال است.");
        }
        finally
        {
            Interlocked.Exchange(ref _mfStartInFlight, 0);
            RaiseStatusChanged();
        }
    }

    public void AddLog(string message)
    {
        string line = $"[{DateTime.Now:HH:mm:ss}] {message}";
        var disp = System.Windows.Application.Current?.Dispatcher;
        if (disp != null && !disp.CheckAccess())
        {
            disp.BeginInvoke(() => AppendLogUnsafe(line));
        }
        else
        {
            AppendLogUnsafe(line);
        }
    }

    private void AppendLogUnsafe(string line)
    {
        Logs.Insert(0, line);
        while (Logs.Count > 100) Logs.RemoveAt(Logs.Count - 1);
    }

    public void RaiseStatusChanged() => StatusChanged?.Invoke(this, EventArgs.Empty);

    public void Dispose()
    {
        LanReceiver.Dispose();
        UsbAdb.Dispose();
        Signaling.Dispose();
        Updater.Dispose();
        MfVirtualCamera.Dispose();
        H264Decoder.Dispose();
        VirtualCam.Dispose();
    }
}
