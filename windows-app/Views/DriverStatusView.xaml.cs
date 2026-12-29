using System.Windows;
using System.Windows.Controls;

namespace SnapCam.Windows.Views;

public partial class DriverStatusView : System.Windows.Controls.UserControl
{
    private readonly AppState _state;

    public DriverStatusView(AppState state)
    {
        _state = state;
        InitializeComponent();
        PortText.Text = _state.Config.DefaultPort.ToString();
        Loaded += async (_, _) => await RefreshAsync();
    }

    private async Task RefreshAsync()
    {
        var status = await _state.DriverSetup.CheckAllAsync(_state.UsbAdb, _state.Config.DefaultPort);
        SummaryText.Text = status.SummaryMessage;
        DllStatusText.Text = status.IsVirtualCamRegistered ? "فعال و ثبت‌شده" : "نیاز به تعمیر — مسیر DLL قدیمی است";
        DllPill.Style = (Style)FindResource(status.IsVirtualCamRegistered ? "ConnectedPill" : "ErrorPill");

        if (!status.IsMfVirtualCamRegistered)
        {
            MfStatusText.Text = "نیاز به تعمیر و ثبت مجدد";
            MfPill.Style = (Style)FindResource("ErrorPill");
        }
        else if (_state.MfVirtualCamera.IsStarted)
        {
            MfStatusText.Text = $"فعال و ثبت‌شده — {_state.MfVirtualCamera.PathLabel}";
            MfPill.Style = (Style)FindResource("ConnectedPill");
        }
        else
        {
            // Registered but activation failed: app runs DirectShow-only.
            MfStatusText.Text = _state.MfVirtualCamera.LastError is { } err
                ? $"ثبت‌شده، فعال‌سازی ناموفق ({err}) — {_state.MfVirtualCamera.PathLabel}"
                : $"ثبت‌شده، در انتظار فعال‌سازی — {_state.MfVirtualCamera.PathLabel}";
            MfPill.Style = (Style)FindResource("WaitingPill");
        }

        FwStatusText.Text = status.IsFirewallRuleAllowed ? "مجاز" : "نیاز به مجوز";
        FwPill.Style = (Style)FindResource(status.IsFirewallRuleAllowed ? "ConnectedPill" : "WaitingPill");

        AdbStatusText.Text = status.IsAdbAvailable ? "ابزار ADB آماده" : "یافت نشد (اختیاری)";
        AdbPill.Style = (Style)FindResource(status.IsAdbAvailable ? "ConnectedPill" : "WaitingPill");
    }

    private async void RefreshAll_Click(object sender, RoutedEventArgs e) => await RefreshAsync();

    private async void RegisterDll_Click(object sender, RoutedEventArgs e)
    {
        SummaryText.Text = "در حال تعمیر درایورها...";
        var (ok, msg) = await _state.DriverSetup.RegisterVirtualCamElevatedAsync();
        _state.AddLog(msg);
        if (ok) await _state.RestartMfVirtualCamera();
        await RefreshAsync();
        SummaryText.Text = msg;
    }

    private async void AddFirewall_Click(object sender, RoutedEventArgs e)
    {
        var (_, msg) = await _state.DriverSetup.AddFirewallRuleElevatedAsync(_state.Config.DefaultPort);
        _state.AddLog(msg);
        await RefreshAsync();
    }
}
