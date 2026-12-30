using System.Windows;
using System.Windows.Media;

namespace SnapCam.Windows.Views;

public partial class MainWindow : Window
{
    private readonly AppState _state;
    private readonly MainPairingView _pairingView;
    private readonly DriverStatusView _driverView;
    private readonly VideoSettingsView _videoView;
    private readonly ConnectionDiagnosticsView _diagView;
    private readonly AboutView _aboutView;

    public MainWindow(AppState state)
    {
        _state = state;
        InitializeComponent();

        _pairingView = new MainPairingView(state);
        _driverView = new DriverStatusView(state);
        _videoView = new VideoSettingsView(state);
        _diagView = new ConnectionDiagnosticsView(state);
        _aboutView = new AboutView(state, OpenUpdaterModal);

        ViewHost.Content = _pairingView;
        SidebarCameraName.Text = state.Settings.VirtualCameraName;

        _state.StatusChanged += (_, _) => Dispatcher.Invoke(UpdateHeaderStatus);
        UpdateHeaderStatus();
    }

    public void NavigateToSettings()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
        NavVideo.IsChecked = true;
    }

    public void OpenUpdaterModal()
    {
        var modal = new UpdaterModalWindow(_state) { Owner = this };
        modal.ShowDialog();
    }

    private void UpdateHeaderStatus()
    {
        SidebarCameraName.Text = _state.Settings.VirtualCameraName;
        bool directShowRegistered = _state.DriverSetup.IsVirtualCamRegistered();
        bool mfRegistered = _state.DriverSetup.IsMfVirtualCamRegistered();
        bool mfStarted = _state.MfVirtualCamera.IsStarted;
        bool directShowOnly = directShowRegistered && _state.MfVirtualCamera.IsApiAvailable == false;
        bool ready = directShowRegistered && mfRegistered && mfStarted;
        bool waiting = directShowRegistered && mfRegistered && !mfStarted && !directShowOnly;
        VirtualCamPill.Style = (Style)FindResource(ready || directShowOnly ? "ConnectedPill" : waiting ? "WaitingPill" : "ErrorPill");
        VirtualCamDot.Fill = (System.Windows.Media.Brush)FindResource(ready || directShowOnly ? "StatusConnectedBrush" : waiting ? "StatusWaitingBrush" : "StatusErrorBrush");
        VirtualCamPillText.Text = ready ? "دوربین مجازی شروع‌شده"
            : directShowOnly ? "فقط DirectShow فعال است"
            : waiting ? "دوربین مجازی ثبت‌شده، فعال‌سازی ناموفق یا در انتظار"
            : "دوربین مجازی نیاز به تعمیر";
        VirtualCamPillText.Foreground = (System.Windows.Media.Brush)FindResource(ready || directShowOnly ? "EmeraldDeepBrush" : waiting ? "StatusWaitingBrush" : "StatusErrorBrush");
        if (_state.IsPhoneConnected)
        {
            ConnectionPill.Style = (Style)FindResource("ConnectedPill");
            ConnectionDot.Fill = (System.Windows.Media.Brush)FindResource("StatusConnectedBrush");
            ConnectionPillText.Text = "متصل — پخش زنده";
            ConnectionPillText.Foreground = (System.Windows.Media.Brush)FindResource("EmeraldDeepBrush");
        }
        else
        {
            ConnectionPill.Style = (Style)FindResource("WaitingPill");
            ConnectionDot.Fill = (System.Windows.Media.Brush)FindResource("StatusWaitingBrush");
            ConnectionPillText.Text = "آماده برای اتصال";
            ConnectionPillText.Foreground = (System.Windows.Media.Brush)FindResource("StatusWaitingBrush");
        }
    }

    private void NavChanged(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        if (NavPairing.IsChecked == true) ViewHost.Content = _pairingView;
        else if (NavDriver.IsChecked == true) ViewHost.Content = _driverView;
        else if (NavVideo.IsChecked == true) ViewHost.Content = _videoView;
        else if (NavDiag.IsChecked == true) ViewHost.Content = _diagView;
    }

    // WIN-07 About / Version / GitHub Links view
    private void NavAbout_Hook(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        ViewHost.Content = _aboutView;
    }

    // WIN-06 In-App GitHub Auto-Updater Modal
    private void CheckUpdatesHook_Click(object sender, RoutedEventArgs e)
    {
        OpenUpdaterModal();
    }
}
