using System.Runtime.InteropServices;

namespace SnapCam.Windows.Services;

/// <summary>
/// H.264 Annex-B decoder built on the Microsoft Media Foundation transform
/// (CLSID_CMSH264DecoderMFT, part of Windows — no FFmpeg, no paid dependency).
/// Input: one Annex-B access unit per call (SPS/PPS before keyframes).
/// Output: zero or more decoded BGRA32 frames (decoder may buffer).
/// Resolution is read from the SPS and from the negotiated output type;
/// a size change or MF_E_TRANSFORM_STREAM_CHANGE renegotiates the output.
/// All COM access is raw vtable interop so no extra NuGet package is needed.
/// </summary>
public sealed class H264DecoderService : IDisposable
{
    public sealed record DecodedFrame(byte[] Bgra, int Width, int Height);

    private static readonly Guid ClsidCmsH264DecoderMft = new("62CE7E72-4C71-4D20-B15D-452831A87D9D");
    private static readonly Guid IidImfTransform = new("BF94C121-5B05-4E6F-8000-BA598961414D");

    private static readonly Guid MfMtMajorType = new("48EBA18E-F8C9-4687-BF11-0A74C9F96A8F");
    private static readonly Guid MfMtSubtype = new("F7E34C9A-42E8-4714-B74B-CB29D72C35E5");
    private static readonly Guid MfMtFrameSize = new("1652C33D-D6B2-4012-B834-72030849A37D");
    private static readonly Guid MfMtFrameRate = new("C459A2E8-3D2C-4E44-B132-FEE5156C7BB0");
    private static readonly Guid MfMtInterlaceMode = new("E2724BB8-E676-4806-B4B2-A8D6EFB44CCD");
    private static readonly Guid MfMtDefaultStride = new("644B4E48-1E02-4516-B0EB-C01CA9D49AC6");
    private static readonly Guid MfMediaTypeVideo = new("73646976-0000-0010-8000-00AA00389B71");
    private static readonly Guid MfVideoFormatH264 = new("34363248-0000-0010-8000-00AA00389B71");
    private static readonly Guid MfVideoFormatNv12 = new("3231564E-0000-0010-8000-00AA00389B71");
    // CODECAPI_AVLowLatencyMode / MF_LOW_LATENCY
    private static readonly Guid MfLowLatency = new("9C27891A-ED7A-40E1-88E8-B22727A024EE");

    private const int MfVersion = 0x00020070;
    private const uint ClsctxInprocServer = 1;
    private const int MfVideoInterlaceProgressive = 2;
    private const int MftMessageCommandFlush = 0;
    private const int MftMessageNotifyBeginStreaming = 0x10000000;
    private const int MftMessageNotifyEndStreaming = 0x10000001;
    private const int MftMessageNotifyStartOfStream = 0x10000003;
    private const int HrNeedMoreInput = unchecked((int)0xC00D6D72);   // MF_E_TRANSFORM_NEED_MORE_INPUT
    private const int HrStreamChange = unchecked((int)0xC00D6D61);    // MF_E_TRANSFORM_STREAM_CHANGE
    private const int HrNotAccepting = unchecked((int)0xC00D36B5);    // MF_E_NOTACCEPTING
    private const int HrNoMoreTypes = unchecked((int)0xC00D36B9);     // MF_E_NO_MORE_TYPES
    private const int HrFail = unchecked((int)0x80004005);
    private const uint CoInitMultithreaded = 0x0;

    private readonly object _lock = new();
    private IntPtr _transform;
    private bool _mfStarted;
    private bool _typesSet;
    private bool _streamingStarted;
    private bool _disposed;
    private int _width;
    private int _height;
    private int _outputStride;
    private uint _outputBufferSize;
    private bool _outputProvidesSamples;
    private long _frameIndex;
    private string? _lastError;

    public event EventHandler<string>? LogMessage;
    public int Width => _width;
    public int Height => _height;
    public int ExpectedWidth { get; set; }
    public int ExpectedHeight { get; set; }

    public static bool LooksLikeAnnexB(ReadOnlySpan<byte> data) =>
        data.Length >= 4 &&
        ((data[0] == 0 && data[1] == 0 && data[2] == 0 && data[3] == 1) ||
         (data[0] == 0 && data[1] == 0 && data[2] == 1));

