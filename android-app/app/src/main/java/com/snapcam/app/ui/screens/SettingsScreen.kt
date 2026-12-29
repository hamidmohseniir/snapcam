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
import androidx.compose.material3.LinearProgressIndicator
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
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.window.Dialog
import com.snapcam.app.BuildConfig
import com.snapcam.app.data.model.AppSettings
import com.snapcam.app.data.model.CameraLens
import com.snapcam.app.data.model.QualityPreset
import com.snapcam.app.data.model.UpdateInfo
import com.snapcam.app.data.model.UpdateUiState
import com.snapcam.app.data.model.VideoResolution
import com.snapcam.app.ui.components.CircularIconButton
import com.snapcam.app.ui.components.EmeraldSwitch
import com.snapcam.app.ui.components.LtrText
import com.snapcam.app.ui.components.SectionHeaderText
import com.snapcam.app.ui.components.SubtleDivider
import com.snapcam.app.ui.components.UsbGuideDialog
import com.snapcam.app.ui.icons.IconsaxOutline
import com.snapcam.app.ui.theme.SnapCamColors

@Composable
fun SettingsScreen(
    settings: AppSettings,
    updateState: UpdateUiState,
    onBack: () -> Unit,
    onResolutionChange: (VideoResolution) -> Unit,
    onFpsChange: (Int) -> Unit,
    onBitrateMbpsChange: (Int) -> Unit,
    onQualityPresetChange: (QualityPreset) -> Unit,
    onDefaultCameraChange: (CameraLens) -> Unit,
    onKeepAwakeChange: (Boolean) -> Unit,
    onAutoReconnectChange: (Boolean) -> Unit,
    onDimBatterySaverChange: (Boolean) -> Unit,
    onCheckUpdates: () -> Unit,
    onDownloadUpdate: (UpdateInfo) -> Unit,
    onRetryInstallUpdate: () -> Unit,
    onDismissUpdate: () -> Unit
) {
    var showUsbGuide by remember { mutableStateOf(false) }

    Column(
        modifier = Modifier
            .fillMaxSize()
            .background(SnapCamColors.CanvasLight)
            .statusBarsPadding()
            .navigationBarsPadding()
    ) {
        // 1. Top App Bar
        Surface(
            color = SnapCamColors.SurfaceWhite,
            border = BorderStroke(0.5.dp, SnapCamColors.SlateBorder)
        ) {
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .padding(horizontal = 16.dp, vertical = 12.dp),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(12.dp)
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
                    text = "تنظیمات برنامه",
                    style = MaterialTheme.typography.titleLarge
                )
            }
        }

        // 2. Scrollable Settings Body
        Column(
            modifier = Modifier
                .fillMaxSize()
                .verticalScroll(rememberScrollState())
                .padding(horizontal = 16.dp, vertical = 16.dp),
            verticalArrangement = Arrangement.spacedBy(14.dp)
        ) {
            // Section 1: Quality & Camera
            SectionHeaderText("کیفیت و دوربین")
            SettingsCard {
                SegmentedRow(
                    title = "رزولوشن پیش‌فرض",
                    options = listOf("720p", "1080p"),
                    selectedIndex = if (settings.resolution == VideoResolution.HD_720P) 0 else 1,
                    onSelect = { idx ->
                        onResolutionChange(
                            if (idx == 0) VideoResolution.HD_720P else VideoResolution.FULL_HD_1080P
                        )
                    }
                )
                SubtleDivider()
                SegmentedRow(
                    title = "نرخ فریم (FPS)",
                    options = listOf("30", "60"),
                    selectedIndex = if (settings.fps == 30) 0 else 1,
                    onSelect = { idx -> onFpsChange(if (idx == 0) 30 else 60) }
                )
                SubtleDivider()
                SegmentedRow(
                    title = "دوربین پیش‌فرض",
                    options = listOf("عقب", "جلو"),
                    selectedIndex = if (settings.defaultCamera == CameraLens.BACK) 0 else 1,
                    onSelect = { idx ->
                        onDefaultCameraChange(if (idx == 0) CameraLens.BACK else CameraLens.FRONT)
                    }
                )
                SubtleDivider()
                // Bitrate quick selector (4 / 6 / 10 Mbps)
                val currentMbps = settings.bitrateBps / 1_000_000
                val bitrateOptions = listOf(4, 6, 10)
                val selectedBitrateIdx = bitrateOptions.indexOfFirst { it == currentMbps }.let { if (it < 0) 1 else it }
                SegmentedRow(
                    title = "بیت‌ریت هدف (Mbps)",
                    options = bitrateOptions.map { "$it" },
                    selectedIndex = selectedBitrateIdx,
                    onSelect = { idx -> onBitrateMbpsChange(bitrateOptions[idx]) }
                )
                SubtleDivider()
                // Quality Preset
                val presets = QualityPreset.entries
                SegmentedRow(
                    title = "حالت کدگذاری",
                    options = presets.map { it.persianLabel },
                    selectedIndex = presets.indexOf(settings.qualityPreset).coerceAtLeast(0),
                    onSelect = { idx -> onQualityPresetChange(presets[idx]) }
                )
            }

            // Section 2: Streaming & Battery
            SectionHeaderText("پخش و مصرف باتری")
            SettingsCard {
                SwitchRow(
                    title = "روشن ماندن صفحه",
                    subtitle = "جلوگیری از خاموش شدن نمایشگر هنگام پخش زنده",
                    checked = settings.keepScreenAwake,
                    onCheckedChange = onKeepAwakeChange
                )
                SubtleDivider()
                SwitchRow(
                    title = "اتصال مجدد خودکار",
                    subtitle = "تلاش دوباره در صورت قطع موقت وای‌فای",
                    checked = settings.autoReconnect,
                    onCheckedChange = onAutoReconnectChange
                )
                SubtleDivider()
                SwitchRow(
                    title = "حالت کم‌نور ذخیره باتری",
                    subtitle = "کاهش روشنایی صفحه هنگام استفاده طولانی",
                    checked = settings.dimBatterySaver,
                    onCheckedChange = onDimBatterySaverChange
                )
            }

            // Section 3: Connection & About / Updater
            SectionHeaderText("اتصال و راهنما")
            SettingsCard {
                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .clickable { showUsbGuide = true }
                        .padding(14.dp),
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(12.dp)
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
                    Column(modifier = Modifier.weight(1f)) {
                        Text(
                            text = "راهنمای اتصال با کابل USB",
                            style = MaterialTheme.typography.titleMedium
                        )
                        Text(
                            text = "وضعیت پشتیبانی در نسخه‌های آینده",
                            style = MaterialTheme.typography.bodySmall
                        )
                    }
                    Icon(
                        imageVector = IconsaxOutline.ArrowLeftChevron,
                        contentDescription = null,
                        tint = SnapCamColors.TextMuted,
                        modifier = Modifier.size(18.dp)
                    )
                }

                SubtleDivider()

                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .clickable(onClick = onCheckUpdates)
                        .padding(14.dp),
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(12.dp)
                ) {
                    Box(
                        modifier = Modifier
                            .size(40.dp)
                            .clip(CircleShape)
                            .background(SnapCamColors.EmeraldTint)
                            .border(1.dp, SnapCamColors.EmeraldBorder, CircleShape),
                        contentAlignment = Alignment.Center
                    ) {
                        Icon(
                            imageVector = IconsaxOutline.InfoCircle,
                            contentDescription = null,
                            tint = SnapCamColors.EmeraldDeep,
                            modifier = Modifier.size(20.dp)
                        )
                    }
                    Column(modifier = Modifier.weight(1f)) {
                        Text(
                            text = "درباره SnapCam و بررسی آپدیت",
                            style = MaterialTheme.typography.titleMedium
                        )
                        Text(
                            text = "دریافت نسخه جدید از GitHub با بررسی SHA-256",
                            style = MaterialTheme.typography.bodySmall
                        )
                    }
                    Surface(
                        shape = CircleShape,
                        color = SnapCamColors.CanvasLight,
                        border = BorderStroke(1.dp, SnapCamColors.SlateBorder)
                    ) {
                        LtrText(
                            text = "v${BuildConfig.VERSION_NAME}",
                            modifier = Modifier.padding(horizontal = 10.dp, vertical = 4.dp),
                            color = SnapCamColors.TextSecondary,
                            fontSize = 12.sp,
                            monospace = true
                        )
                    }
                }
            }

            Spacer(modifier = Modifier.height(6.dp))
            Text(
                text = "تمامی تنظیمات بلافاصله ذخیره می‌شوند.",
                modifier = Modifier.fillMaxWidth(),
                style = MaterialTheme.typography.bodySmall,
                textAlign = TextAlign.Center
            )
            Spacer(modifier = Modifier.height(20.dp))
        }
    }

    if (showUsbGuide) {
        UsbGuideDialog(onDismiss = { showUsbGuide = false })
    }

    if (updateState !is UpdateUiState.Idle) {
        UpdateStatusDialog(
            state = updateState,
            onDownload = onDownloadUpdate,
            onRetryInstall = onRetryInstallUpdate,
            onDismiss = onDismissUpdate
        )
    }
}

