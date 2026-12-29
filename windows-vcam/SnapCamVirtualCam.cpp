#include <initguid.h>
#include "SnapCamVirtualCam.h"
#include <olectl.h>
#include <strsafe.h>
#include <algorithm>
#include <cstring>

const wchar_t* const kSnapCamFilterName = L"SnapCam Camera";
std::atomic<long> g_dllRefCount{0};
static HINSTANCE g_hInstance = nullptr;

namespace {

struct FormatSpec {
    uint32_t width;
    uint32_t height;
    uint32_t fps;
    int bitsPerPixel;
    bool isRgb24; // false = NV12
};

// Advertise standard 720p/1080p @ 30/60 FPS capabilities for RGB24 and NV12
constexpr FormatSpec kSupportedFormats[] = {
    {1920, 1080, 30, 24, true},
    {1920, 1080, 60, 24, true},
    {1280,  720, 30, 24, true},
    {1280,  720, 60, 24, true},
    {1920, 1080, 30, 12, false},
    {1280,  720, 30, 12, false},
};

constexpr int kFormatCount = static_cast<int>(sizeof(kSupportedFormats) / sizeof(kSupportedFormats[0]));

// Helpers to copy and free AM_MEDIA_TYPE without linking BaseClasses
void FreeMediaTypeFields(AM_MEDIA_TYPE& mt) {
    if (mt.cbFormat != 0 && mt.pbFormat != nullptr) {
        CoTaskMemFree(mt.pbFormat);
        mt.cbFormat = 0;
        mt.pbFormat = nullptr;
    }
    if (mt.pUnk != nullptr) {
        mt.pUnk->Release();
        mt.pUnk = nullptr;
    }
}

HRESULT CopyMediaTypeStruct(AM_MEDIA_TYPE* dest, const AM_MEDIA_TYPE* src) {
    if (!dest || !src) return E_POINTER;
    *dest = *src;
    if (src->cbFormat != 0 && src->pbFormat != nullptr) {
        dest->pbFormat = static_cast<BYTE*>(CoTaskMemAlloc(src->cbFormat));
        if (!dest->pbFormat) return E_OUTOFMEMORY;
        std::memcpy(dest->pbFormat, src->pbFormat, src->cbFormat);
    } else {
        dest->cbFormat = 0;
        dest->pbFormat = nullptr;
    }
    if (dest->pUnk) dest->pUnk->AddRef();
    return S_OK;
}

AM_MEDIA_TYPE* CreateMediaTypeAlloc(const AM_MEDIA_TYPE* src) {
    auto* pmt = static_cast<AM_MEDIA_TYPE*>(CoTaskMemAlloc(sizeof(AM_MEDIA_TYPE)));
    if (!pmt) return nullptr;
    if (FAILED(CopyMediaTypeStruct(pmt, src))) {
        CoTaskMemFree(pmt);
        return nullptr;
    }
    return pmt;
}

// Minimal IEnumPins implementation for single output pin
class SinglePinEnum final : public IEnumPins {
public:
    explicit SinglePinEnum(IPin* pin, ULONG pos = 0) : m_pin(pin), m_pos(pos) {
        if (m_pin) m_pin->AddRef();
    }
    ~SinglePinEnum() {
        if (m_pin) m_pin->Release();
    }
    STDMETHODIMP QueryInterface(REFIID riid, void** ppv) override {
        if (!ppv) return E_POINTER;
        if (riid == IID_IUnknown || riid == IID_IEnumPins) {
            *ppv = static_cast<IEnumPins*>(this);
            AddRef();
            return S_OK;
        }
        *ppv = nullptr;
        return E_NOINTERFACE;
    }
    STDMETHODIMP_(ULONG) AddRef() override { return ++m_ref; }
    STDMETHODIMP_(ULONG) Release() override {
        ULONG r = --m_ref;
        if (r == 0) delete this;
        return r;
    }
    STDMETHODIMP Next(ULONG cPins, IPin** ppPins, ULONG* pcFetched) override {
        if (!ppPins) return E_POINTER;
        if (pcFetched) *pcFetched = 0;
        ULONG fetched = 0;
        if (m_pos == 0 && cPins > 0 && m_pin) {
            m_pin->AddRef();
            ppPins[0] = m_pin;
            m_pos = 1;
            fetched = 1;
        }
        if (pcFetched) *pcFetched = fetched;
        return (fetched == cPins) ? S_OK : S_FALSE;
    }
    STDMETHODIMP Skip(ULONG cPins) override {
        m_pos = (m_pos + cPins > 1) ? 1 : m_pos + cPins;
        return (cPins == 0 || m_pos < 1) ? S_OK : S_FALSE;
    }
    STDMETHODIMP Reset() override {
        m_pos = 0;
        return S_OK;
    }
    STDMETHODIMP Clone(IEnumPins** ppEnum) override {
        if (!ppEnum) return E_POINTER;
        *ppEnum = new (std::nothrow) SinglePinEnum(m_pin, m_pos);
        return *ppEnum ? S_OK : E_OUTOFMEMORY;
    }

private:
    std::atomic<ULONG> m_ref{1};
    IPin* m_pin{nullptr};
    ULONG m_pos{0};
};

// Minimal IEnumMediaTypes implementation
class MediaTypeEnum final : public IEnumMediaTypes {
public:
    MediaTypeEnum(SnapCamOutputPin* pin, int pos = 0) : m_pin(pin), m_pos(pos) {
        if (m_pin) m_pin->AddRef();
    }
    ~MediaTypeEnum() {
        if (m_pin) m_pin->Release();
    }
    STDMETHODIMP QueryInterface(REFIID riid, void** ppv) override {
        if (!ppv) return E_POINTER;
        if (riid == IID_IUnknown || riid == IID_IEnumMediaTypes) {
            *ppv = static_cast<IEnumMediaTypes*>(this);
            AddRef();
            return S_OK;
        }
        *ppv = nullptr;
        return E_NOINTERFACE;
    }
    STDMETHODIMP_(ULONG) AddRef() override { return ++m_ref; }
    STDMETHODIMP_(ULONG) Release() override {
        ULONG r = --m_ref;
        if (r == 0) delete this;
        return r;
    }
    STDMETHODIMP Next(ULONG cMediaTypes, AM_MEDIA_TYPE** ppMediaTypes, ULONG* pcFetched) override {
        if (!ppMediaTypes) return E_POINTER;
        if (pcFetched) *pcFetched = 0;
        ULONG fetched = 0;
        while (fetched < cMediaTypes && m_pos < kFormatCount) {
            AM_MEDIA_TYPE* pmt = nullptr;
            if (FAILED(m_pin->GetStreamCaps(m_pos, &pmt, nullptr)) && !pmt) break;
            ppMediaTypes[fetched++] = pmt;
            ++m_pos;
        }
        if (pcFetched) *pcFetched = fetched;
        return (fetched == cMediaTypes) ? S_OK : S_FALSE;
    }
    STDMETHODIMP Skip(ULONG cMediaTypes) override {
        m_pos += static_cast<int>(cMediaTypes);
        if (m_pos > kFormatCount) m_pos = kFormatCount;
        return (m_pos < kFormatCount) ? S_OK : S_FALSE;
    }
    STDMETHODIMP Reset() override {
        m_pos = 0;
        return S_OK;
    }
    STDMETHODIMP Clone(IEnumMediaTypes** ppEnum) override {
        if (!ppEnum) return E_POINTER;
        *ppEnum = new (std::nothrow) MediaTypeEnum(m_pin, m_pos);
        return *ppEnum ? S_OK : E_OUTOFMEMORY;
    }

private:
    std::atomic<ULONG> m_ref{1};
    SnapCamOutputPin* m_pin{nullptr};
    int m_pos{0};
};

// Registry helper for COM registration
HRESULT SetRegValue(HKEY root, const wchar_t* subKey, const wchar_t* valueName, const wchar_t* data) {
    HKEY hKey = nullptr;
    LONG lr = RegCreateKeyExW(root, subKey, 0, nullptr, REG_OPTION_NON_VOLATILE, KEY_WRITE, nullptr, &hKey, nullptr);
    if (lr != ERROR_SUCCESS) return HRESULT_FROM_WIN32(lr);
    const DWORD bytes = static_cast<DWORD>((std::wcslen(data) + 1) * sizeof(wchar_t));
    lr = RegSetValueExW(hKey, valueName, 0, REG_SZ, reinterpret_cast<const BYTE*>(data), bytes);
    RegCloseKey(hKey);
    return HRESULT_FROM_WIN32(lr);
}

} // namespace

