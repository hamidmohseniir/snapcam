using System.IO;

namespace SnapCam.Windows.Services;

/// <summary>
/// Append-only crash/diagnostic log at %LOCALAPPDATA%/SnapCam/crash.log.
/// Never throws; safe to call from any thread, including exception handlers.
/// </summary>
public static class CrashLog
{
    private static readonly object Lock = new();

    public static string LogPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SnapCam", "crash.log");

    public static void Write(string source, string message, Exception? ex = null)
    {
        try
        {
            lock (Lock)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
                string line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] [{source}] {message}" +
                              (ex != null ? $"{Environment.NewLine}{ex}" : "") +
                              Environment.NewLine;
                File.AppendAllText(LogPath, line);
            }
        }
        catch { /* logging must never crash the app */ }
    }
}
