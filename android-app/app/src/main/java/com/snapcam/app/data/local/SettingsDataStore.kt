package com.snapcam.app.data.local

import android.content.Context
import androidx.datastore.core.DataStore
import androidx.datastore.preferences.core.Preferences
import androidx.datastore.preferences.core.booleanPreferencesKey
import androidx.datastore.preferences.core.edit
import androidx.datastore.preferences.core.intPreferencesKey
import androidx.datastore.preferences.core.stringPreferencesKey
import androidx.datastore.preferences.preferencesDataStore
import com.snapcam.app.data.model.AppSettings
import com.snapcam.app.data.model.CameraLens
import com.snapcam.app.data.model.LastConnectedTarget
import com.snapcam.app.data.model.QualityPreset
import com.snapcam.app.data.model.VideoResolution
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.map
import kotlinx.serialization.encodeToString
import kotlinx.serialization.json.Json

private val Context.snapCamDataStore: DataStore<Preferences> by preferencesDataStore(name = "snapcam_settings")

class SettingsDataStore(private val context: Context) {

    private val json = Json { ignoreUnknownKeys = true }

    private object Keys {
        val ONBOARDING_COMPLETED = booleanPreferencesKey("onboarding_completed")
        val RESOLUTION = stringPreferencesKey("video_resolution")
        val FPS = intPreferencesKey("video_fps")
        val BITRATE_BPS = intPreferencesKey("video_bitrate_bps")
        val QUALITY_PRESET = stringPreferencesKey("quality_preset")
        val DEFAULT_CAMERA = stringPreferencesKey("default_camera")
        val KEEP_SCREEN_AWAKE = booleanPreferencesKey("keep_screen_awake")
        val AUTO_RECONNECT = booleanPreferencesKey("auto_reconnect")
        val DIM_BATTERY_SAVER = booleanPreferencesKey("dim_battery_saver")
        val LAST_TARGET_JSON = stringPreferencesKey("last_target_json")
    }

    val settingsFlow: Flow<AppSettings> = context.snapCamDataStore.data.map { prefs ->
        val lastTarget = prefs[Keys.LAST_TARGET_JSON]?.let { raw ->
            runCatching { json.decodeFromString<LastConnectedTarget>(raw) }.getOrNull()
        }
        val resolution = VideoResolution.fromLabel(prefs[Keys.RESOLUTION] ?: VideoResolution.HD_720P.label)
        val fps = (prefs[Keys.FPS] ?: 30).let { if (it == 60) 60 else 30 }
        val bitrate = (prefs[Keys.BITRATE_BPS] ?: resolution.defaultBitrateBps).coerceIn(1_500_000, 20_000_000)

        AppSettings(
            onboardingCompleted = prefs[Keys.ONBOARDING_COMPLETED] ?: false,
            resolution = resolution,
            fps = fps,
            bitrateBps = bitrate,
            qualityPreset = QualityPreset.fromName(prefs[Keys.QUALITY_PRESET] ?: QualityPreset.BALANCED.name),
            defaultCamera = CameraLens.fromName(prefs[Keys.DEFAULT_CAMERA] ?: CameraLens.BACK.name),
            keepScreenAwake = prefs[Keys.KEEP_SCREEN_AWAKE] ?: true,
            autoReconnect = prefs[Keys.AUTO_RECONNECT] ?: true,
            dimBatterySaver = prefs[Keys.DIM_BATTERY_SAVER] ?: false,
            lastTarget = lastTarget
        )
    }

    suspend fun setOnboardingCompleted(completed: Boolean) {
        context.snapCamDataStore.edit { it[Keys.ONBOARDING_COMPLETED] = completed }
    }

    suspend fun setResolution(resolution: VideoResolution) {
        context.snapCamDataStore.edit {
            it[Keys.RESOLUTION] = resolution.label
            it[Keys.BITRATE_BPS] = resolution.defaultBitrateBps
        }
    }

    suspend fun setFps(fps: Int) {
        val safeFps = if (fps == 60) 60 else 30
        context.snapCamDataStore.edit { it[Keys.FPS] = safeFps }
    }

    suspend fun setBitrateBps(bitrateBps: Int) {
        context.snapCamDataStore.edit {
            it[Keys.BITRATE_BPS] = bitrateBps.coerceIn(1_500_000, 20_000_000)
        }
    }

    suspend fun setQualityPreset(preset: QualityPreset) {
        context.snapCamDataStore.edit { it[Keys.QUALITY_PRESET] = preset.name }
    }

    suspend fun setDefaultCamera(lens: CameraLens) {
        context.snapCamDataStore.edit { it[Keys.DEFAULT_CAMERA] = lens.name }
    }

    suspend fun setKeepScreenAwake(enabled: Boolean) {
        context.snapCamDataStore.edit { it[Keys.KEEP_SCREEN_AWAKE] = enabled }
    }

    suspend fun setAutoReconnect(enabled: Boolean) {
        context.snapCamDataStore.edit { it[Keys.AUTO_RECONNECT] = enabled }
    }

    suspend fun setDimBatterySaver(enabled: Boolean) {
        context.snapCamDataStore.edit { it[Keys.DIM_BATTERY_SAVER] = enabled }
    }

    suspend fun saveLastTarget(target: LastConnectedTarget) {
        context.snapCamDataStore.edit {
            it[Keys.LAST_TARGET_JSON] = json.encodeToString(target)
        }
    }
}
