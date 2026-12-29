using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SnapCam.Windows.Models;
using SnapCam.Windows.Services;

namespace SnapCam.Windows.Views;

public partial class MainPairingView : System.Windows.Controls.UserControl
{
    private readonly AppState _state;
    private bool _torchOn;
    private bool _forceShowQr;
    private int _previewQueued;

    public MainPairingView(AppState state)
    {
        _state = state;
        InitializeComponent();
        RefreshQr();
        _state.StatusChanged += (_, _) => Dispatcher.BeginInvoke(RefreshMetrics);
        _state.PreviewFrameReady += (_, frame) =>
        {
            // Coalesce: never queue more than one preview frame on the UI
            // thread; an unbounded 30fps queue of multi-MB frames OOM-crashes.
            if (System.Threading.Interlocked.Exchange(ref _previewQueued, 1) == 1) return;
            Dispatcher.BeginInvoke(() =>
            {
                System.Threading.Interlocked.Exchange(ref _previewQueued, 0);
                try
                {
                    if (frame.Width <= 0 || frame.Height <= 0 ||
                        frame.Bgra.Length < (long)frame.Width * frame.Height * 4) return;
                    var bmp = BitmapSource.Create(frame.Width, frame.Height, 96, 96,
                        PixelFormats.Bgra32, null, frame.Bgra, frame.Width * 4);
                    bmp.Freeze();
                    LivePreviewImage.Source = bmp;
                }
                catch (Exception ex)
                {
                    CrashLog.Write("Preview", "BitmapSource.Create failed", ex);
                }
            });
        };
    }

    public void ShowReconnectBanner(string message)
    {
        ReconnectBannerText.Text = message;
        ReconnectBanner.Visibility = Visibility.Visible;
        ErrorBanner.Visibility = Visibility.Collapsed;
    }

    public void ShowErrorBanner(string message)
    {
        ErrorBannerText.Text = message;
        ErrorBanner.Visibility = Visibility.Visible;
        ReconnectBanner.Visibility = Visibility.Collapsed;
    }

    private void RefreshQr()
    {
        string payload = _state.LanReceiver.BuildQrPayload();
        LocalAddressText.Text = $"{_state.LanReceiver.LocalIpAddress}:{_state.LanReceiver.Port}";
        try
        {
            QrImage.Source = QrCodeHelper.GenerateQrBitmap(payload);
        }
        catch (Exception ex)
        {
            _state.AddLog($"خطا در ساخت QR: {ex.Message}");
        }
    }

    private void RefreshMetrics()
    {
        bool showConnected = _state.IsPhoneConnected && !_forceShowQr;
        PairingCard.Visibility = showConnected ? Visibility.Collapsed : Visibility.Visible;
        ConnectedDeviceCard.Visibility = showConnected ? Visibility.Visible : Visibility.Collapsed;
        WaitingOverlay.Visibility = _state.IsPhoneConnected ? Visibility.Collapsed : Visibility.Visible;
        LivePreviewImage.Visibility = _state.IsPhoneConnected ? Visibility.Visible : Visibility.Collapsed;

        if (_state.IsPhoneConnected)
        {
            var snap = _state.TransformPipeline.GetSnapshot();
            PreviewStatePill.Style = (Style)FindResource("ConnectedPill");
            PreviewStateText.Text = "پخش فعال";
            MetricResText.Text = $"{_state.Settings.Height}p";
            MetricFpsText.Text = $"{_state.Settings.Fps} FPS";
            MetricLatencyText.Text = $"{snap.LatencyMs:0} ms";
            ConnectedNameText.Text = _state.ConnectedDeviceName;
            LiveBitrateText.Text = snap.BitrateMbps.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " Mbps";
            LiveLatencyText.Text = $"{snap.LatencyMs:0} ms";
            ReconnectBanner.Visibility = Visibility.Collapsed;
            ErrorBanner.Visibility = Visibility.Collapsed;
        }
        else
        {
            LivePreviewImage.Source = null; // placeholder, not last frozen frame
            PreviewStatePill.Style = (Style)FindResource("WaitingPill");
            PreviewStateText.Text = "متصل نیست — حالت انتظار";
            MetricResText.Text = "—";
            MetricFpsText.Text = "— FPS";
            MetricLatencyText.Text = "— ms";
        }
    }

