using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using StarterAssets;

/// <summary>
/// Allows the player to draw navigational chalk markings (X, Arrow, Checkmark) on walls,
/// matching the iconic survival orientation mechanic in Inside the Backrooms.
/// </summary>
[DisallowMultipleComponent]
public class ChalkController : MonoBehaviour
{
    public static ChalkController Instance { get; private set; }

    public static event Action<int, ChalkTextureBuilder.MarkType> OnChalkUsed;
    public static event Action<ChalkTextureBuilder.MarkType> OnMarkTypeChanged;

    [Header("Chalk Capacity")]
    [SerializeField] private int maxChalkCharges = 35;
    [SerializeField] private int startingChalkCharges = 30;

    [Header("Drawing Raycast")]
    [Tooltip("Maximum distance to wall in meters to draw.")]
    [SerializeField] private float drawRange = 3.5f;
    [Tooltip("Layer mask for Backrooms walls.")]
    [SerializeField] private LayerMask wallMask = ~0;

    private const float MarkSize = 0.50f;
    private const float MarkHalfExtent = MarkSize * 0.5f;

    private int _remainingChalk;
    private ChalkTextureBuilder.MarkType _currentMark = ChalkTextureBuilder.MarkType.Cross;
    private Camera _playerCamera;
    private AudioSource _audioSource;
    private Transform _marksContainer;
    private static Mesh _cachedQuadMesh;

    private bool _canDraw;
    private RaycastHit _currentHit;
    private Vector3 _adjustedDrawPos;
    private Quaternion _adjustedDrawRot;
    private float _adjustedDrawScale = MarkSize;

    private bool _mobileDrawRequested;
    private bool _mobileCycleRequested;

    private int _chalkDrawCount;
    private int _nextSmilyTrickDrawIndex;
    private AudioClip _smilyScareClip;

    public int RemainingChalk => _remainingChalk;
    public int MaxChalkCharges => maxChalkCharges;
    public ChalkTextureBuilder.MarkType CurrentMark => _currentMark;
    public bool CanDrawOnWall => _canDraw && _remainingChalk > 0;
    public RaycastHit CurrentWallHit => _currentHit;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
        _remainingChalk = Mathf.Clamp(startingChalkCharges, 0, maxChalkCharges);
        _nextSmilyTrickDrawIndex = UnityEngine.Random.Range(4, 9);

        _audioSource = gameObject.AddComponent<AudioSource>();
        _audioSource.playOnAwake = false;
        _audioSource.spatialBlend = 0f; // 2D direct in player ears

        _smilyScareClip = Resources.Load<AudioClip>("SFX/SmilyFace_Jumpscare");
        if (_smilyScareClip == null)
            _smilyScareClip = Resources.Load<AudioClip>("SFX/nightmare-jumpscare");

