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
    public GitHubUpdaterService Updater { get; }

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
        UsbAdb.LogMessage += (_, msg) => AddLog(msg);
        Signaling.LogMessage += (_, msg) => AddLog(msg);

        LanReceiver.ControlReceived += (_, envelope) =>
        {
            if (envelope.Type == ControlMessageTypes.Hello &&
                envelope.Payload is { } payload &&
                payload.TryGetProperty("deviceName", out var nameEl) &&
                nameEl.GetString() is { Length: > 0 } deviceName)
            {
                ConnectedDeviceName = deviceName;
                StatusChanged?.Invoke(this, EventArgs.Empty);
            }
            else if (envelope.Type == ControlMessageTypes.Ping)
            {
                _ = LanReceiver.SendControlAsync(new ControlEnvelope { Type = ControlMessageTypes.Pong });
            }
        };
        LanReceiver.FramePacketReceived += (_, packet) => HandleRawFrame(packet);
        LanReceiver.ConnectionStateChanged += (_, connected) =>
        {
            IsPhoneConnected = connected;
            ConnectedDeviceName = connected ? "دستگاه اندروید متصل" : "در انتظار گوشی";
            VirtualCam.SetStateFlags(connected, IsPaused);
            AddLog(connected ? "اتصال Wi-Fi با گوشی برقرار شد." : "اتصال Wi-Fi با گوشی قطع شد.");
            StatusChanged?.Invoke(this, EventArgs.Empty);
        };
    }

    // Raw-frame path only: payload must be exactly BGRA32, RGB24 or NV12 at the
    // configured resolution. Encoded H.264/MJPEG decoding is NOT implemented yet;
    // unknown payload sizes are dropped and logged once per size change.
    private int _lastRejectedFrameSize = -1;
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
            for (long i = 0; i < pixels; i++)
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
                AddLog($"فریم با اندازه ناشناخته ({packet.Length} بایت) رد شد؛ فقط فریم خام BGRA32/RGB24 در رزولوشن تنظیم‌شده پشتیبانی می‌شود.");
            }
            TransformPipeline.RecordFrameStats(packet.Length, null, w, h, dropped: true);
            return;
        }
        byte[] transformed = FrameTransformPipeline.TransformBgra32(
            bgra, w, h, Settings.RotationDegrees, Settings.MirrorHorizontal,
            out int outW, out int outH);
        try
        {
            VirtualCam.WriteFrame(transformed, (uint)outW, (uint)outH, (uint)(outW * 4),
                VirtualCamWriter.PixelFormat.Bgra32, IsPhoneConnected, IsPaused, Settings.MirrorHorizontal);
        }
        catch (Exception ex) { AddLog($"خطای نوشتن فریم دوربین مجازی: {ex.Message}"); }
        TransformPipeline.RecordFrameStats(packet.Length, null, outW, outH);
        PreviewFrameReady?.Invoke(this, (transformed, outW, outH));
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
        VirtualCam.Dispose();
    }
}
