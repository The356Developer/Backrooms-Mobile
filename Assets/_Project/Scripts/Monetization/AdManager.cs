using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UIElements;
#if GOOGLE_MOBILE_ADS
using GoogleMobileAds.Api;
using GoogleMobileAds.Ump.Api;
#endif

/// <summary>
/// Centralized monetization and ad orchestrator for Backrooms No Exit.
/// Handles Google Mobile Ads (AdMob) Rewarded Ads (Revives) and Interstitial Ads,
/// with UMP consent, main-thread event dispatching, exponential backoff retries,
/// intelligent frequency capping, and an Editor-only CRT ad simulator.
/// </summary>
public class AdManager : MonoBehaviour
{
    public static AdManager Instance { get; private set; }

    // Official Google AdMob Android Test Ad Unit IDs (used in Editor / Development Builds)
    const string AndroidTestRewardedId = "ca-app-pub-3940256099942544/5224354917";
    const string AndroidTestInterstitialId = "ca-app-pub-3940256099942544/1033173712";

#pragma warning disable CS0414
    [Header("AdMob Configuration (Android Production)")]
    [Tooltip("Official AdMob App ID for Android.")]
    [SerializeField] string adMobAppId = "ca-app-pub-6774620515484669~7634094699";
    [Tooltip("Official AdMob Rewarded Ad Unit ID (Revive).")]
    [SerializeField] string rewardedAdUnitId = "ca-app-pub-6774620515484669/9222395533";
    [Tooltip("Official AdMob Interstitial Ad Unit ID (Death Screens).")]
    [SerializeField] string interstitialAdUnitId = "ca-app-pub-6774620515484669/9497132864";
#pragma warning restore CS0414

    [Header("Pacing & Frequency Capping")]
    [Tooltip("Minimum survival duration in seconds required to trigger an interstitial ad (prevents punishment on fast deaths).")]
    [SerializeField] float minSurvivalSeconds = 40f;
    [Tooltip("Minimum cooldown in seconds between full-screen interstitial ads.")]
    [SerializeField] float interstitialCooldownSeconds = 180f;
    [Tooltip("Show interstitial every Nth death (e.g. 2 = every second death).")]
    [SerializeField] int interstitialDeathInterval = 2;
    [Tooltip("Maximum revives permitted per level run to maintain horror tension.")]
    [SerializeField] int maxRevivesPerRun = 1;

    [Header("Simulation & Testing (Editor Only)")]
    [Tooltip("If true in the Unity Editor, shows an analog-horror CRT ad simulation popup.")]
    [SerializeField] bool enableEditorSimulation = true;
    [Tooltip("Duration in seconds for simulated ads in the Editor.")]
    [SerializeField] float simulationDuration = 2.4f;

    // Runtime tracking
    int deathCounter = 0;
    int revivesUsedThisRun = 0;
    float lastInterstitialTimestamp = -999f;
    float lastRunSurvivalTime = 0f;
    bool isShowingAd = false;

    // Simulation UI elements (Editor only)
    UIDocument simDocument;
    VisualElement simBackdrop;
    Label simTitleLabel;
    Label simTimerLabel;
    Button simSkipButton;
    Action pendingRewardAction;
    Action pendingCompleteAction;

#if GOOGLE_MOBILE_ADS
    RewardedAd rewardedAd;
    InterstitialAd interstitialAd;
    bool gmaInitStarted = false;
    bool isGmaInitialized = false;
    bool isLoadingRewarded = false;
    bool isLoadingInterstitial = false;
    int rewardedRetryAttempt = 0;
    int interstitialRetryAttempt = 0;
    Coroutine rewardedRetryRoutine;
    Coroutine interstitialRetryRoutine;

    string ActiveRewardedId => (Debug.isDebugBuild || Application.isEditor) ? AndroidTestRewardedId : rewardedAdUnitId;
    string ActiveInterstitialId => (Debug.isDebugBuild || Application.isEditor) ? AndroidTestInterstitialId : interstitialAdUnitId;
#endif