// ============================================================================
// SnapCamFilter
// ============================================================================

SnapCamFilter::SnapCamFilter() {
    g_dllRefCount.fetch_add(1);
    InitializeCriticalSection(&m_lock);
    StringCchCopyW(m_name, 128, kSnapCamFilterName);
    m_outputPin = new SnapCamOutputPin(this);
}

SnapCamFilter::~SnapCamFilter() {
    if (m_clock) {
        m_clock->Release();
        m_clock = nullptr;
    }
    if (m_outputPin) {
        delete m_outputPin;
        m_outputPin = nullptr;
    }
    DeleteCriticalSection(&m_lock);
    g_dllRefCount.fetch_sub(1);
}

STDMETHODIMP SnapCamFilter::QueryInterface(REFIID riid, void** ppv) {
    if (!ppv) return E_POINTER;
    if (riid == IID_IUnknown || riid == IID_IPersist || riid == IID_IMediaFilter || riid == IID_IBaseFilter) {
        *ppv = static_cast<IBaseFilter*>(this);
        AddRef();
        return S_OK;
    }
    if (riid == IID_IAMFilterMiscFlags) {
        *ppv = static_cast<IAMFilterMiscFlags*>(this);
        AddRef();
        return S_OK;
    }
    *ppv = nullptr;
    return E_NOINTERFACE;
}

STDMETHODIMP_(ULONG) SnapCamFilter::AddRef() { return ++m_refCount; }
STDMETHODIMP_(ULONG) SnapCamFilter::Release() {
    ULONG r = --m_refCount;
    if (r == 0) delete this;
    return r;
}

STDMETHODIMP SnapCamFilter::GetClassID(CLSID* pClsID) {
    if (!pClsID) return E_POINTER;
    *pClsID = CLSID_SnapCamVirtualCam;
    return S_OK;
}

STDMETHODIMP SnapCamFilter::Stop() {
    EnterCriticalSection(&m_lock);
    m_state = State_Stopped;
    HRESULT hr = m_outputPin ? m_outputPin->OnStateTransition(State_Stopped) : S_OK;
    LeaveCriticalSection(&m_lock);
    return hr;
}

STDMETHODIMP SnapCamFilter::Pause() {
    EnterCriticalSection(&m_lock);
    m_state = State_Paused;
    HRESULT hr = m_outputPin ? m_outputPin->OnStateTransition(State_Paused) : S_OK;
    LeaveCriticalSection(&m_lock);
    return hr;
}

STDMETHODIMP SnapCamFilter::Run(REFERENCE_TIME tStart) {
    EnterCriticalSection(&m_lock);
    m_tStart = tStart;
    m_state = State_Running;
    HRESULT hr = m_outputPin ? m_outputPin->OnStateTransition(State_Running) : S_OK;
    LeaveCriticalSection(&m_lock);
    return hr;
}

STDMETHODIMP SnapCamFilter::GetState(DWORD, FILTER_STATE* State) {
    if (!State) return E_POINTER;
    EnterCriticalSection(&m_lock);
    *State = m_state;
    LeaveCriticalSection(&m_lock);
    return S_OK;
}

STDMETHODIMP SnapCamFilter::SetSyncSource(IReferenceClock* pClock) {
    EnterCriticalSection(&m_lock);
    if (m_clock) m_clock->Release();
    m_clock = pClock;
    if (m_clock) m_clock->AddRef();
    LeaveCriticalSection(&m_lock);
    return S_OK;
}

STDMETHODIMP SnapCamFilter::GetSyncSource(IReferenceClock** ppClock) {
    if (!ppClock) return E_POINTER;
    EnterCriticalSection(&m_lock);
    *ppClock = m_clock;
    if (m_clock) m_clock->AddRef();
    LeaveCriticalSection(&m_lock);
    return S_OK;
}

STDMETHODIMP SnapCamFilter::EnumPins(IEnumPins** ppEnum) {
    if (!ppEnum) return E_POINTER;
    *ppEnum = new (std::nothrow) SinglePinEnum(m_outputPin);
    return *ppEnum ? S_OK : E_OUTOFMEMORY;
}

STDMETHODIMP SnapCamFilter::FindPin(LPCWSTR Id, IPin** ppPin) {
    if (!Id || !ppPin) return E_POINTER;
    if (std::wcscmp(Id, L"Capture") == 0 && m_outputPin) {
        m_outputPin->AddRef();
        *ppPin = m_outputPin;
        return S_OK;
    }
    *ppPin = nullptr;
    return VFW_E_NOT_FOUND;
}

