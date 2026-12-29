using System.Diagnostics;
using System.Text;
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
            // HKLM explicitly: Frame Server (Local Service) cannot see an
            // HKCU registration, but the merged ClassesRoot view would
            // happily report one as healthy.
            using var key = Registry.LocalMachine.OpenSubKey(
                $@"SOFTWARE\Classes\CLSID\{MfVirtualCamClsid}\InprocServer32");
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
            // Frame Server may hold the installed DLL open; shared read
            // must not make the check fail forever.
            using var sa = new FileStream(a, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            using var sb = new FileStream(b, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            return sha.ComputeHash(sa).SequenceEqual(sha.ComputeHash(sb));
        }
        catch { return false; }
    }

    /// <summary>Version-based freshness: every rebuild changes DLL bytes,
    /// so a hash check forced repair+UAC on every app update. Compare the
    /// file version resource instead; DLLs without version info count as
    /// matching when the registered path is correct (repair still copies
    /// the bundled DLL over).</summary>
    private static bool VersionsMatch(string a, string b)
    {
        try
        {
            string? va = FileVersionInfo.GetVersionInfo(a).FileVersion;
            string? vb = FileVersionInfo.GetVersionInfo(b).FileVersion;
            // Fail closed: native DLLs now carry VERSIONINFO 1.0.3.0, so a
            // missing version means a stale pre-versioning DLL in ProgramData
            // that must be repaired, not silently trusted forever.
            if (string.IsNullOrWhiteSpace(va) || string.IsNullOrWhiteSpace(vb)) return false;
            return string.Equals(va.Trim(), vb.Trim(), StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    /// <summary>True only when the MF CLSID points at the ProgramData copy
    /// and that copy's version matches the bundled DLL.</summary>
    public bool IsMfVirtualCamRegistered()
    {
        string? registered = RegisteredMfDllPath();
        if (string.IsNullOrWhiteSpace(registered) || !File.Exists(registered)) return false;
        if (!string.Equals(NormalizePath(registered), NormalizePath(InstalledMfDllPath()),
                StringComparison.OrdinalIgnoreCase))
            return false;
        string bundled = ResolveMfDllPath();
        return !File.Exists(bundled) || VersionsMatch(bundled, registered);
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
        string mfDir = Path.GetDirectoryName(mfInstalled)!;
        string stamp = Guid.NewGuid().ToString("N");
        string batPath = Path.Combine(Path.GetTempPath(), $"snapcam-repair-{stamp}.bat");
        string logPath = Path.Combine(Path.GetTempPath(), $"snapcam-repair-{stamp}.log");

        try
        {
            // One UAC prompt, but independent steps (no && chain): a locked
            // MF DLL or one failing step must not silently skip the rest.
            // Each step logs STEP|name|errorlevel so the UI can show exactly
            // which step failed. Copy falls back to renaming the locked
            // installed DLL aside, then copying fresh.
            var bat = new StringBuilder();
            bat.AppendLine("@echo off");
            bat.AppendLine("chcp 65001 >nul");
            bat.AppendLine($"regsvr32 /s \"{dllPath}\"");
            bat.AppendLine($"echo STEP^|DirectShow^|%errorlevel%>>\"{logPath}\"");
            if (hasMf)
            {
                bat.AppendLine($"if not exist \"{mfDir}\" mkdir \"{mfDir}\"");
                bat.AppendLine($"echo STEP^|MfMkdir^|%errorlevel%>>\"{logPath}\"");
                bat.AppendLine($"copy /Y \"{mfBundled}\" \"{mfInstalled}\" >nul 2>&1");
                bat.AppendLine("if errorlevel 1 (");
                bat.AppendLine($"  ren \"{mfInstalled}\" \"SnapCamMfVirtualCam.dll.old-{stamp}\" >nul 2>&1");
                bat.AppendLine($"  copy /Y \"{mfBundled}\" \"{mfInstalled}\" >nul 2>&1");
                bat.AppendLine(")");
                bat.AppendLine($"echo STEP^|MfCopy^|%errorlevel%>>\"{logPath}\"");
                bat.AppendLine($"regsvr32 /s \"{mfInstalled}\"");
                bat.AppendLine($"echo STEP^|MfRegister^|%errorlevel%>>\"{logPath}\"");
                // NOTE: no DeviceClasses keys are pre-written here. The old
                // code guessed an instance path (ROOT#MEDIA#SnapCamCamera)
                // that never matches the real SWD instance id, leaving
                // phantom registry entries Frame Server never reads.
                // CustomCaptureSourceClsid is written at runtime by
                // MfVirtualCameraHost after SwDeviceInterfaceRegister
                // returns the real device-interface id.
            }
            await File.WriteAllTextAsync(batPath, bat.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), ct);

            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c \"{batPath}\"",
                Verb = "runas",
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Hidden,
            });
            if (proc == null) return (false, "اجرای ثبت درایور لغو شد.");
            await proc.WaitForExitAsync(ct);

            var steps = new Dictionary<string, int>();
            if (File.Exists(logPath))
            {
                foreach (string line in await File.ReadAllLinesAsync(logPath, ct))
                {
                    string[] parts = line.Trim().Split('|');
                    if (parts.Length == 3 && parts[0] == "STEP" &&
                        int.TryParse(parts[2], out int code))
                        steps[parts[1]] = code;
                }
            }
            string StepFa(string key, string fa) =>
                !steps.TryGetValue(key, out int c) ? $"{fa}: اجرا نشد"
                : c == 0 ? $"{fa}: موفق" : $"{fa}: ناموفق (کد {c})";
            var report = new List<string> { StepFa("DirectShow", "ثبت DirectShow") };
            if (hasMf)
            {
                report.Add(StepFa("MfCopy", "کپی DLL مدیافاندیشن به ProgramData"));
                report.Add(StepFa("MfRegister", "ثبت Media Foundation"));
                
            }
            string stepsText = string.Join("؛ ", report);

            bool dsOk = IsVirtualCamRegistered();
            bool mfOk = hasMf && IsMfVirtualCamRegistered();
            if (dsOk && mfOk)
                return (true, $"تعمیر درایور انجام شد ({stepsText}).");
            return (false,
                $"تعمیر کامل نشد ({stepsText})؛ مسیر ثبت DirectShow: {RegisteredDllPath() ?? "نامشخص"}، Media Foundation: {RegisteredMfDllPath() ?? "نامشخص"}");
        }
        catch (Exception ex)
        {
            return (false, $"خطا در ثبت درایور: {ex.Message}");
        }
        finally
        {
            try { File.Delete(batPath); } catch { }
            try { File.Delete(logPath); } catch { }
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
