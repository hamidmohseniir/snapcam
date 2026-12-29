package com.snapcam.app.ui.theme

import androidx.compose.ui.graphics.Color

/**
 * Locked Emerald Light Mode palette extracted strictly from android.zip exports.
 * ZERO dark surfaces permitted anywhere in the app.
 */
object SnapCamColors {
    val CanvasLight = Color(0xFFF6FAF8)      // Page background
    val SurfaceWhite = Color(0xFFFFFFFF)     // Card & chrome surface
    val EmeraldTint = Color(0xFFECFDF5)      // Active tint / badge fill
    val EmeraldPrimary = Color(0xFF059669)   // Brand primary / CTA / Switch ON
    val EmeraldDeep = Color(0xFF047857)      // Deep emerald text & icons
    val EmeraldBright = Color(0xFF10B981)    // Live dot / gradient start / scan line
    val EmeraldBorder = Color(0xFFD1FAE5)    // Mint stroke / border
    val SlateBorder = Color(0xFFE2E8F0)      // Neutral stroke / divider / Switch OFF
    val TextPrimary = Color(0xFF0F172A)      // Slate 900 headlines & body
    val TextSecondary = Color(0xFF475569)    // Slate 600 subtitles & neutral icons
    val TextMuted = Color(0xFF64748B)        // Slate 500 captions & hints
    val AmberTint = Color(0xFFFFFBEB)        // USB icon badge background
    val AmberBorder = Color(0xFFFDE68A)      // USB icon badge stroke
    val AmberAccent = Color(0xFFD97706)      // USB warning/info accent
    val RoseTint = Color(0xFFFFF1F2)         // Disconnect button background
    val RoseBorder = Color(0xFFFECDD3)       // Disconnect button border
    val RoseDanger = Color(0xFFE11D48)       // Disconnect / error accent
}
