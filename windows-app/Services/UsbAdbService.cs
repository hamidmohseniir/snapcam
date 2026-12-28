using System.Diagnostics;
using System.Text.RegularExpressions;

namespace SnapCam.Windows.Services;

public sealed record AdbDeviceInfo(string Serial, string State);

/// <summary>
/// Manages USB ADB detection and port forwarding tunnel (adb forward / reverse).
/// </summary>
public sealed class UsbAdbService : IDisposable
{
    private CancellationTokenSource? _monitorCts;
    private string? _lastDeviceSerial;

    public bool IsAdbAvailable { get; private set; }
    public string? ConnectedDeviceSerial => _lastDeviceSerial;

    public event EventHandler<AdbDeviceInfo?>? DeviceStateChanged;
    public event EventHandler<string>? LogMessage;

    public async Task<bool> CheckAdbAvailableAsync(CancellationToken ct = default)
    {
        var (ok, _) = await RunAdbAsync(new[] { "version" }, ct);
        IsAdbAvailable = ok;
        return ok;
    }

    public async Task<IReadOnlyList<AdbDeviceInfo>> ListDevicesAsync(CancellationToken ct = default)
    {
        var (ok, output) = await RunAdbAsync(new[] { "devices" }, ct);
        IsAdbAvailable = ok;
        var list = new List<AdbDeviceInfo>();
        if (!ok) return list;

        foreach (var raw in output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (raw.StartsWith("List of devices", StringComparison.OrdinalIgnoreCase)) continue;
            var parts = raw.Split('\t', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length >= 2)
                list.Add(new AdbDeviceInfo(parts[0], parts[1]));
        }
        return list;
    }

    public async Task<bool> SetupReverseTunnelAsync(int port = 8443, string? serial = null, CancellationToken ct = default)
    {
        if (!IsValidPort(port) || !IsValidSerial(serial)) return false;
        var args = new List<string>();
        if (!string.IsNullOrWhiteSpace(serial)) { args.Add("-s"); args.Add(serial); }
        args.AddRange(new[] { "reverse", $"tcp:{port}", $"tcp:{port}" });
        var (ok, output) = await RunAdbAsync(args, ct);
        LogMessage?.Invoke(this, ok
            ? $"تونل معکوس USB (پورت {port}) فعال شد."
            : $"راه‌اندازی تونل USB ناموفق بود: {output.Trim()}");
        return ok;
    }

    public async Task<bool> SetupForwardTunnelAsync(int localPort = 8443, int remotePort = 8443, string? serial = null, CancellationToken ct = default)
    {
        if (!IsValidPort(localPort) || !IsValidPort(remotePort) || !IsValidSerial(serial)) return false;
        var args = new List<string>();
        if (!string.IsNullOrWhiteSpace(serial)) { args.Add("-s"); args.Add(serial); }
        args.AddRange(new[] { "forward", $"tcp:{localPort}", $"tcp:{remotePort}" });
        var (ok, output) = await RunAdbAsync(args, ct);
        LogMessage?.Invoke(this, ok
            ? $"تونل فوروارد USB (پورت {localPort}→{remotePort}) فعال شد."
            : $"راه‌اندازی فوروارد USB ناموفق بود: {output.Trim()}");
        return ok;
    }

    public void StartMonitoring(int intervalMs = 2500)
    {
        if (_monitorCts != null) return;
        _monitorCts = new CancellationTokenSource();
        var ct = _monitorCts.Token;
        _ = Task.Run(async () =>
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    var devices = await ListDevicesAsync(ct);
                    var active = devices.FirstOrDefault(d => d.State == "device");
                    if (active?.Serial != _lastDeviceSerial)
                    {
                        _lastDeviceSerial = active?.Serial;
                        DeviceStateChanged?.Invoke(this, active);
                    }
                    await Task.Delay(intervalMs, ct);
                }
                catch (OperationCanceledException) { break; }
                catch { await Task.Delay(intervalMs, ct); }
            }
        }, ct);
    }

    private static bool IsValidPort(int port) => port is >= 1 and <= 65535;
    private static bool IsValidSerial(string? serial) =>
        string.IsNullOrWhiteSpace(serial) || Regex.IsMatch(serial, @"^[A-Za-z0-9._:-]+$");

    private static async Task<(bool Ok, string Output)> RunAdbAsync(IReadOnlyList<string> args, CancellationToken ct)
    {
        try
        {
            using var proc = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "adb",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                }
            };
            foreach (string a in args) proc.StartInfo.ArgumentList.Add(a);
            proc.Start();
            string stdout = await proc.StandardOutput.ReadToEndAsync(ct);
            string stderr = await proc.StandardError.ReadToEndAsync(ct);
            await proc.WaitForExitAsync(ct);
            return (proc.ExitCode == 0, string.IsNullOrWhiteSpace(stdout) ? stderr : stdout);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public void Dispose()
    {
        _monitorCts?.Cancel();
        _monitorCts?.Dispose();
    }
}
