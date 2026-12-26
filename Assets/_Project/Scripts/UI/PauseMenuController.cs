using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;
using Cursor = UnityEngine.Cursor;

/// <summary>
/// In-game pause menu for the main level (mobile friendly).
///
/// Shows an on-screen pause button (top right) plus Escape / gamepad START as
/// toggles. Pausing freezes the game (Time.timeScale) and opens an overlay with:
///   - RESUME
///   - SOUND slider  (master volume, live)
///   - MUSIC slider  (ambience / music volume, live)
///   - EXIT          (back to the menu scene or quits the app)
///
/// The whole UI is built in code (UI Toolkit) so the scene only needs this one
/// component; the look comes from "Resources/Pause menu style.uss" and the same
/// RobotoMono font as the main menu. All tunables are exposed in the Inspector.
/// </summary>
public class PauseMenuController : MonoBehaviour
{
    public enum ExitMode { ReturnToMenu, QuitGame }

    // ------------------------------------------------------------- pause

    [Header("Pause")]
    [Tooltip("Time.timeScale while paused. 0 = fully frozen.")]
    [SerializeField] float pauseTimeScale = 0f;
    [Tooltip("Also allow pausing with the Escape key (desktop).")]
    [SerializeField] bool pauseOnEscape = true;
    [Tooltip("Also allow pausing with the gamepad START button.")]
    [SerializeField] bool pauseOnGamepadStart = true;
    [Tooltip("Free the mouse cursor while the menu is open (desktop).")]
    [SerializeField] bool unlockCursorWhenPaused = true;

    // ------------------------------------------------------------- exit

    [Header("Exit")]
    [Tooltip("What the EXIT button does.")]
    [SerializeField] ExitMode exitMode = ExitMode.ReturnToMenu;
    [Tooltip("Scene loaded when Exit Mode is Return To Menu.")]
    [SerializeField] string menuSceneName = "Menu";

    // ------------------------------------------------------------- sliders

    [Header("Settings rows (live)")]
    [SerializeField] bool showSoundSlider = true;
    [SerializeField] bool showMusicSlider = true;
    [SerializeField] bool showBrightnessSlider = true;
    [SerializeField] bool showSensitivitySlider = true;
    [SerializeField] bool showGraphicsOption = true;
    [SerializeField] bool showFrameRateOption = true;
    [SerializeField] bool showControlsButton = true;

    // ------------------------------------------------------------- pause button

    [Header("Pause button (mobile)")]
    [Tooltip("Show the on-screen pause button in the top right corner.")]
    [SerializeField] bool showPauseButton = true;

    // ------------------------------------------------------------- survival guide

    [Header("Survival Guide (Objectives & Controls)")]
    [Tooltip("Show the on-screen '?' guide button in the top right corner next to pause.")]
    [SerializeField] bool showGuideButton = false;

    // ------------------------------------------------------------- labels

    [Header("Labels")]
    [SerializeField] string headingLabel = "PAUSED";
    [SerializeField] string pausedSubtitle = "SIGNAL SUSPENDED";
    [SerializeField] string resumeLabel = "RESUME";
    [SerializeField] string exitLabel = "EXIT TO MENU";

    // ------------------------------------------------------------- look

    [Header("Look")]
    [Tooltip("Optional monospace font. When empty the font is loaded from Resources.")]
    [SerializeField] Font uiFont;
    [SerializeField] string fontResourcePath = "Fonts/RobotoMono-Regular";

    // ------------------------------------------------------------- state

    /// Singleton instance for scene access.
    public static PauseMenuController Instance { get; private set; }

    /// True while any pause menu on this loader context is open.
    public static bool IsPaused { get; private set; }

    /// Fired with the new paused state whenever the game pauses or resumes.
    public static event Action<bool> PauseStateChanged;

    UIDocument document;
    PanelSettings panelSettings;
    Font font;

    VisualElement root;
    VisualElement overlay;
    VisualElement pauseButton;
    VisualElement guideButton;
    VisualElement card;
    VisualElement audioCard;
    VisualElement graphicsCard;
    VisualElement controlsCard;
    VisualElement guideCard;
    Button resumeButton;
    Button guideCloseButton;
    bool openedGuideFromPause;

    // Safe area tracking for corner HUD buttons (notch / camera cut-out / rounded corners).
    // Expressed in panel units, same space the stylesheet uses.
    const float HudButtonMargin = 24f;
    Rect appliedSafeArea;
    int appliedScreenWidth;
    int appliedScreenHeight;
    float appliedInsetRight;
    float appliedInsetTop;

    /// <summary>
    /// True when the mobile pause/settings [⚙] button is visible on screen.
    /// </summary>
    public bool HasVisiblePauseButton => showPauseButton && pauseButton != null && pauseButton.style.display != DisplayStyle.None;

    /// <summary>
    /// True when the mobile survival guide [?] button is visible on screen.
    /// </summary>
    public bool HasVisibleGuideButton => showGuideButton && guideButton != null && guideButton.style.display != DisplayStyle.None;

    public float AppliedInsetRight => appliedInsetRight;
    public float AppliedInsetTop => appliedInsetTop;

