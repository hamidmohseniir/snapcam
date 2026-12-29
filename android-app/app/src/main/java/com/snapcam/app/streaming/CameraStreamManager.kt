package com.snapcam.app.streaming

import android.annotation.SuppressLint
import android.content.Context
import android.hardware.camera2.CameraCaptureSession
import android.hardware.camera2.CameraCharacteristics
import android.hardware.camera2.CameraDevice
import android.hardware.camera2.CameraManager
import android.hardware.camera2.CaptureRequest
import android.os.Handler
import android.os.HandlerThread
import android.util.Log
import android.util.Range
import android.view.Surface
import com.snapcam.app.data.model.CameraLens
import com.snapcam.app.data.model.VideoResolution
import java.util.concurrent.atomic.AtomicBoolean

/**
 * Direct Camera2 capture pipeline feeding BOTH the local preview Surface and
 * the hardware H.264 MediaCodec input Surface simultaneously with zero frame copies.
 */
class CameraStreamManager(
    context: Context,
    private val encoder: H264Encoder,
    private val onTorchAvailabilityChanged: (Boolean) -> Unit,
    private val onCameraError: (String) -> Unit
) {
    private val cameraManager = context.getSystemService(Context.CAMERA_SERVICE) as CameraManager
    private var cameraThread: HandlerThread? = null
    private var cameraHandler: Handler? = null

    private var cameraDevice: CameraDevice? = null
    private var captureSession: CameraCaptureSession? = null
    private var previewRequestBuilder: CaptureRequest.Builder? = null

    private var previewSurface: Surface? = null
    private var encoderSurface: Surface? = null

    private var activeLens: CameraLens = CameraLens.BACK
    private var activeResolution: VideoResolution = VideoResolution.HD_720P
    private var activeFps: Int = 30
    private var activeBitrateBps: Int = 6_000_000
    private var torchEnabled: Boolean = false
    private val isRunning = AtomicBoolean(false)
    private var activeCameraId: String? = null
    private var captureCompletedCount = 0L

    @Volatile
    var isTorchAvailable: Boolean = false
        private set

    fun start(
        previewSurface: Surface,
        lens: CameraLens,
        resolution: VideoResolution,
        fps: Int,
        bitrateBps: Int
    ) {
        stop()

        this.previewSurface = previewSurface
        this.activeLens = lens
        this.activeResolution = resolution
        this.activeFps = fps
        this.activeBitrateBps = bitrateBps
        this.isRunning.set(true)

        val thread = HandlerThread("SnapCam-Camera2").apply { start() }
        cameraThread = thread
        cameraHandler = Handler(thread.looper)

        runCatching {
            encoderSurface = encoder.start(
                width = resolution.width,
                height = resolution.height,
                fps = fps,
                bitrateBps = bitrateBps
            )
            openCameraInternal(lens)
        }.onFailure { err ->
            onCameraError("راه‌اندازی دوربین یا کدک H.264 ناموفق بود: ${err.javaClass.simpleName}${err.localizedMessage?.let { ": $it" } ?: ""}")
        }
    }

    fun attachPreviewSurface(surface: Surface) {
        if (previewSurface === surface && isRunning.get()) return
        previewSurface = surface
        if (isRunning.get() && cameraDevice != null) {
            createCaptureSessionInternal()
        }
    }

    fun switchCamera(newLens: CameraLens) {
        activeLens = newLens
        torchEnabled = false
        if (!isRunning.get()) return
        closeCameraOnly()
        openCameraInternal(newLens)
    }

    fun setTorch(enabled: Boolean): Boolean {
        if (!isTorchAvailable) {
            torchEnabled = false
            return false
        }
        torchEnabled = enabled
        val builder = previewRequestBuilder ?: return false
        val session = captureSession ?: return false
        val handler = cameraHandler ?: return false
        return runCatching {
            builder.set(
                CaptureRequest.FLASH_MODE,
                if (enabled) CaptureRequest.FLASH_MODE_TORCH else CaptureRequest.FLASH_MODE_OFF
            )
            session.setRepeatingRequest(builder.build(), null, handler)
            true
        }.getOrDefault(false)
    }

    fun reconfigureStream(resolution: VideoResolution, fps: Int, bitrateBps: Int) {
        activeResolution = resolution
        activeFps = fps
        activeBitrateBps = bitrateBps
        if (!isRunning.get()) return
        runCatching {
            captureSession?.close()
            captureSession = null
            encoderSurface = encoder.reconfigure(
                width = resolution.width,
                height = resolution.height,
                fps = fps,
                bitrateBps = bitrateBps
            )
            if (cameraDevice != null) {
                createCaptureSessionInternal()
            }
        }.onFailure {
            onCameraError("تغییر کیفیت تصویر با خطا مواجه شد.")
        }
    }

    fun stop() {
        isRunning.set(false)
        torchEnabled = false
        closeCameraOnly()
        encoder.stop()
        encoderSurface = null
        previewSurface = null

        val thread = cameraThread
        cameraThread = null
        cameraHandler = null
        thread?.quitSafely()
    }

    private fun closeCameraOnly() {
        runCatching { captureSession?.close() }
        captureSession = null
        previewRequestBuilder = null
        runCatching { cameraDevice?.close() }
        cameraDevice = null
    }

    @SuppressLint("MissingPermission")
    private fun openCameraInternal(lens: CameraLens) {
        val targetFacing = if (lens == CameraLens.BACK) {
            CameraCharacteristics.LENS_FACING_BACK
        } else {
            CameraCharacteristics.LENS_FACING_FRONT
        }

        val cameraId = cameraManager.cameraIdList.firstOrNull { id ->
            val chars = cameraManager.getCameraCharacteristics(id)
            chars.get(CameraCharacteristics.LENS_FACING) == targetFacing
        } ?: cameraManager.cameraIdList.firstOrNull()

        if (cameraId == null) {
            onCameraError("هیچ دوربینی روی این دستگاه یافت نشد.")
            return
        }

        activeCameraId = cameraId
        val chars = cameraManager.getCameraCharacteristics(cameraId)
        val hasFlash = chars.get(CameraCharacteristics.FLASH_INFO_AVAILABLE) == true
        isTorchAvailable = hasFlash
        onTorchAvailabilityChanged(hasFlash)

        val handler = cameraHandler ?: return
        cameraManager.openCamera(
            cameraId,
            object : CameraDevice.StateCallback() {
                override fun onOpened(camera: CameraDevice) {
                    if (!isRunning.get()) {
                        camera.close()
                        return
                    }
                    cameraDevice = camera
                    createCaptureSessionInternal()
                }

                override fun onDisconnected(camera: CameraDevice) {
                    camera.close()
                    cameraDevice = null
                }

                override fun onError(camera: CameraDevice, error: Int) {
                    camera.close()
                    cameraDevice = null
                    onCameraError("خطا در دسترسی به دوربین (کد $error).")
                }
            },
            handler
        )
    }

    @Suppress("DEPRECATION")
    private fun createCaptureSessionInternal() {
        val camera = cameraDevice ?: return
        val handler = cameraHandler ?: return
        val encSurface = encoderSurface ?: return
        val prevSurface = previewSurface

        val outputs = buildList {
            if (prevSurface != null && prevSurface.isValid) add(prevSurface)
            if (encSurface.isValid) add(encSurface)
        }
        if (outputs.isEmpty()) return

        camera.createCaptureSession(
            outputs,
            object : CameraCaptureSession.StateCallback() {
                override fun onConfigured(session: CameraCaptureSession) {
                    if (!isRunning.get() || cameraDevice == null) {
                        session.close()
                        return
                    }
                    captureSession = session
                    runCatching {
                        val fpsRange = chooseSupportedFpsRange(activeFps)
                        Log.i(
                            TAG,
                            "Capture session configured: camera=$activeCameraId outputs=${outputs.size} " +
                                "encoder=${activeResolution.width}x${activeResolution.height} fpsRange=$fpsRange"
                        )
                        val builder = camera.createCaptureRequest(CameraDevice.TEMPLATE_RECORD).apply {
                            outputs.forEach { addTarget(it) }
                            set(
                                CaptureRequest.CONTROL_AF_MODE,
                                CaptureRequest.CONTROL_AF_MODE_CONTINUOUS_VIDEO
                            )
                            if (fpsRange != null) {
                                set(CaptureRequest.CONTROL_AE_TARGET_FPS_RANGE, fpsRange)
                            }
                            set(
                                CaptureRequest.FLASH_MODE,
                                if (torchEnabled && isTorchAvailable) {
                                    CaptureRequest.FLASH_MODE_TORCH
                                } else {
                                    CaptureRequest.FLASH_MODE_OFF
                                }
                            )
                        }
                        previewRequestBuilder = builder
                        captureCompletedCount = 0L
                        session.setRepeatingRequest(
                            builder.build(),
                            object : CameraCaptureSession.CaptureCallback() {
                                override fun onCaptureCompleted(
                                    session: CameraCaptureSession,
                                    request: CaptureRequest,
                                    result: android.hardware.camera2.TotalCaptureResult
                                ) {
                                    captureCompletedCount++
                                    if (captureCompletedCount == 1L || captureCompletedCount == 30L) {
                                        Log.i(TAG, "Camera capture completed count=$captureCompletedCount")
                                    }
                                }

                                override fun onCaptureFailed(
                                    session: CameraCaptureSession,
                                    request: CaptureRequest,
                                    failure: android.hardware.camera2.CaptureFailure
                                ) {
                                    Log.e(TAG, "Camera capture failed reason=${failure.reason}")
                                    onCameraError("ضبط فریم دوربین ناموفق بود (کد ${failure.reason}).")
                                }
                            },
                            handler
                        )
                    }.onFailure {
                        onCameraError("شروع ارسال تصویر از دوربین ناموفق بود.")
                    }
                }

                override fun onConfigureFailed(session: CameraCaptureSession) {
                    Log.e(TAG, "Capture session configure failed outputs=${outputs.size}")
                    onCameraError("تنظیم نشست دوربین برای این کیفیت پشتیبانی نمی‌شود.")
                }
            },
            handler
        )
    }
    private fun chooseSupportedFpsRange(targetFps: Int): Range<Int>? {
        val cameraId = activeCameraId ?: return null
        val ranges = runCatching {
            cameraManager.getCameraCharacteristics(cameraId)
                .get(CameraCharacteristics.CONTROL_AE_AVAILABLE_TARGET_FPS_RANGES)
                ?.toList()
        }.getOrNull().orEmpty()
        if (ranges.isEmpty()) return null
        val chosen = ranges.firstOrNull { it.lower == targetFps && it.upper == targetFps }
            ?: ranges.filter { targetFps in it.lower..it.upper }
                .minByOrNull { it.upper - it.lower }
            ?: ranges.minByOrNull { kotlin.math.abs(it.upper - targetFps) }
        Log.i(TAG, "Supported AE FPS ranges=$ranges chosen=$chosen target=$targetFps")
        return chosen
    }

    private companion object {
        const val TAG = "SnapCamCamera"
    }
}
