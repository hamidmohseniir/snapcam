# یادداشت‌های ساخت و ممیزی فنی — `snapcam-android-v1.0.0`

## ۱. مشخصات و نسخه‌های دقیق پروژه
- **نام برنامه:** `SnapCam`
- **applicationId:** `com.snapcam.app`
- **versionName:** `1.0.0`
- **versionCode:** `10000`
- **compileSdk:** `35`
- **targetSdk:** `35`
- **minSdk:** `26` (Android 8.0 Oreo)
- **JDK:** `17` (Temurin / Android Studio JBR)
- **Gradle:** `8.9`
- **Android Gradle Plugin (AGP):** `8.7.2`
- **Kotlin:** `2.0.21` (Compose Compiler & Serialization plugin)
- **Jetpack Compose BOM:** `2024.10.01`
- **Navigation Compose:** `2.8.4`
- **Lifecycle:** `2.8.7`
- **Activity Compose:** `1.9.3`
- **DataStore Preferences:** `1.1.1`
- **CameraX (فقط برای اسکنر QR آفلاین):** `1.4.0`
- **ZXing `core` (اسکنر QR آفلاین بدون Play Services):** `3.5.3`
- **Kotlinx Coroutines:** `1.9.0`
- **Kotlinx Serialization JSON:** `1.7.3`
- **فونت:** `Vazirmatn` از طریق `androidx.compose.ui:ui-text-google-fonts:1.7.5` با fallback امن سیستم (امکان جایگزینی با فایل‌های آفلاین `.ttf` داخل `app/src/main/res/font/` در صورت نیاز وجود دارد).
- **R8 / Minify:** خاموش (`isMinifyEnabled = false`, `isShrinkResources = false`) برای فاز تست اولیه `v1.0.0`.

## ۲. دستورات دقیق ساخت
### ساخت محلی روی ویندوز
اسکریپت `windows-build\build-and-sign.bat` (pure ASCII، بدون BOM و با پایان خط CRLF) بدون `--offline` اجرا می‌شود:
```bat
windows-build\build-and-sign.bat
```
برای امضای نسخه Release، فایل keystore خارجی خود را خارج از سورس قرار دهید و متغیرهای محیطی زیر را تعریف کنید:
- `SNAPCAM_KEYSTORE_PATH`
- `SNAPCAM_KEYSTORE_PASSWORD`
- `SNAPCAM_KEY_ALIAS`
- `SNAPCAM_KEY_PASSWORD`

خروجی نهایی در پوشه `dist\snapcam-android-v1.0.0.apk` به همراه فایل هش `dist\android-SHA256SUMS.txt` تولید می‌شود.

### ساخت خودکار در GitHub Actions
گردش‌کار `.github/workflows/build-android.yml` با push شدن تگ `android-v*` (یا اجرای دستی `workflow_dispatch`) فعال می‌شود و با دستور زیر APK و `android-SHA256SUMS.txt` را تولید و منتشر می‌کند:
```bash
gradle --no-daemon assembleRelease
```

## ۳. خلاصه معماری و انطباق با `android.zip`
تمام ۵ صفحه استخراج‌شده از `android.zip` با جهت **RTL فارسی**، تم **Emerald Light Mode ONLY** (`#F6FAF8`, `#FFFFFF`, `#ECFDF5`, `#059669`, `#047857`, `#D1FAE5`, `#E2E8F0`, `#0F172A`, `#475569`, `#64748B`, `#10B981`, `#D97706`, `#E11D48` — صفر سطح تیره) و آیکون‌های برداری **Iconsax Outline** (`IconsaxOutline.kt`) پیاده‌سازی شده‌اند:
1. **`OnboardingScreen.kt`** — خوش‌آمدگویی، تصویرسازی گوشی به لپ‌تاپ، مجوز واقعی `CAMERA` (با دکمه باز کردن تنظیمات برنامه در صورت مسدود شدن دائمی)، گزینه `Wi-Fi` و مجوز `POST_NOTIFICATIONS` در Android 13+.
2. **`HomeScreen.kt`** — انتخاب روش اتصال: **وای‌فای محلی (LAN)** فعال و پیشنهادی؛ **کابل USB** و **اینترنت راه دور** صادقانه با برچسب **«به‌زودی»**. کارت «آخرین اتصال» فقط پس از یک اتصال واقعی ذخیره شده در DataStore نمایش داده می‌شود (بدون هیچ نام ساختگی مثل `DESKTOP-ALI`).
3. **`QrScannerScreen.kt`** — اسکنر واقعی QR مبتنی بر **CameraX + ZXing `core`** (کاملاً آفلاین)، قاب زمردی با خط اسکن متحرک، دکمه چراغ‌قوه و شیت ورود دستی IP/Port/Token.
4. **`LiveStreamScreen.kt`** — پیش‌نمایش تمام‌صفحه **Camera2 `TextureView`** متصل هم‌زمان به سطح ورودی **MediaCodec H.264**، نوار شناور HUD روشن با تله‌متری واقعی (رزولوشن، FPS واقعی، بیت‌ریت واقعی Mbps، زمان اتصال و RTT)، و داک پایین ۵ دکمه‌ای (تعویض دوربین، فلاش، چرخش `0/90/180/270`، توقف/ادامه و قطع) به‌علاوه دکمه آینه.
5. **`SettingsScreen.kt`** — تنظیمات دائمی در **DataStore** (رزولوشن `720p`/`1080p`، نرخ فریم `30`/`60`، دوربین پیش‌فرض، بیت‌ریت `4/6/10 Mbps`، حالت کدگذاری، روشن ماندن صفحه، اتصال مجدد خودکار، حالت کم‌نور ذخیره باتری)، راهنمای USB و دیالوگ آپدیت درون‌برنامه‌ای از `hamidmohseniir/snapcam`.

