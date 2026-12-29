#pragma once

#include <windows.h>
#include <dshow.h>
#include <strmif.h>
#include <atomic>
#include <cstdint>
#include <vector>

#include "SharedFrameBuffer.h"

// {B9F4E8A2-4C61-4E53-9B2D-7F1A2C3D4E5F}
DEFINE_GUID(CLSID_SnapCamVirtualCam,
    0xb9f4e8a2, 0x4c61, 0x4e53, 0x9b, 0x2d, 0x7f, 0x1a, 0x2c, 0x3d, 0x4e, 0x5f);

extern const wchar_t* const kSnapCamFilterName;
extern std::atomic<long> g_dllRefCount;

class SnapCamOutputPin;

class SnapCamFilter final : public IBaseFilter, public IAMFilterMiscFlags {
public:
    SnapCamFilter();
    ~SnapCamFilter();

    // IUnknown
    STDMETHODIMP QueryInterface(REFIID riid, void** ppv) override;
    STDMETHODIMP_(ULONG) AddRef() override;
    STDMETHODIMP_(ULONG) Release() override;

    // IPersist
    STDMETHODIMP GetClassID(CLSID* pClsID) override;

    // IMediaFilter
    STDMETHODIMP Stop() override;
    STDMETHODIMP Pause() override;
    STDMETHODIMP Run(REFERENCE_TIME tStart) override;
    STDMETHODIMP GetState(DWORD dwMilliSecsTimeout, FILTER_STATE* State) override;
    STDMETHODIMP SetSyncSource(IReferenceClock* pClock) override;
    STDMETHODIMP GetSyncSource(IReferenceClock** ppClock) override;

    // IBaseFilter
    STDMETHODIMP EnumPins(IEnumPins** ppEnum) override;
    STDMETHODIMP FindPin(LPCWSTR Id, IPin** ppPin) override;
    STDMETHODIMP QueryFilterInfo(FILTER_INFO* pInfo) override;
    STDMETHODIMP JoinFilterGraph(IFilterGraph* pGraph, LPCWSTR pName) override;
    STDMETHODIMP QueryVendorInfo(LPWSTR* pVendorInfo) override;

    // IAMFilterMiscFlags
    ULONG STDMETHODCALLTYPE GetMiscFlags() override;

    // Helpers
    CRITICAL_SECTION* GetLock() { return &m_lock; }
    FILTER_STATE GetFilterState() const { return m_state; }
    REFERENCE_TIME GetStartTime() const { return m_tStart; }
    IReferenceClock* GetClock() const { return m_clock; }
    SnapCamOutputPin* GetOutputPin() const { return m_outputPin; }

private:
    std::atomic<ULONG> m_refCount{1};
    CRITICAL_SECTION m_lock{};
    FILTER_STATE m_state{State_Stopped};
    IFilterGraph* m_graph{nullptr};
    IReferenceClock* m_clock{nullptr};
    REFERENCE_TIME m_tStart{0};
    wchar_t m_name[128]{};
    SnapCamOutputPin* m_outputPin{nullptr};
};

class SnapCamOutputPin final : public IPin, public IAMStreamConfig, public IKsPropertySet {
public:
    explicit SnapCamOutputPin(SnapCamFilter* parent);
    ~SnapCamOutputPin();

    // IUnknown
    STDMETHODIMP QueryInterface(REFIID riid, void** ppv) override;
    STDMETHODIMP_(ULONG) AddRef() override;
    STDMETHODIMP_(ULONG) Release() override;