@Composable
private fun SettingsCard(content: @Composable () -> Unit) {
    Surface(
        modifier = Modifier.fillMaxWidth(),
        shape = RoundedCornerShape(20.dp),
        color = SnapCamColors.SurfaceWhite,
        border = BorderStroke(1.dp, SnapCamColors.SlateBorder)
    ) {
        Column(modifier = Modifier.fillMaxWidth()) {
            content()
        }
    }
}

@Composable
private fun SegmentedRow(
    title: String,
    options: List<String>,
    selectedIndex: Int,
    onSelect: (Int) -> Unit
) {
    Row(
        modifier = Modifier
            .fillMaxWidth()
            .padding(horizontal = 14.dp, vertical = 12.dp),
        horizontalArrangement = Arrangement.SpaceBetween,
        verticalAlignment = Alignment.CenterVertically
    ) {
        Text(
            text = title,
            style = MaterialTheme.typography.titleMedium.copy(fontSize = 14.sp),
            modifier = Modifier.weight(1f)
        )
        Surface(
            shape = RoundedCornerShape(12.dp),
            color = SnapCamColors.CanvasLight,
            border = BorderStroke(1.dp, SnapCamColors.SlateBorder)
        ) {
            Row(modifier = Modifier.padding(3.dp)) {
                options.forEachIndexed { idx, label ->
                    val selected = idx == selectedIndex
                    Surface(
                        onClick = { onSelect(idx) },
                        shape = RoundedCornerShape(9.dp),
                        color = if (selected) SnapCamColors.EmeraldTint else Color.Transparent,
                        border = if (selected) BorderStroke(1.dp, SnapCamColors.EmeraldBorder) else null
                    ) {
                        Text(
                            text = label,
                            modifier = Modifier.padding(horizontal = 10.dp, vertical = 6.dp),
                            style = MaterialTheme.typography.labelMedium.copy(
                                color = if (selected) SnapCamColors.EmeraldDeep else SnapCamColors.TextSecondary,
                                fontWeight = if (selected) FontWeight.Bold else FontWeight.Medium,
                                fontSize = 12.sp
                            )
                        )
                    }
                }
            }
        }
    }
}

