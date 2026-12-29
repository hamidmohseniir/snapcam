#pragma once

#include <cstdint>

namespace snapcam {

// Named Windows IPC objects shared with VirtualCamWriter.cs
constexpr const wchar_t* kSharedMemoryName = L"Local\\SnapCamSharedFrameBuffer_v1";
constexpr const wchar_t* kFrameReadyEventName = L"Local\\SnapCamSharedFrameEvent_v1";
// Global namespace twins: the Media Foundation source runs in Frame Server
// (session 0) and creates these; the app writer dual-writes Local + Global.
constexpr const wchar_t* kGlobalSharedMemoryName = L"Global\\SnapCamSharedFrameBuffer_v1";
constexpr const wchar_t* kGlobalFrameReadyEventName = L"Global\\SnapCamSharedFrameEvent_v1";

// Fixed magic ("SNAPCAM1" in little-endian ASCII)
constexpr uint64_t kSharedMagic = 0x314D414350414E53ULL;
constexpr uint32_t kSharedVersion = 1;

constexpr uint32_t kMaxWidth = 1920;
constexpr uint32_t kMaxHeight = 1080;
constexpr uint32_t kMaxBytesPerPixel = 4; // BGRA32 max
constexpr uint32_t kRingSlotCount = 3;
constexpr uint32_t kSlotPayloadSize = kMaxWidth * kMaxHeight * kMaxBytesPerPixel; // 8,294,400 bytes

// Pixel formats supported across IPC
enum class PixelFormat : uint32_t {
    Rgb24  = 1,
    Bgra32 = 2,
    Nv12   = 3,
};

// Bit flags in SharedHeader::flags
constexpr uint32_t kFlagPaused       = 1u << 0;
constexpr uint32_t kFlagConnected    = 1u << 1;
constexpr uint32_t kFlagMirrored     = 1u << 2;

#pragma pack(push, 1)
// Exact 64-byte header matching SnapCam.Windows.Services.VirtualCamWriter.SharedHeader
struct SharedHeader {
    uint64_t magic;          // offset 0  (8)
    uint32_t version;        // offset 8  (4)
    uint32_t slotCount;      // offset 12 (4)
    uint32_t slotSize;       // offset 16 (4)
    uint32_t activeSlot;     // offset 20 (4) - most recently completed slot index [0..slotCount-1]
    uint32_t width;          // offset 24 (4)
    uint32_t height;         // offset 28 (4)
    uint32_t stride;         // offset 32 (4)
    uint32_t pixelFormat;    // offset 36 (4) - PixelFormat enum value
    uint32_t flags;          // offset 40 (4) - kFlag* bitmask
    uint32_t dataSize;       // offset 44 (4) - valid bytes written in active slot
    uint64_t frameIndex;     // offset 48 (8) - monotonically increasing counter
    int64_t  timestamp100ns; // offset 56 (8) - reference timestamp in 100ns ticks
};
#pragma pack(pop)

static_assert(sizeof(SharedHeader) == 64, "SharedHeader must be exactly 64 bytes for C# IPC parity");

constexpr uint64_t kTotalSharedMemorySize =
    static_cast<uint64_t>(sizeof(SharedHeader)) +
    static_cast<uint64_t>(kRingSlotCount) * static_cast<uint64_t>(kSlotPayloadSize);

} // namespace snapcam
