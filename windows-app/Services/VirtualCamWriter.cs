using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;

namespace SnapCam.Windows.Services;

/// <summary>
/// Shared-memory IPC writer matching windows-vcam/SharedFrameBuffer.h byte-for-byte.
/// </summary>
public sealed class VirtualCamWriter : IDisposable
{
    public const string SharedMemoryName = @"Local\SnapCamSharedFrameBuffer_v1";
    public const string FrameReadyEventName = @"Local\SnapCamSharedFrameEvent_v1";
    // Global twins created by the Media Foundation source in Frame Server
    // (session 0); the writer dual-writes so Windows Camera sees frames too.
    public const string GlobalSharedMemoryName = @"Global\SnapCamSharedFrameBuffer_v1";
    public const string GlobalFrameReadyEventName = @"Global\SnapCamSharedFrameEvent_v1";
    public const ulong SharedMagic = 0x314D414350414E53UL; // "SNAPCAM1" LE
    public const uint SharedVersion = 1;
    public const uint MaxWidth = 1920;
    public const uint MaxHeight = 1080;
    public const uint MaxBytesPerPixel = 4;
    public const uint RingSlotCount = 3;
    public const uint SlotPayloadSize = MaxWidth * MaxHeight * MaxBytesPerPixel; // 8,294,400

    public const uint FlagPaused = 1u << 0;
    public const uint FlagConnected = 1u << 1;
    public const uint FlagMirrored = 1u << 2;

    public enum PixelFormat : uint
    {
        Rgb24 = 1,
        Bgra32 = 2,
        Nv12 = 3,
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct SharedHeader
    {
        public ulong Magic;          // offset 0  (8)
        public uint Version;         // offset 8  (4)
        public uint SlotCount;       // offset 12 (4)
        public uint SlotSize;        // offset 16 (4)
        public uint ActiveSlot;      // offset 20 (4)
        public uint Width;           // offset 24 (4)
        public uint Height;          // offset 28 (4)
        public uint Stride;          // offset 32 (4)
        public uint PixelFormat;     // offset 36 (4)
        public uint Flags;           // offset 40 (4)
        public uint DataSize;        // offset 44 (4)
        public ulong FrameIndex;     // offset 48 (8)
        public long Timestamp100ns;  // offset 56 (8)
    }

    public static readonly long TotalMemorySize =
        Marshal.SizeOf<SharedHeader>() + (long)RingSlotCount * SlotPayloadSize;

    private MemoryMappedFile? _mmf;
    private MemoryMappedViewAccessor? _accessor;
    private EventWaitHandle? _frameEvent;
    private MemoryMappedFile? _globalMmf;
    private MemoryMappedViewAccessor? _globalAccessor;
    private EventWaitHandle? _globalFrameEvent;
    private DateTime _nextGlobalRetryUtc = DateTime.MinValue;
    private uint _writeSlot;
    private ulong _frameIndex;
    private bool _disposed;
    private readonly object _lock = new();

    public bool IsInitialized => _accessor != null;

    public void Initialize()
    {
        if (_accessor != null) return;
        if (Marshal.SizeOf<SharedHeader>() != 64)
            throw new InvalidOperationException("SharedHeader must be exactly 64 bytes.");

        _mmf = MemoryMappedFile.CreateOrOpen(
            SharedMemoryName,
            TotalMemorySize,
            MemoryMappedFileAccess.ReadWrite);
        _accessor = _mmf.CreateViewAccessor(0, TotalMemorySize, MemoryMappedFileAccess.ReadWrite);
        _frameEvent = new EventWaitHandle(false, EventResetMode.ManualReset, FrameReadyEventName); // manual-reset pulse: every consumer (OBS+Chrome+...) wakes, not just one

        var header = new SharedHeader
        {
            Magic = SharedMagic,
            Version = SharedVersion,
            SlotCount = RingSlotCount,
            SlotSize = SlotPayloadSize,
            ActiveSlot = 0,
            Flags = 0,
            FrameIndex = 0,
        };
        System.Threading.Thread.MemoryBarrier(); // payload visible before header
        _accessor.Write(0, ref header);
    }


    /// <summary>Opens the Global section created by the MF source in Frame
    /// Server, if it exists yet. Retried at most once per second.</summary>
    private void TryOpenGlobal()
    {
        if (_globalAccessor != null || DateTime.UtcNow < _nextGlobalRetryUtc) return;
        _nextGlobalRetryUtc = DateTime.UtcNow.AddSeconds(1);
        try
        {
            _globalMmf = MemoryMappedFile.OpenExisting(
                GlobalSharedMemoryName, MemoryMappedFileRights.ReadWrite);
            _globalAccessor = _globalMmf.CreateViewAccessor(
                0, TotalMemorySize, MemoryMappedFileAccess.ReadWrite);
            try
            {
                _globalFrameEvent = EventWaitHandle.OpenExisting(GlobalFrameReadyEventName);
            }
            catch { _globalFrameEvent = null; }
        }
        catch
        {
            _globalAccessor?.Dispose(); _globalAccessor = null;
            _globalMmf?.Dispose(); _globalMmf = null;
        }
    }

