using UnityEngine;
using UnityEngine.UI;
using StarterAssets;

/// <summary>
/// Mobile-friendly Level 0 entity awareness system for Backrooms No Exit.
/// Combines:
/// 1. First-encounter Auto-Glance: smoothly rotates the player camera toward Bacteria
///    when it enters radial line-of-sight from off-screen, briefly hesitates Bacteria,
///    and immediately yields control back (cancelling instantly on any player look input).
/// 2. Continuous Directional Screen-Edge Danger Glow + Mobile Haptics:
///    pulses the Left / Right / Bottom (Behind) screen edges in VHS crimson-amber so
///    muted mobile players always know which direction Bacteria is approaching from.
/// </summary>
public class EntityAwarenessDirector : MonoBehaviour
{
    public static EntityAwarenessDirector Instance { get; private set; }

    [Header("Auto-Glance (First-Encounter Ambush Alert)")]
    [Tooltip("Max distance (meters) at which Bacteria can trigger the smooth auto-glance.")]
    public float glanceTriggerRadius = 14f;
    [Tooltip("Minimum angle (degrees) off camera center before auto-glance triggers (never hijacks if already looking at it).")]
    public float glanceMinOffscreenAngle = 42f;
    [Tooltip("Duration (seconds) of the smooth camera turn toward Bacteria.")]
    public float glanceDuration = 0.32f;
    [Tooltip("Cooldown (seconds) before auto-glance can trigger again.")]
    public float glanceCooldown = 20f;
    [Tooltip("Brief hesitation (seconds) applied to Bacteria when auto-glance triggers so the player has time to turn and run.")]
    public float villainHesitationDuration = 0.35f;
    [Tooltip("Input look squared magnitude that immediately cancels an active auto-glance.")]
    public float manualOverrideThreshold = 0.08f;

    [Header("Directional Screen-Edge Danger Warning")]
    [Tooltip("Distance (meters) at which directional edge glow begins fading in.")]
    public float warningRadius = 18f;
    [Tooltip("Distance (meters) at which directional edge glow reaches peak intensity.")]
    public float peakWarningRadius = 4.5f;
    [Tooltip("Base color of the VHS edge danger glow.")]
    public Color edgeWarningColor = new Color(0.88f, 0.14f, 0.10f, 1f);
    [Tooltip("Maximum alpha of any directional edge glow strip (keeps gameplay clearly visible).")]
    [Range(0.1f, 0.85f)] public float maxEdgeAlpha = 0.58f;
    [Tooltip("Width/height of the directional edge strips in reference 1920x1080 pixels.")]
    public float edgeStripThickness = 115f;

    [Header("Mobile Haptics")]
    [Tooltip("Trigger short vibration pulses on mobile when Bacteria gets close.")]
    public bool enableMobileHaptics = true;
    [Tooltip("Distance (meters) within which periodic close-danger vibration pulses occur.")]
    public float hapticRadius = 8.5f;
    [Tooltip("Minimum seconds between mobile vibration pulses.")]
    public float hapticCooldown = 2.5f;

    // Cached references
    private FirstPersonController fpc;
    private Transform playerTransform;
    private Camera playerCamera;
    private VillainAI villainAI;
    private Transform villainTransform;
    private float nextResolveTime;

    // Auto-glance runtime state
    private bool isGlancing;
    private float glanceElapsed;
    private float glanceCooldownTimer;
    private Quaternion glanceStartYaw;
    private Quaternion glanceTargetYaw;
    private float glanceStartPitch;
    private float glanceTargetPitch;

    // Haptics runtime state
    private float lastHapticTime = -999f;

    // Non-allocating raycast buffer
    private readonly RaycastHit[] losHits = new RaycastHit[12];

