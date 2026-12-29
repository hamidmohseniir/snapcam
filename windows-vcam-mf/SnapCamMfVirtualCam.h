#pragma once

#include <windows.h>
#include <mfapi.h>
#include <mferror.h>
#include <mfidl.h>
#include <mfobjects.h>
#include <ks.h>
#include <ksmedia.h>
#include <ksproxy.h>
#include <atomic>
#include <condition_variable>
#include <cstdint>
#include <mutex>
#include <queue>
#include <thread>

#include "SharedFrameBuffer.h"

// {C7A3E5B1-9D24-4F68-A1B2-3C4D5E6F7A8B}
DEFINE_GUID(CLSID_SnapCamMfVirtualCam,
    0xc7a3e5b1, 0x9d24, 0x4f68, 0xa1, 0xb2, 0x3c, 0x4d, 0x5e, 0x6f, 0x7a, 0x8b);

extern std::atomic<long> g_dllRefCount;
extern HINSTANCE g_hInstance;

class SnapCamMfStream;
class SnapCamMfSource;

// IMFActivate handed to Frame Server; ActivateObject creates the media source.
class SnapCamMfActivate final : public IMFActivate {
public:
    SnapCamMfActivate();
    ~SnapCamMfActivate();

    STDMETHODIMP QueryInterface(REFIID riid, void** ppv) override;
    STDMETHODIMP_(ULONG) AddRef() override;
    STDMETHODIMP_(ULONG) Release() override;

    // IMFAttributes (delegated to an MF attribute store)
    STDMETHODIMP GetItem(REFGUID guidKey, PROPVARIANT* pValue) override;
    STDMETHODIMP GetItemType(REFGUID guidKey, MF_ATTRIBUTE_TYPE* pType) override;
    STDMETHODIMP CompareItem(REFGUID guidKey, REFPROPVARIANT Value, BOOL* pbResult) override;
    STDMETHODIMP Compare(IMFAttributes* pTheirs, MF_ATTRIBUTES_MATCH_TYPE MatchType, BOOL* pbResult) override;
    STDMETHODIMP GetUINT32(REFGUID guidKey, UINT32* punValue) override;
    STDMETHODIMP GetUINT64(REFGUID guidKey, UINT64* punValue) override;
    STDMETHODIMP GetDouble(REFGUID guidKey, double* pfValue) override;
    STDMETHODIMP GetGUID(REFGUID guidKey, GUID* pguidValue) override;
    STDMETHODIMP GetStringLength(REFGUID guidKey, UINT32* pcchLength) override;
    STDMETHODIMP GetString(REFGUID guidKey, LPWSTR pwszValue, UINT32 cchBufSize, UINT32* pcchLength) override;
    STDMETHODIMP GetAllocatedString(REFGUID guidKey, LPWSTR* ppwszValue, UINT32* pcchLength) override;
    STDMETHODIMP GetBlobSize(REFGUID guidKey, UINT32* pcbBlobSize) override;
    STDMETHODIMP GetBlob(REFGUID guidKey, UINT8* pBuf, UINT32 cbBufSize, UINT32* pcbBlobSize) override;
    STDMETHODIMP GetAllocatedBlob(REFGUID guidKey, UINT8** ppBuf, UINT32* pcbSize) override;
    STDMETHODIMP GetUnknown(REFGUID guidKey, REFIID riid, LPVOID* ppv) override;
    STDMETHODIMP SetItem(REFGUID guidKey, REFPROPVARIANT Value) override;
    STDMETHODIMP DeleteItem(REFGUID guidKey) override;
    STDMETHODIMP DeleteAllItems() override;
    STDMETHODIMP SetUINT32(REFGUID guidKey, UINT32 unValue) override;
    STDMETHODIMP SetUINT64(REFGUID guidKey, UINT64 unValue) override;
    STDMETHODIMP SetDouble(REFGUID guidKey, double fValue) override;
    STDMETHODIMP SetGUID(REFGUID guidKey, REFGUID guidValue) override;
    STDMETHODIMP SetString(REFGUID guidKey, LPCWSTR wszValue) override;
    STDMETHODIMP SetBlob(REFGUID guidKey, const UINT8* pBuf, UINT32 cbBufSize) override;
    STDMETHODIMP SetUnknown(REFGUID guidKey, IUnknown* pUnknown) override;
    STDMETHODIMP LockStore() override;
    STDMETHODIMP UnlockStore() override;
    STDMETHODIMP GetCount(UINT32* pcItems) override;
    STDMETHODIMP GetItemByIndex(UINT32 unIndex, GUID* pguidKey, PROPVARIANT* pValue) override;
    STDMETHODIMP CopyAllItems(IMFAttributes* pDest) override;

