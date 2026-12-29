// SnapCam Media Foundation virtual camera.
//
// Registered as a COM class (CLSID_SnapCamMfVirtualCam) implementing
// IMFActivate. The Windows app creates the camera with
// MFCreateVirtualCamera(SoftwareCameraSource, Session, CurrentUser,
// "SnapCam Camera", "{CLSID...}") and holds it for its lifetime; Frame
// Server (Local Service, session 0) loads this DLL and activates the
// media source, which makes "SnapCam Camera" visible to Windows Camera
// and other Media Foundation apps. Frames come from the same shared-memory
// ring the DirectShow filter reads, via the Global\ namespace because
// Frame Server runs in session 0.

#include <initguid.h>
#include "SnapCamMfVirtualCam.h"

#include <ks.h>
#include <ksmedia.h>
#include <sddl.h>
#include <strsafe.h>
#include <cstring>
#include <new>

std::atomic<long> g_dllRefCount{0};
HINSTANCE g_hInstance = nullptr;

namespace {

constexpr uint32_t kDefaultWidth = 1280;
constexpr uint32_t kDefaultHeight = 720;
constexpr uint32_t kFrameRate = 30;
constexpr LONGLONG kFrameDuration100ns = 10000000LL / kFrameRate;

template <typename T>
void SafeRelease(T*& ptr) {
    if (ptr) {
        ptr->Release();
        ptr = nullptr;
    }
}

HRESULT CreateNv12MediaType(uint32_t width, uint32_t height, IMFMediaType** outType) {
    IMFMediaType* type = nullptr;
    HRESULT hr = MFCreateMediaType(&type);
    if (FAILED(hr)) return hr;
    hr = type->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Video);
    if (SUCCEEDED(hr)) hr = type->SetGUID(MF_MT_SUBTYPE, MFVideoFormat_NV12);
    if (SUCCEEDED(hr)) hr = MFSetAttributeSize(type, MF_MT_FRAME_SIZE, width, height);
    if (SUCCEEDED(hr)) hr = MFSetAttributeRatio(type, MF_MT_FRAME_RATE, kFrameRate, 1);
    if (SUCCEEDED(hr)) hr = MFSetAttributeRatio(type, MF_MT_PIXEL_ASPECT_RATIO, 1, 1);
    if (SUCCEEDED(hr)) hr = type->SetUINT32(MF_MT_INTERLACE_MODE, MFVideoInterlace_Progressive);
    if (SUCCEEDED(hr)) hr = type->SetUINT32(MF_MT_DEFAULT_STRIDE, width);
    if (SUCCEEDED(hr)) hr = type->SetUINT32(MF_MT_ALL_SAMPLES_INDEPENDENT, TRUE);
    if (SUCCEEDED(hr)) hr = type->SetUINT32(MF_MT_SAMPLE_SIZE, width * height * 3 / 2);
    if (FAILED(hr)) {
        type->Release();
        return hr;
    }
    *outType = type;
    return S_OK;
}

// DACL granting SYSTEM/Local Service full and Authenticated Users read/write so
// the user-session SnapCam app can write frames into the Global mapping this
// DLL (running as Local Service in Frame Server) creates.
bool BuildSecurityAttributes(SECURITY_ATTRIBUTES& sa, PSECURITY_DESCRIPTOR& sd) {
    sd = nullptr;
    // D: DACL, A=allow, GA=generic all; SY=SYSTEM, LS=Local Service, AU=Authenticated Users
    if (!ConvertStringSecurityDescriptorToSecurityDescriptorW(
            L"D:(A;;GA;;;SY)(A;;GA;;;LS)(A;;GRGW;;;AU)",
            SDDL_REVISION_1, &sd, nullptr)) {
        return false;
    }
    sa.nLength = sizeof(sa);
    sa.lpSecurityDescriptor = sd;
    sa.bInheritHandle = FALSE;
    return true;
}

HRESULT SetRegString(HKEY root, const wchar_t* subKey, const wchar_t* valueName,
                     const wchar_t* data) {
    HKEY key = nullptr;
    LSTATUS status = RegCreateKeyExW(root, subKey, 0, nullptr, 0, KEY_WRITE, nullptr, &key, nullptr);
    if (status != ERROR_SUCCESS) return HRESULT_FROM_WIN32(status);
    DWORD bytes = static_cast<DWORD>((wcslen(data) + 1) * sizeof(wchar_t));
    status = RegSetValueExW(key, valueName, 0, REG_SZ,
                            reinterpret_cast<const BYTE*>(data), bytes);
    RegCloseKey(key);
    return status == ERROR_SUCCESS ? S_OK : HRESULT_FROM_WIN32(status);
}

} // namespace

// ---------------------------------------------------------------- Activate

SnapCamMfActivate::SnapCamMfActivate() {
    g_dllRefCount.fetch_add(1);
    MFCreateAttributes(&m_attributes, 0);
}

SnapCamMfActivate::~SnapCamMfActivate() {
    if (m_source) { m_source->Shutdown(); m_source->Release(); m_source = nullptr; }
    SafeRelease(m_attributes);
    g_dllRefCount.fetch_sub(1);
}

STDMETHODIMP SnapCamMfActivate::QueryInterface(REFIID riid, void** ppv) {
    if (!ppv) return E_POINTER;
    *ppv = nullptr;
    if (riid == IID_IUnknown || riid == IID_IMFActivate || riid == IID_IMFAttributes) {
        *ppv = static_cast<IMFActivate*>(this);
        AddRef();
        return S_OK;
    }
    return E_NOINTERFACE;
}

STDMETHODIMP_(ULONG) SnapCamMfActivate::AddRef() { return m_refCount.fetch_add(1) + 1; }

STDMETHODIMP_(ULONG) SnapCamMfActivate::Release() {
    ULONG count = m_refCount.fetch_sub(1) - 1;
    if (count == 0) delete this;
    return count;
}