    private void ModeTab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button btn || btn.Tag is not string mode) return;
        TabWifi.Style = (Style)FindResource(mode == "wifi" ? "MintButton" : "OutlineButton");
        TabUsb.Style = (Style)FindResource(mode == "usb" ? "MintButton" : "OutlineButton");
        TabInternet.Style = (Style)FindResource(mode == "internet" ? "MintButton" : "OutlineButton");
        _state.Settings.PreferredMode = mode;
        _state.SettingsService.SaveSettings(_state.Settings);

        if (mode == "internet")
        {
            LocalAddressText.Text = _state.Signaling.RoomCode;
            QrImage.Source = QrCodeHelper.GenerateQrBitmap($"{{\"mode\":\"internet\",\"room\":\"{_state.Signaling.RoomCode}\"}}");
        }
        else if (mode == "usb")
        {
            LocalAddressText.Text = $"127.0.0.1:{_state.LanReceiver.Port} (USB)";
            QrImage.Source = QrCodeHelper.GenerateQrBitmap($"{{\"mode\":\"usb\",\"port\":{_state.LanReceiver.Port}}}");
        }
        else
        {
            RefreshQr();
        }
    }

    private void RegenerateQr_Click(object sender, RoutedEventArgs e)
    {
        _state.LanReceiver.RegenerateToken();
        RefreshQr();
    }

    private void CopyAddress_Click(object sender, RoutedEventArgs e)
    {
        System.Windows.Clipboard.SetText(LocalAddressText.Text);
        _state.AddLog("آدرس اتصال کپی شد.");
    }

    private void ShowQr_Click(object sender, RoutedEventArgs e)
    {
        _forceShowQr = true;
        RefreshMetrics();
    }

    private void Disconnect_Click(object sender, RoutedEventArgs e)
    {
        _forceShowQr = false;
        _state.LanReceiver.DisconnectClient(sendNotice: true, reason: "windows_user_disconnect");
        RefreshMetrics();
    }

    private void DismissBanner_Click(object sender, RoutedEventArgs e)
    {
        ReconnectBanner.Visibility = Visibility.Collapsed;
        ErrorBanner.Visibility = Visibility.Collapsed;
    }

    private void RetryNow_Click(object sender, RoutedEventArgs e)
    {
        ReconnectBanner.Visibility = Visibility.Collapsed;
        _state.AddLog("تلاش فوری برای اتصال مجدد آغاز شد.");
    }

    private async void Pause_Click(object sender, RoutedEventArgs e)
    {
        _state.IsPaused = !_state.IsPaused;
        PauseBtnText.Text = _state.IsPaused ? "ادامه پخش" : "توقف موقت";
        _state.VirtualCam.SetStateFlags(_state.IsPhoneConnected, _state.IsPaused);
        await _state.LanReceiver.SendControlAsync(new ControlEnvelope
        {
            Type = _state.IsPaused ? ControlMessageTypes.Pause : ControlMessageTypes.Resume
        });
    }

    private async void Rotate_Click(object sender, RoutedEventArgs e)
    {
        _state.Settings.RotationDegrees = (_state.Settings.RotationDegrees + 90) % 360;
        _state.SettingsService.SaveSettings(_state.Settings);
        await _state.LanReceiver.SendControlAsync(new ControlEnvelope { Type = ControlMessageTypes.SetRotation });
    }

    private async void Mirror_Click(object sender, RoutedEventArgs e)
    {
        _state.Settings.MirrorHorizontal = !_state.Settings.MirrorHorizontal;
        _state.SettingsService.SaveSettings(_state.Settings);
        MirrorBtn.Style = (Style)FindResource(_state.Settings.MirrorHorizontal ? "MintButton" : "OutlineButton");
        await _state.LanReceiver.SendControlAsync(new ControlEnvelope { Type = ControlMessageTypes.SetMirror });
    }

    private async void Torch_Click(object sender, RoutedEventArgs e)
    {
        _torchOn = !_torchOn;
        await _state.LanReceiver.SendControlAsync(new ControlEnvelope { Type = ControlMessageTypes.SetTorch });
    }

    private async void SwitchCamera_Click(object sender, RoutedEventArgs e)
    {
        await _state.LanReceiver.SendControlAsync(new ControlEnvelope { Type = ControlMessageTypes.SwitchCamera });
    }
}
