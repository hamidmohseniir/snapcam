using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace SnapCam.Windows.Views;

public partial class ConnectionDiagnosticsView : System.Windows.Controls.UserControl
{
    private readonly AppState _state;
    private readonly DispatcherTimer _timer;

    public ConnectionDiagnosticsView(AppState state)
    {
        _state = state;
        InitializeComponent();
        LogList.ItemsSource = state.Logs;
        AutoReconnectCheck.IsChecked = state.Settings.AutoReconnect;
        LanIpRun.Text = state.LanReceiver.LocalIpAddress;
        LanPortRun.Text = state.LanReceiver.Port.ToString();
        RoomCodeRun.Text = state.Signaling.RoomCode;
        if (state.Config.SignalingWorkerUrl.Contains("YOUR_SUBDOMAIN", System.StringComparison.OrdinalIgnoreCase))
        {
            InternetStatusText.Text = "پیکربندی نشده";
            InternetPill.Style = (Style)FindResource("WaitingPill");
        }

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => UpdateTelemetry();
        Loaded += (_, _) =>
        {
            UpdateTelemetry();
            _timer.Start();
        };
        Unloaded += (_, _) => _timer.Stop();
    }

    private void UpdateTelemetry()
    {
        var snap = _state.TransformPipeline.GetSnapshot();
        LatencyKpi.Text = $"{snap.LatencyMs:0} ms";
        FpsKpi.Text = snap.Fps.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
        BitrateKpi.Text = snap.BitrateMbps.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " Mbps";
        LossKpi.Text = snap.PacketLossPercent.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + "%";

        WifiStatusText.Text = _state.IsPhoneConnected ? "متصل · فعال" : "در حال شنود";
        WifiPill.Style = (Style)FindResource(_state.IsPhoneConnected ? "ConnectedPill" : "WaitingPill");

        UsbStatusText.Text = _state.UsbAdb.ConnectedDeviceSerial != null ? "کابل متصل" : "کابل شناسایی نشد";
        UsbPill.Style = (Style)FindResource(_state.UsbAdb.ConnectedDeviceSerial != null ? "ConnectedPill" : "WaitingPill");
        AdbStateRun.Text = _state.UsbAdb.IsAdbAvailable ? "در حال اجرا" : "یافت نشد";

        DrawSparkline(snap.LatencyHistory30s);
    }

    private void DrawSparkline(double[] history)
    {
        var points = new PointCollection();
        double w = SparklineCanvas.ActualWidth > 10 ? SparklineCanvas.ActualWidth : 600;
        double h = SparklineCanvas.ActualHeight > 10 ? SparklineCanvas.ActualHeight : 40;
        if (history.Length < 2)
        {
            points.Add(new System.Windows.Point(0, h - 4));
            points.Add(new System.Windows.Point(w, h - 4));
        }
        else
        {
            double max = Math.Max(40, history.Max());
            for (int i = 0; i < history.Length; i++)
            {
                double x = (i / (double)(history.Length - 1)) * w;
                double y = h - 4 - (history[i] / max) * (h - 8);
                points.Add(new System.Windows.Point(x, y));
            }
        }
        SparklineLine.Points = points;
    }

    private void AutoReconnect_Click(object sender, RoutedEventArgs e)
    {
        _state.Settings.AutoReconnect = AutoReconnectCheck.IsChecked == true;
        _state.SettingsService.SaveSettings(_state.Settings);
    }

    private async void HealthCheck_Click(object sender, RoutedEventArgs e)
    {
        var health = await _state.DriverSetup.CheckAllAsync(_state.UsbAdb, _state.Config.DefaultPort);
        _state.AddLog($"بررسی سلامت: {health.SummaryMessage}");
        UpdateTelemetry();
    }

    private void CopyLan_Click(object sender, RoutedEventArgs e)
    {
        System.Windows.Clipboard.SetText($"{_state.LanReceiver.LocalIpAddress}:{_state.LanReceiver.Port}");
        _state.AddLog("آدرس محلی کپی شد.");
    }

    private async void RecheckUsb_Click(object sender, RoutedEventArgs e)
    {
        var devices = await _state.UsbAdb.ListDevicesAsync();
        _state.AddLog($"تعداد دستگاه USB شناسایی‌شده: {devices.Count}");
        UpdateTelemetry();
    }

    private void NewRoom_Click(object sender, RoutedEventArgs e)
    {
        RoomCodeRun.Text = _state.Signaling.RegenerateRoomCode();
    }

    private void CopyLogs_Click(object sender, RoutedEventArgs e)
    {
        System.Windows.Clipboard.SetText(string.Join(Environment.NewLine, _state.Logs));
        _state.AddLog("گزارش عیب‌یابی کپی شد.");
    }
}
