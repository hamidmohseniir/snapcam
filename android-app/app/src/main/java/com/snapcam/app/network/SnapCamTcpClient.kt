package com.snapcam.app.network

import android.os.Build
import android.util.Log
import com.snapcam.app.BuildConfig
import com.snapcam.app.data.model.AppSettings
import com.snapcam.app.data.model.ConnectionState
import com.snapcam.app.data.model.ControlEnvelope
import com.snapcam.app.data.model.QrPairingPayload
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import kotlinx.serialization.encodeToString
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.booleanOrNull
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.intOrNull
import kotlinx.serialization.json.jsonPrimitive
import kotlinx.serialization.json.longOrNull
import kotlinx.serialization.json.put
import java.io.BufferedInputStream
import java.io.BufferedOutputStream
import java.io.DataInputStream
import java.io.DataOutputStream
import java.io.EOFException
import java.io.IOException
import java.net.ConnectException
import java.net.InetSocketAddress
import java.net.NoRouteToHostException
import java.net.Socket
import java.net.SocketTimeoutException
import java.net.UnknownHostException
import java.util.UUID
import java.util.concurrent.atomic.AtomicBoolean

sealed interface RemoteControlCommand {
    data object SwitchCamera : RemoteControlCommand
    data class SetTorch(val enabled: Boolean) : RemoteControlCommand
    data class SetRotation(val degrees: Int) : RemoteControlCommand
    data class SetMirror(val mirrored: Boolean) : RemoteControlCommand
    data class SetResolution(val width: Int, val height: Int, val fps: Int?) : RemoteControlCommand
    data object Pause : RemoteControlCommand
    data object Resume : RemoteControlCommand
    data object RequestKeyframe : RemoteControlCommand
    data class RemoteDisconnect(val reason: String?) : RemoteControlCommand
}

