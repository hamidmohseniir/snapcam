package com.snapcam.app.data.repository

import com.snapcam.app.data.local.SettingsDataStore
import com.snapcam.app.data.model.AppSettings
import com.snapcam.app.data.model.CameraLens
import com.snapcam.app.data.model.LastConnectedTarget
import com.snapcam.app.data.model.QualityPreset
import com.snapcam.app.data.model.VideoResolution
import kotlinx.coroutines.flow.Flow

class SnapCamRepository(
    private val settingsDataStore: SettingsDataStore
) {
    val settingsFlow: Flow<AppSettings> = settingsDataStore.settingsFlow

    suspend fun completeOnboarding() = settingsDataStore.setOnboardingCompleted(true)
    suspend fun updateResolution(resolution: VideoResolution) = settingsDataStore.setResolution(resolution)
    suspend fun updateFps(fps: Int) = settingsDataStore.setFps(fps)
    suspend fun updateBitrateBps(bitrateBps: Int) = settingsDataStore.setBitrateBps(bitrateBps)
    suspend fun updateQualityPreset(preset: QualityPreset) = settingsDataStore.setQualityPreset(preset)
    suspend fun updateDefaultCamera(lens: CameraLens) = settingsDataStore.setDefaultCamera(lens)
    suspend fun updateKeepScreenAwake(enabled: Boolean) = settingsDataStore.setKeepScreenAwake(enabled)
    suspend fun updateAutoReconnect(enabled: Boolean) = settingsDataStore.setAutoReconnect(enabled)
    suspend fun updateDimBatterySaver(enabled: Boolean) = settingsDataStore.setDimBatterySaver(enabled)
    suspend fun saveLastTarget(target: LastConnectedTarget) = settingsDataStore.saveLastTarget(target)
}