#define SNAPCAM_ATTR_FORWARD(name, args, callArgs)                                     \
    STDMETHODIMP SnapCamMfActivate::name args {                                        \
        return m_attributes ? m_attributes->name callArgs : E_FAIL;                    \
    }

SNAPCAM_ATTR_FORWARD(GetItem, (REFGUID guidKey, PROPVARIANT* pValue), (guidKey, pValue))
SNAPCAM_ATTR_FORWARD(GetItemType, (REFGUID guidKey, MF_ATTRIBUTE_TYPE* pType), (guidKey, pType))
SNAPCAM_ATTR_FORWARD(CompareItem, (REFGUID guidKey, REFPROPVARIANT Value, BOOL* pbResult),
                     (guidKey, Value, pbResult))
SNAPCAM_ATTR_FORWARD(Compare, (IMFAttributes* pTheirs, MF_ATTRIBUTES_MATCH_TYPE MatchType, BOOL* pbResult),
                     (pTheirs, MatchType, pbResult))
SNAPCAM_ATTR_FORWARD(GetUINT32, (REFGUID guidKey, UINT32* punValue), (guidKey, punValue))
SNAPCAM_ATTR_FORWARD(GetUINT64, (REFGUID guidKey, UINT64* punValue), (guidKey, punValue))
SNAPCAM_ATTR_FORWARD(GetDouble, (REFGUID guidKey, double* pfValue), (guidKey, pfValue))
SNAPCAM_ATTR_FORWARD(GetGUID, (REFGUID guidKey, GUID* pguidValue), (guidKey, pguidValue))
SNAPCAM_ATTR_FORWARD(GetStringLength, (REFGUID guidKey, UINT32* pcchLength), (guidKey, pcchLength))
SNAPCAM_ATTR_FORWARD(GetString, (REFGUID guidKey, LPWSTR pwszValue, UINT32 cchBufSize, UINT32* pcchLength),
                     (guidKey, pwszValue, cchBufSize, pcchLength))
SNAPCAM_ATTR_FORWARD(GetAllocatedString, (REFGUID guidKey, LPWSTR* ppwszValue, UINT32* pcchLength),
                     (guidKey, ppwszValue, pcchLength))
SNAPCAM_ATTR_FORWARD(GetBlobSize, (REFGUID guidKey, UINT32* pcbBlobSize), (guidKey, pcbBlobSize))
SNAPCAM_ATTR_FORWARD(GetBlob, (REFGUID guidKey, UINT8* pBuf, UINT32 cbBufSize, UINT32* pcbBlobSize),
                     (guidKey, pBuf, cbBufSize, pcbBlobSize))
SNAPCAM_ATTR_FORWARD(GetAllocatedBlob, (REFGUID guidKey, UINT8** ppBuf, UINT32* pcbSize),
                     (guidKey, ppBuf, pcbSize))
SNAPCAM_ATTR_FORWARD(GetUnknown, (REFGUID guidKey, REFIID riid, LPVOID* ppv), (guidKey, riid, ppv))
SNAPCAM_ATTR_FORWARD(SetItem, (REFGUID guidKey, REFPROPVARIANT Value), (guidKey, Value))
SNAPCAM_ATTR_FORWARD(DeleteItem, (REFGUID guidKey), (guidKey))
SNAPCAM_ATTR_FORWARD(DeleteAllItems, (), ())
SNAPCAM_ATTR_FORWARD(SetUINT32, (REFGUID guidKey, UINT32 unValue), (guidKey, unValue))
SNAPCAM_ATTR_FORWARD(SetUINT64, (REFGUID guidKey, UINT64 unValue), (guidKey, unValue))
SNAPCAM_ATTR_FORWARD(SetDouble, (REFGUID guidKey, double fValue), (guidKey, fValue))
SNAPCAM_ATTR_FORWARD(SetGUID, (REFGUID guidKey, REFGUID guidValue), (guidKey, guidValue))
SNAPCAM_ATTR_FORWARD(SetString, (REFGUID guidKey, LPCWSTR wszValue), (guidKey, wszValue))
SNAPCAM_ATTR_FORWARD(SetBlob, (REFGUID guidKey, const UINT8* pBuf, UINT32 cbBufSize),
                     (guidKey, pBuf, cbBufSize))
SNAPCAM_ATTR_FORWARD(SetUnknown, (REFGUID guidKey, IUnknown* pUnknown), (guidKey, pUnknown))
SNAPCAM_ATTR_FORWARD(LockStore, (), ())
SNAPCAM_ATTR_FORWARD(UnlockStore, (), ())
SNAPCAM_ATTR_FORWARD(GetCount, (UINT32* pcItems), (pcItems))
SNAPCAM_ATTR_FORWARD(GetItemByIndex, (UINT32 unIndex, GUID* pguidKey, PROPVARIANT* pValue),
                     (unIndex, pguidKey, pValue))
SNAPCAM_ATTR_FORWARD(CopyAllItems, (IMFAttributes* pDest), (pDest))

#undef SNAPCAM_ATTR_FORWARD

STDMETHODIMP SnapCamMfActivate::ActivateObject(REFIID riid, void** ppv) {
    if (!ppv) return E_POINTER;
    *ppv = nullptr;
    std::lock_guard<std::mutex> lock(m_mutex);
    if (m_source && m_source->IsShutdown()) {
        // Frame Server may Shutdown the source directly; never hand the
        // dead object out again (every call would return MF_E_SHUTDOWN).
        m_source->Release();
        m_source = nullptr;
    }
    if (!m_source) {
        auto* source = new (std::nothrow) SnapCamMfSource();
        if (!source) return E_OUTOFMEMORY;
        HRESULT hr = source->Initialize();
        if (FAILED(hr)) {
            source->Release();
            return hr;
        }
        m_source = source;
    }
    // Frame Server contract: attributes set on the Activate (symbolic
    // link, virtual-camera attributes) must be copied into the source's
    // own store when they are separate objects.
    if (m_attributes) m_source->SetSourceAttributes(m_attributes);
    return m_source->QueryInterface(riid, ppv);
}

