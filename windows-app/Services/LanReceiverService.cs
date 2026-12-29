using System.Buffers.Binary;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SnapCam.Windows.Models;

namespace SnapCam.Windows.Services;

/// <summary>
/// Wi-Fi LAN TCP framing + JSON control server.
/// Frame wire format: [1 byte type: 0x01=JSON control, 0x02=raw frame][4 byte BE length][payload].
/// </summary>
public sealed class LanReceiverService : IDisposable
{
    public const byte PacketTypeControl = 0x01;
    public const byte PacketTypeFrame = 0x02;

    private TcpListener? _listener;
    private TcpClient? _client;
    private NetworkStream? _stream;
    private CancellationTokenSource? _cts;
    private readonly int _port;
    private bool _authenticated;
    private long _framePacketsReceived;
    private DateTime _lastActivityUtc = DateTime.MinValue;
    private CancellationTokenSource? _clientCts;
    private static readonly TimeSpan HeartbeatTimeout = TimeSpan.FromSeconds(12);
    private readonly SemaphoreSlim _sendLock = new(1, 1);

    public string PairingToken { get; private set; }
    public string LocalIpAddress { get; private set; }
    public int Port => _port;
    public bool IsListening { get; private set; }
    public bool IsClientConnected => _client?.Connected == true;

    public event EventHandler<string>? LogMessage;
    public event EventHandler<ControlEnvelope>? ControlReceived;
    public event EventHandler<ReadOnlyMemory<byte>>? FramePacketReceived;
    public event EventHandler<bool>? ConnectionStateChanged;
    public event EventHandler? ListeningChanged;

    public LanReceiverService(int port = 8443)
    {
        _port = port;
        PairingToken = GenerateToken();
        LocalIpAddress = DetectPrimaryLocalIp();
    }

    public string RegenerateToken()
    {
        PairingToken = GenerateToken();
        LocalIpAddress = DetectPrimaryLocalIp();
        LogMessage?.Invoke(this, "کد جفت‌سازی جدید ایجاد شد.");
        return BuildQrPayload();
    }

    public string BuildQrPayload()
    {
        var payload = new
        {
            v = 1,
            mode = "wifi",
            host = LocalIpAddress,
            port = _port,
            token = PairingToken,
            name = Environment.MachineName,
        };
        return JsonSerializer.Serialize(payload);
    }

    public void Start()
    {
        if (IsListening) return;
        _cts ??= new CancellationTokenSource();
        if (TryStartListener()) return;
        // ExclusiveAddressUse (no ReuseAddress: on Windows reuse lets
        // another process bind the same port and intercept the phone
        // stream) also fails while the previous run's accepted socket is
        // still in TIME_WAIT. Giving up here left the QR on screen with
        // nothing listening behind it -- scanning it produced no image
        // and no visible error. Retry in the background until the port
        // frees (TIME_WAIT is bounded) instead of dying silently.
        LogMessage?.Invoke(this,
            $"پورت {_port} هنوز آزاد نشده است؛ شنود شبکه محلی به‌صورت خودکار دوباره تلاش می‌شود.");
        _ = RetryStartAsync(_cts.Token);
    }

    private bool TryStartListener()
    {
        var listener = new TcpListener(IPAddress.Any, _port);
        listener.Server.ExclusiveAddressUse = true;
        try
        {
            listener.Start();
        }
        catch (SocketException ex) when (ex.SocketErrorCode == SocketError.AddressAlreadyInUse)
        {
            try { listener.Stop(); } catch { }
            IsListening = false;
            return false;
        }
        _listener = listener;
        IsListening = true;
        LogMessage?.Invoke(this, $"شنود شبکه محلی روی پورت {_port} آغاز شد.");
        ListeningChanged?.Invoke(this, EventArgs.Empty);
        _ = AcceptLoopAsync(_cts!.Token);
        return true;
    }

    private async Task RetryStartAsync(CancellationToken ct)
    {
        // ~2 minutes of retries covers TIME_WAIT; after that the port is
        // genuinely held by another process and the log says so.
        for (int attempt = 0; attempt < 60 && !ct.IsCancellationRequested; attempt++)
        {
            try { await Task.Delay(2000, ct); }
            catch (OperationCanceledException) { return; }
            if (IsListening) return;
            try
            {
                if (TryStartListener()) return;
            }
            catch (Exception ex)
            {
                LogMessage?.Invoke(this, $"خطا در راه‌اندازی شنود LAN: {ex.Message}");
                return;
            }
        }
        if (!IsListening && !ct.IsCancellationRequested)
            LogMessage?.Invoke(this,
                $"پورت {_port} همچنان در حال استفاده است؛ احتمالاً نمونه دیگری از SnapCam در حال اجراست. آن را ببندید و برنامه را دوباره اجرا کنید.");
    }

