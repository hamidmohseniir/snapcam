package com.snapcam.app.data.model

import kotlinx.serialization.Serializable

enum class VideoResolution(val label: String, val width: Int, val height: Int, val defaultBitrateBps: Int) {
    HD_720P("720p", 1280, 720, 6_000_000),
    FULL_HD_1080P("1080p", 1920, 1080, 10_000_000);

    companion object {
        fun fromLabel(label: String): VideoResolution =
            entries.firstOrNull { it.label.equals(label, ignoreCase = true) } ?: HD_720P

        fun fromDimensions(width: Int, height: Int): VideoResolution =
            if (maxOf(width, height) >= 1900) FULL_HD_1080P else HD_720P
    }
}

enum class QualityPreset(val persianLabel: String, val bitrateMultiplier: Float) {
    BALANCED("متعادل", 1.0f),
    HIGH("کیفیت بالا", 1.35f),
    LOW_LATENCY("تأخیر کم", 0.75f);

    companion object {
        fun fromName(name: String): QualityPreset =
            entries.firstOrNull { it.name.equals(name, ignoreCase = true) } ?: BALANCED
    }
}

enum class CameraLens(val persianLabel: String) {
    BACK("عقب"),
    FRONT("جلو");

    fun toggled(): CameraLens = if (this == BACK) FRONT else BACK

    companion object {
        fun fromName(name: String): CameraLens =
            entries.firstOrNull { it.name.equals(name, ignoreCase = true) } ?: BACK
    }
}

enum class ConnectionMode(val id: String, val persianTitle: String) {
    WIFI("wifi", "وای‌فای محلی"),
    USB("usb", "کابل USB"),
    INTERNET("internet", "اینترنت راه دور")
}

@Serializable
data class LastConnectedTarget(
    val host: String,
    val port: Int,
    val token: String,
    val name: String,
    val mode: String = "wifi",
    val lastConnectedAtMs: Long
)

data class AppSettings(
    val onboardingCompleted: Boolean = false,
    val resolution: VideoResolution = VideoResolution.HD_720P,
    val fps: Int = 30,
    val bitrateBps: Int = 6_000_000,
    val qualityPreset: QualityPreset = QualityPreset.BALANCED,
    val defaultCamera: CameraLens = CameraLens.BACK,
    val keepScreenAwake: Boolean = true,
    val autoReconnect: Boolean = true,
    val dimBatterySaver: Boolean = false,
    val lastTarget: LastConnectedTarget? = null
) {
    val effectiveBitrateBps: Int
        get() = (bitrateBps * qualityPreset.bitrateMultiplier).toInt().coerceIn(1_500_000, 20_000_000)
}

sealed interface ConnectionState {
    data object Idle : ConnectionState
    data class Connecting(val host: String, val port: Int, val targetName: String) : ConnectionState
    data class Authenticating(val host: String, val port: Int, val targetName: String) : ConnectionState
    data class Connected(
        val host: String,
        val port: Int,
        val targetName: String,
        val authenticatedAtMs: Long
    ) : ConnectionState
    data class Reconnecting(
        val host: String,
        val port: Int,
        val targetName: String,
        val attempt: Int,
        val nextRetrySec: Int
    ) : ConnectionState
    data class Error(val messagePersian: String, val host: String? = null) : ConnectionState
}

data class StreamTelemetry(
    val resolutionLabel: String = "720p",
    val measuredFps: Double = 0.0,
    val measuredBitrateMbps: Double = 0.0,
    val elapsedSeconds: Long = 0L,
    val totalFramesSent: Long = 0L,
    val totalBytesSent: Long = 0L,
    val rttMs: Long? = null
)

data class UpdateInfo(
    val tagName: String,
    val versionName: String,
    val apkName: String,
    val apkDownloadUrl: String,
    val checksumUrl: String?,
    val releaseNotes: String
)

sealed interface UpdateUiState {
    data object Idle : UpdateUiState
    data object Checking : UpdateUiState
    data object UpToDate : UpdateUiState
    data class Available(val info: UpdateInfo) : UpdateUiState
    data class Downloading(val progressPercent: Int) : UpdateUiState
    data object Verifying : UpdateUiState
    data class ReadyToInstall(val versionName: String) : UpdateUiState
    data class Error(val messagePersian: String) : UpdateUiState
}