    /// <summary>
    /// Checks if a player is eligible to revive via rewarded ad in the current run.
    /// </summary>
    public bool CanShowRevive => revivesUsedThisRun < maxRevivesPerRun;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoInitialize()
    {
        if (Instance == null)
        {
            GameObject go = new GameObject("AdManager");
            Instance = go.AddComponent<AdManager>();
            DontDestroyOnLoad(go);
        }
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        if (Application.isEditor)
        {
            BuildSimulationUI();
        }

        InitializeAds();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
#if GOOGLE_MOBILE_ADS
        rewardedAd?.Destroy();
        interstitialAd?.Destroy();
#endif
    }

    void InitializeAds()
    {
#if GOOGLE_MOBILE_ADS
        // Ensure all AdMob & UMP callbacks execute safely on the Unity main thread
        MobileAds.RaiseAdEventsOnUnityMainThread = true;

        Debug.Log($"[AdManager] Starting UMP consent check (DebugBuild={Debug.isDebugBuild})...");
        var consentRequest = new ConsentRequestParameters();
        ConsentInformation.Update(consentRequest, updateError =>
        {
            if (updateError != null)
            {
                Debug.LogWarning("[AdManager] UMP consent update failed: " + updateError.Message);
                StartMobileAdsSdk();
                return;
            }

            ConsentForm.LoadAndShowConsentFormIfRequired(formError =>
            {
                if (formError != null)
                {
                    Debug.LogWarning("[AdManager] UMP consent form error: " + formError.Message);
                }
                StartMobileAdsSdk();
            });
        });
#else
        Debug.Log("[AdManager] GOOGLE_MOBILE_ADS symbol not defined; running without AdMob SDK.");
#endif
    }

#if GOOGLE_MOBILE_ADS
    void StartMobileAdsSdk()
    {
        if (gmaInitStarted) return;
        gmaInitStarted = true;

        Debug.Log("[AdManager] Initializing Google Mobile Ads SDK...");
        MobileAds.Initialize(initStatus =>
        {
            Debug.Log("[AdManager] Google Mobile Ads initialized successfully.");
            isGmaInitialized = true;
            LoadRewardedAd();
            LoadInterstitialAd();
        });
    }
#endif

    // =========================================================================
    // PUBLIC INTERFACE: REWARDED (REVIVE)
    // =========================================================================

    /// <summary>
    /// Displays a rewarded video ad for resuscitation/revive.
    /// </summary>
    public void ShowRewardedRevive(Action onReward, Action onFailedOrSkipped = null)
    {
        if (isShowingAd)
        {
            Debug.LogWarning("[AdManager] Ad is already being presented.");
            return;
        }

        if (!CanShowRevive)
        {
            Debug.LogWarning("[AdManager] Maximum revives reached for this run.");
            onFailedOrSkipped?.Invoke();
            return;
        }

#if GOOGLE_MOBILE_ADS
        if (isGmaInitialized && rewardedAd != null && rewardedAd.CanShowAd())
        {
            RewardedAd adToShow = rewardedAd;
            rewardedAd = null; // Consume reference immediately so it cannot be double-shown
            isShowingAd = true;

            bool earnedReward = false;
            bool finished = false;

            adToShow.OnAdFullScreenContentClosed += () =>
            {
                if (finished) return;
                finished = true;
                isShowingAd = false;

                if (earnedReward)
                {
                    revivesUsedThisRun++;
                    Debug.Log($"[AdManager] Rewarded ad closed with reward. Revives used: {revivesUsedThisRun}");
                    onReward?.Invoke();
                }
                else
                {
                    Debug.Log("[AdManager] Rewarded ad closed without earning reward.");
                    onFailedOrSkipped?.Invoke();
                }

                adToShow.Destroy();
                LoadRewardedAd(); // Preload next
            };

            adToShow.OnAdFullScreenContentFailed += error =>
            {
                if (finished) return;
                finished = true;
                isShowingAd = false;

                Debug.LogWarning("[AdManager] Rewarded ad failed to show: " + error);
                onFailedOrSkipped?.Invoke();

                adToShow.Destroy();
                LoadRewardedAd();
            };

            adToShow.Show(reward =>
            {
                earnedReward = true;
                Debug.Log("[AdManager] Reward earned; waiting for ad close to resume gameplay.");
            });
            return;
        }
        else if (isGmaInitialized && rewardedAd == null && !isLoadingRewarded)
        {
            // Trigger an immediate reload for subsequent attempts
            LoadRewardedAd();
        }
#endif

        if (Application.isEditor && enableEditorSimulation)
        {
            isShowingAd = true;
            StartCoroutine(RunSimulationRoutine(
                title: "RECOVERING SIGNAL // EMERGENCY BROADCAST TRANSMISSION",
                isRewarded: true,
                onSuccess: () =>
                {
                    isShowingAd = false;
                    revivesUsedThisRun++;
                    onReward?.Invoke();
                },
                onFailed: () =>
                {
                    isShowingAd = false;
                    onFailedOrSkipped?.Invoke();
                }
            ));
        }
        else
        {
            Debug.LogWarning("[AdManager] Rewarded ad not ready yet.");
            onFailedOrSkipped?.Invoke();
        }
    }