// Frame Server Custom Media Source contract: ShutdownObject and
// DetachObject MUST return E_NOTIMPL. Returning S_OK and shutting the
// cached source down here made later pipeline calls fail MF_E_SHUTDOWN.
STDMETHODIMP SnapCamMfActivate::ShutdownObject() { return E_NOTIMPL; }
STDMETHODIMP SnapCamMfActivate::DetachObject() { return E_NOTIMPL; }

// ------------------------------------------------------------------ Source

SnapCamMfSource::SnapCamMfSource() {
    g_dllRefCount.fetch_add(1);
    QueryPerformanceFrequency(&m_qpcFreq);
    QueryPerformanceCounter(&m_startQpc);
}

SnapCamMfSource::~SnapCamMfSource() {
    Shutdown();
    SafeRelease(m_sourceAttributes);
    SafeRelease(m_eventQueue);
    g_dllRefCount.fetch_sub(1);
}

HRESULT SnapCamMfSource::Initialize() {
    HRESULT hr = MFCreateEventQueue(&m_eventQueue);
    if (FAILED(hr)) return hr;
    hr = MFCreateAttributes(&m_sourceAttributes, 4);
    if (FAILED(hr)) return hr;
    m_sourceAttributes->SetGUID(MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE,
                                MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE_VIDCAP_GUID);
    m_sourceAttributes->SetString(MF_DEVSOURCE_ATTRIBUTE_FRIENDLY_NAME, L"SnapCam Camera");
    m_stream = new (std::nothrow) SnapCamMfStream(this);
    if (!m_stream) return E_OUTOFMEMORY;
    hr = m_stream->Initialize();
    if (FAILED(hr)) {
        m_stream->Release();
        m_stream = nullptr;
    }
    return hr;
}

HRESULT SnapCamMfSource::SetSourceAttributes(IMFAttributes* attrs) {
    if (!attrs || !m_sourceAttributes) return E_POINTER;
    return attrs->CopyAllItems(m_sourceAttributes);
}

STDMETHODIMP SnapCamMfSource::QueryInterface(REFIID riid, void** ppv) {
    if (!ppv) return E_POINTER;
    *ppv = nullptr;
    if (riid == IID_IUnknown || riid == IID_IMFMediaEventGenerator ||
        riid == IID_IMFMediaSource || riid == IID_IMFMediaSourceEx) {
        *ppv = static_cast<IMFMediaSourceEx*>(this);
        AddRef();
        return S_OK;
    }
    // ksproxy.h declares IKsControl via MIDL_INTERFACE (uuid attribute) and
    // only provides STATIC_IID_IKsControl; it does not declare an
    // IID_IKsControl symbol (INITGUID does not create one). __uuidof reads
    // the uuid from the interface declaration itself, so no external IID
    // symbol or library definition is needed.
    if (riid == __uuidof(IKsControl)) {
        *ppv = static_cast<IKsControl*>(this);
        AddRef();
        return S_OK;
    }
    if (riid == IID_IMFGetService) {
        *ppv = static_cast<IMFGetService*>(this);
        AddRef();
        return S_OK;
    }
    return E_NOINTERFACE;
}

STDMETHODIMP_(ULONG) SnapCamMfSource::AddRef() { return m_refCount.fetch_add(1) + 1; }

STDMETHODIMP_(ULONG) SnapCamMfSource::Release() {
    ULONG count = m_refCount.fetch_sub(1) - 1;
    if (count == 0) delete this;
    return count;
}

STDMETHODIMP SnapCamMfSource::BeginGetEvent(IMFAsyncCallback* pCallback, IUnknown* punkState) {
    if (m_shutdown.load()) return MF_E_SHUTDOWN;
    return m_eventQueue ? m_eventQueue->BeginGetEvent(pCallback, punkState) : MF_E_SHUTDOWN;
}

STDMETHODIMP SnapCamMfSource::EndGetEvent(IMFAsyncResult* pResult, IMFMediaEvent** ppEvent) {
    return m_eventQueue ? m_eventQueue->EndGetEvent(pResult, ppEvent) : MF_E_SHUTDOWN;
}

STDMETHODIMP SnapCamMfSource::GetEvent(DWORD dwFlags, IMFMediaEvent** ppEvent) {
    if (m_shutdown.load()) return MF_E_SHUTDOWN;
    return m_eventQueue ? m_eventQueue->GetEvent(dwFlags, ppEvent) : MF_E_SHUTDOWN;
}

STDMETHODIMP SnapCamMfSource::QueueEvent(MediaEventType met, REFGUID guidExtendedType,
                                         HRESULT hrStatus, const PROPVARIANT* pvValue) {
    return m_eventQueue ? m_eventQueue->QueueEventParamVar(met, guidExtendedType, hrStatus, pvValue)
                        : MF_E_SHUTDOWN;
}

STDMETHODIMP SnapCamMfSource::GetCharacteristics(DWORD* pdwCharacteristics) {
    if (!pdwCharacteristics) return E_POINTER;
    if (m_shutdown.load()) return MF_E_SHUTDOWN;
    *pdwCharacteristics = MFMEDIASOURCE_IS_LIVE;
    return S_OK;
}

STDMETHODIMP SnapCamMfSource::CreatePresentationDescriptor(
    IMFPresentationDescriptor** ppPresentationDescriptor) {
    if (!ppPresentationDescriptor) return E_POINTER;
    *ppPresentationDescriptor = nullptr;
    if (m_shutdown.load() || !m_stream) return MF_E_SHUTDOWN;
    IMFStreamDescriptor* descriptor = m_stream->Descriptor();
    IMFPresentationDescriptor* pd = nullptr;
    HRESULT hr = MFCreatePresentationDescriptor(1, &descriptor, &pd);
    if (FAILED(hr)) return hr;
    hr = pd->SelectStream(0);
    if (FAILED(hr)) {
        pd->Release();
        return hr;
    }
    *ppPresentationDescriptor = pd;
    return S_OK;
}

