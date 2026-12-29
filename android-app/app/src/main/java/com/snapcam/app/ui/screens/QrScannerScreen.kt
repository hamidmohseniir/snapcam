package com.snapcam.app.ui.screens

import android.Manifest
import android.content.pm.PackageManager
import androidx.camera.core.Camera
import androidx.camera.core.CameraSelector
import androidx.camera.core.ImageAnalysis
import androidx.camera.core.ImageProxy
import androidx.camera.core.Preview
import androidx.camera.lifecycle.ProcessCameraProvider
import androidx.camera.view.PreviewView
import androidx.compose.animation.core.LinearEasing
import androidx.compose.animation.core.RepeatMode
import androidx.compose.animation.core.animateFloat
import androidx.compose.animation.core.infiniteRepeatable
import androidx.compose.animation.core.rememberInfiniteTransition
import androidx.compose.animation.core.tween
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.aspectRatio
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
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.viewinterop.AndroidView
import androidx.core.content.ContextCompat
import androidx.lifecycle.compose.LocalLifecycleOwner
import com.google.zxing.BarcodeFormat
import com.google.zxing.BinaryBitmap
import com.google.zxing.DecodeHintType
import com.google.zxing.MultiFormatReader
import com.google.zxing.PlanarYUVLuminanceSource
import com.google.zxing.common.HybridBinarizer
import com.snapcam.app.ui.components.CircularIconButton
import com.snapcam.app.ui.components.EmeraldErrorBanner
import com.snapcam.app.ui.components.LtrText
import com.snapcam.app.ui.components.ManualConnectDialog
import com.snapcam.app.ui.icons.IconsaxOutline
import com.snapcam.app.ui.theme.SnapCamColors
import java.util.concurrent.Executors
import java.util.concurrent.atomic.AtomicBoolean

