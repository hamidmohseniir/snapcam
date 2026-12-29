package com.snapcam.app.ui.theme

import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.unit.LayoutDirection

private val EmeraldLightColorScheme = lightColorScheme(
    primary = SnapCamColors.EmeraldPrimary,
    onPrimary = SnapCamColors.SurfaceWhite,
    primaryContainer = SnapCamColors.EmeraldTint,
    onPrimaryContainer = SnapCamColors.EmeraldDeep,
    secondary = SnapCamColors.EmeraldDeep,
    onSecondary = SnapCamColors.SurfaceWhite,
    secondaryContainer = SnapCamColors.EmeraldTint,
    onSecondaryContainer = SnapCamColors.EmeraldDeep,
    background = SnapCamColors.CanvasLight,
    onBackground = SnapCamColors.TextPrimary,
    surface = SnapCamColors.SurfaceWhite,
    onSurface = SnapCamColors.TextPrimary,
    surfaceVariant = SnapCamColors.CanvasLight,
    onSurfaceVariant = SnapCamColors.TextSecondary,
    outline = SnapCamColors.SlateBorder,
    outlineVariant = SnapCamColors.EmeraldBorder,
    error = SnapCamColors.RoseDanger,
    onError = SnapCamColors.SurfaceWhite,
    errorContainer = SnapCamColors.RoseTint,
    onErrorContainer = SnapCamColors.RoseDanger
)

@Composable
fun SnapCamTheme(
    content: @Composable () -> Unit
) {
    CompositionLocalProvider(LocalLayoutDirection provides LayoutDirection.Rtl) {
        MaterialTheme(
            colorScheme = EmeraldLightColorScheme,
            typography = SnapCamTypography,
            content = content
        )
    }
}
