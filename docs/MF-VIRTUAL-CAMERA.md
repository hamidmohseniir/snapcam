# Media Foundation Virtual Camera — implemented in v1.0.2

## Windows 1.0.8 step
1.0.8 is a deliberately narrow step from the 1.0.7 rollback state. It
removes the invalid SwDevice fallback, moves MF start/restart off the UI
thread, uses Stop + Remove cleanup with one logged `MF_E_SHUTDOWN`
remove/recreate/start recovery attempt, checks HKLM registration plus
SHA-256 identity of the ProgramData MF DLL, and static-links the CRT in
both native DLLs. It does not change Android or the MF media-source
contract yet. Acceptance still requires live phone image evidence in
Windows Camera, OBS and Chrome plus driver-page status and `crash.log`
HRESULTs from the real Windows machine.

## Why
DirectShow-only registration is invisible to Windows Camera and other Media
Foundation apps. v1.0.2 adds a real MF virtual camera alongside DirectShow.

## Architecture
- `windows-vcam-mf/SnapCamMfVirtualCam.dll` (CMake/MSVC x64): COM class
  `{C7A3E5B1-9D24-4F68-A1B2-3C4D5E6F7A8B}` implementing `IMFActivate`;
  `ActivateObject` creates an `IMFMediaSourceEx` with one
  `IMFMediaStream2` video stream (NV12 1280x720@30 and 1920x1080@30,
  stream attributes `MF_DEVICESTREAM_STREAM_CATEGORY=PINNAME_VIDEO_CAPTURE`,
  `MF_DEVICESTREAM_STREAM_ID=0`, `MF_DEVICESTREAM_FRAMESERVER_SHARED=1`,
  `MF_DEVICESTREAM_ATTRIBUTE_FRAMESOURCE_TYPES=MFFrameSourceTypes_Color`).
- The app calls `MFCreateVirtualCamera(SoftwareCameraSource, Session,
  CurrentUser, "SnapCam Camera", "{C7A3E5B1-...}", nullptr, 0)` at startup
  (Windows 11 build 22000+) and holds the object for its lifetime, so the
  camera exists while SnapCam runs.
- Frame Server (Local Service, session 0) loads the DLL, so registration
  installs it to `%ProgramData%\SnapCam\SnapCamMfVirtualCam.dll` (never the
  user profile) and registers `HKLM\SOFTWARE\Classes\CLSID\{...}\InprocServer32`
  via regsvr32 in the same elevated repair flow as the DirectShow DLL.
- Frames: same shared-memory ring/header as DirectShow. The MF source
  creates `Global\SnapCamSharedFrameBuffer_v1` (+ event) with a DACL for
  SYSTEM / Local Service / Authenticated Users; `VirtualCamWriter`
  dual-writes Local + Global, and the DirectShow filter reads Global first,
  then Local. Placeholder frame when the phone is disconnected/paused.
- Driver page shows MF status; repair verifies the registered path is the
  ProgramData copy and byte-identical (SHA-256) to the bundled DLL.

## Test on Windows 11
1. Run v1.0.2, open driver page, press repair (one UAC), restart SnapCam.
2. Connect phone by QR; confirm live preview in SnapCam.
3. Windows Camera: select "SnapCam Camera", expect live phone image.
4. OBS: Video Capture Device -> SnapCam Camera, expect image.
5. Chrome camera settings/preview: SnapCam Camera, expect image.
6. OBS + Chrome simultaneously; disconnect phone -> placeholder, no crash.

## Risks
- First MSVC build of the MF DLL and first Frame Server activation are the
  real test (cannot compile/run on Linux).
- Unsigned DLL in Frame Server may trigger Defender/Smart App Control.
- If the ProgramData DLL is locked by Frame Server during repair copy,
  close camera apps (and possibly restart the Frame Server service) first.