    /// <summary>Decode one Annex-B access unit. Never throws.</summary>
    public IReadOnlyList<DecodedFrame> Decode(ReadOnlyMemory<byte> annexB)
    {
        var frames = new List<DecodedFrame>();
        lock (_lock)
        {
            if (_disposed || annexB.Length == 0 || annexB.Length > 16 * 1024 * 1024) return frames;
            int coHr = CoInitializeEx(IntPtr.Zero, CoInitMultithreaded);
            try
            {
                // Resolution comes from the SPS, not from settings. A new SPS
                // with a different size (rotation / reconnect) rebuilds types.
                if (TryParseSpsSize(annexB.Span, out int spsW, out int spsH) &&
                    (spsW != _width || spsH != _height))
                {
                    _width = spsW;
                    _height = spsH;
                    _typesSet = false;
                    LogMessage?.Invoke(this, $"رزولوشن استریم H.264 از SPS خوانده شد: {spsW}×{spsH}");
                }
                if ((_width <= 0 || _height <= 0) && ExpectedWidth > 0 && ExpectedHeight > 0)
                {
                    // Robust fallback: let Media Foundation parse SPS itself
                    // using the negotiated hello/settings size as input type.
                    _width = ExpectedWidth;
                    _height = ExpectedHeight;
                    _typesSet = false;
                    LogMessage?.Invoke(this, $"SPS در فریم خوانده نشد؛ دیکودر با اندازه مورد انتظار {_width}×{_height} راه‌اندازی می‌شود.");
                }
                if (_width <= 0 || _height <= 0 || _width > 3840 || _height > 2160)
                {
                    ReportError("فریم H.264 بدون SPS معتبر رسید؛ منتظر keyframe بعدی می‌مانم.");
                    return frames;
                }
                if (!EnsureTransform() || !EnsureTypes()) return frames;

                int hr = FeedSample(annexB);
                if (hr == HrNotAccepting)
                {
                    DrainOutput(frames);
                    hr = FeedSample(annexB);
                }
                if (hr < 0)
                {
                    ReportError($"خطای دیکودر H.264 هنگام دریافت فریم (HRESULT 0x{hr:X8}).");
                    DestroyTransformLocked();
                    return frames;
                }
                DrainOutput(frames);
            }
            catch (Exception ex)
            {
                CrashLog.Write("H264Decoder", "Decode exception; tearing down transform", ex);
                ReportError($"خطای دیکودر H.264: {ex.Message}");
                DestroyTransformLocked();
            }
            finally
            {
                if (coHr >= 0) CoUninitialize();
            }
        }
        return frames;
    }

    /// <summary>Flush on disconnect so the next keyframe starts clean.</summary>
    public void Reset()
    {
        lock (_lock) ResetLocked();
    }

    private void ResetLocked()
    {
        if (_transform != IntPtr.Zero)
        {
            try { ProcessMessage(_transform, MftMessageCommandFlush, IntPtr.Zero); } catch { /* ignore */ }
        }
        _typesSet = false;
        _streamingStarted = false;
        _frameIndex = 0;
        _lastError = null;
    }

    private void DestroyTransformLocked()
    {
        if (_transform != IntPtr.Zero)
        {
            try { ProcessMessage(_transform, MftMessageCommandFlush, IntPtr.Zero); } catch { }
            try { Release(_transform); } catch { }
            _transform = IntPtr.Zero;
        }
        _typesSet = false;
        _streamingStarted = false;
        _frameIndex = 0;
    }

    private void ReportError(string message)
    {
        if (_lastError == message) return;
        _lastError = message;
        LogMessage?.Invoke(this, message);
    }