    // IMFActivate
    STDMETHODIMP ActivateObject(REFIID riid, void** ppv) override;
    STDMETHODIMP ShutdownObject() override;
    STDMETHODIMP DetachObject() override;

private:
    std::atomic<ULONG> m_refCount{1};
    IMFAttributes* m_attributes{nullptr};
    SnapCamMfSource* m_source{nullptr};
    std::mutex m_mutex;
};

class SnapCamMfSource final : public IMFMediaSourceEx, public IKsControl, public IMFGetService {
public:
    SnapCamMfSource();
    ~SnapCamMfSource();

    HRESULT Initialize();

    STDMETHODIMP QueryInterface(REFIID riid, void** ppv) override;
    STDMETHODIMP_(ULONG) AddRef() override;
    STDMETHODIMP_(ULONG) Release() override;

    // IMFMediaEventGenerator
    STDMETHODIMP BeginGetEvent(IMFAsyncCallback* pCallback, IUnknown* punkState) override;
    STDMETHODIMP EndGetEvent(IMFAsyncResult* pResult, IMFMediaEvent** ppEvent) override;
    STDMETHODIMP GetEvent(DWORD dwFlags, IMFMediaEvent** ppEvent) override;
    STDMETHODIMP QueueEvent(MediaEventType met, REFGUID guidExtendedType, HRESULT hrStatus,
                            const PROPVARIANT* pvValue) override;

    // IMFMediaSource
    STDMETHODIMP GetCharacteristics(DWORD* pdwCharacteristics) override;
    STDMETHODIMP CreatePresentationDescriptor(IMFPresentationDescriptor** ppPresentationDescriptor) override;
    STDMETHODIMP Start(IMFPresentationDescriptor* pPresentationDescriptor, const GUID* pguidTimeFormat,
                       const PROPVARIANT* pvarStartPosition) override;
    STDMETHODIMP Stop() override;
    STDMETHODIMP Pause() override;
    STDMETHODIMP Shutdown() override;

    // IMFMediaSourceEx
    STDMETHODIMP SetD3DManager(IUnknown* pManager) override;
    STDMETHODIMP GetSourceAttributes(IMFAttributes** ppAttributes) override;
    STDMETHODIMP GetStreamAttributes(DWORD dwStreamIdentifier, IMFAttributes** ppAttributes) override;
    // Note: IMFMediaSourceEx has no SetStreamState; stream state is set
    // through IMFMediaStream2::SetStreamState on the stream object.

    // IKsControl (required by Frame Server custom media source contract)
    STDMETHODIMP KsProperty(PKSPROPERTY pProperty, ULONG ulPropertyLength,
                            LPVOID pvPropertyData, ULONG ulDataLength,
                            ULONG* pulBytesReturned) override;
    STDMETHODIMP KsMethod(PKSMETHOD pMethod, ULONG ulMethodLength,
                          LPVOID pvMethodData, ULONG ulDataLength,
                          ULONG* pulBytesReturned) override;
    STDMETHODIMP KsEvent(PKSEVENT pEvent, ULONG ulEventLength,
                         LPVOID pvEventData, ULONG ulDataLength,
                         ULONG* pulBytesReturned) override;

    // IMFGetService (required by Frame Server custom media source contract)
    STDMETHODIMP GetService(REFGUID guidService, REFIID riid, LPVOID* ppvObject) override;