    /// <summary>
    /// Returns the total distance from the right screen edge to the left edge of the top-right HUD buttons.
    /// Used by CameraVHSGlitch to place the camera HUD cleanly without any overlap.
    /// </summary>
    public float TopRightButtonClusterLeftEdge
    {
        get
        {
            if (!HasVisiblePauseButton && !HasVisibleGuideButton)
                return 0f;

            float rightPos = HudButtonMargin + appliedInsetRight;
            if (HasVisibleGuideButton)
                return rightPos + 68f + 56f;

            return rightPos + 56f;
        }
    }

    BackroomsAmbience ambience;
    float previousTimeScale = 1f;
    CursorLockMode previousLockState;
    bool previousCursorVisible;
    bool cursorUnlocked;

    // ------------------------------------------------------------- lifecycle

    void Awake()
    {
        Instance = this;
        PlayerPrefs.SetInt("backrooms.hideGuideOnStart", 1);
        PlayerPrefs.Save();
        BuildUI();
    }

    void Start()
    {
        // Survival guidance is now presented seamlessly via top dialogue subtitles (SurvivalDialogueHUD)
        // instead of pausing gameplay with a full-screen manual modal.
    }

    void OnEnable()
    {
        GameOverController.OnPlayerDefeated += OnGameOverDefeated;
        VictoryController.OnPlayerEscaped += OnGameOverDefeated;
        // If the scene starts while a stale static flag is set, clear it.
        if (!IsPaused) ShowMenu(false);
    }

    void OnDisable()
    {
        GameOverController.OnPlayerDefeated -= OnGameOverDefeated;
        VictoryController.OnPlayerEscaped -= OnGameOverDefeated;
    }

    void OnGameOverDefeated()
    {
        if (IsPaused)
        {
            IsPaused = false;
            Time.timeScale = 1f;
        }
        ShowMenu(false);
        SetPauseButtonVisible(false);
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;

        // Never carry a paused clock or a locked cursor out of this scene.
        if (IsPaused)
        {
            Time.timeScale = previousTimeScale;
            IsPaused = false;
            RestoreCursor();
        }
    }

