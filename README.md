# SnapCam

## فارسی

SnapCam پروژه‌ای رایگان و در حال توسعه برای تبدیل دوربین گوشی اندرویدی به وب‌کم مجازی ویندوز است؛ برای تماس تصویری، استریم و ضبط معمولی.

> **وضعیت:** در حال توسعه. هنوز نسخه عمومی، APK یا نصب‌کننده ویندوز منتشر نشده است.

### نسخه اول (MVP)

نسخه اول عمداً محدود است تا واقعاً تمام و منتشر شود:

- اتصال Wi-Fi در شبکه محلی با کد QR
- تصویر 720p با 30 فریم بر ثانیه
- اپ اندروید برای ارسال تصویر دوربین
- برنامه گیرنده و پیش‌نمایش روی ویندوز
- دوربین مجازی قابل انتخاب در برنامه‌های سازگار ویندوز
- نصب و حذف تمیز
- انتشار APK، نصب‌کننده ویندوز و هش SHA-256 در GitHub Releases

اتصال USB، اتصال اینترنتی WebRTC، انتقال میکروفون و امکانات پولی احتمالی، بعد از کارکردن و انتشار نسخه اول بررسی می‌شوند.

### دریافت سورس

سورس اولیه از ایجنت برنامه‌نویس از طریق پوشه مشترک Google Drive تحویل گرفته می‌شود:

```text
SnapCam/
├── win/
└── android/
```

جزئیات تحویل در [docs/SOURCE-HANDOFF.md](docs/SOURCE-HANDOFF.md) و معماری برنامه‌ریزی‌شده در [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) آمده است.

### بیلد و انتشار

مسیر انتشار، GitHub Actions است:

- Job اندروید روی Ubuntu، APK/AAB را می‌سازد.
- Job ویندوز روی `windows-latest`، برنامه ویندوز، DLL دوربین مجازی و نصب‌کننده را می‌سازد.
- خروجی‌های تأییدشده همراه هش SHA-256 در GitHub Releases منتشر می‌شوند.

کلید امضا، رمزها و Secretها هرگز داخل سورس یا این مخزن قرار نمی‌گیرند و فقط از مسیر امن GitHub Secrets یا محل امن تعیین‌شده تزریق می‌شوند.

### مرز استفاده

SnapCam برای تماس، آموزش، استریم و ضبط معمولی است؛ ابزار دورزدن احراز هویت یا بررسی زنده‌بودن (KYC/liveness) نیست. سرویس‌های سخت‌گیرانه ممکن است دوربین مجازی را نپذیرند.

---

## English

SnapCam is a free, in-development project that turns an Android phone camera into a virtual webcam on Windows for ordinary video calls, streaming, and recording.

> **Status:** In development. No public release, APK, or Windows installer is available yet.

### First release (MVP)

The first release is intentionally narrow:

- Wi-Fi/LAN connection with QR pairing
- 720p at 30 fps
- Android camera sender app
- Windows receiver and live preview
- Virtual camera selectable in compatible Windows applications
- Clean install and uninstall
- APK, Windows installer, and SHA-256 hashes published through GitHub Releases

USB, internet/WebRTC connection, microphone passthrough, and any possible paid features will be considered only after the first release works and ships.

### Source intake and builds

Initial source is handed off through the shared Google Drive folder under `SnapCam/win` and `SnapCam/android`. See [docs/SOURCE-HANDOFF.md](docs/SOURCE-HANDOFF.md).

Builds will run through GitHub Actions: Android on Ubuntu and Windows components on `windows-latest`. Signing keys, passwords, and secrets must never be committed to this repository.

SnapCam is not a KYC or liveness-bypass tool.
