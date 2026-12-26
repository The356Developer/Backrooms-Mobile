using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using Cursor = UnityEngine.Cursor;

/// <summary>
/// Drives the main menu: wires the buttons, fills in the version block, runs the
/// liminal flicker / typing effects and switches between the menu and its
/// settings / controls overlays.
/// Attach it to the same GameObject as the <see cref="UIDocument"/>.
/// </summary>
[RequireComponent(typeof(UIDocument))]
public class MainMenuController : MonoBehaviour
{
    [Header("Scene")]
    [Tooltip("Name of the scene that is loaded when the player picks ENTER.")]
    [SerializeField] string gameSceneName = "MainLevel";

    [Header("Look")]
    [Tooltip("Optional monospace font. When empty the font is loaded from Resources.")]
    [SerializeField] Font uiFont;
    [SerializeField] string fontResourcePath = "Fonts/RobotoMono-Regular";
    [Tooltip("If true, displays the high-resolution graphic title logo texture instead of the typed text.")]
    [SerializeField] bool useGraphicTitleLogo = true;
    [Tooltip("Prefers the stylized Backrooms graphic title logo over plain text.")]
    [SerializeField] bool preferGraphicLogo = true;

    [Header("Effects")]
    [SerializeField] bool typingEffect = true;
    [SerializeField] float typingSpeed = 0.06f;
    [SerializeField] bool flickerEffect = true;
    [SerializeField] float fadeOutDuration = 0.35f;

    [Header("Music")]
    [Tooltip("Specific audio clip to play for the main menu. If not assigned, an authentic Backrooms Lobby soundtrack is loaded automatically.")]
    [SerializeField] AudioClip menuMusicClip;
    [Tooltip("If true, loops the menu soundtrack.")]
    [SerializeField] bool loopMusic = true;
    [SerializeField] float musicFadeDuration = 1.0f;
    [SerializeField] string levelSoundtrackName = "backrooms level0";

    [Header("Boot Splash Screen")]
    [Tooltip("If true, displays the Kane Pixels VHS style boot splash sequence on initial startup.")]
    [SerializeField] bool enableBootSplash = true;
    [Tooltip("If true, forces the splash sequence in the Unity Editor for quick testing.")]
    [SerializeField] bool forceSplashInEditor = true;
    [SerializeField] float splashHoldDuration = 2.4f;
    [SerializeField] float splashFadeInDuration = 0.8f;
    [SerializeField] float splashFadeOutDuration = 0.5f;
    [SerializeField] Sprite splashLogoSprite;
    [SerializeField] AudioClip splashStaticClip;
    [SerializeField] AudioClip splashClickClip;

    static bool hasBootSplashShown = false;
    VisualElement splashOverlay;
    VisualElement splashLogo;
    Label splashRec;
    Label splashTimecode;
    Label splashDate;
    Label splashSkip;
    bool isSplashActive = false;
    float splashStartTime;
    AudioSource splashAudioSource;
    Coroutine splashRoutine;

    UIDocument document;
    VisualElement root;

    Label titleLabel;
    Label subtitleLabel;
    VisualElement titleLogo;
    Label versionLabel;
    Label buildLabel;
    Label volumeValueLabel;
    Label musicValueLabel;
    Label sensitivityValueLabel;
    Label brightnessValueLabel;
    Label recLabel;
    Label hintLabel;
    VisualElement scanlines;
    VisualElement leftColumn;
    VisualElement versionBlock;
    VisualElement statusBlock;

    Button continueButton;
    Button playButton;
    Button settingsButton;
    Button controlsButton;
    Button quitButton;
    Button settingsCloseButton;
    Button controlsCloseButton;
    Button tabTouch;
    Button tabKeyboard;

    VisualElement controlsTabs;
    VisualElement settingsPanel;
    VisualElement controlsPanel;
    VisualElement touchContainer;
    VisualElement keyboardContainer;
    Slider volumeSlider;
    Slider musicSlider;
    Slider sensitivitySlider;
    Slider brightnessSlider;
    VisualElement graphicsSelector;
    VisualElement framerateSelector;
    VisualElement vsyncSelector;
    DropdownField graphicsDropdown;
    DropdownField framerateDropdown;

    Button settingsTabAudioBtn;
    Button settingsTabGraphicsBtn;
    Button settingsTabInputBtn;
    VisualElement settingsCatAudio;
    VisualElement settingsCatGraphics;
    VisualElement settingsCatInput;
    VisualElement settingsIconAudio;
    VisualElement settingsIconGraphics;
    VisualElement settingsIconInput;

    Rect appliedSafeArea;
    int appliedScreenWidth;
    int appliedScreenHeight;

    string titleText;
    string subtitleText;
    Coroutine flickerRoutine;
    AudioSource menuMusic;
    bool uiWired;

