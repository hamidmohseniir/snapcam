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
    private System.Threading.Mutex? _instanceMutex;
    private System.Threading.EventWaitHandle? _showWindowEvent;
    private System.Threading.Thread? _showWindowThread;

    // Single instance: a second launch used to bind port 8443 again
    // ("only one usage of each socket address") and Start a second MF
    // session camera with the same source id (MF_E_SHUTDOWN 0xC00D3E85).
    // Now it just signals the running instance to show its window.
    private bool ClaimSingleInstance()
    {
        _instanceMutex = new System.Threading.Mutex(true, @"Local\SnapCam.Windows.SingleInstance", out bool createdNew);
        if (!createdNew)
        {
            try
            {
                using var existing = System.Threading.EventWaitHandle.OpenExisting(@"Local\SnapCam.Windows.ShowWindow");
                existing.Set();
            }
            catch { /* first instance may still be starting */ }
            return false;
        }
        _showWindowEvent = new System.Threading.EventWaitHandle(
            false, System.Threading.EventResetMode.AutoReset, @"Local\SnapCam.Windows.ShowWindow");
        _showWindowThread = new System.Threading.Thread(() =>
        {
            while (_showWindowEvent.WaitOne())
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (_mainWindow == null) return;
                    _mainWindow.Show();
                    _mainWindow.WindowState = WindowState.Normal;
                    _mainWindow.Activate();
                }));
            }
        }) { IsBackground = true, Name = "SnapCamShowWindow" };
        _showWindowThread.Start();
        return true;
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        // Global crash logging: %LOCALAPPDATA%/SnapCam/crash.log
        DispatcherUnhandledException += (_, args) =>
        {
            CrashLog.Write("Dispatcher", "Unhandled UI exception", args.Exception);
            try { State?.AddLog($"خطای داخلی ثبت شد (crash.log): {args.Exception.Message}"); } catch { }
            args.Handled = true; // keep the app alive on UI-thread faults
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            CrashLog.Write("AppDomain", $"Unhandled exception (terminating={args.IsTerminating})",
                args.ExceptionObject as Exception);
        System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            CrashLog.Write("TaskScheduler", "Unobserved task exception", args.Exception);
            args.SetObserved();
        };
        if (!ClaimSingleInstance())
        {
            CrashLog.Write("App", "Second instance exited; existing window focused");
            Shutdown();
            return;
        }
        CrashLog.Write("App", "SnapCam Windows started");
        base.OnStartup(e);
        State = new AppState();
        State.StartServices();

        _mainWindow = new MainWindow(State);
        MainWindow = _mainWindow;
        _mainWindow.Show();

        SetupSystemTray();

        // Media Foundation virtual camera starts only after the window is
        // visible, so an MF failure can never block the app from opening.
        Dispatcher.BeginInvoke(new Action(() =>
        {
            try { State.StartMfVirtualCamera(); }
            catch (Exception ex)
            {
                CrashLog.Write("MfVirtualCamera", "Deferred start failed", ex);
            }
        }), System.Windows.Threading.DispatcherPriority.Background);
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
        try { State?.Dispose(); } catch (Exception ex) { CrashLog.Write("App", "Dispose failed", ex); }
        CrashLog.Write("App", "SnapCam Windows exited normally");
        base.OnExit(e);
    }
}
