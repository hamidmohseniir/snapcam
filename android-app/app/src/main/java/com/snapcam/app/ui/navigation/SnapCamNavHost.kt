package com.snapcam.app.ui.navigation

import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.navigation.compose.NavHost
import androidx.navigation.compose.currentBackStackEntryAsState
import androidx.navigation.compose.composable
import androidx.navigation.compose.rememberNavController
import com.snapcam.app.ui.screens.HomeScreen
import com.snapcam.app.ui.screens.LiveStreamScreen
import com.snapcam.app.ui.screens.OnboardingScreen
import com.snapcam.app.ui.screens.QrScannerScreen
import com.snapcam.app.ui.screens.SettingsScreen
import com.snapcam.app.data.model.ConnectionState
import com.snapcam.app.viewmodel.MainViewModel

object SnapCamRoutes {
    const val ONBOARDING = "onboarding"
    const val HOME = "home"
    const val QR_SCANNER = "qr_scanner"
    const val LIVE_STREAM = "live_stream"
    const val SETTINGS = "settings"
}

@Composable
fun SnapCamNavHost(viewModel: MainViewModel) {
    val navController = rememberNavController()
    val settings by viewModel.settings.collectAsState()
    val selectedMode by viewModel.selectedMode.collectAsState()
    val connectionState by viewModel.connectionState.collectAsState()
    val activeTarget by viewModel.activeTarget.collectAsState()
    val telemetry by viewModel.telemetry.collectAsState()
    val isPaused by viewModel.isPaused.collectAsState()
    val isTorchOn by viewModel.isTorchOn.collectAsState()
    val isTorchAvailable by viewModel.isTorchAvailable.collectAsState()
    val rotationDegrees by viewModel.rotationDegrees.collectAsState()
    val isMirrored by viewModel.isMirrored.collectAsState()
    val errorBanner by viewModel.uiErrorBanner.collectAsState()
    val updateState by viewModel.updateState.collectAsState()

    val startRoute = if (settings.onboardingCompleted) SnapCamRoutes.HOME else SnapCamRoutes.ONBOARDING

    // Windows-side disconnect (or heartbeat loss with no target) ends the
    // session: leave the live screen and return home automatically.
    val currentRoute = navController.currentBackStackEntryAsState().value?.destination?.route
    LaunchedEffect(connectionState, activeTarget, currentRoute) {
        if (currentRoute == SnapCamRoutes.LIVE_STREAM &&
            connectionState is ConnectionState.Idle && activeTarget == null
        ) {
            navController.popBackStack(SnapCamRoutes.HOME, inclusive = false)
        }
    }

    NavHost(
        navController = navController,
        startDestination = startRoute
    ) {
        composable(SnapCamRoutes.ONBOARDING) {
            OnboardingScreen(
                onContinue = {
                    viewModel.completeOnboarding()
                    navController.navigate(SnapCamRoutes.HOME) {
                        popUpTo(SnapCamRoutes.ONBOARDING) { inclusive = true }
                    }
                }
            )
        }

        composable(SnapCamRoutes.HOME) {
            HomeScreen(
                selectedMode = selectedMode,
                lastTarget = settings.lastTarget,
                errorBanner = errorBanner,
                onSelectMode = viewModel::selectConnectionMode,
                onOpenSettings = { navController.navigate(SnapCamRoutes.SETTINGS) },
                onScanQrClick = { navController.navigate(SnapCamRoutes.QR_SCANNER) },
                onQuickReconnect = {
                    viewModel.reconnectLastTarget()
                    navController.navigate(SnapCamRoutes.LIVE_STREAM)
                },
                onManualConnect = { host, port, token, name ->
                    val err = viewModel.connectManually(host, port, token, name)
                    if (err == null) {
                        navController.navigate(SnapCamRoutes.LIVE_STREAM)
                    }
                    err
                },
                onDismissError = viewModel::clearErrorBanner
            )
        }

        composable(SnapCamRoutes.QR_SCANNER) {
            QrScannerScreen(
                errorBanner = errorBanner,
                onBack = { navController.popBackStack() },
                onQrDecoded = { raw ->
                    val ok = viewModel.connectFromQr(raw)
                    if (ok) {
                        navController.navigate(SnapCamRoutes.LIVE_STREAM) {
                            popUpTo(SnapCamRoutes.HOME)
                        }
                    }
                    ok
                },
                onManualConnect = { host, port, token, name ->
                    val err = viewModel.connectManually(host, port, token, name)
                    if (err == null) {
                        navController.navigate(SnapCamRoutes.LIVE_STREAM) {
                            popUpTo(SnapCamRoutes.HOME)
                        }
                    }
                    err
                },
                onDismissError = viewModel::clearErrorBanner
            )
        }

        composable(SnapCamRoutes.LIVE_STREAM) {
            LiveStreamScreen(
                connectionState = connectionState,
                activeTarget = activeTarget,
                settings = settings,
                telemetry = telemetry,
                isPaused = isPaused,
                isTorchOn = isTorchOn,
                isTorchAvailable = isTorchAvailable,
                rotationDegrees = rotationDegrees,
                isMirrored = isMirrored,
                errorBanner = errorBanner,
                onPreviewSurfaceReady = { surface ->
                    viewModel.startCameraStreamingWithSurface(surface)
                },
                onPreviewSurfaceDestroyed = {
                    viewModel.stopCameraPreviewOnly()
                },
                onTogglePause = viewModel::togglePause,
                onRotate = viewModel::cycleRotation,
                onToggleTorch = viewModel::toggleTorch,
                onSwitchCamera = viewModel::switchCamera,
                onToggleMirror = viewModel::toggleMirror,
                onDisconnect = {
                    viewModel.disconnectAndStopStreaming()
                    navController.popBackStack(SnapCamRoutes.HOME, inclusive = false)
                },
                onDismissError = viewModel::clearErrorBanner
            )
        }

        composable(SnapCamRoutes.SETTINGS) {
            SettingsScreen(
                settings = settings,
                updateState = updateState,
                onBack = { navController.popBackStack() },
                onResolutionChange = viewModel::setResolution,
                onFpsChange = viewModel::setFps,
                onBitrateMbpsChange = viewModel::setBitrateMbps,
                onQualityPresetChange = viewModel::setQualityPreset,
                onDefaultCameraChange = viewModel::setDefaultCamera,
                onKeepAwakeChange = viewModel::setKeepScreenAwake,
                onAutoReconnectChange = viewModel::setAutoReconnect,
                onDimBatterySaverChange = viewModel::setDimBatterySaver,
                onCheckUpdates = viewModel::checkForUpdates,
                onDownloadUpdate = viewModel::downloadAndInstallUpdate,
                onRetryInstallUpdate = viewModel::retryInstallDownloadedUpdate,
                onDismissUpdate = viewModel::dismissUpdateDialog
            )
        }
    }
}