@Composable
fun QrScannerScreen(
    errorBanner: String?,
    onBack: () -> Unit,
    onQrDecoded: (String) -> Boolean,
    onManualConnect: (host: String, port: String, token: String, name: String) -> String?,
    onDismissError: () -> Unit
) {
    val context = LocalContext.current
    val lifecycleOwner = LocalLifecycleOwner.current

    val hasCameraPermission = remember {
        ContextCompat.checkSelfPermission(context, Manifest.permission.CAMERA) ==
            PackageManager.PERMISSION_GRANTED
    }

    var cameraRef by remember { mutableStateOf<Camera?>(null) }
    var torchOn by remember { mutableStateOf(false) }
    var showManualDialog by remember { mutableStateOf(false) }
    val handlingResult = remember { AtomicBoolean(false) }
    val analyzerExecutor = remember { Executors.newSingleThreadExecutor() }

    val scanLineAnim by rememberInfiniteTransition(label = "scanLine").animateFloat(
        initialValue = 0.2f,
        targetValue = 0.8f,
        animationSpec = infiniteRepeatable(
            animation = tween(durationMillis = 1900, easing = LinearEasing),
            repeatMode = RepeatMode.Reverse
        ),
        label = "scanLineY"
    )

    DisposableEffect(Unit) {
        onDispose {
            // Release CameraX before Live screen opens Camera2 + MediaCodec.
            runCatching {
                ProcessCameraProvider.getInstance(context).get().unbindAll()
            }
            cameraRef = null
            analyzerExecutor.shutdown()
        }
    }

    Column(
        modifier = Modifier
            .fillMaxSize()
            .background(SnapCamColors.CanvasLight)
            .statusBarsPadding()
            .navigationBarsPadding(),
        verticalArrangement = Arrangement.SpaceBetween
    ) {
        // 1. Header Bar
        Surface(
            color = SnapCamColors.SurfaceWhite,
            border = BorderStroke(0.5.dp, SnapCamColors.SlateBorder)
        ) {
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .padding(horizontal = 16.dp, vertical = 12.dp),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                CircularIconButton(onClick = onBack) {
                    Icon(
                        imageVector = IconsaxOutline.ArrowRight,
                        contentDescription = "بازگشت",
                        tint = SnapCamColors.TextSecondary,
                        modifier = Modifier.size(20.dp)
                    )
                }

                Text(
                    text = "اسکن کد QR",
                    style = MaterialTheme.typography.titleLarge
                )

                // Torch Toggle Pill
                Surface(
                    onClick = {
                        val cam = cameraRef ?: return@Surface
                        if (cam.cameraInfo.hasFlashUnit()) {
                            torchOn = !torchOn
                            cam.cameraControl.enableTorch(torchOn)
                        }
                    },
                    shape = CircleShape,
                    color = if (torchOn) SnapCamColors.EmeraldPrimary else SnapCamColors.EmeraldTint,
                    border = BorderStroke(1.dp, SnapCamColors.EmeraldBorder)
                ) {
                    Row(
                        modifier = Modifier.padding(horizontal = 12.dp, vertical = 8.dp),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(6.dp)
                    ) {
                        Icon(
                            imageVector = IconsaxOutline.Flash,
                            contentDescription = "نور",
                            tint = if (torchOn) SnapCamColors.SurfaceWhite else SnapCamColors.EmeraldDeep,
                            modifier = Modifier.size(16.dp)
                        )
                        Text(
                            text = "نور",
                            style = MaterialTheme.typography.labelMedium.copy(
                                color = if (torchOn) SnapCamColors.SurfaceWhite else SnapCamColors.EmeraldDeep,
                                fontWeight = FontWeight.SemiBold
                            )
                        )
                    }
                }
            }
        }

        // 2. Main Center Viewfinder Area
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .weight(1f)
                .padding(horizontal = 24.dp),
            horizontalAlignment = Alignment.CenterHorizontally,
            verticalArrangement = Arrangement.Center
        ) {
            if (errorBanner != null) {
                EmeraldErrorBanner(
                    message = errorBanner,
                    onDismiss = {
                        handlingResult.set(false)
                        onDismissError()
                    }
                )
                Spacer(modifier = Modifier.height(14.dp))
            }

            Box(
                modifier = Modifier
                    .fillMaxWidth()
                    .aspectRatio(1f)
                    .clip(RoundedCornerShape(28.dp))
                    .background(SnapCamColors.SurfaceWhite)
            ) {
                if (hasCameraPermission) {
                    AndroidView(
                        modifier = Modifier.fillMaxSize(),
                        factory = { ctx ->
                            val previewView = PreviewView(ctx).apply {
                                implementationMode = PreviewView.ImplementationMode.COMPATIBLE
                                scaleType = PreviewView.ScaleType.FILL_CENTER
                            }
                            val cameraProviderFuture = ProcessCameraProvider.getInstance(ctx)
                            cameraProviderFuture.addListener({
                                val provider = cameraProviderFuture.get()
                                val preview = Preview.Builder().build().also {
                                    it.setSurfaceProvider(previewView.surfaceProvider)
                                }
                                val analysis = ImageAnalysis.Builder()
                                    .setBackpressureStrategy(ImageAnalysis.STRATEGY_KEEP_ONLY_LATEST)
                                    .build()
                                    .also { imageAnalysis ->
                                        imageAnalysis.setAnalyzer(
                                            analyzerExecutor,
                                            ZxingQrAnalyzer { decodedText ->
                                                if (handlingResult.compareAndSet(false, true)) {
                                                    previewView.post {
                                                        val accepted = onQrDecoded(decodedText)
                                                        if (!accepted) {
                                                            previewView.postDelayed(
                                                                { handlingResult.set(false) },
                                                                1_500L
                                                            )
                                                        }
                                                    }
                                                }
                                            }
                                        )
                                    }

                                runCatching {
                                    provider.unbindAll()
                                    cameraRef = provider.bindToLifecycle(
                                        lifecycleOwner,
                                        CameraSelector.DEFAULT_BACK_CAMERA,
                                        preview,
                                        analysis
                                    )
                                }
                            }, ContextCompat.getMainExecutor(ctx))
                            previewView
                        }
                    )
                } else {
                    Box(
                        modifier = Modifier.fillMaxSize().padding(24.dp),
                        contentAlignment = Alignment.Center
                    ) {
                        Text(
                            text = "برای اسکن کد QR مجوز دسترسی به دوربین لازم است.",
                            style = MaterialTheme.typography.bodyMedium,
                            textAlign = TextAlign.Center
                        )
                    }
                }

                // Emerald Corner Brackets & Animated Scan Line
                Canvas(modifier = Modifier.fillMaxSize()) {
                    val m = size.width * 0.14f
                    val len = size.width * 0.12f
                    val sw = 8f
                    val topColor = SnapCamColors.EmeraldBright
                    val botColor = SnapCamColors.EmeraldPrimary

                    // Top-Left
                    drawLine(topColor, Offset(m, m), Offset(m + len, m), sw, StrokeCap.Round)
                    drawLine(topColor, Offset(m, m), Offset(m, m + len), sw, StrokeCap.Round)
                    // Top-Right
                    drawLine(topColor, Offset(size.width - m, m), Offset(size.width - m - len, m), sw, StrokeCap.Round)
                    drawLine(topColor, Offset(size.width - m, m), Offset(size.width - m, m + len), sw, StrokeCap.Round)
                    // Bottom-Left
                    drawLine(botColor, Offset(m, size.height - m), Offset(m + len, size.height - m), sw, StrokeCap.Round)
                    drawLine(botColor, Offset(m, size.height - m), Offset(m, size.height - m - len), sw, StrokeCap.Round)
                    // Bottom-Right
                    drawLine(botColor, Offset(size.width - m, size.height - m), Offset(size.width - m - len, size.height - m), sw, StrokeCap.Round)
                    drawLine(botColor, Offset(size.width - m, size.height - m), Offset(size.width - m, size.height - m - len), sw, StrokeCap.Round)

                    // Scan line
                    val lineY = size.height * scanLineAnim
                    drawLine(
                        color = SnapCamColors.EmeraldBright.copy(alpha = 0.85f),
                        start = Offset(m + 12f, lineY),
                        end = Offset(size.width - m - 12f, lineY),
                        strokeWidth = 4.5f,
                        cap = StrokeCap.Round
                    )
                }

                // Floating instruction pill inside viewfinder bottom
                Surface(
                    modifier = Modifier
                        .align(Alignment.BottomCenter)
                        .padding(bottom = 14.dp),
                    shape = CircleShape,
                    color = SnapCamColors.SurfaceWhite.copy(alpha = 0.94f),
                    border = BorderStroke(1.dp, SnapCamColors.EmeraldBorder)
                ) {
                    Text(
                        text = "دوربین را روبه‌روی کد QR روی کامپیوتر بگیرید",
                        modifier = Modifier.padding(horizontal = 14.dp, vertical = 7.dp),
                        style = MaterialTheme.typography.labelMedium.copy(
                            color = SnapCamColors.TextPrimary,
                            fontWeight = FontWeight.Medium
                        )
                    )
                }
            }

            Spacer(modifier = Modifier.height(18.dp))

            // Helper tip pill
            Surface(
                shape = CircleShape,
                color = SnapCamColors.EmeraldTint,
                border = BorderStroke(1.dp, SnapCamColors.EmeraldBorder)
            ) {
                Row(
                    modifier = Modifier.padding(horizontal = 14.dp, vertical = 9.dp),
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    Icon(
                        imageVector = IconsaxOutline.InfoCircle,
                        contentDescription = null,
                        tint = SnapCamColors.EmeraldDeep,
                        modifier = Modifier.size(18.dp)
                    )
                    Text(
                        text = "مطمئن شوید گوشی و کامپیوتر به یک شبکه متصل هستند.",
                        style = MaterialTheme.typography.bodySmall.copy(
                            color = SnapCamColors.EmeraldDeep,
                            fontWeight = FontWeight.Medium
                        )
                    )
                }
            }
        }

        // 3. Bottom Manual Entry Sheet
        Surface(
            modifier = Modifier.fillMaxWidth(),
            shape = RoundedCornerShape(topStart = 28.dp, topEnd = 28.dp),
            color = SnapCamColors.SurfaceWhite,
            border = BorderStroke(1.dp, SnapCamColors.SlateBorder)
        ) {
            Column(
                modifier = Modifier.padding(horizontal = 20.dp, vertical = 14.dp),
                horizontalAlignment = Alignment.CenterHorizontally,
                verticalArrangement = Arrangement.spacedBy(12.dp)
            ) {
                Box(
                    modifier = Modifier
                        .width(40.dp)
                        .height(4.dp)
                        .clip(CircleShape)
                        .background(SnapCamColors.SlateBorder)
                )

                Text(
                    text = "کد اسکن نمی‌شود؟",
                    style = MaterialTheme.typography.titleMedium.copy(fontWeight = FontWeight.Bold)
                )

                Surface(
                    modifier = Modifier
                        .fillMaxWidth()
                        .height(50.dp)
                        .clip(RoundedCornerShape(14.dp))
                        .clickable { showManualDialog = true },
                    shape = RoundedCornerShape(14.dp),
                    color = SnapCamColors.EmeraldTint,
                    border = BorderStroke(1.dp, SnapCamColors.EmeraldBorder)
                ) {
                    Row(
                        modifier = Modifier.fillMaxSize(),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.Center
                    ) {
                        Icon(
                            imageVector = IconsaxOutline.Keyboard,
                            contentDescription = null,
                            tint = SnapCamColors.EmeraldDeep,
                            modifier = Modifier.size(20.dp)
                        )
                        Spacer(modifier = Modifier.width(8.dp))
                        Text(
                            text = "ورود دستی کد اتاق یا IP",
                            style = MaterialTheme.typography.labelLarge.copy(
                                color = SnapCamColors.EmeraldDeep,
                                fontSize = 14.sp
                            )
                        )
                    }
                }

                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(6.dp)
                ) {
                    Text("مثال:", style = MaterialTheme.typography.bodySmall)
                    LtrText(
                        text = "192.168.1.24:8443",
                        color = SnapCamColors.TextSecondary,
                        fontSize = 12.sp,
                        monospace = true
                    )
                }
            }
        }
    }

    if (showManualDialog) {
        ManualConnectDialog(
            onDismiss = { showManualDialog = false },
            onSubmit = { host, port, token, name ->
                val error = onManualConnect(host, port, token, name)
                if (error == null) showManualDialog = false
                error
            }
        )
    }
}

private class ZxingQrAnalyzer(
    private val onDecoded: (String) -> Unit
) : ImageAnalysis.Analyzer {

    private val reader = MultiFormatReader().apply {
        setHints(
            mapOf(
                DecodeHintType.POSSIBLE_FORMATS to listOf(BarcodeFormat.QR_CODE),
                DecodeHintType.CHARACTER_SET to "UTF-8"
            )
        )
    }

    override fun analyze(imageProxy: ImageProxy) {
        try {
            val plane = imageProxy.planes.firstOrNull() ?: return
            val buffer = plane.buffer
            val bytes = ByteArray(buffer.remaining())
            buffer.get(bytes)

            val source = PlanarYUVLuminanceSource(
                bytes,
                imageProxy.width,
                imageProxy.height,
                0,
                0,
                imageProxy.width,
                imageProxy.height,
                false
            )
            val bitmap = BinaryBitmap(HybridBinarizer(source))
            val result = runCatching { reader.decodeWithState(bitmap) }.getOrNull()
            if (result != null && result.text.isNotBlank()) {
                onDecoded(result.text)
            }
        } finally {
            reader.reset()
            imageProxy.close()
        }
    }
}