    private bool EnsureTransform()
    {
        if (_transform != IntPtr.Zero) return true;
        if (!_mfStarted)
        {
            int hr = MFStartup(MfVersion, 0);
            if (hr < 0) { ReportError($"راه‌اندازی Media Foundation ناموفق بود (HRESULT 0x{hr:X8})."); return false; }
            _mfStarted = true;
        }
        var clsid = ClsidCmsH264DecoderMft;
        var iid = IidImfTransform;
        int hrCreate = CoCreateInstance(ref clsid, IntPtr.Zero, ClsctxInprocServer, ref iid, out _transform);
        if (hrCreate < 0 || _transform == IntPtr.Zero)
        {
            ReportError($"دیکودر H.264 ویندوز در دسترس نیست (HRESULT 0x{hrCreate:X8})؛ در نسخه‌های N ویندوز به Media Feature Pack نیاز است.");
            _transform = IntPtr.Zero;
            return false;
        }
        // Best-effort low-latency mode; ignore failures.
        try
        {
            if (GetAttributes(_transform, out IntPtr attrs) >= 0 && attrs != IntPtr.Zero)
            {
                var key = MfLowLatency;
                SetUInt32(attrs, ref key, 1);
                Release(attrs);
            }
        }
        catch { /* optional */ }
        // NOTE: NOTIFY_BEGIN_STREAMING / START_OF_STREAM are sent only after
        // input+output types are set (see EnsureTypes); sending them before
        // SetInputType can put the H.264 MFT into a bad state.
        return true;
    }

    private bool EnsureTypes()
    {
        if (_typesSet) return true;
        IntPtr inputType = IntPtr.Zero;
        try
        {
            int hr = MFCreateMediaType(out inputType);
            if (hr < 0) { ReportError($"ساخت نوع ورودی دیکودر ناموفق بود (HRESULT 0x{hr:X8})."); return false; }
            SetGuidAttr(inputType, MfMtMajorType, MfMediaTypeVideo);
            SetGuidAttr(inputType, MfMtSubtype, MfVideoFormatH264);
            SetUInt64Attr(inputType, MfMtFrameSize, ((ulong)(uint)_width << 32) | (uint)_height);
            SetUInt64Attr(inputType, MfMtFrameRate, (30UL << 32) | 1UL);
            SetUInt32Attr(inputType, MfMtInterlaceMode, MfVideoInterlaceProgressive);
            hr = SetInputType(_transform, 0, inputType, 0);
            if (hr < 0) { ReportError($"تنظیم نوع ورودی H.264 ناموفق بود (HRESULT 0x{hr:X8})."); return false; }
        }
        finally { if (inputType != IntPtr.Zero) Release(inputType); }

        if (!NegotiateOutputType()) return false;
        if (!_streamingStarted)
        {
            ProcessMessage(_transform, MftMessageNotifyBeginStreaming, IntPtr.Zero);
            ProcessMessage(_transform, MftMessageNotifyStartOfStream, IntPtr.Zero);
            _streamingStarted = true;
        }
        _typesSet = true;
        _lastError = null;
        return true;
    }

    private bool NegotiateOutputType()
    {
        for (uint i = 0; ; i++)
        {
            int hr = GetOutputAvailableType(_transform, 0, i, out IntPtr type);
            if (hr == HrNoMoreTypes || hr < 0 || type == IntPtr.Zero)
            {
                if (type != IntPtr.Zero) Release(type);
                ReportError("دیکودر H.264 خروجی NV12 ارائه نمی‌کند.");
                return false;
            }
            try
            {
                var subtypeKey = MfMtSubtype;
                if (GetGuidAttr(type, ref subtypeKey, out Guid subtype) < 0 || subtype != MfVideoFormatNv12)
                    continue;
                var sizeKey = MfMtFrameSize;
                if (GetUInt64Attr(type, ref sizeKey, out ulong packed) >= 0)
                {
                    int w = (int)(packed >> 32), h = (int)(packed & 0xFFFFFFFF);
                    if (w > 0 && h > 0) { _width = w; _height = h; }
                }
                if (_width <= 0 || _height <= 0 || _width > 3840 || _height > 2160)
                {
                    ReportError($"اندازه خروجی دیکودر نامعتبر است: {_width}×{_height}");
                    return false;
                }
                var strideKey = MfMtDefaultStride;
                _outputStride = GetUInt32Attr(type, ref strideKey, out uint stride) >= 0 && stride >= (uint)_width && stride <= (uint)(_width * 2 + 256)
                    ? (int)stride : _width;
                hr = SetOutputType(_transform, 0, type, 0);
                if (hr < 0)
                {
                    ReportError($"تنظیم خروجی NV12 دیکودر ناموفق بود (HRESULT 0x{hr:X8}).");
                    return false;
                }
                long nv12Bytes = (long)_outputStride * _height * 3 / 2;
                _outputBufferSize = (uint)nv12Bytes;
                _outputProvidesSamples = false;
                if (GetOutputStreamInfo(_transform, 0, out var info) >= 0)
                {
                    if (info.CbSize > _outputBufferSize) _outputBufferSize = info.CbSize;
                    // MFT_OUTPUT_STREAM_PROVIDES_SAMPLES: caller must pass a
                    // NULL pSample; the transform allocates its own.
                    _outputProvidesSamples = (info.Flags & 0x100) != 0;
                }
                return true;
            }
            finally { Release(type); }
        }
    }

