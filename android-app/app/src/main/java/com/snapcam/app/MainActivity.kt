package com.snapcam.app

import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.SystemBarStyle
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.viewModels
import androidx.compose.ui.graphics.toArgb
import com.snapcam.app.ui.navigation.SnapCamNavHost
import com.snapcam.app.ui.theme.SnapCamColors
import com.snapcam.app.ui.theme.SnapCamTheme
import com.snapcam.app.viewmodel.MainViewModel

class MainActivity : ComponentActivity() {

    private val viewModel: MainViewModel by viewModels()

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge(
            statusBarStyle = SystemBarStyle.light(
                SnapCamColors.CanvasLight.toArgb(),
                SnapCamColors.CanvasLight.toArgb()
            ),
            navigationBarStyle = SystemBarStyle.light(
                SnapCamColors.SurfaceWhite.toArgb(),
                SnapCamColors.SurfaceWhite.toArgb()
            )
        )
        setContent {
            SnapCamTheme {
                SnapCamNavHost(viewModel = viewModel)
            }
        }
    }
}