    // =========================================================================
    // PUBLIC INTERFACE: INTERSTITIAL
    // =========================================================================

    /// <summary>
    /// Evaluates frequency capping, survival duration, and death counter.
    /// If eligible and an ad is ready, shows an interstitial and invokes onComplete when closed.
    /// Otherwise immediately invokes onComplete.
    /// </summary>
    public void TryShowInterstitial(Action onComplete)
    {
        if (isShowingAd)
        {
            return;
        }

        deathCounter++;
        float timeSinceLastAd = Time.unscaledTime - lastInterstitialTimestamp;

        bool cooldownPassed = timeSinceLastAd >= interstitialCooldownSeconds;
        bool survivalTimePassed = lastRunSurvivalTime >= minSurvivalSeconds;
        bool frequencyIntervalMet = (deathCounter % interstitialDeathInterval) == 0;

        Debug.Log($"[AdManager] Interstitial Check -> Deaths: {deathCounter}, TimeSinceLast: {timeSinceLastAd:F1}s, RunTime: {lastRunSurvivalTime:F1}s | Eligible: {cooldownPassed && survivalTimePassed && frequencyIntervalMet}");

        if (!cooldownPassed || !survivalTimePassed || !frequencyIntervalMet)
        {
            onComplete?.Invoke();
            return;
        }

#if GOOGLE_MOBILE_ADS
        if (isGmaInitialized && interstitialAd != null && interstitialAd.CanShowAd())
        {
            InterstitialAd adToShow = interstitialAd;
            interstitialAd = null;
            isShowingAd = true;
            lastInterstitialTimestamp = Time.unscaledTime;

            bool finished = false;
            adToShow.OnAdFullScreenContentClosed += () =>
            {
                if (finished) return;
                finished = true;
                isShowingAd = false;
                onComplete?.Invoke();
                adToShow.Destroy();
                LoadInterstitialAd(); // Preload next
            };
            adToShow.OnAdFullScreenContentFailed += err =>
            {
                if (finished) return;
                finished = true;
                isShowingAd = false;
                Debug.LogWarning("[AdManager] Interstitial failed to show: " + err);
                onComplete?.Invoke();
                adToShow.Destroy();
                LoadInterstitialAd();
            };

            adToShow.Show();
            return;
        }
        else if (isGmaInitialized && interstitialAd == null && !isLoadingInterstitial)
        {
            LoadInterstitialAd();
        }
#endif

        if (Application.isEditor && enableEditorSimulation)
        {
            isShowingAd = true;
            lastInterstitialTimestamp = Time.unscaledTime;
            StartCoroutine(RunSimulationRoutine(
                title: "TRANSMISSION INTERRUPTION // INTERSTITIAL BROADCAST",
                isRewarded: false,
                onSuccess: () =>
                {
                    isShowingAd = false;
                    onComplete?.Invoke();
                },
                onFailed: () =>
                {
                    isShowingAd = false;
                    onComplete?.Invoke();
                }
            ));
        }
        else
        {
            onComplete?.Invoke();
        }
    }