    private unsafe int FeedSample(ReadOnlyMemory<byte> annexB)
    {
        IntPtr sample = IntPtr.Zero, buffer = IntPtr.Zero;
        try
        {
            int hr = MFCreateMemoryBuffer((uint)annexB.Length, out buffer);
            if (hr < 0) return hr;
            hr = BufferLock(buffer, out IntPtr ptr, out uint maxLen, out _);
            if (hr < 0) return hr;
            if (ptr == IntPtr.Zero || maxLen < (uint)annexB.Length) { BufferUnlock(buffer); return HrFail; }
            try { annexB.Span.CopyTo(new Span<byte>((void*)ptr, annexB.Length)); }
            finally { BufferUnlock(buffer); }
            hr = BufferSetCurrentLength(buffer, (uint)annexB.Length);
            if (hr < 0) return hr;
            hr = MFCreateSample(out sample);
            if (hr < 0) return hr;
            hr = SampleAddBuffer(sample, buffer);
            if (hr < 0) return hr;
            SampleSetSampleTime(sample, _frameIndex * 333_333L); // 30 fps units of 100ns
            SampleSetSampleDuration(sample, 333_333L);
            _frameIndex++;
            return ProcessInput(_transform, 0, sample, 0);
        }
        finally
        {
            if (buffer != IntPtr.Zero) Release(buffer);
            if (sample != IntPtr.Zero) Release(sample);
        }
    }

    private void DrainOutput(List<DecodedFrame> frames)
    {
        for (int guard = 0; guard < 8; guard++)
        {
            IntPtr sample = IntPtr.Zero, buffer = IntPtr.Zero;
            try
            {
                if (!_outputProvidesSamples)
                {
                    if (_outputBufferSize == 0) return;
                    if (MFCreateMemoryBuffer(_outputBufferSize, out buffer) < 0) return;
                    if (MFCreateSample(out sample) < 0) return;
                    if (SampleAddBuffer(sample, buffer) < 0) return;
                }

                var output = new MftOutputDataBuffer { StreamId = 0, Sample = sample, Status = 0, Events = IntPtr.Zero };
                int hr = ProcessOutput(_transform, 0, 1, ref output, out _);
                if (output.Events != IntPtr.Zero) Release(output.Events);
                // The MFT may replace pSample with its own allocated sample;
                // that reference is ours to read and release.
                IntPtr outSample = output.Sample;
                try
                {
                if (hr == HrNeedMoreInput) return;
                if (hr == HrStreamChange)
                {
                    // New picture size: renegotiate NV12 output, then retry.
                    if (!NegotiateOutputType()) return;
                    LogMessage?.Invoke(this, $"رزولوشن خروجی دیکودر تغییر کرد: {_width}×{_height}");
                    continue;
                }
                if (hr < 0)
                {
                    ReportError($"خطای دیکودر H.264 هنگام خروجی (HRESULT 0x{hr:X8}).");
                    return;
                }
                if (outSample == IntPtr.Zero) return;
                var frame = ReadNv12Sample(outSample);
                if (frame != null) frames.Add(frame);
                }
                finally
                {
                    if (outSample != IntPtr.Zero && outSample != sample) Release(outSample);
                }
            }
            finally
            {
                if (buffer != IntPtr.Zero) Release(buffer);
                if (sample != IntPtr.Zero) Release(sample);
            }
        }
    }