    bool IsShutdown() const { return m_shutdown.load(); }
    HRESULT SetSourceAttributes(IMFAttributes* attrs);

private:
    std::atomic<ULONG> m_refCount{1};
    IMFMediaEventQueue* m_eventQueue{nullptr};
    IMFAttributes* m_sourceAttributes{nullptr};
    bool m_streamAnnounced{false};
    SnapCamMfStream* m_stream{nullptr};
    std::atomic<bool> m_shutdown{false};
    std::atomic<bool> m_running{false};
    LARGE_INTEGER m_startQpc{};
    LARGE_INTEGER m_qpcFreq{};
};

class SnapCamMfStream final : public IMFMediaStream2 {
public:
    explicit SnapCamMfStream(SnapCamMfSource* source);
    ~SnapCamMfStream();

    HRESULT Initialize();
    HRESULT StartStream();
    HRESULT StopStream();
    void ShutdownStream();
    IMFStreamDescriptor* Descriptor() const { return m_descriptor; }

    STDMETHODIMP QueryInterface(REFIID riid, void** ppv) override;
    STDMETHODIMP_(ULONG) AddRef() override;
    STDMETHODIMP_(ULONG) Release() override;

    // IMFMediaEventGenerator
    STDMETHODIMP BeginGetEvent(IMFAsyncCallback* pCallback, IUnknown* punkState) override;
    STDMETHODIMP EndGetEvent(IMFAsyncResult* pResult, IMFMediaEvent** ppEvent) override;
    STDMETHODIMP GetEvent(DWORD dwFlags, IMFMediaEvent** ppEvent) override;
    STDMETHODIMP QueueEvent(MediaEventType met, REFGUID guidExtendedType, HRESULT hrStatus,
                            const PROPVARIANT* pvValue) override;

    // IMFMediaStream
    STDMETHODIMP GetMediaSource(IMFMediaSource** ppMediaSource) override;
    STDMETHODIMP GetStreamDescriptor(IMFStreamDescriptor** ppStreamDescriptor) override;
    STDMETHODIMP RequestSample(IUnknown* pToken) override;

    // IMFMediaStream2
    STDMETHODIMP SetStreamState(MF_STREAM_STATE value) override;
    STDMETHODIMP GetStreamState(MF_STREAM_STATE* value) override;

private:
    void WorkerLoop();
    HRESULT DeliverSample(IUnknown* token);
    bool EnsureSharedMemory();
    void CloseSharedMemory();
    void FillNv12(BYTE* dest, uint32_t width, uint32_t height);
    void FillPlaceholder(BYTE* dest, uint32_t width, uint32_t height);

    std::atomic<ULONG> m_refCount{1};
    SnapCamMfSource* m_source{nullptr}; // AddRef'ed: stream may outlive source refs held by Frame Server
    IMFMediaEventQueue* m_eventQueue{nullptr};
    IMFStreamDescriptor* m_descriptor{nullptr};
    std::atomic<MF_STREAM_STATE> m_state{MF_STREAM_STATE_STOPPED};
    std::atomic<bool> m_shutdown{false};

    std::thread m_worker;
    std::mutex m_queueMutex;
    std::condition_variable m_queueCv;
    std::queue<IUnknown*> m_tokens;
    bool m_workerStop{false};

    HANDLE m_mmfHandle{nullptr};
    uint8_t* m_mmfView{nullptr};
    HANDLE m_frameEvent{nullptr};
    std::mutex m_shmMutex;
};

class SnapCamMfClassFactory final : public IClassFactory {
public:
    SnapCamMfClassFactory();
    ~SnapCamMfClassFactory();
    STDMETHODIMP QueryInterface(REFIID riid, void** ppv) override;
    STDMETHODIMP_(ULONG) AddRef() override;
    STDMETHODIMP_(ULONG) Release() override;
    STDMETHODIMP CreateInstance(IUnknown* pUnkOuter, REFIID riid, void** ppv) override;
    STDMETHODIMP LockServer(BOOL fLock) override;

private:
    std::atomic<ULONG> m_refCount{1};
};
