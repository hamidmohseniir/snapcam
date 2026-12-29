package com.snapcam.app.streaming

import android.media.MediaCodec
import android.media.MediaCodecInfo
import android.media.MediaFormat
import android.os.Build
import android.os.Bundle
import android.util.Log
import android.view.Surface
import java.io.ByteArrayOutputStream
import java.nio.ByteBuffer
import java.util.concurrent.atomic.AtomicBoolean

/**
 * Hardware H.264 (video/avc) MediaCodec encoder obeying the locked SnapCam contract:
 *  - Defaults: 1280x720, 30 fps, 6_000_000 bps (6 Mbps), KEY_I_FRAME_INTERVAL = 2
 *  - Low-latency: KEY_LOW_LATENCY = 1 (API 30+), KEY_PRIORITY = 0
 *  - Zero B-frames: KEY_MAX_B_FRAMES = 0 (API 29+)
 *  - Annex-B framing with 4-byte start codes (0x00 0x00 0x00 0x01)
 *  - Exact one-access-unit-per-packet output
 *  - SPS/PPS cached and prepended at stream start AND before every IDR keyframe
 */
class H264Encoder(
    private val onEncodedAccessUnit: (annexBData: ByteArray, isKeyframe: Boolean) -> Unit,
    private val onError: (Throwable) -> Unit,
    private val onDiagnostic: (String) -> Unit = {}
) {
    companion object {
        const val MIME_AVC = MediaFormat.MIMETYPE_VIDEO_AVC // "video/avc"
        const val DEFAULT_WIDTH = 1280
        const val DEFAULT_HEIGHT = 720
        const val DEFAULT_FPS = 30
        const val DEFAULT_BITRATE_BPS = 6_000_000
        const val DEFAULT_I_FRAME_INTERVAL_SEC = 2

        private val START_CODE_4 = byteArrayOf(0x00, 0x00, 0x00, 0x01)
        private const val TAG = "SnapCamH264"
    }

    @Volatile
    private var codec: MediaCodec? = null

    @Volatile
    var inputSurface: Surface? = null
        private set

    private var drainThread: Thread? = null
    private val running = AtomicBoolean(false)
    private val paused = AtomicBoolean(false)

    @Volatile
    private var cachedSpsPpsAnnexB: ByteArray? = null

    @Volatile
    private var hasEmittedInitialSpsPps = false

    @Volatile
    var currentWidth: Int = DEFAULT_WIDTH
        private set

    @Volatile
    var currentHeight: Int = DEFAULT_HEIGHT
        private set

    @Volatile
    var currentFps: Int = DEFAULT_FPS
        private set

    @Volatile
    var currentBitrateBps: Int = DEFAULT_BITRATE_BPS
        private set

    @Volatile
    private var encodedAccessUnitCount = 0L

    @Volatile
    private var encoderStartedAtMs = 0L

    @Volatile
    private var noOutputReported = false

    @Synchronized
    fun start(
        width: Int = DEFAULT_WIDTH,
        height: Int = DEFAULT_HEIGHT,
        fps: Int = DEFAULT_FPS,
        bitrateBps: Int = DEFAULT_BITRATE_BPS
    ): Surface {
        stop()

        currentWidth = width
        currentHeight = height
        currentFps = fps
        currentBitrateBps = bitrateBps
        cachedSpsPpsAnnexB = null
        hasEmittedInitialSpsPps = false
        encodedAccessUnitCount = 0L
        encoderStartedAtMs = System.currentTimeMillis()
        noOutputReported = false

        val format = MediaFormat.createVideoFormat(MIME_AVC, width, height).apply {
            setInteger(
                MediaFormat.KEY_COLOR_FORMAT,
                MediaCodecInfo.CodecCapabilities.COLOR_FormatSurface
            )
            setInteger(MediaFormat.KEY_BIT_RATE, bitrateBps)
            setInteger(MediaFormat.KEY_FRAME_RATE, fps)
            setInteger(MediaFormat.KEY_I_FRAME_INTERVAL, DEFAULT_I_FRAME_INTERVAL_SEC)
            setInteger(
                MediaFormat.KEY_BITRATE_MODE,
                MediaCodecInfo.EncoderCapabilities.BITRATE_MODE_CBR
            )
            // Low-latency real-time priority
            setInteger(MediaFormat.KEY_PRIORITY, 0)
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
                // Strictly disable B-frames to eliminate reordering latency
                setInteger(MediaFormat.KEY_MAX_B_FRAMES, 0)
            }
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
                setInteger(MediaFormat.KEY_LOW_LATENCY, 1)
            }
        }

        var encoder = MediaCodec.createEncoderByType(MIME_AVC)
        try {
            encoder.configure(format, null, null, MediaCodec.CONFIGURE_FLAG_ENCODE)
        } catch (e: Exception) {
            // Some vendor encoders reject optional low-latency/CBR keys.
            runCatching { encoder.release() }
            val fallback = MediaFormat.createVideoFormat(MIME_AVC, width, height).apply {
                setInteger(
                    MediaFormat.KEY_COLOR_FORMAT,
                    MediaCodecInfo.CodecCapabilities.COLOR_FormatSurface
                )
                setInteger(MediaFormat.KEY_BIT_RATE, bitrateBps)
                setInteger(MediaFormat.KEY_FRAME_RATE, fps)
                setInteger(MediaFormat.KEY_I_FRAME_INTERVAL, DEFAULT_I_FRAME_INTERVAL_SEC)
            }
            encoder = MediaCodec.createEncoderByType(MIME_AVC)
            encoder.configure(fallback, null, null, MediaCodec.CONFIGURE_FLAG_ENCODE)
        }
        val surface = encoder.createInputSurface()
        encoder.start()

        codec = encoder
        inputSurface = surface
        running.set(true)
        Log.i(TAG, "Encoder started ${width}x$height fps=$fps bitrate=$bitrateBps name=${runCatching { encoder.name }.getOrDefault("unknown")}")

        drainThread = Thread(::drainLoop, "SnapCam-H264Drain").apply {
            priority = Thread.MAX_PRIORITY - 1
            start()
        }
        return surface
    }

    fun setPaused(isPaused: Boolean) {
        paused.set(isPaused)
    }

    fun requestSyncFrame() {
        val encoder = codec ?: return
        runCatching {
            val params = Bundle().apply {
                putInt(MediaCodec.PARAMETER_KEY_REQUEST_SYNC_FRAME, 0)
            }
            encoder.setParameters(params)
        }
    }

    /**
     * Marks next outgoing IDR keyframe to include cached SPS/PPS immediately (used on reconnect/resume).
     */
    fun markStreamRestart() {
        hasEmittedInitialSpsPps = false
        requestSyncFrame()
    }

    fun reconfigure(width: Int, height: Int, fps: Int, bitrateBps: Int): Surface {
        return start(width, height, fps, bitrateBps)
    }

    @Synchronized
    fun stop() {
        running.set(false)
        val thread = drainThread
        drainThread = null
        if (thread != null && thread !== Thread.currentThread()) {
            runCatching { thread.join(600L) }
        }
        val encoder = codec
        codec = null
        runCatching { encoder?.stop() }
        runCatching { encoder?.release() }
        runCatching { inputSurface?.release() }
        inputSurface = null
        cachedSpsPpsAnnexB = null
        hasEmittedInitialSpsPps = false
    }

    private fun drainLoop() {
        val info = MediaCodec.BufferInfo()
        val encoder = codec ?: return

        while (running.get()) {
            try {
                val outIndex = encoder.dequeueOutputBuffer(info, 10_000L)
                when {
                    outIndex == MediaCodec.INFO_TRY_AGAIN_LATER -> {
                        if (encodedAccessUnitCount == 0L && !noOutputReported &&
                            System.currentTimeMillis() - encoderStartedAtMs > 3_000L
                        ) {
                            noOutputReported = true
                            val msg = "کدک H.264 پس از ۳ ثانیه هیچ فریمی تولید نکرد؛ دوربین پیش‌نمایش دارد اما سطح انکودر فریم نمی‌گیرد."
                            Log.e(TAG, msg)
                            onDiagnostic(msg)
                        }
                    }
                    outIndex == MediaCodec.INFO_OUTPUT_FORMAT_CHANGED -> {
                        Log.i(TAG, "Encoder output format changed: ${encoder.outputFormat}")
                        cacheSpsPpsFromFormat(encoder.outputFormat)
                    }
                    outIndex >= 0 -> {
                        val outBuffer = encoder.getOutputBuffer(outIndex)
                        if (outBuffer != null && info.size > 0) {
                            outBuffer.position(info.offset)
                            outBuffer.limit(info.offset + info.size)
                            val raw = ByteArray(info.size)
                            outBuffer.get(raw)

                            val isConfig = (info.flags and MediaCodec.BUFFER_FLAG_CODEC_CONFIG) != 0
                            if (isConfig) {
                                cachedSpsPpsAnnexB = normalizeToAnnexB4(raw)
                                Log.i(TAG, "Encoder codec config SPS/PPS bytes=${raw.size}")
                            } else if (!paused.get()) {
                                val annexBFrame = normalizeToAnnexB4(raw)
                                val isKeyframe =
                                    (info.flags and MediaCodec.BUFFER_FLAG_KEY_FRAME) != 0 ||
                                        containsIdrNal(annexBFrame)

                                val spsPps = cachedSpsPpsAnnexB
                                val finalPacket = if (spsPps != null && (isKeyframe || !hasEmittedInitialSpsPps)) {
                                    hasEmittedInitialSpsPps = true
                                    concatBytes(spsPps, annexBFrame)
                                } else {
                                    annexBFrame
                                }

                                if (finalPacket.isNotEmpty()) {
                                    encodedAccessUnitCount++
                                    if (encodedAccessUnitCount == 1L || encodedAccessUnitCount == 30L) {
                                        Log.i(
                                            TAG,
                                            "Encoded access unit #$encodedAccessUnitCount bytes=${finalPacket.size} keyframe=$isKeyframe"
                                        )
                                    }
                                    onEncodedAccessUnit(finalPacket, isKeyframe)
                                }
                            }
                        }
                        encoder.releaseOutputBuffer(outIndex, false)
                    }
                }
            } catch (e: IllegalStateException) {
                Log.e(TAG, "Encoder drain IllegalStateException", e)
                if (running.get()) {
                    onError(e)
                }
                break
            } catch (e: Exception) {
                Log.e(TAG, "Encoder drain exception", e)
                if (running.get()) {
                    onError(e)
                }
                break
            }
        }
    }

    private fun cacheSpsPpsFromFormat(format: MediaFormat) {
        val csd0 = format.getByteBuffer("csd-0")?.toByteArrayCopy()
        val csd1 = format.getByteBuffer("csd-1")?.toByteArrayCopy()
        if (csd0 == null && csd1 == null) return

        val stream = ByteArrayOutputStream()
        if (csd0 != null && csd0.isNotEmpty()) {
            stream.write(normalizeToAnnexB4(csd0))
        }
        if (csd1 != null && csd1.isNotEmpty()) {
            stream.write(normalizeToAnnexB4(csd1))
        }
        if (stream.size() > 0) {
            cachedSpsPpsAnnexB = stream.toByteArray()
        }
    }

    private fun ByteBuffer.toByteArrayCopy(): ByteArray {
        val dup = duplicate()
        val out = ByteArray(dup.remaining())
        dup.get(out)
        return out
    }

    /**
     * Ensures Annex-B 4-byte start codes (0x00 0x00 0x00 0x01) for every NAL unit.
     */
    private fun normalizeToAnnexB4(data: ByteArray): ByteArray {
        if (data.isEmpty()) return data
        // Already starts with 4-byte Annex-B start code
        if (data.size >= 4 &&
            data[0] == 0.toByte() &&
            data[1] == 0.toByte() &&
            data[2] == 0.toByte() &&
            data[3] == 1.toByte()
        ) {
            return data
        }
        // Starts with 3-byte Annex-B start code -> promote leading code to 4 bytes
        if (data.size >= 3 &&
            data[0] == 0.toByte() &&
            data[1] == 0.toByte() &&
            data[2] == 1.toByte()
        ) {
            val out = ByteArray(data.size + 1)
            out[0] = 0x00
            System.arraycopy(data, 0, out, 1, data.size)
            return out
        }
        // No start code -> prepend 4-byte Annex-B start code
        return concatBytes(START_CODE_4, data)
    }

    private fun containsIdrNal(annexB: ByteArray): Boolean {
        var i = 0
        while (i + 4 < annexB.size) {
            if (annexB[i] == 0.toByte() && annexB[i + 1] == 0.toByte()) {
                val nalStart = when {
                    annexB[i + 2] == 1.toByte() -> i + 3
                    i + 4 < annexB.size && annexB[i + 2] == 0.toByte() && annexB[i + 3] == 1.toByte() -> i + 4
                    else -> -1
                }
                if (nalStart in 0 until annexB.size) {
                    val nalType = annexB[nalStart].toInt() and 0x1F
                    if (nalType == 5) return true // Coded slice of an IDR picture
                    i = nalStart + 1
                    continue
                }
            }
            i++
        }
        return false
    }

    private fun concatBytes(first: ByteArray, second: ByteArray): ByteArray {
        val out = ByteArray(first.size + second.size)
        System.arraycopy(first, 0, out, 0, first.size)
        System.arraycopy(second, 0, out, first.size, second.size)
        return out
    }
}