    private unsafe DecodedFrame? ReadNv12Sample(IntPtr sample)
    {
        if (SampleConvertToContiguousBuffer(sample, out IntPtr buffer) < 0 || buffer == IntPtr.Zero)
            return null;
        try
        {
            if (BufferLock(buffer, out IntPtr ptr, out uint maxLength, out uint length) < 0) return null;
            try
            {
                int w = _width, h = _height;
                if (ptr == IntPtr.Zero || w <= 0 || h <= 0 || w > 3840 || h > 2160) return null;
                if (length == 0 || length > maxLength) length = maxLength;
                int stride = _outputStride >= w ? _outputStride : w;
                int minStride = (w + 1) & ~1; // NV12 chroma pairs
                if (stride < minStride) stride = minStride;
                long required = (long)stride * h + (long)stride * ((h + 1) / 2);
                if (required > length)
                {
                    // Derive stride from buffer length when the type did not give one.
                    int derived = (int)(length / (h + (h + 1) / 2));
                    if (derived >= minStride)
                    {
                        stride = derived;
                        required = (long)stride * h + (long)stride * ((h + 1) / 2);
                    }
                }
                if (required > length) return null;
                var bgra = Nv12ToBgra((byte*)ptr, stride, w, h);
                return new DecodedFrame(bgra, w, h);
            }
            finally { BufferUnlock(buffer); }
        }
        finally { Release(buffer); }
    }

    private static unsafe byte[] Nv12ToBgra(byte* nv12, int stride, int width, int height)
    {
        var bgra = new byte[width * height * 4];
        byte* uvPlane = nv12 + (long)stride * height;
        for (int y = 0; y < height; y++)
        {
            byte* yRow = nv12 + (long)y * stride;
            byte* uvRow = uvPlane + (long)(y / 2) * stride;
            int dstRow = y * width * 4;
            for (int x = 0; x < width; x++)
            {
                int yy = yRow[x];
                int u = uvRow[(x & ~1)] - 128;
                int v = uvRow[(x & ~1) + 1] - 128;
                // BT.601 limited range.
                int c = 298 * (yy - 16);
                int r = (c + 409 * v + 128) >> 8;
                int g = (c - 100 * u - 208 * v + 128) >> 8;
                int b = (c + 516 * u + 128) >> 8;
                int di = dstRow + x * 4;
                bgra[di + 0] = (byte)Math.Clamp(b, 0, 255);
                bgra[di + 1] = (byte)Math.Clamp(g, 0, 255);
                bgra[di + 2] = (byte)Math.Clamp(r, 0, 255);
                bgra[di + 3] = 255;
            }
        }
        return bgra;
    }

    // ---- SPS parsing (width/height, incl. cropping) ----

    internal static bool TryParseSpsSize(ReadOnlySpan<byte> annexB, out int width, out int height)
    {
        width = height = 0;
        foreach (var nal in EnumerateNals(annexB.ToArray()))
        {
            if (nal.Length < 4 || (nal[0] & 0x1F) != 7) continue; // SPS
            try { return ParseSps(nal, out width, out height); }
            catch { return false; }
        }
        return false;
    }

    private static IEnumerable<byte[]> EnumerateNals(byte[] data)
    {
        int i = 0;
        while (i + 3 < data.Length)
        {
            int startCode = StartCodeLength(data, i);
            if (startCode == 0) { i++; continue; }
            int nalStart = i + startCode;
            int nalEnd = data.Length;
            for (int j = nalStart; j + 3 < data.Length; j++)
            {
                if (StartCodeLength(data, j) > 0) { nalEnd = j; break; }
            }
            if (nalEnd > nalStart) yield return data.AsSpan(nalStart, nalEnd - nalStart).ToArray();
            i = nalEnd;
        }
    }

    private static int StartCodeLength(ReadOnlySpan<byte> data, int i)
    {
        if (i + 4 <= data.Length && data[i] == 0 && data[i + 1] == 0 && data[i + 2] == 0 && data[i + 3] == 1) return 4;
        if (i + 3 <= data.Length && data[i] == 0 && data[i + 1] == 0 && data[i + 2] == 1) return 3;
        return 0;
    }

