package com.snapcam.app.ui.components

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.OutlinedTextFieldDefaults
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.PathEffect
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.StrokeJoin
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.window.Dialog
import com.snapcam.app.ui.icons.IconsaxOutline
import com.snapcam.app.ui.theme.MonoFamily
import com.snapcam.app.ui.theme.SnapCamColors

@Composable
fun LtrText(
    text: String,
    modifier: Modifier = Modifier,
    color: Color = SnapCamColors.TextPrimary,
    fontWeight: FontWeight = FontWeight.Medium,
    fontSize: androidx.compose.ui.unit.TextUnit = 13.sp,
    monospace: Boolean = false
) {
    CompositionLocalProvider(LocalLayoutDirection provides LayoutDirection.Ltr) {
        Text(
            text = text,
            modifier = modifier,
            color = color,
            fontWeight = fontWeight,
            fontSize = fontSize,
            fontFamily = if (monospace) MonoFamily else MaterialTheme.typography.bodyMedium.fontFamily
        )
    }
}

@Composable
fun SnapCamBrandBadge(size: Dp = 44.dp, cornerRadius: Dp = 14.dp) {
    Box(
        modifier = Modifier
            .size(size)
            .clip(RoundedCornerShape(cornerRadius))
            .background(
                Brush.linearGradient(
                    colors = listOf(SnapCamColors.EmeraldBright, SnapCamColors.EmeraldDeep)
                )
            ),
        contentAlignment = Alignment.Center
    ) {
        Icon(
            imageVector = IconsaxOutline.VideoCamera,
            contentDescription = "SnapCam",
            tint = SnapCamColors.SurfaceWhite,
            modifier = Modifier.size(size * 0.56f)
        )
    }
}

@Composable
fun CircularIconButton(
    onClick: () -> Unit,
    modifier: Modifier = Modifier,
    content: @Composable () -> Unit
) {
    Surface(
        onClick = onClick,
        modifier = modifier.size(44.dp),
        shape = CircleShape,
        color = SnapCamColors.CanvasLight,
        border = BorderStroke(1.dp, SnapCamColors.SlateBorder)
    ) {
        Box(contentAlignment = Alignment.Center) {
            content()
        }
    }
}

@Composable
fun EmeraldSwitch(
    checked: Boolean,
    onCheckedChange: (Boolean) -> Unit,
    modifier: Modifier = Modifier
) {
    val trackColor = if (checked) SnapCamColors.EmeraldPrimary else SnapCamColors.SlateBorder
    val thumbAlignment = if (checked) Alignment.CenterStart else Alignment.CenterEnd

    Box(
        modifier = modifier
            .width(50.dp)
            .height(30.dp)
            .clip(CircleShape)
            .background(trackColor)
            .clickable { onCheckedChange(!checked) }
            .padding(3.dp),
        contentAlignment = thumbAlignment
    ) {
        Box(
            modifier = Modifier
                .size(24.dp)
                .clip(CircleShape)
                .background(SnapCamColors.SurfaceWhite)
        )
    }
}

@Composable
fun EmeraldErrorBanner(
    message: String,
    onDismiss: () -> Unit,
    modifier: Modifier = Modifier
) {
    Surface(
        modifier = modifier.fillMaxWidth(),
        shape = RoundedCornerShape(14.dp),
        color = SnapCamColors.RoseTint,
        border = BorderStroke(1.dp, SnapCamColors.RoseBorder)
    ) {
        Row(
            modifier = Modifier.padding(horizontal = 12.dp, vertical = 10.dp),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(10.dp)
        ) {
            Icon(
                imageVector = IconsaxOutline.InfoCircle,
                contentDescription = null,
                tint = SnapCamColors.RoseDanger,
                modifier = Modifier.size(20.dp)
            )
            Text(
                text = message,
                style = MaterialTheme.typography.bodySmall.copy(color = SnapCamColors.RoseDanger),
                modifier = Modifier.weight(1f)
            )
            Icon(
                imageVector = IconsaxOutline.Close,
                contentDescription = "بستن",
                tint = SnapCamColors.RoseDanger,
                modifier = Modifier
                    .size(18.dp)
                    .clickable(onClick = onDismiss)
            )
        }
    }
}

