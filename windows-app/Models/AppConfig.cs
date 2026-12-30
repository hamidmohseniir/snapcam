namespace SnapCam.Windows.Models;

public sealed class AppConfig
{
    public string GitHubOwner { get; set; } = "hamidmohseniir";
    public string GitHubRepo { get; set; } = "snapcam";
    public string ReleaseTagPrefix { get; set; } = "windows-v";
    public string ReleaseAssetPattern { get; set; } = "snapcam-windows-v*.zip";
    public string SignalingWorkerUrl { get; set; } = "wss://snapcam-signaling.YOUR_SUBDOMAIN.workers.dev";
    public int DefaultPort { get; set; } = 8443;
    public string VirtualCameraName { get; set; } = "SnapCam Camera";
    public string CurrentVersion { get; set; } = "1.0.7";
    public bool CheckUpdatesOnStartup { get; set; } = true;
}