STDMETHODIMP SnapCamFilter::QueryFilterInfo(FILTER_INFO* pInfo) {
    if (!pInfo) return E_POINTER;
    StringCchCopyW(pInfo->achName, 128, m_name);
    pInfo->pGraph = m_graph;
    if (m_graph) m_graph->AddRef();
    return S_OK;
}

STDMETHODIMP SnapCamFilter::JoinFilterGraph(IFilterGraph* pGraph, LPCWSTR pName) {
    EnterCriticalSection(&m_lock);
    m_graph = pGraph;
    if (pName && pName[0] != L'\0') {
        StringCchCopyW(m_name, 128, pName);
    }
    LeaveCriticalSection(&m_lock);
    return S_OK;
}

STDMETHODIMP SnapCamFilter::QueryVendorInfo(LPWSTR* pVendorInfo) {
    if (!pVendorInfo) return E_POINTER;
    *pVendorInfo = nullptr;
    return E_NOTIMPL;
}

ULONG STDMETHODCALLTYPE SnapCamFilter::GetMiscFlags() {
    return AM_FILTER_MISC_FLAGS_IS_SOURCE;
}

// ============================================================================
// SnapCamOutputPin
// ============================================================================

SnapCamOutputPin::SnapCamOutputPin(SnapCamFilter* parent) : m_parent(parent) {
    m_stopEvent = CreateEventW(nullptr, TRUE, FALSE, nullptr);
    ZeroMemory(&m_mediaType, sizeof(m_mediaType));
    BuildMediaType(m_activeFormatIndex, &m_mediaType);
    m_hasMediaType = true;
}

SnapCamOutputPin::~SnapCamOutputPin() {
    OnStateTransition(State_Stopped);
    Disconnect();
    CloseSharedMemory();
    FreeMediaTypeFields(m_mediaType);
    if (m_stopEvent) {
        CloseHandle(m_stopEvent);
        m_stopEvent = nullptr;
    }
}

STDMETHODIMP SnapCamOutputPin::QueryInterface(REFIID riid, void** ppv) {
    if (!ppv) return E_POINTER;
    if (riid == IID_IUnknown || riid == IID_IPin) {
        *ppv = static_cast<IPin*>(this);
        AddRef();
        return S_OK;
    }
    if (riid == IID_IAMStreamConfig) {
        *ppv = static_cast<IAMStreamConfig*>(this);
        AddRef();
        return S_OK;
    }
    if (riid == IID_IKsPropertySet) {
        *ppv = static_cast<IKsPropertySet*>(this);
        AddRef();
        return S_OK;
    }
    *ppv = nullptr;
    return E_NOINTERFACE;
}

STDMETHODIMP_(ULONG) SnapCamOutputPin::AddRef() {
    return m_parent ? m_parent->AddRef() : ++m_refCount;
}

STDMETHODIMP_(ULONG) SnapCamOutputPin::Release() {
    return m_parent ? m_parent->Release() : --m_refCount;
}

HRESULT SnapCamOutputPin::BuildMediaType(int index, AM_MEDIA_TYPE* pmt) const {
    if (!pmt || index < 0 || index >= kFormatCount) return E_INVALIDARG;
    const FormatSpec& f = kSupportedFormats[index];

    ZeroMemory(pmt, sizeof(AM_MEDIA_TYPE));
    auto* vih = static_cast<VIDEOINFOHEADER*>(CoTaskMemAlloc(sizeof(VIDEOINFOHEADER)));
    if (!vih) return E_OUTOFMEMORY;
    ZeroMemory(vih, sizeof(VIDEOINFOHEADER));

    vih->AvgTimePerFrame = 10000000LL / static_cast<int64_t>(f.fps);
    vih->bmiHeader.biSize = sizeof(BITMAPINFOHEADER);
    vih->bmiHeader.biWidth = static_cast<LONG>(f.width);
    vih->bmiHeader.biHeight = static_cast<LONG>(f.height);
    vih->bmiHeader.biPlanes = 1;
    vih->bmiHeader.biBitCount = static_cast<WORD>(f.bitsPerPixel);
    vih->bmiHeader.biCompression = f.isRgb24 ? BI_RGB : MAKEFOURCC('N', 'V', '1', '2');
    vih->bmiHeader.biSizeImage = f.isRgb24
        ? (f.width * f.height * 3)
        : (f.width * f.height * 3 / 2);
    vih->dwBitRate = static_cast<DWORD>(static_cast<uint64_t>(vih->bmiHeader.biSizeImage) * 8ULL * f.fps);

    pmt->majortype = MEDIATYPE_Video;
    pmt->subtype = f.isRgb24 ? MEDIASUBTYPE_RGB24 : MEDIASUBTYPE_NV12;
    pmt->bFixedSizeSamples = TRUE;
    pmt->bTemporalCompression = FALSE;
    pmt->lSampleSize = vih->bmiHeader.biSizeImage;
    pmt->formattype = FORMAT_VideoInfo;
    pmt->cbFormat = sizeof(VIDEOINFOHEADER);
    pmt->pbFormat = reinterpret_cast<BYTE*>(vih);
    return S_OK;
}

