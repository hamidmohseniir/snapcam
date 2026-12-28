using System.Diagnostics;
using System.Windows;
using SnapCam.Windows.Services;

namespace SnapCam.Windows.Views;

public partial class UpdaterModalWindow : Window
{
    private readonly AppState _state;
    private UpdateCheckResult? _latestUpdate;
    private string? _verifiedZipPath;
    private string? _verifiedHash;

    public UpdaterModalWindow(AppState state)
    {
        _state = state;
        InitializeComponent();
        AutoCheckBox.IsChecked = state.Settings.AutoCheckUpdates;
        Loaded += async (_, _) => await RunCheckAsync();
    }

    private void ShowOnly(UIElement panel)
    {
        CheckingPanel.Visibility = Visibility.Collapsed;
        UpdateAvailablePanel.Visibility = Visibility.Collapsed;
        UpToDatePanel.Visibility = Visibility.Collapsed;
        ErrorPanel.Visibility = Visibility.Collapsed;
        panel.Visibility = Visibility.Visible;
    }

    private async Task RunCheckAsync()
    {
        _verifiedZipPath = null;
        _verifiedHash = null;
        PrimaryActionBtn.Visibility = Visibility.Collapsed;
        ShaBanner.Visibility = Visibility.Collapsed;
        DownloadProgressBar.Value = 0;
        ModalTitle.Text = "به‌روزرسانی خودکار SnapCam";
        ShowOnly(CheckingPanel);

        var res = await _state.Updater.CheckForUpdatesAsync();
        if (res.ErrorMessage != null)
        {
            ErrorMessageText.Text = res.ErrorMessage;
            ShowOnly(ErrorPanel);
            return;
        }

        if (!res.UpdateAvailable)
        {
            UpToDateVerRun.Text = $"(v{res.CurrentVersion})";
            ShowOnly(UpToDatePanel);
            return;
        }

        _latestUpdate = res;
        ModalTitle.Text = "نسخهٔ جدید SnapCam آماده است";
        CurrentVerChip.Text = $"v{res.CurrentVersion}";
        LatestVerChip.Text = $"v{res.LatestVersion}";
        double sizeMb = res.AssetSizeBytes / (1024.0 * 1024.0);
        AssetMetaText.Text = sizeMb > 0
            ? $"حجم بسته: {sizeMb:0.1} MB · انتشار: {res.PublishedDate}"
            : $"انتشار: {res.PublishedDate}";
        ChangelogText.Text = string.IsNullOrWhiteSpace(res.ReleaseNotes)
            ? "بهبود عملکرد، رفع خطاها و به‌روزرسانی پایداری درایور."
            : res.ReleaseNotes.Trim();

        PrimaryActionText.Text = "دانلود و تأیید SHA-256";
        PrimaryActionBtn.Visibility = Visibility.Visible;
        ShowOnly(UpdateAvailablePanel);
    }

    private async void PrimaryAction_Click(object sender, RoutedEventArgs e)
    {
        if (_verifiedZipPath != null)
        {
            GitHubUpdaterService.LaunchInPlaceUpdateAndExit(_verifiedZipPath);
            System.Windows.Application.Current.Shutdown();
            return;
        }

        if (_latestUpdate == null) return;
        PrimaryActionBtn.IsEnabled = false;
        DownloadLabelText.Text = "در حال دانلود بستهٔ نصب...";

        var progress = new Progress<DownloadProgress>(p =>
        {
            DownloadProgressBar.Value = p.Percent;
            double gotMb = p.BytesReceived / (1024.0 * 1024.0);
            double totMb = p.TotalBytes / (1024.0 * 1024.0);
            DownloadStatsText.Text = $"{p.Percent:0}% · {gotMb:0.1} / {totMb:0.1} MB · {p.SpeedMbps:0.1} MB/s";
        });

        var (ok, localPath, sha256, err) = await _state.Updater.DownloadAndVerifyAsync(_latestUpdate, progress);
        PrimaryActionBtn.IsEnabled = true;

        if (!ok)
        {
            ErrorMessageText.Text = err;
            ShowOnly(ErrorPanel);
            return;
        }

        _verifiedZipPath = localPath;
        _verifiedHash = sha256;
        DownloadProgressBar.Value = 100;
        DownloadLabelText.Text = "دانلود و بررسی امنیتی کامل شد";
        ShaHashText.Text = sha256.Length >= 12 ? $"SHA-256: {sha256[..6]}…{sha256[^6..]}" : $"SHA-256: {sha256}";
        ShaBanner.Visibility = Visibility.Visible;
        PrimaryActionText.Text = "نصب و راه‌اندازی مجدد";
    }

    private void CopySha_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(_verifiedHash))
            System.Windows.Clipboard.SetText(_verifiedHash);
    }

    private void OpenReleasePage_Click(object sender, RoutedEventArgs e)
    {
        string url = _latestUpdate?.HtmlUrl ?? $"https://github.com/{_state.Config.GitHubOwner}/{_state.Config.GitHubRepo}/releases";
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }

    private void AutoCheck_Click(object sender, RoutedEventArgs e)
    {
        _state.Settings.AutoCheckUpdates = AutoCheckBox.IsChecked == true;
        _state.SettingsService.SaveSettings(_state.Settings);
    }

    private async void Recheck_Click(object sender, RoutedEventArgs e) => await RunCheckAsync();
    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
