# Changelog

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