    void Awake()
    {
        document = GetComponent<UIDocument>();
        root = document.rootVisualElement;

        titleLabel = root.Q<Label>("title");
        subtitleLabel = root.Q<Label>("subtitle");
        titleLogo = root.Q<VisualElement>("title-logo");
        versionLabel = root.Q<Label>("version-label");
        buildLabel = root.Q<Label>("build-label");
        volumeValueLabel = root.Q<Label>("volume-value");
        musicValueLabel = root.Q<Label>("music-value");
        sensitivityValueLabel = root.Q<Label>("sensitivity-value");
        brightnessValueLabel = root.Q<Label>("brightness-value");
        recLabel = root.Q<Label>("rec-label");
        hintLabel = root.Q<Label>("hint");
        scanlines = root.Q<VisualElement>("fx-scanlines");
        leftColumn = root.Q<VisualElement>("left-column");
        versionBlock = root.Q<VisualElement>("version-block");
        statusBlock = root.Q<VisualElement>("status-block");

        splashOverlay = root.Q<VisualElement>("splash-overlay");
        splashLogo = root.Q<VisualElement>("splash-logo");
        splashRec = root.Q<Label>("splash-rec");
        splashTimecode = root.Q<Label>("splash-timecode");
        splashDate = root.Q<Label>("splash-date");
        splashSkip = root.Q<Label>("splash-skip");

        playButton = root.Q<Button>("play-button");
        settingsButton = root.Q<Button>("settings-button");
        controlsButton = root.Q<Button>("controls-button");
        quitButton = root.Q<Button>("quit-button");
        settingsCloseButton = root.Q<Button>("settings-close-button");
        controlsCloseButton = root.Q<Button>("controls-close-button");
        tabTouch = root.Q<Button>("tab-touch");
        tabKeyboard = root.Q<Button>("tab-keyboard");
        controlsTabs = root.Q<VisualElement>("controls-tabs");

        settingsPanel = root.Q<VisualElement>("settings-panel");
        controlsPanel = root.Q<VisualElement>("controls-panel");
        touchContainer = root.Q<VisualElement>("touch-controls-container");
        keyboardContainer = root.Q<VisualElement>("keyboard-controls-container");
        volumeSlider = root.Q<Slider>("volume-slider");
        musicSlider = root.Q<Slider>("music-slider");
        sensitivitySlider = root.Q<Slider>("sensitivity-slider");
        brightnessSlider = root.Q<Slider>("brightness-slider");
        graphicsSelector = root.Q<VisualElement>("graphics-selector");
        framerateSelector = root.Q<VisualElement>("framerate-selector");
        vsyncSelector = root.Q<VisualElement>("vsync-selector");
        graphicsDropdown = root.Q<DropdownField>("graphics-dropdown");
        framerateDropdown = root.Q<DropdownField>("framerate-dropdown");

        settingsTabAudioBtn = root.Q<Button>("settings-tab-audio-btn");
        settingsTabGraphicsBtn = root.Q<Button>("settings-tab-graphics-btn");
        settingsTabInputBtn = root.Q<Button>("settings-tab-input-btn");
        settingsCatAudio = root.Q<VisualElement>("settings-cat-audio");
        settingsCatGraphics = root.Q<VisualElement>("settings-cat-graphics");
        settingsCatInput = root.Q<VisualElement>("settings-cat-input");
        settingsIconAudio = root.Q<VisualElement>("settings-icon-audio");
        settingsIconGraphics = root.Q<VisualElement>("settings-icon-graphics");
        settingsIconInput = root.Q<VisualElement>("settings-icon-input");

        if (titleLabel != null) titleText = titleLabel.text;
        if (subtitleLabel != null) subtitleText = subtitleLabel.text;
    }

    void OnEnable()
    {
        UnityEngine.Cursor.lockState = CursorLockMode.None;
        UnityEngine.Cursor.visible = true;

        GameProgressManager.OnProgressChanged += UpdateCheckpointUI;

        ApplyFont();
        FillVersionBlock();
        if (!uiWired)
        {
            WireButtons();
            WireSettings();
            uiWired = true;
        }
        else
        {
            UpdateCheckpointUI();
            UpdatePlatformControls();
        }

        bool shouldShowSplash = enableBootSplash && (!hasBootSplashShown || (forceSplashInEditor && Application.isEditor));
        if (shouldShowSplash)
        {
            StartBootSplash();
        }
        else
        {
            if (splashOverlay != null)
            {
                splashOverlay.style.display = DisplayStyle.None;
                splashOverlay.AddToClassList("is-hidden");
            }
            StartMenuMusic();
        }

        bool showGraphicLogo = titleLogo != null;

        if (titleLogo != null)
        {
            titleLogo.RemoveFromClassList("is-hidden");
            titleLogo.style.display = DisplayStyle.Flex;
        }

        if (titleLabel != null)
        {
            titleLabel.AddToClassList("is-hidden");
            titleLabel.style.display = DisplayStyle.None;
        }

        if (subtitleLabel != null)
        {
            subtitleLabel.AddToClassList("is-hidden");
            subtitleLabel.style.display = DisplayStyle.None;
        }

        if (hintLabel != null)
        {
            hintLabel.AddToClassList("is-hidden");
            hintLabel.style.display = DisplayStyle.None;
        }

        if (!showGraphicLogo && typingEffect && (titleLabel != null || subtitleLabel != null))
            StartCoroutine(TypeTitle());

        if (flickerEffect) flickerRoutine = StartCoroutine(Flicker());
    }

