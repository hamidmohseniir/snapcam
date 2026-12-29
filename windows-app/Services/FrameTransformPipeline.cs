using SnapCam.Windows.Models;

namespace SnapCam.Windows.Services;

/// <summary>
/// Transforms BGRA32/RGB24 frames (rotation 0/90/180/270, horizontal mirror)
/// and tracks FPS / latency / bitrate / packet-loss in a 30-second ring buffer.
/// </summary>
public sealed class FrameTransformPipeline
{
    private readonly object _lock = new();
    private readonly double[] _latencyRing = new double[30];
    private int _latencyIndex;
    private int _latencyCount;
    private long _framesInWindow;
    private long _bytesInWindow;
    private long _droppedInWindow;
    private DateTime _windowStart = DateTime.UtcNow;

    private double _lastFps;
    private double _lastLatencyMs;
    private double _lastBitrateMbps;
    private double _lastPacketLoss;
    private int _lastWidth = 1280;
    private int _lastHeight = 720;

    public void RecordFrameStats(int byteCount, double? latencyMs, int width, int height, bool dropped = false)
    {
        lock (_lock)
        {
            _lastWidth = width;
            _lastHeight = height;
            if (latencyMs is { } lat)
            {
                _lastLatencyMs = lat;
                _latencyRing[_latencyIndex] = lat;
                _latencyIndex = (_latencyIndex + 1) % _latencyRing.Length;
                if (_latencyCount < _latencyRing.Length) _latencyCount++;
            }

            if (dropped) _droppedInWindow++;
            else
            {
                _framesInWindow++;
                _bytesInWindow += byteCount;
            }

            double elapsed = (DateTime.UtcNow - _windowStart).TotalSeconds;
            if (elapsed >= 1.0)
            {
                _lastFps = _framesInWindow / elapsed;
                _lastBitrateMbps = (_bytesInWindow * 8.0) / (elapsed * 1_000_000.0);
                long total = _framesInWindow + _droppedInWindow;
                _lastPacketLoss = total > 0 ? (_droppedInWindow * 100.0 / total) : 0.0;
                _framesInWindow = 0;
                _bytesInWindow = 0;
                _droppedInWindow = 0;
                _windowStart = DateTime.UtcNow;
            }
        }
    }

    /// <summary>Encoded input telemetry: bytes count toward bitrate,
    /// decoded frames toward FPS; a packet with no output yet is not a drop.</summary>
    public void RecordEncodedInput(int byteCount, int decodedFrames, int width, int height)
    {
        lock (_lock)
        {
            if (width > 0) _lastWidth = width;
            if (height > 0) _lastHeight = height;
            _bytesInWindow += byteCount;
            _framesInWindow += decodedFrames;
            double elapsed = (DateTime.UtcNow - _windowStart).TotalSeconds;
            if (elapsed >= 1.0)
            {
                _lastFps = _framesInWindow / elapsed;
                _lastBitrateMbps = (_bytesInWindow * 8.0) / (elapsed * 1_000_000.0);
                long total = _framesInWindow + _droppedInWindow;
                _lastPacketLoss = total > 0 ? (_droppedInWindow * 100.0 / total) : 0.0;
                _framesInWindow = 0;
                _bytesInWindow = 0;
                _droppedInWindow = 0;
                _windowStart = DateTime.UtcNow;
            }
        }
    }

    public TelemetrySnapshot GetSnapshot()
    {
        lock (_lock)
        {
            // Decay stale values when no frames arrived for over 2 seconds,
            // so diagnostics never keep showing an old FPS/bitrate.
            double windowElapsed = (DateTime.UtcNow - _windowStart).TotalSeconds;
            if (windowElapsed > 2.0 && _framesInWindow == 0 && _bytesInWindow == 0)
            {
                _lastFps = 0; _lastBitrateMbps = 0;
            }
            else if (windowElapsed >= 0.25 && _bytesInWindow > 0)
            {
                // Live partial-window rate so bitrate never shows 0 while
                // encoded bytes are flowing (QA: 0/0 Mbps at 30 fps).
                _lastBitrateMbps = (_bytesInWindow * 8.0) / (windowElapsed * 1_000_000.0);
                if (_framesInWindow > 0) _lastFps = _framesInWindow / windowElapsed;
            }
            var history = new double[_latencyCount];
            int start = (_latencyIndex - _latencyCount + _latencyRing.Length) % _latencyRing.Length;
            for (int i = 0; i < _latencyCount; i++)
                history[i] = _latencyRing[(start + i) % _latencyRing.Length];
            return new TelemetrySnapshot(
                Math.Round(_lastFps, 1),
                Math.Round(_lastLatencyMs, 0),
                Math.Round(_lastBitrateMbps, 1),
                Math.Round(_lastPacketLoss, 2),
                _lastWidth,
                _lastHeight,
                history);
        }
    }

    public static byte[] TransformBgra32(
        ReadOnlySpan<byte> src,
        int width,
        int height,
        int rotationDegrees,
        bool mirrorHorizontal,
        out int outWidth,
        out int outHeight)
    {
        if (width <= 0 || height <= 0 || src.Length < (long)width * height * 4)
        {
            outWidth = Math.Max(width, 0);
            outHeight = Math.Max(height, 0);
            return Array.Empty<byte>();
        }
        int rot = ((rotationDegrees % 360) + 360) % 360;
        bool swap = rot is 90 or 270;
        outWidth = swap ? height : width;
        outHeight = swap ? width : height;
        var dst = new byte[outWidth * outHeight * 4];

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int sx = mirrorHorizontal ? (width - 1 - x) : x;
                int si = (y * width + sx) * 4;

                int dx, dy;
                switch (rot)
                {
                    case 90:
                        dx = height - 1 - y;
                        dy = x;
                        break;
                    case 180:
                        dx = width - 1 - x;
                        dy = height - 1 - y;
                        break;
                    case 270:
                        dx = y;
                        dy = width - 1 - x;
                        break;
                    default:
                        dx = x;
                        dy = y;
                        break;
                }

                int di = (dy * outWidth + dx) * 4;
                dst[di + 0] = src[si + 0];
                dst[di + 1] = src[si + 1];
                dst[di + 2] = src[si + 2];
                dst[di + 3] = src[si + 3];
            }
        }
        return dst;
    }
}
