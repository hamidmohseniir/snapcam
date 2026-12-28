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
                if (cfg != null) return cfg;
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
        File.WriteAllText(SettingsFilePath, JsonSerializer.Serialize(settings, JsonOpts));
    }
}