    void OnDisable()
    {
        GameProgressManager.OnProgressChanged -= UpdateCheckpointUI;

        if (flickerRoutine != null) StopCoroutine(flickerRoutine);
        flickerRoutine = null;

        if (splashRoutine != null) StopCoroutine(splashRoutine);
        splashRoutine = null;

        if (splashAudioSource != null) splashAudioSource.Stop();

        if (menuMusic != null) menuMusic.Stop();
    }

    // ------------------------------------------------------------------ look

    /// <summary>
    /// Applies the monospace font to every text element so the menu reads like
    /// an old terminal. Falls back to the default font when nothing is found.
    /// </summary>
    void ApplyFont()
    {
        Font font = uiFont != null ? uiFont : LoadFont();
        if (font == null) return;

        var definition = new StyleFontDefinition(font);
        foreach (TextElement text in root.Query<TextElement>().ToList())
            text.style.unityFontDefinition = definition;
    }

    Font LoadFont()
    {
        if (string.IsNullOrEmpty(fontResourcePath)) return null;
        return Resources.Load<Font>(fontResourcePath);
    }

    void FillVersionBlock()
    {
        if (versionBlock != null)
            versionBlock.style.display = DisplayStyle.None;

        if (buildLabel != null)
            buildLabel.style.display = DisplayStyle.None;
    }

    // --------------------------------------------------------------- buttons

    void WireButtons()
    {
        EnsureContinueButton();
        WireButtonRow(continueButton, OnContinueClicked);
        WireButtonRow(playButton, OnPlayClicked);
        WireButtonRow(quitButton, OnQuitClicked);
        WireButtonRow(settingsButton, OnSettingsClicked);
        WireButtonRow(controlsButton, OnControlsClicked);

        UpdateCheckpointUI();

        if (settingsCloseButton != null) settingsCloseButton.clicked += CloseSettings;
        if (controlsCloseButton != null) controlsCloseButton.clicked += CloseControls;

        if (tabTouch != null) tabTouch.clicked += () => SwitchControlsTab(touchMode: true);
        if (tabKeyboard != null) tabKeyboard.clicked += () => SwitchControlsTab(touchMode: false);

        UpdatePlatformControls();
    }

    void UpdatePlatformControls()
    {
        bool isMobile = PlatformUtils.IsMobile;
        if (isMobile)
        {
            // On mobile (Android / iOS): show touch controls directly, hide tabs and keyboard controls
            if (controlsTabs != null) controlsTabs.style.display = DisplayStyle.None;
            if (tabKeyboard != null) tabKeyboard.style.display = DisplayStyle.None;
            if (tabTouch != null) tabTouch.style.display = DisplayStyle.Flex;
            SwitchControlsTab(touchMode: true);

            if (hintLabel != null)
                hintLabel.text = "TAP A CHOICE TO SELECT";
        }
        else
        {
            // On PC / Desktop: hide touch tab and controls tabs bar so only PC keyboard/mouse controls show
            if (tabTouch != null) tabTouch.style.display = DisplayStyle.None;
            if (tabKeyboard != null) tabKeyboard.style.display = DisplayStyle.Flex;
            if (controlsTabs != null) controlsTabs.style.display = DisplayStyle.None;
            SwitchControlsTab(touchMode: false);

            if (hintLabel != null)
                hintLabel.text = "PRESS ENTER OR CLICK TO SELECT";
        }
    }

    void SwitchControlsTab(bool touchMode)
    {
        if (touchMode)
        {
            tabTouch?.AddToClassList("is-tab-active");
            tabKeyboard?.RemoveFromClassList("is-tab-active");

            if (touchContainer != null)
            {
                touchContainer.RemoveFromClassList("is-hidden");
                touchContainer.style.display = DisplayStyle.Flex;
            }
            if (keyboardContainer != null)
            {
                keyboardContainer.AddToClassList("is-hidden");
                keyboardContainer.style.display = DisplayStyle.None;
            }
        }
        else
        {
            tabKeyboard?.AddToClassList("is-tab-active");
            tabTouch?.RemoveFromClassList("is-tab-active");

            if (keyboardContainer != null)
            {
                keyboardContainer.RemoveFromClassList("is-hidden");
                keyboardContainer.style.display = DisplayStyle.Flex;
            }
            if (touchContainer != null)
            {
                touchContainer.AddToClassList("is-hidden");
                touchContainer.style.display = DisplayStyle.None;
            }
        }
    }

