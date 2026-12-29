package com.snapcam.app.viewmodel

import android.app.Application
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.os.Build
import android.view.Surface
import androidx.lifecycle.AndroidViewModel
import androidx.lifecycle.viewModelScope
import com.snapcam.app.data.local.SettingsDataStore
import com.snapcam.app.data.model.AppSettings
import com.snapcam.app.data.model.CameraLens
import com.snapcam.app.data.model.ConnectionMode
import com.snapcam.app.data.model.ConnectionState
import com.snapcam.app.data.model.LastConnectedTarget
import com.snapcam.app.data.model.QrPairingPayload
import com.snapcam.app.data.model.QualityPreset
import com.snapcam.app.data.model.StreamTelemetry
import com.snapcam.app.data.model.UpdateInfo
import com.snapcam.app.data.model.UpdateUiState
import com.snapcam.app.data.model.VideoResolution
import com.snapcam.app.data.repository.SnapCamRepository
import com.snapcam.app.network.GitHubUpdater
import com.snapcam.app.network.QrParseResult
import com.snapcam.app.network.QrPayloadParser
import com.snapcam.app.network.RemoteControlCommand
import com.snapcam.app.network.SnapCamTcpClient
import com.snapcam.app.streaming.CameraStreamManager
import com.snapcam.app.streaming.H264Encoder
import com.snapcam.app.streaming.StreamingForegroundService
import com.snapcam.app.streaming.TelemetryTracker
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.put
import java.io.File

class MainViewModel(application: Application) : AndroidViewModel(application) {

    private val repository = SnapCamRepository(SettingsDataStore(application))
    private val telemetryTracker = TelemetryTracker()
    private val updater = GitHubUpdater(application)

    private val _settings = MutableStateFlow(AppSettings())
    val settings: StateFlow<AppSettings> = _settings.asStateFlow()

    private val _selectedMode = MutableStateFlow(ConnectionMode.WIFI)
    val selectedMode: StateFlow<ConnectionMode> = _selectedMode.asStateFlow()

    private val _activeLens = MutableStateFlow(CameraLens.BACK)
    val activeLens: StateFlow<CameraLens> = _activeLens.asStateFlow()

    private val _isPaused = MutableStateFlow(false)
    val isPaused: StateFlow<Boolean> = _isPaused.asStateFlow()

    private val _isTorchOn = MutableStateFlow(false)
    val isTorchOn: StateFlow<Boolean> = _isTorchOn.asStateFlow()

    private val _isTorchAvailable = MutableStateFlow(false)
    val isTorchAvailable: StateFlow<Boolean> = _isTorchAvailable.asStateFlow()

    private val _rotationDegrees = MutableStateFlow(0)
    val rotationDegrees: StateFlow<Int> = _rotationDegrees.asStateFlow()

    private val _isMirrored = MutableStateFlow(false)
    val isMirrored: StateFlow<Boolean> = _isMirrored.asStateFlow()

    private val _activeTarget = MutableStateFlow<QrPairingPayload?>(null)
    val activeTarget: StateFlow<QrPairingPayload?> = _activeTarget.asStateFlow()

    private val _telemetry = MutableStateFlow(StreamTelemetry())
    val telemetry: StateFlow<StreamTelemetry> = _telemetry.asStateFlow()

    private val _uiErrorBanner = MutableStateFlow<String?>(null)
    val uiErrorBanner: StateFlow<String?> = _uiErrorBanner.asStateFlow()

    private val _updateState = MutableStateFlow<UpdateUiState>(UpdateUiState.Idle)
    val updateState: StateFlow<UpdateUiState> = _updateState.asStateFlow()

    private var downloadedUpdateApk: File? = null
    private var telemetryJob: Job? = null
    private var lastSettingsApplied: AppSettings? = null

    private val tcpClient = SnapCamTcpClient(
        onRemoteCommand = ::handleRemoteCommand,
        onAuthenticated = { target, isReconnect ->
            viewModelScope.launch {
                onAuthenticatedSuccess(target, isReconnect)
            }
        },
        onVideoBytesSent = { byteCount ->
            telemetryTracker.recordFrameSent(byteCount)
        },
        onRttUpdated = { rttMs ->
            telemetryTracker.recordRtt(rttMs)
        }
    )

    val connectionState: StateFlow<ConnectionState> = tcpClient.connectionState

    private var encodedFramesDroppedBeforeAuth = 0L
    private var videoSendFailureReported = false