STDMETHODIMP SnapCamOutputPin::Connect(IPin* pReceivePin, const AM_MEDIA_TYPE* pmt) {
    if (!pReceivePin) return E_POINTER;
    if (m_connectedPin) return VFW_E_ALREADY_CONNECTED;

    AM_MEDIA_TYPE chosen{};
    bool found = false;
    if (pmt) {
        if (QueryAccept(pmt) == S_OK && SUCCEEDED(CopyMediaTypeStruct(&chosen, pmt))) {
            found = true;
        }
    } else {
        if (SUCCEEDED(BuildMediaType(m_activeFormatIndex, &chosen))) {
            found = true;
        }
    }
    if (!found) return VFW_E_NO_ACCEPTABLE_TYPES;

    HRESULT hr = pReceivePin->ReceiveConnection(this, &chosen);
    if (FAILED(hr)) {
        FreeMediaTypeFields(chosen);
        return hr;
    }

    IMemInputPin* memIn = nullptr;
    hr = pReceivePin->QueryInterface(IID_IMemInputPin, reinterpret_cast<void**>(&memIn));
    if (FAILED(hr)) {
        pReceivePin->Disconnect();
        FreeMediaTypeFields(chosen);
        return hr;
    }

    IMemAllocator* alloc = nullptr;
    hr = memIn->GetAllocator(&alloc);
    if (FAILED(hr) || !alloc) {
        hr = CoCreateInstance(CLSID_MemoryAllocator, nullptr, CLSCTX_INPROC_SERVER,
                              IID_IMemAllocator, reinterpret_cast<void**>(&alloc));
    }
    if (FAILED(hr) || !alloc) {
        memIn->Release();
        pReceivePin->Disconnect();
        FreeMediaTypeFields(chosen);
        return hr;
    }

    ALLOCATOR_PROPERTIES req{}, actual{};
    req.cBuffers = 3;
    req.cbBuffer = static_cast<long>(chosen.lSampleSize > 0 ? chosen.lSampleSize : snapcam::kSlotPayloadSize);
    req.cbAlign = 1;
    hr = alloc->SetProperties(&req, &actual);
    if (FAILED(hr) || actual.cbBuffer < req.cbBuffer) {
        alloc->Release();
        memIn->Release();
        pReceivePin->Disconnect();
        FreeMediaTypeFields(chosen);
        return FAILED(hr) ? hr : VFW_E_BUFFER_NOTSET;
    }
    hr = memIn->NotifyAllocator(alloc, FALSE);
    if (FAILED(hr)) {
        alloc->Release();
        memIn->Release();
        pReceivePin->Disconnect();
        FreeMediaTypeFields(chosen);
        return hr;
    }

    FreeMediaTypeFields(m_mediaType);
    m_mediaType = chosen;
    m_hasMediaType = true;

    if (m_mediaType.formattype == FORMAT_VideoInfo && m_mediaType.pbFormat) {
        auto* vih = reinterpret_cast<const VIDEOINFOHEADER*>(m_mediaType.pbFormat);
        m_width = static_cast<uint32_t>(std::abs(vih->bmiHeader.biWidth));
        m_height = static_cast<uint32_t>(std::abs(vih->bmiHeader.biHeight));
        if (vih->AvgTimePerFrame > 0) m_avgTimePerFrame = vih->AvgTimePerFrame;
    }

    m_connectedPin = pReceivePin;
    m_connectedPin->AddRef();
    m_memInputPin = memIn;
    m_allocator = alloc;
    return S_OK;
}

STDMETHODIMP SnapCamOutputPin::ReceiveConnection(IPin*, const AM_MEDIA_TYPE*) {
    return E_UNEXPECTED; // Output pin does not accept incoming connections
}

STDMETHODIMP SnapCamOutputPin::Disconnect() {
    if (!m_connectedPin) return S_FALSE;
    OnStateTransition(State_Stopped);
    if (m_allocator) {
        m_allocator->Decommit();
        m_allocator->Release();
        m_allocator = nullptr;
    }
    if (m_memInputPin) {
        m_memInputPin->Release();
        m_memInputPin = nullptr;
    }
    m_connectedPin->Release();
    m_connectedPin = nullptr;
    return S_OK;
}

STDMETHODIMP SnapCamOutputPin::ConnectedTo(IPin** pPin) {
    if (!pPin) return E_POINTER;
    if (!m_connectedPin) {
        *pPin = nullptr;
        return VFW_E_NOT_CONNECTED;
    }
    *pPin = m_connectedPin;
    m_connectedPin->AddRef();
    return S_OK;
}

STDMETHODIMP SnapCamOutputPin::ConnectionMediaType(AM_MEDIA_TYPE* pmt) {
    if (!pmt) return E_POINTER;
    if (!m_connectedPin || !m_hasMediaType) return VFW_E_NOT_CONNECTED;
    return CopyMediaTypeStruct(pmt, &m_mediaType);
}

STDMETHODIMP SnapCamOutputPin::QueryPinInfo(PIN_INFO* pInfo) {
    if (!pInfo) return E_POINTER;
    pInfo->pFilter = m_parent;
    if (m_parent) m_parent->AddRef();
    pInfo->dir = PINDIR_OUTPUT;
    StringCchCopyW(pInfo->achName, 128, L"Capture");
    return S_OK;
}

STDMETHODIMP SnapCamOutputPin::QueryDirection(PIN_DIRECTION* pPinDir) {
    if (!pPinDir) return E_POINTER;
    *pPinDir = PINDIR_OUTPUT;
    return S_OK;
}

STDMETHODIMP SnapCamOutputPin::QueryId(LPWSTR* Id) {
    if (!Id) return E_POINTER;
    const size_t bytes = (std::wcslen(L"Capture") + 1) * sizeof(wchar_t);
    *Id = static_cast<LPWSTR>(CoTaskMemAlloc(bytes));
    if (!*Id) return E_OUTOFMEMORY;
    std::memcpy(*Id, L"Capture", bytes);
    return S_OK;
}

STDMETHODIMP SnapCamOutputPin::QueryAccept(const AM_MEDIA_TYPE* pmt) {
    if (!pmt) return E_POINTER;
    if (pmt->majortype != MEDIATYPE_Video) return S_FALSE;
    if (pmt->subtype != MEDIASUBTYPE_RGB24 && pmt->subtype != MEDIASUBTYPE_NV12) return S_FALSE;
    if (pmt->formattype != FORMAT_VideoInfo || !pmt->pbFormat || pmt->cbFormat < sizeof(VIDEOINFOHEADER)) {
        return S_FALSE;
    }
    auto* vih = reinterpret_cast<const VIDEOINFOHEADER*>(pmt->pbFormat);
    const uint32_t w = static_cast<uint32_t>(std::abs(vih->bmiHeader.biWidth));
    const uint32_t h = static_cast<uint32_t>(std::abs(vih->bmiHeader.biHeight));
    if (w == 0 || h == 0 || w > snapcam::kMaxWidth || h > snapcam::kMaxHeight) return S_FALSE;
    return S_OK;
}

STDMETHODIMP SnapCamOutputPin::EnumMediaTypes(IEnumMediaTypes** ppEnum) {
    if (!ppEnum) return E_POINTER;
    *ppEnum = new (std::nothrow) MediaTypeEnum(this);
    return *ppEnum ? S_OK : E_OUTOFMEMORY;
}

STDMETHODIMP SnapCamOutputPin::QueryInternalConnections(IPin**, ULONG*) {
    return E_NOTIMPL;
}

STDMETHODIMP SnapCamOutputPin::EndOfStream() { return E_UNEXPECTED; }
STDMETHODIMP SnapCamOutputPin::BeginFlush() { return E_UNEXPECTED; }
STDMETHODIMP SnapCamOutputPin::EndFlush() { return E_UNEXPECTED; }
STDMETHODIMP SnapCamOutputPin::NewSegment(REFERENCE_TIME, REFERENCE_TIME, double) { return S_OK; }