@Composable
fun OnboardingPhoneLaptopIllustration(modifier: Modifier = Modifier) {
    Surface(
        modifier = modifier
            .fillMaxWidth()
            .height(184.dp),
        shape = RoundedCornerShape(24.dp),
        color = SnapCamColors.EmeraldTint,
        border = BorderStroke(1.dp, SnapCamColors.EmeraldBorder)
    ) {
        Canvas(modifier = Modifier.fillMaxWidth().height(184.dp)) {
            val w = size.width
            val h = size.height

            // Soft circular background accents
            drawCircle(
                color = SnapCamColors.EmeraldBorder.copy(alpha = 0.55f),
                radius = h * 0.42f,
                center = Offset(w * 0.27f, h * 0.52f)
            )
            drawCircle(
                color = SnapCamColors.SurfaceWhite.copy(alpha = 0.65f),
                radius = h * 0.36f,
                center = Offset(w * 0.72f, h * 0.48f)
            )

            // Phone outline (left)
            val phoneW = w * 0.16f
            val phoneH = h * 0.62f
            val phoneX = w * 0.17f
            val phoneY = h * 0.19f
            drawRoundRect(
                color = SnapCamColors.SurfaceWhite,
                topLeft = Offset(phoneX, phoneY),
                size = Size(phoneW, phoneH),
                cornerRadius = CornerRadius(24f, 24f)
            )
            drawRoundRect(
                color = SnapCamColors.EmeraldPrimary,
                topLeft = Offset(phoneX, phoneY),
                size = Size(phoneW, phoneH),
                cornerRadius = CornerRadius(24f, 24f),
                style = Stroke(width = 5f)
            )
            // Lens circle inside phone
            drawCircle(
                color = SnapCamColors.EmeraldTint,
                radius = phoneW * 0.26f,
                center = Offset(phoneX + phoneW / 2f, phoneY + phoneH * 0.42f)
            )
            drawCircle(
                color = SnapCamColors.EmeraldPrimary,
                radius = phoneW * 0.26f,
                center = Offset(phoneX + phoneW / 2f, phoneY + phoneH * 0.42f),
                style = Stroke(width = 5f)
            )
            drawCircle(
                color = SnapCamColors.EmeraldDeep,
                radius = phoneW * 0.10f,
                center = Offset(phoneX + phoneW / 2f, phoneY + phoneH * 0.42f)
            )

            // Dashed emerald streaming arcs
            val dashEffect = PathEffect.dashPathEffect(floatArrayOf(12f, 10f), 0f)
            val arcPath = Path().apply {
                moveTo(phoneX + phoneW + 10f, h * 0.44f)
                quadraticBezierTo(w * 0.42f, h * 0.28f, w * 0.50f, h * 0.44f)
            }
            drawPath(
                path = arcPath,
                color = SnapCamColors.EmeraldPrimary,
                style = Stroke(width = 4.5f, cap = StrokeCap.Round, pathEffect = dashEffect)
            )
            val solidArc = Path().apply {
                moveTo(phoneX + phoneW + 14f, h * 0.54f)
                quadraticBezierTo(w * 0.42f, h * 0.44f, w * 0.50f, h * 0.54f)
            }
            drawPath(
                path = solidArc,
                color = SnapCamColors.EmeraldBright,
                style = Stroke(width = 4.5f, cap = StrokeCap.Round)
            )

            // Small video pill in the middle
            val pillW = w * 0.085f
            val pillH = h * 0.14f
            val pillX = w * 0.415f - pillW / 2f
            val pillY = h * 0.27f
            drawRoundRect(
                color = SnapCamColors.SurfaceWhite,
                topLeft = Offset(pillX, pillY),
                size = Size(pillW, pillH),
                cornerRadius = CornerRadius(14f, 14f)
            )
            drawRoundRect(
                color = SnapCamColors.EmeraldPrimary,
                topLeft = Offset(pillX, pillY),
                size = Size(pillW, pillH),
                cornerRadius = CornerRadius(14f, 14f),
                style = Stroke(width = 4f)
            )

            // Laptop outline (right)
            val lapW = w * 0.31f
            val lapH = h * 0.44f
            val lapX = w * 0.52f
            val lapY = h * 0.24f
            drawRoundRect(
                color = SnapCamColors.SurfaceWhite,
                topLeft = Offset(lapX, lapY),
                size = Size(lapW, lapH),
                cornerRadius = CornerRadius(20f, 20f)
            )
            drawRoundRect(
                color = SnapCamColors.EmeraldPrimary,
                topLeft = Offset(lapX, lapY),
                size = Size(lapW, lapH),
                cornerRadius = CornerRadius(20f, 20f),
                style = Stroke(width = 5f)
            )
            // Laptop base
            drawLine(
                color = SnapCamColors.EmeraldPrimary,
                start = Offset(lapX - 18f, lapY + lapH + 10f),
                end = Offset(lapX + lapW + 18f, lapY + lapH + 10f),
                strokeWidth = 6f,
                cap = StrokeCap.Round
            )
            // Live dot on laptop corner
            drawCircle(
                color = SnapCamColors.EmeraldBright,
                radius = 7f,
                center = Offset(lapX + 20f, lapY + 18f)
            )
            // Minimal user silhouette inside laptop
            val headCenter = Offset(lapX + lapW / 2f, lapY + lapH * 0.43f)
            drawCircle(
                color = SnapCamColors.EmeraldDeep,
                radius = lapH * 0.17f,
                center = headCenter,
                style = Stroke(width = 4.5f)
            )
            val shoulderPath = Path().apply {
                moveTo(lapX + lapW * 0.30f, lapY + lapH * 0.84f)
                quadraticBezierTo(
                    lapX + lapW / 2f,
                    lapY + lapH * 0.60f,
                    lapX + lapW * 0.70f,
                    lapY + lapH * 0.84f
                )
            }
            drawPath(
                path = shoulderPath,
                color = SnapCamColors.EmeraldDeep,
                style = Stroke(width = 4.5f, cap = StrokeCap.Round, join = StrokeJoin.Round)
            )
        }
    }
}

