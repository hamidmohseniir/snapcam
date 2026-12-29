package com.snapcam.app.ui.screens

import android.Manifest
import android.content.Intent
import android.content.pm.PackageManager
import android.net.Uri
import android.os.Build
import android.provider.Settings
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.layout.navigationBarsPadding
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
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.core.app.ActivityCompat
import androidx.core.content.ContextCompat
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.LifecycleEventObserver
import androidx.lifecycle.compose.LocalLifecycleOwner
import com.snapcam.app.MainActivity
import com.snapcam.app.ui.components.EmeraldSwitch
import com.snapcam.app.ui.components.OnboardingPhoneLaptopIllustration
import com.snapcam.app.ui.components.SnapCamBrandBadge
import com.snapcam.app.ui.icons.IconsaxOutline
import com.snapcam.app.ui.theme.SnapCamColors

@Composable
fun OnboardingScreen(
    onContinue: () -> Unit
) {
    val context = LocalContext.current
    val activity = context as? MainActivity
    val lifecycleOwner = LocalLifecycleOwner.current

    fun checkCameraGranted(): Boolean =
        ContextCompat.checkSelfPermission(context, Manifest.permission.CAMERA) == PackageManager.PERMISSION_GRANTED

    fun checkNotifGranted(): Boolean =
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
            ContextCompat.checkSelfPermission(context, Manifest.permission.POST_NOTIFICATIONS) == PackageManager.PERMISSION_GRANTED
        } else {
            true
        }

    var cameraGranted by remember { mutableStateOf(checkCameraGranted()) }
    var notifGranted by remember { mutableStateOf(checkNotifGranted()) }
    var wifiLanEnabled by remember { mutableStateOf(true) }
    var cameraPermanentlyDenied by remember { mutableStateOf(false) }

    val cameraLauncher = rememberLauncherForActivityResult(
        contract = ActivityResultContracts.RequestPermission()
    ) { granted ->
        cameraGranted = granted
        if (!granted && activity != null) {
            cameraPermanentlyDenied = !ActivityCompat.shouldShowRequestPermissionRationale(
                activity,
                Manifest.permission.CAMERA
            )
        } else {
            cameraPermanentlyDenied = false
        }
    }

    val notifLauncher = rememberLauncherForActivityResult(
        contract = ActivityResultContracts.RequestPermission()
    ) { granted ->
        notifGranted = granted
    }

    DisposableEffect(lifecycleOwner) {
        val observer = LifecycleEventObserver { _, event ->
            if (event == Lifecycle.Event.ON_RESUME) {
                cameraGranted = checkCameraGranted()
                notifGranted = checkNotifGranted()
                if (cameraGranted) cameraPermanentlyDenied = false
            }
        }
        lifecycleOwner.lifecycle.addObserver(observer)
        onDispose { lifecycleOwner.lifecycle.removeObserver(observer) }
    }

    fun openAppSettings() {
        val intent = Intent(
            Settings.ACTION_APPLICATION_DETAILS_SETTINGS,
            Uri.fromParts("package", context.packageName, null)
        )
        context.startActivity(intent)
    }

    Column(
        modifier = Modifier
            .fillMaxSize()
            .background(SnapCamColors.CanvasLight)
            .statusBarsPadding()
            .navigationBarsPadding()
            .verticalScroll(rememberScrollState())
            .padding(horizontal = 20.dp, vertical = 14.dp),
        horizontalAlignment = Alignment.CenterHorizontally
    ) {
        // 1. Top Brand Chip
        Surface(
            shape = CircleShape,
            color = SnapCamColors.EmeraldTint,
            border = BorderStroke(1.dp, SnapCamColors.EmeraldBorder)
        ) {
            Row(
                modifier = Modifier.padding(horizontal = 12.dp, vertical = 6.dp),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(8.dp)
            ) {
                SnapCamBrandBadge(size = 24.dp, cornerRadius = 8.dp)
                Text(
                    text = "SnapCam",
                    style = MaterialTheme.typography.titleSmall.copy(
                        color = SnapCamColors.EmeraldDeep,
                        fontWeight = FontWeight.Bold,
                        fontSize = 14.sp
                    )
                )
            }
        }

        Spacer(modifier = Modifier.height(22.dp))

        // 2. Emerald Minimalist Phone -> Laptop Illustration
        OnboardingPhoneLaptopIllustration()

        Spacer(modifier = Modifier.height(22.dp))

        // 3. Headline & Intro
        Text(
            text = "گوشی شما، وب‌کم باکیفیت کامپیوتر",
            style = MaterialTheme.typography.headlineLarge,
            textAlign = TextAlign.Center
        )
        Spacer(modifier = Modifier.height(8.dp))
        Text(
            text = "برای شروع، کافی است مجوزهای مورد نیاز را در یک قدم فعال کنید.",
            style = MaterialTheme.typography.bodyLarge,
            textAlign = TextAlign.Center
        )

        Spacer(modifier = Modifier.height(22.dp))

        // 4. Permission Cards
        Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
            // Card 1: Camera (Required)
            PermissionCard(
                icon = IconsaxOutline.Camera,
                iconTint = if (cameraGranted) SnapCamColors.EmeraldDeep else SnapCamColors.EmeraldPrimary,
                iconBg = SnapCamColors.EmeraldTint,
                iconBorder = SnapCamColors.EmeraldBorder,
                title = "دوربین",
                badgeText = "ضروری",
                badgeIsRequired = true,
                description = if (cameraPermanentlyDenied) {
                    "مجوز دوربین مسدود شده است. برای فعال‌سازی وارد تنظیمات برنامه شوید."
                } else {
                    "برای اسکن کد QR و ارسال تصویر زنده به کامپیوتر."
                },
                cardBorderColor = if (cameraGranted) SnapCamColors.EmeraldPrimary else SnapCamColors.EmeraldBorder,
                trailingContent = {
                    when {
                        cameraGranted -> {
                            Box(
                                modifier = Modifier
                                    .size(34.dp)
                                    .clip(CircleShape)
                                    .background(SnapCamColors.EmeraldTint)
                                    .border(1.dp, SnapCamColors.EmeraldBorder, CircleShape),
                                contentAlignment = Alignment.Center
                            ) {
                                Icon(
                                    imageVector = IconsaxOutline.Tick,
                                    contentDescription = "فعال",
                                    tint = SnapCamColors.EmeraldDeep,
                                    modifier = Modifier.size(18.dp)
                                )
                            }
                        }
                        cameraPermanentlyDenied -> {
                            Button(
                                onClick = ::openAppSettings,
                                shape = RoundedCornerShape(12.dp),
                                colors = ButtonDefaults.buttonColors(
                                    containerColor = SnapCamColors.RoseDanger,
                                    contentColor = SnapCamColors.SurfaceWhite
                                ),
                                contentPadding = androidx.compose.foundation.layout.PaddingValues(
                                    horizontal = 12.dp,
                                    vertical = 6.dp
                                ),
                                modifier = Modifier.height(34.dp)
                            ) {
                                Text("تنظیمات", fontSize = 12.sp, fontWeight = FontWeight.SemiBold)
                            }
                        }
                        else -> {
                            Button(
                                onClick = { cameraLauncher.launch(Manifest.permission.CAMERA) },
                                shape = RoundedCornerShape(12.dp),
                                colors = ButtonDefaults.buttonColors(
                                    containerColor = SnapCamColors.EmeraldPrimary,
                                    contentColor = SnapCamColors.SurfaceWhite
                                ),
                                contentPadding = androidx.compose.foundation.layout.PaddingValues(
                                    horizontal = 14.dp,
                                    vertical = 6.dp
                                ),
                                modifier = Modifier.height(34.dp)
                            ) {
                                Text("فعال‌سازی", fontSize = 12.sp, fontWeight = FontWeight.SemiBold)
                            }
                        }
                    }
                }
            )

            // Card 2: Local Wi-Fi (Optional toggle)
            PermissionCard(
                icon = IconsaxOutline.Wifi,
                iconTint = SnapCamColors.EmeraldPrimary,
                iconBg = SnapCamColors.EmeraldTint,
                iconBorder = SnapCamColors.EmeraldBorder,
                title = "شبکه محلی (Wi-Fi)",
                badgeText = "اختیاری",
                badgeIsRequired = false,
                description = "برای پیدا کردن سریع کامپیوتر روی وای‌فای خانگی.",
                cardBorderColor = SnapCamColors.SlateBorder,
                trailingContent = {
                    EmeraldSwitch(
                        checked = wifiLanEnabled,
                        onCheckedChange = { wifiLanEnabled = it }
                    )
                }
            )

            // Card 3: Notifications (Optional, runtime API 33+)
            PermissionCard(
                icon = IconsaxOutline.Notification,
                iconTint = if (notifGranted) SnapCamColors.EmeraldDeep else SnapCamColors.TextSecondary,
                iconBg = if (notifGranted) SnapCamColors.EmeraldTint else SnapCamColors.CanvasLight,
                iconBorder = if (notifGranted) SnapCamColors.EmeraldBorder else SnapCamColors.SlateBorder,
                title = "اعلان‌های وضعیت",
                badgeText = "اختیاری",
                badgeIsRequired = false,
                description = "نمایش وضعیت پخش زنده و قطع سریع از نوار اعلان.",
                cardBorderColor = SnapCamColors.SlateBorder,
                trailingContent = {
                    EmeraldSwitch(
                        checked = notifGranted,
                        onCheckedChange = { wantOn ->
                            if (wantOn && Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU && !notifGranted) {
                                notifLauncher.launch(Manifest.permission.POST_NOTIFICATIONS)
                            } else {
                                notifGranted = wantOn
                            }
                        }
                    )
                }
            )
        }

        Spacer(modifier = Modifier.weight(1f, fill = true))
        Spacer(modifier = Modifier.height(24.dp))

        // 5. Primary CTA
        Button(
            onClick = {
                if (!cameraGranted) {
                    if (cameraPermanentlyDenied) {
                        openAppSettings()
                    } else {
                        cameraLauncher.launch(Manifest.permission.CAMERA)
                    }
                } else {
                    onContinue()
                }
            },
            modifier = Modifier
                .fillMaxWidth()
                .height(54.dp),
            shape = RoundedCornerShape(16.dp),
            colors = ButtonDefaults.buttonColors(
                containerColor = SnapCamColors.EmeraldPrimary,
                contentColor = SnapCamColors.SurfaceWhite
            )
        ) {
            Text(
                text = if (cameraGranted) "ادامه و شروع" else "فعال‌سازی دوربین و ادامه",
                style = MaterialTheme.typography.labelLarge.copy(color = SnapCamColors.SurfaceWhite)
            )
        }

        Spacer(modifier = Modifier.height(10.dp))
        Text(
            text = "تصاویر شما فقط به‌صورت مستقیم به کامپیوتر خودتان ارسال می‌شوند.",
            style = MaterialTheme.typography.bodySmall,
            textAlign = TextAlign.Center
        )
    }
}