    // IPin
    STDMETHODIMP Connect(IPin* pReceivePin, const AM_MEDIA_TYPE* pmt) override;
    STDMETHODIMP ReceiveConnection(IPin* pConnector, const AM_MEDIA_TYPE* pmt) override;
    STDMETHODIMP Disconnect() override;
    STDMETHODIMP ConnectedTo(IPin** pPin) override;
    STDMETHODIMP ConnectionMediaType(AM_MEDIA_TYPE* pmt) override;
    STDMETHODIMP QueryPinInfo(PIN_INFO* pInfo) override;
    STDMETHODIMP QueryDirection(PIN_DIRECTION* pPinDir) override;
    STDMETHODIMP QueryId(LPWSTR* Id) override;
    STDMETHODIMP QueryAccept(const AM_MEDIA_TYPE* pmt) override;
    STDMETHODIMP EnumMediaTypes(IEnumMediaTypes** ppEnum) override;
    STDMETHODIMP QueryInternalConnections(IPin** apPin, ULONG* nPin) override;
    STDMETHODIMP EndOfStream() override;
    STDMETHODIMP BeginFlush() override;
    STDMETHODIMP EndFlush() override;
    STDMETHODIMP NewSegment(REFERENCE_TIME tStart, REFERENCE_TIME tStop, double dRate) override;

    // IAMStreamConfig
    STDMETHODIMP SetFormat(AM_MEDIA_TYPE* pmt) override;
    STDMETHODIMP GetFormat(AM_MEDIA_TYPE** ppmt) override;
    STDMETHODIMP GetNumberOfCapabilities(int* piCount, int* piSize) override;
    STDMETHODIMP GetStreamCaps(int iIndex, AM_MEDIA_TYPE** ppmt, BYTE* pSCC) override;

    // IKsPropertySet
    STDMETHODIMP Set(REFGUID guidPropSet, DWORD dwPropID, LPVOID pInstanceData,
                     DWORD cbInstanceData, LPVOID pPropData, DWORD cbPropData) override;
    STDMETHODIMP Get(REFGUID guidPropSet, DWORD dwPropID, LPVOID pInstanceData,
                     DWORD cbInstanceData, LPVOID pPropData, DWORD cbPropData,
                     DWORD* pcbReturned) override;
    STDMETHODIMP QuerySupported(REFGUID guidPropSet, DWORD dwPropID, DWORD* pTypeSupport) override;

    HRESULT OnStateTransition(FILTER_STATE newState);

private:
    static DWORD WINAPI PushThreadProc(LPVOID param);
    void PushLoop();
    bool EnsureSharedMemory();
    void CloseSharedMemory();
    void FillFrame(BYTE* dest, DWORD destCapacity, DWORD& actualSize,
                   uint32_t targetW, uint32_t targetH, const GUID& subtype);
    void FillPlaceholderFrame(BYTE* dest, uint32_t w, uint32_t h, const GUID& subtype);
    void CopyFromShared(BYTE* dest, uint32_t w, uint32_t h, const GUID& subtype,
                        const snapcam::SharedHeader& hdr, const uint8_t* src);
    HRESULT BuildMediaType(int index, AM_MEDIA_TYPE* pmt) const;

    SnapCamFilter* m_parent{nullptr};
    std::atomic<ULONG> m_refCount{1};
    IPin* m_connectedPin{nullptr};
    IMemInputPin* m_memInputPin{nullptr};
    IMemAllocator* m_allocator{nullptr};
    AM_MEDIA_TYPE m_mediaType{};
    bool m_hasMediaType{false};

    int m_activeFormatIndex{0};
    uint32_t m_width{1280};
    uint32_t m_height{720};
    int64_t m_avgTimePerFrame{333333}; // 30 FPS default

    HANDLE m_pushThread{nullptr};
    HANDLE m_stopEvent{nullptr};
    std::atomic<bool> m_running{false};

    HANDLE m_mmfHandle{nullptr};
    uint8_t* m_mmfView{nullptr};
    HANDLE m_frameEvent{nullptr};
    uint64_t m_lastFrameIndex{0};
};

class SnapCamClassFactory final : public IClassFactory {
public:
    SnapCamClassFactory();
    ~SnapCamClassFactory();
    STDMETHODIMP QueryInterface(REFIID riid, void** ppv) override;
    STDMETHODIMP_(ULONG) AddRef() override;
    STDMETHODIMP_(ULONG) Release() override;
    STDMETHODIMP CreateInstance(IUnknown* pUnkOuter, REFIID riid, void** ppv) override;
    STDMETHODIMP LockServer(BOOL fLock) override;

private:
    std::atomic<ULONG> m_refCount{1};
};
