using System.Windows;
using SnapCam.Windows.Models;

namespace SnapCam.Windows.Views;

public partial class TrayPopupWindow : Window
{
    private readonly AppState _state;
    private readonly Action _openMain;
    private readonly Action _openSettings;
    private readonly Action _exitApp;

    public TrayPopupWindow(AppState state, Action openMain, Action openSettings, Action exitApp)
    {
        _state = state;
        _openMain = openMain;
        _openSettings = openSettings;
        _exitApp = exitApp;
        InitializeComponent();

        Deactivated += (_, _) => Hide();
        _state.StatusChanged += (_, _) => Dispatcher.BeginInvoke(Refresh);
        Refresh();
    }

    private void Refresh()
    {
        DeviceNameText.Text = _state.ConnectedDeviceName;
        DeviceMetaText.Text = $"{_state.Settings.Height}p · {_state.Settings.Fps} FPS";
        StatusPill.Style = (Style)FindResource(_state.IsPhoneConnected ? "ConnectedPill" : "WaitingPill");
        StatusText.Text = _state.IsPhoneConnected ? "متصل" : "در انتظار";
        TrayPauseText.Text = _state.IsPaused ? "ادامه پخش دوربین" : "توقف موقت دوربین";
    }

    private async void Pause_Click(object sender, RoutedEventArgs e)
    {
        _state.IsPaused = !_state.IsPaused;
        _state.VirtualCam.SetStateFlags(_state.IsPhoneConnected, _state.IsPaused);
        await _state.LanReceiver.SendControlAsync(new ControlEnvelope
        {
            Type = _state.IsPaused ? ControlMessageTypes.Pause : ControlMessageTypes.Resume
        });
        Refresh();
    }

    private async void Mirror_Click(object sender, RoutedEventArgs e)
    {
        _state.Settings.MirrorHorizontal = !_state.Settings.MirrorHorizontal;
        _state.SettingsService.SaveSettings(_state.Settings);
        await _state.LanReceiver.SendControlAsync(new ControlEnvelope { Type = ControlMessageTypes.SetMirror });
    }

    private async void Rotate_Click(object sender, RoutedEventArgs e)
    {
        _state.Settings.RotationDegrees = (_state.Settings.RotationDegrees + 90) % 360;
        _state.SettingsService.SaveSettings(_state.Settings);
        await _state.LanReceiver.SendControlAsync(new ControlEnvelope { Type = ControlMessageTypes.SetRotation });
    }

    private void OpenMain_Click(object sender, RoutedEventArgs e) => _openMain();
    private void OpenSettings_Click(object sender, RoutedEventArgs e) => _openSettings();
    private void Exit_Click(object sender, RoutedEventArgs e) => _exitApp();
}