    private val h264Encoder = H264Encoder(
        onEncodedAccessUnit = { annexBFrame, _ ->
            if (_isPaused.value) {
                // Paused: drop encoded units intentionally.
            } else if (!tcpClient.isReadyForVideoFrames()) {
                encodedFramesDroppedBeforeAuth++
                if (encodedFramesDroppedBeforeAuth == 1L || encodedFramesDroppedBeforeAuth % 90L == 0L) {
                    android.util.Log.w(
                        "SnapCamStream",
                        "Encoded frame dropped, TCP not authenticated ready; count=$encodedFramesDroppedBeforeAuth bytes=${annexBFrame.size}"
                    )
                }
            } else {
            val sent = tcpClient.sendVideoFrame(annexBFrame)
            if (!sent && !videoSendFailureReported) {
                videoSendFailureReported = true
                viewModelScope.launch {
                    _uiErrorBanner.value = "ارسال فریم ویدیو به ویندوز ناموفق بود؛ اتصال شبکه را بررسی کنید."
                }
            }
            }
        },
        onError = { err ->
            viewModelScope.launch {
                _uiErrorBanner.value = "خطا در کدک سخت‌افزاری H.264: ${err.javaClass.simpleName}${err.localizedMessage?.let { ": $it" } ?: ""}"
            }
        },
        onDiagnostic = { message ->
            viewModelScope.launch { _uiErrorBanner.value = message }
        }
    )

    private val cameraStreamManager = CameraStreamManager(
        context = application,
        encoder = h264Encoder,
        onTorchAvailabilityChanged = { available ->
            _isTorchAvailable.value = available
            if (!available) _isTorchOn.value = false
        },
        onCameraError = { message ->
            _uiErrorBanner.value = message
        }
    )

    private val stopFromNotificationReceiver = object : BroadcastReceiver() {
        override fun onReceive(context: Context?, intent: Intent?) {
            if (intent?.action == StreamingForegroundService.EXTRA_STOP_BROADCAST) {
                disconnectAndStopStreaming()
            }
        }
    }

    init {
        val filter = IntentFilter(StreamingForegroundService.EXTRA_STOP_BROADCAST)
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
            application.registerReceiver(stopFromNotificationReceiver, filter, Context.RECEIVER_NOT_EXPORTED)
        } else {
            @Suppress("UnspecifiedRegisterReceiverFlag")
            application.registerReceiver(stopFromNotificationReceiver, filter)
        }

