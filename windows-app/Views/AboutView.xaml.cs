using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;

namespace SnapCam.Windows.Views;

public partial class AboutView : System.Windows.Controls.UserControl
{
    private static string AppVersion()
    {
        var v = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
        return v == null ? "1.0.6" : $"{v.Major}.{v.Minor}.{v.Build}";
    }
    private readonly AppState _state;
    private readonly Action _openUpdaterModal;

    public AboutView(AppState state, Action openUpdaterModal)
    {
        _state = state;
        _openUpdaterModal = openUpdaterModal;
        InitializeComponent();
        VersionBadgeText.Text = $"v{AppVersion()}";
    }

    private string RepoUrl => $"https://github.com/{_state.Config.GitHubOwner}/{_state.Config.GitHubRepo}";

    private void CheckUpdates_Click(object sender, RoutedEventArgs e) => _openUpdaterModal();

    private void OpenRepo_Click(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo(RepoUrl) { UseShellExecute = true });

    private void OpenReleases_Click(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo($"{RepoUrl}/releases") { UseShellExecute = true });

    private void OpenIssues_Click(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo($"{RepoUrl}/issues") { UseShellExecute = true });

    private void CopySpecs_Click(object sender, RoutedEventArgs e)
    {
        string specs =
            $"SnapCam Windows v{AppVersion()}\n" +
            $"OS: {RuntimeInformation.OSDescription}\n" +
            $"Arch: {RuntimeInformation.OSArchitecture}\n" +
            $"Runtime: {RuntimeInformation.FrameworkDescription}\n" +
            $"Repo: {RepoUrl}\n" +
            $"Virtual Camera: {_state.Settings.VirtualCameraName} ({_state.Settings.Width}x{_state.Settings.Height} @ {_state.Settings.Fps} FPS)";
        System.Windows.Clipboard.SetText(specs);
        _state.AddLog("مشخصات سیستم کپی شد.");
    }
}
