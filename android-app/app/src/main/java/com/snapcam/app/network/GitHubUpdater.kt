package com.snapcam.app.network

import android.content.Context
import android.content.Intent
import android.net.Uri
import android.os.Build
import android.provider.Settings
import androidx.core.content.FileProvider
import com.snapcam.app.BuildConfig
import com.snapcam.app.data.model.UpdateInfo
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import org.json.JSONArray
import java.io.File
import java.net.HttpURLConnection
import java.net.URL
import java.security.MessageDigest

/**
 * In-app GitHub Release updater wired strictly to shared repo `hamidmohseniir/snapcam`.
 * Filters `/releases?per_page=20` for `android-v*` tags / `snapcam-android-v*.apk`
 * (never blindly hitting `/releases/latest` because Windows & Android share one repo).
 */
class GitHubUpdater(private val context: Context) {

    companion object {
        private const val RELEASES_API_URL =
            "https://api.github.com/repos/hamidmohseniir/snapcam/releases?per_page=20"
        private const val TAG_PREFIX = "android-v"
        private const val APK_PREFIX = "snapcam-android-v"
        private const val APK_SUFFIX = ".apk"
    }

    suspend fun checkForUpdates(): Result<UpdateInfo?> = withContext(Dispatchers.IO) {
        runCatching {
            val conn = (URL(RELEASES_API_URL).openConnection() as HttpURLConnection).apply {
                requestMethod = "GET"
                connectTimeout = 8_000
                readTimeout = 10_000
                setRequestProperty("Accept", "application/vnd.github+json")
                setRequestProperty("User-Agent", "SnapCam-Android/${BuildConfig.VERSION_NAME}")
            }

            try {
                val code = conn.responseCode
                if (code !in 200..299) {
                    throw IllegalStateException("پاسخ نامعتبر از GitHub (کد $code)")
                }
                val body = conn.inputStream.bufferedReader().use { it.readText() }
                val releases = JSONArray(body)

                for (i in 0 until releases.length()) {
                    val release = releases.getJSONObject(i)
                    if (release.optBoolean("draft", false)) continue

                    val tag = release.optString("tag_name", "")
                    if (!tag.startsWith(TAG_PREFIX, ignoreCase = true)) continue

                    val versionStr = tag.removePrefix(TAG_PREFIX).trim()
                    if (!isNewerVersion(versionStr, BuildConfig.VERSION_NAME)) continue

                    val assets = release.optJSONArray("assets") ?: continue
                    var apkName: String? = null
                    var apkUrl: String? = null
                    var checksumUrl: String? = null

                    for (j in 0 until assets.length()) {
                        val asset = assets.getJSONObject(j)
                        val name = asset.optString("name", "")
                        val downloadUrl = asset.optString("browser_download_url", "")
                        if (name.startsWith(APK_PREFIX, ignoreCase = true) &&
                            name.endsWith(APK_SUFFIX, ignoreCase = true)
                        ) {
                            apkName = name
                            apkUrl = downloadUrl
                        } else if (name.equals("android-SHA256SUMS.txt", ignoreCase = true)) {
                            checksumUrl = downloadUrl
                        } else if (checksumUrl == null && name.equals("SHA256SUMS.txt", ignoreCase = true)) {
                            checksumUrl = downloadUrl
                        }
                    }

                    if (apkName != null && apkUrl != null) {
                        return@runCatching UpdateInfo(
                            tagName = tag,
                            versionName = versionStr,
                            apkName = apkName,
                            apkDownloadUrl = apkUrl,
                            checksumUrl = checksumUrl,
                            releaseNotes = release.optString("body", "")
                        )
                    }
                }
                null
            } finally {
                conn.disconnect()
            }
        }
    }