    void Update()
    {
        if (GameOverController.IsGameOver || VictoryController.IsGameWon) return;

        Keyboard keyboard = Keyboard.current;
        if (pauseOnEscape && keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
            TogglePause();

        if (pauseOnGamepadStart)
        {
            Gamepad pad = Gamepad.current;
            if (pad != null && pad.startButton.wasPressedThisFrame)
                TogglePause();
        }

        UpdateSafeArea();
    }

    // ------------------------------------------------------------- pause API

    /// Toggles between paused and playing.
    public void TogglePause()
    {
        if (GameOverController.IsGameOver || VictoryController.IsGameWon) return;
        if (IsPaused) Resume();
        else Pause();
    }

    /// Freezes the game and opens the menu.
    public void Pause()
    {
        if (IsPaused || GameOverController.IsGameOver) return;

        IsPaused = true;
        previousTimeScale = Time.timeScale;
        Time.timeScale = pauseTimeScale;

        ShowMenu(true);
        if (unlockCursorWhenPaused) UnlockCursor();

        PauseStateChanged?.Invoke(true);
    }

    /// Unfreezes the game and closes the menu.
    public void Resume()
    {
        if (!IsPaused) return;

        IsPaused = false;
        Time.timeScale = previousTimeScale;

        ShowMenu(false);
        RestoreCursor();

        PauseStateChanged?.Invoke(false);
    }

    // ------------------------------------------------------------- exit

    void OnExitClicked()
    {
        // Never carry a paused clock or locked cursor into the next scene.
        IsPaused = false;
        Time.timeScale = 1f;
        RestoreCursor();

        if (exitMode == ExitMode.ReturnToMenu && Application.CanStreamedLevelBeLoaded(menuSceneName))
            SceneManager.LoadScene(menuSceneName);
        else
            QuitGame();
    }

    void QuitGame()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // ------------------------------------------------------------- UI state

    /// Allows external controllers (e.g. GameOverController) to explicitly hide or show corner HUD buttons.
    public void SetPauseButtonVisible(bool visible)
    {
        showPauseButton = visible;
        if (pauseButton != null)
            pauseButton.style.display = (visible && !IsPaused) ? DisplayStyle.Flex : DisplayStyle.None;
        if (guideButton != null)
            guideButton.style.display = (visible && !IsPaused && showGuideButton) ? DisplayStyle.Flex : DisplayStyle.None;
    }

    void ShowMenu(bool show)
    {
        if (overlay != null)
            overlay.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;

        if (pauseButton != null)
            pauseButton.style.display = (show || !showPauseButton) ? DisplayStyle.None : DisplayStyle.Flex;

        if (guideButton != null)
            guideButton.style.display = (show || !showGuideButton) ? DisplayStyle.None : DisplayStyle.Flex;

        if (show)
        {
            ShowOnlyCard(card);
            resumeButton?.Focus();
        }
    }

    void ShowOnlyCard(VisualElement targetCard)
    {
        VisualElement[] allCards = { card, audioCard, graphicsCard, controlsCard, guideCard };
        foreach (VisualElement c in allCards)
        {
            if (c == null) continue;
            if (c == targetCard) c.RemoveFromClassList("is-hidden");
            else c.AddToClassList("is-hidden");
        }
    }

    /// <summary>
    /// Opens the in-game survival guide and controls manual.
    /// Pauses time and unlocks the cursor for reviewing the guide.
    /// </summary>
    public void OpenGuide(bool fromPauseMenu = false)
    {
        if (GameOverController.IsGameOver || VictoryController.IsGameWon) return;

        openedGuideFromPause = fromPauseMenu;

        if (!IsPaused)
        {
            IsPaused = true;
            previousTimeScale = Time.timeScale;
            Time.timeScale = pauseTimeScale;
            if (unlockCursorWhenPaused) UnlockCursor();
            PauseStateChanged?.Invoke(true);
        }

        ShowOnlyCard(guideCard);

        if (guideCloseButton != null)
        {
            guideCloseButton.text = fromPauseMenu ? "RETURN TO PAUSE" : "ENTER THE BACKROOMS";
        }

        if (overlay != null) overlay.style.display = DisplayStyle.Flex;
        if (pauseButton != null) pauseButton.style.display = DisplayStyle.None;
        if (guideButton != null) guideButton.style.display = DisplayStyle.None;
    }

    /// <summary>
    /// Closes the guide and either returns to the pause menu or unpauses back into active gameplay.
    /// </summary>
    public void CloseGuide()
    {
        if (openedGuideFromPause)
        {
            ShowOnlyCard(card);
            resumeButton?.Focus();
        }
        else
        {
            if (guideCard != null) guideCard.AddToClassList("is-hidden");
            Resume();
        }
    }

    void UnlockCursor()
    {
        if (cursorUnlocked) return;
        previousLockState = UnityEngine.Cursor.lockState;
        previousCursorVisible = UnityEngine.Cursor.visible;
        UnityEngine.Cursor.lockState = CursorLockMode.None;
        UnityEngine.Cursor.visible = true;
        cursorUnlocked = true;
    }

    void RestoreCursor()
    {
        if (!cursorUnlocked) return;
        UnityEngine.Cursor.lockState = previousLockState;
        UnityEngine.Cursor.visible = previousCursorVisible;
        cursorUnlocked = false;
    }

    // ------------------------------------------------------------- safe area

    /// Keeps the corner HUD buttons inside the device safe area (notch, camera
    /// cut-out, rounded corners). Screen.safeArea is in screen pixels while the
    /// panel lays out in scaled panel units, so the insets are converted with the
    /// panel scale factor. Re-applied when the inset changes - rotating the phone
    /// in landscape moves the cut-out from one side to the other.
    void UpdateSafeArea()
    {
        if (pauseButton == null) return;

        Rect safeArea = Screen.safeArea;
        if (safeArea.width <= 0f || safeArea.height <= 0f)
            safeArea = new Rect(0f, 0f, Screen.width, Screen.height); // bogus reading: assume full screen

        if (safeArea == appliedSafeArea &&
            Screen.width == appliedScreenWidth &&
            Screen.height == appliedScreenHeight)
            return;

        float panelWidth = root.resolvedStyle.width;
        float panelHeight = root.resolvedStyle.height;
        if (float.IsNaN(panelWidth) || float.IsNaN(panelHeight) ||
            panelWidth <= 0f || panelHeight <= 0f)
            return; // layout not resolved yet, retry next frame

        appliedSafeArea = safeArea;
        appliedScreenWidth = Screen.width;
        appliedScreenHeight = Screen.height;

        float toPanelX = panelWidth / Mathf.Max(1f, Screen.width);
        float toPanelY = panelHeight / Mathf.Max(1f, Screen.height);

        // Screen.safeArea is bottom-left based, UI Toolkit positions from top-left.
        float insetRight = Mathf.Max(0f, (Screen.width - safeArea.xMax) * toPanelX);
        float insetTop = Mathf.Max(0f, (Screen.height - safeArea.yMax) * toPanelY);

        appliedInsetRight = insetRight;
        appliedInsetTop = insetTop;

        float rightPos = HudButtonMargin + insetRight;
        float topPos = HudButtonMargin + insetTop;

        pauseButton.style.right = rightPos;
        pauseButton.style.top = topPos;

        if (guideButton != null)
        {
            guideButton.style.right = rightPos + 68f;
            guideButton.style.top = topPos;
        }
    }

    // ------------------------------------------------------------- UI build

    /// Builds the whole overlay in code so the scene only needs this component.
    void BuildUI()
    {
        font = uiFont != null ? uiFont : LoadFont();

        panelSettings = Resources.Load<PanelSettings>("MenuPanelSettings");
        if (panelSettings == null)
        {
            panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            panelSettings.name = "Pause Menu Panel Settings";
            panelSettings.renderMode = PanelRenderMode.ScreenSpaceOverlay;
            panelSettings.sortingOrder = 100;
            panelSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panelSettings.referenceResolution = new Vector2Int(1920, 1080);
            panelSettings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            panelSettings.match = 0.5f;
        }

        document = gameObject.AddComponent<UIDocument>();
        document.panelSettings = panelSettings;

        root = document.rootVisualElement;
        root.AddToClassList("pause-root");

        StyleSheet sheet = Resources.Load<StyleSheet>("Pause menu style");
        if (sheet != null) root.styleSheets.Add(sheet);
        else Debug.LogWarning("PauseMenuController: 'Resources/Pause menu style' stylesheet not found.", this);

        // corner pause / settings button
        pauseButton = new Button(TogglePause);
        pauseButton.AddToClassList("pause-fab");
        VisualElement gearIcon = new VisualElement();
        gearIcon.AddToClassList("pause-fab-icon");
        gearIcon.pickingMode = PickingMode.Ignore;
        pauseButton.Add(gearIcon);
        root.Add(pauseButton);

        // corner guide / help button
        if (showGuideButton)
        {
            guideButton = new Button(() => OpenGuide(fromPauseMenu: false));
            guideButton.AddToClassList("guide-fab");
            Label qMark = MakeLabel("?", "guide-fab-text");
            qMark.pickingMode = PickingMode.Ignore;
            guideButton.Add(qMark);
            root.Add(guideButton);
        }

        // overlay + card
        overlay = new VisualElement();
        overlay.AddToClassList("pause-overlay");
        root.Add(overlay);

        card = new VisualElement();
        card.AddToClassList("pause-card");
        overlay.Add(card);

        card.Add(MakeLabel(headingLabel, "pause-heading"));
        card.Add(MakeLabel(pausedSubtitle, "pause-subheading"));

        resumeButton = MakeButton(resumeLabel, Resume);
        card.Add(resumeButton);

        card.Add(MakeDivider());

        // Icon Hub Grid: Audio, Graphics, Controls, Survival Manual
        VisualElement iconGrid = new VisualElement();
        iconGrid.AddToClassList("pause-icon-grid");
        card.Add(iconGrid);

        iconGrid.Add(MakeIconTile("AUDIO", SurvivalManualArtBuilder.GetAudioIcon(), () => ShowOnlyCard(audioCard)));
        iconGrid.Add(MakeIconTile("GRAPHICS", SurvivalManualArtBuilder.GetGraphicsIcon(), () => ShowOnlyCard(graphicsCard)));
        iconGrid.Add(MakeIconTile("CONTROLS", SurvivalManualArtBuilder.GetControlsIcon(), () => ShowOnlyCard(controlsCard)));
        iconGrid.Add(MakeIconTile("MANUAL", SurvivalManualArtBuilder.GetManualIcon(), () => OpenGuide(fromPauseMenu: true)));

        card.Add(MakeDivider());

        card.Add(MakeButton(exitLabel, OnExitClicked, danger: true));

        // Sub-Cards
        audioCard = BuildAudioCard(card);
        overlay.Add(audioCard);

        graphicsCard = BuildGraphicsCard(card);
        overlay.Add(graphicsCard);

        controlsCard = BuildControlsCard(card);
        overlay.Add(controlsCard);

        guideCard = BuildGuideCard();
        overlay.Add(guideCard);

        ShowMenu(false);
    }

    Button MakeIconTile(string title, Texture2D iconTex, Action onClick)
    {
        Button tile = new Button(onClick);
        tile.AddToClassList("pause-icon-tile");

        VisualElement icon = new VisualElement();
        icon.AddToClassList("pause-icon-tile-img");
        icon.pickingMode = PickingMode.Ignore;
        if (iconTex != null)
            icon.style.backgroundImage = new StyleBackground(iconTex);
        tile.Add(icon);

        Label lbl = MakeLabel(title, "pause-icon-tile-label");
        lbl.pickingMode = PickingMode.Ignore;
        tile.Add(lbl);

        return tile;
    }

    VisualElement BuildAudioCard(VisualElement mainCard)
    {
        VisualElement subCard = new VisualElement();
        subCard.AddToClassList("pause-card");
        subCard.AddToClassList("is-hidden");

        subCard.Add(MakeLabel("AUDIO SETTINGS", "pause-heading"));
        subCard.Add(MakeLabel("SIGNAL AMPLIFICATION", "pause-subheading"));
        subCard.Add(MakeDivider());

        if (showSoundSlider)
            subCard.Add(BuildSettingRow("MASTER VOLUME", GameSettings.MasterVolume, out _, out _,
                v => GameSettings.SetMasterVolume(v)));

        if (showMusicSlider)
            subCard.Add(BuildSettingRow("MUSIC VOLUME", GameSettings.MusicVolume, out _, out _,
                ApplyMusicVolume));

        subCard.Add(MakeDivider());
        subCard.Add(MakeButton("BACK", () => ShowOnlyCard(mainCard)));

        return subCard;
    }

    VisualElement BuildGraphicsCard(VisualElement mainCard)
    {
        VisualElement subCard = new VisualElement();
        subCard.AddToClassList("pause-card");
        subCard.AddToClassList("is-hidden");

        subCard.Add(MakeLabel("GRAPHICS SETTINGS", "pause-heading"));
        subCard.Add(MakeLabel("VIDEO & DISPLAY", "pause-subheading"));
        subCard.Add(MakeDivider());

        if (showBrightnessSlider)
            subCard.Add(BuildSettingRow("BRIGHTNESS", GameSettings.Brightness, out _, out _,
                v => GameSettings.SetBrightness(v)));

        if (showGraphicsOption)
            subCard.Add(BuildGraphicsSelector());

        if (showFrameRateOption)
            subCard.Add(BuildFrameRateSelector());

        subCard.Add(BuildVSyncSelector());

        subCard.Add(MakeDivider());
        subCard.Add(MakeButton("BACK", () => ShowOnlyCard(mainCard)));

        return subCard;
    }

    /// A labelled slider row with a live percentage readout.
    VisualElement BuildSettingRow(string labelText, float initialValue,
        out Label valueLabel, out Slider slider, Action<float> onChanged,
        float minValue = 0f, float maxValue = 100f, bool isSensitivity = false)
    {
        VisualElement setting = new VisualElement();
        setting.AddToClassList("pause-setting");

        VisualElement row = new VisualElement();
        row.AddToClassList("pause-setting-row");
        setting.Add(row);

        row.Add(MakeLabel(labelText, "pause-setting-label"));

        float displayVal = isSensitivity ? initialValue * 100f : initialValue * 100f;
        Label valueText = MakeLabel(Mathf.RoundToInt(displayVal) + "%", "pause-setting-value");
        row.Add(valueText);
        valueLabel = valueText;

        Slider settingSlider = new Slider(minValue, maxValue);
        settingSlider.AddToClassList("pause-slider");
        settingSlider.SetValueWithoutNotify(displayVal);
        setting.Add(settingSlider);
        slider = settingSlider;

        settingSlider.RegisterValueChangedCallback(evt =>
        {
            float v = isSensitivity ? Mathf.Clamp(evt.newValue / 100f, 0.1f, 2f) : Mathf.Clamp01(evt.newValue / 100f);
            valueText.text = Mathf.RoundToInt(evt.newValue) + "%";
            onChanged(v);
        });

        return setting;
    }

    VisualElement BuildGraphicsSelector()
    {
        VisualElement setting = new VisualElement();
        setting.AddToClassList("pause-setting");

        VisualElement row = new VisualElement();
        row.AddToClassList("pause-setting-row");
        setting.Add(row);

        row.Add(MakeLabel("GRAPHICS QUALITY", "pause-setting-label"));

        VisualElement selectorBar = new VisualElement();
        selectorBar.AddToClassList("pause-segmented-bar");

        string[] names = QualitySettings.names;
        bool isMobile = PlatformUtils.IsMobile;
        if (names != null && names.Length > 0)
        {
            int current = GameSettings.QualityLevel >= 0
                ? GameSettings.QualityLevel
                : QualitySettings.GetQualityLevel();
            current = Mathf.Clamp(current, 0, names.Length - 1);

            var buttons = new System.Collections.Generic.List<Button>();
            for (int i = 0; i < names.Length; i++)
            {
                if (isMobile && names[i].IndexOf("PC", StringComparison.OrdinalIgnoreCase) >= 0)
                    continue;

                int qualityIndex = i;
                Button btn = new Button();
                btn.text = names[i].ToUpper();
                btn.AddToClassList("pause-segmented-pill");
                if (font != null) btn.style.unityFont = font;
                if (qualityIndex == current) btn.AddToClassList("is-pause-pill-active");

                btn.clicked += () =>
                {
                    foreach (var b in buttons) b.RemoveFromClassList("is-pause-pill-active");
                    btn.AddToClassList("is-pause-pill-active");
                    GameSettings.SetQualityLevel(qualityIndex);
                };

                buttons.Add(btn);
                selectorBar.Add(btn);
            }
        }
        setting.Add(selectorBar);
        return setting;
    }

    VisualElement BuildFrameRateSelector()
    {
        VisualElement setting = new VisualElement();
        setting.AddToClassList("pause-setting");

        VisualElement row = new VisualElement();
        row.AddToClassList("pause-setting-row");
        setting.Add(row);

        row.Add(MakeLabel("TARGET FPS", "pause-setting-label"));

        VisualElement selectorBar = new VisualElement();
        selectorBar.AddToClassList("pause-segmented-bar");

        var options = new string[] { "30 FPS", "60 FPS", "MAX" };
        var fpsValues = new int[] { 30, 60, -1 };

        int currentFps = GameSettings.TargetFrameRate;
        int selectedIndex = 1;
        if (currentFps == 30) selectedIndex = 0;
        else if (currentFps <= 0 || currentFps > 60) selectedIndex = 2;

        var buttons = new System.Collections.Generic.List<Button>();
        for (int i = 0; i < options.Length; i++)
        {
            int fpsIndex = i;
            Button btn = new Button();
            btn.text = options[i];
            btn.AddToClassList("pause-segmented-pill");
            if (font != null) btn.style.unityFont = font;
            if (fpsIndex == selectedIndex) btn.AddToClassList("is-pause-pill-active");

            btn.clicked += () =>
            {
                foreach (var b in buttons) b.RemoveFromClassList("is-pause-pill-active");
                btn.AddToClassList("is-pause-pill-active");
                GameSettings.SetTargetFrameRate(fpsValues[fpsIndex]);
            };

            buttons.Add(btn);
            selectorBar.Add(btn);
        }

        setting.Add(selectorBar);
        return setting;
    }

    VisualElement BuildVSyncSelector()
    {
        VisualElement setting = new VisualElement();
        setting.AddToClassList("pause-setting");

        VisualElement row = new VisualElement();
        row.AddToClassList("pause-setting-row");
        setting.Add(row);

        row.Add(MakeLabel("VSYNC", "pause-setting-label"));

        VisualElement selectorBar = new VisualElement();
        selectorBar.AddToClassList("pause-segmented-bar");

        string[] options = { "OFF", "ON" };
        bool currentVSync = GameSettings.VSyncEnabled;
        int selectedIndex = currentVSync ? 1 : 0;

        var buttons = new System.Collections.Generic.List<Button>();
        for (int i = 0; i < options.Length; i++)
        {
            bool enableVSync = (i == 1);
            Button btn = new Button();
            btn.text = options[i];
            btn.AddToClassList("pause-segmented-pill");
            if (font != null) btn.style.unityFont = font;
            if (i == selectedIndex) btn.AddToClassList("is-pause-pill-active");

            btn.clicked += () =>
            {
                foreach (var b in buttons) b.RemoveFromClassList("is-pause-pill-active");
                btn.AddToClassList("is-pause-pill-active");
                GameSettings.SetVSync(enableVSync);
            };

            buttons.Add(btn);
            selectorBar.Add(btn);
        }

        setting.Add(selectorBar);
        return setting;
    }

    VisualElement BuildControlsCard(VisualElement mainCard)
    {
        VisualElement cCard = new VisualElement();
        cCard.AddToClassList("pause-card");
        cCard.AddToClassList("is-hidden");

        cCard.Add(MakeLabel("CONTROLS", "pause-heading"));
        bool isMobile = PlatformUtils.IsMobile;
        cCard.Add(MakeLabel(isMobile ? "MOBILE TOUCH CONTROLS" : "KEYBOARD & MOUSE", "pause-subheading"));
        cCard.Add(MakeDivider());

        if (showSensitivitySlider)
        {
            cCard.Add(BuildSettingRow("LOOK SENSITIVITY", GameSettings.Sensitivity, out _, out _,
                v => GameSettings.SetSensitivity(v),
                minValue: 10f, maxValue: 200f, isSensitivity: true));
            cCard.Add(MakeDivider());
        }

        if (isMobile)
        {
            cCard.Add(MakeControlRow("LEFT JOYSTICK", "MOVE AROUND"));
            cCard.Add(MakeControlRow("RIGHT SCREEN", "SWIPE TO LOOK"));
            cCard.Add(MakeControlRow("FLASHLIGHT ICON", "TOGGLE FLASHLIGHT"));
            cCard.Add(MakeControlRow("SPRINT ICON", "HOLD TO SPRINT"));
            cCard.Add(MakeControlRow("TAP PROMPT", "TAKE ALMOND WATER / ENTER VENT"));
            cCard.Add(MakeControlRow("CHALK BUTTON [X]", "DRAW OR CYCLE MARK (X, ->, V)"));
            cCard.Add(MakeControlRow("TOP RIGHT GEAR", "PAUSE & SETTINGS"));
        }
        else
        {
            cCard.Add(MakeControlRow("W A S D", "MOVE"));
            cCard.Add(MakeControlRow("MOUSE", "LOOK AROUND"));
            cCard.Add(MakeControlRow("E", "TAKE ALMOND WATER / INTERACT / VENT"));
            cCard.Add(MakeControlRow("Q", "DRINK ALMOND WATER (RESTORES SANITY)"));
            cCard.Add(MakeControlRow("X", "DRAW CHALK MARK ON WALL"));
            cCard.Add(MakeControlRow("V", "CYCLE CHALK SYMBOL (X, ->, V)"));
            cCard.Add(MakeControlRow("F", "FLASHLIGHT"));
            cCard.Add(MakeControlRow("SHIFT", "SPRINT"));
            cCard.Add(MakeControlRow("SPACE", "JUMP"));
            cCard.Add(MakeControlRow("ESC", "PAUSE / SETTINGS"));
        }

        cCard.Add(MakeDivider());
        cCard.Add(MakeButton("BACK", () => ShowOnlyCard(mainCard)));

        return cCard;
    }

    VisualElement MakeControlRow(string key, string desc)
    {
        VisualElement row = new VisualElement();
        row.AddToClassList("pause-control-row");
        row.style.flexShrink = 0;

        Label keyLabel = MakeLabel(key, "pause-control-key");
        Label descLabel = MakeLabel(desc, "pause-control-desc");

        row.Add(keyLabel);
        row.Add(descLabel);
        return row;
    }

    VisualElement BuildGuideCard()
    {
        VisualElement gCard = new VisualElement();
        gCard.AddToClassList("guide-card");
        gCard.AddToClassList("is-hidden");

        gCard.Add(MakeLabel("SURVIVAL MANUAL", "pause-heading"));
        gCard.Add(MakeLabel("LEVEL 0 // VISUAL FIELD PROTOCOLS", "pause-subheading"));

        // Tab row
        VisualElement tabs = new VisualElement();
        tabs.AddToClassList("guide-tabs");
        gCard.Add(tabs);

        Button tabEntities = new Button { text = "ENTITIES & EVASION" };
        tabEntities.AddToClassList("guide-tab-btn");
        tabEntities.AddToClassList("guide-tab-btn--active");
        ApplyFont(tabEntities);
        tabs.Add(tabEntities);

        Button tabSurvival = new Button { text = "VENTS, CHALK & SURVIVAL" };
        tabSurvival.AddToClassList("guide-tab-btn");
        ApplyFont(tabSurvival);
        tabs.Add(tabSurvival);

        Button tabControls = new Button { text = "CONTROLS" };
        tabControls.AddToClassList("guide-tab-btn");
        ApplyFont(tabControls);
        tabs.Add(tabControls);

        // Scroll container
        ScrollView scroll = new ScrollView(ScrollViewMode.Vertical);
        scroll.AddToClassList("guide-scroll");
        scroll.verticalScrollerVisibility = ScrollerVisibility.Auto;
        gCard.Add(scroll);

        // --- SECTION 1: ENTITIES & EVASION ---
        VisualElement secEntities = new VisualElement();
        secEntities.AddToClassList("guide-section");
        secEntities.style.flexShrink = 0;
        scroll.Add(secEntities);

        secEntities.Add(MakeVisualGuideCard(
            SurvivalManualArtBuilder.GetEntityEscapeImage(),
            "HOW TO ESCAPE BACTERIA & HOUND",
            "Keep your flashlight OFF ([F]) while traveling—light doubles detection range from 12m to 24m! To break a chase, take two sharp 90° turns around consecutive corners, break line of sight, and stop sprinting so it searches your last seen spot.",
            isDanger: true));

        secEntities.Add(MakeVisualGuideCard(
            SurvivalManualArtBuilder.GetSmilyFaceCardImage(),
            "THE SMILY FACE ANOMALY & PHANTOMS",
            "When sanity drops below 65%, fake hallucination entities wander the halls—they dissolve into smoke when you approach them. Beware: drawing chalk on walls has a rare chance to summon the Smily Face apparition (-20% Sanity)!",
            isDanger: true));

        // --- SECTION 2: VENTS, CHALK & SURVIVAL ---
        VisualElement secSurvival = new VisualElement();
        secSurvival.AddToClassList("guide-section");
        secSurvival.AddToClassList("is-hidden");
        secSurvival.style.flexShrink = 0;
        scroll.Add(secSurvival);

        secSurvival.Add(MakeVisualGuideCard(
            SurvivalManualArtBuilder.GetVentHidingImage(),
            "HOW TO USE WALL VENTS & LOCKERS",
            "Approach any lower wall vent grille or room locker and press [E] (or tap the prompt) to crawl inside. Entities cannot see or catch you inside vents, and your stamina & sanity slowly recover. Never enter if the entity is right behind you (TOO CLOSE).",
            isDanger: false));

        secSurvival.Add(MakeVisualGuideCard(
            SurvivalManualArtBuilder.GetChalkMarksImage(),
            "HOW TO USE WALL CHALK MARKS",
            "Stand near any wall and press [X] (or tap the right-side Chalk button) to draw a symbol: [X] marks Dead Ends / Danger, [->] points toward the Exit, and [V] marks Cleared Rooms. Press [V] to cycle symbols.",
            isDanger: false));

        secSurvival.Add(MakeVisualGuideCard(
            SurvivalManualArtBuilder.GetSanityAndWaterImage(),
            "ALMOND WATER & FLOODED ZONES",
            "Grab Almond Water bottles ([E]) and drink them ([Q]) whenever Sanity drops below 50%. Avoid running in flooded water rooms—water splashes alert Bacteria from across the map and draw him straight to your position!",
            isDanger: true));

        // --- SECTION 3: CONTROLS ---
        VisualElement secControls = new VisualElement();
        secControls.AddToClassList("guide-section");
        secControls.AddToClassList("is-hidden");
        secControls.style.flexShrink = 0;
        scroll.Add(secControls);

        bool isMobile = PlatformUtils.IsMobile;

        secControls.Add(MakeGuideBox(
            isMobile ? "MOBILE TOUCH CONTROLS" : "KEYBOARD & MOUSE CONTROLS",
            isMobile
                ? "Controls are calibrated for touchscreens with full device notch / safe-area support."
                : "Standard first-person PC controls with mouse aiming.",
            false));

        if (isMobile)
        {
            secControls.Add(MakeControlRow("LEFT JOYSTICK", "DRAG THUMB TO MOVE"));
            secControls.Add(MakeControlRow("RIGHT SCREEN", "SWIPE ANYWHERE TO AIM CAMERA"));
            secControls.Add(MakeControlRow("TORCH ICON", "TOGGLE FLASHLIGHT ON / OFF"));
            secControls.Add(MakeControlRow("SPRINT ICON", "HOLD TO RUN (WARNING: LOUD NOISE!)"));
            secControls.Add(MakeControlRow("TAP PROMPT", "TAKE ALMOND WATER / ENTER VENT"));
            secControls.Add(MakeControlRow("ALMOND BUTTON", "DRINK ALMOND WATER (RESTORES SANITY)"));
            secControls.Add(MakeControlRow("CHALK BUTTON [X]", "DRAW CHALK MARK / CYCLE MARK"));
            secControls.Add(MakeControlRow("GEAR ICON", "PAUSE, SENSITIVITY, SOUND & VIDEO"));
        }
        else
        {
            secControls.Add(MakeControlRow("W A S D", "MOVE AROUND CORRIDORS"));
            secControls.Add(MakeControlRow("MOUSE", "AIM & LOOK AROUND"));
            secControls.Add(MakeControlRow("E", "TAKE ALMOND WATER / ENTER VENT / DOOR"));
            secControls.Add(MakeControlRow("Q", "DRINK ALMOND WATER (RESTORES SANITY)"));
            secControls.Add(MakeControlRow("X", "DRAW CHALK MARK ON WALL"));
            secControls.Add(MakeControlRow("V", "CYCLE CHALK SYMBOL (X, ->, V)"));
            secControls.Add(MakeControlRow("F", "TOGGLE FLASHLIGHT"));
            secControls.Add(MakeControlRow("SHIFT (HOLD)", "SPRINT (WARNING: LOUD NOISE!)"));
            secControls.Add(MakeControlRow("SPACE", "JUMP"));
            secControls.Add(MakeControlRow("ESC", "PAUSE MENU"));
        }

        // Tab click events
        tabEntities.clicked += () =>
        {
            tabEntities.AddToClassList("guide-tab-btn--active");
            tabSurvival.RemoveFromClassList("guide-tab-btn--active");
            tabControls.RemoveFromClassList("guide-tab-btn--active");

            secEntities.RemoveFromClassList("is-hidden");
            secSurvival.AddToClassList("is-hidden");
            secControls.AddToClassList("is-hidden");
        };

        tabSurvival.clicked += () =>
        {
            tabEntities.RemoveFromClassList("guide-tab-btn--active");
            tabSurvival.AddToClassList("guide-tab-btn--active");
            tabControls.RemoveFromClassList("guide-tab-btn--active");

            secEntities.AddToClassList("is-hidden");
            secSurvival.RemoveFromClassList("is-hidden");
            secControls.AddToClassList("is-hidden");
        };

        tabControls.clicked += () =>
        {
            tabEntities.RemoveFromClassList("guide-tab-btn--active");
            tabSurvival.RemoveFromClassList("guide-tab-btn--active");
            tabControls.AddToClassList("guide-tab-btn--active");

            secEntities.AddToClassList("is-hidden");
            secSurvival.AddToClassList("is-hidden");
            secControls.RemoveFromClassList("is-hidden");
        };

        // Footer
        VisualElement footer = new VisualElement();
        footer.AddToClassList("guide-footer");
        gCard.Add(footer);

        Button replaySubtitlesBtn = MakeButton("PLAY HUD SUBTITLES", () =>
        {
            CloseGuide();
            Resume();
            SurvivalDialogueHUD.Instance?.ReplaySurvivalIntro();
        });
        replaySubtitlesBtn.AddToClassList("guide-footer-btn");
        footer.Add(replaySubtitlesBtn);

        guideCloseButton = MakeButton("RETURN TO PAUSE", CloseGuide);
        guideCloseButton.AddToClassList("guide-footer-btn");
        footer.Add(guideCloseButton);

        return gCard;
    }

    VisualElement MakeVisualGuideCard(Texture2D imageTex, string title, string desc, bool isDanger)
    {
        VisualElement box = new VisualElement();
        box.AddToClassList("guide-visual-card");
        if (isDanger) box.AddToClassList("guide-visual-card--danger");
        box.style.flexShrink = 0;

        VisualElement img = new VisualElement();
        img.AddToClassList("guide-visual-img");
        img.pickingMode = PickingMode.Ignore;
        if (imageTex != null)
            img.style.backgroundImage = new StyleBackground(imageTex);
        box.Add(img);

        VisualElement body = new VisualElement();
        body.AddToClassList("guide-visual-body");
        box.Add(body);

        Label titleLabel = MakeLabel(title, "guide-box-title");
        if (isDanger) titleLabel.AddToClassList("guide-box-title--danger");
        body.Add(titleLabel);

        Label descLabel = MakeLabel(desc, "guide-box-desc");
        body.Add(descLabel);

        return box;
    }

    VisualElement MakeGuideBox(string title, string desc, bool isDanger)
    {
        VisualElement box = new VisualElement();
        box.AddToClassList("guide-box");
        if (isDanger) box.AddToClassList("guide-box--danger");
        box.style.flexShrink = 0;

        Label titleLabel = MakeLabel(title, "guide-box-title");
        if (isDanger) titleLabel.AddToClassList("guide-box-title--danger");
        box.Add(titleLabel);

        Label descLabel = MakeLabel(desc, "guide-box-desc");
        box.Add(descLabel);

        return box;
    }

    /// Music slider: saves through GameSettings and updates the live ambience.
    void ApplyMusicVolume(float value)
    {
        GameSettings.SetMusicVolume(value);

        if (ambience == null)
            ambience = FindAnyObjectByType<BackroomsAmbience>(FindObjectsInactive.Include);
        if (ambience != null)
            ambience.SetVolume(value);
    }

    Label MakeLabel(string text, string ussClass)
    {
        Label label = new Label(text);
        if (!string.IsNullOrEmpty(ussClass)) label.AddToClassList(ussClass);
        ApplyFont(label);
        return label;
    }

    Button MakeButton(string text, Action onClick, bool danger = false)
    {
        Button button = new Button(onClick) { text = text };
        button.AddToClassList("pause-button");
        if (danger) button.AddToClassList("pause-button--danger");
        ApplyFont(button);
        return button;
    }

    VisualElement MakeDivider()
    {
        VisualElement divider = new VisualElement();
        divider.AddToClassList("pause-divider");
        return divider;
    }

    void ApplyFont(VisualElement element)
    {
        if (font != null) element.style.unityFontDefinition = new StyleFontDefinition(font);
    }

    Font LoadFont()
    {
        if (string.IsNullOrEmpty(fontResourcePath)) return null;
        return Resources.Load<Font>(fontResourcePath);
    }
}
