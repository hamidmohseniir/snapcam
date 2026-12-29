using System.Text.Json.Serialization;

namespace SnapCam.Windows.Models;

/// <summary>
/// Strict JSON control protocol messages exchanged between Android sender and Windows receiver.
/// </summary>
public sealed class ControlEnvelope
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;

    [JsonPropertyName("requestId")]
    public string? RequestId { get; set; }

    [JsonPropertyName("token")]
    public string? Token { get; set; }

    [JsonPropertyName("timestampMs")]
    public long TimestampMs { get; set; }

    [JsonPropertyName("payload")]
    public System.Text.Json.JsonElement? Payload { get; set; }
}

public static class ControlMessageTypes
{
    public const string Hello = "hello";
    public const string Auth = "auth";
    public const string SwitchCamera = "switch_camera";
    public const string SetTorch = "set_torch";
    public const string SetRotation = "set_rotation";
    public const string SetMirror = "set_mirror";
    public const string SetResolution = "set_resolution";
    public const string Ping = "ping";
    public const string Pong = "pong";
    public const string Pause = "pause";
    public const string Resume = "resume";
    public const string Disconnect = "disconnect";
}

public sealed record HelloPayload(
    [property: JsonPropertyName("deviceName")] string DeviceName,
    [property: JsonPropertyName("appVersion")] string AppVersion,
    [property: JsonPropertyName("platform")] string Platform,
    [property: JsonPropertyName("batteryPercent")] int? BatteryPercent);

public sealed record AuthPayload(
    [property: JsonPropertyName("accepted")] bool Accepted,
    [property: JsonPropertyName("sessionId")] string? SessionId,
    [property: JsonPropertyName("reason")] string? Reason);

public sealed record SwitchCameraPayload(
    [property: JsonPropertyName("facing")] string Facing); // "front" | "back" | "toggle"

public sealed record SetTorchPayload(
    [property: JsonPropertyName("enabled")] bool Enabled);

public sealed record SetRotationPayload(
    [property: JsonPropertyName("degrees")] int Degrees); // 0, 90, 180, 270

public sealed record SetMirrorPayload(
    [property: JsonPropertyName("enabled")] bool Enabled);

public sealed record SetResolutionPayload(
    [property: JsonPropertyName("width")] int Width,
    [property: JsonPropertyName("height")] int Height,
    [property: JsonPropertyName("fps")] int Fps,
    [property: JsonPropertyName("bitrateMbps")] int BitrateMbps);

public sealed record PingPongPayload(
    [property: JsonPropertyName("nonce")] string Nonce,
    [property: JsonPropertyName("sentAtMs")] long SentAtMs);

public sealed record PauseResumePayload(
    [property: JsonPropertyName("paused")] bool Paused);
