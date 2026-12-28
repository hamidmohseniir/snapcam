using System.Windows;
using SnapCam.Windows.Services;
using SnapCam.Windows.Views;

namespace SnapCam.Windows;

public partial class App : System.Windows.Application
{
    public AppState State { get; private set; } = null!;
    private MainWindow? _mainWindow;
    private TrayPopupWindow? _trayPopup;
    private System.Windows.Forms.NotifyIcon? _notifyIcon;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        State = new AppState();
        State.StartServices();

        _mainWindow = new MainWindow(State);
        MainWindow = _mainWindow;
        _mainWindow.Show();

        SetupSystemTray();
    }

    private void SetupSystemTray()
    {
        _notifyIcon = new System.Windows.Forms.NotifyIcon
        {
            Text = "SnapCam — دوربین مجازی",
            Icon = System.Drawing.SystemIcons.Application,
            Visible = true,
        };
        _notifyIcon.MouseClick += (_, args) =>
        {
            if (args.Button == System.Windows.Forms.MouseButtons.Left ||
                args.Button == System.Windows.Forms.MouseButtons.Right)
            {
                Dispatcher.Invoke(ToggleTrayPopup);
            }
        };
    }

    private void ToggleTrayPopup()
    {
        if (_trayPopup != null && _trayPopup.IsVisible)
        {
            _trayPopup.Hide();
            return;
        }
        _trayPopup ??= new TrayPopupWindow(State,
            openMain: () =>
            {
                _trayPopup?.Hide();
                if (_mainWindow == null) return;
                _mainWindow.Show();
                _mainWindow.WindowState = WindowState.Normal;
                _mainWindow.Activate();
            },
            openSettings: () =>
            {
                _trayPopup?.Hide();
                _mainWindow?.NavigateToSettings();
            },
            exitApp: () => Shutdown());

        var area = SystemParameters.WorkArea;
        _trayPopup.Left = area.Right - _trayPopup.Width - 16;
        _trayPopup.Top = area.Bottom - _trayPopup.Height - 16;
        _trayPopup.Show();
        _trayPopup.Activate();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_notifyIcon != null)
        {
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
        }
        State?.Dispose();
        base.OnExit(e);
    }
}