    void WireButtonRow(Button button, System.Action onClick)
    {
        if (button == null) return;
        if (onClick != null) button.clicked += onClick;

        VisualElement row = button.parent;
        if (row == null) return;

        // Light up the ">" marker on hover, focus, or mobile touch down
        button.RegisterCallback<PointerEnterEvent>(_ => row.AddToClassList("is-active"));
        button.RegisterCallback<PointerLeaveEvent>(_ => row.RemoveFromClassList("is-active"));
        button.RegisterCallback<PointerDownEvent>(_ => row.AddToClassList("is-active"));
        button.RegisterCallback<PointerUpEvent>(_ => row.RemoveFromClassList("is-active"));
        button.RegisterCallback<FocusInEvent>(_ => row.AddToClassList("is-active"));
        button.RegisterCallback<FocusOutEvent>(_ => row.RemoveFromClassList("is-active"));

        // Allow tapping anywhere on the row (marker/padding) on mobile touch screens
        if (onClick != null)
        {
            row.RegisterCallback<ClickEvent>(evt =>
            {
                if (evt.target != button)
                {
                    button.Focus();
                    onClick();
                }
            });
        }
    }

    // ------------------------------------------------------------- settings

    /// Wires every control in the settings overlay to <see cref="GameSettings"/>.
    void WireSettings()
    {
        WireSettingsTabs();
        WireMasterVolume();
        WireMusicVolume();
        WireSensitivity();
        WireBrightness();
        WireGraphics();
        WireFrameRate();
        WireVSync();
    }

    void WireSettingsTabs()
    {
        if (settingsIconAudio != null)
            settingsIconAudio.style.backgroundImage = new StyleBackground(SurvivalManualArtBuilder.GetAudioIcon());
        if (settingsIconGraphics != null)
            settingsIconGraphics.style.backgroundImage = new StyleBackground(SurvivalManualArtBuilder.GetGraphicsIcon());
        if (settingsIconInput != null)
            settingsIconInput.style.backgroundImage = new StyleBackground(SurvivalManualArtBuilder.GetControlsIcon());

        if (settingsTabAudioBtn != null)
            settingsTabAudioBtn.clicked += () => SwitchSettingsTab(0);
        if (settingsTabGraphicsBtn != null)
            settingsTabGraphicsBtn.clicked += () => SwitchSettingsTab(1);
        if (settingsTabInputBtn != null)
            settingsTabInputBtn.clicked += () => SwitchSettingsTab(2);

        SwitchSettingsTab(0);
    }

    void SwitchSettingsTab(int tabIndex)
    {
        Button[] tabBtns = { settingsTabAudioBtn, settingsTabGraphicsBtn, settingsTabInputBtn };
        VisualElement[] cats = { settingsCatAudio, settingsCatGraphics, settingsCatInput };

        for (int i = 0; i < tabBtns.Length; i++)
        {
            if (tabBtns[i] != null)
            {
                if (i == tabIndex) tabBtns[i].AddToClassList("is-tab-active");
                else tabBtns[i].RemoveFromClassList("is-tab-active");
            }
        }

        for (int i = 0; i < cats.Length; i++)
        {
            if (cats[i] != null)
            {
                if (i == tabIndex) cats[i].RemoveFromClassList("is-hidden");
                else cats[i].AddToClassList("is-hidden");
            }
        }
    }

    void WireMasterVolume()
    {
        if (volumeSlider == null) return;

        float volume = GameSettings.MasterVolume;
        volumeSlider.SetValueWithoutNotify(volume * 100f);
        UpdatePercentLabel(volumeValueLabel, volume);

        volumeSlider.RegisterValueChangedCallback(evt =>
        {
            float value = Mathf.Clamp01(evt.newValue / 100f);
            GameSettings.SetMasterVolume(value);
            UpdatePercentLabel(volumeValueLabel, value);
        });
    }

    void WireMusicVolume()
    {
        if (musicSlider == null) return;

        float volume = GameSettings.MusicVolume;
        musicSlider.SetValueWithoutNotify(volume * 100f);
        UpdatePercentLabel(musicValueLabel, volume);

        musicSlider.RegisterValueChangedCallback(evt =>
        {
            float value = Mathf.Clamp01(evt.newValue / 100f);
            GameSettings.SetMusicVolume(value);
            if (menuMusic != null) menuMusic.volume = value;
            UpdatePercentLabel(musicValueLabel, value);
        });
    }

