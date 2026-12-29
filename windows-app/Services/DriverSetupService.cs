using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace SnapCam.Windows.Services;

public sealed record DriverHealthStatus(
    bool IsVirtualCamRegistered,
    bool NeedsDriverRepair,
    string? RegisteredDllPath,
    bool IsFirewallRuleAllowed,
    bool IsAdbAvailable,
    string DllPath,
    string SummaryMessage);

/// <summary>
/// Checks COM registration of SnapCamVirtualCam.dll, Windows Firewall rule on port 8443, and ADB availability.
/// </summary>
public sealed class DriverSetupService
{
    public const string VirtualCamClsid = "{B9F4E8A2-4C61-4E53-9B2D-7F1A2C3D4E5F}";
    public const string FirewallRuleName = "SnapCam Virtual Webcam LAN";

    public string ResolveDllPath()
    {
        string local = Path.Combine(AppContext.BaseDirectory, "SnapCamVirtualCam.dll");
        if (File.Exists(local)) return local;
        string sibling = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "windows-vcam", "SnapCamVirtualCam.dll"));
        return File.Exists(sibling) ? sibling : local;
    }

    public string? RegisteredDllPath()
    {
        try
        {
            using var key = Registry.ClassesRoot.OpenSubKey($@"CLSID\{VirtualCamClsid}\InprocServer32");
            string? path = key?.GetValue(null) as string;
            return string.IsNullOrWhiteSpace(path) ? null : path.Trim().Trim('"');
        }
        catch { return null; }
    }

    private static string NormalizePath(string path)
    {
        try { return Path.GetFullPath(Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'))); }
        catch { return path.Trim().Trim('"'); }
    }

    /// <summary>True only when the registered InprocServer32 DLL is this app's own DLL.
    /// A registration pointing at an old version folder (v1.0.0 while v1.0.2 runs)
    /// counts as not registered and needs repair.</summary>
    public bool IsVirtualCamRegistered()
    {
        string? registered = RegisteredDllPath();
        if (string.IsNullOrWhiteSpace(registered) || !File.Exists(registered)) return false;
        return string.Equals(NormalizePath(registered), NormalizePath(ResolveDllPath()),
            StringComparison.OrdinalIgnoreCase);
    }

    public bool NeedsDriverRepair() => !IsVirtualCamRegistered();

    public async Task<bool> IsFirewallRuleAllowedAsync(int port = 8443, CancellationToken ct = default)
    {
        var (ok, output) = await RunCommandAsync(
            "netsh",
            $"advfirewall firewall show rule name=\"{FirewallRuleName}\"",
            ct);
        return ok && output.Contains("Rule Name:", StringComparison.OrdinalIgnoreCase) && output.Contains(FirewallRuleName, StringComparison.OrdinalIgnoreCase) && output.Contains(port.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    public async Task<(bool Ok, string Message)> RegisterVirtualCamElevatedAsync(CancellationToken ct = default)
    {
        string dllPath = ResolveDllPath();
        if (!File.Exists(dllPath))
            return (false, $"فایل درایور پیدا نشد: {dllPath}");

        try
        {
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = "regsvr32.exe",
                Arguments = $"/s \"{dllPath}\"",
                Verb = "runas",
                UseShellExecute = true,
            });
            if (proc == null) return (false, "اجرای regsvr32 لغو شد.");
            await proc.WaitForExitAsync(ct);
            if (proc.ExitCode != 0)
                return (false, $"ثبت درایور با کد خطای {proc.ExitCode} متوقف شد.");
            return IsVirtualCamRegistered()
                ? (true, "درایور دوربین مجازی نسخه فعلی با موفقیت ثبت و مسیر آن تأیید شد.")
                : (false, $"ثبت انجام شد ولی مسیر رجیستری هنوز با DLL نسخه فعلی یکی نیست: {RegisteredDllPath() ?? "نامشخص"}");
        }
        catch (Exception ex)
        {
            return (false, $"خطا در ثبت درایور: {ex.Message}");
        }
    }

    public async Task<(bool Ok, string Message)> AddFirewallRuleElevatedAsync(int port = 8443, CancellationToken ct = default)
    {
        try
        {
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = "netsh",
                Arguments = $"advfirewall firewall add rule name=\"{FirewallRuleName}\" dir=in action=allow protocol=TCP localport={port} profile=private",
                Verb = "runas",
                UseShellExecute = true,
            });
            if (proc == null) return (false, "افزودن قانون فایروال لغو شد.");
            await proc.WaitForExitAsync(ct);
            return proc.ExitCode == 0
                ? (true, $"پورت {port} در فایروال شبکه خصوصی مجاز شد.")
                : (false, $"افزودن قانون فایروال ناموفق بود (کد {proc.ExitCode}).");
        }
        catch (Exception ex)
        {
            return (false, $"خطا در تنظیم فایروال: {ex.Message}");
        }
    }

    public async Task<DriverHealthStatus> CheckAllAsync(UsbAdbService adb, int port = 8443, CancellationToken ct = default)
    {
        bool dll = IsVirtualCamRegistered();
        bool fw = await IsFirewallRuleAllowedAsync(port, ct);
        bool adbOk = await adb.CheckAdbAvailableAsync(ct);
        int ready = (dll ? 1 : 0) + (fw ? 1 : 0) + (adbOk ? 1 : 0);
        return new DriverHealthStatus(dll, !dll, RegisteredDllPath(), fw, adbOk, ResolveDllPath(), dll ? $"{ready} از ۳ مورد آماده است" : "درایور نیاز به تعمیر دارد: DLL ثبت‌شده با نسخه فعلی یکی نیست");
    }

    private static async Task<(bool Ok, string Output)> RunCommandAsync(string fileName, string args, CancellationToken ct)
    {
        try
        {
            using var proc = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = args,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                }
            };
            proc.Start();
            string stdout = await proc.StandardOutput.ReadToEndAsync(ct);
            await proc.WaitForExitAsync(ct);
            return (proc.ExitCode == 0, stdout);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }
}