// IAMStreamConfig
STDMETHODIMP SnapCamOutputPin::SetFormat(AM_MEDIA_TYPE* pmt) {
    if (!pmt) return E_POINTER;
    if (m_connectedPin) return VFW_E_ALREADY_CONNECTED;
    if (QueryAccept(pmt) != S_OK) return VFW_E_TYPE_NOT_ACCEPTED;
    FreeMediaTypeFields(m_mediaType);
    HRESULT hr = CopyMediaTypeStruct(&m_mediaType, pmt);
    if (SUCCEEDED(hr)) {
        m_hasMediaType = true;
        auto* vih = reinterpret_cast<const VIDEOINFOHEADER*>(m_mediaType.pbFormat);
        m_width = static_cast<uint32_t>(std::abs(vih->bmiHeader.biWidth));
        m_height = static_cast<uint32_t>(std::abs(vih->bmiHeader.biHeight));
        if (vih->AvgTimePerFrame > 0) m_avgTimePerFrame = vih->AvgTimePerFrame;
    }
    return hr;
}

STDMETHODIMP SnapCamOutputPin::GetFormat(AM_MEDIA_TYPE** ppmt) {
    if (!ppmt) return E_POINTER;
    *ppmt = CreateMediaTypeAlloc(&m_mediaType);
    return *ppmt ? S_OK : E_OUTOFMEMORY;
}

STDMETHODIMP SnapCamOutputPin::GetNumberOfCapabilities(int* piCount, int* piSize) {
    if (!piCount || !piSize) return E_POINTER;
    *piCount = kFormatCount;
    *piSize = sizeof(VIDEO_STREAM_CONFIG_CAPS);
    return S_OK;
}

STDMETHODIMP SnapCamOutputPin::GetStreamCaps(int iIndex, AM_MEDIA_TYPE** ppmt, BYTE* pSCC) {
    if (iIndex < 0 || iIndex >= kFormatCount) return S_FALSE;
    if (!ppmt) return E_POINTER;

    AM_MEDIA_TYPE mt{};
    HRESULT hr = BuildMediaType(iIndex, &mt);
    if (FAILED(hr)) return hr;
    *ppmt = CreateMediaTypeAlloc(&mt);
    FreeMediaTypeFields(mt);
    if (!*ppmt) return E_OUTOFMEMORY;

    if (pSCC) {
        auto* caps = reinterpret_cast<VIDEO_STREAM_CONFIG_CAPS*>(pSCC);
        ZeroMemory(caps, sizeof(VIDEO_STREAM_CONFIG_CAPS));
        const FormatSpec& f = kSupportedFormats[iIndex];
        caps->guid = FORMAT_VideoInfo;
        caps->InputSize = {static_cast<LONG>(f.width), static_cast<LONG>(f.height)};
        caps->MinCroppingSize = caps->InputSize;
        caps->MaxCroppingSize = caps->InputSize;
        caps->MinOutputSize = {640, 360};
        caps->MaxOutputSize = {static_cast<LONG>(snapcam::kMaxWidth), static_cast<LONG>(snapcam::kMaxHeight)};
        caps->MinFrameInterval = 10000000LL / 60;
        caps->MaxFrameInterval = 10000000LL / 15;
    }
    return S_OK;
}

// IKsPropertySet (declares this pin as a Capture pin for OBS/Chrome/Zoom/Teams)
STDMETHODIMP SnapCamOutputPin::Set(REFGUID, DWORD, LPVOID, DWORD, LPVOID, DWORD) {
    return E_NOTIMPL;
}

STDMETHODIMP SnapCamOutputPin::Get(REFGUID guidPropSet, DWORD dwPropID, LPVOID,
                                   DWORD, LPVOID pPropData, DWORD cbPropData,
                                   DWORD* pcbReturned) {
    if (guidPropSet != AMPROPSETID_Pin) return E_PROP_SET_UNSUPPORTED;
    if (dwPropID != AMPROPERTY_PIN_CATEGORY) return E_PROP_ID_UNSUPPORTED;
    if (!pPropData && !pcbReturned) return E_POINTER;
    if (pcbReturned) *pcbReturned = sizeof(GUID);
    if (!pPropData) return S_OK;
    if (cbPropData < sizeof(GUID)) return E_UNEXPECTED;
    *reinterpret_cast<GUID*>(pPropData) = PIN_CATEGORY_CAPTURE;
    return S_OK;
}

STDMETHODIMP SnapCamOutputPin::QuerySupported(REFGUID guidPropSet, DWORD dwPropID, DWORD* pTypeSupport) {
    if (guidPropSet != AMPROPSETID_Pin) return E_PROP_SET_UNSUPPORTED;
    if (dwPropID != AMPROPERTY_PIN_CATEGORY) return E_PROP_ID_UNSUPPORTED;
    if (pTypeSupport) *pTypeSupport = KSPROPERTY_SUPPORT_GET;
    return S_OK;
}

HRESULT SnapCamOutputPin::OnStateTransition(FILTER_STATE newState) {
    if (newState == State_Running) {
        if (!m_connectedPin || !m_allocator || !m_memInputPin) return S_OK;
        if (!m_running.load()) {
            m_allocator->Commit();
            ResetEvent(m_stopEvent);
            m_running.store(true);
            m_pushThread = CreateThread(nullptr, 0, PushThreadProc, this, 0, nullptr);
            if (!m_pushThread) {
                m_running.store(false);
                m_allocator->Decommit();
                return HRESULT_FROM_WIN32(GetLastError());
            }
        }
    } else if (newState == State_Stopped) {
        if (m_running.load()) {
            m_running.store(false);
            if (m_stopEvent) SetEvent(m_stopEvent);
            // Decommit BEFORE joining: it wakes a push thread blocked in
            // GetBuffer. The old order waited 2s, closed the handle and
            // decommitted under a possibly-live thread (use-after-free /
            // two push threads after a later Run).
            if (m_allocator) m_allocator->Decommit();
            if (m_pushThread) {
                WaitForSingleObject(m_pushThread, INFINITE);
                CloseHandle(m_pushThread);
                m_pushThread = nullptr;
            }
        } else if (m_allocator) {
            m_allocator->Decommit();
        }
    }
    return S_OK;
}