STDMETHODIMP SnapCamMfSource::Start(IMFPresentationDescriptor* pPresentationDescriptor,
                                    const GUID* pguidTimeFormat,
                                    const PROPVARIANT* pvarStartPosition) {
    if (m_shutdown.load() || !m_stream) return MF_E_SHUTDOWN;
    if (!pPresentationDescriptor) return E_POINTER;
    if (pguidTimeFormat && *pguidTimeFormat != GUID_NULL) return MF_E_UNSUPPORTED_TIME_FORMAT;
    BOOL selected = FALSE;
    IMFStreamDescriptor* sd = nullptr;
    HRESULT hr = pPresentationDescriptor->GetStreamDescriptorByIndex(0, &selected, &sd);
    if (FAILED(hr)) return hr;
    SafeRelease(sd);
    if (!selected) return MF_E_INVALIDREQUEST;
    hr = m_stream->StartStream();
    if (FAILED(hr)) return hr;
    m_running.store(true);
    PROPVARIANT var{};
    PropVariantInit(&var);
    // Live capture timestamps are QPC-based system time (Frame Server
    // contract); VT_EMPTY start means "now", not zero.
    if (pvarStartPosition && pvarStartPosition->vt == VT_I8) var = *pvarStartPosition;
    else { var.vt = VT_I8; var.hVal.QuadPart = MFGetSystemTime(); }
    hr = QueueEvent(MESourceStarted, GUID_NULL, S_OK, &var);
    if (SUCCEEDED(hr)) {
        // MENewStream only the first time; later Starts are MEUpdatedStream.
        m_eventQueue->QueueEventParamUnk(
            m_streamAnnounced ? MEUpdatedStream : MENewStream, GUID_NULL, S_OK,
            static_cast<IMFMediaStream2*>(m_stream));
        m_streamAnnounced = true;
        m_stream->QueueEvent(MEStreamStarted, GUID_NULL, S_OK, &var);
    }
    return hr;
}

STDMETHODIMP SnapCamMfSource::Stop() {
    if (m_shutdown.load()) return MF_E_SHUTDOWN;
    m_running.store(false);
    if (m_stream) {
        m_stream->StopStream();
        m_stream->QueueEvent(MEStreamStopped, GUID_NULL, S_OK, nullptr);
    }
    return QueueEvent(MESourceStopped, GUID_NULL, S_OK, nullptr);
}

STDMETHODIMP SnapCamMfSource::Pause() {
    if (m_shutdown.load()) return MF_E_SHUTDOWN;
    // Frame Server custom media source contract: Pause is not a valid
    // transition for a live capture source.
    return MF_E_INVALID_STATE_TRANSITION;
}

STDMETHODIMP SnapCamMfSource::Shutdown() {
    if (m_shutdown.exchange(true)) return S_OK;
    m_running.store(false);
    if (m_stream) {
        m_stream->ShutdownStream();
        m_stream->Release();
        m_stream = nullptr;
    }
    if (m_eventQueue) m_eventQueue->Shutdown();
    return S_OK;
}

STDMETHODIMP SnapCamMfSource::SetD3DManager(IUnknown* /*pManager*/) {
    return S_OK; // CPU samples only; no D3D manager needed.
}

STDMETHODIMP SnapCamMfSource::GetSourceAttributes(IMFAttributes** ppAttributes) {
    if (!ppAttributes) return E_POINTER;
    *ppAttributes = nullptr;
    if (m_shutdown.load() || !m_sourceAttributes) return MF_E_SHUTDOWN;
    m_sourceAttributes->AddRef();
    *ppAttributes = m_sourceAttributes;
    return S_OK;
}

STDMETHODIMP SnapCamMfSource::GetStreamAttributes(DWORD dwStreamIdentifier,
                                                  IMFAttributes** ppAttributes) {
    if (!ppAttributes) return E_POINTER;
    *ppAttributes = nullptr;
    if (m_shutdown.load() || !m_stream) return MF_E_SHUTDOWN;
    if (dwStreamIdentifier != 0) return MF_E_INVALIDSTREAMNUMBER;
    return m_stream->Descriptor()->QueryInterface(IID_IMFAttributes,
                                                  reinterpret_cast<void**>(ppAttributes));
}

STDMETHODIMP SnapCamMfSource::KsProperty(PKSPROPERTY, ULONG, LPVOID, ULONG,
                                         ULONG* pulBytesReturned) {
    if (pulBytesReturned) *pulBytesReturned = 0;
    return HRESULT_FROM_WIN32(ERROR_SET_NOT_FOUND);
}

STDMETHODIMP SnapCamMfSource::KsMethod(PKSMETHOD, ULONG, LPVOID, ULONG,
                                       ULONG* pulBytesReturned) {
    if (pulBytesReturned) *pulBytesReturned = 0;
    return HRESULT_FROM_WIN32(ERROR_SET_NOT_FOUND);
}

STDMETHODIMP SnapCamMfSource::KsEvent(PKSEVENT, ULONG, LPVOID, ULONG,
                                      ULONG* pulBytesReturned) {
    if (pulBytesReturned) *pulBytesReturned = 0;
    return HRESULT_FROM_WIN32(ERROR_SET_NOT_FOUND);
}

STDMETHODIMP SnapCamMfSource::GetService(REFGUID, REFIID, LPVOID* ppvObject) {
    if (ppvObject) *ppvObject = nullptr;
    return MF_E_UNSUPPORTED_SERVICE;
}

// ------------------------------------------------------------------ Stream

SnapCamMfStream::SnapCamMfStream(SnapCamMfSource* source) : m_source(source) {
    g_dllRefCount.fetch_add(1);
    if (m_source) m_source->AddRef();
}