@Composable
fun ManualConnectDialog(
    onDismiss: () -> Unit,
    onSubmit: (host: String, port: String, token: String, name: String) -> String?
) {
    var host by remember { mutableStateOf("") }
    var port by remember { mutableStateOf("8443") }
    var token by remember { mutableStateOf("") }
    var name by remember { mutableStateOf("Windows PC") }
    var errorText by remember { mutableStateOf<String?>(null) }

    Dialog(onDismissRequest = onDismiss) {
        Surface(
            shape = RoundedCornerShape(24.dp),
            color = SnapCamColors.SurfaceWhite,
            border = BorderStroke(1.dp, SnapCamColors.SlateBorder)
        ) {
            Column(
                modifier = Modifier.padding(20.dp),
                verticalArrangement = Arrangement.spacedBy(12.dp)
            ) {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Text(
                        text = "اتصال دستی با IP",
                        style = MaterialTheme.typography.titleLarge
                    )
                    Icon(
                        imageVector = IconsaxOutline.Close,
                        contentDescription = "بستن",
                        tint = SnapCamColors.TextSecondary,
                        modifier = Modifier
                            .size(22.dp)
                            .clickable(onClick = onDismiss)
                    )
                }

                Text(
                    text = "آدرس IP، پورت و توکن نمایش‌داده‌شده در برنامه ویندوز SnapCam را وارد کنید.",
                    style = MaterialTheme.typography.bodySmall
                )

                val fieldColors = OutlinedTextFieldDefaults.colors(
                    focusedBorderColor = SnapCamColors.EmeraldPrimary,
                    unfocusedBorderColor = SnapCamColors.SlateBorder,
                    focusedLabelColor = SnapCamColors.EmeraldDeep,
                    cursorColor = SnapCamColors.EmeraldPrimary
                )

                CompositionLocalProvider(LocalLayoutDirection provides LayoutDirection.Ltr) {
                    OutlinedTextField(
                        value = host,
                        onValueChange = { host = it; errorText = null },
                        label = { Text("IP Address (e.g. 192.168.1.24)") },
                        singleLine = true,
                        modifier = Modifier.fillMaxWidth(),
                        colors = fieldColors,
                        shape = RoundedCornerShape(14.dp)
                    )
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        OutlinedTextField(
                            value = port,
                            onValueChange = { port = it.filter(Char::isDigit); errorText = null },
                            label = { Text("Port") },
                            singleLine = true,
                            keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Number),
                            modifier = Modifier.weight(0.4f),
                            colors = fieldColors,
                            shape = RoundedCornerShape(14.dp)
                        )
                        OutlinedTextField(
                            value = token,
                            onValueChange = { token = it; errorText = null },
                            label = { Text("Token") },
                            singleLine = true,
                            modifier = Modifier.weight(0.6f),
                            colors = fieldColors,
                            shape = RoundedCornerShape(14.dp)
                        )
                    }
                    OutlinedTextField(
                        value = name,
                        onValueChange = { name = it },
                        label = { Text("PC Name (optional)") },
                        singleLine = true,
                        modifier = Modifier.fillMaxWidth(),
                        colors = fieldColors,
                        shape = RoundedCornerShape(14.dp)
                    )
                }

                if (errorText != null) {
                    Text(
                        text = errorText!!,
                        style = MaterialTheme.typography.bodySmall.copy(color = SnapCamColors.RoseDanger)
                    )
                }

                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    TextButton(
                        onClick = onDismiss,
                        modifier = Modifier.weight(1f)
                    ) {
                        Text("انصراف", color = SnapCamColors.TextSecondary)
                    }
                    Button(
                        onClick = {
                            errorText = onSubmit(host, port, token, name)
                        },
                        modifier = Modifier
                            .weight(1.4f)
                            .height(46.dp),
                        shape = RoundedCornerShape(14.dp),
                        colors = ButtonDefaults.buttonColors(
                            containerColor = SnapCamColors.EmeraldPrimary,
                            contentColor = SnapCamColors.SurfaceWhite
                        )
                    ) {
                        Text("اتصال", fontWeight = FontWeight.SemiBold)
                    }
                }
            }
        }
    }
}