@Composable
private fun PermissionCard(
    icon: ImageVector,
    iconTint: androidx.compose.ui.graphics.Color,
    iconBg: androidx.compose.ui.graphics.Color,
    iconBorder: androidx.compose.ui.graphics.Color,
    title: String,
    badgeText: String,
    badgeIsRequired: Boolean,
    description: String,
    cardBorderColor: androidx.compose.ui.graphics.Color,
    trailingContent: @Composable () -> Unit
) {
    Surface(
        modifier = Modifier.fillMaxWidth(),
        shape = RoundedCornerShape(20.dp),
        color = SnapCamColors.SurfaceWhite,
        border = BorderStroke(1.dp, cardBorderColor)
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
                    horizontalArrangement = Arrangement.spacedBy(6.dp)
                ) {
                    Text(
                        text = title,
                        style = MaterialTheme.typography.titleMedium
                    )
                    Surface(
                        shape = CircleShape,
                        color = if (badgeIsRequired) SnapCamColors.EmeraldTint else SnapCamColors.CanvasLight,
                        border = BorderStroke(
                            1.dp,
                            if (badgeIsRequired) SnapCamColors.EmeraldBorder else SnapCamColors.SlateBorder
                        )
                    ) {
                        Text(
                            text = badgeText,
                            modifier = Modifier.padding(horizontal = 8.dp, vertical = 2.dp),
                            style = MaterialTheme.typography.labelSmall.copy(
                                color = if (badgeIsRequired) SnapCamColors.EmeraldDeep else SnapCamColors.TextMuted
                            )
                        )
                    }
                }
                Text(
                    text = description,
                    style = MaterialTheme.typography.bodySmall.copy(color = SnapCamColors.TextSecondary)
                )
            }

            trailingContent()
        }
    }
}