    private static bool ParseSps(byte[] nal, out int width, out int height)
    {
        width = height = 0;
        // Remove emulation-prevention bytes (00 00 03 -> 00 00), skip NAL header.
        var rbsp = new List<byte>(nal.Length);
        for (int i = 1; i < nal.Length; i++)
        {
            if (i >= 3 && nal[i] == 3 && nal[i - 1] == 0 && nal[i - 2] == 0) continue;
            rbsp.Add(nal[i]);
        }
        var reader = new BitReader(rbsp.ToArray());
        int profileIdc = reader.ReadBits(8);
        reader.ReadBits(8); // constraint flags + reserved
        reader.ReadBits(8); // level_idc
        reader.ReadUe();    // seq_parameter_set_id
        int chromaFormatIdc = 1;
        if (profileIdc is 100 or 110 or 122 or 244 or 44 or 83 or 86 or 118 or 128 or 138 or 139 or 134 or 135)
        {
            chromaFormatIdc = reader.ReadUe();
            if (chromaFormatIdc == 3) reader.ReadBits(1); // separate_colour_plane_flag
            reader.ReadUe(); // bit_depth_luma_minus8
            reader.ReadUe(); // bit_depth_chroma_minus8
            reader.ReadBits(1); // qpprime_y_zero_transform_bypass_flag
            if (reader.ReadBits(1) == 1) // seq_scaling_matrix_present_flag
            {
                int count = chromaFormatIdc != 3 ? 8 : 12;
                for (int s = 0; s < count; s++)
                {
                    if (reader.ReadBits(1) == 1) SkipScalingList(ref reader, s < 6 ? 16 : 64);
                }
            }
        }
        reader.ReadUe(); // log2_max_frame_num_minus4
        int pocType = reader.ReadUe();
        if (pocType == 0) reader.ReadUe();
        else if (pocType == 1)
        {
            reader.ReadBits(1);
            reader.ReadSe(); reader.ReadSe();
            int cycle = reader.ReadUe();
            for (int s = 0; s < cycle; s++) reader.ReadSe();
        }
        reader.ReadUe(); // max_num_ref_frames
        reader.ReadBits(1); // gaps_in_frame_num_value_allowed_flag
        int widthMbs = reader.ReadUe() + 1;
        int heightMapUnits = reader.ReadUe() + 1;
        int frameMbsOnly = reader.ReadBits(1);
        if (frameMbsOnly == 0) reader.ReadBits(1); // mb_adaptive_frame_field_flag
        reader.ReadBits(1); // direct_8x8_inference_flag
        int cropLeft = 0, cropRight = 0, cropTop = 0, cropBottom = 0;
        if (reader.ReadBits(1) == 1) // frame_cropping_flag
        {
            cropLeft = reader.ReadUe();
            cropRight = reader.ReadUe();
            cropTop = reader.ReadUe();
            cropBottom = reader.ReadUe();
        }
        int subWidthC = chromaFormatIdc == 1 ? 2 : chromaFormatIdc == 2 ? 2 : 1;
        int subHeightC = chromaFormatIdc == 1 ? 2 : 1;
        int cropUnitX = chromaFormatIdc == 0 ? 1 : subWidthC;
        int cropUnitY = chromaFormatIdc == 0 ? 2 - frameMbsOnly : subHeightC * (2 - frameMbsOnly);
        width = widthMbs * 16 - (cropLeft + cropRight) * cropUnitX;
        height = (2 - frameMbsOnly) * heightMapUnits * 16 - (cropTop + cropBottom) * cropUnitY;
        return width > 0 && height > 0 && width <= 8192 && height <= 8192;
    }

    private static void SkipScalingList(ref BitReader reader, int size)
    {
        int lastScale = 8, nextScale = 8;
        for (int j = 0; j < size; j++)
        {
            if (nextScale != 0)
            {
                int delta = reader.ReadSe();
                nextScale = (lastScale + delta + 256) % 256;
            }
            lastScale = nextScale == 0 ? lastScale : nextScale;
        }
    }

    private ref struct BitReader
    {
        private readonly byte[] _data;
        private int _pos;
        public BitReader(byte[] data) => _data = data;
        public int ReadBits(int count)
        {
            int value = 0;
            for (int i = 0; i < count; i++)
            {
                int byteIndex = _pos >> 3;
                if (byteIndex >= _data.Length) throw new InvalidOperationException("SPS truncated");
                int bit = (_data[byteIndex] >> (7 - (_pos & 7))) & 1;
                value = (value << 1) | bit;
                _pos++;
            }
            return value;
        }
        public int ReadUe()
        {
            int zeros = 0;
            while (ReadBits(1) == 0)
            {
                zeros++;
                if (zeros > 31) throw new InvalidOperationException("SPS Exp-Golomb overflow");
            }
            return zeros == 0 ? 0 : (1 << zeros) - 1 + ReadBits(zeros);
        }
        public int ReadSe()
        {
            int codeNum = ReadUe();
            return (codeNum & 1) == 1 ? (codeNum + 1) / 2 : -(codeNum / 2);
        }
    }

