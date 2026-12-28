# SnapCam Windows `windows-v1.0.0` — Release Notes

- **Repository:** https://github.com/hamidmohseniir/snapcam
- **Tag Convention:** `windows-v1.0.0` (isolated from Android `android-v*` releases)
- **Assets:** `snapcam-windows-v1.0.0.zip` + `windows-SHA256SUMS.txt`
- **DirectShow Virtual Camera (`SnapCamVirtualCam.dll`):** User-mode COM filter registered via `regsvr32`, compatible with Chrome, Edge, Firefox, Zoom, Discord, Microsoft Teams, and OBS Studio.
- **Full UI Set (`WIN-01`–`WIN-08`):** Emerald Light Mode, Persian RTL (`Vazirmatn`), **Iconsax Outline** iconography, BiDi-safe LTR spans, and zero dark-mode leaks.
- **Shared-Repo Auto-Updater:** Queries `/releases?per_page=20` on `hamidmohseniir/snapcam`, skips drafts/prereleases and Android releases, downloads `snapcam-windows-v*.zip` with live progress, verifies **SHA-256** against `windows-SHA256SUMS.txt`, and performs clean in-place restart.
- **Scope Note:** SnapCam is a standard virtual webcam utility for video calls and streaming; it is not designed to bypass strict KYC/liveness verification systems.