    // Directional edge UI
    private Canvas warningCanvas;
    private Image leftEdgeImage;
    private Image rightEdgeImage;
    private Image bottomEdgeImage;
    private Texture2D horizontalGradTex;
    private Texture2D verticalGradTex;
    private Sprite horizontalGradSprite;
    private Sprite verticalGradSprite;

    private float currentLeftAlpha;
    private float currentRightAlpha;
    private float currentBottomAlpha;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        BuildDirectionalOverlay();
        ResolveTargets();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (horizontalGradSprite != null) Destroy(horizontalGradSprite);
        if (verticalGradSprite != null) Destroy(verticalGradSprite);
        if (horizontalGradTex != null) Destroy(horizontalGradTex);
        if (verticalGradTex != null) Destroy(verticalGradTex);
    }

    private void Update()
    {
        if (Time.time >= nextResolveTime && (fpc == null || villainAI == null || playerCamera == null))
        {
            ResolveTargets();
            nextResolveTime = Time.time + 1.0f;
        }

        if (glanceCooldownTimer > 0f)
        {
            glanceCooldownTimer -= Time.deltaTime;
        }

        bool suppressed = PauseMenuController.IsPaused ||
                          GameOverController.IsGameOver ||
                          VictoryController.IsGameWon ||
                          PlayerVentController.IsInVent ||
                          PlayerLockerController.IsInLocker ||
                          playerTransform == null ||
                          villainTransform == null ||
                          !villainTransform.gameObject.activeInHierarchy;

        if (suppressed)
        {
            isGlancing = false;
            FadeOutEdges();
            return;
        }

        Vector3 toVillain = villainTransform.position - playerTransform.position;
        Vector3 flatToVillain = new Vector3(toVillain.x, 0f, toVillain.z);
        float dist = flatToVillain.magnitude;

        // 1. Continuous directional screen-edge glow + close-range mobile haptics
        UpdateDirectionalEdges(flatToVillain, dist);
        UpdateProximityHaptics(dist);

        // 2. First-encounter auto-glance trigger & smooth execution
        if (isGlancing)
        {
            UpdateActiveGlance();
        }
        else if (glanceCooldownTimer <= 0f && dist <= glanceTriggerRadius && dist > 1.5f)
        {
            TryStartAutoGlance(flatToVillain, dist);
        }
    }

    private void ResolveTargets()
    {
        if (fpc == null)
        {
            fpc = FindAnyObjectByType<FirstPersonController>();
            if (fpc != null) playerTransform = fpc.transform;
        }

        if (playerTransform == null)
        {
            GameObject pObj = GameObject.FindGameObjectWithTag("Player");
            if (pObj != null)
            {
                playerTransform = pObj.transform;
                fpc = pObj.GetComponent<FirstPersonController>();
            }
        }

        if (playerCamera == null)
        {
            playerCamera = Camera.main;
        }

        if (villainAI == null)
        {
            villainAI = FindAnyObjectByType<VillainAI>();
            if (villainAI != null) villainTransform = villainAI.transform;
        }
    }

    // =========================================================================
    // AUTO-GLANCE CAMERA SNAP
    // =========================================================================

    private void TryStartAutoGlance(Vector3 flatToVillain, float dist)
    {
        if (fpc == null || playerCamera == null || villainAI == null) return;
        if (villainAI.PlayerIsHidden) return;

        // Never hijack if the player is already actively dragging the look control
        if (fpc.Input != null && fpc.Input.look.sqrMagnitude > manualOverrideThreshold) return;

        // Only trigger when Bacteria is off-screen / outside central vision
        Vector3 camForward = playerCamera.transform.forward;
        Vector3 flatCamForward = new Vector3(camForward.x, 0f, camForward.z).normalized;
        if (flatCamForward.sqrMagnitude < 0.001f) flatCamForward = playerTransform.forward;

        float offscreenAngle = Vector3.Angle(flatCamForward, flatToVillain.normalized);
        if (offscreenAngle < glanceMinOffscreenAngle) return;

        // Require clear line-of-sight so we never rotate toward a solid wall
        if (!HasClearLineOfSight()) return;

        // Compute target yaw & pitch aimed at Bacteria's upper torso
        Vector3 eyePos = playerTransform.position + Vector3.up * 1.55f;
        Vector3 aimPoint = villainTransform.position + Vector3.up * 1.45f;
        Vector3 aimDir = (aimPoint - eyePos).normalized;

        Vector3 flatAim = new Vector3(aimDir.x, 0f, aimDir.z);
        if (flatAim.sqrMagnitude < 0.0001f) return;

        glanceStartYaw = playerTransform.rotation;
        glanceTargetYaw = Quaternion.LookRotation(flatAim.normalized, Vector3.up);

        glanceStartPitch = fpc.CurrentPitch;
        float horizontalMag = Mathf.Max(0.001f, flatAim.magnitude);
        float rawPitch = -Mathf.Atan2(aimDir.y, horizontalMag) * Mathf.Rad2Deg;
        glanceTargetPitch = Mathf.Clamp(rawPitch, -25f, 25f);

        isGlancing = true;
        glanceElapsed = 0f;
        glanceCooldownTimer = glanceCooldown;

        // Give the player a fair reaction window (only hesitate if Bacteria is actively hunting/chasing,
        // so we never accidentally force a wandering Bacteria into a chase).
        if (villainAI.CurrentState == VillainAI.State.Chase || villainAI.CurrentState == VillainAI.State.Investigate)
        {
            villainAI.TriggerSpotHesitation(villainHesitationDuration);
        }
        if (CameraVHSGlitch.Instance != null)
        {
            CameraVHSGlitch.Instance.TriggerAlertBurst(0.38f);
        }
        TriggerMobileHaptic(force: true);
    }

    private void UpdateActiveGlance()
    {
        if (fpc == null || playerTransform == null)
        {
            isGlancing = false;
            return;
        }

        // Instant manual override: if the player drags look/mouse, yield control immediately
        if (fpc.Input != null && fpc.Input.look.sqrMagnitude > manualOverrideThreshold)
        {
            isGlancing = false;
            return;
        }

        glanceElapsed += Time.deltaTime;
        float t = Mathf.Clamp01(glanceElapsed / Mathf.Max(0.05f, glanceDuration));
        float eased = Mathf.SmoothStep(0f, 1f, t);

        playerTransform.rotation = Quaternion.Slerp(glanceStartYaw, glanceTargetYaw, eased);
        fpc.SetPitch(Mathf.Lerp(glanceStartPitch, glanceTargetPitch, eased));

        if (t >= 1f)
        {
            isGlancing = false;
        }
    }

    private bool HasClearLineOfSight()
    {
        Vector3 origin = playerTransform.position + Vector3.up * 1.55f;
        Vector3 target = villainTransform.position + Vector3.up * 1.45f;
        Vector3 dir = target - origin;
        float dist = dir.magnitude;
        if (dist < 0.25f) return true;

        int hitCount = Physics.RaycastNonAlloc(origin, dir / dist, losHits, dist, ~0, QueryTriggerInteraction.Ignore);
        float closestWallDist = float.MaxValue;
        float villainHitDist = float.MaxValue;

        for (int i = 0; i < hitCount; i++)
        {
            Collider col = losHits[i].collider;
            if (col == null) continue;
            if (col.transform.IsChildOf(playerTransform)) continue;

            if (col.transform.IsChildOf(villainTransform))
            {
                if (losHits[i].distance < villainHitDist) villainHitDist = losHits[i].distance;
            }
            else
            {
                if (losHits[i].distance < closestWallDist) closestWallDist = losHits[i].distance;
            }
        }

        return closestWallDist >= Mathf.Min(dist - 0.35f, villainHitDist);
    }

    // =========================================================================
    // DIRECTIONAL SCREEN-EDGE WARNING & MOBILE HAPTICS
    // =========================================================================

    private void UpdateDirectionalEdges(Vector3 flatToVillain, float dist)
    {
        if (leftEdgeImage == null || rightEdgeImage == null || bottomEdgeImage == null) return;

        float targetLeft = 0f;
        float targetRight = 0f;
        float targetBottom = 0f;

        if (dist < warningRadius && flatToVillain.sqrMagnitude > 0.01f)
        {
            float proximity = 1f - Mathf.Clamp01((dist - peakWarningRadius) / Mathf.Max(0.5f, warningRadius - peakWarningRadius));
            bool isChasing = villainAI != null && villainAI.CurrentState == VillainAI.State.Chase;

            // Smooth horror pulse (faster when actively being chased)
            float pulseSpeed = isChasing ? 7.5f : 3.5f;
            float pulse = Mathf.Lerp(0.72f, 1.0f, (Mathf.Sin(Time.time * pulseSpeed) + 1f) * 0.5f);
            float baseIntensity = proximity * (isChasing ? 1.0f : 0.72f) * pulse * maxEdgeAlpha;

            Vector3 flatForward = playerTransform.forward;
            flatForward.y = 0f;
            if (flatForward.sqrMagnitude < 0.001f) flatForward = Vector3.forward;
            flatForward.Normalize();

            float signedAngle = Vector3.SignedAngle(flatForward, flatToVillain.normalized, Vector3.up);
            float absAngle = Mathf.Abs(signedAngle);

            // Left edge (-30 deg to -150 deg)
            if (signedAngle < -25f && signedAngle > -160f)
            {
                float w = Mathf.Clamp01(1f - Mathf.Abs(signedAngle + 90f) / 70f);
                targetLeft = baseIntensity * w;
            }

            // Right edge (+30 deg to +150 deg)
            if (signedAngle > 25f && signedAngle < 160f)
            {
                float w = Mathf.Clamp01(1f - Mathf.Abs(signedAngle - 90f) / 70f);
                targetRight = baseIntensity * w;
            }

            // Bottom edge (Behind: |angle| > 110 deg)
            if (absAngle > 110f)
            {
                float w = Mathf.Clamp01((absAngle - 110f) / 50f);
                targetBottom = baseIntensity * w;
            }
        }

        float fadeRate = Time.deltaTime * 6.5f;
        currentLeftAlpha = Mathf.MoveTowards(currentLeftAlpha, targetLeft, fadeRate);
        currentRightAlpha = Mathf.MoveTowards(currentRightAlpha, targetRight, fadeRate);
        currentBottomAlpha = Mathf.MoveTowards(currentBottomAlpha, targetBottom, fadeRate);

        ApplyEdgeAlpha(leftEdgeImage, currentLeftAlpha);
        ApplyEdgeAlpha(rightEdgeImage, currentRightAlpha);
        ApplyEdgeAlpha(bottomEdgeImage, currentBottomAlpha);
    }

    private void FadeOutEdges()
    {
        float fadeRate = Time.unscaledDeltaTime * 5f;
        currentLeftAlpha = Mathf.MoveTowards(currentLeftAlpha, 0f, fadeRate);
        currentRightAlpha = Mathf.MoveTowards(currentRightAlpha, 0f, fadeRate);
        currentBottomAlpha = Mathf.MoveTowards(currentBottomAlpha, 0f, fadeRate);

        ApplyEdgeAlpha(leftEdgeImage, currentLeftAlpha);
        ApplyEdgeAlpha(rightEdgeImage, currentRightAlpha);
        ApplyEdgeAlpha(bottomEdgeImage, currentBottomAlpha);
    }

    private void ApplyEdgeAlpha(Image img, float alpha)
    {
        if (img == null) return;
        Color c = edgeWarningColor;
        c.a = alpha;
        img.color = c;
    }

    private void UpdateProximityHaptics(float dist)
    {
        if (!enableMobileHaptics || !PlatformUtils.IsMobile) return;
        if (dist <= hapticRadius)
        {
            TriggerMobileHaptic(force: false);
        }
    }

    private void TriggerMobileHaptic(bool force)
    {
        if (!enableMobileHaptics || !PlatformUtils.IsMobile) return;
        if (!force && Time.unscaledTime - lastHapticTime < hapticCooldown) return;

        lastHapticTime = Time.unscaledTime;
#if UNITY_ANDROID || UNITY_IOS
        Handheld.Vibrate();
#endif
    }

    // =========================================================================
    // PROCEDURAL OVERLAY CONSTRUCTION (ZERO EXTERNAL ASSETS REQUIRED)
    // =========================================================================

    private void BuildDirectionalOverlay()
    {
        GameObject canvasObj = new GameObject("EntityAwareness_Canvas");
        canvasObj.transform.SetParent(transform, false);

        warningCanvas = canvasObj.AddComponent<Canvas>();
        warningCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        warningCanvas.sortingOrder = 4; // Above VHS overlay (2), below pause/gameover/touch controls

        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        // Horizontal 64x1 alpha gradient (opaque at x=0, transparent at x=63)
        horizontalGradTex = new Texture2D(64, 1, TextureFormat.RGBA32, false);
        horizontalGradTex.wrapMode = TextureWrapMode.Clamp;
        for (int x = 0; x < 64; x++)
        {
            float t = 1f - (x / 63f);
            float a = t * t; // Smooth exponential falloff
            horizontalGradTex.SetPixel(x, 0, new Color(1f, 1f, 1f, a));
        }
        horizontalGradTex.Apply(false, true);
        horizontalGradSprite = Sprite.Create(horizontalGradTex, new Rect(0, 0, 64, 1), new Vector2(0.5f, 0.5f));

        // Vertical 1x64 alpha gradient (opaque at y=0 / bottom, transparent at y=63 / top)
        verticalGradTex = new Texture2D(1, 64, TextureFormat.RGBA32, false);
        verticalGradTex.wrapMode = TextureWrapMode.Clamp;
        for (int y = 0; y < 64; y++)
        {
            float t = 1f - (y / 63f);
            float a = t * t;
            verticalGradTex.SetPixel(0, y, new Color(1f, 1f, 1f, a));
        }
        verticalGradTex.Apply(false, true);
        verticalGradSprite = Sprite.Create(verticalGradTex, new Rect(0, 0, 1, 64), new Vector2(0.5f, 0.5f));

        leftEdgeImage = CreateEdgeImage("LeftDangerEdge", canvasObj.transform, horizontalGradSprite,
            new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f),
            Vector2.zero, new Vector2(edgeStripThickness, 0f), flipX: false);

        rightEdgeImage = CreateEdgeImage("RightDangerEdge", canvasObj.transform, horizontalGradSprite,
            new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 0.5f),
            Vector2.zero, new Vector2(edgeStripThickness, 0f), flipX: true);

        bottomEdgeImage = CreateEdgeImage("BottomDangerEdge", canvasObj.transform, verticalGradSprite,
            new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
            Vector2.zero, new Vector2(0f, edgeStripThickness), flipX: false);
    }

    private Image CreateEdgeImage(string objName, Transform parent, Sprite sprite,
        Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
        Vector2 anchoredPos, Vector2 sizeDelta, bool flipX)
    {
        GameObject obj = new GameObject(objName);
        obj.transform.SetParent(parent, false);

        Image img = obj.AddComponent<Image>();
        img.sprite = sprite;
        img.type = Image.Type.Simple;
        img.raycastTarget = false; // Never block mobile touch input
        img.color = Color.clear;

        RectTransform rt = img.rectTransform;
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = sizeDelta;
        if (flipX)
        {
            rt.localScale = new Vector3(-1f, 1f, 1f);
        }

        return img;
    }
}
