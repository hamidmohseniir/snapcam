# SnapCam Windows (`windows-v1.0.0`)

مخزن رسمی مشترک (Windows + Android): [github.com/hamidmohseniir/snapcam](https://github.com/hamidmohseniir/snapcam)

این بسته شامل تمام اجزای نسخهٔ نهایی ویندوز **SnapCam** است:

- `windows-vcam-dll/` — درایور وب‌کم مجازی **DirectShow** (`SnapCamVirtualCam.dll`، C++17 + CMake)
- `windows-app/` — برنامهٔ دسکتاپ **C# / .NET 8 WPF** با هر ۸ صفحه/وضعیت **`WIN-01` تا `WIN-08`** (تم **Emerald Light Mode**، فارسی RTL با فونت **Vazirmatn**، آیکون‌های **Iconsax Outline** و آپدیتر امن سازگار با مخزن مشترک)
- `signaling-worker/` — سرور سیگنالینگ **Cloudflare Worker** (TypeScript + Durable Objects) برای حالت اینترنت
- `.github/workflows/build-windows.yml` — وُرک‌فلو **GitHub Actions** با تریگر اختصاصی `windows-v*` (بدون تداخل با `android-v*`)
- `windows-build/` — اسکریپت‌های خالص ASCII با پایان خط CRLF (`build-windows.bat`, `install-vcam.bat`, `uninstall-vcam.bat`)

## انتشار نسخهٔ ویندوز روی GitHub (Shared Repo)
برای جلوگیری از تداخل با تگ‌های اندروید (`android-v*`)، انتشار ویندوز **فقط** با پیشوند `windows-v` انجام می‌شود:

```bash
git tag windows-v1.0.0
git push origin windows-v1.0.0
```

وُرک‌فلو فایل‌های `snapcam-windows-v1.0.0.zip` و `windows-SHA256SUMS.txt` را می‌سازد و به Release پیوست می‌کند. آپدیتر درون‌برنامه‌ای (`WIN-06` / `GitHubUpdaterService.cs`) لیست `/releases?per_page=20` را بررسی می‌کند، انتشارهای اندروید را نادیده می‌گیرد و فایل ویندوز را با **SHA-256** تأیید می‌کند.

## بیلد محلی روی Windows
1. پیش‌نیازها: **Visual Studio 2022** (Desktop development with C++ + CMake) و **.NET 8 SDK**
2. فایل `windows-build\build-windows.bat` را اجرا کنید.
3. برای ثبت درایور دوربین مجازی، `windows-build\install-vcam.bat` را با دسترسی Administrator اجرا کنید.
