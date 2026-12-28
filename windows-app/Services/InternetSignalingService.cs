using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SnapCam.Windows.Services;

/// <summary>
/// Ephemeral room-code signaling WebSocket client wired to Cloudflare Worker (Phase 2 WebRTC).
/// </summary>
public sealed class InternetSignalingService : IDisposable
{
    private readonly string _workerUrl;
    private ClientWebSocket? _ws;
    private CancellationTokenSource? _cts;

    public string RoomCode { get; private set; }
    public bool IsConnected => _ws?.State == WebSocketState.Open;

    public event EventHandler<string>? SignalMessageReceived;
    public event EventHandler<string>? LogMessage;

    public InternetSignalingService(string signalingWorkerUrl)
    {
        _workerUrl = signalingWorkerUrl?.Trim() ?? string.Empty;
        RoomCode = GenerateRoomCode();
    }

    public string RegenerateRoomCode()
    {
        RoomCode = GenerateRoomCode();
        LogMessage?.Invoke(this, $"کد اتاق اینترنتی جدید: {RoomCode}");
        return RoomCode;
    }

    public async Task<bool> ConnectAsync(CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_workerUrl) || _workerUrl.Contains("YOUR_SUBDOMAIN", StringComparison.OrdinalIgnoreCase))
        {
            LogMessage?.Invoke(this, "آدرس سرور سیگنالینگ Cloudflare Worker هنوز در appsettings.json تنظیم نشده است.");
            return false;
        }

        _cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _ws = new ClientWebSocket();
        var uri = new Uri($"{_workerUrl.TrimEnd('/')}/ws?room={Uri.EscapeDataString(RoomCode)}&role=windows");
        try
        {
            await _ws.ConnectAsync(uri, _cts.Token);
            LogMessage?.Invoke(this, $"اتصال به سرور سیگنالینگ (اتاق {RoomCode}) برقرار شد.");
            _ = ReceiveLoopAsync(_cts.Token);
            return true;
        }
        catch (Exception ex)
        {
            LogMessage?.Invoke(this, $"خطای اتصال به سرور سیگنالینگ: {ex.Message}");
            return false;
        }
    }

    public async Task SendSignalAsync(object payload, CancellationToken ct = default)
    {
        if (!IsConnected || _ws == null) return;
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(payload);
        await _ws.SendAsync(bytes, WebSocketMessageType.Text, true, ct);
    }

    private async Task ReceiveLoopAsync(CancellationToken ct)
    {
        var buffer = new byte[8192];
        while (_ws?.State == WebSocketState.Open && !ct.IsCancellationRequested)
        {
            try
            {
                var result = await _ws.ReceiveAsync(buffer, ct);
                if (result.MessageType == WebSocketMessageType.Close) break;
                string text = Encoding.UTF8.GetString(buffer, 0, result.Count);
                SignalMessageReceived?.Invoke(this, text);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                LogMessage?.Invoke(this, $"قطع ارتباط سیگنالینگ: {ex.Message}");
                break;
            }
        }
    }

    private static string GenerateRoomCode()
    {
        int num = RandomNumberGenerator.GetInt32(1000, 9999);
        return $"SNP-{num}";
    }

    public void Dispose()
    {
        _cts?.Cancel();
        try { _ws?.Dispose(); } catch { }
        _cts?.Dispose();
    }
}