    /// <summary>
    /// Records survival duration of the run for ad-gating logic.
    /// </summary>
    public void RecordSurvivalTime(float seconds)
    {
        lastRunSurvivalTime = seconds;
    }

    /// <summary>
    /// Resets per-run state when starting or reloading a level.
    /// </summary>
    public void ResetRunState()
    {
        revivesUsedThisRun = 0;
        lastRunSurvivalTime = 0f;
    }

    // =========================================================================
    // SDK AD LOADING (ADMOB) WITH EXPONENTIAL BACKOFF RETRIES
    // =========================================================================

#if GOOGLE_MOBILE_ADS
    void LoadRewardedAd()
    {
        if (!isGmaInitialized || isLoadingRewarded) return;
        isLoadingRewarded = true;

        if (rewardedAd != null)
        {
            rewardedAd.Destroy();
            rewardedAd = null;
        }

        var adRequest = new AdRequest();
        RewardedAd.Load(ActiveRewardedId, adRequest, (ad, error) =>
        {
            isLoadingRewarded = false;
            if (error != null || ad == null)
            {
                Debug.LogWarning("[AdManager] Failed to load Rewarded Ad: " + error);
                ScheduleRewardedRetry();
                return;
            }

            rewardedRetryAttempt = 0;
            rewardedAd = ad;
            Debug.Log("[AdManager] Rewarded Ad successfully loaded.");
        });
    }

    void ScheduleRewardedRetry()
    {
        if (rewardedRetryRoutine != null) StopCoroutine(rewardedRetryRoutine);
        float delay = Mathf.Min(60f, 5f * Mathf.Pow(2f, rewardedRetryAttempt));
        rewardedRetryAttempt = Mathf.Min(rewardedRetryAttempt + 1, 4);
        rewardedRetryRoutine = StartCoroutine(RetryAfterDelay(delay, () =>
        {
            rewardedRetryRoutine = null;
            LoadRewardedAd();
        }));
    }

    void LoadInterstitialAd()
    {
        if (!isGmaInitialized || isLoadingInterstitial) return;
        isLoadingInterstitial = true;

        if (interstitialAd != null)
        {
            interstitialAd.Destroy();
            interstitialAd = null;
        }

        var adRequest = new AdRequest();
        InterstitialAd.Load(ActiveInterstitialId, adRequest, (ad, error) =>
        {
            isLoadingInterstitial = false;
            if (error != null || ad == null)
            {
                Debug.LogWarning("[AdManager] Failed to load Interstitial Ad: " + error);
                ScheduleInterstitialRetry();
                return;
            }

            interstitialRetryAttempt = 0;
            interstitialAd = ad;
            Debug.Log("[AdManager] Interstitial Ad successfully loaded.");
        });
    }

    void ScheduleInterstitialRetry()
    {
        if (interstitialRetryRoutine != null) StopCoroutine(interstitialRetryRoutine);
        float delay = Mathf.Min(60f, 5f * Mathf.Pow(2f, interstitialRetryAttempt));
        interstitialRetryAttempt = Mathf.Min(interstitialRetryAttempt + 1, 4);
        interstitialRetryRoutine = StartCoroutine(RetryAfterDelay(delay, () =>
        {
            interstitialRetryRoutine = null;
            LoadInterstitialAd();
        }));
    }

    IEnumerator RetryAfterDelay(float seconds, Action onRetry)
    {
        yield return new WaitForSecondsRealtime(seconds);
        onRetry?.Invoke();
    }
#endif

    // =========================================================================
    // ANALOG HORROR CRT IN-GAME SIMULATION (EDITOR ONLY)
    // =========================================================================