    // ---- COM vtable interop ----

    [StructLayout(LayoutKind.Sequential)]
    private struct MftOutputDataBuffer
    {
        public uint StreamId;
        public IntPtr Sample;
        public uint Status;
        public IntPtr Events;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MftOutputStreamInfo
    {
        public uint Flags;
        public uint CbSize;
        public uint CbAlignment;
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate uint ReleaseDelegate(IntPtr self);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int SetGuidDelegate(IntPtr self, ref Guid key, ref Guid value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetGuidDelegate(IntPtr self, ref Guid key, out Guid value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int SetUInt32Delegate(IntPtr self, ref Guid key, uint value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetUInt32Delegate(IntPtr self, ref Guid key, out uint value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int SetUInt64Delegate(IntPtr self, ref Guid key, ulong value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetUInt64Delegate(IntPtr self, ref Guid key, out ulong value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetAttributesDelegate(IntPtr self, out IntPtr attributes);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetOutputStreamInfoDelegate(IntPtr self, uint streamId, out MftOutputStreamInfo info);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetAvailableTypeDelegate(IntPtr self, uint streamId, uint index, out IntPtr type);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int SetTypeDelegate(IntPtr self, uint streamId, IntPtr type, uint flags);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int ProcessMessageDelegate(IntPtr self, int message, IntPtr param);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int ProcessInputDelegate(IntPtr self, uint streamId, IntPtr sample, uint flags);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int ProcessOutputDelegate(IntPtr self, uint flags, uint count, ref MftOutputDataBuffer buffers, out uint status);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int BufferLockDelegate(IntPtr self, out IntPtr ptr, out uint maxLength, out uint currentLength);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int NoArgDelegate(IntPtr self);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int SetCurrentLengthDelegate(IntPtr self, uint length);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int AddBufferDelegate(IntPtr self, IntPtr buffer);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int SetSampleTimeDelegate(IntPtr self, long time);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int ConvertToContiguousBufferDelegate(IntPtr self, out IntPtr buffer);

    private static T Vt<T>(IntPtr self, int index) where T : Delegate
    {
        if (self == IntPtr.Zero) throw new InvalidOperationException("COM pointer is null");
        IntPtr vtable = Marshal.ReadIntPtr(self);
        IntPtr fn = Marshal.ReadIntPtr(vtable, index * IntPtr.Size);
        if (fn == IntPtr.Zero) throw new InvalidOperationException($"COM vtable slot {index} is null");
        return Marshal.GetDelegateForFunctionPointer<T>(fn);
    }

    private static uint Release(IntPtr self) => Vt<ReleaseDelegate>(self, 2)(self);
    // IMFAttributes: GetUINT32=7, GetUINT64=8, GetGUID=10, SetUINT32=21, SetUINT64=22, SetGUID=24
    private static int GetUInt32Attr(IntPtr self, ref Guid key, out uint value) => Vt<GetUInt32Delegate>(self, 7)(self, ref key, out value);
    private static int GetUInt64Attr(IntPtr self, ref Guid key, out ulong value) => Vt<GetUInt64Delegate>(self, 8)(self, ref key, out value);
    private static int GetGuidAttr(IntPtr self, ref Guid key, out Guid value) => Vt<GetGuidDelegate>(self, 10)(self, ref key, out value);
    private static int SetUInt32(IntPtr self, ref Guid key, uint value) => Vt<SetUInt32Delegate>(self, 21)(self, ref key, value);
    private static void SetGuidAttr(IntPtr self, Guid key, Guid value) => Vt<SetGuidDelegate>(self, 24)(self, ref key, ref value);
    private static void SetUInt32Attr(IntPtr self, Guid key, int value) { var k = key; SetUInt32(self, ref k, (uint)value); }
    private static void SetUInt64Attr(IntPtr self, Guid key, ulong value) => Vt<SetUInt64Delegate>(self, 22)(self, ref key, value);
    // IMFTransform: GetOutputStreamInfo=7, GetAttributes=8, GetOutputAvailableType=14,
    // SetInputType=15, SetOutputType=16, ProcessMessage=23, ProcessInput=24, ProcessOutput=25
    private static int GetOutputStreamInfo(IntPtr self, uint id, out MftOutputStreamInfo info) => Vt<GetOutputStreamInfoDelegate>(self, 7)(self, id, out info);
    private static int GetAttributes(IntPtr self, out IntPtr attrs) => Vt<GetAttributesDelegate>(self, 8)(self, out attrs);
    private static int GetOutputAvailableType(IntPtr self, uint id, uint index, out IntPtr type) => Vt<GetAvailableTypeDelegate>(self, 14)(self, id, index, out type);
    private static int SetInputType(IntPtr self, uint id, IntPtr type, uint flags) => Vt<SetTypeDelegate>(self, 15)(self, id, type, flags);
    private static int SetOutputType(IntPtr self, uint id, IntPtr type, uint flags) => Vt<SetTypeDelegate>(self, 16)(self, id, type, flags);
    private static int ProcessMessage(IntPtr self, int message, IntPtr param) => Vt<ProcessMessageDelegate>(self, 23)(self, message, param);
    private static int ProcessInput(IntPtr self, uint id, IntPtr sample, uint flags) => Vt<ProcessInputDelegate>(self, 24)(self, id, sample, flags);
    private static int ProcessOutput(IntPtr self, uint flags, uint count, ref MftOutputDataBuffer buffers, out uint status) => Vt<ProcessOutputDelegate>(self, 25)(self, flags, count, ref buffers, out status);
    // IMFMediaBuffer: Lock=3, Unlock=4, SetCurrentLength=6
    private static int BufferLock(IntPtr self, out IntPtr ptr, out uint max, out uint cur) => Vt<BufferLockDelegate>(self, 3)(self, out ptr, out max, out cur);
    private static int BufferUnlock(IntPtr self) => Vt<NoArgDelegate>(self, 4)(self);
    private static int BufferSetCurrentLength(IntPtr self, uint length) => Vt<SetCurrentLengthDelegate>(self, 6)(self, length);
    // IMFSample (after IMFAttributes): SetSampleTime=36, SetSampleDuration=38,
    // ConvertToContiguousBuffer=41, AddBuffer=42
    private static int SampleSetSampleTime(IntPtr self, long time) => Vt<SetSampleTimeDelegate>(self, 36)(self, time);
    private static int SampleSetSampleDuration(IntPtr self, long duration) => Vt<SetSampleTimeDelegate>(self, 38)(self, duration);
    private static int SampleConvertToContiguousBuffer(IntPtr self, out IntPtr buffer) => Vt<ConvertToContiguousBufferDelegate>(self, 41)(self, out buffer);
    private static int SampleAddBuffer(IntPtr self, IntPtr buffer) => Vt<AddBufferDelegate>(self, 42)(self, buffer);

    [DllImport("mfplat.dll", ExactSpelling = true)]
    private static extern int MFStartup(int version, uint flags);
    [DllImport("mfplat.dll", ExactSpelling = true)]
    private static extern int MFShutdown();
    [DllImport("mfplat.dll", ExactSpelling = true)]
    private static extern int MFCreateMediaType(out IntPtr mediaType);
    [DllImport("mfplat.dll", ExactSpelling = true)]
    private static extern int MFCreateSample(out IntPtr sample);
    [DllImport("mfplat.dll", ExactSpelling = true)]
    private static extern int MFCreateMemoryBuffer(uint maxLength, out IntPtr buffer);
    [DllImport("ole32.dll", ExactSpelling = true)]
    private static extern int CoInitializeEx(IntPtr reserved, uint coInit);
    [DllImport("ole32.dll", ExactSpelling = true)]
    private static extern void CoUninitialize();
    [DllImport("ole32.dll", ExactSpelling = true)]
    private static extern int CoCreateInstance(ref Guid clsid, IntPtr outer, uint clsContext, ref Guid iid, out IntPtr instance);

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
            if (_transform != IntPtr.Zero)
            {
                try { ProcessMessage(_transform, MftMessageNotifyEndStreaming, IntPtr.Zero); } catch { /* ignore */ }
                try { Release(_transform); } catch { /* ignore */ }
                _transform = IntPtr.Zero;
            }
            if (_mfStarted)
            {
                try { MFShutdown(); } catch { /* ignore */ }
                _mfStarted = false;
            }
        }
    }
}