bool SnapCamOutputPin::EnsureSharedMemory() {
    if (m_mmfView) return true;
    // DirectShow consumers run in the user session: prefer the Local
    // section the app writes directly; Global (Frame Server) is fallback.
    // Preferring Global made DS read a stale section whenever dual-write
    // lagged, and let any authenticated user inject frames.
    bool global = false;
    m_mmfHandle = OpenFileMappingW(FILE_MAP_READ, FALSE, snapcam::kSharedMemoryName);
    if (!m_mmfHandle) {
        m_mmfHandle = OpenFileMappingW(FILE_MAP_READ, FALSE, snapcam::kGlobalSharedMemoryName);
        global = m_mmfHandle != nullptr;
    }
    if (!m_mmfHandle) return false;
    m_mmfView = static_cast<uint8_t*>(MapViewOfFile(m_mmfHandle, FILE_MAP_READ, 0, 0, 0));
    if (m_mmfView) {
        // Never read past the real mapping: a smaller pre-existing
        // section with our name would crash the consumer process.
        MEMORY_BASIC_INFORMATION mbi{};
        if (!VirtualQuery(m_mmfView, &mbi, sizeof(mbi)) ||
            mbi.RegionSize < snapcam::kTotalSharedMemorySize) {
            UnmapViewOfFile(m_mmfView);
            m_mmfView = nullptr;
        }
    }
    if (!m_mmfView) {
        CloseHandle(m_mmfHandle);
        m_mmfHandle = nullptr;
        return false;
    }
    m_frameEvent = OpenEventW(SYNCHRONIZE, FALSE,
        global ? snapcam::kGlobalFrameReadyEventName : snapcam::kFrameReadyEventName);
    return true;
}

void SnapCamOutputPin::CloseSharedMemory() {
    if (m_frameEvent) {
        CloseHandle(m_frameEvent);
        m_frameEvent = nullptr;
    }
    if (m_mmfView) {
        UnmapViewOfFile(m_mmfView);
        m_mmfView = nullptr;
    }
    if (m_mmfHandle) {
        CloseHandle(m_mmfHandle);
        m_mmfHandle = nullptr;
    }
}

void SnapCamOutputPin::FillPlaceholderFrame(BYTE* dest, uint32_t w, uint32_t h, const GUID& subtype) {
    // Soft Emerald Light Mode placeholder (#F6FAF8 canvas with centered #059669 stripe)
    if (subtype == MEDIASUBTYPE_RGB24) {
        const uint32_t rowBytes = w * 3;
        for (uint32_t y = 0; y < h; ++y) {
            BYTE* row = dest + y * rowBytes;
            const bool band = (y > h / 2 - 24 && y < h / 2 + 24);
            const BYTE b = band ? 0x69 : 0xF8;
            const BYTE g = band ? 0x96 : 0xFA;
            const BYTE r = band ? 0x05 : 0xF6;
            for (uint32_t x = 0; x < w; ++x) {
                row[x * 3 + 0] = b;
                row[x * 3 + 1] = g;
                row[x * 3 + 2] = r;
            }
        }
    } else if (subtype == MEDIASUBTYPE_NV12) {
        std::memset(dest, 240, static_cast<size_t>(w) * h);
        std::memset(dest + static_cast<size_t>(w) * h, 128, static_cast<size_t>(w) * h / 2);
    }
}

void SnapCamOutputPin::CopyFromShared(BYTE* dest, uint32_t w, uint32_t h, const GUID& subtype,
                                      const snapcam::SharedHeader& hdr, const uint8_t* src) {
    // General converter: any source size/format -> negotiated size/format
    // with aspect-preserving letterbox. The old code required exact
    // dimension+format equality, so e.g. a 720p phone with Chrome/OBS
    // negotiating 1080p (or NV12) showed placeholder forever.
    const auto fmt = static_cast<snapcam::PixelFormat>(hdr.pixelFormat);
    auto srcPixel = [&](uint32_t sx, uint32_t sy, int& r, int& g, int& b) {
        if (fmt == snapcam::PixelFormat::Bgra32) {
            const uint8_t* px = src + static_cast<size_t>(sy) * hdr.stride + sx * 4;
            b = px[0]; g = px[1]; r = px[2];
        } else if (fmt == snapcam::PixelFormat::Rgb24) {
            const uint8_t* px = src + static_cast<size_t>(sy) * hdr.stride + sx * 3;
            b = px[0]; g = px[1]; r = px[2];
        } else { // Nv12 -> approximate RGB (BT.601 limited)
            const uint8_t* yPlane = src;
            const uint8_t* uvPlane = src + static_cast<size_t>(hdr.stride) * hdr.height;
            int yy = yPlane[static_cast<size_t>(sy) * hdr.stride + sx];
            const uint8_t* uv = uvPlane + static_cast<size_t>(sy / 2) * hdr.stride + (sx / 2) * 2;
            int u = uv[0] - 128, v = uv[1] - 128;
            int c = yy - 16;
            r = (298 * c + 409 * v + 128) >> 8;
            g = (298 * c - 100 * u - 208 * v + 128) >> 8;
            b = (298 * c + 516 * u + 128) >> 8;
            r = r < 0 ? 0 : (r > 255 ? 255 : r);
            g = g < 0 ? 0 : (g > 255 ? 255 : g);
            b = b < 0 ? 0 : (b > 255 ? 255 : b);
        }
    };
    // Letterbox geometry
    double scale = std::min(static_cast<double>(w) / hdr.width,
                            static_cast<double>(h) / hdr.height);
    uint32_t dw = static_cast<uint32_t>(hdr.width * scale);
    uint32_t dh = static_cast<uint32_t>(hdr.height * scale);
    if (dw == 0) dw = 1;
    if (dh == 0) dh = 1;
    uint32_t ox = (w - dw) / 2, oy = (h - dh) / 2;
    FillPlaceholderFrame(dest, w, h, subtype);
    if (subtype == MEDIASUBTYPE_RGB24) {
        for (uint32_t y = 0; y < dh; ++y) {
            uint32_t sy = y * hdr.height / dh;
            BYTE* row = dest + static_cast<size_t>(oy + y) * w * 3;
            for (uint32_t x = 0; x < dw; ++x) {
                uint32_t sx = x * hdr.width / dw;
                int r = 0, g = 0, b = 0;
                srcPixel(sx, sy, r, g, b);
                BYTE* px = row + static_cast<size_t>(ox + x) * 3;
                px[0] = static_cast<BYTE>(b);
                px[1] = static_cast<BYTE>(g);
                px[2] = static_cast<BYTE>(r);
            }
        }
    } else if (subtype == MEDIASUBTYPE_NV12) {
        BYTE* yPlane = dest;
        BYTE* uvPlane = dest + static_cast<size_t>(w) * h;
        for (uint32_t y = 0; y < dh; ++y) {
            uint32_t sy = y * hdr.height / dh;
            for (uint32_t x = 0; x < dw; ++x) {
                uint32_t sx = x * hdr.width / dw;
                int r = 0, g = 0, b = 0;
                srcPixel(sx, sy, r, g, b);
                int yy = ((66 * r + 129 * g + 25 * b + 128) >> 8) + 16;
                yPlane[static_cast<size_t>(oy + y) * w + ox + x] =
                    static_cast<BYTE>(yy < 16 ? 16 : (yy > 235 ? 235 : yy));
            }
        }
        for (uint32_t y = 0; y < dh / 2; ++y) {
            uint32_t sy = (y * 2) * hdr.height / dh;
            for (uint32_t x = 0; x < dw / 2; ++x) {
                uint32_t sx = (x * 2) * hdr.width / dw;
                int r = 0, g = 0, b = 0;
                srcPixel(sx, sy, r, g, b);
                int u = ((-38 * r - 74 * g + 112 * b + 128) >> 8) + 128;
                int v = ((112 * r - 94 * g - 18 * b + 128) >> 8) + 128;
                BYTE* q = uvPlane + static_cast<size_t>(oy / 2 + y) * w + ox + x * 2;
                q[0] = static_cast<BYTE>(u < 16 ? 16 : (u > 240 ? 240 : u));
                q[1] = static_cast<BYTE>(v < 16 ? 16 : (v > 240 ? 240 : v));
            }
        }
    }
}