    public async Task SendControlAsync(ControlEnvelope envelope, CancellationToken ct = default)
    {
        if (_stream == null || !IsClientConnected) return;
        envelope.RequestId ??= Guid.NewGuid().ToString();
        envelope.Token = PairingToken;
        envelope.TimestampMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(envelope);
        byte[] header = new byte[5];
        header[0] = PacketTypeControl;
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(1, 4), json.Length);
        await _sendLock.WaitAsync(ct);
        try
        {
            await _stream.WriteAsync(header, ct);
            await _stream.WriteAsync(json, ct);
            await _stream.FlushAsync(ct);
        }
        finally { _sendLock.Release(); }
    }

    /// <summary>
    /// Disconnect the phone. When <paramref name="sendNotice"/> is true (user
    /// pressed disconnect, receiver stopping, app closing) a token-bearing
    /// "disconnect" control message is sent first so Android immediately
    /// stops streaming instead of auto-reconnecting. Internal cleanup after
    /// EOF / a remote disconnect passes false to avoid echoing it back.
    /// </summary>
    public void DisconnectClient(bool sendNotice = false, string reason = "windows_disconnect")
    {
        if (sendNotice && _authenticated && _stream != null)
        {
            try
            {
                var envelope = new ControlEnvelope
                {
                    Type = ControlMessageTypes.Disconnect,
                    Payload = JsonSerializer.SerializeToElement(new { reason }),
                };
                // Best effort with a short cap so app shutdown never hangs.
                SendControlAsync(envelope).Wait(TimeSpan.FromMilliseconds(750));
            }
            catch { /* phone may already be gone; socket close still syncs it */ }
        }
        try { _clientCts?.Cancel(); } catch { }
        try { _stream?.Dispose(); } catch { }
        try { _client?.Dispose(); } catch { }
        bool wasAuthenticated = _authenticated;
        _authenticated = false;
        _stream = null;
        _client = null;
        if (wasAuthenticated) ConnectionStateChanged?.Invoke(this, false);
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _listener != null)
        {
            try
            {
                var client = await _listener.AcceptTcpClientAsync(ct);
                DisconnectClient(sendNotice: true, reason: "replaced_by_new_connection");
                client.NoDelay = true;
                _client = client;
                _stream = client.GetStream();
                LogMessage?.Invoke(this, $"درخواست اتصال از {client.Client.RemoteEndPoint}");
                _clientCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                _ = HeartbeatWatchdogAsync(_clientCts.Token);
                await ReadClientLoopAsync(_stream, _clientCts.Token);
            }
            catch (OperationCanceledException)
            {
                // Per-client cancellation (user/remote disconnect) must not
                // stop the listener: only receiver shutdown ends the loop,
                // so reconnecting after either-side disconnect works.
                if (ct.IsCancellationRequested) break;
                DisconnectClient();
            }
            catch (Exception ex) when (ex is System.IO.IOException or System.Net.Sockets.SocketException or ObjectDisposedException)
            {
                // Normal phone disconnect / socket close is not an error.
                LogMessage?.Invoke(this, "اتصال گوشی به‌صورت عادی قطع شد.");
                DisconnectClient();
            }
            catch (Exception ex)
            {
                LogMessage?.Invoke(this, $"خطای اتصال LAN: {ex.Message}");
                DisconnectClient();
            }
        }
    }

    private async Task ReadClientLoopAsync(NetworkStream stream, CancellationToken ct)
    {
        byte[] header = new byte[5];
        while (!ct.IsCancellationRequested)
        {
            if (!await ReadExactAsync(stream, header, ct)) break;
            byte type = header[0];
            int length = BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(1, 4));
            if (length <= 0 || length > 16 * 1024 * 1024)
            {
                LogMessage?.Invoke(this, "بسته نامعتبر دریافت شد؛ اتصال بسته می‌شود.");
                break;
            }

            byte[] payload = new byte[length];
            if (!await ReadExactAsync(stream, payload, ct)) break;
            _lastActivityUtc = DateTime.UtcNow;

            if (type == PacketTypeControl)
            {
                if (length > 64 * 1024) break;
                ControlEnvelope? envelope;
                try { envelope = JsonSerializer.Deserialize<ControlEnvelope>(payload); }
                catch (JsonException) { break; }
                if (envelope == null || !TokenMatches(envelope.Token))
                {
                    LogMessage?.Invoke(this, "اتصال بدون توکن جفت‌سازی معتبر رد شد.");
                    break;
                }
                if (!_authenticated)
                {
                    _authenticated = true;
                    _framePacketsReceived = 0;
                    _lastActivityUtc = DateTime.UtcNow;
                    ConnectionStateChanged?.Invoke(this, true);
                    await SendControlAsync(new ControlEnvelope { Type = ControlMessageTypes.Auth });
                }
                if (envelope.Type == ControlMessageTypes.Disconnect)
                {
                    // Android user ended the session: clear connected state
                    // immediately (preview placeholder + consumer flags via
                    // ConnectionStateChanged) and log it as a normal end.
                    LogMessage?.Invoke(this, "گوشی اتصال را به‌صورت عادی پایان داد.");
                    break;
                }
                ControlReceived?.Invoke(this, envelope);
            }
            else if (type == PacketTypeFrame)
            {
                if (!_authenticated)
                {
                    LogMessage?.Invoke(this, "فریم پیش از احراز هویت رد شد.");
                    break;
                }
                _framePacketsReceived++;
                if (_framePacketsReceived == 1 || _framePacketsReceived == 30)
                {
                    string head = Convert.ToHexString(payload.AsSpan(0, Math.Min(8, payload.Length)));
                    LogMessage?.Invoke(this, $"بسته فریم #{_framePacketsReceived} دریافت شد: type=0x02، {payload.Length} بایت، شروع={head}");
                }
                FramePacketReceived?.Invoke(this, payload);
            }
            else break;
        }
        DisconnectClient();
    }

    // If no frame/control (Android pings every 4s) arrives for 12s the
    // phone is gone (Wi-Fi drop, app killed): mark disconnected so the UI
    // and virtual camera do not stay "live" forever. Also ping the phone
    // every 4s so Android can apply the same timeout when paused.
    private async Task HeartbeatWatchdogAsync(CancellationToken ct)
    {
        int tick = 0;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await Task.Delay(2000, ct);
                if (!_authenticated)
                {
                    // An idle unauthenticated client must not block the
                    // single accept loop (and the real phone) forever.
                    if (++tick >= 5)
                    {
                        LogMessage?.Invoke(this, "اتصال بدون احراز هویت به دلیل مهلت بسته شد.");
                        DisconnectClient();
                        break;
                    }
                    continue;
                }
                if (++tick % 2 == 0)
                {
                    try { await SendControlAsync(new ControlEnvelope { Type = ControlMessageTypes.Ping }, ct); }
                    catch { /* read loop / timeout will clean up */ }
                }
                if (DateTime.UtcNow - _lastActivityUtc > HeartbeatTimeout)
                {
                    LogMessage?.Invoke(this, "قطع اتصال گوشی به دلیل نبود پاسخ (heartbeat) تشخیص داده شد.");
                    DisconnectClient(sendNotice: true, reason: "heartbeat_timeout");
                    break;
                }
            }
        }
        catch (OperationCanceledException) { }
    }

    private bool TokenMatches(string? supplied)
    {
        if (string.IsNullOrEmpty(supplied)) return false;
        byte[] a = Encoding.UTF8.GetBytes(supplied);
        byte[] b = Encoding.UTF8.GetBytes(PairingToken);
        return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
    }

    private static async Task<bool> ReadExactAsync(NetworkStream stream, byte[] buffer, CancellationToken ct)
    {
        int offset = 0;
        while (offset < buffer.Length)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(offset, buffer.Length - offset), ct);
            if (read == 0) return false;
            offset += read;
        }
        return true;
    }

    private static string GenerateToken()
    {
        Span<byte> bytes = stackalloc byte[12];
        RandomNumberGenerator.Fill(bytes);
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    public static string DetectPrimaryLocalIp()
    {
        try
        {
            string? best = null; int bestScore = int.MinValue;
            string[] bad = { "vpn", "virtual", "vmware", "hyper-v", "wsl", "tap", "tun", "mlm", "loopback", "docker" };
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                var props = ni.GetIPProperties();
                bool hasGateway = props.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));
                string name = (ni.Name + " " + ni.Description).ToLowerInvariant();
                foreach (var addr in props.UnicastAddresses)
                {
                    if (addr.Address.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(addr.Address)) continue;
                    byte[] b = addr.Address.GetAddressBytes();
                    int score = 0;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) score += 100;
                    else if (ni.NetworkInterfaceType == NetworkInterfaceType.Ethernet) score += 80;
                    if (hasGateway) score += 50;
                    if (b[0] == 192 && b[1] == 168) score += 40;
                    else if (b[0] == 10) score += 30;
                    else if (b[0] == 172 && b[1] >= 16 && b[1] <= 31) score -= 40;
                    else if (b[0] == 169 && b[1] == 254) score -= 200;
                    if (bad.Any(x => name.Contains(x))) score -= 150;
                    if (score > bestScore) { bestScore = score; best = addr.Address.ToString(); }
                }
            }
            if (best != null) return best;
        }
        catch { /* fallback */ }
        return "127.0.0.1";
    }

    public void Dispose()
    {
        // Notify Android before closing so it stops streaming/camera and
        // returns home instead of trying to auto-reconnect to a dead app.
        DisconnectClient(sendNotice: true, reason: "windows_app_closing");
        _cts?.Cancel();
        try { _listener?.Stop(); } catch { }
        _cts?.Dispose();
        IsListening = false;
    }
}
