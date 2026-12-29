package com.snapcam.app.ui.icons

import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.StrokeJoin
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.graphics.vector.path
import androidx.compose.ui.unit.dp

/**
 * Pure Iconsax Outline vector icon set for SnapCam Android.
 * ZERO Material default icons (Icons.Default.* / Icons.Outlined.*) and ZERO emojis.
 */
object IconsaxOutline {

    private fun outlineIcon(
        name: String,
        strokeWidth: Float = 1.65f,
        builder: ImageVector.Builder.(SolidColor, Float) -> Unit
    ): ImageVector {
        val stroke = SolidColor(Color.Black)
        return ImageVector.Builder(
            name = "Iconsax.$name",
            defaultWidth = 24.dp,
            defaultHeight = 24.dp,
            viewportWidth = 24f,
            viewportHeight = 24f
        ).apply {
            builder(stroke, strokeWidth)
        }.build()
    }

    val VideoCamera: ImageVector by lazy {
        outlineIcon("VideoCamera", 1.75f) { s, w ->
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(4.5f, 6.5f)
                horizontalLineTo(12.5f)
                curveTo(14.7f, 6.5f, 16f, 7.8f, 16f, 10f)
                verticalLineTo(14f)
                curveTo(16f, 16.2f, 14.7f, 17.5f, 12.5f, 17.5f)
                horizontalLineTo(4.5f)
                curveTo(2.9f, 17.5f, 2f, 16.6f, 2f, 15f)
                verticalLineTo(9f)
                curveTo(2f, 7.4f, 2.9f, 6.5f, 4.5f, 6.5f)
                close()
            }
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(16f, 10.2f)
                lineTo(20.6f, 7.4f)
                curveTo(21.3f, 7f, 22f, 7.4f, 22f, 8.2f)
                verticalLineTo(15.8f)
                curveTo(22f, 16.6f, 21.3f, 17f, 20.6f, 16.6f)
                lineTo(16f, 13.8f)
            }
        }
    }

    val Camera: ImageVector by lazy {
        outlineIcon("Camera") { s, w ->
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(6.76f, 22f)
                horizontalLineTo(17.24f)
                curveTo(20f, 22f, 21.1f, 20.31f, 21.23f, 18.25f)
                lineTo(21.75f, 9.99f)
                curveTo(21.89f, 7.83f, 20.17f, 6f, 18f, 6f)
                curveTo(17.39f, 6f, 16.83f, 5.65f, 16.55f, 5.11f)
                lineTo(15.83f, 3.66f)
                curveTo(15.37f, 2.75f, 14.17f, 2f, 13.15f, 2f)
                horizontalLineTo(10.86f)
                curveTo(9.83f, 2f, 8.63f, 2.75f, 8.17f, 3.66f)
                lineTo(7.45f, 5.11f)
                curveTo(7.17f, 5.65f, 6.61f, 6f, 6f, 6f)
                curveTo(3.83f, 6f, 2.11f, 7.83f, 2.25f, 9.99f)
                lineTo(2.77f, 18.25f)
                curveTo(2.89f, 20.31f, 4f, 22f, 6.76f, 22f)
                close()
            }
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(12f, 18f)
                curveTo(13.79f, 18f, 15.25f, 16.54f, 15.25f, 14.75f)
                curveTo(15.25f, 12.96f, 13.79f, 11.5f, 12f, 11.5f)
                curveTo(10.21f, 11.5f, 8.75f, 12.96f, 8.75f, 14.75f)
                curveTo(8.75f, 16.54f, 10.21f, 18f, 12f, 18f)
                close()
            }
        }
    }

    val Wifi: ImageVector by lazy {
        outlineIcon("Wifi") { s, w ->
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(4.91f, 11.84f)
                curveTo(9.21f, 8.52f, 14.8f, 8.52f, 19.1f, 11.84f)
            }
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(2f, 8.36f)
                curveTo(8.06f, 3.68f, 15.94f, 3.68f, 22f, 8.36f)
            }
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(6.79f, 15.49f)
                curveTo(9.94f, 13.05f, 14.05f, 13.05f, 17.2f, 15.49f)
            }
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(9.4f, 19.15f)
                curveTo(10.98f, 17.93f, 13.03f, 17.93f, 14.61f, 19.15f)
            }
        }
    }

    val Notification: ImageVector by lazy {
        outlineIcon("Notification") { s, w ->
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(12.02f, 2.91f)
                curveTo(8.71f, 2.91f, 6.02f, 5.6f, 6.02f, 8.91f)
                verticalLineTo(11.8f)
                curveTo(6.02f, 12.41f, 5.76f, 13.34f, 5.45f, 13.86f)
                lineTo(4.3f, 15.77f)
                curveTo(3.59f, 16.95f, 4.08f, 18.26f, 5.38f, 18.7f)
                curveTo(9.69f, 20.14f, 14.34f, 20.14f, 18.65f, 18.7f)
                curveTo(19.86f, 18.3f, 20.39f, 16.87f, 19.73f, 15.77f)
                lineTo(18.58f, 13.86f)
                curveTo(18.28f, 13.34f, 18.02f, 12.41f, 18.02f, 11.8f)
                verticalLineTo(8.91f)
                curveTo(18.02f, 5.61f, 15.32f, 2.91f, 12.02f, 2.91f)
                close()
            }
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(15.02f, 19.06f)
                curveTo(15.02f, 20.71f, 13.67f, 22.06f, 12.02f, 22.06f)
                curveTo(11.2f, 22.06f, 10.44f, 21.72f, 9.9f, 21.18f)
                curveTo(9.36f, 20.64f, 9.02f, 19.88f, 9.02f, 19.06f)
            }
        }
    }

    val Setting: ImageVector by lazy {
        outlineIcon("Setting") { s, w ->
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(12f, 15f)
                curveTo(13.66f, 15f, 15f, 13.66f, 15f, 12f)
                curveTo(15f, 10.34f, 13.66f, 9f, 12f, 9f)
                curveTo(10.34f, 9f, 9f, 10.34f, 9f, 12f)
                curveTo(9f, 13.66f, 10.34f, 15f, 12f, 15f)
                close()
            }
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(2f, 12.88f)
                verticalLineTo(11.12f)
                curveTo(2f, 10.08f, 2.85f, 9.22f, 3.9f, 9.22f)
                curveTo(5.71f, 9.22f, 6.45f, 7.94f, 5.54f, 6.37f)
                curveTo(5.02f, 5.47f, 5.33f, 4.3f, 6.24f, 3.78f)
                lineTo(7.97f, 2.79f)
                curveTo(8.76f, 2.32f, 9.78f, 2.6f, 10.25f, 3.39f)
                lineTo(10.36f, 3.58f)
                curveTo(11.26f, 5.15f, 12.74f, 5.15f, 13.65f, 3.58f)
                lineTo(13.76f, 3.39f)
                curveTo(14.23f, 2.6f, 15.25f, 2.32f, 16.04f, 2.79f)
                lineTo(17.77f, 3.78f)
                curveTo(18.68f, 4.3f, 18.99f, 5.47f, 18.47f, 6.37f)
                curveTo(17.56f, 7.94f, 18.3f, 9.22f, 20.11f, 9.22f)
                curveTo(21.15f, 9.22f, 22.01f, 10.07f, 22.01f, 11.12f)
                verticalLineTo(12.88f)
                curveTo(22.01f, 13.92f, 21.16f, 14.78f, 20.11f, 14.78f)
                curveTo(18.3f, 14.78f, 17.56f, 16.06f, 18.47f, 17.63f)
                curveTo(18.99f, 18.54f, 18.68f, 19.7f, 17.77f, 20.22f)
                lineTo(16.04f, 21.21f)
                curveTo(15.25f, 21.68f, 14.23f, 21.4f, 13.76f, 20.61f)
                lineTo(13.65f, 20.42f)
                curveTo(12.75f, 18.85f, 11.27f, 18.85f, 10.36f, 20.42f)
                lineTo(10.25f, 20.61f)
                curveTo(9.78f, 21.4f, 8.76f, 21.68f, 7.97f, 21.21f)
                lineTo(6.24f, 20.22f)
                curveTo(5.33f, 19.7f, 5.02f, 18.53f, 5.54f, 17.63f)
                curveTo(6.45f, 16.06f, 5.71f, 14.78f, 3.9f, 14.78f)
                curveTo(2.85f, 14.78f, 2f, 13.92f, 2f, 12.88f)
                close()
            }
        }
    }

    val Usb: ImageVector by lazy {
        outlineIcon("Usb") { s, w ->
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(12f, 18f)
                verticalLineTo(5f)
            }
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(9.5f, 7.5f)
                lineTo(12f, 5f)
                lineTo(14.5f, 7.5f)
            }
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(12f, 21f)
                curveTo(12.83f, 21f, 13.5f, 20.33f, 13.5f, 19.5f)
                curveTo(13.5f, 18.67f, 12.83f, 18f, 12f, 18f)
                curveTo(11.17f, 18f, 10.5f, 18.67f, 10.5f, 19.5f)
                curveTo(10.5f, 20.33f, 11.17f, 21f, 12f, 21f)
                close()
            }
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(12f, 15f)
                lineTo(16.5f, 12f)
                verticalLineTo(10f)
            }
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(12f, 13.5f)
                lineTo(7.5f, 11f)
                verticalLineTo(9.5f)
            }
        }
    }

    val Global: ImageVector by lazy {
        outlineIcon("Global") { s, w ->
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(12f, 22f)
                curveTo(17.52f, 22f, 22f, 17.52f, 22f, 12f)
                curveTo(22f, 6.48f, 17.52f, 2f, 12f, 2f)
                curveTo(6.48f, 2f, 2f, 6.48f, 2f, 12f)
                curveTo(2f, 17.52f, 6.48f, 22f, 12f, 22f)
                close()
            }
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(8f, 3f)
                horizontalLineTo(9f)
                curveTo(7.05f, 8.84f, 7.05f, 15.16f, 9f, 21f)
                horizontalLineTo(8f)
            }
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(15f, 3f)
                curveTo(16.95f, 8.84f, 16.95f, 15.16f, 15f, 21f)
            }
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(3f, 9f)
                curveTo(8.84f, 7.05f, 15.16f, 7.05f, 21f, 9f)
            }
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(3f, 15f)
                curveTo(8.84f, 16.95f, 15.16f, 16.95f, 21f, 15f)
            }
        }
    }

    val Monitor: ImageVector by lazy {
        outlineIcon("Monitor") { s, w ->
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(6.44f, 2f)
                horizontalLineTo(17.55f)
                curveTo(21.11f, 2f, 22f, 2.89f, 22f, 6.44f)
                verticalLineTo(12.77f)
                curveTo(22f, 16.33f, 21.11f, 17.21f, 17.56f, 17.21f)
                horizontalLineTo(6.44f)
                curveTo(2.89f, 17.22f, 2f, 16.33f, 2f, 12.78f)
                verticalLineTo(6.44f)
                curveTo(2f, 2.89f, 2.89f, 2f, 6.44f, 2f)
                close()
            }
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(12f, 17.22f)
                verticalLineTo(22f)
            }
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(7.5f, 22f)
                horizontalLineTo(16.5f)
            }
        }
    }

    val ScanBarcode: ImageVector by lazy {
        outlineIcon("ScanBarcode") { s, w ->
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(3f, 3f)
                horizontalLineTo(9f)
                verticalLineTo(9f)
                horizontalLineTo(3f)
                close()
                moveTo(15f, 3f)
                horizontalLineTo(21f)
                verticalLineTo(9f)
                horizontalLineTo(15f)
                close()
                moveTo(3f, 15f)
                horizontalLineTo(9f)
                verticalLineTo(21f)
                horizontalLineTo(3f)
                close()
                moveTo(15f, 15f)
                horizontalLineTo(17.5f)
                verticalLineTo(17.5f)
                horizontalLineTo(15f)
                close()
                moveTo(18.5f, 18.5f)
                horizontalLineTo(21f)
                verticalLineTo(21f)
                horizontalLineTo(18.5f)
                close()
                moveTo(19f, 15f)
                horizontalLineTo(21f)
            }
        }
    }

    val Tick: ImageVector by lazy {
        outlineIcon("Tick", 2.1f) { s, w ->
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(5.5f, 12.5f)
                lineTo(10f, 17f)
                lineTo(18.5f, 8f)
            }
        }
    }

    val ArrowRight: ImageVector by lazy {
        outlineIcon("ArrowRight", 1.85f) { s, w ->
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(14.43f, 5.93f)
                lineTo(20.5f, 12f)
                lineTo(14.43f, 18.07f)
            }
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(3.5f, 12f)
                horizontalLineTo(20.33f)
            }
        }
    }

    val ArrowLeftChevron: ImageVector by lazy {
        outlineIcon("ArrowLeftChevron", 1.8f) { s, w ->
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(15f, 19.92f)
                lineTo(8.48f, 13.4f)
                curveTo(7.71f, 12.63f, 7.71f, 11.37f, 8.48f, 10.6f)
                lineTo(15f, 4.08f)
            }
        }
    }

    val Flash: ImageVector by lazy {
        outlineIcon("Flash") { s, w ->
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(8f, 3f)
                horizontalLineTo(16f)
                lineTo(15f, 8f)
                horizontalLineTo(9f)
                close()
            }
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(9f, 8f)
                lineTo(10f, 11f)
                verticalLineTo(20f)
                curveTo(10f, 20.6f, 10.4f, 21f, 11f, 21f)
                horizontalLineTo(13f)
                curveTo(13.6f, 21f, 14f, 20.6f, 14f, 20f)
                verticalLineTo(11f)
                lineTo(15f, 8f)
            }
        }
    }

    val InfoCircle: ImageVector by lazy {
        outlineIcon("InfoCircle") { s, w ->
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(12f, 22f)
                curveTo(17.5f, 22f, 22f, 17.5f, 22f, 12f)
                curveTo(22f, 6.5f, 17.5f, 2f, 12f, 2f)
                curveTo(6.5f, 2f, 2f, 6.5f, 2f, 12f)
                curveTo(2f, 17.5f, 6.5f, 22f, 12f, 22f)
                close()
            }
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(12f, 8f)
                verticalLineTo(13f)
            }
            path(stroke = s, strokeLineWidth = 2f, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(12f, 16f)
                horizontalLineTo(12.01f)
            }
        }
    }

    val Keyboard: ImageVector by lazy {
        outlineIcon("Keyboard") { s, w ->
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(5.5f, 5f)
                horizontalLineTo(18.5f)
                curveTo(20.5f, 5f, 22f, 6.5f, 22f, 8.5f)
                verticalLineTo(15.5f)
                curveTo(22f, 17.5f, 20.5f, 19f, 18.5f, 19f)
                horizontalLineTo(5.5f)
                curveTo(3.5f, 19f, 2f, 17.5f, 2f, 15.5f)
                verticalLineTo(8.5f)
                curveTo(2f, 6.5f, 3.5f, 5f, 5.5f, 5f)
                close()
            }
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round) {
                moveTo(6f, 10f); horizontalLineTo(6.01f)
                moveTo(10f, 10f); horizontalLineTo(10.01f)
                moveTo(14f, 10f); horizontalLineTo(14.01f)
                moveTo(18f, 10f); horizontalLineTo(18.01f)
                moveTo(7.5f, 14.5f); horizontalLineTo(16.5f)
            }
        }
    }

    val Close: ImageVector by lazy {
        outlineIcon("Close", 1.9f) { s, w ->
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(6f, 6f)
                lineTo(18f, 18f)
                moveTo(18f, 6f)
                lineTo(6f, 18f)
            }
        }
    }

    val Pause: ImageVector by lazy {
        outlineIcon("Pause", 1.85f) { s, w ->
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(8f, 5.5f)
                horizontalLineTo(10.2f)
                verticalLineTo(18.5f)
                horizontalLineTo(8f)
                close()
                moveTo(13.8f, 5.5f)
                horizontalLineTo(16f)
                verticalLineTo(18.5f)
                horizontalLineTo(13.8f)
                close()
            }
        }
    }

    val Play: ImageVector by lazy {
        outlineIcon("Play", 1.85f) { s, w ->
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(7f, 5.5f)
                lineTo(18.5f, 12f)
                lineTo(7f, 18.5f)
                close()
            }
        }
    }

    val RotateRight: ImageVector by lazy {
        outlineIcon("RotateRight", 1.8f) { s, w ->
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(14.89f, 5.08f)
                curveTo(14.02f, 4.82f, 13.06f, 4.65f, 12f, 4.65f)
                curveTo(7.21f, 4.65f, 3.33f, 8.53f, 3.33f, 13.32f)
                curveTo(3.33f, 18.12f, 7.21f, 22f, 12f, 22f)
                curveTo(16.79f, 22f, 20.67f, 18.12f, 20.67f, 13.33f)
                curveTo(20.67f, 11.55f, 20.13f, 9.89f, 19.21f, 8.51f)
            }
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(16.13f, 5.32f)
                lineTo(13.24f, 2f)
                moveTo(16.13f, 5.32f)
                lineTo(12.76f, 7.78f)
            }
        }
    }

    val RepeatSwap: ImageVector by lazy {
        outlineIcon("RepeatSwap", 1.8f) { s, w ->
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(3.58f, 9f)
                horizontalLineTo(17.42f)
                curveTo(19.08f, 9f, 20.42f, 10.34f, 20.42f, 12f)
            }
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(6.74f, 5.84f)
                lineTo(3.58f, 9f)
                lineTo(6.74f, 12.16f)
            }
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(20.42f, 15f)
                horizontalLineTo(6.58f)
                curveTo(4.92f, 15f, 3.58f, 13.66f, 3.58f, 12f)
            }
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(17.26f, 18.16f)
                lineTo(20.42f, 15f)
                lineTo(17.26f, 11.84f)
            }
        }
    }

    val Mirror: ImageVector by lazy {
        outlineIcon("Mirror", 1.75f) { s, w ->
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(12f, 3f)
                verticalLineTo(21f)
            }
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(9f, 7f)
                lineTo(4f, 12f)
                lineTo(9f, 17f)
                close()
            }
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(15f, 7f)
                lineTo(20f, 12f)
                lineTo(15f, 17f)
                close()
            }
        }
    }

    val Refresh: ImageVector by lazy {
        outlineIcon("Refresh", 1.75f) { s, w ->
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(19.5f, 12f)
                curveTo(19.5f, 16.14f, 16.14f, 19.5f, 12f, 19.5f)
                curveTo(7.86f, 19.5f, 4.5f, 16.14f, 4.5f, 12f)
                curveTo(4.5f, 7.86f, 7.86f, 4.5f, 12f, 4.5f)
                curveTo(14.5f, 4.5f, 16.71f, 5.72f, 18.08f, 7.6f)
            }
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(18.5f, 3.8f)
                verticalLineTo(7.8f)
                horizontalLineTo(14.5f)
            }
        }
    }

    val ShieldCheck: ImageVector by lazy {
        outlineIcon("ShieldCheck") { s, w ->
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(10.49f, 2.23f)
                lineTo(5.5f, 4.11f)
                curveTo(4.35f, 4.54f, 3.41f, 5.9f, 3.41f, 7.12f)
                verticalLineTo(14.55f)
                curveTo(3.41f, 15.73f, 4.19f, 17.28f, 5.14f, 17.99f)
                lineTo(9.44f, 21.2f)
                curveTo(10.85f, 22.26f, 13.17f, 22.26f, 14.58f, 21.2f)
                lineTo(18.88f, 17.99f)
                curveTo(19.83f, 17.28f, 20.61f, 15.73f, 20.61f, 14.55f)
                verticalLineTo(7.12f)
                curveTo(20.61f, 5.89f, 19.67f, 4.53f, 18.52f, 4.1f)
                lineTo(13.53f, 2.23f)
                curveTo(12.68f, 1.92f, 11.32f, 1.92f, 10.49f, 2.23f)
                close()
            }
            path(stroke = s, strokeLineWidth = w, strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round) {
                moveTo(9.05f, 11.87f)
                lineTo(10.66f, 13.48f)
                lineTo(14.96f, 9.18f)
            }
        }
    }
}