    suspend fun downloadAndVerifyApk(
        info: UpdateInfo,
        onProgress: (Int) -> Unit
    ): Result<File> = withContext(Dispatchers.IO) {
        runCatching {
            val updatesDir = File(context.cacheDir, "updates").apply { mkdirs() }
            val targetApk = File(updatesDir, info.apkName)

            val conn = (URL(info.apkDownloadUrl).openConnection() as HttpURLConnection).apply {
                instanceFollowRedirects = true
                connectTimeout = 10_000
                readTimeout = 30_000
                setRequestProperty("User-Agent", "SnapCam-Android/${BuildConfig.VERSION_NAME}")
            }
            try {
                if (conn.responseCode !in 200..299) {
                    throw IllegalStateException("خطا در دانلود فایل آپدیت (کد ${conn.responseCode})")
                }
                val totalBytes = conn.contentLengthLong
                var downloaded = 0L
                val buffer = ByteArray(16 * 1024)
                conn.inputStream.use { input ->
                    targetApk.outputStream().use { output ->
                        while (true) {
                            val read = input.read(buffer)
                            if (read <= 0) break
                            output.write(buffer, 0, read)
                            downloaded += read
                            if (totalBytes > 0L) {
                                val percent = ((downloaded * 100L) / totalBytes).toInt().coerceIn(0, 100)
                                onProgress(percent)
                            }
                        }
                    }
                }
            } finally {
                conn.disconnect()
            }

            // SHA-256 verification against android-SHA256SUMS.txt or SHA256SUMS.txt
            val checksumUrl = info.checksumUrl
                ?: throw SecurityException("فایل بررسی سلامت (SHA256SUMS) در نسخه منتشرشده یافت نشد.")

            val expectedHash = fetchExpectedSha256(checksumUrl, info.apkName)
                ?: throw SecurityException("هش SHA-256 برای فایل ${info.apkName} پیدا نشد.")

            val actualHash = computeFileSha256(targetApk)
            if (!actualHash.equals(expectedHash, ignoreCase = true)) {
                targetApk.delete()
                throw SecurityException("بررسی امنیتی SHA-256 ناموفق بود. فایل دانلودشده حذف شد.")
            }

            targetApk
        }
    }

    fun launchInstaller(apkFile: File): Boolean {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O &&
            !context.packageManager.canRequestPackageInstalls()
        ) {
            val settingsIntent = Intent(
                Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES,
                Uri.parse("package:${context.packageName}")
            ).apply {
                addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
            }
            context.startActivity(settingsIntent)
            return false
        }

        val uri = FileProvider.getUriForFile(
            context,
            "${context.packageName}.fileprovider",
            apkFile
        )
        val installIntent = Intent(Intent.ACTION_VIEW).apply {
            setDataAndType(uri, "application/vnd.android.package-archive")
            addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
            addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
        }
        context.startActivity(installIntent)
        return true
    }

    private fun fetchExpectedSha256(checksumUrl: String, targetFileName: String): String? {
        val conn = (URL(checksumUrl).openConnection() as HttpURLConnection).apply {
            instanceFollowRedirects = true
            connectTimeout = 8_000
            readTimeout = 10_000
            setRequestProperty("User-Agent", "SnapCam-Android/${BuildConfig.VERSION_NAME}")
        }
        return try {
            if (conn.responseCode !in 200..299) return null
            val text = conn.inputStream.bufferedReader().use { it.readText() }
            text.lineSequence()
                .map { it.trim() }
                .filter { it.isNotEmpty() && !it.startsWith("#") }
                .firstNotNullOfOrNull { line ->
                    val parts = line.split(Regex("\\s+"), limit = 2)
                    if (parts.size == 2) {
                        val hash = parts[0].trim()
                        val file = parts[1].trim().removePrefix("*").substringAfterLast('/')
                        if (file.equals(targetFileName, ignoreCase = true) && hash.length == 64) {
                            hash
                        } else {
                            null
                        }
                    } else {
                        null
                    }
                }
        } finally {
            conn.disconnect()
        }
    }

    private fun computeFileSha256(file: File): String {
        val digest = MessageDigest.getInstance("SHA-256")
        val buffer = ByteArray(16 * 1024)
        file.inputStream().use { input ->
            while (true) {
                val read = input.read(buffer)
                if (read <= 0) break
                digest.update(buffer, 0, read)
            }
        }
        return digest.digest().joinToString("") { "%02x".format(it) }
    }

    private fun isNewerVersion(remote: String, current: String): Boolean {
        val rParts = remote.split(".").mapNotNull { it.toIntOrNull() }
        val cParts = current.split(".").mapNotNull { it.toIntOrNull() }
        val maxLen = maxOf(rParts.size, cParts.size)
        for (i in 0 until maxLen) {
            val r = rParts.getOrElse(i) { 0 }
            val c = cParts.getOrElse(i) { 0 }
            if (r > c) return true
            if (r < c) return false
        }
        return false
    }
}
