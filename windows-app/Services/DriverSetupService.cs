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
    string SummaryMessage,
    bool IsMfVirtualCamRegistered = false,
    string? RegisteredMfDllPath = null);

/// <summary>
/// Checks COM registration of SnapCamVirtualCam.dll, Windows Firewall rule on port 8443, and ADB availability.
/// </summary>
public sealed class DriverSetupService
{
    public const string VirtualCamClsid = "{B9F4E8A2-4C61-4E53-9B2D-7F1A2C3D4E5F}";
    public const string MfVirtualCamClsid = "{C7A3E5B1-9D24-4F68-A1B2-3C4D5E6F7A8B}";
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


    /// <summary>Bundled MF DLL next to the app (source for the ProgramData copy).</summary>
    public string ResolveMfDllPath()
    {
        string local = Path.Combine(AppContext.BaseDirectory, "SnapCamMfVirtualCam.dll");
        if (File.Exists(local)) return local;
        string sibling = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "windows-vcam-mf", "SnapCamMfVirtualCam.dll"));
        return File.Exists(sibling) ? sibling : local;
    }

    /// <summary>Frame Server (Local Service, session 0) cannot load DLLs from
    /// the user profile, so the MF DLL is installed under ProgramData.</summary>
    public string InstalledMfDllPath() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "SnapCam", "SnapCamMfVirtualCam.dll");

    public string? RegisteredMfDllPath()
    {
        try
        {
            using var key = Registry.ClassesRoot.OpenSubKey($@"CLSID\{MfVirtualCamClsid}\InprocServer32");
            string? path = key?.GetValue(null) as string;
            return string.IsNullOrWhiteSpace(path) ? null : path.Trim().Trim('"');
        }
        catch { return null; }
    }

    private static bool FilesIdentical(string a, string b)
    {
        try
        {
            var fa = new FileInfo(a);
            var fb = new FileInfo(b);
            if (!fa.Exists || !fb.Exists || fa.Length != fb.Length) return false;
            using var sha = System.Security.Cryptography.SHA256.Create();
            using var sa = File.OpenRead(a);
            using var sb = File.OpenRead(b);
            return sha.ComputeHash(sa).SequenceEqual(sha.ComputeHash(sb));
        }
        catch { return false; }
    }

    /// <summary>True only when the MF CLSID points at the ProgramData copy and
    /// that copy is byte-identical to the bundled DLL of this version.</summary>
    public bool IsMfVirtualCamRegistered()
    {
        string? registered = RegisteredMfDllPath();
        if (string.IsNullOrWhiteSpace(registered) || !File.Exists(registered)) return false;
        if (!string.Equals(NormalizePath(registered), NormalizePath(InstalledMfDllPath()),
                StringComparison.OrdinalIgnoreCase))
            return false;
        string bundled = ResolveMfDllPath();
        return !File.Exists(bundled) || FilesIdentical(bundled, registered);
    }

    public bool NeedsDriverRepair() => !IsVirtualCamRegistered() || !IsMfVirtualCamRegistered();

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
        string mfBundled = ResolveMfDllPath();
        string mfInstalled = InstalledMfDllPath();
        bool hasMf = File.Exists(mfBundled);

        try
        {
            // One UAC prompt: register DirectShow DLL, copy MF DLL to
            // ProgramData (Frame Server cannot load from the user profile)
            // and register it machine-wide.
            string command = $"regsvr32 /s \"{dllPath}\"";
            if (hasMf)
            {
                string mfDir = Path.GetDirectoryName(mfInstalled)!;
                command += $" && if not exist \"{mfDir}\" mkdir \"{mfDir}\"" +
                           $" && copy /Y \"{mfBundled}\" \"{mfInstalled}\" >nul" +
                           $" && regsvr32 /s \"{mfInstalled}\"";
            }
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c {command}",
                Verb = "runas",
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Hidden,
            });
            if (proc == null) return (false, "اجرای ثبت درایور لغو شد.");
            await proc.WaitForExitAsync(ct);
            if (proc.ExitCode != 0)
                return (false, $"ثبت درایور با کد خطای {proc.ExitCode} متوقف شد.");
            bool dsOk = IsVirtualCamRegistered();
            bool mfOk = !hasMf || IsMfVirtualCamRegistered();
            if (dsOk && mfOk)
                return (true, hasMf
                    ? "هر دو درایور دوربین مجازی (OBS/Chrome و Windows Camera) ثبت و مسیرشان تأیید شد. SnapCam را یک‌بار ببندید و باز کنید."
                    : "درایور دوربین مجازی نسخه فعلی با موفقیت ثبت و مسیر آن تأیید شد.");
            return (false,
                $"ثبت انجام شد ولی تأیید مسیر کامل نشد؛ DirectShow: {RegisteredDllPath() ?? "نامشخص"}، Media Foundation: {RegisteredMfDllPath() ?? "نامشخص"}");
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
        bool mf = IsMfVirtualCamRegistered();
        bool fw = await IsFirewallRuleAllowedAsync(port, ct);
        bool adbOk = await adb.CheckAdbAvailableAsync(ct);
        int ready = (dll ? 1 : 0) + (mf ? 1 : 0) + (fw ? 1 : 0) + (adbOk ? 1 : 0);
        bool driversOk = dll && mf;
        return new DriverHealthStatus(dll, !driversOk, RegisteredDllPath(), fw, adbOk, ResolveDllPath(),
            driversOk ? $"{ready} از ۴ مورد آماده است"
                      : "درایور نیاز به تعمیر دارد: DLL ثبت‌شده با نسخه فعلی یکی نیست",
            mf, RegisteredMfDllPath());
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
