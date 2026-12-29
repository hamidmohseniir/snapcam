package com.snapcam.app.ui.screens

import android.app.Activity
import android.graphics.SurfaceTexture
import android.view.Surface
import android.view.TextureView
import android.view.WindowManager
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.viewinterop.AndroidView
import com.snapcam.app.data.model.AppSettings
import com.snapcam.app.data.model.ConnectionState
import com.snapcam.app.data.model.QrPairingPayload
import com.snapcam.app.data.model.StreamTelemetry
import com.snapcam.app.ui.components.EmeraldErrorBanner
import com.snapcam.app.ui.components.LtrText
import com.snapcam.app.ui.icons.IconsaxOutline
import com.snapcam.app.ui.theme.SnapCamColors
import java.util.Locale

@Composable
fun LiveStreamScreen(
    connectionState: ConnectionState,
    activeTarget: QrPairingPayload?,
    settings: AppSettings,
    telemetry: StreamTelemetry,
    isPaused: Boolean,
    isTorchOn: Boolean,
    isTorchAvailable: Boolean,
    rotationDegrees: Int,
    isMirrored: Boolean,
    errorBanner: String?,
    onPreviewSurfaceReady: (Surface) -> Unit,
    onPreviewSurfaceDestroyed: () -> Unit,
    onTogglePause: () -> Unit,
    onRotate: () -> Unit,
    onToggleTorch: () -> Unit,
    onSwitchCamera: () -> Unit,
    onToggleMirror: () -> Unit,
    onDisconnect: () -> Unit,
    onDismissError: () -> Unit
) {
    val context = LocalContext.current
    val activity = context as? Activity

    // Keep screen awake & optional battery-saver dim strictly during live screen
    DisposableEffect(settings.keepScreenAwake, settings.dimBatterySaver) {
        val window = activity?.window
        if (settings.keepScreenAwake) {
            window?.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        }
        val origBrightness = window?.attributes?.screenBrightness ?: WindowManager.LayoutParams.BRIGHTNESS_OVERRIDE_NONE
        if (settings.dimBatterySaver && window != null) {
            val lp = window.attributes
            lp.screenBrightness = 0.08f
            window.attributes = lp
        }
        onDispose {
            window?.clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
            if (window != null) {
                val lp = window.attributes
                lp.screenBrightness = origBrightness
                window.attributes = lp
            }
        }
    }

    Box(
        modifier = Modifier
            .fillMaxSize()
            .background(SnapCamColors.CanvasLight)
    ) {
        // 1. Fullscreen Live Camera2 TextureView Preview
        AndroidView(
            modifier = Modifier
                .fillMaxSize()
                .graphicsLayer {
                    rotationZ = rotationDegrees.toFloat()
                    scaleX = if (isMirrored) -1f else 1f
                },
            factory = { ctx ->
                TextureView(ctx).apply {
                    surfaceTextureListener = object : TextureView.SurfaceTextureListener {
                        override fun onSurfaceTextureAvailable(
                            surfaceTexture: SurfaceTexture,
                            width: Int,
                            height: Int
                        ) {
                            // Cap preview stream to encoder size. A full-screen
                            // portrait SurfaceTexture + 720p MediaCodec surface is
                            // not a guaranteed Camera2 combination on Xiaomi HALs
                            // and can starve the encoder while preview still works.
                            surfaceTexture.setDefaultBufferSize(
                                settings.resolution.width,
                                settings.resolution.height
                            )
                            onPreviewSurfaceReady(Surface(surfaceTexture))
                        }

                        override fun onSurfaceTextureSizeChanged(
                            surfaceTexture: SurfaceTexture,
                            width: Int,
                            height: Int
                        ) = Unit

                        override fun onSurfaceTextureDestroyed(surfaceTexture: SurfaceTexture): Boolean {
                            onPreviewSurfaceDestroyed()
                            return true
                        }

                        override fun onSurfaceTextureUpdated(surfaceTexture: SurfaceTexture) = Unit
                    }
                }
            }
        )

        // 2. Top Floating Light-Mode HUD Pill Bar + Target PC Pill
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .align(Alignment.TopCenter)
                .statusBarsPadding()
                .padding(horizontal = 16.dp, vertical = 10.dp),
            horizontalAlignment = Alignment.CenterHorizontally,
            verticalArrangement = Arrangement.spacedBy(8.dp)
        ) {
            // Main Telemetry Pill
            Surface(
                shape = CircleShape,
                color = SnapCamColors.SurfaceWhite.copy(alpha = 0.96f),
                border = BorderStroke(1.dp, SnapCamColors.SlateBorder),
                shadowElevation = 4.dp
            ) {
                Row(
                    modifier = Modifier.padding(horizontal = 14.dp, vertical = 9.dp),
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(10.dp)
                ) {
                    // Status Dot & Persian Label
                    val (dotColor, statusText, statusColor) = when {
                        isPaused -> Triple(SnapCamColors.AmberAccent, "موقت متوقف", SnapCamColors.AmberAccent)
                        connectionState is ConnectionState.Connected -> Triple(
                            SnapCamColors.EmeraldBright,
                            "متصل · زنده",
                            SnapCamColors.EmeraldDeep
                        )
                        connectionState is ConnectionState.Reconnecting -> Triple(
                            SnapCamColors.AmberAccent,
                            "تلاش مجدد (${connectionState.attempt})",
                            SnapCamColors.AmberAccent
                        )
                        connectionState is ConnectionState.Connecting ||
                            connectionState is ConnectionState.Authenticating -> Triple(
                            SnapCamColors.EmeraldPrimary,
                            "در حال اتصال…",
                            SnapCamColors.EmeraldDeep
                        )
                        connectionState is ConnectionState.Error -> Triple(
                            SnapCamColors.RoseDanger,
                            "خطا",
                            SnapCamColors.RoseDanger
                        )
                        else -> Triple(SnapCamColors.TextMuted, "آماده", SnapCamColors.TextMuted)
                    }

                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(6.dp)
                    ) {
                        Box(
                            modifier = Modifier
                                .size(8.dp)
                                .clip(CircleShape)
                                .background(dotColor)
                        )
                        Text(
                            text = statusText,
                            style = MaterialTheme.typography.labelMedium.copy(
                                color = statusColor,
                                fontWeight = FontWeight.Bold
                            )
                        )
                    }

                    HudVerticalDivider()

                    // Real measured elapsed time or RTT
                    val rttOrTime = if (telemetry.rttMs != null) {
                        "${telemetry.rttMs} ms"
                    } else {
                        formatElapsed(telemetry.elapsedSeconds)
                    }
                    LtrText(
                        text = rttOrTime,
                        color = SnapCamColors.TextPrimary,
                        fontWeight = FontWeight.SemiBold,
                        fontSize = 12.sp,
                        monospace = true
                    )

                    HudVerticalDivider()

                    // Real measured resolution · FPS · Mbps
                    val fpsFormatted = String.format(Locale.US, "%.0f", telemetry.measuredFps)
                    val mbpsFormatted = String.format(Locale.US, "%.1f", telemetry.measuredBitrateMbps)
                    LtrText(
                        text = "${telemetry.resolutionLabel} · $fpsFormatted FPS · $mbpsFormatted Mbps",
                        color = SnapCamColors.TextSecondary,
                        fontWeight = FontWeight.Medium,
                        fontSize = 11.sp
                    )
                }
            }

            // Secondary Target PC Pill + Mirror Quick Chip
            Row(
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(8.dp)
            ) {
                Surface(
                    shape = CircleShape,
                    color = SnapCamColors.CanvasLight.copy(alpha = 0.96f),
                    border = BorderStroke(1.dp, SnapCamColors.EmeraldBorder)
                ) {
                    Row(
                        modifier = Modifier.padding(horizontal = 12.dp, vertical = 6.dp),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(6.dp)
                    ) {
                        Icon(
                            imageVector = IconsaxOutline.Monitor,
                            contentDescription = null,
                            tint = SnapCamColors.EmeraldDeep,
                            modifier = Modifier.size(15.dp)
                        )
                        LtrText(
                            text = activeTarget?.let { "${it.name} (${it.host})" } ?: "—",
                            color = SnapCamColors.TextPrimary,
                            fontWeight = FontWeight.SemiBold,
                            fontSize = 12.sp
                        )
                    }
                }

                // Mirror toggle chip (wired to local preview + Windows control event)
                Surface(
                    onClick = onToggleMirror,
                    shape = CircleShape,
                    color = if (isMirrored) SnapCamColors.EmeraldTint else SnapCamColors.SurfaceWhite.copy(alpha = 0.94f),
                    border = BorderStroke(
                        1.dp,
                        if (isMirrored) SnapCamColors.EmeraldPrimary else SnapCamColors.SlateBorder
                    )
                ) {
                    Row(
                        modifier = Modifier.padding(horizontal = 10.dp, vertical = 6.dp),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(4.dp)
                    ) {
                        Icon(
                            imageVector = IconsaxOutline.Mirror,
                            contentDescription = "آینه‌ای",
                            tint = if (isMirrored) SnapCamColors.EmeraldDeep else SnapCamColors.TextSecondary,
                            modifier = Modifier.size(14.dp)
                        )
                        Text(
                            text = if (isMirrored) "آینه فعال" else "آینه",
                            style = MaterialTheme.typography.labelSmall.copy(
                                color = if (isMirrored) SnapCamColors.EmeraldDeep else SnapCamColors.TextSecondary
                            )
                        )
                    }
                }
            }

            if (errorBanner != null) {
                EmeraldErrorBanner(message = errorBanner, onDismiss = onDismissError)
            } else if (connectionState is ConnectionState.Error) {
                EmeraldErrorBanner(message = connectionState.messagePersian, onDismiss = onDismissError)
            }
        }

        // 3. Bottom Floating 5-Button Control Dock
        Surface(
            modifier = Modifier
                .fillMaxWidth()
                .align(Alignment.BottomCenter)
                .navigationBarsPadding()
                .padding(horizontal = 16.dp, vertical = 14.dp),
            shape = RoundedCornerShape(28.dp),
            color = SnapCamColors.SurfaceWhite.copy(alpha = 0.97f),
            border = BorderStroke(1.dp, SnapCamColors.EmeraldBorder),
            shadowElevation = 6.dp
        ) {
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .padding(horizontal = 10.dp, vertical = 12.dp),
                horizontalArrangement = Arrangement.SpaceEvenly,
                verticalAlignment = Alignment.CenterVertically
            ) {
                DockActionButton(
                    icon = IconsaxOutline.RepeatSwap,
                    label = "تعویض",
                    bgColor = SnapCamColors.CanvasLight,
                    borderColor = SnapCamColors.SlateBorder,
                    iconTint = SnapCamColors.TextPrimary,
                    labelColor = SnapCamColors.TextSecondary,
                    onClick = onSwitchCamera
                )

                DockActionButton(
                    icon = IconsaxOutline.Flash,
                    label = "فلاش",
                    bgColor = if (isTorchOn) SnapCamColors.EmeraldTint else SnapCamColors.CanvasLight,
                    borderColor = if (isTorchOn) SnapCamColors.EmeraldPrimary else SnapCamColors.SlateBorder,
                    iconTint = if (isTorchOn) SnapCamColors.EmeraldDeep else SnapCamColors.TextPrimary,
                    labelColor = if (isTorchOn) SnapCamColors.EmeraldDeep else SnapCamColors.TextSecondary,
                    enabled = isTorchAvailable,
                    onClick = onToggleTorch
                )

                DockActionButton(
                    icon = IconsaxOutline.RotateRight,
                    label = "${rotationDegrees}°",
                    bgColor = SnapCamColors.CanvasLight,
                    borderColor = SnapCamColors.SlateBorder,
                    iconTint = SnapCamColors.TextPrimary,
                    labelColor = SnapCamColors.TextSecondary,
                    onClick = onRotate
                )

                DockActionButton(
                    icon = if (isPaused) IconsaxOutline.Play else IconsaxOutline.Pause,
                    label = if (isPaused) "ادامه" else "توقف",
                    bgColor = if (isPaused) SnapCamColors.EmeraldTint else SnapCamColors.EmeraldTint,
                    borderColor = if (isPaused) SnapCamColors.EmeraldPrimary else SnapCamColors.EmeraldBorder,
                    iconTint = SnapCamColors.EmeraldPrimary,
                    labelColor = SnapCamColors.EmeraldDeep,
                    onClick = onTogglePause
                )

                DockActionButton(
                    icon = IconsaxOutline.Close,
                    label = "قطع",
                    bgColor = SnapCamColors.RoseTint,
                    borderColor = SnapCamColors.RoseBorder,
                    iconTint = SnapCamColors.RoseDanger,
                    labelColor = SnapCamColors.RoseDanger,
                    onClick = onDisconnect
                )
            }
        }
    }
}

