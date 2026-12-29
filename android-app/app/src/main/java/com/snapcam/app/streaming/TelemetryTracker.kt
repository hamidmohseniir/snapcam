package com.snapcam.app.streaming

import com.snapcam.app.data.model.StreamTelemetry
import java.util.concurrent.atomic.AtomicLong

/**
 * Computes REAL live streaming telemetry (actual measured FPS, actual measured bitrate Mbps,
 * elapsed connection time, and round-trip ping latency). ZERO mock or hardcoded values.
 */
class TelemetryTracker {
    private val totalFrames = AtomicLong(0L)
    private val totalBytes = AtomicLong(0L)

    @Volatile
    private var windowFrames = 0L

    @Volatile
    private var windowBytes = 0L

    @Volatile
    private var windowStartMs = 0L

    @Volatile
    private var sessionStartMs = 0L

    @Volatile
    private var lastRttMs: Long? = null

    fun reset(resolutionLabel: String): StreamTelemetry {
        val now = System.currentTimeMillis()
        totalFrames.set(0L)
        totalBytes.set(0L)
        windowFrames = 0L
        windowBytes = 0L
        windowStartMs = now
        sessionStartMs = now
        lastRttMs = null
        return StreamTelemetry(resolutionLabel = resolutionLabel)
    }

    fun recordFrameSent(byteCount: Int) {
        totalFrames.incrementAndGet()
        totalBytes.addAndGet(byteCount.toLong())
        synchronized(this) {
            windowFrames += 1L
            windowBytes += byteCount.toLong()
        }
    }

    fun recordRtt(rttMs: Long) {
        lastRttMs = rttMs
    }

    fun sample(resolutionLabel: String): StreamTelemetry {
        val now = System.currentTimeMillis()
        val elapsedSec = if (sessionStartMs > 0L) ((now - sessionStartMs) / 1000L).coerceAtLeast(0L) else 0L

        val (fps, mbps) = synchronized(this) {
            val dtMs = (now - windowStartMs).coerceAtLeast(1L)
            val measuredFps = (windowFrames * 1000.0) / dtMs
            val measuredMbps = (windowBytes * 8.0) / (dtMs * 1000.0)
            windowFrames = 0L
            windowBytes = 0L
            windowStartMs = now
            measuredFps to measuredMbps
        }

        return StreamTelemetry(
            resolutionLabel = resolutionLabel,
            measuredFps = fps,
            measuredBitrateMbps = mbps,
            elapsedSeconds = elapsedSec,
            totalFramesSent = totalFrames.get(),
            totalBytesSent = totalBytes.get(),
            rttMs = lastRttMs
        )
    }
}