class SnapCamTcpClient(
    private val onRemoteCommand: (RemoteControlCommand) -> Unit,
    private val onAuthenticated: (QrPairingPayload, isReconnect: Boolean) -> Unit,
    private val onVideoBytesSent: (bytes: Int) -> Unit,
    private val onRttUpdated: (rttMs: Long) -> Unit
) {
    private val json = Json { ignoreUnknownKeys = true }
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)

    private val writeLock = Any()
    private val userCancelled = AtomicBoolean(false)

    @Volatile
    private var isAuthenticated = false

    @Volatile
    private var socket: Socket? = null

    @Volatile
    private var outputStream: DataOutputStream? = null

    @Volatile
    private var inputStream: DataInputStream? = null

    @Volatile
    private var lastTarget: QrPairingPayload? = null

    @Volatile
    private var currentSettings: AppSettings = AppSettings()

    private var connectionJob: Job? = null
    private var keepAliveJob: Job? = null

    @Volatile
    private var lastPingSentMs: Long = 0L

    @Volatile
    private var lastPacketReceivedMs: Long = 0L

    // Incremented on every connect/disconnect so a stale loop blocked in
    // socket IO can never resurrect a session the user already ended.
    @Volatile
    private var sessionGeneration: Int = 0

    @Volatile
    private var videoPacketsSent = 0L

    private val _connectionState = MutableStateFlow<ConnectionState>(ConnectionState.Idle)
    val connectionState: StateFlow<ConnectionState> = _connectionState.asStateFlow()

    fun isReadyForVideoFrames(): Boolean = isAuthenticated && outputStream != null && !userCancelled.get()

    fun connect(target: QrPairingPayload, settings: AppSettings) {
        val generation = ++sessionGeneration
        userCancelled.set(false)
        lastTarget = target
        currentSettings = settings
        closeSocketQuietly() // unblock any previous session's read loop
        connectionJob?.cancel()
        connectionJob = scope.launch {
            runConnectLoop(target, isReconnectAttempt = false, generation = generation)
        }
    }

    fun updateSettingsSnapshot(settings: AppSettings) {
        currentSettings = settings
    }

    private suspend fun runConnectLoop(target: QrPairingPayload, isReconnectAttempt: Boolean, generation: Int) {
        var attempt = 0
        var isReconnect = isReconnectAttempt

        while (!userCancelled.get() && scope.isActive && generation == sessionGeneration) {
            if (isReconnect) {
                attempt += 1
                val delaySec = minOf(15, (1 shl (attempt - 1).coerceAtMost(4)))
                _connectionState.value = ConnectionState.Reconnecting(
                    host = target.host,
                    port = target.port,
                    targetName = target.name,
                    attempt = attempt,
                    nextRetrySec = delaySec
                )
                delay(delaySec * 1000L)
                if (userCancelled.get()) break
            } else {
                _connectionState.value = ConnectionState.Connecting(
                    host = target.host,
                    port = target.port,
                    targetName = target.name
                )
            }

            try {
                openSocketAndAuthenticate(target, isReconnect)
                attempt = 0
                isReconnect = true
                // Start ping/pong keepalive while reading commands
                startKeepAliveLoop()
                readIncomingPacketsLoop()
                // If loop exits normally without user cancel, treat as unexpected drop
                if (!userCancelled.get() && generation == sessionGeneration) {
                    closeSocketQuietly()
                    if (!currentSettings.autoReconnect) {
                        _connectionState.value = ConnectionState.Error(
                            messagePersian = "ارتباط با برنامه ویندوز قطع شد. دوباره متصل شوید.",
                            host = target.host
                        )
                        break
                    }
                }
            } catch (e: AuthRejectedException) {
                closeSocketQuietly()
                _connectionState.value = ConnectionState.Error(
                    messagePersian = e.message ?: "توکن اتصال توسط ویندوز رد شد. کد QR جدید اسکن کنید.",
                    host = target.host
                )
                break
            } catch (e: Exception) {
                closeSocketQuietly()
                if (userCancelled.get() || generation != sessionGeneration) break
                if (!currentSettings.autoReconnect) {
                    _connectionState.value = ConnectionState.Error(
                        messagePersian = mapNetworkErrorToPersian(e),
                        host = target.host
                    )
                    break
                }
                if (!isReconnect) {
                    // First attempt failed and auto-reconnect is off? No, it's on: show error once then retry
                    _connectionState.value = ConnectionState.Error(
                        messagePersian = mapNetworkErrorToPersian(e),
                        host = target.host
                    )
                    delay(1200L)
                }
                isReconnect = true
            }
        }
    }

    private fun openSocketAndAuthenticate(target: QrPairingPayload, isReconnect: Boolean) {
        isAuthenticated = false
        val newSocket = Socket()
        newSocket.tcpNoDelay = true
        newSocket.keepAlive = true
        newSocket.soTimeout = 10_000
        newSocket.connect(InetSocketAddress(target.host, target.port), 6_000)

        val out = DataOutputStream(BufferedOutputStream(newSocket.getOutputStream(), 64 * 1024))
        val inp = DataInputStream(BufferedInputStream(newSocket.getInputStream(), 16 * 1024))

        socket = newSocket
        outputStream = out
        inputStream = inp

        _connectionState.value = ConnectionState.Authenticating(
            host = target.host,
            port = target.port,
            targetName = target.name
        )

        // MUST send hello control JSON FIRST before ANY 0x02 video frame
        val res = currentSettings.resolution
        val helloPayload = buildJsonObject {
            put("deviceName", "${Build.MANUFACTURER} ${Build.MODEL}".trim())
            put("model", Build.MODEL ?: "Android")
            put("androidVersion", Build.VERSION.RELEASE ?: Build.VERSION.SDK_INT.toString())
            put("appVersion", BuildConfig.VERSION_NAME)
            put("resolution", res.label)
            put("width", res.width)
            put("height", res.height)
            put("fps", currentSettings.fps)
            put("codec", "h264")
            put("reconnect", isReconnect)
        }
        sendControlEnvelopeSync(
            type = "hello",
            token = target.token,
            payload = helloPayload
        )

        // Wait strictly for auth response from Windows receiver
        val responsePacket = PacketFraming.readPacket(inp)
        if (responsePacket.type != PacketFraming.TYPE_CONTROL) {
            throw AuthRejectedException("پاسخ اولیه از سرور ویندوز نامعتبر است.")
        }
        val envelope = json.decodeFromString<ControlEnvelope>(
            responsePacket.payload.toString(Charsets.UTF_8)
        )
        val ok = isAuthSuccess(envelope)
        if (!ok) {
            val serverReason = envelope.payload?.get("reason")?.jsonPrimitive?.content
                ?: envelope.payload?.get("message")?.jsonPrimitive?.content
            val msg = if (!serverReason.isNullOrBlank()) {
                "توکن اتصال رد شد: $serverReason"
            } else {
                "توکن اتصال نامعتبر است یا منقضی شده. لطفاً کد QR جدید روی ویندوز را اسکن کنید."
            }
            throw AuthRejectedException(msg)
        }

        // Short read timeout so the heartbeat check runs regularly:
        // Windows pings every 4s; 12s of silence means it is gone.
        newSocket.soTimeout = 5_000
        lastPacketReceivedMs = System.currentTimeMillis()
        isAuthenticated = true
        videoPacketsSent = 0L
        Log.i("SnapCamTcp", "Authenticated to ${target.host}:${target.port}; ready for H.264 frames")
        _connectionState.value = ConnectionState.Connected(
            host = target.host,
            port = target.port,
            targetName = target.name,
            authenticatedAtMs = System.currentTimeMillis()
        )
        onAuthenticated(target, isReconnect)
    }

    private fun isAuthSuccess(envelope: ControlEnvelope): Boolean {
        val type = envelope.type.lowercase()
        if (type == "auth_error" || type == "error" || type == "reject") return false
        if (type != "auth" && type != "auth_ok" && type != "hello_ack") return false
        val p = envelope.payload ?: return true // Windows sends bare {type:"auth"} with no payload
        val okFlag = p["ok"]?.jsonPrimitive?.booleanOrNull
            ?: p["success"]?.jsonPrimitive?.booleanOrNull
            ?: p["accepted"]?.jsonPrimitive?.booleanOrNull
        if (okFlag != null) return okFlag
        val status = p["status"]?.jsonPrimitive?.content?.lowercase()
        return status == null || status == "ok" || status == "accepted" || status == "success"
    }

    private fun readIncomingPacketsLoop() {
        while (!userCancelled.get() && isAuthenticated) {
            val inp = inputStream ?: break
            val packet = try {
                PacketFraming.readPacket(inp)
            } catch (_: SocketTimeoutException) {
                if (System.currentTimeMillis() - lastPacketReceivedMs > HEARTBEAT_TIMEOUT_MS) {
                    Log.w("SnapCamTcp", "Heartbeat timeout: no packet from Windows for ${HEARTBEAT_TIMEOUT_MS}ms")
                    break
                }
                continue
            } catch (_: EOFException) {
                break
            }
            lastPacketReceivedMs = System.currentTimeMillis()

            if (packet.type == PacketFraming.TYPE_CONTROL) {
                val text = packet.payload.toString(Charsets.UTF_8)
                val envelope = runCatching {
                    json.decodeFromString<ControlEnvelope>(text)
                }.getOrNull() ?: continue
                handleIncomingControl(envelope)
            }
        }
    }

    private fun handleIncomingControl(envelope: ControlEnvelope) {
        val payload = envelope.payload
        when (envelope.type.lowercase()) {
            "ping" -> {
                val pongPayload = buildJsonObject {
                    put("echoTimestampMs", envelope.timestampMs)
                }
                sendControlAsync("pong", pongPayload)
            }
            "pong" -> {
                val echoMs = payload?.get("echoTimestampMs")?.jsonPrimitive?.longOrNull ?: lastPingSentMs
                if (echoMs > 0L) {
                    val rtt = (System.currentTimeMillis() - echoMs).coerceAtLeast(0L)
                    onRttUpdated(rtt)
                }
            }
            "switch_camera" -> onRemoteCommand(RemoteControlCommand.SwitchCamera)
            "set_torch" -> {
                val enabled = payload?.get("enabled")?.jsonPrimitive?.booleanOrNull ?: false
                onRemoteCommand(RemoteControlCommand.SetTorch(enabled))
            }
            "set_rotation" -> {
                val deg = payload?.get("degrees")?.jsonPrimitive?.intOrNull
                    ?: payload?.get("rotation")?.jsonPrimitive?.intOrNull
                    ?: 0
                onRemoteCommand(RemoteControlCommand.SetRotation(((deg % 360) + 360) % 360))
            }
            "set_mirror" -> {
                val mirrored = payload?.get("mirrored")?.jsonPrimitive?.booleanOrNull
                    ?: payload?.get("enabled")?.jsonPrimitive?.booleanOrNull
                    ?: false
                onRemoteCommand(RemoteControlCommand.SetMirror(mirrored))
            }
            "set_resolution" -> {
                val width = payload?.get("width")?.jsonPrimitive?.intOrNull ?: return
                val height = payload["height"]?.jsonPrimitive?.intOrNull ?: return
                val fps = payload["fps"]?.jsonPrimitive?.intOrNull
                onRemoteCommand(RemoteControlCommand.SetResolution(width, height, fps))
            }
            "pause" -> onRemoteCommand(RemoteControlCommand.Pause)
            "resume" -> onRemoteCommand(RemoteControlCommand.Resume)
            "request_keyframe" -> onRemoteCommand(RemoteControlCommand.RequestKeyframe)
            "disconnect" -> {
                // Windows ended the session: do NOT auto-reconnect.
                val reason = payload?.get("reason")?.jsonPrimitive?.content
                sessionGeneration++
                userCancelled.set(true)
                closeSocketQuietly()
                _connectionState.value = ConnectionState.Idle
                onRemoteCommand(RemoteControlCommand.RemoteDisconnect(reason))
            }
        }
    }

    private fun startKeepAliveLoop() {
        keepAliveJob?.cancel()
        keepAliveJob = scope.launch {
            while (!userCancelled.get() && isAuthenticated && isActive) {
                delay(4_000L)
                if (!isAuthenticated || userCancelled.get()) break
                val now = System.currentTimeMillis()
                lastPingSentMs = now
                sendControlAsync("ping", buildJsonObject { put("ts", now) })
            }
        }
    }

    fun sendStatusEvent(type: String, payload: JsonObject) {
        if (!isAuthenticated) return
        sendControlAsync(type, payload)
    }

    fun sendVideoFrame(annexBFrame: ByteArray): Boolean {
        // Strict contract gate: ZERO 0x02 packets before auth success!
        if (!isAuthenticated || userCancelled.get() || annexBFrame.isEmpty()) {
            return false
        }
        val out = outputStream ?: return false
        return try {
            synchronized(writeLock) {
                if (!isAuthenticated || userCancelled.get()) return false
                PacketFraming.writePacket(out, PacketFraming.TYPE_VIDEO, annexBFrame)
            }
            videoPacketsSent++
            if (videoPacketsSent == 1L || videoPacketsSent == 30L) {
                Log.i("SnapCamTcp", "Video packet #$videoPacketsSent sent bytes=${annexBFrame.size}")
            }
            onVideoBytesSent(annexBFrame.size)
            true
        } catch (e: IOException) {
            Log.e("SnapCamTcp", "Video packet send failed bytes=${annexBFrame.size}", e)
            closeSocketQuietly()
            false
        }
    }

    private fun sendControlAsync(type: String, payload: JsonObject?) {
        scope.launch {
            runCatching {
                sendControlEnvelopeSync(type = type, token = null, payload = payload)
            }
        }
    }

    private fun sendControlEnvelopeSync(type: String, token: String?, payload: JsonObject?) {
        val out = outputStream ?: throw IOException("Output stream is closed")
        val envelope = ControlEnvelope(
            type = type,
            requestId = UUID.randomUUID().toString(),
            token = token ?: lastTarget?.token,
            timestampMs = System.currentTimeMillis(),
            payload = payload
        )
        val bytes = json.encodeToString(envelope).toByteArray(Charsets.UTF_8)
        synchronized(writeLock) {
            PacketFraming.writePacket(out, PacketFraming.TYPE_CONTROL, bytes)
        }
    }

    fun disconnect(sendCleanNotice: Boolean = true) {
        sessionGeneration++
        userCancelled.set(true)
        keepAliveJob?.cancel()
        val wasAuthenticated = isAuthenticated
        scope.launch {
            // Send the token-bearing disconnect BEFORE closing so Windows
            // clears its connected/preview state immediately.
            if (sendCleanNotice && wasAuthenticated) {
                runCatching {
                    sendControlEnvelopeSync(
                        type = "disconnect",
                        token = null,
                        payload = buildJsonObject { put("reason", JsonPrimitive("user_disconnect")) }
                    )
                }
            }
            // Close the socket BEFORE joining the connection job: that job
            // is blocked in a socket read that coroutine cancellation
            // cannot interrupt, so cancelAndJoin() here deadlocked and
            // Windows stayed "connected" forever.
            closeSocketQuietly()
            connectionJob?.cancel()
            withContext(Dispatchers.Main) {
                _connectionState.value = ConnectionState.Idle
            }
        }
    }

    fun clearError() {
        if (_connectionState.value is ConnectionState.Error) {
            _connectionState.value = ConnectionState.Idle
        }
    }

    private fun closeSocketQuietly() {
        isAuthenticated = false
        keepAliveJob?.cancel()
        runCatching { outputStream?.close() }
        runCatching { inputStream?.close() }
        runCatching { socket?.close() }
        outputStream = null
        inputStream = null
        socket = null
    }

    private fun mapNetworkErrorToPersian(error: Throwable): String {
        return when (error) {
            is ConnectException -> "برنامه ویندوز در این آدرس و پورت در دسترس نیست. مطمئن شوید SnapCam روی کامپیوتر باز است."
            is NoRouteToHostException -> "مسیر شبکه به کامپیوتر پیدا نشد. بررسی کنید گوشی و کامپیوتر به یک وای‌فای متصل باشند."
            is SocketTimeoutException -> "زمان انتظار برای پاسخ کامپیوتر به پایان رسید. IP یا فایروال ویندوز را بررسی کنید."
            is UnknownHostException -> "آدرس میزبان نامعتبر است یا قابل شناسایی نیست."
            is EOFException -> "برنامه ویندوز اتصال را بست."
            is IOException -> "اتصال شبکه ناگهانی قطع شد. در حال بررسی شبکه محلی باشید."
            else -> "خطا در برقراری ارتباط با کامپیوتر رخ داد."
        }
    }

    private class AuthRejectedException(message: String) : IOException(message)

    companion object {
        const val HEARTBEAT_TIMEOUT_MS: Long = 12_000L
    }
}
