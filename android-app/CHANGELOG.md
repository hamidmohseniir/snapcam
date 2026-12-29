# تاریخچه تغییرات (CHANGELOG) — SnapCam Android

## [1.0.0] — انتشار اولیه

### اضافه‌شده
- پیاده‌سازی کامل ۵ صفحه مطابق خروجی‌های `android.zip` با تم **Emerald Light Mode** (کاملاً روشن، RTL فارسی، فونت **Vazirmatn** و آیکون‌های **Iconsax Outline**).
- کدگذاری سخت‌افزاری **H.264 (`video/avc`)** از طریق `MediaCodec` با پیش‌فرض `1280×720`، `30fps`، `6 Mbps`، `KEY_I_FRAME_INTERVAL = 2`، تأخیر پایین (`KEY_LOW_LATENCY = 1` روی API 30+ و `KEY_PRIORITY = 0`) و بدون فریم B (`KEY_MAX_B_FRAMES = 0`).
- فریم‌بندی **Annex-B** با start code چهاربایتی `0x00 0x00 0x00 0x01` و تزریق SPS/PPS در ابتدای استریم و قبل از هر IDR keyframe.
- پروتکل TCP با هدر `[1 byte type][4 bytes Big-Endian length][payload]`، گیت احراز هویت `hello` قبل از ارسال هر فریم ویدئویی `0x02`، پشتیبانی از `ping`/`pong` و اتصال مجدد خودکار با Backoff نمایی.
- پشتیبانی از اسکنر **QR آفلاین** (CameraX + ZXing `core`) و ورود دستی IP/Port/Token.
- سرویس پس‌زمینه **`ForegroundService`** (`camera`) با `WakeLock` و `WifiLock` کم‌تأخیر و دکمه قطع سریع در اعلان.
- کنترل‌های واقعی پخش زنده: توقف/ادامه، تعویض دوربین جلو/عقب، فلاش (غیرفعال هوشمند در نبود فلاش)، چرخش `0/90/180/270`، آینه و قطع اتصال.
- ذخیره‌سازی دائمی تنظیمات با **Jetpack DataStore Preferences**.
- نمایشگر تله‌متری واقعی شامل رزولوشن، FPS واقعی، بیت‌ریت واقعی (Mbps)، زمان اتصال و پینگ (RTT).
- سیستم بررسی و دانلود آپدیت درون‌برنامه‌ای از مخزن **`hamidmohseniir/snapcam`** با فیلتر `android-v*` و راستی‌آزمایی **SHA-256**.
- اسکریپت ساخت و امضای محلی ویندوز (`windows-build/build-and-sign.bat`) و گردش‌کار GitHub Actions (`.github/workflows/build-android.yml`).