void SnapCamOutputPin::FillFrame(BYTE* dest, DWORD destCapacity, DWORD& actualSize,
                                 uint32_t targetW, uint32_t targetH, const GUID& subtype) {
    const DWORD needed = (subtype == MEDIASUBTYPE_RGB24)
        ? (targetW * targetH * 3)
        : (targetW * targetH * 3 / 2);
    if (needed > destCapacity) {
        actualSize = 0;
        return;
    }

    if (EnsureSharedMemory()) {
        snapcam::SharedHeader hdr{};
        std::memcpy(&hdr, m_mmfView, sizeof(hdr));
        if (hdr.magic == snapcam::kSharedMagic &&
            hdr.version == snapcam::kSharedVersion &&
            hdr.slotCount == snapcam::kRingSlotCount &&
            hdr.slotSize == snapcam::kSlotPayloadSize &&
            hdr.activeSlot < hdr.slotCount &&
            hdr.width > 0 && hdr.width <= snapcam::kMaxWidth &&
            hdr.height > 0 && hdr.height <= snapcam::kMaxHeight &&
            hdr.pixelFormat >= 1 && hdr.pixelFormat <= 3 &&
            hdr.stride >= (hdr.pixelFormat == 2 ? hdr.width * 4
                           : hdr.pixelFormat == 1 ? hdr.width * 3 : hdr.width) &&
            hdr.stride <= hdr.width * 4 &&
            (hdr.flags & snapcam::kFlagConnected) != 0 &&
            (hdr.flags & snapcam::kFlagPaused) == 0 &&
            hdr.dataSize > 0 &&
            hdr.dataSize <= hdr.slotSize &&
            // Stale guard: writer stamps .NET UtcNow ticks; after a
            // crash/kill the last frame must not repeat forever.
            hdr.timestamp100ns > 0 &&
            [](int64_t ts) {
                FILETIME ft{}; GetSystemTimeAsFileTime(&ft);
                int64_t now = (static_cast<int64_t>(ft.dwHighDateTime) << 32) | ft.dwLowDateTime;
                int64_t age = (now + 504911232000000000LL) - ts;
                return age > -10000000LL && age < 20000000LL;
            }(hdr.timestamp100ns)) {
            const uint8_t* slotPtr = m_mmfView + sizeof(snapcam::SharedHeader) +
                                     static_cast<size_t>(hdr.activeSlot) * hdr.slotSize;
            CopyFromShared(dest, targetW, targetH, subtype, hdr, slotPtr);
            // Torn-frame check: if the writer lapped the ring during the
            // copy, header identity changed; placeholder beats a torn mix.
            snapcam::SharedHeader hdr2{};
            std::memcpy(&hdr2, m_mmfView, sizeof(hdr2));
            if (hdr2.frameIndex != hdr.frameIndex || hdr2.activeSlot != hdr.activeSlot) {
                FillPlaceholderFrame(dest, targetW, targetH, subtype);
            }
            m_lastFrameIndex = hdr.frameIndex;
            actualSize = needed;
            return;
        }
    }

    FillPlaceholderFrame(dest, targetW, targetH, subtype);
    actualSize = needed;
}

DWORD WINAPI SnapCamOutputPin::PushThreadProc(LPVOID param) {
    // Downstream objects may be STA; calling them from a thread with no
    // apartment bypasses marshaling. Join MTA for the loop's lifetime.
    HRESULT hrCo = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
    static_cast<SnapCamOutputPin*>(param)->PushLoop();
    if (SUCCEEDED(hrCo)) CoUninitialize();
    return 0;
}

void SnapCamOutputPin::PushLoop() {
    REFERENCE_TIME frameTime = 0;
    const DWORD sleepMs = static_cast<DWORD>(std::max<int64_t>(5, m_avgTimePerFrame / 10000));

    while (m_running.load()) {
        if (WaitForSingleObject(m_stopEvent, 0) == WAIT_OBJECT_0) break;
        if (!m_allocator || !m_memInputPin) {
            Sleep(sleepMs);
            continue;
        }

        IMediaSample* sample = nullptr;
        HRESULT hr = m_allocator->GetBuffer(&sample, nullptr, nullptr, 0);
        if (FAILED(hr) || !sample) {
            Sleep(sleepMs);
            continue;
        }

        BYTE* buffer = nullptr;
        if (SUCCEEDED(sample->GetPointer(&buffer)) && buffer) {
            DWORD actual = 0;
            FillFrame(buffer, static_cast<DWORD>(sample->GetSize()), actual,
                      m_width, m_height, m_mediaType.subtype);
            sample->SetActualDataLength(static_cast<long>(actual));
            REFERENCE_TIME end = frameTime + m_avgTimePerFrame;
            sample->SetTime(&frameTime, &end);
            sample->SetSyncPoint(TRUE);
            frameTime = end;
            m_memInputPin->Receive(sample);
        }
        sample->Release();

        if (m_frameEvent) {
            WaitForSingleObject(m_frameEvent, sleepMs);
        } else {
            Sleep(sleepMs);
        }
    }
}