SnapCamMfStream::~SnapCamMfStream() {
    ShutdownStream();
    if (m_source) { m_source->Release(); m_source = nullptr; }
    SafeRelease(m_descriptor);
    SafeRelease(m_eventQueue);
    CloseSharedMemory();
    g_dllRefCount.fetch_sub(1);
}

HRESULT SnapCamMfStream::Initialize() {
    HRESULT hr = MFCreateEventQueue(&m_eventQueue);
    if (FAILED(hr)) return hr;

    IMFMediaType* types[2] = {nullptr, nullptr};
    hr = CreateNv12MediaType(kDefaultWidth, kDefaultHeight, &types[0]);
    if (SUCCEEDED(hr)) hr = CreateNv12MediaType(1920, 1080, &types[1]);
    if (SUCCEEDED(hr)) hr = MFCreateStreamDescriptor(0, 2, types, &m_descriptor);
    SafeRelease(types[0]);
    SafeRelease(types[1]);
    if (FAILED(hr)) return hr;

    // Attributes Frame Server requires to multiplex/share this stream.
    m_descriptor->SetGUID(MF_DEVICESTREAM_STREAM_CATEGORY, PINNAME_VIDEO_CAPTURE);
    m_descriptor->SetUINT32(MF_DEVICESTREAM_STREAM_ID, 0);
    m_descriptor->SetUINT32(MF_DEVICESTREAM_FRAMESERVER_SHARED, 1);
    m_descriptor->SetUINT32(MF_DEVICESTREAM_ATTRIBUTE_FRAMESOURCE_TYPES,
                            static_cast<UINT32>(MFFrameSourceTypes_Color));

    IMFMediaTypeHandler* handler = nullptr;
    hr = m_descriptor->GetMediaTypeHandler(&handler);
    if (SUCCEEDED(hr)) {
        IMFMediaType* current = nullptr;
        if (SUCCEEDED(CreateNv12MediaType(kDefaultWidth, kDefaultHeight, &current))) {
            handler->SetCurrentMediaType(current);
            current->Release();
        }
        handler->Release();
    }
    return S_OK;
}

STDMETHODIMP SnapCamMfStream::QueryInterface(REFIID riid, void** ppv) {
    if (!ppv) return E_POINTER;
    *ppv = nullptr;
    if (riid == IID_IUnknown || riid == IID_IMFMediaEventGenerator ||
        riid == IID_IMFMediaStream || riid == IID_IMFMediaStream2) {
        *ppv = static_cast<IMFMediaStream2*>(this);
        AddRef();
        return S_OK;
    }
    return E_NOINTERFACE;
}

STDMETHODIMP_(ULONG) SnapCamMfStream::AddRef() { return m_refCount.fetch_add(1) + 1; }

STDMETHODIMP_(ULONG) SnapCamMfStream::Release() {
    ULONG count = m_refCount.fetch_sub(1) - 1;
    if (count == 0) delete this;
    return count;
}

STDMETHODIMP SnapCamMfStream::BeginGetEvent(IMFAsyncCallback* pCallback, IUnknown* punkState) {
    if (m_shutdown.load()) return MF_E_SHUTDOWN;
    return m_eventQueue ? m_eventQueue->BeginGetEvent(pCallback, punkState) : MF_E_SHUTDOWN;
}

STDMETHODIMP SnapCamMfStream::EndGetEvent(IMFAsyncResult* pResult, IMFMediaEvent** ppEvent) {
    return m_eventQueue ? m_eventQueue->EndGetEvent(pResult, ppEvent) : MF_E_SHUTDOWN;
}

STDMETHODIMP SnapCamMfStream::GetEvent(DWORD dwFlags, IMFMediaEvent** ppEvent) {
    if (m_shutdown.load()) return MF_E_SHUTDOWN;
    return m_eventQueue ? m_eventQueue->GetEvent(dwFlags, ppEvent) : MF_E_SHUTDOWN;
}

STDMETHODIMP SnapCamMfStream::QueueEvent(MediaEventType met, REFGUID guidExtendedType,
                                         HRESULT hrStatus, const PROPVARIANT* pvValue) {
    return m_eventQueue ? m_eventQueue->QueueEventParamVar(met, guidExtendedType, hrStatus, pvValue)
                        : MF_E_SHUTDOWN;
}

STDMETHODIMP SnapCamMfStream::GetMediaSource(IMFMediaSource** ppMediaSource) {
    if (!ppMediaSource) return E_POINTER;
    *ppMediaSource = nullptr;
    if (m_shutdown.load() || !m_source) return MF_E_SHUTDOWN;
    return m_source->QueryInterface(IID_IMFMediaSource,
                                    reinterpret_cast<void**>(ppMediaSource));
}

STDMETHODIMP SnapCamMfStream::GetStreamDescriptor(IMFStreamDescriptor** ppStreamDescriptor) {
    if (!ppStreamDescriptor) return E_POINTER;
    *ppStreamDescriptor = nullptr;
    if (m_shutdown.load() || !m_descriptor) return MF_E_SHUTDOWN;
    m_descriptor->AddRef();
    *ppStreamDescriptor = m_descriptor;
    return S_OK;
}

STDMETHODIMP SnapCamMfStream::RequestSample(IUnknown* pToken) {
    if (m_shutdown.load()) return MF_E_SHUTDOWN;
    if (m_state.load() != MF_STREAM_STATE_RUNNING) return MF_E_INVALIDREQUEST;
    if (pToken) pToken->AddRef();
    {
        std::lock_guard<std::mutex> lock(m_queueMutex);
        m_tokens.push(pToken);
    }
    m_queueCv.notify_one();
    return S_OK;
}