## ۴. قراردادهای قفل‌شده ویدئو و شبکه
- **کدک ویدئو:** فقط سخت‌افزاری `video/avc` (`MediaCodec`)، پیش‌فرض `1280×720`، `30fps`، `6_000_000 bps` (`6 Mbps`)، `KEY_I_FRAME_INTERVAL = 2`، `KEY_PRIORITY = 0`، `KEY_LOW_LATENCY = 1` (API 30+) و `KEY_MAX_B_FRAMES = 0` (API 29+).
- **فریم‌بندی Annex-B:** start code چهاربایتی `0x00 0x00 0x00 0x01` با مرز دقیق یک access unit در هر پکت `0x02`. استخراج و کش SPS/PPS از `csd-0`/`csd-1` یا `BUFFER_FLAG_CODEC_CONFIG` و تزریق در ابتدای استریم و پیش از هر فریم IDR.
- **قاب‌بندی TCP:** `[1 byte type][4 bytes Big-Endian length][payload]` (`0x01` کنترل JSON UTF-8، `0x02` فریم H.264 Annex-B).
- **احراز هویت:** اولین پکت ارسالی `hello` همراه `token` و متادیتای کامل دستگاه است. تا دریافت پاسخ موفق `auth` از ویندوز، **صفر پکت `0x02`** ارسال می‌شود.
- **فرمان‌های کنترلی ویندوز:** `switch_camera`، `set_torch`، `set_rotation`، `set_mirror`، `set_resolution`، `pause`، `resume`، `ping`/`pong` و `disconnect`.
- **سرویس پس‌زمینه:** `StreamingForegroundService` از نوع `camera` با `PARTIAL_WAKE_LOCK` و `WIFI_MODE_FULL_LOW_LATENCY` (API 29+) فقط هنگام پخش فعال و آزادسازی کامل هنگام توقف.
- **آپدیت درون‌برنامه‌ای:** بررسی `https://api.github.com/repos/hamidmohseniir/snapcam/releases?per_page=20` با فیلتر تگ `android-v*` و فایل `snapcam-android-v*.apk`، راستی‌آزمایی `SHA-256` با `android-SHA256SUMS.txt` / `SHA256SUMS.txt` و باز کردن نصب‌کننده با `FileProvider`.

## ۵. نتایج ممیزی ایستا (Static Audit) در این محیط
ممیزی کامل خودکار روی **۵۷ فایل** پروژه انجام شد:
- **29 فایل `.kt` / `.kts`:** تعادل کامل پرانتز، کروشه، آکولاد، رشته‌ها و کامنت‌ها (بدون خطا).
- **10 فایل `.xml`:** تمام فایل‌های XML معتبر و well-formed (`ElementTree`).
- **1 فایل `.yml`:** ساختار `build-android.yml` معتبر (`yaml.safe_load`).
- **`windows-build/build-and-sign.bat`:** تأیید byte-level خالص ASCII، بدون UTF-8 BOM و فقط CRLF (`\r\n`).
- **بررسی آیکون‌ها:** صفر استفاده از `Icons.Default.*`، `Icons.Outlined.*`، `Icons.Filled.*`، `Icons.Rounded.*` یا `material-icons` در کد؛ فقط `IconsaxOutline`.
- **بررسی تم و داده جعلی:** صفر `darkColorScheme` و صفر نام ساختگی (`DESKTOP-ALI`) در کد.
- **بررسی امنیتی:** صفر فایل keystore (`.jks`/`.keystore`)، توکن سخت‌کدشده، فایل `build/` یا `.gradle/` داخل پروژه.

## ۶. موارد تست‌نشده / انجام‌نشده در این محیط (صادقانه)
به دلیل عدم دسترسی به ابزارکامپایل Gradle/Android SDK اینترنتی، ویندوز و گوشی اندروید فیزیکی در این sandbox، موارد زیر **در اینجا انجام و تست نشده‌اند** و باید توسط کاربر یا ایجنت بررسی‌کننده روی ویندوز و گوشی واقعی اجرا شوند:
- کامپایل واقعی Gradle و تولید فایل `.apk` امضاشده (به‌وسیله `windows-build\build-and-sign.bat` یا GitHub Actions).
- نصب و اجرای واقعی اپلیکیشن روی گوشی اندرویدی فیزیکی و بررسی بصری رندر فونت Vazirmatn.
- اسکن زنده کد QR و تکمیل Handshake احراز هویت `hello` / `auth` با گیرنده ویندوزی SnapCam.
- تست پایداری ۵ دقیقه‌ای استریم `720p @ 30fps / 6Mbps` روی وای‌فای محلی واقعی.
- اندازه‌گیری واقعی FPS، بیت‌ریت (Mbps)، پینگ (RTT)، مصرف حافظه/باتری و دمای دستگاه.
- گرفتن اسکرین‌شات‌های واقعی از دستگاه فیزیکی.