// ============================================================================
// SnapCamClassFactory & DLL Exports
// ============================================================================

STDMETHODIMP SnapCamClassFactory::QueryInterface(REFIID riid, void** ppv) {
    if (!ppv) return E_POINTER;
    if (riid == IID_IUnknown || riid == IID_IClassFactory) {
        *ppv = static_cast<IClassFactory*>(this);
        AddRef();
        return S_OK;
    }
    *ppv = nullptr;
    return E_NOINTERFACE;
}

SnapCamClassFactory::SnapCamClassFactory() { g_dllRefCount.fetch_add(1); }
SnapCamClassFactory::~SnapCamClassFactory() { g_dllRefCount.fetch_sub(1); }

STDMETHODIMP_(ULONG) SnapCamClassFactory::AddRef() { return ++m_refCount; }
STDMETHODIMP_(ULONG) SnapCamClassFactory::Release() {
    ULONG r = --m_refCount;
    if (r == 0) delete this;
    return r;
}

STDMETHODIMP SnapCamClassFactory::CreateInstance(IUnknown* pUnkOuter, REFIID riid, void** ppv) {
    if (pUnkOuter) return CLASS_E_NOAGGREGATION;
    if (!ppv) return E_POINTER;
    auto* filter = new (std::nothrow) SnapCamFilter();
    if (!filter) return E_OUTOFMEMORY;
    HRESULT hr = filter->QueryInterface(riid, ppv);
    filter->Release();
    return hr;
}

STDMETHODIMP SnapCamClassFactory::LockServer(BOOL fLock) {
    if (fLock) g_dllRefCount.fetch_add(1);
    else g_dllRefCount.fetch_sub(1);
    return S_OK;
}

BOOL APIENTRY DllMain(HINSTANCE hinstDLL, DWORD fdwReason, LPVOID) {
    if (fdwReason == DLL_PROCESS_ATTACH) {
        g_hInstance = hinstDLL;
        DisableThreadLibraryCalls(hinstDLL);
    }
    return TRUE;
}

STDAPI DllGetClassObject(REFCLSID rclsid, REFIID riid, LPVOID* ppv) {
    if (rclsid != CLSID_SnapCamVirtualCam) return CLASS_E_CLASSNOTAVAILABLE;
    auto* factory = new (std::nothrow) SnapCamClassFactory();
    if (!factory) return E_OUTOFMEMORY;
    HRESULT hr = factory->QueryInterface(riid, ppv);
    factory->Release();
    return hr;
}

STDAPI DllCanUnloadNow() {
    return (g_dllRefCount.load() == 0) ? S_OK : S_FALSE;
}

STDAPI DllRegisterServer() {
    wchar_t modulePath[MAX_PATH]{};
    if (!GetModuleFileNameW(g_hInstance, modulePath, MAX_PATH)) {
        return HRESULT_FROM_WIN32(GetLastError());
    }

    wchar_t clsidStr[64]{};
    StringFromGUID2(CLSID_SnapCamVirtualCam, clsidStr, 64);

    wchar_t keyPath[256]{};
    StringCchPrintfW(keyPath, 256, L"CLSID\\%s", clsidStr);
    HRESULT hr = SetRegValue(HKEY_CLASSES_ROOT, keyPath, nullptr, kSnapCamFilterName);
    if (FAILED(hr)) return hr;

    StringCchPrintfW(keyPath, 256, L"CLSID\\%s\\InprocServer32", clsidStr);
    hr = SetRegValue(HKEY_CLASSES_ROOT, keyPath, nullptr, modulePath);
    if (FAILED(hr)) return hr;
    hr = SetRegValue(HKEY_CLASSES_ROOT, keyPath, L"ThreadingModel", L"Both");
    if (FAILED(hr)) return hr;

    // Register under Video Input Device Category via IFilterMapper2
    IFilterMapper2* mapper = nullptr;
    hr = CoCreateInstance(CLSID_FilterMapper2, nullptr, CLSCTX_INPROC_SERVER,
                          IID_IFilterMapper2, reinterpret_cast<void**>(&mapper));
    if (SUCCEEDED(hr) && mapper) {
        REGPINTYPES pinTypes{};
        pinTypes.clsMajorType = &MEDIATYPE_Video;
        pinTypes.clsMinorType = &MEDIASUBTYPE_RGB24;

        REGFILTERPINS2 pinInfo{};
        pinInfo.dwFlags = REG_PINFLAG_B_OUTPUT;
        pinInfo.cInstances = 1;
        pinInfo.nMediaTypes = 1;
        pinInfo.lpMediaType = &pinTypes;
        pinInfo.clsPinCategory = &PIN_CATEGORY_CAPTURE;

        REGFILTER2 rf2{};
        rf2.dwVersion = 2;
        rf2.dwMerit = MERIT_DO_NOT_USE;
        rf2.cPins2 = 1;
        rf2.rgPins2 = &pinInfo;

        hr = mapper->RegisterFilter(
            CLSID_SnapCamVirtualCam,
            kSnapCamFilterName,
            nullptr,
            &CLSID_VideoInputDeviceCategory,
            kSnapCamFilterName,
            &rf2);
        mapper->Release();
    }
    return hr;
}

STDAPI DllUnregisterServer() {
    IFilterMapper2* mapper = nullptr;
    if (SUCCEEDED(CoCreateInstance(CLSID_FilterMapper2, nullptr, CLSCTX_INPROC_SERVER,
                                   IID_IFilterMapper2, reinterpret_cast<void**>(&mapper))) && mapper) {
        mapper->UnregisterFilter(&CLSID_VideoInputDeviceCategory, kSnapCamFilterName, CLSID_SnapCamVirtualCam);
        mapper->Release();
    }

    wchar_t clsidStr[64]{};
    StringFromGUID2(CLSID_SnapCamVirtualCam, clsidStr, 64);

    wchar_t keyPath[256]{};
    StringCchPrintfW(keyPath, 256, L"CLSID\\%s\\InprocServer32", clsidStr);
    RegDeleteKeyW(HKEY_CLASSES_ROOT, keyPath);
    StringCchPrintfW(keyPath, 256, L"CLSID\\%s", clsidStr);
    RegDeleteKeyW(HKEY_CLASSES_ROOT, keyPath);
    return S_OK;
}
