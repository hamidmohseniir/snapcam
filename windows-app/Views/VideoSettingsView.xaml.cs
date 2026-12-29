using System.Windows;
using System.Windows.Controls;

namespace SnapCam.Windows.Views;

public partial class VideoSettingsView : System.Windows.Controls.UserControl
{
    private readonly AppState _state;

    public VideoSettingsView(AppState state)
    {
        _state = state;
        InitializeComponent();
        LoadFromSettings();
    }

    private void LoadFromSettings()
    {
        var s = _state.Settings;
        Res720.IsChecked = s.Height == 720;
        Res1080.IsChecked = s.Height != 720;
        Fps30.IsChecked = s.Fps == 30;
        Fps60.IsChecked = s.Fps != 30;
        BitrateSlider.Value = Math.Clamp(s.BitrateMbps, 4, 12);
        BitrateLabel.Text = $"{(int)BitrateSlider.Value} Mbps";
        MirrorCheck.IsChecked = s.MirrorHorizontal;
        Rot0.IsChecked = s.RotationDegrees == 0;
        Rot90.IsChecked = s.RotationDegrees == 90;
        Rot180.IsChecked = s.RotationDegrees == 180;
        Rot270.IsChecked = s.RotationDegrees == 270;
        CamNameBox.Text = s.VirtualCameraName;
    }

    private void BitrateSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (BitrateLabel != null)
            BitrateLabel.Text = $"{(int)e.NewValue} Mbps";
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var s = _state.Settings;
        s.Width = Res720.IsChecked == true ? 1280 : 1920;
        s.Height = Res720.IsChecked == true ? 720 : 1080;
        s.Fps = Fps30.IsChecked == true ? 30 : 60;
        s.BitrateMbps = (int)BitrateSlider.Value;
        s.MirrorHorizontal = MirrorCheck.IsChecked == true;
        s.RotationDegrees = Rot90.IsChecked == true ? 90 : Rot180.IsChecked == true ? 180 : Rot270.IsChecked == true ? 270 : 0;
        s.VirtualCameraName = string.IsNullOrWhiteSpace(CamNameBox.Text) ? "SnapCam Camera" : CamNameBox.Text.Trim();
        _state.SettingsService.SaveSettings(s);
        _state.AddLog("تنظیمات ویدیو ذخیره شد.");
        _state.RaiseStatusChanged();
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        _state.Settings.Width = 1280;
        _state.Settings.Height = 720;
        _state.Settings.Fps = 30;
        _state.Settings.BitrateMbps = 8;
        _state.Settings.MirrorHorizontal = false;
        _state.Settings.RotationDegrees = 0;
        _state.Settings.VirtualCameraName = "SnapCam Camera";
        LoadFromSettings();
    }
}
