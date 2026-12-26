using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// Central store for the player's settings (backed by PlayerPrefs).
///
/// The menu writes through the Set... methods; values are cached, saved, and
/// re-applied automatically every time a scene loads, so graphics quality,
/// brightness and audio survive menu -> game transitions and app restarts.
///
/// Sensitivity uses the same PlayerPrefs key that FirstPersonController reads
/// (the player controller lives in the Starter Assets assembly and cannot
/// reference this class directly, so it reads the raw key instead).
/// </summary>
public static class GameSettings
{
    // PlayerPrefs keys
    public const string MasterVolumeKey = "backrooms.masterVolume";
    public const string MusicVolumeKey = "backrooms.musicVolume";
    public const string SensitivityKey = "backrooms.sensitivity";
    public const string BrightnessKey = "backrooms.brightness";
    public const string QualityKey = "backrooms.quality";
    public const string TargetFrameRateKey = "backrooms.targetFrameRate";
    public const string VSyncKey = "backrooms.vsync";

    // Defaults = current game behaviour before the player changes anything
    public const float DefaultMasterVolume = 0.8f;
    public const float DefaultMusicVolume = 0.25f;
    public const float DefaultSensitivity = 1f;      // menu slider shows 100%
    public const float DefaultBrightness = 0.5f;     // menu slider shows 50% = unchanged
    public const int DefaultQuality = -1;            // resolved per platform on Load()
    public const int DefaultTargetFrameRate = 60;
    public const bool DefaultVSync = false;

    static float master = DefaultMasterVolume;
    static float music = DefaultMusicVolume;
    static float sensitivity = DefaultSensitivity;
    static float brightness = DefaultBrightness;
    static int quality = DefaultQuality;
    static int targetFrameRate = DefaultTargetFrameRate;
    static bool vSync = DefaultVSync;
    static float lastAppliedBrightness = DefaultBrightness;
    static bool brightnessAppliedOnce = false;

    public static float MasterVolume => master;
    public static float MusicVolume => music;
    public static float Sensitivity => sensitivity;
    public static float Brightness => brightness;
    public static int QualityLevel => quality;
    public static int TargetFrameRate => targetFrameRate;
    public static bool VSyncEnabled => vSync;

