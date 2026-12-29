# Media Foundation Virtual Camera — feasibility and plan

## Why
SnapCam currently registers only a DirectShow capture filter
(`SnapCamVirtualCam.dll`, CLSID `{B9F4E8A2-4C61-4E53-9B2D-7F1A2C3D4E5F}`).
OBS and Chrome enumerate DirectShow devices, so they see "SnapCam Camera".
Windows Camera and other Media Foundation apps do not enumerate DirectShow
filters, so SnapCam is invisible there (confirmed in QA v1.0.1).

## Feasibility
Windows 11 (build 22000+) supports `MFCreateVirtualCamera`
(`mfvirtualcamera.h`, `MFVirtualCameraType_SoftwareCameraSource`) with a
custom `IMFMediaSource` hosted in a COM DLL registered under
`HKLM\SOFTWARE\Microsoft\Windows Media Foundation\...` via
`IMFVirtualCamera::Start`. This is a substantial separate component:
a new native DLL implementing IMFMediaSource/IMFMediaStream, media types
(NV12 1280x720@30), sample delivery from the existing shared-memory ring
(`Local\SnapCamSharedFrameBuffer_v1`, read-only per consumer), lifetime
management (the virtual camera lives in the Frame Server service process,
so the DLL must be registered machine-wide and signed/unsigned DLL loading
policy in Frame Server must be tested), and install/uninstall elevation.

It is NOT reasonably contained in a patch release without breaking the
working DirectShow path, and it cannot be compile- or runtime-tested on
Linux. Decision for v1.0.2: keep DirectShow, document exact plan here.

## Exact implementation plan (next milestone)
1. New project `windows-mf-vcam/` (CMake, MSVC, x64): COM DLL
   `SnapCamMfVirtualCam.dll` implementing `IMFMediaSource`,
   `IMFMediaStream`, `IMFAttributes`, `IKsControl` minimal surface.
2. Reuse `windows-vcam/SharedFrameBuffer.h` contract read-only
   (`FILE_MAP_READ`), same placeholder frame when phone disconnected.
3. Media types: NV12 1280x720@30 and 1920x1080@30; sample timestamps from
   header `Timestamp100ns`.
4. Registration helper in DriverSetupService: `MFCreateVirtualCamera`
   via P/Invoke (Windows 11 check `Environment.OSVersion.Build >= 22000`),
   friendly name "SnapCam Camera", source CLSID of the MF DLL; Start/Stop
   with app lifetime; status check + repair like DirectShow path check.
5. Installer: register MF DLL (regsvr32, UAC), keep DirectShow registration.
6. Test matrix on real Windows 11: Windows Camera, Chrome, OBS, Zoom/Teams,
   simultaneous OBS+Chrome, phone disconnect placeholder, app exit cleanup.
7. Risks: Frame Server DLL load policy/signing, service-session shared
   memory namespace (`Local\` vs `Global\` — Frame Server runs in session 0,
   so the shared section likely must move to `Global\` with a proper ACL),
   and per-user vs machine-wide registration.

## v1.0.2 multi-consumer note
The DirectShow filter already opens the shared mapping read-only
(`FILE_MAP_READ`) per consumer instance with no exclusive mutex. The frame
event was changed from auto-reset to a manual-reset pulse so OBS and Chrome
waiting simultaneously both wake on each frame instead of only one.