    void BuildSimulationUI()
    {
        simDocument = gameObject.AddComponent<UIDocument>();
        simDocument.panelSettings = Resources.Load<PanelSettings>("MenuPanelSettings");
        simDocument.sortingOrder = 200;

        VisualElement root = simDocument.rootVisualElement;
        if (root == null) return;

        root.style.position = Position.Absolute;
        root.style.left = 0;
        root.style.right = 0;
        root.style.top = 0;
        root.style.bottom = 0;
        root.pickingMode = PickingMode.Ignore;

        simBackdrop = new VisualElement();
        simBackdrop.style.position = Position.Absolute;
        simBackdrop.style.left = 0;
        simBackdrop.style.right = 0;
        simBackdrop.style.top = 0;
        simBackdrop.style.bottom = 0;
        simBackdrop.style.backgroundColor = new Color(0.04f, 0.04f, 0.05f, 0.95f);
        simBackdrop.style.alignItems = Align.Center;
        simBackdrop.style.justifyContent = Justify.Center;
        simBackdrop.style.display = DisplayStyle.None;
        root.Add(simBackdrop);

        VisualElement card = new VisualElement();
        card.style.width = 540;
        card.style.paddingLeft = 32;
        card.style.paddingRight = 32;
        card.style.paddingTop = 28;
        card.style.paddingBottom = 28;
        card.style.backgroundColor = new Color(0.08f, 0.08f, 0.09f, 0.98f);
        card.style.borderLeftWidth = 4;
        card.style.borderLeftColor = new Color(0.95f, 0.75f, 0.2f, 1f); // Amber signal
        simBackdrop.Add(card);

        simTitleLabel = new Label("EMERGENCY BROADCAST TRANSMISSION");
        simTitleLabel.style.fontSize = 18;
        simTitleLabel.style.color = new Color(0.95f, 0.75f, 0.2f, 1f);
        simTitleLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
        simTitleLabel.style.whiteSpace = WhiteSpace.Normal;
        simTitleLabel.style.marginBottom = 16;
        card.Add(simTitleLabel);

        simTimerLabel = new Label("SIMULATING ADVERTISEMENT (2.4s)...");
        simTimerLabel.style.fontSize = 16;
        simTimerLabel.style.color = new Color(0.8f, 0.8f, 0.85f, 0.9f);
        simTimerLabel.style.marginBottom = 20;
        card.Add(simTimerLabel);

        simSkipButton = new Button(() => { StopAllCoroutines(); FinishSimulation(true); })
        {
            text = "▶ SKIP TEST AD (EDITOR ONLY)"
        };
        simSkipButton.style.height = 42;
        simSkipButton.style.backgroundColor = new Color(0.18f, 0.18f, 0.22f, 0.85f);
        simSkipButton.style.color = Color.white;
        simSkipButton.style.borderLeftWidth = 3;
        simSkipButton.style.borderLeftColor = new Color(0.95f, 0.75f, 0.2f, 1f);
        card.Add(simSkipButton);
    }

    IEnumerator RunSimulationRoutine(string title, bool isRewarded, Action onSuccess, Action onFailed)
    {
        pendingRewardAction = onSuccess;
        pendingCompleteAction = onFailed;

        if (simBackdrop != null)
        {
            simTitleLabel.text = title;
            simBackdrop.style.display = DisplayStyle.Flex;
        }

        float timer = simulationDuration;
        while (timer > 0f)
        {
            timer -= Time.unscaledDeltaTime;
            if (simTimerLabel != null)
            {
                simTimerLabel.text = $"TRANSMISSION IN PROGRESS: {Mathf.CeilToInt(timer)}s REMAINING...";
            }
            yield return null;
        }

        FinishSimulation(true);
    }

    void FinishSimulation(bool success)
    {
        if (simBackdrop != null)
        {
            simBackdrop.style.display = DisplayStyle.None;
        }

        Action callback = success ? pendingRewardAction : pendingCompleteAction;
        pendingRewardAction = null;
        pendingCompleteAction = null;
        callback?.Invoke();
    }
}
