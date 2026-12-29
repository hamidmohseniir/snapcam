# SnapCam Android (`snapcam-android-v1.0.0`)

فرستنده اندروید پروژه **SnapCam** برای تبدیل دوربین گوشی به وب‌کم باکیفیت و کم‌تأخیر ویندوز روی شبکه وای‌فای محلی (LAN).

## ساخت محلی در ویندوز
1. JDK 17 و Android SDK را نصب داشته باشید.
2. (اختیاری) مسیر keystore خارجی خود را در متغیرهای محیطی زیر قرار دهید:
   - `SNAPCAM_KEYSTORE_PATH`
   - `SNAPCAM_KEYSTORE_PASSWORD`
   - `SNAPCAM_KEY_ALIAS`
   - `SNAPCAM_KEY_PASSWORD`
3. اسکریپت `windows-build\build-and-sign.bat` را اجرا کنید. خروجی در پوشه `dist\` ساخته می‌شود.

## ساخت خودکار در GitHub Actions
با push کردن تگ با الگوی `android-v*` (مثل `android-v1.0.0`) یا اجرای دستی `workflow_dispatch`، فایل APK و `android-SHA256SUMS.txt` تولید و منتشر می‌شوند.

برای جزئیات فنی کامل، ممیزی ایستا و موارد تست‌نشده، فایل **`BUILD-NOTES.md`** را ببینید.
