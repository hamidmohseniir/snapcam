package com.snapcam.app.ui.screens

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
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.snapcam.app.data.model.ConnectionMode
import com.snapcam.app.data.model.LastConnectedTarget
import com.snapcam.app.ui.components.CircularIconButton
import com.snapcam.app.ui.components.EmeraldErrorBanner
import com.snapcam.app.ui.components.LtrText
import com.snapcam.app.ui.components.ManualConnectDialog
import com.snapcam.app.ui.components.SnapCamBrandBadge
import com.snapcam.app.ui.icons.IconsaxOutline
import com.snapcam.app.ui.theme.SnapCamColors

@Composable
fun HomeScreen(
    selectedMode: ConnectionMode,
    lastTarget: LastConnectedTarget?,
    errorBanner: String?,
    onSelectMode: (ConnectionMode) -> Unit,
    onOpenSettings: () -> Unit,
    onScanQrClick: () -> Unit,
    onQuickReconnect: () -> Unit,
    onManualConnect: (host: String, port: String, token: String, name: String) -> String?,
    onDismissError: () -> Unit
) {
    var showManualDialog by remember { mutableStateOf(false) }

    Column(
        modifier = Modifier
            .fillMaxSize()
            .background(SnapCamColors.CanvasLight)
            .statusBarsPadding()
            .navigationBarsPadding()
            .verticalScroll(rememberScrollState())
            .padding(horizontal = 20.dp, vertical = 14.dp)
    ) {
        // 1. Top App Bar
        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.SpaceBetween,
            verticalAlignment = Alignment.CenterVertically
        ) {
            Row(
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(10.dp)
            ) {
                SnapCamBrandBadge(size = 44.dp, cornerRadius = 14.dp)
                Column {
                    Text(
                        text = "اسنپ‌کم",
                        style = MaterialTheme.typography.titleLarge.copy(fontSize = 18.sp)
                    )
                    Text(
                        text = "دوربین مجازی",
                        style = MaterialTheme.typography.bodySmall
                    )
                }
            }

            CircularIconButton(onClick = onOpenSettings) {
                Icon(
                    imageVector = IconsaxOutline.Setting,
                    contentDescription = "تنظیمات",
                    tint = SnapCamColors.TextSecondary,
                    modifier = Modifier.size(21.dp)
                )
            }
        }

        if (errorBanner != null) {
            Spacer(modifier = Modifier.height(14.dp))
            EmeraldErrorBanner(message = errorBanner, onDismiss = onDismissError)
        }

        Spacer(modifier = Modifier.height(26.dp))

        // 2. Greeting Block
        Text(
            text = "آمادهٔ اتصال به کامپیوتر",
            style = MaterialTheme.typography.headlineLarge
        )
        Spacer(modifier = Modifier.height(6.dp))
        Text(
            text = "روش اتصال را انتخاب کنید و کد QR روی ویندوز را اسکن نمایید.",
            style = MaterialTheme.typography.bodyLarge
        )

        Spacer(modifier = Modifier.height(24.dp))

        // 3. Connection Mode Cards (Wi-Fi active; USB & Internet honestly labeled به‌زودی)
        Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
            ConnectionModeCard(
                icon = IconsaxOutline.Wifi,
                iconTint = SnapCamColors.EmeraldDeep,
                iconBg = SnapCamColors.EmeraldTint,
                iconBorder = SnapCamColors.EmeraldBorder,
                title = "وای‌فای محلی (پیشنهادی)",
                description = "سریع، بدون سیم و مناسب شبکه خانگی یا محل کار",
                isSelected = selectedMode == ConnectionMode.WIFI,
                comingSoon = false,
                onClick = { onSelectMode(ConnectionMode.WIFI) }
            )

            ConnectionModeCard(
                icon = IconsaxOutline.Usb,
                iconTint = SnapCamColors.AmberAccent,
                iconBg = SnapCamColors.AmberTint,
                iconBorder = SnapCamColors.AmberBorder,
                title = "کابل USB",
                description = "پایدارترین اتصال با کمترین تأخیر ممکن",
                isSelected = false,
                comingSoon = true,
                onClick = {}
            )

            ConnectionModeCard(
                icon = IconsaxOutline.Global,
                iconTint = SnapCamColors.EmeraldPrimary,
                iconBg = SnapCamColors.EmeraldTint,
                iconBorder = SnapCamColors.EmeraldBorder,
                title = "اینترنت راه دور",
                description = "اتصال از طریق کد اتاق در شبکه‌های مختلف",
                isSelected = false,
                comingSoon = true,
                onClick = {}
            )
        }

        Spacer(modifier = Modifier.height(22.dp))

        // 4. Recent PC Quick-Reconnect Card (ONLY shown if a real PC was previously connected!)
        if (lastTarget != null) {
            Surface(
                modifier = Modifier.fillMaxWidth(),
                shape = RoundedCornerShape(20.dp),
                color = SnapCamColors.EmeraldTint,
                border = BorderStroke(1.dp, SnapCamColors.EmeraldBorder)
            ) {
                Row(
                    modifier = Modifier.padding(14.dp),
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(12.dp)
                ) {
                    Box(
                        modifier = Modifier
                            .size(44.dp)
                            .clip(CircleShape)
                            .background(SnapCamColors.SurfaceWhite)
                            .border(1.dp, SnapCamColors.EmeraldBorder, CircleShape),
                        contentAlignment = Alignment.Center
                    ) {
                        Icon(
                            imageVector = IconsaxOutline.Monitor,
                            contentDescription = null,
                            tint = SnapCamColors.EmeraldDeep,
                            modifier = Modifier.size(21.dp)
                        )
                    }

                    Column(
                        modifier = Modifier.weight(1f),
                        verticalArrangement = Arrangement.spacedBy(2.dp)
                    ) {
                        Text(
                            text = "آخرین اتصال",
                            style = MaterialTheme.typography.bodySmall.copy(color = SnapCamColors.EmeraldDeep)
                        )
                        LtrText(
                            text = lastTarget.name,
                            color = SnapCamColors.TextPrimary,
                            fontWeight = FontWeight.Bold,
                            fontSize = 14.sp
                        )
                        LtrText(
                            text = "${lastTarget.host}:${lastTarget.port} · Wi-Fi",
                            color = SnapCamColors.TextSecondary,
                            fontWeight = FontWeight.Normal,
                            fontSize = 12.sp,
                            monospace = true
                        )
                    }

                    Surface(
                        onClick = onQuickReconnect,
                        shape = RoundedCornerShape(12.dp),
                        color = SnapCamColors.SurfaceWhite,
                        border = BorderStroke(1.dp, SnapCamColors.EmeraldBorder)
                    ) {
                        Text(
                            text = "اتصال سریع",
                            modifier = Modifier.padding(horizontal = 12.dp, vertical = 8.dp),
                            style = MaterialTheme.typography.labelMedium.copy(
                                color = SnapCamColors.EmeraldDeep,
                                fontWeight = FontWeight.Bold
                            )
                        )
                    }
                }
            }
        }

        Spacer(modifier = Modifier.weight(1f, fill = true))
        Spacer(modifier = Modifier.height(24.dp))

        // 5. Primary CTA & Manual Entry Link
        Button(
            onClick = onScanQrClick,
            modifier = Modifier
                .fillMaxWidth()
                .height(54.dp),
            shape = RoundedCornerShape(16.dp),
            colors = ButtonDefaults.buttonColors(
                containerColor = SnapCamColors.EmeraldPrimary,
                contentColor = SnapCamColors.SurfaceWhite
            )
        ) {
            Row(
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(10.dp)
            ) {
                Icon(
                    imageVector = IconsaxOutline.ScanBarcode,
                    contentDescription = null,
                    tint = SnapCamColors.SurfaceWhite,
                    modifier = Modifier.size(20.dp)
                )
                Text(
                    text = "اسکن QR و اتصال",
                    style = MaterialTheme.typography.labelLarge.copy(color = SnapCamColors.SurfaceWhite)
                )
            }
        }

        Spacer(modifier = Modifier.height(10.dp))

        Box(
            modifier = Modifier
                .fillMaxWidth()
                .clip(RoundedCornerShape(12.dp))
                .clickable { showManualDialog = true }
                .padding(vertical = 8.dp),
            contentAlignment = Alignment.Center
        ) {
            Text(
                text = "ورود دستی کد اتاق یا آدرس IP",
                style = MaterialTheme.typography.bodyMedium.copy(
                    color = SnapCamColors.TextSecondary,
                    fontWeight = FontWeight.Medium
                )
            )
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

@Composable
private fun ConnectionModeCard(
    icon: ImageVector,
    iconTint: Color,
    iconBg: Color,
    iconBorder: Color,
    title: String,
    description: String,
    isSelected: Boolean,
    comingSoon: Boolean,
    onClick: () -> Unit
) {
    val borderColor = if (isSelected) SnapCamColors.EmeraldPrimary else SnapCamColors.SlateBorder
    val borderWidth = if (isSelected) 2.dp else 1.dp

    Surface(
        modifier = Modifier
            .fillMaxWidth()
            .then(
                if (!comingSoon) Modifier.clickable(onClick = onClick) else Modifier
            ),
        shape = RoundedCornerShape(20.dp),
        color = SnapCamColors.SurfaceWhite,
        border = BorderStroke(borderWidth, borderColor)
    ) {
        Row(
            modifier = Modifier.padding(14.dp),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(12.dp)
        ) {
            Box(
                modifier = Modifier
                    .size(46.dp)
                    .clip(CircleShape)
                    .background(iconBg)
                    .border(1.dp, iconBorder, CircleShape),
                contentAlignment = Alignment.Center
            ) {
                Icon(
                    imageVector = icon,
                    contentDescription = null,
                    tint = iconTint,
                    modifier = Modifier.size(22.dp)
                )
            }

            Column(
                modifier = Modifier.weight(1f),
                verticalArrangement = Arrangement.spacedBy(3.dp)
            ) {
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    Text(
                        text = title,
                        style = MaterialTheme.typography.titleMedium.copy(
                            color = if (comingSoon) SnapCamColors.TextSecondary else SnapCamColors.TextPrimary
                        )
                    )
                    if (comingSoon) {
                        Surface(
                            shape = CircleShape,
                            color = SnapCamColors.CanvasLight,
                            border = BorderStroke(1.dp, SnapCamColors.SlateBorder)
                        ) {
                            Text(
                                text = "به‌زودی",
                                modifier = Modifier.padding(horizontal = 8.dp, vertical = 2.dp),
                                style = MaterialTheme.typography.labelSmall.copy(
                                    color = SnapCamColors.TextMuted,
                                    fontWeight = FontWeight.SemiBold
                                )
                            )
                        }
                    }
                }
                Text(
                    text = description,
                    style = MaterialTheme.typography.bodySmall.copy(
                        color = if (comingSoon) SnapCamColors.TextMuted else SnapCamColors.TextSecondary
                    )
                )
            }

            // Radio / Selected Check
            if (!comingSoon) {
                if (isSelected) {
                    Box(
                        modifier = Modifier
                            .size(26.dp)
                            .clip(CircleShape)
                            .background(SnapCamColors.EmeraldPrimary),
                        contentAlignment = Alignment.Center
                    ) {
                        Icon(
                            imageVector = IconsaxOutline.Tick,
                            contentDescription = "انتخاب شده",
                            tint = SnapCamColors.SurfaceWhite,
                            modifier = Modifier.size(15.dp)
                        )
                    }
                } else {
                    Box(
                        modifier = Modifier
                            .size(26.dp)
                            .clip(CircleShape)
                            .border(1.5.dp, SnapCamColors.SlateBorder, CircleShape)
                    )
                }
            }
        }
    }
}