STDMETHODIMP SnapCamMfStream::SetStreamState(MF_STREAM_STATE value) {
    if (m_shutdown.load()) return MF_E_SHUTDOWN;
    if (value == MF_STREAM_STATE_RUNNING) return StartStream();
    if (value == MF_STREAM_STATE_STOPPED) return StopStream();
    m_state.store(value);
    return S_OK;
}

STDMETHODIMP SnapCamMfStream::GetStreamState(MF_STREAM_STATE* value) {
    if (!value) return E_POINTER;
    *value = m_state.load();
    return S_OK;
}

HRESULT SnapCamMfStream::StartStream() {
    if (m_shutdown.load()) return MF_E_SHUTDOWN;
    EnsureSharedMemory();
    {
        std::lock_guard<std::mutex> lock(m_queueMutex);
        m_workerStop = false;
    }
    m_state.store(MF_STREAM_STATE_RUNNING);
    if (!m_worker.joinable()) {
        AddRef(); // worker holds a reference until it exits
        m_worker = std::thread([this] { WorkerLoop(); Release(); });
    }
    return S_OK;
}

HRESULT SnapCamMfStream::StopStream() {
    m_state.store(MF_STREAM_STATE_STOPPED);
    {
        std::lock_guard<std::mutex> lock(m_queueMutex);
        m_workerStop = true;
        while (!m_tokens.empty()) {
            if (m_tokens.front()) m_tokens.front()->Release();
            m_tokens.pop();
        }
    }
    m_queueCv.notify_all();
    if (m_worker.joinable()) m_worker.join();
    return S_OK;
}

void SnapCamMfStream::ShutdownStream() {
    if (m_shutdown.exchange(true)) return;
    StopStream();
    if (m_eventQueue) m_eventQueue->Shutdown();
}

void SnapCamMfStream::WorkerLoop() {
    LARGE_INTEGER freq{};
    QueryPerformanceFrequency(&freq);
    LONGLONG nextTick = 0;
    for (;;) {
        IUnknown* token = nullptr;
        {
            std::unique_lock<std::mutex> lock(m_queueMutex);
            m_queueCv.wait(lock, [this] { return m_workerStop || !m_tokens.empty(); });
            if (m_workerStop) return;
            token = m_tokens.front();
            m_tokens.pop();
        }
        // Pace delivery at the advertised frame rate.
        LARGE_INTEGER now{};
        QueryPerformanceCounter(&now);
        if (nextTick > now.QuadPart && freq.QuadPart > 0) {
            DWORD sleepMs = static_cast<DWORD>(
                (nextTick - now.QuadPart) * 1000 / freq.QuadPart);
            if (sleepMs > 0 && sleepMs < 1000) Sleep(sleepMs);
            QueryPerformanceCounter(&now);
        }
        nextTick = now.QuadPart + (freq.QuadPart > 0 ? freq.QuadPart / kFrameRate : 0);
        DeliverSample(token);
        if (token) token->Release();
    }
}

HRESULT SnapCamMfStream::DeliverSample(IUnknown* token) {
    uint32_t width = kDefaultWidth;
    uint32_t height = kDefaultHeight;
    IMFMediaTypeHandler* handler = nullptr;
    if (m_descriptor && SUCCEEDED(m_descriptor->GetMediaTypeHandler(&handler))) {
        IMFMediaType* current = nullptr;
        if (SUCCEEDED(handler->GetCurrentMediaType(&current)) && current) {
            UINT32 w = 0, h = 0;
            if (SUCCEEDED(MFGetAttributeSize(current, MF_MT_FRAME_SIZE, &w, &h)) && w && h) {
                width = w;
                height = h;
            }
            current->Release();
        }
        handler->Release();
    }

    const DWORD sampleSize = width * height * 3 / 2;
    IMFMediaBuffer* buffer = nullptr;
    HRESULT hr = MFCreateMemoryBuffer(sampleSize, &buffer);
    if (FAILED(hr)) return hr;
    BYTE* data = nullptr;
    DWORD maxLength = 0;
    hr = buffer->Lock(&data, &maxLength, nullptr);
    if (SUCCEEDED(hr)) {
        FillNv12(data, width, height);
        buffer->Unlock();
        buffer->SetCurrentLength(sampleSize);
    }
    if (FAILED(hr)) {
        buffer->Release();
        return hr;
    }

    IMFSample* sample = nullptr;
    hr = MFCreateSample(&sample);
    if (SUCCEEDED(hr)) hr = sample->AddBuffer(buffer);
    buffer->Release();
    if (FAILED(hr)) {
        SafeRelease(sample);
        return hr;
    }
    sample->SetSampleTime(MFGetSystemTime()); // QPC-based, per Frame Server contract
    sample->SetSampleDuration(kFrameDuration100ns);
    if (token) sample->SetUnknown(MFSampleExtension_Token, token);
    hr = m_eventQueue ? m_eventQueue->QueueEventParamUnk(MEMediaSample, GUID_NULL, S_OK, sample)
                      : MF_E_SHUTDOWN;
    sample->Release();
    return hr;
}