        viewModelScope.launch {
            repository.settingsFlow.collect { newSettings ->
                val prev = lastSettingsApplied
                _settings.value = newSettings
                tcpClient.updateSettingsSnapshot(newSettings)
                if (prev == null) {
                    _activeLens.value = newSettings.defaultCamera
                    _telemetry.value = _telemetry.value.copy(resolutionLabel = newSettings.resolution.label)
                } else {
                    val encoderChanged =
                        prev.resolution != newSettings.resolution ||
                            prev.fps != newSettings.fps ||
                            prev.effectiveBitrateBps != newSettings.effectiveBitrateBps
                    if (encoderChanged && _activeTarget.value != null) {
                        cameraStreamManager.reconfigureStream(
                            resolution = newSettings.resolution,
                            fps = newSettings.fps,
                            bitrateBps = newSettings.effectiveBitrateBps
                        )
                        _telemetry.value = _telemetry.value.copy(resolutionLabel = newSettings.resolution.label)
                        tcpClient.sendStatusEvent(
                            type = "resolution_changed",
                            payload = buildJsonObject {
                                put("resolution", newSettings.resolution.label)
                                put("width", newSettings.resolution.width)
                                put("height", newSettings.resolution.height)
                                put("fps", newSettings.fps)
                                put("bitrateBps", newSettings.effectiveBitrateBps)
                            }
                        )
                    }
                }
                lastSettingsApplied = newSettings
            }
        }
    }

    fun completeOnboarding() {
        viewModelScope.launch {
            repository.completeOnboarding()
        }
    }

    fun selectConnectionMode(mode: ConnectionMode) {
        _selectedMode.value = mode
    }

    fun clearErrorBanner() {
        _uiErrorBanner.value = null
        tcpClient.clearError()
    }

    fun connectFromQr(rawQrText: String): Boolean {
        return when (val res = QrPayloadParser.parse(rawQrText)) {
            is QrParseResult.Success -> {
                startConnection(res.payload)
                true
            }
            is QrParseResult.Failure -> {
                _uiErrorBanner.value = res.messagePersian
                false
            }
        }
    }

    fun connectManually(host: String, portText: String, token: String, name: String): String? {
        return when (val res = QrPayloadParser.validateManual(host, portText, token, name)) {
            is QrParseResult.Success -> {
                startConnection(res.payload)
                null
            }
            is QrParseResult.Failure -> res.messagePersian
        }
    }

    fun reconnectLastTarget() {
        val last = _settings.value.lastTarget ?: return
        startConnection(
            QrPairingPayload(
                v = 1,
                mode = last.mode,
                host = last.host,
                port = last.port,
                token = last.token,
                name = last.name
            )
        )
    }

    private fun startConnection(target: QrPairingPayload) {
        _uiErrorBanner.value = null
        _isPaused.value = false
        h264Encoder.setPaused(false)
        _activeTarget.value = target
        encodedFramesDroppedBeforeAuth = 0L
        videoSendFailureReported = false
        _activeLens.value = _settings.value.defaultCamera
        _telemetry.value = telemetryTracker.reset(_settings.value.resolution.label)

        tcpClient.connect(target, _settings.value)
        StreamingForegroundService.start(
            context = getApplication(),
            targetName = target.name,
            statusText = "در حال اتصال به کامپیوتر…"
        )
    }

    private suspend fun onAuthenticatedSuccess(target: QrPairingPayload, isReconnect: Boolean) {
        // Persist real connected PC for quick reconnect
        repository.saveLastTarget(
            LastConnectedTarget(
                host = target.host,
                port = target.port,
                token = target.token,
                name = target.name,
                mode = target.mode,
                lastConnectedAtMs = System.currentTimeMillis()
            )
        )
        StreamingForegroundService.updateStatus(
            context = getApplication(),
            targetName = target.name,
            statusText = "اسنپ‌کم در حال پخش زنده"
        )
        if (isReconnect) {
            // Contract requirement: resend SPS/PPS + force immediate IDR keyframe on reconnect
            h264Encoder.markStreamRestart()
        } else {
            _telemetry.value = telemetryTracker.reset(_settings.value.resolution.label)
            h264Encoder.markStreamRestart()
        }
        startTelemetryLoop()
    }

    private fun startTelemetryLoop() {
        telemetryJob?.cancel()
        telemetryJob = viewModelScope.launch {
            while (isActive && _activeTarget.value != null) {
                delay(1_000L)
                val resLabel = _settings.value.resolution.label
                _telemetry.value = telemetryTracker.sample(resLabel)
            }
        }
    }

    fun startCameraStreamingWithSurface(previewSurface: Surface) {
        val current = _settings.value
        cameraStreamManager.start(
            previewSurface = previewSurface,
            lens = _activeLens.value,
            resolution = current.resolution,
            fps = current.fps,
            bitrateBps = current.effectiveBitrateBps
        )
    }

    fun updatePreviewSurface(previewSurface: Surface) {
        cameraStreamManager.attachPreviewSurface(previewSurface)
    }

    fun stopCameraPreviewOnly() {
        cameraStreamManager.stop()
    }

    fun togglePause() {
        val next = !_isPaused.value
        _isPaused.value = next
        h264Encoder.setPaused(next)
        if (!next) {
            h264Encoder.markStreamRestart()
        }
        val target = _activeTarget.value
        if (target != null) {
            StreamingForegroundService.updateStatus(
                context = getApplication(),
                targetName = target.name,
                statusText = if (next) "پخش زنده متوقف موقت است" else "اسنپ‌کم در حال پخش زنده"
            )
        }
        tcpClient.sendStatusEvent(
            type = if (next) "paused" else "resumed",
            payload = buildJsonObject { put("paused", next) }
        )
    }

    fun switchCamera() {
        val nextLens = _activeLens.value.toggled()
        _activeLens.value = nextLens
        _isTorchOn.value = false
        cameraStreamManager.switchCamera(nextLens)
        h264Encoder.markStreamRestart()
        tcpClient.sendStatusEvent(
            type = "camera_changed",
            payload = buildJsonObject { put("lens", nextLens.name.lowercase()) }
        )
    }

    fun toggleTorch() {
        if (!_isTorchAvailable.value) return
        val next = !_isTorchOn.value
        val applied = cameraStreamManager.setTorch(next)
        if (applied) {
            _isTorchOn.value = next
            tcpClient.sendStatusEvent(
                type = "torch_changed",
                payload = buildJsonObject { put("enabled", next) }
            )
        }
    }

    fun cycleRotation() {
        val next = (_rotationDegrees.value + 90) % 360
        _rotationDegrees.value = next
        tcpClient.sendStatusEvent(
            type = "rotation_changed",
            payload = buildJsonObject { put("degrees", next) }
        )
    }

    fun toggleMirror() {
        val next = !_isMirrored.value
        _isMirrored.value = next
        tcpClient.sendStatusEvent(
            type = "mirror_changed",
            payload = buildJsonObject { put("mirrored", next) }
        )
    }

    fun disconnectAndStopStreaming() {
        telemetryJob?.cancel()
        telemetryJob = null
        _isPaused.value = false
        _isTorchOn.value = false
        _activeTarget.value = null
        cameraStreamManager.stop()
        tcpClient.disconnect(sendCleanNotice = true)
        StreamingForegroundService.stop(getApplication())
        _telemetry.value = StreamTelemetry(resolutionLabel = _settings.value.resolution.label)
    }

    private fun handleRemoteCommand(cmd: RemoteControlCommand) {
        viewModelScope.launch {
            when (cmd) {
                is RemoteControlCommand.SwitchCamera -> switchCamera()
                is RemoteControlCommand.SetTorch -> {
                    if (_isTorchAvailable.value) {
                        val applied = cameraStreamManager.setTorch(cmd.enabled)
                        if (applied) _isTorchOn.value = cmd.enabled
                    }
                }
                is RemoteControlCommand.SetRotation -> {
                    _rotationDegrees.value = cmd.degrees
                }
                is RemoteControlCommand.SetMirror -> {
                    _isMirrored.value = cmd.mirrored
                }
                is RemoteControlCommand.SetResolution -> {
                    val res = VideoResolution.fromDimensions(cmd.width, cmd.height)
                    repository.updateResolution(res)
                    cmd.fps?.let { requestedFps ->
                        repository.updateFps(if (requestedFps >= 50) 60 else 30)
                    }
                }
                is RemoteControlCommand.Pause -> {
                    if (!_isPaused.value) togglePause()
                }
                is RemoteControlCommand.Resume -> {
                    if (_isPaused.value) togglePause()
                }
                is RemoteControlCommand.RequestKeyframe -> {
                    h264Encoder.markStreamRestart()
                }
                is RemoteControlCommand.RemoteDisconnect -> {
                    disconnectAndStopStreaming()
                    if (!cmd.reason.isNullOrBlank()) {
                        _uiErrorBanner.value = "ارتباط توسط برنامه ویندوز پایان یافت."
                    }
                }
            }
        }
    }

    // Settings persistence actions
    fun setResolution(resolution: VideoResolution) {
        viewModelScope.launch { repository.updateResolution(resolution) }
    }

    fun setFps(fps: Int) {
        viewModelScope.launch { repository.updateFps(fps) }
    }

    fun setBitrateMbps(mbps: Int) {
        viewModelScope.launch { repository.updateBitrateBps(mbps * 1_000_000) }
    }

    fun setQualityPreset(preset: QualityPreset) {
        viewModelScope.launch { repository.updateQualityPreset(preset) }
    }

    fun setDefaultCamera(lens: CameraLens) {
        viewModelScope.launch {
            repository.updateDefaultCamera(lens)
            if (_activeTarget.value == null) {
                _activeLens.value = lens
            }
        }
    }

    fun setKeepScreenAwake(enabled: Boolean) {
        viewModelScope.launch { repository.updateKeepScreenAwake(enabled) }
    }

    fun setAutoReconnect(enabled: Boolean) {
        viewModelScope.launch { repository.updateAutoReconnect(enabled) }
    }

    fun setDimBatterySaver(enabled: Boolean) {
        viewModelScope.launch { repository.updateDimBatterySaver(enabled) }
    }

    // GitHub in-app updater actions
    fun checkForUpdates() {
        _updateState.value = UpdateUiState.Checking
        viewModelScope.launch {
            updater.checkForUpdates()
                .onSuccess { info ->
                    _updateState.value = if (info != null) {
                        UpdateUiState.Available(info)
                    } else {
                        UpdateUiState.UpToDate
                    }
                }
                .onFailure { err ->
                    _updateState.value = UpdateUiState.Error(
                        err.localizedMessage ?: "خطا در بررسی نسخه جدید از GitHub."
                    )
                }
        }
    }

    fun downloadAndInstallUpdate(info: UpdateInfo) {
        _updateState.value = UpdateUiState.Downloading(0)
        viewModelScope.launch {
            updater.downloadAndVerifyApk(
                info = info,
                onProgress = { pct ->
                    _updateState.value = UpdateUiState.Downloading(pct)
                }
            ).onSuccess { file ->
                downloadedUpdateApk = file
                _updateState.value = UpdateUiState.ReadyToInstall(info.versionName)
                updater.launchInstaller(file)
            }.onFailure { err ->
                _updateState.value = UpdateUiState.Error(
                    err.localizedMessage ?: "خطا در دانلود یا بررسی امنیتی آپدیت."
                )
            }
        }
    }

    fun retryInstallDownloadedUpdate() {
        downloadedUpdateApk?.let { updater.launchInstaller(it) }
    }

    fun dismissUpdateDialog() {
        _updateState.value = UpdateUiState.Idle
    }

    override fun onCleared() {
        runCatching { getApplication<Application>().unregisterReceiver(stopFromNotificationReceiver) }
        telemetryJob?.cancel()
        cameraStreamManager.stop()
        tcpClient.disconnect(sendCleanNotice = false)
        StreamingForegroundService.stop(getApplication())
        super.onCleared()
    }
}