    private void WriteToAccessor(MemoryMappedViewAccessor accessor, ReadOnlySpan<byte> frameData,
        long slotOffset, ref SharedHeader header)
    {
        unsafe
        {
            byte* basePtr = null;
            accessor.SafeMemoryMappedViewHandle.AcquirePointer(ref basePtr);
            try
            {
                if (basePtr == null) return;
                frameData.CopyTo(new Span<byte>(basePtr + slotOffset, frameData.Length));
            }
            finally
            {
                accessor.SafeMemoryMappedViewHandle.ReleasePointer();
            }
        }
        accessor.Write(0, ref header);
    }

    public void WriteFrame(
        ReadOnlySpan<byte> frameData,
        uint width,
        uint height,
        uint stride,
        PixelFormat format,
        bool isConnected,
        bool isPaused,
        bool isMirrored)
    {
        lock (_lock)
        {
        if (_disposed) return;
        if (width == 0 || height == 0 || width > MaxWidth || height > MaxHeight ||
            stride < width * (format == PixelFormat.Rgb24 ? 3u : format == PixelFormat.Nv12 ? 1u : 4u) ||
            frameData.Length > SlotPayloadSize ||
            (long)stride * (format == PixelFormat.Nv12 ? height * 3 / 2 : height) > frameData.Length)
            return; // drop malformed frame instead of corrupting shared memory
        if (_accessor == null) Initialize();

        uint nextSlot = (_writeSlot + 1) % RingSlotCount;
        long headerSize = Marshal.SizeOf<SharedHeader>();
        long slotOffset = headerSize + (long)nextSlot * SlotPayloadSize;


        uint flags = 0;
        if (isPaused) flags |= FlagPaused;
        if (isConnected) flags |= FlagConnected;
        if (isMirrored) flags |= FlagMirrored;

        _frameIndex++;
        var header = new SharedHeader
        {
            Magic = SharedMagic,
            Version = SharedVersion,
            SlotCount = RingSlotCount,
            SlotSize = SlotPayloadSize,
            ActiveSlot = nextSlot,
            Width = width,
            Height = height,
            Stride = stride,
            PixelFormat = (uint)format,
            Flags = flags,
            DataSize = (uint)frameData.Length,
            FrameIndex = _frameIndex,
            Timestamp100ns = DateTime.UtcNow.Ticks,
        };

        WriteToAccessor(_accessor!, frameData, slotOffset, ref header);
        TryOpenGlobal();
        if (_globalAccessor != null)
        {
            try { WriteToAccessor(_globalAccessor, frameData, slotOffset, ref header); }
            catch { _globalAccessor.Dispose(); _globalAccessor = null; _globalMmf?.Dispose(); _globalMmf = null; }
        }
        _writeSlot = nextSlot;
        _frameEvent?.Set(); _frameEvent?.Reset(); // pulse all waiting consumers
        try { _globalFrameEvent?.Set(); _globalFrameEvent?.Reset(); } catch { /* MF event optional */ }
        }
    }

    public void SetStateFlags(bool isConnected, bool isPaused)
    {
        lock (_lock)
        {
        if (_disposed || _accessor == null) return;
        _accessor.Read(0, out SharedHeader header);
        uint flags = 0;
        if (isConnected) flags |= FlagConnected;
        if (isPaused) flags |= FlagPaused;
        header.Flags = flags;
        header.Timestamp100ns = DateTime.UtcNow.Ticks;
        _accessor.Write(0, ref header);
        TryOpenGlobal();
        try { _globalAccessor?.Write(0, ref header); } catch { /* MF section optional */ }
        _frameEvent?.Set(); _frameEvent?.Reset(); // pulse all waiting consumers
        try { _globalFrameEvent?.Set(); _globalFrameEvent?.Reset(); } catch { /* MF event optional */ }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        // Clear connected/paused BEFORE marking disposed: SetStateFlags
        // early-returns once _disposed is set, so the old order left the
        // shared header claiming "connected" forever after app exit and
        // consumers kept showing the last frame instead of placeholder.
        try { SetStateFlags(false, false); } catch { /* ignore on shutdown */ }
        lock (_lock)
        {
            _disposed = true;
            _frameEvent?.Dispose();
            _globalFrameEvent?.Dispose();
            _globalAccessor?.Dispose();
            _globalMmf?.Dispose();
            _accessor?.Dispose();
            _mmf?.Dispose();
        }
    }
}