bool SnapCamMfStream::EnsureSharedMemory() {
    std::lock_guard<std::mutex> lock(m_shmMutex);
    if (m_mmfView) return true;

    SECURITY_ATTRIBUTES sa{};
    PSECURITY_DESCRIPTOR sd = nullptr;
    bool haveSa = BuildSecurityAttributes(sa, sd);

    // Frame Server runs in session 0: create/open the Global mapping so the
    // user-session app can open it for writing. Fall back to Local if the
    // Global namespace is unavailable (e.g. in-process test activation).
    m_mmfHandle = CreateFileMappingW(
        INVALID_HANDLE_VALUE, haveSa ? &sa : nullptr, PAGE_READWRITE,
        static_cast<DWORD>(snapcam::kTotalSharedMemorySize >> 32),
        static_cast<DWORD>(snapcam::kTotalSharedMemorySize & 0xFFFFFFFF),
        snapcam::kGlobalSharedMemoryName);
    if (!m_mmfHandle) {
        m_mmfHandle = OpenFileMappingW(FILE_MAP_READ, FALSE, snapcam::kSharedMemoryName);
    }
    if (m_mmfHandle) {
        m_mmfView = static_cast<uint8_t*>(
            MapViewOfFile(m_mmfHandle, FILE_MAP_READ | FILE_MAP_WRITE, 0, 0, 0));
        if (m_mmfView) {
            // A pre-existing smaller section with our name (squatting or
            // an old build) must never be read past its real size.
            MEMORY_BASIC_INFORMATION mbi{};
            if (!VirtualQuery(m_mmfView, &mbi, sizeof(mbi)) ||
                mbi.RegionSize < snapcam::kTotalSharedMemorySize) {
                UnmapViewOfFile(m_mmfView);
                m_mmfView = nullptr;
                CloseHandle(m_mmfHandle);
                m_mmfHandle = nullptr;
            }
        }
        if (!m_mmfView) {
            // Read-only fallback (Local mapping created by the app).
            m_mmfView = static_cast<uint8_t*>(
                MapViewOfFile(m_mmfHandle, FILE_MAP_READ, 0, 0, 0));
        }
        if (!m_mmfView) {
            CloseHandle(m_mmfHandle);
            m_mmfHandle = nullptr;
        }
    }
    if (m_mmfView) {
        // Initialize the header if we created a fresh mapping, so the app
        // writer recognizes the contract when it opens the Global section.
        snapcam::SharedHeader hdr{};
        std::memcpy(&hdr, m_mmfView, sizeof(hdr));
        if (hdr.magic != snapcam::kSharedMagic) {
            snapcam::SharedHeader fresh{};
            fresh.magic = snapcam::kSharedMagic;
            fresh.version = snapcam::kSharedVersion;
            fresh.slotCount = snapcam::kRingSlotCount;
            fresh.slotSize = snapcam::kSlotPayloadSize;
            std::memcpy(m_mmfView, &fresh, sizeof(fresh));
        }
        m_frameEvent = CreateEventW(haveSa ? &sa : nullptr, TRUE, FALSE,
                                    snapcam::kGlobalFrameReadyEventName);
        if (!m_frameEvent) {
            m_frameEvent = OpenEventW(SYNCHRONIZE, FALSE, snapcam::kFrameReadyEventName);
        }
    }
    if (sd) LocalFree(sd);
    return m_mmfView != nullptr;
}

