# SnapCam Source Handoff

این سند چک‌لیست دقیق تحویل سورس از ایجنت برنامه‌نویس به Muse است.

## محل تحویل در Google Drive

سورس‌ها داخل پوشه مشترک Drive و دقیقاً با این ساختار قرار می‌گیرند:

```text
SnapCam/
├── win/
└── android/
```

- سورس ویندوز داخل `SnapCam/win`
- سورس اندروید داخل `SnapCam/android`
- اگر ZIP تحویل داده می‌شود، نام فایل شامل تاریخ و ساعت باشد؛ مثال: `snapcam-android-source-YYYYMMDD-HHMM.zip`
- همراه هر تحویل، فایل `BUILD-NOTES.md` در همان پوشه قرار گیرد.

## چک‌لیست سورس تمیز

- [ ] سورس کامل و قابل Build است و به فایل‌های روی کامپیوتر شخصی برنامه‌نویس وابسته نیست.
- [ ] پروژه اندروید Gradle Wrapper دارد و با دستور مستندشده ساخته می‌شود.
- [ ] پروژه ویندوز Solution/Project یا فایل Build مشخص دارد و روی `windows-latest` در GitHub Actions قابل ساخت است.
- [ ] نسخه‌ها دقیق نوشته شده‌اند: JDK، Gradle، Android Gradle Plugin، Kotlin، compileSdk، targetSdk، minSdk، .NET، Visual Studio/MSBuild/CMake و Windows SDK؛ هرکدام که مربوط است.
- [ ] دستور دقیق Build و دستور تست نوشته شده است.
- [ ] `versionName` و `versionCode` اندروید و نسخه برنامه ویندوز مشخص است.
- [ ] تغییرات این تحویل و محدودیت‌های شناخته‌شده نوشته شده‌اند.
- [ ] مراحل نصب، ثبت دوربین مجازی، حذف نصب و تست در برنامه‌های مقصد نوشته شده‌اند.

## چیزهایی که نباید تحویل داده شوند

- [ ] هیچ Secret، Token، رمز عبور یا فایل `.env` واقعی داخل سورس یا Drive نیست.
- [ ] هیچ keystore، فایل `.jks`، `.keystore`، `.pfx` یا رمز امضا داخل سورس یا پوشه مشترک نیست.
- [ ] خروجی Build داخل سورس نیست: `build/`، `.gradle/`، `bin/`، `obj/`، `dist/`، APK/AAB/EXE/DLL آماده، مگر اینکه جداگانه و صریحاً برای تست خواسته شده باشد.
- [ ] `local.properties` و مسیرهای شخصی سیستم برنامه‌نویس داخل سورس نیست.
- [ ] فایل‌های شخصی، کش IDE و داده کاربر داخل تحویل نیست.
- [ ] لایسنس کتابخانه‌ها و ابزارهای همراه، مخصوصاً FFmpeg یا ADB در صورت استفاده، مشخص و قابل بررسی است.

## قالب BUILD-NOTES.md

```md
# Build Notes

- Component: Android / Windows receiver / Windows virtual camera
- Version:
- Date:
- Toolchain versions:
- Exact build command:
- Exact test command:
- Required permissions/admin rights:
- Changes in this handoff:
- Known limitations:
- Manual test steps:
- Third-party components and licenses:
```

## بعد از تحویل، Muse انجام می‌دهد

1. بررسی ساختار و کامل‌بودن سورس و نبود Secret یا خروجی Build اضافی
2. انتقال سورس تأییدشده به ساختار مخزن عمومی SnapCam
3. ساخت و اصلاح GitHub Actions برای اندروید و ویندوز
4. Build، بررسی نسخه و هش SHA-256 خروجی‌ها
5. هماهنگی تست روی گوشی و ویندوز واقعی حمید
6. آماده‌سازی README، لندینگ، Release Notes و انتشار GitHub Release پس از تأیید نهایی

امضای نهایی اندروید و ویندوز فقط از مسیر امن و جداگانه انجام می‌شود؛ کلید و رمز از Drive مشترک عبور نمی‌کند.