        GameObject containerObj = new GameObject("ChalkMarkings_Container");
        _marksContainer = containerObj.transform;
    }

    private void Start()
    {
        _playerCamera = GetComponentInChildren<Camera>();
        if (_playerCamera == null) _playerCamera = Camera.main;

        OnChalkUsed?.Invoke(_remainingChalk, _currentMark);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        if (PauseMenuController.IsPaused || GameOverController.IsGameOver || VictoryController.IsGameWon)
        {
            _canDraw = false;
            return;
        }

        UpdateWallRaycast();
        CheckInput();
    }

    private void UpdateWallRaycast()
    {
        if (_playerCamera == null)
        {
            _playerCamera = Camera.main;
            if (_playerCamera == null)
            {
                _canDraw = false;
                return;
            }
        }

        Ray ray = new Ray(_playerCamera.transform.position, _playerCamera.transform.forward);
        RaycastHit[] hits = Physics.RaycastAll(ray, drawRange, wallMask, QueryTriggerInteraction.Ignore);

        if (hits != null && hits.Length > 0)
        {
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

            for (int i = 0; i < hits.Length; i++)
            {
                RaycastHit hit = hits[i];
                if (hit.collider == null || hit.collider.isTrigger) continue;

                // Ignore player's own colliders / character controller
                if (hit.collider.CompareTag("Player") || 
                    hit.transform.root == transform.root || 
                    hit.transform.IsChildOf(transform))
                {
                    continue;
                }

                // Disallow drawing directly on interactive objects (vents, doors, lockers)
                if (hit.collider.GetComponentInParent<VentHideSpot>() != null ||
                    hit.collider.GetComponentInParent<BackroomsDoor>() != null ||
                    hit.collider.GetComponentInParent<LockerHideSpot>() != null)
                {
                    continue;
                }

                // Predominantly vertical wall surface (avoid floors or ceilings)
                float angleToUp = Vector3.Angle(hit.normal, Vector3.up);
                if (angleToUp > 55f && angleToUp < 125f)
                {
                    if (IsNearInteractiveWallObject(hit.point, 1.45f))
                    {
                        continue;
                    }

                    if (EvaluateAndFitOnWall(hit, out Vector3 fitPos, out Quaternion fitRot, out float fitScale))
                    {
                        _canDraw = true;
                        _currentHit = hit;
                        _adjustedDrawPos = fitPos;
                        _adjustedDrawRot = fitRot;
                        _adjustedDrawScale = fitScale;
                        return;
                    }
                }
            }
        }

        _canDraw = false;
    }

    private static bool IsNearInteractiveWallObject(Vector3 point, float radius)
    {
        float rSq = radius * radius;
        Vector2 pXZ = new Vector2(point.x, point.z);

        for (int i = 0; i < VentHideSpot.All.Count; i++)
        {
            var v = VentHideSpot.All[i];
            if (v == null) continue;
            Vector3 vp = v.GrillePoint;
            if ((new Vector2(vp.x, vp.z) - pXZ).sqrMagnitude <= rSq) return true;
        }

        for (int i = 0; i < LockerHideSpot.All.Count; i++)
        {
            var l = LockerHideSpot.All[i];
            if (l == null) continue;
            Vector3 lp = l.DoorPoint;
            if ((new Vector2(lp.x, lp.z) - pXZ).sqrMagnitude <= rSq) return true;
        }

        for (int i = 0; i < BackroomsDoor.AllDoors.Count; i++)
        {
            var d = BackroomsDoor.AllDoors[i];
            if (d == null) continue;
            Vector3 dp = d.transform.position;
            if ((new Vector2(dp.x, dp.z) - pXZ).sqrMagnitude <= rSq) return true;
        }

        return false;
    }

    /// <summary>
    /// Checks the 4 corners of the chalk decal against the wall.
    /// If near an edge/corner, nudges the mark inward away from the edge so it never floats in empty space.
    /// </summary>
    private bool EvaluateAndFitOnWall(RaycastHit hit, out Vector3 fitPos, out Quaternion fitRot, out float fitScale)
    {
        Vector3 normal = hit.normal.normalized;
        Vector3 up = Vector3.up;
        Vector3 right = Vector3.Cross(up, normal).normalized;
        up = Vector3.Cross(normal, right).normalized;

        fitRot = Quaternion.LookRotation(-normal, up);
        fitScale = MarkSize;

        Vector3 centerPoint = hit.point;
        float half = fitScale * 0.5f;

        // Sample offsets along horizontal right and vertical up axes
        // Check if any corners hang off into empty space
        float rayDist = 0.25f;
        Vector3 rayStartOffset = normal * 0.05f;

        // Try nudging inward if an edge is off-wall
        Vector3 nudge = Vector3.zero;

        // Test Right & Left edges
        bool rHit = Physics.Raycast(centerPoint + right * half + rayStartOffset, -normal, rayDist, wallMask, QueryTriggerInteraction.Ignore);
        bool lHit = Physics.Raycast(centerPoint - right * half + rayStartOffset, -normal, rayDist, wallMask, QueryTriggerInteraction.Ignore);

        if (!rHit && lHit)
        {
            // Hanging off right edge: nudge left
            for (float d = 0.05f; d <= half; d += 0.05f)
            {
                if (Physics.Raycast(centerPoint + right * (half - d) + rayStartOffset, -normal, rayDist, wallMask, QueryTriggerInteraction.Ignore))
                {
                    nudge -= right * (d + 0.02f);
                    break;
                }
            }
        }
        else if (!lHit && rHit)
        {
            // Hanging off left edge: nudge right
            for (float d = 0.05f; d <= half; d += 0.05f)
            {
                if (Physics.Raycast(centerPoint - right * (half - d) + rayStartOffset, -normal, rayDist, wallMask, QueryTriggerInteraction.Ignore))
                {
                    nudge += right * (d + 0.02f);
                    break;
                }
            }
        }

        // Test Top & Bottom edges
        bool tHit = Physics.Raycast(centerPoint + nudge + up * half + rayStartOffset, -normal, rayDist, wallMask, QueryTriggerInteraction.Ignore);
        bool bHit = Physics.Raycast(centerPoint + nudge - up * half + rayStartOffset, -normal, rayDist, wallMask, QueryTriggerInteraction.Ignore);

        if (!tHit && bHit)
        {
            // Hanging off top (near ceiling): nudge down
            for (float d = 0.05f; d <= half; d += 0.05f)
            {
                if (Physics.Raycast(centerPoint + nudge + up * (half - d) + rayStartOffset, -normal, rayDist, wallMask, QueryTriggerInteraction.Ignore))
                {
                    nudge -= up * (d + 0.02f);
                    break;
                }
            }
        }
        else if (!bHit && tHit)
        {
            // Hanging off bottom (near floor): nudge up
            for (float d = 0.05f; d <= half; d += 0.05f)
            {
                if (Physics.Raycast(centerPoint + nudge - up * (half - d) + rayStartOffset, -normal, rayDist, wallMask, QueryTriggerInteraction.Ignore))
                {
                    nudge += up * (d + 0.02f);
                    break;
                }
            }
        }

        Vector3 adjustedCenter = centerPoint + nudge;

        // Verify the adjusted 4 corners actually hit the wall surface
        Vector3 cTR = adjustedCenter + (right * half + up * half) * 0.90f + rayStartOffset;
        Vector3 cTL = adjustedCenter + (-right * half + up * half) * 0.90f + rayStartOffset;
        Vector3 cBR = adjustedCenter + (right * half - up * half) * 0.90f + rayStartOffset;
        Vector3 cBL = adjustedCenter + (-right * half - up * half) * 0.90f + rayStartOffset;

        int cornerHits = 0;
        if (Physics.Raycast(cTR, -normal, rayDist, wallMask, QueryTriggerInteraction.Ignore)) cornerHits++;
        if (Physics.Raycast(cTL, -normal, rayDist, wallMask, QueryTriggerInteraction.Ignore)) cornerHits++;
        if (Physics.Raycast(cBR, -normal, rayDist, wallMask, QueryTriggerInteraction.Ignore)) cornerHits++;
        if (Physics.Raycast(cBL, -normal, rayDist, wallMask, QueryTriggerInteraction.Ignore)) cornerHits++;

        // At least 3 corners must hit solidly to prevent floating decals
        if (cornerHits < 3)
        {
            // Wall area too small or jagged corner: disallow drawing here
            fitPos = Vector3.zero;
            return false;
        }

        // Position comfortably proud of wall face (+0.015m) to prevent Z-fighting without floating
        fitPos = adjustedCenter + normal * 0.015f;
        return true;
    }

    private void CheckInput()
    {
        Keyboard kb = Keyboard.current;
        Gamepad gp = Gamepad.current;

        // 1. Cycle mark: [V], Gamepad D-pad Left, or Mobile toggle
        bool cycle = _mobileCycleRequested;
        _mobileCycleRequested = false;

        if (kb != null && kb.vKey.wasPressedThisFrame) cycle = true;
        if (gp != null && gp.dpad.left.wasPressedThisFrame) cycle = true;

        if (cycle)
        {
            CycleMarkType();
        }

        // 2. Draw mark: [X] (or legacy [C]), Gamepad D-pad Down, or Mobile/HUD button tap
        bool draw = _mobileDrawRequested;
        _mobileDrawRequested = false;

        if (kb != null && (kb.xKey.wasPressedThisFrame || kb.cKey.wasPressedThisFrame)) draw = true;
        if (gp != null && gp.dpad.down.wasPressedThisFrame) draw = true;

        if (draw && CanDrawOnWall)
        {
            DrawMark();
        }
    }

    /// <summary>
    /// Cycles to the next chalk mark symbol: Cross -> Arrow -> Checkmark -> Cross.
    /// </summary>
    public void CycleMarkType()
    {
        switch (_currentMark)
        {
            case ChalkTextureBuilder.MarkType.Cross:
                _currentMark = ChalkTextureBuilder.MarkType.Arrow;
                break;
            case ChalkTextureBuilder.MarkType.Arrow:
                _currentMark = ChalkTextureBuilder.MarkType.Checkmark;
                break;
            default:
                _currentMark = ChalkTextureBuilder.MarkType.Cross;
                break;
        }

        OnMarkTypeChanged?.Invoke(_currentMark);
    }

    /// <summary>
    /// Creates a purely visual quad decal without ANY Collider component,
    /// guaranteeing it costs zero physics and will NEVER block player movement or vent entry.
    /// </summary>
    public bool DrawMark()
    {
        if (_remainingChalk <= 0 || !_canDraw) return false;

        GameObject markObj = new GameObject($"Chalk_{_currentMark}_{_remainingChalk}");
        markObj.layer = 2; // Ignore Raycast
        markObj.transform.SetParent(_marksContainer, true);
        markObj.transform.position = _adjustedDrawPos;
        markObj.transform.rotation = _adjustedDrawRot;

        // Subtle organic hand-drawn tilt (+/- 3 degrees)
        float tilt = UnityEngine.Random.Range(-3f, 3f);
        markObj.transform.Rotate(0f, 0f, tilt, Space.Self);
        markObj.transform.localScale = Vector3.one * _adjustedDrawScale;

        // Assign clean shared quad mesh (NO COLLIDER IS EVER CREATED)
        MeshFilter mf = markObj.AddComponent<MeshFilter>();
        mf.sharedMesh = GetOrCreateQuadMesh();

        MeshRenderer mr = markObj.AddComponent<MeshRenderer>();
        mr.sharedMaterial = ChalkTextureBuilder.GetOrCreateChalkMaterial(_currentMark);
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;

        // Play chalk scratch SFX
        AudioClip scratch = ChalkTextureBuilder.GetOrCreateScratchSFX();
        if (scratch != null && _audioSource != null)
        {
            _audioSource.pitch = UnityEngine.Random.Range(0.92f, 1.08f);
            _audioSource.PlayOneShot(scratch, 0.85f);
        }

        _remainingChalk--;
        _chalkDrawCount++;
        OnChalkUsed?.Invoke(_remainingChalk, _currentMark);

        // Random low-chance Smily Face apparition trick
        if (_chalkDrawCount == _nextSmilyTrickDrawIndex)
        {
            _nextSmilyTrickDrawIndex = _chalkDrawCount + UnityEngine.Random.Range(6, 12);
            TriggerSmilyFaceTrick(_adjustedDrawPos, _adjustedDrawRot);
        }

        return true;
    }

    private void TriggerSmilyFaceTrick(Vector3 wallPos, Quaternion wallRot)
    {
        // 1. Spawn glowing Smily Face apparition on the wall
        Texture2D smilyTex = SurvivalManualArtBuilder.GetSmilyFaceTexture();
        if (smilyTex != null)
        {
            GameObject smilyObj = new GameObject("SmilyFace_WallApparition");
            smilyObj.layer = 2;
            smilyObj.transform.SetParent(_marksContainer, true);
            // Slightly proud of the chalk decal facing into the room
            smilyObj.transform.position = wallPos - (wallRot * Vector3.forward) * 0.02f;
            smilyObj.transform.rotation = wallRot;
            smilyObj.transform.localScale = Vector3.one * 1.15f;

            MeshFilter mf = smilyObj.AddComponent<MeshFilter>();
            mf.sharedMesh = GetOrCreateQuadMesh();

            Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Transparent");
            Material mat = new Material(shader) { name = "M_SmilyFace_Apparition" };
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", smilyTex);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", smilyTex);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
            if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
            if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent + 120;

            MeshRenderer mr = smilyObj.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            StartCoroutine(AnimateAndFadeSmilyWallDecal(smilyObj, mat));
        }

        // 2. Flash Smily Face on the HUD screen
        InventoryHUD.Instance?.TriggerSmilyFaceJumpscare();

        // 3. Play scary Smily Face jumpscare SFX
        if (_smilyScareClip == null)
            _smilyScareClip = Resources.Load<AudioClip>("SFX/SmilyFace_Jumpscare") ?? Resources.Load<AudioClip>("SFX/nightmare-jumpscare");

        if (_smilyScareClip != null && _audioSource != null)
        {
            _audioSource.pitch = 1.0f;
            _audioSource.PlayOneShot(_smilyScareClip, 1.0f);
        }

        // 4. Shake player camera violently & pulse VHS glitch
        VillainSightShake.TriggerJumpscareShake(4.8f, 1.2f);
        if (FindAnyObjectByType<VillainSightShake>() == null && _playerCamera != null)
        {
            StartCoroutine(FallbackCameraShakeRoutine(_playerCamera.transform, 1.15f));
        }
        CameraVHSGlitch.TriggerKillBurst();

        // 5. Drain sanity by 20%
        PlayerSanity.Instance?.DrainSanity(20f);
    }

    private IEnumerator AnimateAndFadeSmilyWallDecal(GameObject smilyObj, Material mat)
    {
        float dur = 2.4f;
        float elapsed = 0f;
        Vector3 baseScale = smilyObj.transform.localScale;

        while (elapsed < dur && smilyObj != null)
        {
            elapsed += Time.deltaTime;
            float norm = Mathf.Clamp01(elapsed / dur);

            // Eerie pulse & jitter
            float flicker = norm < 0.55f ? (0.85f + 0.15f * Mathf.Sin(elapsed * 42f)) : Mathf.Lerp(1f, 0f, (norm - 0.55f) / 0.45f);
            float scalePulse = 1f + Mathf.Sin(elapsed * 18f) * 0.04f;
            smilyObj.transform.localScale = baseScale * scalePulse;

            if (mat != null)
            {
                Color c = new Color(1f, 0.96f, 0.96f, Mathf.Clamp01(flicker));
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", c);
            }
            yield return null;
        }

        if (mat != null) Destroy(mat);
        if (smilyObj != null) Destroy(smilyObj);
    }

    private IEnumerator FallbackCameraShakeRoutine(Transform camTransform, float duration)
    {
        float elapsed = 0f;
        while (elapsed < duration && camTransform != null)
        {
            elapsed += Time.deltaTime;
            float strength = (1f - elapsed / duration) * 2.5f;
            camTransform.localRotation *= Quaternion.Euler(
                UnityEngine.Random.Range(-strength, strength),
                UnityEngine.Random.Range(-strength, strength),
                UnityEngine.Random.Range(-strength * 1.4f, strength * 1.4f));
            yield return null;
        }
    }

    private static Mesh GetOrCreateQuadMesh()
    {
        if (_cachedQuadMesh != null) return _cachedQuadMesh;

        Mesh m = new Mesh { name = "ChalkDecalQuad" };
        Vector3[] vertices = new Vector3[]
        {
            new Vector3(-0.5f, -0.5f, 0f),
            new Vector3( 0.5f, -0.5f, 0f),
            new Vector3(-0.5f,  0.5f, 0f),
            new Vector3( 0.5f,  0.5f, 0f)
        };
        Vector2[] uv = new Vector2[]
        {
            new Vector2(0f, 0f),
            new Vector2(1f, 0f),
            new Vector2(0f, 1f),
            new Vector2(1f, 1f)
        };
        Vector3[] normals = new Vector3[]
        {
            -Vector3.forward,
            -Vector3.forward,
            -Vector3.forward,
            -Vector3.forward
        };
        int[] triangles = new int[] { 0, 2, 1, 2, 3, 1 };

        m.vertices = vertices;
        m.uv = uv;
        m.normals = normals;
        m.triangles = triangles;
        m.RecalculateBounds();

        _cachedQuadMesh = m;
        return m;
    }

    /// <summary>
    /// Adds chalk charges (e.g. from collectible chalk boxes).
    /// </summary>
    public void AddChalk(int amount)
    {
        _remainingChalk = Mathf.Clamp(_remainingChalk + amount, 0, maxChalkCharges);
        OnChalkUsed?.Invoke(_remainingChalk, _currentMark);
    }

    public void RequestMobileDraw() => _mobileDrawRequested = true;
    public void RequestMobileCycle() => _mobileCycleRequested = true;
}