@Composable
private fun SwitchRow(
    title: String,
    subtitle: String,
    checked: Boolean,
    onCheckedChange: (Boolean) -> Unit
) {
    Row(
        modifier = Modifier
            .fillMaxWidth()
            .clickable { onCheckedChange(!checked) }
            .padding(horizontal = 14.dp, vertical = 12.dp),
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(12.dp)
    ) {
        Column(modifier = Modifier.weight(1f)) {
            Text(text = title, style = MaterialTheme.typography.titleMedium.copy(fontSize = 14.sp))
            Spacer(modifier = Modifier.height(2.dp))
            Text(text = subtitle, style = MaterialTheme.typography.bodySmall)
        }
        EmeraldSwitch(checked = checked, onCheckedChange = onCheckedChange)
    }
}

@Composable
private fun UpdateStatusDialog(
    state: UpdateUiState,
    onDownload: (UpdateInfo) -> Unit,
    onRetryInstall: () -> Unit,
    onDismiss: () -> Unit
) {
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
                Text("بررسی نسخه جدید SnapCam", style = MaterialTheme.typography.titleLarge)

                when (state) {
                    is UpdateUiState.Checking -> {
                        Text("در حال بررسی انتشارهای android-v* در GitHub…", style = MaterialTheme.typography.bodyMedium)
                        LinearProgressIndicator(
                            modifier = Modifier.fillMaxWidth(),
                            color = SnapCamColors.EmeraldPrimary,
                            trackColor = SnapCamColors.EmeraldTint
                        )
                    }
                    is UpdateUiState.UpToDate -> {
                        Text(
                            "شما از آخرین نسخه اندروید (v${BuildConfig.VERSION_NAME}) استفاده می‌کنید.",
                            style = MaterialTheme.typography.bodyMedium
                        )
                        Button(
                            onClick = onDismiss,
                            modifier = Modifier.fillMaxWidth(),
                            colors = ButtonDefaults.buttonColors(containerColor = SnapCamColors.EmeraldPrimary)
                        ) { Text("بستن") }
                    }
                    is UpdateUiState.Available -> {
                        Text(
                            "نسخه جدید v${state.info.versionName} در دسترس است.",
                            style = MaterialTheme.typography.bodyMedium
                        )
                        Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                            Button(
                                onClick = { onDownload(state.info) },
                                modifier = Modifier.weight(1f),
                                colors = ButtonDefaults.buttonColors(containerColor = SnapCamColors.EmeraldPrimary)
                            ) { Text("دانلود و نصب") }
                            Button(
                                onClick = onDismiss,
                                modifier = Modifier.weight(0.7f),
                                colors = ButtonDefaults.buttonColors(
                                    containerColor = SnapCamColors.CanvasLight,
                                    contentColor = SnapCamColors.TextSecondary
                                )
                            ) { Text("بعداً") }
                        }
                    }
                    is UpdateUiState.Downloading -> {
                        Text("در حال دانلود و بررسی امنیتی (${state.progressPercent}٪)…", style = MaterialTheme.typography.bodyMedium)
                        LinearProgressIndicator(
                            progress = { state.progressPercent / 100f },
                            modifier = Modifier.fillMaxWidth(),
                            color = SnapCamColors.EmeraldPrimary,
                            trackColor = SnapCamColors.EmeraldTint
                        )
                    }
                    is UpdateUiState.Verifying -> {
                        Text("در حال تطبیق هش SHA-256…", style = MaterialTheme.typography.bodyMedium)
                    }
                    is UpdateUiState.ReadyToInstall -> {
                        Text(
                            "فایل نسخه v${state.versionName} با موفقیت تأیید شد و آماده نصب است.",
                            style = MaterialTheme.typography.bodyMedium
                        )
                        Button(
                            onClick = onRetryInstall,
                            modifier = Modifier.fillMaxWidth(),
                            colors = ButtonDefaults.buttonColors(containerColor = SnapCamColors.EmeraldPrimary)
                        ) { Text("باز کردن نصب‌کننده") }
                    }
                    is UpdateUiState.Error -> {
                        Text(
                            state.messagePersian,
                            style = MaterialTheme.typography.bodyMedium.copy(color = SnapCamColors.RoseDanger)
                        )
                        Button(
                            onClick = onDismiss,
                            modifier = Modifier.fillMaxWidth(),
                            colors = ButtonDefaults.buttonColors(containerColor = SnapCamColors.EmeraldPrimary)
                        ) { Text("بستن") }
                    }
                    UpdateUiState.Idle -> Unit
                }
            }
        }
    }
}
