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
        _cts = new CancellationTokenSource();
        _listener = new TcpListener(IPAddress.Any, _port);
        _listener.Start();
        IsListening = true;
        LogMessage?.Invoke(this, $"شنود شبکه محلی روی پورت {_port} آغاز شد.");
        _ = AcceptLoopAsync(_cts.Token);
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

    public void DisconnectClient()
    {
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
                DisconnectClient();
                client.NoDelay = true;
                _client = client;
                _stream = client.GetStream();
                LogMessage?.Invoke(this, $"درخواست اتصال از {client.Client.RemoteEndPoint}");
                await ReadClientLoopAsync(_stream, ct);
            }
            catch (OperationCanceledException) { break; }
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
                    ConnectionStateChanged?.Invoke(this, true);
                    await SendControlAsync(new ControlEnvelope { Type = ControlMessageTypes.Auth });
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
        _cts?.Cancel();
        DisconnectClient();
        try { _listener?.Stop(); } catch { }
        _cts?.Dispose();
        IsListening = false;
    }
}