void SnapCamMfStream::CloseSharedMemory() {
    std::lock_guard<std::mutex> lock(m_shmMutex);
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

void SnapCamMfStream::FillPlaceholder(BYTE* dest, uint32_t width, uint32_t height) {
    // Soft light placeholder matching the DirectShow filter (emerald band).
    for (uint32_t y = 0; y < height; ++y) {
        bool band = (y > height / 2 - 24 && y < height / 2 + 24);
        std::memset(dest + static_cast<size_t>(y) * width, band ? 90 : 240, width);
    }
    std::memset(dest + static_cast<size_t>(width) * height, 128,
                static_cast<size_t>(width) * height / 2);
}

void SnapCamMfStream::FillNv12(BYTE* dest, uint32_t width, uint32_t height) {
    if (!EnsureSharedMemory()) {
        FillPlaceholder(dest, width, height);
        return;
    }
    snapcam::SharedHeader hdr{};
    std::memcpy(&hdr, m_mmfView, sizeof(hdr));
    const bool valid =
        hdr.magic == snapcam::kSharedMagic &&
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
        hdr.dataSize > 0 && hdr.dataSize <= hdr.slotSize &&
        // Stale-frame guard: writer stamps UtcNow ticks (100ns); a
        // crashed/killed app must not freeze the last frame forever.
        hdr.timestamp100ns > 0 &&
        [] (int64_t ts) {
            FILETIME ft{}; GetSystemTimeAsFileTime(&ft);
            int64_t now = (static_cast<int64_t>(ft.dwHighDateTime) << 32) | ft.dwLowDateTime;
            // FILETIME epoch 1601 vs .NET ticks epoch year 1: diff below.
            const int64_t kEpochDiff = 504911232000000000LL;
            int64_t age = (now + kEpochDiff) - ts;
            return age > -10000000LL && age < 20000000LL; // <2s old
        }(hdr.timestamp100ns);
    if (!valid) {
        FillPlaceholder(dest, width, height);
        return;
    }
    const uint8_t* src = m_mmfView + sizeof(snapcam::SharedHeader) +
                         static_cast<size_t>(hdr.activeSlot) * hdr.slotSize;
    const auto fmt = static_cast<snapcam::PixelFormat>(hdr.pixelFormat);
    BYTE* yPlane = dest;
    BYTE* uvPlane = dest + static_cast<size_t>(width) * height;

    auto srcPixel = [&](uint32_t sx, uint32_t sy, int& r, int& g, int& b) {
        if (fmt == snapcam::PixelFormat::Bgra32) {
            const uint8_t* p = src + static_cast<size_t>(sy) * hdr.stride + sx * 4;
            b = p[0]; g = p[1]; r = p[2];
        } else { // Rgb24 stored as B,G,R like the DirectShow path
            const uint8_t* p = src + static_cast<size_t>(sy) * hdr.stride + sx * 3;
            b = p[0]; g = p[1]; r = p[2];
        }
    };

    if (fmt == snapcam::PixelFormat::Nv12) {
        const uint8_t* srcY = src;
        const uint8_t* srcUv = src + static_cast<size_t>(hdr.stride) * hdr.height;
        for (uint32_t y = 0; y < height; ++y) {
            uint32_t sy = y * hdr.height / height;
            for (uint32_t x = 0; x < width; ++x) {
                uint32_t sx = x * hdr.width / width;
                yPlane[static_cast<size_t>(y) * width + x] =
                    srcY[static_cast<size_t>(sy) * hdr.stride + sx];
            }
        }
        for (uint32_t y = 0; y < height / 2; ++y) {
            uint32_t sy = y * (hdr.height / 2) / (height / 2);
            for (uint32_t x = 0; x < width / 2; ++x) {
                uint32_t sx = x * (hdr.width / 2) / (width / 2);
                const uint8_t* p = srcUv + static_cast<size_t>(sy) * hdr.stride + sx * 2;
                BYTE* q = uvPlane + static_cast<size_t>(y) * width + x * 2;
                q[0] = p[0];
                q[1] = p[1];
            }
        }
        return;
    }

    for (uint32_t y = 0; y < height; ++y) {
        uint32_t sy = y * hdr.height / height;
        for (uint32_t x = 0; x < width; ++x) {
            uint32_t sx = x * hdr.width / width;
            int r = 0, g = 0, b = 0;
            srcPixel(sx, sy, r, g, b);
            int yy = ((66 * r + 129 * g + 25 * b + 128) >> 8) + 16;
            yPlane[static_cast<size_t>(y) * width + x] =
                static_cast<BYTE>(yy < 16 ? 16 : (yy > 235 ? 235 : yy));
        }
    }
    for (uint32_t y = 0; y < height / 2; ++y) {
        uint32_t sy = (y * 2) * hdr.height / height;
        for (uint32_t x = 0; x < width / 2; ++x) {
            uint32_t sx = (x * 2) * hdr.width / width;
            int r = 0, g = 0, b = 0;
            srcPixel(sx, sy, r, g, b);
            int u = ((-38 * r - 74 * g + 112 * b + 128) >> 8) + 128;
            int v = ((112 * r - 94 * g - 18 * b + 128) >> 8) + 128;
            BYTE* q = uvPlane + static_cast<size_t>(y) * width + x * 2;
            q[0] = static_cast<BYTE>(u < 16 ? 16 : (u > 240 ? 240 : u));
            q[1] = static_cast<BYTE>(v < 16 ? 16 : (v > 240 ? 240 : v));
        }
    }
}

// ------------------------------------------------------------ Class factory

SnapCamMfClassFactory::SnapCamMfClassFactory() { g_dllRefCount.fetch_add(1); }
SnapCamMfClassFactory::~SnapCamMfClassFactory() { g_dllRefCount.fetch_sub(1); }

STDMETHODIMP SnapCamMfClassFactory::QueryInterface(REFIID riid, void** ppv) {
    if (!ppv) return E_POINTER;
    *ppv = nullptr;
    if (riid == IID_IUnknown || riid == IID_IClassFactory) {
        *ppv = static_cast<IClassFactory*>(this);
        AddRef();
        return S_OK;
    }
    return E_NOINTERFACE;
}

STDMETHODIMP_(ULONG) SnapCamMfClassFactory::AddRef() { return m_refCount.fetch_add(1) + 1; }

STDMETHODIMP_(ULONG) SnapCamMfClassFactory::Release() {
    ULONG count = m_refCount.fetch_sub(1) - 1;
    if (count == 0) delete this;
    return count;
}

STDMETHODIMP SnapCamMfClassFactory::CreateInstance(IUnknown* pUnkOuter, REFIID riid, void** ppv) {
    if (!ppv) return E_POINTER;
    *ppv = nullptr;
    if (pUnkOuter) return CLASS_E_NOAGGREGATION;
    auto* activate = new (std::nothrow) SnapCamMfActivate();
    if (!activate) return E_OUTOFMEMORY;
    HRESULT hr = activate->QueryInterface(riid, ppv);
    activate->Release();
    return hr;
}

STDMETHODIMP SnapCamMfClassFactory::LockServer(BOOL fLock) {
    if (fLock) g_dllRefCount.fetch_add(1);
    else g_dllRefCount.fetch_sub(1);
    return S_OK;
}

// --------------------------------------------------------------- DLL exports

BOOL APIENTRY DllMain(HINSTANCE hinstDLL, DWORD fdwReason, LPVOID) {
    if (fdwReason == DLL_PROCESS_ATTACH) {
        g_hInstance = hinstDLL;
        DisableThreadLibraryCalls(hinstDLL);
    }
    return TRUE;
}

STDAPI DllGetClassObject(REFCLSID rclsid, REFIID riid, LPVOID* ppv) {
    if (rclsid != CLSID_SnapCamMfVirtualCam) return CLASS_E_CLASSNOTAVAILABLE;
    auto* factory = new (std::nothrow) SnapCamMfClassFactory();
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
    StringFromGUID2(CLSID_SnapCamMfVirtualCam, clsidStr, 64);

    wchar_t keyPath[256]{};
    StringCchPrintfW(keyPath, 256, L"CLSID\\%s", clsidStr);
    HRESULT hr = SetRegString(HKEY_CLASSES_ROOT, keyPath, nullptr,
                              L"SnapCam Media Foundation Virtual Camera");
    if (FAILED(hr)) return hr;
    StringCchPrintfW(keyPath, 256, L"CLSID\\%s\\InprocServer32", clsidStr);
    hr = SetRegString(HKEY_CLASSES_ROOT, keyPath, nullptr, modulePath);
    if (FAILED(hr)) return hr;
    return SetRegString(HKEY_CLASSES_ROOT, keyPath, L"ThreadingModel", L"Both");
}

STDAPI DllUnregisterServer() {
    wchar_t clsidStr[64]{};
    StringFromGUID2(CLSID_SnapCamMfVirtualCam, clsidStr, 64);
    wchar_t keyPath[256]{};
    StringCchPrintfW(keyPath, 256, L"CLSID\\%s\\InprocServer32", clsidStr);
    RegDeleteKeyW(HKEY_CLASSES_ROOT, keyPath);
    StringCchPrintfW(keyPath, 256, L"CLSID\\%s", clsidStr);
    RegDeleteKeyW(HKEY_CLASSES_ROOT, keyPath);
    return S_OK;
}
