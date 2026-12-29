using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using SnapCam.Windows.Models;

namespace SnapCam.Windows.Services;

public sealed record UpdateCheckResult(
    bool UpdateAvailable,
    string CurrentVersion,
    string LatestVersion,
    string TagName,
    string PublishedDate,
    string ReleaseNotes,
    string HtmlUrl,
    string? AssetName,
    string? AssetDownloadUrl,
    long AssetSizeBytes,
    string? ChecksumsDownloadUrl,
    string? ErrorMessage = null);

public sealed record DownloadProgress(long BytesReceived, long TotalBytes, double Percent, double SpeedMbps);

/// <summary>
/// Shared-repo-safe GitHub auto-updater for hamidmohseniir/snapcam.
/// Queries /releases?per_page=20, skips drafts/prereleases, picks the newest release
/// matching windows-v* (or containing snapcam-windows-v*.zip), and verifies SHA-256
/// against windows-SHA256SUMS.txt or SHA256SUMS.txt.
/// </summary>
public sealed class GitHubUpdaterService : IDisposable
{
    private readonly HttpClient _http;
    private readonly AppConfig _config;

    public GitHubUpdaterService(AppConfig config)
    {
        _config = config;
        _http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("SnapCam-Windows", config.CurrentVersion));
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
    }

    public async Task<UpdateCheckResult> CheckForUpdatesAsync(CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_config.GitHubOwner) || string.IsNullOrWhiteSpace(_config.GitHubRepo))
        {
            return new UpdateCheckResult(
                false, _config.CurrentVersion, _config.CurrentVersion, "", "",
                string.Empty, string.Empty, null, null, 0, null,
                "نام مخزن GitHub هنوز در appsettings.json تنظیم نشده است.");
        }

        string apiUrl = $"https://api.github.com/repos/{_config.GitHubOwner}/{_config.GitHubRepo}/releases?per_page=20";
        try
        {
            using var resp = await _http.GetAsync(apiUrl, ct);
            if (!resp.IsSuccessStatusCode)
            {
                return new UpdateCheckResult(
                    false, _config.CurrentVersion, _config.CurrentVersion, "", "",
                    string.Empty, string.Empty, null, null, 0, null,
                    $"خطای پاسخ سرور GitHub (HTTP {(int)resp.StatusCode}).");
            }

            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
            {
                return new UpdateCheckResult(
                    false, _config.CurrentVersion, _config.CurrentVersion, "", "",
                    string.Empty, string.Empty, null, null, 0, null,
                    "پاسخ نامعتبر از API گیت‌هاب دریافت شد.");
            }

            string regexPattern = "^" + Regex.Escape(_config.ReleaseAssetPattern).Replace("\\*", ".*") + "$";
            var assetRegex = new Regex(regexPattern, RegexOptions.IgnoreCase);
            string tagPrefix = string.IsNullOrWhiteSpace(_config.ReleaseTagPrefix) ? "windows-v" : _config.ReleaseTagPrefix;

            JsonElement? bestRelease = null;
            string bestTag = "";
            string bestVersion = _config.CurrentVersion;
            string? bestAssetName = null;
            string? bestAssetUrl = null;
            long bestAssetSize = 0;
            string? bestChecksumsUrl = null;
            bool bestPreferredTag = false;

            foreach (var rel in doc.RootElement.EnumerateArray())
            {
                if (rel.TryGetProperty("draft", out var dEl) && dEl.GetBoolean()) continue;
                if (rel.TryGetProperty("prerelease", out var pEl) && pEl.GetBoolean()) continue;

                string tag = rel.TryGetProperty("tag_name", out var tEl) ? (tEl.GetString() ?? "") : "";
                bool isWindowsTag = tag.StartsWith(tagPrefix, StringComparison.OrdinalIgnoreCase);
                bool isGenericVTag = tag.StartsWith("v", StringComparison.OrdinalIgnoreCase);

                string? assetName = null;
                string? assetUrl = null;
                long assetSize = 0;
                string? winSumsUrl = null;
                string? genericSumsUrl = null;

                if (rel.TryGetProperty("assets", out var assets))
                {
                    foreach (var a in assets.EnumerateArray())
                    {
                        string name = a.GetProperty("name").GetString() ?? "";
                        string dl = a.GetProperty("browser_download_url").GetString() ?? "";
                        long size = a.TryGetProperty("size", out var sEl) ? sEl.GetInt64() : 0;

                        if (string.Equals(name, "windows-SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase))
                            winSumsUrl = dl;
                        else if (string.Equals(name, "SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase))
                            genericSumsUrl = dl;
                        else if (assetUrl == null && assetRegex.IsMatch(name))
                        {
                            assetName = name;
                            assetUrl = dl;
                            assetSize = size;
                        }
                    }
                }

                // Skip Android or unrelated releases with no Windows zip asset
                if (!isWindowsTag && !(isGenericVTag && assetUrl != null)) continue;

                string version = ExtractVersion(tag, tagPrefix);
                if (bestRelease == null ||
                    (isWindowsTag && !bestPreferredTag) ||
                    (isWindowsTag == bestPreferredTag && CompareSemVer(version, bestVersion) > 0))
                {
                    bestRelease = rel;
                    bestTag = tag;
                    bestVersion = version;
                    bestAssetName = assetName;
                    bestAssetUrl = assetUrl;
                    bestAssetSize = assetSize;
                    bestChecksumsUrl = winSumsUrl ?? genericSumsUrl;
                    bestPreferredTag = isWindowsTag;
                }
            }

            if (bestRelease == null)
            {
                return new UpdateCheckResult(
                    false, _config.CurrentVersion, _config.CurrentVersion, "", "",
                    string.Empty, $"https://github.com/{_config.GitHubOwner}/{_config.GitHubRepo}/releases",
                    null, null, 0, null);
            }

            var br = bestRelease.Value;
            string notes = br.TryGetProperty("body", out var bodyEl) ? (bodyEl.GetString() ?? "") : "";
            string htmlUrl = br.TryGetProperty("html_url", out var urlEl)
                ? (urlEl.GetString() ?? $"https://github.com/{_config.GitHubOwner}/{_config.GitHubRepo}/releases")
                : $"https://github.com/{_config.GitHubOwner}/{_config.GitHubRepo}/releases";
            string published = br.TryGetProperty("published_at", out var pubEl)
                ? (pubEl.GetString()?.Split('T')[0] ?? "")
                : "";

            bool isNewer = CompareSemVer(bestVersion, _config.CurrentVersion) > 0;
            return new UpdateCheckResult(
                isNewer, _config.CurrentVersion, bestVersion, bestTag, published,
                notes, htmlUrl, bestAssetName, bestAssetUrl, bestAssetSize, bestChecksumsUrl);
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(
                false, _config.CurrentVersion, _config.CurrentVersion, "", "",
                string.Empty, string.Empty, null, null, 0, null,
                $"اتصال به GitHub برقرار نشد: {ex.Message}");
        }
    }

    public async Task<(bool Ok, string LocalFilePath, string ActualSha256, string Error)> DownloadAndVerifyAsync(
        UpdateCheckResult update,
        IProgress<DownloadProgress>? progress = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(update.AssetDownloadUrl) || string.IsNullOrWhiteSpace(update.AssetName))
            return (false, "", "", "فایل نصاب مناسب در انتشار GitHub یافت نشد.");

        if (string.IsNullOrWhiteSpace(update.ChecksumsDownloadUrl))
            return (false, "", "", "فایل چک‌سام SHA-256 در انتشار یافت نشد؛ به‌روزرسانی لغو شد.");
        if (!Uri.TryCreate(update.AssetDownloadUrl, UriKind.Absolute, out var assetUri) ||
            assetUri.Scheme != Uri.UriSchemeHttps ||
            !string.Equals(assetUri.Host, "github.com", StringComparison.OrdinalIgnoreCase))
            return (false, "", "", "آدرس دانلود به‌روزرسانی معتبر نیست.");
        string safeAssetName = Path.GetFileName(update.AssetName);
        string safeVersion = Regex.Replace(update.LatestVersion, @"[^A-Za-z0-9._-]", "_");
        string stageDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SnapCam", "updates", safeVersion);
        Directory.CreateDirectory(stageDir);
        string destFile = Path.Combine(stageDir, safeAssetName);

        var sw = Stopwatch.StartNew();
        using (var resp = await _http.GetAsync(update.AssetDownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            resp.EnsureSuccessStatusCode();
            long total = resp.Content.Headers.ContentLength ?? update.AssetSizeBytes;
            await using var src = await resp.Content.ReadAsStreamAsync(ct);
            await using var dst = File.Create(destFile);

            var buffer = new byte[81920];
            long received = 0;
            int read;
            while ((read = await src.ReadAsync(buffer, ct)) > 0)
            {
                await dst.WriteAsync(buffer.AsMemory(0, read), ct);
                received += read;
                double pct = total > 0 ? Math.Min(100.0, received * 100.0 / total) : 0.0;
                double speedMbps = sw.Elapsed.TotalSeconds > 0.1
                    ? (received / (1024.0 * 1024.0)) / sw.Elapsed.TotalSeconds
                    : 0.0;
                progress?.Report(new DownloadProgress(received, total, pct, speedMbps));
            }
        }

        string actualHash;
        await using (var fs = File.OpenRead(destFile))
        {
            byte[] hash = await SHA256.HashDataAsync(fs, ct);
            actualHash = Convert.ToHexString(hash).ToLowerInvariant();
        }

        {
            string sumsText = await _http.GetStringAsync(update.ChecksumsDownloadUrl, ct);
            string? expectedHash = ParseExpectedHash(sumsText, safeAssetName);
            if (expectedHash == null)
                return (false, destFile, actualHash, "هش فایل در فایل چک‌سام یافت نشد.");
            if (!string.Equals(expectedHash, actualHash, StringComparison.OrdinalIgnoreCase))
            {
                try { File.Delete(destFile); } catch { }
                return (false, "", actualHash, "عدم تطابق امضای SHA-256! فایل دانلودشده حذف شد.");
            }
        }

        return (true, destFile, actualHash, "");
    }

    public static void LaunchInPlaceUpdateAndExit(string downloadedZipPath)
    {
        string appDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
        string exePath = Environment.ProcessPath ?? Path.Combine(appDir, "SnapCam.exe");
        string scriptPath = Path.Combine(Path.GetDirectoryName(downloadedZipPath)!, "apply-update.cmd");
        int pid = Environment.ProcessId;

        string script = string.Join("\r\n",
            "@echo off",
            "chcp 65001 >nul",
            "setlocal",
            "set \"TRIES=0\"",
            $"set \"PID={pid}\"",
            $"set \"ZIP={downloadedZipPath}\"",
            $"set \"APPDIR={appDir}\"",
            $"set \"EXE={exePath}\"",
            ":waitloop",
            "tasklist /FI \"PID eq %PID%\" /NH 2>NUL | findstr /R /C:\" %PID% \" >NUL",
            "if \"%ERRORLEVEL%\"==\"0\" ( set /a TRIES+=1 & if %TRIES% LSS 60 ( timeout /t 1 /nobreak >NUL & goto waitloop ) )",
            "powershell -NoProfile -ExecutionPolicy Bypass -Command \"Expand-Archive -Path '%ZIP%' -DestinationPath '%APPDIR%' -Force\"",
            "start \"\" \"%EXE%\"",
            "endlocal",
            "exit /b 0"
        );
        File.WriteAllText(scriptPath, script, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

        Process.Start(new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = $"/c \"{scriptPath}\"",
            UseShellExecute = false,
            CreateNoWindow = true,
        });
    }

    private static string ExtractVersion(string tag, string tagPrefix)
    {
        if (tag.StartsWith(tagPrefix, StringComparison.OrdinalIgnoreCase))
            return tag[tagPrefix.Length..].TrimStart('v', 'V');
        var m = Regex.Match(tag, @"(\d+\.\d+\.\d+(?:[-+][A-Za-z0-9.]+)?)");
        return m.Success ? m.Groups[1].Value : tag.TrimStart('v', 'V');
    }

    private static string? ParseExpectedHash(string sumsText, string assetName)
    {
        foreach (var raw in sumsText.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = raw.Split(new[] { ' ', '\t', '*' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2 && parts[^1].EndsWith(assetName, StringComparison.OrdinalIgnoreCase))
                return parts[0].Trim().ToLowerInvariant();
        }
        return null;
    }

    public static int CompareSemVer(string a, string b)
    {
        var pa = a.Split('-')[0].Split('.').Select(s => int.TryParse(s, out int n) ? n : 0).ToArray();
        var pb = b.Split('-')[0].Split('.').Select(s => int.TryParse(s, out int n) ? n : 0).ToArray();
        int len = Math.Max(pa.Length, pb.Length);
        for (int i = 0; i < len; i++)
        {
            int va = i < pa.Length ? pa[i] : 0;
            int vb = i < pb.Length ? pb[i] : 0;
            if (va != vb) return va.CompareTo(vb);
        }
        return 0;
    }

    public void Dispose() => _http.Dispose();
}