@Composable
fun UsbGuideDialog(onDismiss: () -> Unit) {
    Dialog(onDismissRequest = onDismiss) {
        Surface(
            shape = RoundedCornerShape(24.dp),
            color = SnapCamColors.SurfaceWhite,
            border = BorderStroke(1.dp, SnapCamColors.SlateBorder)
        ) {
            Column(
                modifier = Modifier.padding(20.dp),
                verticalArrangement = Arrangement.spacedBy(12.dp)
            ) {
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(10.dp)
                ) {
                    Box(
                        modifier = Modifier
                            .size(40.dp)
                            .clip(CircleShape)
                            .background(SnapCamColors.AmberTint)
                            .border(1.dp, SnapCamColors.AmberBorder, CircleShape),
                        contentAlignment = Alignment.Center
                    ) {
                        Icon(
                            imageVector = IconsaxOutline.Usb,
                            contentDescription = null,
                            tint = SnapCamColors.AmberAccent,
                            modifier = Modifier.size(20.dp)
                        )
                    }
                    Text("راهنمای اتصال USB", style = MaterialTheme.typography.titleLarge)
                }
                Text(
                    text = "حالت اتصال مستقیم با کابل USB در نسخه بعدی (به‌زودی) فعال می‌شود. در حال حاضر تنها روش فعال و آماده استفاده، اتصال از طریق وای‌فای محلی (LAN) است.",
                    style = MaterialTheme.typography.bodyMedium
                )
                Button(
                    onClick = onDismiss,
                    modifier = Modifier.fillMaxWidth().height(46.dp),
                    shape = RoundedCornerShape(14.dp),
                    colors = ButtonDefaults.buttonColors(
                        containerColor = SnapCamColors.EmeraldPrimary,
                        contentColor = SnapCamColors.SurfaceWhite
                    )
                ) {
                    Text("متوجه شدم")
                }
            }
        }
    }
}

@Composable
fun SectionHeaderText(title: String, modifier: Modifier = Modifier) {
    Text(
        text = title,
        modifier = modifier.padding(horizontal = 4.dp),
        style = MaterialTheme.typography.titleSmall.copy(
            color = SnapCamColors.EmeraldDeep,
            fontWeight = FontWeight.Bold
        )
    )
}

@Composable
fun SubtleDivider(modifier: Modifier = Modifier) {
    Spacer(
        modifier = modifier
            .fillMaxWidth()
            .height(1.dp)
            .background(SnapCamColors.SlateBorder)
    )
}
