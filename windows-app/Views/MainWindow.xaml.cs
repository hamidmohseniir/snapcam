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

        _state.StatusChanged += (_, _) => Dispatcher.BeginInvoke(UpdateHeaderStatus);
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
        bool registered = _state.DriverSetup.IsVirtualCamRegistered() && _state.DriverSetup.IsMfVirtualCamRegistered();
        VirtualCamPill.Style = (Style)FindResource(registered ? "ConnectedPill" : "ErrorPill");
        VirtualCamDot.Fill = (System.Windows.Media.Brush)FindResource(registered ? "StatusConnectedBrush" : "StatusErrorBrush");
        VirtualCamPillText.Text = registered ? "دوربین مجازی فعال" : "دوربین مجازی نیاز به تعمیر";
        VirtualCamPillText.Foreground = (System.Windows.Media.Brush)FindResource(registered ? "EmeraldDeepBrush" : "StatusErrorBrush");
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
            ConnectionPillText.Text = _state.LanReceiver.IsListening ? "آماده برای اتصال" : "در انتظار آزادشدن پورت";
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