@Composable
private fun HudVerticalDivider() {
    Box(
        modifier = Modifier
            .width(1.dp)
            .height(14.dp)
            .background(SnapCamColors.SlateBorder)
    )
}

@Composable
private fun DockActionButton(
    icon: ImageVector,
    label: String,
    bgColor: Color,
    borderColor: Color,
    iconTint: Color,
    labelColor: Color,
    enabled: Boolean = true,
    onClick: () -> Unit
) {
    Column(
        horizontalAlignment = Alignment.CenterHorizontally,
        verticalArrangement = Arrangement.spacedBy(5.dp),
        modifier = Modifier
            .alpha(if (enabled) 1f else 0.4f)
            .clip(RoundedCornerShape(14.dp))
            .clickable(enabled = enabled, onClick = onClick)
            .padding(horizontal = 6.dp, vertical = 2.dp)
    ) {
        Box(
            modifier = Modifier
                .size(48.dp)
                .clip(CircleShape)
                .background(bgColor)
                .border(1.dp, borderColor, CircleShape),
            contentAlignment = Alignment.Center
        ) {
            Icon(
                imageVector = icon,
                contentDescription = label,
                tint = iconTint,
                modifier = Modifier.size(22.dp)
            )
        }
        Text(
            text = label,
            style = MaterialTheme.typography.labelSmall.copy(
                color = labelColor,
                fontWeight = FontWeight.SemiBold,
                fontSize = 11.sp
            )
        )
    }
}

private fun formatElapsed(totalSeconds: Long): String {
    val mins = totalSeconds / 60
    val secs = totalSeconds % 60
    return String.format(Locale.US, "%02d:%02d", mins, secs)
}
