package com.snapcam.app.network

import com.snapcam.app.data.model.QrPairingPayload
import kotlinx.serialization.json.Json

sealed interface QrParseResult {
    data class Success(val payload: QrPairingPayload) : QrParseResult
    data class Failure(val messagePersian: String) : QrParseResult
}

object QrPayloadParser {
    private val json = Json {
        ignoreUnknownKeys = true
        isLenient = false
    }

    private val hostRegex = Regex(
        pattern = "^((25[0-5]|2[0-4]\\d|1\\d\\d|[1-9]?\\d)(\\.(25[0-5]|2[0-4]\\d|1\\d\\d|[1-9]?\\d)){3}|[a-zA-Z0-9]([a-zA-Z0-9-]{0,61}[a-zA-Z0-9])?(\\.[a-zA-Z0-9]([a-zA-Z0-9-]{0,61}[a-zA-Z0-9])?)*)$"
    )

    fun parse(rawQrText: String): QrParseResult {
        val trimmed = rawQrText.trim()
        if (trimmed.isEmpty()) {
            return QrParseResult.Failure("کد QR خالی است. دوباره اسکن کنید.")
        }

        val parsed = runCatching {
            json.decodeFromString<QrPairingPayload>(trimmed)
        }.getOrElse {
            return QrParseResult.Failure("این کد QR متعلق به SnapCam نیست یا قالب آن نامعتبر است.")
        }

        if (parsed.v != 1) {
            return QrParseResult.Failure("نسخه کد QR (v=${parsed.v}) با این نسخه برنامه سازگار نیست.")
        }

        return when (parsed.mode.lowercase()) {
            "wifi" -> validateWifiFields(parsed)
            "usb" -> QrParseResult.Failure("اتصال با کابل USB به‌زودی فعال می‌شود. فعلاً از وای‌فای محلی استفاده کنید.")
            "internet" -> QrParseResult.Failure("اتصال از طریق اینترنت به‌زودی فعال می‌شود. فعلاً از وای‌فای محلی استفاده کنید.")
            else -> QrParseResult.Failure("حالت اتصال «${parsed.mode}» در این نسخه پشتیبانی نمی‌شود.")
        }
    }

    fun validateManual(host: String, portText: String, token: String, name: String): QrParseResult {
        val cleanHost = host.trim()
        val cleanToken = token.trim()
        val cleanName = name.trim().ifEmpty { "Windows PC" }
        val port = portText.trim().toIntOrNull()
            ?: return QrParseResult.Failure("شماره پورت باید یک عدد معتبر بین ۱ تا ۶۵۵۳۵ باشد.")

        return validateWifiFields(
            QrPairingPayload(
                v = 1,
                mode = "wifi",
                host = cleanHost,
                port = port,
                token = cleanToken,
                name = cleanName
            )
        )
    }

    private fun validateWifiFields(payload: QrPairingPayload): QrParseResult {
        if (payload.host.isBlank() || !hostRegex.matches(payload.host.trim())) {
            return QrParseResult.Failure("آدرس IP یا نام میزبان در کد QR نامعتبر است.")
        }
        if (payload.port !in 1..65535) {
            return QrParseResult.Failure("شماره پورت نامعتبر است (${payload.port}).")
        }
        if (payload.token.isBlank() || payload.token.length < 4) {
            return QrParseResult.Failure("توکن امنیتی اتصال نامعتبر یا منقضی شده است.")
        }
        return QrParseResult.Success(
            payload.copy(
                mode = "wifi",
                host = payload.host.trim(),
                token = payload.token.trim(),
                name = payload.name.trim().ifEmpty { "Windows PC" }
            )
        )
    }
}
