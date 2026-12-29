namespace SnapCam.Windows.Models;

public sealed class AppSettings
{
    public int Width { get; set; } = 1280;
    public int Height { get; set; } = 720;
    public int Fps { get; set; } = 30;
    public int BitrateMbps { get; set; } = 8;
    public bool MirrorHorizontal { get; set; } = false;
    public int RotationDegrees { get; set; } = 0; // 0, 90, 180, 270
    public string VirtualCameraName { get; set; } = "SnapCam Camera";
    public bool AutoReconnect { get; set; } = true;
    public bool AutoCheckUpdates { get; set; } = true;
    public string PreferredMode { get; set; } = "wifi"; // wifi | usb | internet
}
