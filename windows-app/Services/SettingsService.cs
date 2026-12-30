using System.IO;
using System.Text.Json;
using SnapCam.Windows.Models;

namespace SnapCam.Windows.Services;

/// <summary>
/// Persists user settings under %LOCALAPPDATA%\SnapCam\settings.json and loads appsettings.json.
/// </summary>
public sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    public string SettingsFilePath { get; }

    public SettingsService()
    {
        string dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SnapCam");
        Directory.CreateDirectory(dir);
        SettingsFilePath = Path.Combine(dir, "settings.json");
    }

    public AppConfig LoadAppConfig()
    {
        try
        {
            string path = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
            if (File.Exists(path))
            {
                var cfg = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(path), JsonOpts);
                if (cfg != null)
                {
                    if (cfg.DefaultPort is < 1024 or > 65535) cfg.DefaultPort = 8443;
                    if (string.IsNullOrWhiteSpace(cfg.CurrentVersion)) cfg.CurrentVersion = "1.0.5";
                    return cfg;
                }
            }
        }
        catch { /* fallback to defaults */ }
        return new AppConfig();
    }

    public AppSettings LoadSettings()
    {
        try
        {
            if (File.Exists(SettingsFilePath))
            {
                var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsFilePath), JsonOpts);
                if (settings != null) return settings;
            }
        }
        catch { /* fallback to defaults */ }
        return new AppSettings();
    }

    public void SaveSettings(AppSettings settings)
    {
        // Atomic: a crash mid-write must not corrupt settings.json.
        string tmp = SettingsFilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(settings, JsonOpts));
        File.Move(tmp, SettingsFilePath, overwrite: true);
    }
}
