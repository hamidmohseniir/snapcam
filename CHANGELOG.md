# Changelog

## Windows 1.0.8 (2026-12-30)
- Removed the invalid SwDevice fallback reintroduced by the 1.0.7 rollback. Its `SwDeviceCreate` ABI, callback, `DEVPROPERTY` layout and capture GUID were wrong, and Microsoft requires Administrator access for that API; on the test PC it ran after `IMFVirtualCamera::Start` failed and could freeze buttons or crash the app.
- MF virtual-camera start/restart now runs on a background thread with serialized lifecycle, keeps the MF platform reference across restart, cleans up with Stop + Remove (never Shutdown), and retries create/start exactly once after `MF_E_SHUTDOWN` (0xC00D3E85) with every HRESULT logged to `crash.log`.
- Capability detection still probes the `MFCreateVirtualCamera` export instead of trusting the Windows build number. Systems without that API (for example Windows 10) are reported DirectShow-only; Windows Camera support there would require a real stub-driver package.
- Driver health now checks HKLM registration explicitly and requires the ProgramData MF DLL to be byte-identical (SHA-256) to the bundled DLL, so an old same-version DLL is no longer reported healthy. Repair no longer writes guessed DeviceClasses registry keys.
- Both native DLLs now use the static CRT so Frame Server and DirectShow consumers do not depend on a separately installed VC++ runtime.
- Android was not changed. Real-device verification in Windows Camera, OBS and Chrome is still required; this entry does not claim the camera is fixed until live-image evidence and logs are collected.

## windows-v1.0.0 (2026-12-28)
- Complete Windows release package for **SnapCam** (`https://github.com/hamidmohseniir/snapcam`).
- Added DirectShow user-mode virtual camera filter (`SnapCamVirtualCam.dll`, `RGB24` / `NV12` / `BGRA32`, up to `1080p60`) with 64-byte shared-memory ring buffer IPC.
- Implemented all **8 Windows UI screens/states** (`WIN-01`–`WIN-08`) in Emerald Light Mode, Persian RTL (`Vazirmatn`), BiDi-safe LTR spans, and **Iconsax Outline** vector iconography:
  - `WIN-01` Main Pairing / QR & Waiting Preview
  - `WIN-02` Driver Status & Quick Setup
  - `WIN-03` Video & Orientation Settings
  - `WIN-04` Connection Mode & Diagnostics + 30s latency sparkline + copyable log
  - `WIN-05` System Tray Mini-Popup (`320×420`)
  - `WIN-06` In-App GitHub Auto-Updater Modal (Checking, Update Available, Up-to-Date, Error/Retry, SHA-256 verification)
  - `WIN-07` About, Version & GitHub Links View (`hamidmohseniir/snapcam`)
  - `WIN-08` Connected Live Stream & Amber Reconnect / Rose Error Banner States
- Hardened `GitHubUpdaterService` for shared Windows/Android repo (`hamidmohseniir/snapcam`): queries `/releases?per_page=20`, filters `windows-v*` tags / `snapcam-windows-v*.zip` assets, and verifies SHA-256 against `windows-SHA256SUMS.txt` (with fallback to `SHA256SUMS.txt`).
- Updated `.github/workflows/build-windows.yml` to trigger on `windows-v*` tags (never colliding with Android `android-v*` tags).