    /// Starts atmospheric Backrooms ambient music for the main menu.
    void StartMenuMusic()
    {
        if (menuMusic != null)
        {
            if (!menuMusic.isPlaying) menuMusic.Play();
            return;
        }

        AudioClip clipToPlay = menuMusicClip;

        if (clipToPlay == null)
        {
            // First choice: The Lobby soundtrack
            clipToPlay = Resources.Load<AudioClip>("SFX/juanjo_ sound - The Lobby");
        }

        if (clipToPlay == null)
        {
            // Search SFX specifically for dedicated soundtrack tracks
            AudioClip[] all = Resources.LoadAll<AudioClip>("SFX");
            foreach (AudioClip clip in all)
            {
                if (clip == null) continue;
                if (clip.name.IndexOf("The Lobby", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    clip.name.IndexOf("Pseudoliminality", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    clip.name.IndexOf("continuum", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    clip.name.IndexOf("The Bluerooms", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    clipToPlay = clip;
                    break;
                }
            }
        }

        if (clipToPlay == null)
        {
            // Fallback: only select real music/ambient tracks (> 45 seconds), NEVER sound effects/footsteps/roars
            AudioClip[] all = Resources.LoadAll<AudioClip>("SFX");
            foreach (AudioClip clip in all)
            {
                if (clip != null && clip.length > 45f && clip.name.IndexOf("level0 ambience", System.StringComparison.OrdinalIgnoreCase) < 0)
                {
                    clipToPlay = clip;
                    break;
                }
            }
        }

        if (clipToPlay == null) return;

        menuMusic = gameObject.AddComponent<AudioSource>();
        menuMusic.clip = clipToPlay;
        menuMusic.loop = loopMusic;
        menuMusic.playOnAwake = false;
        menuMusic.spatialBlend = 0f;
        menuMusic.volume = 0f;
        menuMusic.Play();

        StartCoroutine(FadeInMenuMusic(GameSettings.MusicVolume, musicFadeDuration));
    }

    IEnumerator FadeInMenuMusic(float targetVolume, float duration)
    {
        if (menuMusic == null) yield break;
        float elapsed = 0f;
        while (elapsed < duration)
        {
            if (menuMusic == null) yield break;
            elapsed += Time.unscaledDeltaTime;
            menuMusic.volume = Mathf.Lerp(0f, targetVolume, elapsed / duration);
            yield return null;
        }
        if (menuMusic != null) menuMusic.volume = targetVolume;
    }

    void WireSensitivity()
    {
        if (sensitivitySlider == null) return;

        float value = GameSettings.Sensitivity;
        sensitivitySlider.SetValueWithoutNotify(value * 100f);
        UpdatePercentLabel(sensitivityValueLabel, value);

        sensitivitySlider.RegisterValueChangedCallback(evt =>
        {
            float v = Mathf.Clamp(evt.newValue / 100f, 0.1f, 2f);   // 10%..200%
            GameSettings.SetSensitivity(v);
            UpdatePercentLabel(sensitivityValueLabel, v);
        });
    }

    void WireBrightness()
    {
        if (brightnessSlider == null) return;

        float value = GameSettings.Brightness;
        brightnessSlider.SetValueWithoutNotify(value * 100f);
        UpdatePercentLabel(brightnessValueLabel, value);

        brightnessSlider.RegisterValueChangedCallback(evt =>
        {
            float v = Mathf.Clamp01(evt.newValue / 100f);
            GameSettings.SetBrightness(v);          // saves and previews live
            UpdatePercentLabel(brightnessValueLabel, v);
        });
    }

    void WireGraphics()
    {
        string[] names = QualitySettings.names;
        if (names == null || names.Length == 0) return;

        bool isMobile = PlatformUtils.IsMobile;
        int current = GameSettings.QualityLevel >= 0
            ? GameSettings.QualityLevel
            : QualitySettings.GetQualityLevel();
        current = Mathf.Clamp(current, 0, names.Length - 1);

        if (graphicsSelector != null)
        {
            graphicsSelector.Clear();
            var buttons = new List<Button>();
            for (int i = 0; i < names.Length; i++)
            {
                if (isMobile && names[i].IndexOf("PC", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    continue;

                int qualityIndex = i;
                Button btn = new Button();
                btn.text = names[i].ToUpper();
                btn.AddToClassList("segmented-pill");
                if (qualityIndex == current) btn.AddToClassList("is-pill-active");

                btn.clicked += () =>
                {
                    foreach (var b in buttons) b.RemoveFromClassList("is-pill-active");
                    btn.AddToClassList("is-pill-active");
                    GameSettings.SetQualityLevel(qualityIndex);
                };

                buttons.Add(btn);
                graphicsSelector.Add(btn);
            }
        }
        else if (graphicsDropdown != null)
        {
            var choices = new List<string>();
            for (int i = 0; i < names.Length; i++)
            {
                if (isMobile && names[i].IndexOf("PC", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    continue;
                choices.Add(names[i]);
            }
            graphicsDropdown.choices = choices;
            if (choices.Count > 0)
            {
                string currentName = current < names.Length ? names[current] : choices[0];
                if (!choices.Contains(currentName)) currentName = choices[0];
                graphicsDropdown.SetValueWithoutNotify(currentName);
            }
            graphicsDropdown.RegisterValueChangedCallback(evt =>
            {
                int index = System.Array.IndexOf(names, evt.newValue);
                if (index >= 0) GameSettings.SetQualityLevel(index);
            });
        }
    }

    void WireVSync()
    {
        if (vsyncSelector == null) return;

        vsyncSelector.Clear();
        string[] options = { "OFF", "ON" };
        int selectedIndex = GameSettings.VSyncEnabled ? 1 : 0;

        var buttons = new List<Button>();
        for (int i = 0; i < options.Length; i++)
        {
            bool enableVSync = (i == 1);
            Button btn = new Button();
            btn.text = options[i];
            btn.AddToClassList("segmented-pill");
            if (i == selectedIndex) btn.AddToClassList("is-pill-active");

            btn.clicked += () =>
            {
                foreach (var b in buttons) b.RemoveFromClassList("is-pill-active");
                btn.AddToClassList("is-pill-active");
                GameSettings.SetVSync(enableVSync);
            };

            buttons.Add(btn);
            vsyncSelector.Add(btn);
        }
    }

    void WireFrameRate()
    {
        var options = new string[] { "30 FPS", "60 FPS", "MAX" };
        var fpsValues = new int[] { 30, 60, -1 };

        int currentFps = GameSettings.TargetFrameRate;
        int selectedIndex = 1; // default to 60
        if (currentFps == 30) selectedIndex = 0;
        else if (currentFps <= 0 || currentFps > 60) selectedIndex = 2;

        if (framerateSelector != null)
        {
            framerateSelector.Clear();
            var buttons = new List<Button>();
            for (int i = 0; i < options.Length; i++)
            {
                int fpsIndex = i;
                Button btn = new Button();
                btn.text = options[i];
                btn.AddToClassList("segmented-pill");
                if (fpsIndex == selectedIndex) btn.AddToClassList("is-pill-active");

                btn.clicked += () =>
                {
                    foreach (var b in buttons) b.RemoveFromClassList("is-pill-active");
                    btn.AddToClassList("is-pill-active");
                    GameSettings.SetTargetFrameRate(fpsValues[fpsIndex]);
                };

                buttons.Add(btn);
                framerateSelector.Add(btn);
            }
        }
        else if (framerateDropdown != null)
        {
            var optList = new List<string>(options);
            framerateDropdown.choices = optList;
            framerateDropdown.SetValueWithoutNotify(options[selectedIndex]);
            framerateDropdown.RegisterValueChangedCallback(evt =>
            {
                int idx = System.Array.IndexOf(options, evt.newValue);
                if (idx >= 0 && idx < fpsValues.Length)
                    GameSettings.SetTargetFrameRate(fpsValues[idx]);
            });
        }
    }

    void UpdatePercentLabel(Label label, float value)
    {
        if (label != null) label.text = Mathf.RoundToInt(value * 100f) + "%";
    }

    void EnsureContinueButton()
    {
        if (continueButton != null || playButton == null || playButton.parent == null) return;

        continueButton = root.Q<Button>("continue-button");
        if (continueButton == null)
        {
            continueButton = new Button { name = "continue-button" };
            foreach (string cls in playButton.GetClasses())
            {
                continueButton.AddToClassList(cls);
            }
            int playIndex = playButton.parent.IndexOf(playButton);
            playButton.parent.Insert(Mathf.Max(0, playIndex), continueButton);
        }
    }

    void UpdateCheckpointUI()
    {
        bool hasCheckpoint = GameProgressManager.HasCheckpoint();
        if (continueButton != null)
        {
            continueButton.style.display = hasCheckpoint ? DisplayStyle.Flex : DisplayStyle.None;
            if (hasCheckpoint)
            {
                int lvl = GameProgressManager.GetCheckpointLevelNumber();
                continueButton.text = $"▶  CONTINUE (LEVEL {lvl})";
            }
        }

        if (playButton != null)
        {
            playButton.text = "▶  NEW GAME";
        }
    }

    // ------------------------------------------------------------- behaviour

    void OnContinueClicked()
    {
        StartCoroutine(FadeOutThen(GameProgressManager.ResumeGame));
    }

    void OnPlayClicked()
    {
        StartCoroutine(FadeOutThen(GameProgressManager.StartNewGame));
    }

    void OnQuitClicked() => StartCoroutine(FadeOutThen(QuitGame));

    void LoadGame()
    {
        if (string.IsNullOrEmpty(gameSceneName)) return;
        SceneManager.LoadScene(gameSceneName);
    }

    void QuitGame()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    void OnSettingsClicked()
    {
        controlsPanel?.AddToClassList("is-hidden");
        settingsPanel?.RemoveFromClassList("is-hidden");
        settingsCloseButton?.Focus();
    }

    void OnControlsClicked()
    {
        settingsPanel?.AddToClassList("is-hidden");
        controlsPanel?.RemoveFromClassList("is-hidden");

        UpdatePlatformControls();

        controlsCloseButton?.Focus();
    }

    void CloseSettings()
    {
        settingsPanel?.AddToClassList("is-hidden");
        settingsButton?.Focus();
    }

    void CloseControls()
    {
        controlsPanel?.AddToClassList("is-hidden");
        controlsButton?.Focus();
    }

    // --------------------------------------------------------------- effects

    IEnumerator TypeTitle()
    {
        if (titleLabel != null)
            titleLabel.text = string.Empty;

        if (subtitleLabel != null)
            subtitleLabel.text = string.Empty;

        if (titleLabel != null && !string.IsNullOrEmpty(titleText))
        {
            for (int i = 0; i < titleText.Length; i++)
            {
                titleLabel.text = titleText.Substring(0, i + 1) + "_";
                yield return new WaitForSecondsRealtime(typingSpeed);
            }
            titleLabel.text = titleText;
        }

        if (subtitleLabel != null && !string.IsNullOrEmpty(subtitleText))
        {
            yield return new WaitForSecondsRealtime(typingSpeed * 1.5f);
            for (int i = 0; i < subtitleText.Length; i++)
            {
                subtitleLabel.text = subtitleText.Substring(0, i + 1) + "_";
                yield return new WaitForSecondsRealtime(typingSpeed);
            }
            subtitleLabel.text = subtitleText;
        }
    }

    IEnumerator Flicker()
    {
        while (true)
        {
            float target = 1f;
            float roll = Random.value;

            if (roll > 0.94f) target = 0.62f;                       // hard dropout
            else if (roll > 0.78f) target = 0.86f + Random.value * 0.12f;

            int frames = Random.Range(1, 4);
            for (int i = 0; i < frames; i++)
            {
                SetOpacity(target);
                yield return null;
            }

            yield return new WaitForSecondsRealtime(Random.Range(0.05f, 0.7f));
        }
    }

    IEnumerator FadeOutThen(System.Action action)
    {
        if (flickerRoutine != null)
        {
            StopCoroutine(flickerRoutine);
            flickerRoutine = null;
        }

        float start = 1f;
        float elapsed = 0f;
        float startMusicVol = menuMusic != null ? menuMusic.volume : 0f;

        while (elapsed < fadeOutDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = elapsed / fadeOutDuration;
            SetOpacity(Mathf.Lerp(start, 0f, t));
            if (menuMusic != null)
            {
                menuMusic.volume = Mathf.Lerp(startMusicVol, 0f, t);
            }
            yield return null;
        }

        SetOpacity(0f);
        if (menuMusic != null)
        {
            menuMusic.volume = 0f;
            menuMusic.Stop();
        }
        action?.Invoke();
    }

    void SetOpacity(float value)
    {
        if (root != null) root.style.opacity = value;
    }

    void Update()
    {
        if (isSplashActive)
        {
            // Skip check on tap, click, or any key (New Input System safe)
            bool anyKey = Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame;
            bool mouseClick = Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
            bool touchTap = Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame;
            bool padPress = Gamepad.current != null && (Gamepad.current.startButton.wasPressedThisFrame || Gamepad.current.buttonSouth.wasPressedThisFrame);
            if (anyKey || mouseClick || touchTap || padPress)
            {
                SkipSplash();
                return;
            }

            // Blinking splash REC dot
            if (splashRec != null)
            {
                bool blink = Mathf.Repeat(Time.unscaledTime, 1.0f) < 0.6f;
                splashRec.style.opacity = blink ? 1f : 0.2f;
            }

            // Running VHS timecode
            if (splashTimecode != null)
            {
                float timePassed = Time.unscaledTime - splashStartTime;
                int seconds = Mathf.FloorToInt(timePassed);
                int centis = Mathf.FloorToInt((timePassed - seconds) * 100f);
                splashTimecode.text = $"00:00:{seconds:D2}.{centis:D2}";
            }

            // Subtle pulsing skip hint
            if (splashSkip != null)
            {
                float pulse = 0.35f + 0.35f * Mathf.Sin(Time.unscaledTime * 4f);
                splashSkip.style.opacity = pulse;
            }
        }

        // slow drift of the CRT scanlines
        if (scanlines != null)
        {
            float offset = Mathf.Repeat(Time.unscaledTime * 9f, 3f);
            scanlines.style.translate = new Translate(0f, offset);
        }

        // blinking REC dot
        if (recLabel != null)
        {
            bool blink = Mathf.Repeat(Time.unscaledTime, 1.2f) < 0.75f;
            recLabel.style.opacity = blink ? 1f : 0.25f;
        }

        UpdateSafeArea();
    }

    void UpdateSafeArea()
    {
        Rect safeArea = Screen.safeArea;
        if (safeArea.width <= 0f || safeArea.height <= 0f)
            safeArea = new Rect(0f, 0f, Screen.width, Screen.height);

        if (safeArea == appliedSafeArea &&
            Screen.width == appliedScreenWidth &&
            Screen.height == appliedScreenHeight)
            return;

        if (root == null) return;
        float panelWidth = root.resolvedStyle.width;
        float panelHeight = root.resolvedStyle.height;
        if (float.IsNaN(panelWidth) || float.IsNaN(panelHeight) ||
            panelWidth <= 0f || panelHeight <= 0f)
            return;

        appliedSafeArea = safeArea;
        appliedScreenWidth = Screen.width;
        appliedScreenHeight = Screen.height;

        float toPanelX = panelWidth / Mathf.Max(1f, Screen.width);
        float toPanelY = panelHeight / Mathf.Max(1f, Screen.height);

        float insetLeft = Mathf.Max(0f, safeArea.xMin * toPanelX);
        float insetRight = Mathf.Max(0f, (Screen.width - safeArea.xMax) * toPanelX);
        float insetTop = Mathf.Max(0f, (Screen.height - safeArea.yMax) * toPanelY);
        float insetBottom = Mathf.Max(0f, safeArea.yMin * toPanelY);

        if (leftColumn != null)
            leftColumn.style.left = 80f + insetLeft;

        if (versionBlock != null)
        {
            versionBlock.style.right = 46f + insetRight;
            versionBlock.style.top = 34f + insetTop;
        }

        if (statusBlock != null)
        {
            statusBlock.style.left = 64f + insetLeft;
            statusBlock.style.bottom = 30f + insetBottom;
        }

        if (splashOverlay != null && isSplashActive)
        {
            splashOverlay.style.paddingLeft = 36f + insetLeft;
            splashOverlay.style.paddingRight = 36f + insetRight;
            splashOverlay.style.paddingTop = 28f + insetTop;
            splashOverlay.style.paddingBottom = 28f + insetBottom;
        }
    }

    // ------------------------------------------------------------------ splash

    void StartBootSplash()
    {
        if (splashOverlay == null)
        {
            StartMenuMusic();
            return;
        }

        isSplashActive = true;
        splashStartTime = Time.unscaledTime;

        splashOverlay.style.display = DisplayStyle.Flex;
        splashOverlay.style.opacity = 1f;
        splashOverlay.RemoveFromClassList("is-hidden");

        if (splashLogo != null)
        {
            splashLogo.style.opacity = 0f;
            if (splashLogoSprite != null)
            {
                splashLogo.style.backgroundImage = new StyleBackground(splashLogoSprite);
            }
        }

        if (splashAudioSource == null)
        {
            splashAudioSource = gameObject.AddComponent<AudioSource>();
            splashAudioSource.playOnAwake = false;
            splashAudioSource.spatialBlend = 0f;
            splashAudioSource.loop = true;
        }

        AudioClip staticClip = splashStaticClip != null ? splashStaticClip : Resources.Load<AudioClip>("SFX/TV_Static");
        if (staticClip != null && splashAudioSource != null)
        {
            splashAudioSource.clip = staticClip;
            splashAudioSource.volume = 0.28f;
            splashAudioSource.Play();
        }

        splashOverlay.RegisterCallback<PointerDownEvent>(OnSplashPointerDown);

        if (splashRoutine != null) StopCoroutine(splashRoutine);
        splashRoutine = StartCoroutine(RunBootSplashRoutine());
    }

    void OnSplashPointerDown(PointerDownEvent evt)
    {
        SkipSplash();
    }

    public void SkipSplash()
    {
        if (!isSplashActive) return;
        isSplashActive = false;
        hasBootSplashShown = true;

        if (splashRoutine != null)
        {
            StopCoroutine(splashRoutine);
            splashRoutine = null;
        }

        PlayClickSound();
        StartCoroutine(FadeOutSplash());
    }

    IEnumerator RunBootSplashRoutine()
    {
        // 1. Logo fade in
        float elapsed = 0f;
        while (elapsed < splashFadeInDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, splashFadeInDuration));
            if (splashLogo != null)
            {
                splashLogo.style.opacity = t;
            }
            yield return null;
        }

        if (splashLogo != null) splashLogo.style.opacity = 1f;

        // 2. Hold on screen
        float hold = 0f;
        while (hold < splashHoldDuration)
        {
            hold += Time.unscaledDeltaTime;
            yield return null;
        }

        // 3. Complete and fade out
        isSplashActive = false;
        hasBootSplashShown = true;
        PlayClickSound();
        yield return StartCoroutine(FadeOutSplash());
    }

    void PlayClickSound()
    {
        AudioClip clickClip = splashClickClip != null ? splashClickClip : Resources.Load<AudioClip>("SFX/TV_Click_Off");
        if (clickClip != null)
        {
            AudioSource.PlayClipAtPoint(clickClip, Camera.main != null ? Camera.main.transform.position : Vector3.zero, 0.45f);
        }

        if (splashAudioSource != null && splashAudioSource.isPlaying)
        {
            splashAudioSource.Stop();
        }
    }

    IEnumerator FadeOutSplash()
    {
        if (splashOverlay != null)
        {
            splashOverlay.UnregisterCallback<PointerDownEvent>(OnSplashPointerDown);
            float startOpacity = splashOverlay.resolvedStyle.opacity;
            if (float.IsNaN(startOpacity) || startOpacity <= 0f) startOpacity = 1f;

            float elapsed = 0f;
            while (elapsed < splashFadeOutDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, splashFadeOutDuration));
                splashOverlay.style.opacity = Mathf.Lerp(startOpacity, 0f, t);
                yield return null;
            }

            splashOverlay.style.opacity = 0f;
            splashOverlay.style.display = DisplayStyle.None;
            splashOverlay.AddToClassList("is-hidden");
        }

        StartMenuMusic();
    }

    [ContextMenu("Test Boot Splash")]
    public void TestBootSplash()
    {
        hasBootSplashShown = false;
        if (menuMusic != null) menuMusic.Stop();
        StartBootSplash();
    }
}