    public static event System.Action<float> OnSensitivityChanged;
    public static event System.Action<float> OnBrightnessChanged;
    public static event System.Action<int> OnQualityChanged;
    public static event System.Action<bool> OnVSyncChanged;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Bootstrap()
    {
        Load();

        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    static int GetMaxAllowedQualityIndex()
    {
        string[] names = QualitySettings.names;
        if (names == null || names.Length == 0) return 0;

        int max = names.Length - 1;
        if (PlatformUtils.IsMobile)
        {
            int mobileMax = 0;
            for (int i = 0; i < names.Length; i++)
            {
                if (names[i].IndexOf("PC", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    break;
                mobileMax = i;
            }
            return Mathf.Min(mobileMax, 2);
        }
        return max;
    }

    static int GetDefaultQualityIndex(bool isMobile)
    {
        string[] names = QualitySettings.names;
        if (names == null || names.Length == 0) return 0;

        if (isMobile)
        {
            for (int i = 0; i < names.Length; i++)
            {
                if (names[i].IndexOf("Performance", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return i;
            }
            return 0;
        }

        for (int i = 0; i < names.Length; i++)
        {
            if (names[i].IndexOf("PC", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return i;
        }
        return Mathf.Min(3, names.Length - 1);
    }

    static void Load()
    {
        bool isMobile = PlatformUtils.IsMobile;

        master = Mathf.Clamp01(PlayerPrefs.GetFloat(MasterVolumeKey, DefaultMasterVolume));
        music = Mathf.Clamp01(PlayerPrefs.GetFloat(MusicVolumeKey, DefaultMusicVolume));
        sensitivity = Mathf.Clamp(PlayerPrefs.GetFloat(SensitivityKey, DefaultSensitivity), 0.1f, 2f);
        brightness = Mathf.Clamp01(PlayerPrefs.GetFloat(BrightnessKey, DefaultBrightness));

        int defaultQuality = GetDefaultQualityIndex(isMobile);
        quality = PlayerPrefs.GetInt(QualityKey, defaultQuality);
        if (quality < 0) quality = defaultQuality;
        quality = Mathf.Clamp(quality, 0, GetMaxAllowedQualityIndex());

        int defaultFps = 60;
        targetFrameRate = PlayerPrefs.GetInt(TargetFrameRateKey, defaultFps);

        vSync = PlayerPrefs.GetInt(VSyncKey, DefaultVSync ? 1 : 0) == 1;
    }

    static void OnSceneLoaded(Scene _, LoadSceneMode __) => ApplyAll();

    /// Re-applies everything that must be set up per scene.
    public static void ApplyAll()
    {
        AudioListener.volume = master;
        ApplyTargetFrameRate();
        ApplyQuality();
        ApplyMobileRuntimeOptimizations();
        ApplyBrightness();
    }

    // --------------------------------------------------------------- setters

    public static void SetMasterVolume(float value)
    {
        master = Mathf.Clamp01(value);
        PlayerPrefs.SetFloat(MasterVolumeKey, master);
        AudioListener.volume = master;
        Save();
    }

    public static void SetMusicVolume(float value)
    {
        music = Mathf.Clamp01(value);
        PlayerPrefs.SetFloat(MusicVolumeKey, music);
        Save();
        // Any playing ambience reads this key when its scene starts.
    }

    public static void SetSensitivity(float value)
    {
        sensitivity = Mathf.Clamp(value, 0.1f, 2f);
        PlayerPrefs.SetFloat(SensitivityKey, sensitivity);
        Save();
        OnSensitivityChanged?.Invoke(sensitivity);
        StarterAssets.TouchscreenInput.SetGlobalSensitivity(sensitivity);
    }

    public static void SetBrightness(float value)
    {
        brightness = Mathf.Clamp01(value);
        PlayerPrefs.SetFloat(BrightnessKey, brightness);
        Save();
        ApplyBrightness();          // live preview while dragging the slider
        OnBrightnessChanged?.Invoke(brightness);
    }

    public static void SetQualityLevel(int level)
    {
        int max = GetMaxAllowedQualityIndex();
        quality = Mathf.Clamp(level, 0, max);
        PlayerPrefs.SetInt(QualityKey, quality);
        Save();
        ApplyQuality();
    }

    public static void SetTargetFrameRate(int fps)
    {
        targetFrameRate = fps;
        PlayerPrefs.SetInt(TargetFrameRateKey, targetFrameRate);
        Save();
        ApplyTargetFrameRate();
    }

    public static void SetVSync(bool enabled)
    {
        vSync = enabled;
        PlayerPrefs.SetInt(VSyncKey, vSync ? 1 : 0);
        Save();
        ApplyTargetFrameRate();
        OnVSyncChanged?.Invoke(vSync);
    }

    // -------------------------------------------------------------- applying

    static void ApplyTargetFrameRate()
    {
        QualitySettings.vSyncCount = (!PlatformUtils.IsMobile && vSync) ? 1 : 0;
        Application.targetFrameRate = targetFrameRate;
    }

    static void ApplyQuality()
    {
        int max = GetMaxAllowedQualityIndex();
        if (QualitySettings.names == null || QualitySettings.names.Length == 0) return;

        int targetLevel = quality >= 0 ? Mathf.Clamp(quality, 0, max) : Mathf.Clamp(QualitySettings.GetQualityLevel(), 0, max);
        QualitySettings.SetQualityLevel(targetLevel, true);

        ApplyRenderScale(targetLevel);
        ApplyMobileRuntimeOptimizations();
        OnQualityChanged?.Invoke(targetLevel);
    }

    static void ApplyMobileRuntimeOptimizations()
    {
        if (PlatformUtils.IsMobile)
        {
            // 40Hz physics + 0.08s max delta eliminates mobile physics spiral-of-death hitches
            Time.fixedDeltaTime = 0.025f;
            Time.maximumDeltaTime = 0.08f;

            float targetShadowDist = quality <= 0 ? 16f : (quality == 1 ? 24f : 32f);
            QualitySettings.shadowDistance = targetShadowDist;

            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                urp.supportsHDR = quality >= 2;
                urp.shadowDistance = targetShadowDist;
            }
        }
    }

    /// <summary>
    /// Dynamically tunes URP render scale for mobile performance without altering assets on disk:
    /// Performance: 0.65 (60 FPS on budget devices)
    /// Balanced:    0.75 (balanced clarity and battery)
    /// High:        0.85 (flagship mobile clarity)
    /// PC:          1.00 (full resolution)
    /// </summary>
    static void ApplyRenderScale(int qualityIndex)
    {
        float scale = 0.85f;
        string currentName = qualityIndex < QualitySettings.names.Length ? QualitySettings.names[qualityIndex] : "";
        if (currentName.IndexOf("Performance", System.StringComparison.OrdinalIgnoreCase) >= 0 || qualityIndex == 0)
            scale = 0.65f;
        else if (currentName.IndexOf("Balanced", System.StringComparison.OrdinalIgnoreCase) >= 0 || qualityIndex == 1)
            scale = 0.75f;
        else if (currentName.IndexOf("PC", System.StringComparison.OrdinalIgnoreCase) >= 0 || qualityIndex >= 3)
            scale = 1.0f;
        else
            scale = 0.85f;

        if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
        {
            urp.renderScale = scale;
        }
    }

    /// Brightness is done through URP post exposure (-1..+1 EV around the 50%
    /// midpoint). Each Volume's runtime profile instance is modified, so the
    /// profile assets on disk are never touched.
    static void ApplyBrightness()
    {
        if (!brightnessAppliedOnce && Mathf.Approximately(brightness, DefaultBrightness))
        {
            return;
        }
        brightnessAppliedOnce = true;
        lastAppliedBrightness = brightness;

        float exposure = (brightness - 0.5f) * 2.5f;

        foreach (Volume volume in Object.FindObjectsByType<Volume>(FindObjectsSortMode.None))
        {
            VolumeProfile profile = volume.profile != null ? volume.profile : volume.sharedProfile;
            if (profile == null) continue;

            if (!profile.TryGet<ColorAdjustments>(out ColorAdjustments color))
                color = profile.Add<ColorAdjustments>(true);

            color.postExposure.overrideState = true;
            color.postExposure.value = exposure;
        }
    }

    static void Save() => PlayerPrefs.Save();
}
