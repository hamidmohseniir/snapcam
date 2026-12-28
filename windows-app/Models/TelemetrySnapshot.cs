namespace SnapCam.Windows.Models;

public sealed record TelemetrySnapshot(
    double Fps,
    double LatencyMs,
    double BitrateMbps,
    double PacketLossPercent,
    int Width,
    int Height,
    double[] LatencyHistory30s);
