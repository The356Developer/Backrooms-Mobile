using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using StarterAssets;

/// <summary>
/// AI Controller for Agatha, the terrifying nocturnal stalker entity of Backrooms Level 94:
/// - Only active and spawns at night near suburban houses and the player.
/// - Surface-snapped feet alignment to rolling hills so she never sinks or overlaps with the ground.
/// - Wide peripheral vision (140 degrees FOV, up to 65m detection with torchlight).
/// - Unsettling stalking locomotion through foggy nocturnal streets.
/// - Flashlight flicker dread effect when Agatha stalks within 26m of the player.
/// - Randomly approaches house doors at night and slowly creaks them open.
/// - If the player is spotted and retreats inside a house, Agatha pursues, forces open the closed door,
///   and bursts inside to hunt them down.
/// - Lethal catch triggers jumpscare animation, scream, and GameOver screen.
/// - Seamless despawning when daytime returns.
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
[DisallowMultipleComponent]
public class AgathaAI : MonoBehaviour
{
    public static AgathaAI Instance { get; private set; }

    public enum AgathaState
    {
        Inactive,            // Daytime: despawned
        StalkingNeighborhood,// Night: stealthily stalking behind the player (Bracken sneak)
        EvadingPlayer,       // Quick glance reaction: retreating to distant cover (Bracken evade)
        InvestigatingDoor,   // Night: approaching a closed house door to randomly open it
        ChasingPlayer,       // Enraged charge: high-speed pursuit
        BreachingHouse,      // Player fled inside: rushing to door to force it open
        ApproachingShelter,  // Night: player sheltered inside a house, Agatha stalks to their front porch
        KnockingAtDoor,      // Standing at porch knocking menacingly on the door
        InfiltratingHouse,   // Walking slowly into the house to search
        SearchingHouse,      // Staring around the room while player hides in locker
        LeavingHouse,        // Player stayed hidden: giving up and walking back out into fog
        JumpscareAttack      // Lethal close-quarters attack
    }

    [Header("Speeds")]
    public float stalkSpeed = 2.20f;
    public float investigateSpeed = 2.80f;
    public float chaseSpeed = 4.10f;
    [Tooltip("Outdoor speed multiplier at night (default 1.38x). Balanced against player sprint speed for tense chases!")]
    public float nightOutsideSpeedMultiplier = 1.38f;

    [Header("Ground Snapping & Terrain Alignment")]
    [Tooltip("Small clearance so Agatha's shoes rest perfectly on top of turf/grass without clipping.")]
    public float groundOffset = 0.05f;
    [Tooltip("Height above target position to cast ray downwards to find terrain surface.")]
    public float terrainRaycastHeight = 60.0f;

    [Header("Playable Village Boundaries")]
    public float fallbackMinX = -83.01f;
    public float fallbackMaxX = 74.20f;
    public float fallbackMinZ = -78.16f;
    public float fallbackMaxZ = 105.0f;
    public float spawnBoundaryInset = 8.0f;
    public float moveBoundaryInset = 3.0f;

    [Header("Vision Cone & Senses")]
    [Tooltip("Detection distance in daytime/ambient darkness.")]
    public float viewDistance = 42.0f;
    [Tooltip("Detection distance when player's flashlight / torchlight is turned ON.")]
    public float viewDistanceFlashlight = 65.0f;
    [Range(60f, 180f)]
    public float viewAngle = 140.0f; // Wide peripheral field of view
    public float eyeHeight = 1.65f;
    public float hearingRadius = 28.0f;
    public float catchDistance = 1.85f;

    [Header("Door Interaction at Night")]
    [Tooltip("How often Agatha randomly targets a closed house door to open it while stalking (seconds).")]
    public float doorOpenInterval = 20.0f;
    [Tooltip("Maximum distance to look for a closed door to investigate.")]
    public float maxDoorSearchRadius = 32.0f;

    [Header("Bracken Stalking & Notice Mechanics")]
    public float noticeMaxDistance = 26.0f;
    public float noticeMaxDistanceFlashlight = 34.0f;
    public float noticeFovHalfAngle = 45.0f;
    public float noticeSfxDuration = 4.5f;
    public float noticeSfxCooldown = 6.0f;
    public float brackenRetreatDuration = 10.0f;
    public float brackenStareEnrageTime = 2.0f;
    public float lockerEscapeCooldown = 15.0f;

    [Header("Audio")]
    [Range(0f, 1f)] public float audioVolume = 0.90f;
    public AudioClip killScreamAudio;
    public AudioClip ambientWhisperClip;
    public AudioClip spottedAudioClip;
    public AudioClip enrageScreamAudio;
    public AudioClip neckSnapAudio;
    [Header("Horror Chase Music")]
    public AudioClip chaseAudioClip;
    private AudioSource chaseAudioSource;

    [Header("Current State")]
    public AgathaState currentState = AgathaState.Inactive;

    public Transform HeadBone => headBone;

    private NavMeshAgent agent;
    private CharacterController characterController;
    private Animator animator;
    private AudioSource audioSource;
    private Transform player;
    private Flashlight playerFlashlight;

    private float doorTimer = 0f;
    private BackroomsDoor targetedDoor;
    private Vector3 lastKnownPlayerPos;
    private float lostSightTimer = 0f;
    private bool hasVisualContact = false;
    private Coroutine currentBehaviorRoutine;
    private Coroutine flashlightFlickerRoutine;
    private Vector3 currentFallbackTarget;

    private float shelterInvasionCountdown = 12.0f;
    private float shelterInvasionCooldown = 0f;
    private Transform targetShelterHouse;
    private BackroomsDoor targetShelterDoor;
    private Vector3 previousFramePosition;
    private float smoothedAnimSpeed = 0f;
    private bool wasSprintingAnim = false;
    private bool ambushInProgress = false;

    private float boundMinX, boundMaxX, boundMinZ, boundMaxZ;
    private bool boundsInitialized = false;
    private Vector3 heardNoiseTarget;
    private float noiseInvestigateTimer = 0f;
    private float wanderRepathTimer = 0f;
    private float navStallTimer = 0f;
    private float navReattachTimer = 0f;
    private Vector3 lastNavDestination = new Vector3(float.NaN, float.NaN, float.NaN);

    private Camera cachedPlayerCam;
    private bool isManifestedVisible = false;
    private float visibilityCycleTimer = 0f;
    private bool wasNoticedPreviousFrame = false;
    private float noticedSfxTimer = 0f;
    private float noticedSfxCooldownTimer = 0f;
    private float brackenRetreatTimer = 0f;
    private readonly RaycastHit[] _physicsBuffer = new RaycastHit[16];
    private readonly Vector3[] _sampleTargets2 = new Vector3[2];
    private readonly Vector3[] _sampleTargets3 = new Vector3[3];
    private float stareAngerTimer = 0f;
    private float lockerEscapeTimer = 0f;
    private bool doorCollisionsIgnoredForCC = false;
    private Transform headBone;
    private float twitchSeed;

    // Animator hashes
    private static readonly int SpeedHash = Animator.StringToHash("Speed");
    private static readonly int IsChasingHash = Animator.StringToHash("IsChasing");
    private static readonly int JumpscareHash = Animator.StringToHash("Jumpscare");

    private void Awake()
    {
        Instance = this;
        agent = GetComponent<NavMeshAgent>();
        characterController = GetComponent<CharacterController>();
        if (characterController != null)
        {
            // Remove CharacterController so it never fights NavMeshAgent or blocks doorways
            Destroy(characterController);
            characterController = null;
        }
        animator = GetComponentInChildren<Animator>();
        if (animator != null)
        {
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            if (animator.avatar != null && animator.avatar.isValid && animator.avatar.isHuman)
            {
                try
                {
                    headBone = animator.GetBoneTransform(HumanBodyBones.Head);
                }
                catch
                {
                    headBone = null;
                }
            }
            if (headBone == null)
            {
                headBone = FindHeadBoneRecursive(animator.transform);
            }
        }
        twitchSeed = Random.Range(0f, 100f);

        if (agent != null)
        {
            agent.baseOffset = groundOffset;
            agent.radius = 0.26f;
            agent.height = 1.80f;
            agent.acceleration = 18.0f;
            agent.angularSpeed = 480.0f;
            agent.stoppingDistance = 0.65f;
            agent.autoBraking = false;
        }

        // Clamp serialized speed multiplier if an old 2.0x value was saved in the scene
        if (nightOutsideSpeedMultiplier > 1.55f)
        {
            nightOutsideSpeedMultiplier = 1.38f;
        }

        previousFramePosition = transform.position;

        audioSource = GetComponent<AudioSource>();
        if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.spatialBlend = 1.0f;
        audioSource.minDistance = 3.0f;
        audioSource.maxDistance = 35.0f;
        audioSource.rolloffMode = AudioRolloffMode.Linear;

        if (killScreamAudio == null)
        {
            killScreamAudio = Resources.Load<AudioClip>("SFX/Hound/five-nights-at-freddys-2-full-scream-sound");
            if (killScreamAudio == null)
                killScreamAudio = Resources.Load<AudioClip>("Composition/five-nights-at-freddys-2-full-scream-sound");
            if (killScreamAudio == null)
                killScreamAudio = Resources.Load<AudioClip>("SFX/nightmare-jumpscare");
        }

        if (enrageScreamAudio == null)
        {
            enrageScreamAudio = Resources.Load<AudioClip>("SFX/Hound/Hound_KillScream") ?? killScreamAudio;
        }

        if (spottedAudioClip == null)
        {
            spottedAudioClip = Resources.Load<AudioClip>("SFX/Agatha_Spotted");
        }

        if (neckSnapAudio == null)
        {
            neckSnapAudio = Resources.Load<AudioClip>("SFX/Agatha_NeckSnap");
        }

        if (ambientWhisperClip == null)
        {
            ambientWhisperClip = Resources.Load<AudioClip>("SFX/Agatha_Whisper");
        }

        chaseAudioSource = gameObject.AddComponent<AudioSource>();
        chaseAudioSource.loop = true;
        chaseAudioSource.spatialBlend = 0f; // 2D horror track for immediate suspense
        chaseAudioSource.playOnAwake = false;

        if (chaseAudioClip == null)
        {
            chaseAudioClip = Resources.Load<AudioClip>("SFX/Outlast_Chase_Intense");
            if (chaseAudioClip == null)
                chaseAudioClip = Resources.Load<AudioClip>("SFX/juanjo_ sound - signal lost");
        }
        if (chaseAudioClip != null)
        {
            chaseAudioSource.clip = chaseAudioClip;
        }
    }

    public bool IsInsideHouse()
    {
        if (currentState == AgathaState.InfiltratingHouse || currentState == AgathaState.SearchingHouse || currentState == AgathaState.LeavingHouse)
        {
            return true;
        }

        for (int i = 0; i < BackroomsDoor.AllDoors.Count; i++)
        {
            var d = BackroomsDoor.AllDoors[i];
            if (d == null) continue;
            Transform h = d.transform.parent;
            if (h == null) continue;
            if (Level94HouseTeleporter.IsPointStrictlyInsideHouse(h, transform.position))
            {
                return true;
            }
        }
        return false;
    }

    public bool IsWaitingOutsideDoor(BackroomsDoor door)
    {
        if (currentState == AgathaState.Inactive || currentState == AgathaState.JumpscareAttack) return false;
        if (door == null || !isActiveAndEnabled) return false;

        if (currentState == AgathaState.KnockingAtDoor && targetShelterDoor == door)
        {
            return true;
        }

        return Vector3.Distance(transform.position, door.transform.position) <= 4.5f;
    }

    public bool ShouldAutoOpenDoors()
    {
        return isActiveAndEnabled &&
               currentState != AgathaState.Inactive &&
               currentState != AgathaState.JumpscareAttack &&
               currentState != AgathaState.KnockingAtDoor &&
               currentState != AgathaState.ApproachingShelter;
    }

    public float GetEffectiveSpeed(float baseSpeed)
    {
        if (Level94DayNightCycle.IsNightActive && !IsInsideHouse())
        {
            return baseSpeed * nightOutsideSpeedMultiplier;
        }
        return baseSpeed;
    }

    private void OnEnable()
    {
        Instance = this;
        Level94DayNightCycle.OnNightStarted += HandleNightStarted;
        Level94DayNightCycle.OnNightEnded += HandleNightEnded;
        PlayerNoiseEmitter.OnNoiseEmitted += HandleNoiseHeard;
    }

    private void OnDisable()
    {
        Level94DayNightCycle.OnNightStarted -= HandleNightStarted;
        Level94DayNightCycle.OnNightEnded -= HandleNightEnded;
        PlayerNoiseEmitter.OnNoiseEmitted -= HandleNoiseHeard;
        if (Instance == this) Instance = null;
    }

    private void Start()
    {
        InitializePlayableBounds();
        LocatePlayer();
        doorTimer = Random.Range(10f, doorOpenInterval);
        EnsureDoorCollisionsIgnored();

        if (Level94DayNightCycle.IsNightActive)
        {
            if (currentState == AgathaState.Inactive)
            {
                SpawnForNight();
            }
        }
        else
        {
            Vector3 clampedPos = ClampToPlayableBounds(transform.position, moveBoundaryInset);
            if (TrySnapToOutdoorGround(clampedPos, out Vector3 groundedPos))
            {
                transform.position = groundedPos;
            }
            else
            {
                transform.position = SnapToTerrainSurface(clampedPos);
            }
            DespawnForDay();
        }
    }

    private void LocatePlayer()
    {
        if (player == null)
        {
            GameObject p = GameObject.FindWithTag("Player") ?? GameObject.Find("PlayerCapsule");
            if (p != null)
            {
                player = p.transform;
                playerFlashlight = p.GetComponentInChildren<Flashlight>();
            }
        }
        else if (playerFlashlight == null)
        {
            playerFlashlight = player.GetComponentInChildren<Flashlight>();
        }

        if (player != null && player.GetComponent<PlayerNoiseEmitter>() == null)
        {
            player.gameObject.AddComponent<PlayerNoiseEmitter>();
        }
    }

    // =========================================================================
    // Playable Boundary Containment & Terrain Surface Snapping
    // =========================================================================

    private void EnsureBoundsInitialized()
    {
        if (!boundsInitialized)
        {
            InitializePlayableBounds();
        }
    }

    /// <summary>
    /// Reads the playable village perimeter from scene boundary colliders (or configured fallback bounds)
    /// and ensures carving NavMeshObstacles keep Agatha inside the fences.
    /// </summary>
    public void InitializePlayableBounds()
    {
        float minX = fallbackMinX + 0.75f;
        float maxX = fallbackMaxX - 0.75f;
        float minZ = fallbackMinZ + 0.75f;
        float maxZ = fallbackMaxZ - 0.75f;

        GameObject borderRoot = GameObject.Find("LEVEL 94 Border Fences");
        Transform boundsParent = borderRoot != null ? borderRoot.transform.Find("Boundary_Colliders") : null;
        if (boundsParent == null)
        {
            GameObject envBounds = GameObject.Find("Level94_Environment/Boundary_Colliders");
            if (envBounds != null) boundsParent = envBounds.transform;
        }

        if (boundsParent != null)
        {
            for (int i = 0; i < boundsParent.childCount; i++)
            {
                Transform child = boundsParent.GetChild(i);
                BoxCollider box = child.GetComponent<BoxCollider>();
                if (box == null || !child.gameObject.activeInHierarchy || !box.enabled) continue;

                NavMeshObstacle obs = child.GetComponent<NavMeshObstacle>();
                if (obs == null) obs = child.gameObject.AddComponent<NavMeshObstacle>();
                obs.shape = NavMeshObstacleShape.Box;
                obs.center = box.center;
                obs.size = box.size;
                obs.carving = true;
                obs.carveOnlyStationary = true;

                Bounds b = box.bounds;
                if (b.size.sqrMagnitude <= 0.1f) continue;

                if (child.name == "Boundary_Wall_West" || child.name == "Bound_West")
                    minX = b.max.x;
                else if (child.name == "Boundary_Wall_East" || child.name == "Bound_East")
                    maxX = b.min.x;
                else if (child.name == "Boundary_Wall_South" || child.name == "Bound_South")
                    minZ = b.max.z;
                else if (child.name == "Boundary_Wall_North" || child.name == "Bound_North")
                    maxZ = b.min.z;
            }
        }

        if (minX < maxX - 4f && minZ < maxZ - 4f)
        {
            boundMinX = minX;
            boundMaxX = maxX;
            boundMinZ = minZ;
            boundMaxZ = maxZ;
        }
        else
        {
            boundMinX = fallbackMinX + 0.75f;
            boundMaxX = fallbackMaxX - 0.75f;
            boundMinZ = fallbackMinZ + 0.75f;
            boundMaxZ = fallbackMaxZ - 0.75f;
        }

        boundsInitialized = true;
    }

    public bool IsInsidePlayableBounds(Vector3 pos, float inset = 0f)
    {
        EnsureBoundsInitialized();
        return pos.x >= boundMinX + inset && pos.x <= boundMaxX - inset &&
               pos.z >= boundMinZ + inset && pos.z <= boundMaxZ - inset;
    }

    public Vector3 ClampToPlayableBounds(Vector3 pos, float inset = 0f)
    {
        EnsureBoundsInitialized();
        float minX = boundMinX + inset;
        float maxX = boundMaxX - inset;
        float minZ = boundMinZ + inset;
        float maxZ = boundMaxZ - inset;

        if (minX > maxX)
        {
            float cx = (boundMinX + boundMaxX) * 0.5f;
            minX = maxX = cx;
        }
        if (minZ > maxZ)
        {
            float cz = (boundMinZ + boundMaxZ) * 0.5f;
            minZ = maxZ = cz;
        }

        pos.x = Mathf.Clamp(pos.x, minX, maxX);
        pos.z = Mathf.Clamp(pos.z, minZ, maxZ);
        return pos;
    }

    private Vector3 GetVillageCenter()
    {
        EnsureBoundsInitialized();
        return new Vector3((boundMinX + boundMaxX) * 0.5f, 0f, (boundMinZ + boundMaxZ) * 0.5f);
    }

    private Transform FindHouseContainingPoint(Vector3 worldPos)
    {
        for (int i = 0; i < BackroomsDoor.AllDoors.Count; i++)
        {
            var d = BackroomsDoor.AllDoors[i];
            if (d == null) continue;
            Transform h = d.transform.parent;
            if (h != null && Level94HouseTeleporter.IsPointStrictlyInsideHouse(h, worldPos))
            {
                return h;
            }
        }

        GameObject hood = GameObject.Find("LEVEL 94 Neighborhood") ?? GameObject.Find("LEVEL 94 Houses (Randomized)");
        if (hood != null)
        {
            Transform hoodTr = hood.transform;
            for (int i = 0; i < hoodTr.childCount; i++)
            {
                Transform h = hoodTr.GetChild(i);
                if (h != null && h.gameObject.activeInHierarchy &&
                    Level94HouseTeleporter.IsPointStrictlyInsideHouse(h, worldPos))
                {
                    return h;
                }
            }
        }

        return null;
    }

    private bool IsPositionInsideAnyHouse(Vector3 worldPos)
    {
        return FindHouseContainingPoint(worldPos) != null;
    }

    private static Transform FindHeadBoneRecursive(Transform root)
    {
        if (root == null) return null;
        for (int i = 0; i < root.childCount; i++)
        {
            Transform ch = root.GetChild(i);
            string n = ch.name.ToLowerInvariant();
            if (n.Contains("head_jaw") || n.Contains("head_top") || n.Contains("head"))
            {
                return ch;
            }
            Transform found = FindHeadBoneRecursive(ch);
            if (found != null) return found;
        }
        return null;
    }

    private void EnsureDoorCollisionsIgnored()
    {
        Collider[] myCols = GetComponentsInChildren<Collider>(true);
        if (myCols == null || myCols.Length == 0) return;

        for (int i = 0; i < BackroomsDoor.AllDoors.Count; i++)
        {
            BackroomsDoor door = BackroomsDoor.AllDoors[i];
            if (door == null) continue;

            Collider[] cols = door.GetComponentsInChildren<Collider>(true);
            for (int c = 0; c < cols.Length; c++)
            {
                Collider doorCol = cols[c];
                if (doorCol == null) continue;
                for (int m = 0; m < myCols.Length; m++)
                {
                    if (myCols[m] != null && myCols[m] != doorCol)
                    {
                        Physics.IgnoreCollision(myCols[m], doorCol, true);
                    }
                }
            }
        }
        doorCollisionsIgnoredForCC = true;
    }

    private bool IsIgnoredGroundCollider(Collider col, bool ignoreStructures)
    {
        if (col == null || col.isTrigger) return true;
        Transform ct = col.transform;
        if (ct == transform || ct.IsChildOf(transform)) return true;
        if (player != null && (ct == player || ct.IsChildOf(player))) return true;

        Transform cur = ct;
        while (cur != null)
        {
            string n = cur.name;
            if (n.IndexOf("Boundary_Wall", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Bound_", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Fence", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Anomaly_", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Ceiling", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            if (ignoreStructures &&
                (n.IndexOf("House", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                 n.IndexOf("Retopo", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                 n.IndexOf("Wall_", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                 n.IndexOf("Door", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                 n.IndexOf("Locker", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                 n.IndexOf("WaterTower", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                 n.IndexOf("Bedroom_", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                 n.IndexOf("Streetlight", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                 n.IndexOf("Mailbox", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                 n.IndexOf("Porch", System.StringComparison.OrdinalIgnoreCase) >= 0))
            {
                return true;
            }

            cur = cur.parent;
        }

        return false;
    }

    private bool TryFindNearestValidGroundHit(Vector3 rayStart, float maxDistance, bool ignoreStructures, bool requireFlatNormal, out RaycastHit bestHit)
    {
        bestHit = default;
        int hitCount = Physics.RaycastNonAlloc(rayStart, Vector3.down, _physicsBuffer, maxDistance, ~0, QueryTriggerInteraction.Ignore);
        float bestDist = float.MaxValue;
        int bestIdx = -1;

        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit hit = _physicsBuffer[i];
            if (hit.distance >= bestDist) continue;
            if (IsIgnoredGroundCollider(hit.collider, ignoreStructures)) continue;
            if (requireFlatNormal && hit.normal.y < 0.45f) continue;

            bestDist = hit.distance;
            bestIdx = i;
        }

        if (bestIdx >= 0)
        {
            bestHit = _physicsBuffer[bestIdx];
            return true;
        }
        return false;
    }

    private bool TrySnapToOutdoorGround(Vector3 targetPos, out Vector3 snappedPos)
    {
        snappedPos = targetPos;
        float rayStartY = Mathf.Max(targetPos.y, 20f) + terrainRaycastHeight;
        Vector3 rayStart = new Vector3(targetPos.x, rayStartY, targetPos.z);

        if (TryFindNearestValidGroundHit(rayStart, terrainRaycastHeight * 3.0f, ignoreStructures: true, requireFlatNormal: true, out RaycastHit hit))
        {
            snappedPos = hit.point + Vector3.up * groundOffset;
            return true;
        }

        return false;
    }

    public Vector3 SnapToTerrainSurface(Vector3 targetPos)
    {
        Vector3 rayStart = new Vector3(targetPos.x, targetPos.y + terrainRaycastHeight, targetPos.z);
        if (TryFindNearestValidGroundHit(rayStart, terrainRaycastHeight * 2.5f, ignoreStructures: false, requireFlatNormal: false, out RaycastHit hit))
        {
            return hit.point + Vector3.up * groundOffset;
        }
        return targetPos;
    }

    private void KeepGrounded()
    {
        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.baseOffset = groundOffset;
            return;
        }

        Vector3 rayStart = transform.position + Vector3.up * 2.5f;
        if (TryFindNearestValidGroundHit(rayStart, 6.0f, ignoreStructures: false, requireFlatNormal: false, out RaycastHit hit))
        {
            Vector3 p = transform.position;
            p.y = Mathf.Lerp(p.y, hit.point.y + groundOffset, Time.deltaTime * 20f);
            transform.position = p;
        }
    }

    private void WarpToPosition(Vector3 targetPos)
    {
        targetPos = ClampToPlayableBounds(targetPos, moveBoundaryInset);

        if (characterController != null)
        {
            characterController.enabled = false;
        }

        transform.position = targetPos;

        if (agent != null)
        {
            if (!agent.enabled) agent.enabled = true;
            bool warped = agent.Warp(targetPos);
            if ((!warped || !agent.isOnNavMesh) &&
                NavMesh.SamplePosition(targetPos, out NavMeshHit hit, 8.0f, NavMesh.AllAreas) &&
                IsInsidePlayableBounds(hit.position, moveBoundaryInset))
            {
                agent.Warp(hit.position);
            }
        }

        lastNavDestination = new Vector3(float.NaN, float.NaN, float.NaN);
        navStallTimer = 0f;
    }

    private void EnforcePlayableBounds()
    {
        if (IsInsidePlayableBounds(transform.position, moveBoundaryInset * 0.5f)) return;

        Vector3 safePos = FindNearestValidInBoundsPosition(transform.position);
        Debug.LogWarning($"<color=#FF8800><b>[Agatha]</b></color> Corrected out-of-bounds position ({transform.position.x:F1}, {transform.position.z:F1}) -> ({safePos.x:F1}, {safePos.z:F1}).");
        WarpToPosition(safePos);
    }

    private Vector3 FindNearestValidInBoundsPosition(Vector3 fromPos)
    {
        Vector3 villageCenter = GetVillageCenter();
        Vector3 clamped = ClampToPlayableBounds(fromPos, spawnBoundaryInset);

        for (int step = 0; step <= 8; step++)
        {
            float t = step / 8f;
            Vector3 probe = Vector3.Lerp(clamped, villageCenter, t);
            if (!TrySnapToOutdoorGround(probe, out Vector3 groundPos)) continue;
            if (IsPositionInsideAnyHouse(groundPos)) continue;

            if (NavMesh.SamplePosition(groundPos, out NavMeshHit hit, 6.0f, NavMesh.AllAreas) &&
                IsInsidePlayableBounds(hit.position, spawnBoundaryInset) &&
                !IsPositionInsideAnyHouse(hit.position))
            {
                return hit.position + Vector3.up * groundOffset;
            }
        }

        if (TrySnapToOutdoorGround(villageCenter, out Vector3 centerGround))
        {
            if (NavMesh.SamplePosition(centerGround, out NavMeshHit centerHit, 10.0f, NavMesh.AllAreas) &&
                IsInsidePlayableBounds(centerHit.position, spawnBoundaryInset))
            {
                return centerHit.position + Vector3.up * groundOffset;
            }
            return centerGround;
        }

        return villageCenter;
    }

    // =========================================================================
    // Night Spawning & Despawning
    // =========================================================================

    private void HandleNightStarted()
    {
        SpawnForNight();
    }

    private void HandleNightEnded()
    {
        DespawnForDay();
    }

    public void SpawnForNight(bool forceRespawn = false)
    {
        InitializePlayableBounds();
        LocatePlayer();
        if (player == null) return;

        if (!forceRespawn && currentState != AgathaState.Inactive && IsInsidePlayableBounds(transform.position, moveBoundaryInset))
        {
            return;
        }

        Vector3 spawnPos = FindNightSpawnPoint();
        WarpToPosition(spawnPos);

        // Orient Agatha toward the player so she is actively stalking toward the neighborhood
        Vector3 toPlayer = player.position - transform.position;
        toPlayer.y = 0f;
        if (toPlayer.sqrMagnitude > 0.01f)
        {
            transform.rotation = Quaternion.LookRotation(toPlayer.normalized);
        }

        if (agent != null && agent.enabled)
        {
            if (!agent.isOnNavMesh)
            {
                if (NavMesh.SamplePosition(transform.position, out NavMeshHit spawnHit, 6.0f, NavMesh.AllAreas))
                {
                    agent.Warp(spawnHit.position);
                }
            }

            if (agent.isOnNavMesh)
            {
                agent.speed = GetEffectiveSpeed(stalkSpeed);
                agent.stoppingDistance = 0.65f;
                agent.isStopped = false;
            }
        }

        EnsureDoorCollisionsIgnored();

        // Authentic Bracken Stalking: permanently manifested, sneaking through the dark fog
        ambushInProgress = false;
        hasVisualContact = false;
        lostSightTimer = 0f;
        noiseInvestigateTimer = 0f;
        wanderRepathTimer = 0f;
        navStallTimer = 0f;
        wasNoticedPreviousFrame = false;
        noticedSfxTimer = 0f;
        noticedSfxCooldownTimer = 0f;
        brackenRetreatTimer = 0f;
        stareAngerTimer = 0f;
        lockerEscapeTimer = 0f;
        if (flashlightFlickerRoutine != null)
        {
            StopCoroutine(flashlightFlickerRoutine);
            flashlightFlickerRoutine = null;
        }
        currentFallbackTarget = Vector3.zero;
        ResetAnimatorToIdle();
        SetVisibility(true);
        SetManifestedVisible(true);
        currentState = AgathaState.StalkingNeighborhood;
        doorTimer = Random.Range(16f, doorOpenInterval + 6f);

        Vector3 initialTarget = ComputeBrackenPursuitTarget();
        MoveTowards(initialTarget, GetEffectiveSpeed(stalkSpeed));

        PlayStalkerWhisper();
        Debug.Log($"<color=#FF2244><b>[Agatha]</b></color> Agatha has risen at ({spawnPos.x:F1}, {spawnPos.y:F1}, {spawnPos.z:F1}) stalking through the night fog!");
    }

    public void DespawnForDay()
    {
        ambushInProgress = false;
        hasVisualContact = false;
        noiseInvestigateTimer = 0f;
        wasNoticedPreviousFrame = false;
        noticedSfxTimer = 0f;
        noticedSfxCooldownTimer = 0f;
        brackenRetreatTimer = 0f;
        stareAngerTimer = 0f;
        lockerEscapeTimer = 0f;
        if (flashlightFlickerRoutine != null)
        {
            StopCoroutine(flashlightFlickerRoutine);
            flashlightFlickerRoutine = null;
        }
        isManifestedVisible = false;
        if (currentBehaviorRoutine != null)
        {
            StopCoroutine(currentBehaviorRoutine);
            currentBehaviorRoutine = null;
        }
        currentState = AgathaState.Inactive;
        ResetAnimatorToIdle();
        if (agent != null && !agent.enabled) agent.enabled = true;
        if (agent != null && agent.isOnNavMesh)
        {
            agent.isStopped = true;
        }

        SetVisibility(false);
        if (chaseAudioSource != null && chaseAudioSource.isPlaying)
        {
            chaseAudioSource.Stop();
        }
        Debug.Log("<color=#88FF88><b>[Agatha]</b></color> Daytime has broken: Agatha retreated into the Backrooms shadows.");
    }

    private void SetVisibility(bool visible)
    {
        SetManifestedVisible(visible);

        Collider[] cols = GetComponentsInChildren<Collider>(true);
        foreach (var c in cols)
        {
            if (c != null)
            {
                c.enabled = visible;
            }
        }
    }

    private void SetManifestedVisible(bool visible)
    {
        isManifestedVisible = visible;
        Renderer[] rends = GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < rends.Length; i++)
        {
            if (rends[i] != null) rends[i].enabled = visible;
        }
    }

    private void UpdateNightVisibilityCycle()
    {
        if (currentState == AgathaState.Inactive) return;
        if (!isManifestedVisible)
        {
            SetManifestedVisible(true);
        }
    }

    private bool TryValidateSpawnCandidate(
        Vector3 candidate,
        float minPlayerDist,
        bool hasPlayerNav,
        Vector3 playerNavPos,
        out Vector3 validPos,
        out bool isNavMeshComplete)
    {
        validPos = Vector3.zero;
        isNavMeshComplete = false;

        if (!IsInsidePlayableBounds(candidate, spawnBoundaryInset)) return false;
        if (!TrySnapToOutdoorGround(candidate, out Vector3 groundPos)) return false;
        if (IsPositionInsideAnyHouse(groundPos)) return false;

        if (NavMesh.SamplePosition(groundPos, out NavMeshHit navHit, 4.5f, NavMesh.AllAreas))
        {
            Vector3 navPos = navHit.position + Vector3.up * groundOffset;
            if (!IsInsidePlayableBounds(navPos, spawnBoundaryInset)) return false;
            if (IsPositionInsideAnyHouse(navPos)) return false;

            if (player != null)
            {
                float flatDist = Vector2.Distance(new Vector2(navPos.x, navPos.z), new Vector2(player.position.x, player.position.z));
                if (flatDist < minPlayerDist) return false;
            }

            if (hasPlayerNav)
            {
                NavMeshPath path = new NavMeshPath();
                if (NavMesh.CalculatePath(navHit.position, playerNavPos, NavMesh.AllAreas, path) &&
                    path.status == NavMeshPathStatus.PathComplete)
                {
                    isNavMeshComplete = true;
                    validPos = navPos;
                    return true;
                }
                // Partial or invalid paths are outside or separated by perimeter fences: reject immediately!
                return false;
            }

            validPos = navPos;
            isNavMeshComplete = true;
            return true;
        }

        return false;
    }

    private Vector3 FindNightSpawnPoint()
    {
        InitializePlayableBounds();
        if (player == null)
        {
            return FindNearestValidInBoundsPosition(transform.position);
        }

        Vector3 safePlayerPos = ClampToPlayableBounds(player.position, spawnBoundaryInset);
        Vector3 villageCenter = GetVillageCenter();

        bool hasPlayerNav = NavMesh.SamplePosition(player.position, out NavMeshHit pNavHit, 6.0f, NavMesh.AllAreas);
        Vector3 playerNavPos = hasPlayerNav ? pNavHit.position : safePlayerPos;

        // Pass 1: 36 random-angle attempts 18m-34m around the player, strictly inside playable village bounds
        for (int i = 0; i < 36; i++)
        {
            float angle = Random.Range(0f, Mathf.PI * 2f);
            float dist = Random.Range(18f, 34f);
            Vector3 candidate = safePlayerPos + new Vector3(Mathf.Cos(angle) * dist, 0f, Mathf.Sin(angle) * dist);

            if (TryValidateSpawnCandidate(candidate, 14f, hasPlayerNav, playerNavPos, out Vector3 validPos, out bool isComplete))
            {
                if (isComplete) return validPos;
            }
        }

        // Pass 2: 20 inward-cone attempts toward the village center (handles corners & edges)
        Vector3 toCenter = villageCenter - safePlayerPos;
        toCenter.y = 0f;
        if (toCenter.sqrMagnitude < 0.01f) toCenter = Vector3.forward;
        float centerAngle = Mathf.Atan2(toCenter.z, toCenter.x);

        for (int i = 0; i < 20; i++)
        {
            float angle = centerAngle + Random.Range(-75f, 75f) * Mathf.Deg2Rad;
            float dist = Random.Range(16f, 32f);
            Vector3 candidate = safePlayerPos + new Vector3(Mathf.Cos(angle) * dist, 0f, Mathf.Sin(angle) * dist);

            if (TryValidateSpawnCandidate(candidate, 12f, hasPlayerNav, playerNavPos, out Vector3 validPos, out bool isComplete))
            {
                if (isComplete) return validPos;
            }
        }

        // Pass 3: Front-yard fallback 5m in front of house doors (16m-55m from player)
        Vector3 bestYard = Vector3.zero;
        float bestYardScore = float.MaxValue;
        for (int i = 0; i < BackroomsDoor.AllDoors.Count; i++)
        {
            BackroomsDoor d = BackroomsDoor.AllDoors[i];
            if (d == null) continue;
            Transform house = d.transform.parent;
            Vector3 yardCandidate = house != null
                ? house.TransformPoint(new Vector3(0.48f, 0.05f, 5.0f))
                : d.transform.position + d.transform.forward * 5.0f;

            if (TryValidateSpawnCandidate(yardCandidate, 10f, hasPlayerNav, playerNavPos, out Vector3 validPos, out bool isComplete))
            {
                if (isComplete)
                {
                    float distToP = Vector2.Distance(new Vector2(validPos.x, validPos.z), new Vector2(player.position.x, player.position.z));
                    float score = Mathf.Abs(distToP - 24f);
                    if (score < bestYardScore)
                    {
                        bestYardScore = score;
                        bestYard = validPos;
                    }
                }
            }
        }
        if (bestYardScore < float.MaxValue) return bestYard;

        // Pass 4: Absolute safe inward fallback on village center side
        Vector3 inwardFallback = Vector3.MoveTowards(safePlayerPos, villageCenter, 20f);
        return FindNearestValidInBoundsPosition(inwardFallback);
    }

    private void PlayStalkerWhisper()
    {
        if (ambientWhisperClip != null && audioSource != null)
        {
            audioSource.PlayOneShot(ambientWhisperClip, 0.75f * audioVolume * GameSettings.MasterVolume);
        }
    }

    // =========================================================================
    // AI Loop & States
    // =========================================================================

    private float reviveCalmTimer;

    private void Update()
    {
        if (PauseMenuController.IsPaused || GameOverController.IsGameOver || VictoryController.IsGameWon) return;
        if (currentState == AgathaState.Inactive || currentState == AgathaState.JumpscareAttack) return;
        if (reviveCalmTimer > 0f)
        {
            reviveCalmTimer -= Time.deltaTime;
            UpdateAnimation();
            UpdateChaseAudio();
            return;
        }

        if (Level94DayNightCycle.IsNightActive)
        {
            UpdateNightVisibilityCycle();
        }

        if (ambushInProgress)
        {
            SetManifestedVisible(true);
            UpdateAnimation();
            return;
        }

        // Check for lethal Window Ambush when player hides in a bright house at night and walks near the front window!
        if (Level94DayNightCycle.IsNightActive && CheckWindowAmbushTrigger())
        {
            return;
        }

        // If currently in scripted door knocking / house invasion sequence, let the coroutine handle locomotion and actions
        if (currentState == AgathaState.KnockingAtDoor || currentState == AgathaState.InfiltratingHouse ||
            currentState == AgathaState.SearchingHouse || currentState == AgathaState.LeavingHouse)
        {
            UpdateNoticeAndSfx(allowStartChase: false);
            UpdateAnimation();
            UpdateChaseAudio();
            return;
        }

        KeepGrounded();
        EnforcePlayableBounds();

        if (player == null)
        {
            LocatePlayer();
            if (player == null) return;
        }

        if ((currentState == AgathaState.ChasingPlayer || currentState == AgathaState.BreachingHouse) &&
            PlayerLockerController.IsInLocker)
        {
            OnPlayerHidInLocker();
            return;
        }

        UpdateNoticeAndSfx(allowStartChase: lockerEscapeTimer <= 0f);

        // 1. Vision & Flashlight Detection
        bool canSeePlayer = lockerEscapeTimer <= 0f && CheckSightToPlayer();

        if (canSeePlayer)
        {
            hasVisualContact = true;
            lostSightTimer = 0f;
            lastKnownPlayerPos = player.position;
        }
        else if (hasVisualContact)
        {
            lostSightTimer += Time.deltaTime;
            if (lostSightTimer > 7.0f)
            {
                hasVisualContact = false;
            }
        }

        // 2. Flashlight Flicker Dread Effect
        float distToPlayer = Vector3.Distance(transform.position, player.position);
        if (distToPlayer < 28.0f && playerFlashlight != null && playerFlashlight.IsOn)
        {
            float flickerChance = (currentState == AgathaState.ChasingPlayer || distToPlayer < 14f) ? 0.045f : 0.020f;
            if (flashlightFlickerRoutine == null && Random.value < flickerChance)
            {
                flashlightFlickerRoutine = StartCoroutine(FlashlightFlickerRoutine());
            }
        }

        // 3. State Machine Execution
        switch (currentState)
        {
            case AgathaState.StalkingNeighborhood:
                UpdateStalking();
                break;

            case AgathaState.EvadingPlayer:
                UpdateEvading();
                break;

            case AgathaState.InvestigatingDoor:
                UpdateDoorInvestigation();
                break;

            case AgathaState.ApproachingShelter:
                UpdateApproachingShelter();
                break;

            case AgathaState.ChasingPlayer:
                UpdateChase();
                break;

            case AgathaState.BreachingHouse:
                UpdateBreach();
                break;
        }

        // 4. Drive Animator & Notice-Triggered Chase SFX
        UpdateAnimation();
        UpdateChaseAudio();
    }

    private bool IsPlayerNoticingAgatha()
    {
        if (!isManifestedVisible || player == null) return false;
        if (PlayerLockerController.IsInLocker || PlayerVentController.IsInVent) return false;

        if (cachedPlayerCam == null)
        {
            cachedPlayerCam = Camera.main;
            if (cachedPlayerCam == null) cachedPlayerCam = player.GetComponentInChildren<Camera>();
        }
        if (cachedPlayerCam == null) return false;

        Transform camTr = cachedPlayerCam.transform;
        bool flashlightOn = playerFlashlight != null && playerFlashlight.IsOn;
        float maxNoticeDist = flashlightOn ? noticeMaxDistanceFlashlight : noticeMaxDistance;

        _sampleTargets2[0] = transform.position + Vector3.up * 1.15f;
        _sampleTargets2[1] = transform.position + Vector3.up * 1.65f;

        for (int i = 0; i < _sampleTargets2.Length; i++)
        {
            Vector3 toPoint = _sampleTargets2[i] - camTr.position;
            float dist = toPoint.magnitude;
            if (dist > maxNoticeDist) continue;
            if (dist <= 0.35f) return true;

            Vector3 dir = toPoint / dist;
            if (Vector3.Angle(camTr.forward, dir) > noticeFovHalfAngle) continue;

            int hitCount = Physics.RaycastNonAlloc(camTr.position, dir, _physicsBuffer, dist, ~0, QueryTriggerInteraction.Ignore);
            bool blocked = false;
            for (int h = 0; h < hitCount; h++)
            {
                Transform ht = _physicsBuffer[h].transform;
                if (ht == null) continue;
                if (ht == player || ht.IsChildOf(player) || player.IsChildOf(ht)) continue;
                if (ht == transform || ht.IsChildOf(transform)) continue;
                if (ht.name.StartsWith("Chalk_")) continue;

                blocked = true;
                break;
            }

            if (!blocked) return true;
        }

        return false;
    }

    private void UpdateNoticeAndSfx(bool allowStartChase)
    {
        float dt = Time.deltaTime;
        if (noticedSfxCooldownTimer > 0f) noticedSfxCooldownTimer -= dt;
        if (noticedSfxTimer > 0f) noticedSfxTimer -= dt;
        if (lockerEscapeTimer > 0f) lockerEscapeTimer -= dt;

        bool noticedNow = IsPlayerNoticingAgatha();

        if (noticedNow)
        {
            stareAngerTimer += dt;

            // First frame player turns and spots Agatha: play shocking stinger audio!
            if (!wasNoticedPreviousFrame && noticedSfxCooldownTimer <= 0f)
            {
                noticedSfxTimer = noticeSfxDuration;
                noticedSfxCooldownTimer = noticeSfxCooldown;

                if (spottedAudioClip != null && audioSource != null)
                {
                    audioSource.PlayOneShot(spottedAudioClip, 1.0f * audioVolume * GameSettings.MasterVolume);
                }
            }

            // Quick glance reaction (< 2.0s): Bracken Evade & Retreat!
            if (stareAngerTimer < brackenStareEnrageTime)
            {
                if (currentState == AgathaState.StalkingNeighborhood ||
                    currentState == AgathaState.InvestigatingDoor ||
                    currentState == AgathaState.ApproachingShelter)
                {
                    StartBrackenRetreat();
                }
            }
            else // Stare Anger threshold reached (> 2.0s continuous stare)!
            {
                if (currentState != AgathaState.ChasingPlayer && allowStartChase)
                {
                    StartEnragedChase();
                }
            }
        }
        else
        {
            // Player looked away: cool down stare anger
            stareAngerTimer = Mathf.Max(0f, stareAngerTimer - dt * 1.5f);
        }

        wasNoticedPreviousFrame = noticedNow;
    }

    private void StartBrackenRetreat()
    {
        if (currentState == AgathaState.JumpscareAttack || currentState == AgathaState.Inactive) return;
        if (currentBehaviorRoutine != null)
        {
            StopCoroutine(currentBehaviorRoutine);
            currentBehaviorRoutine = null;
        }

        currentState = AgathaState.EvadingPlayer;
        brackenRetreatTimer = brackenRetreatDuration;
        hasVisualContact = false;

        if (chaseAudioSource != null && chaseAudioSource.isPlaying)
        {
            chaseAudioSource.Stop();
        }

        Vector3 retreatDest = PickBrackenRetreatPoint();
        MoveTowards(retreatDest, GetEffectiveSpeed(chaseSpeed * 0.95f));
        Debug.Log("<color=#FF8800><b>[Agatha]</b></color> Player glanced at Agatha! Agatha is evading into cover.");
    }

    private void StartEnragedChase()
    {
        if (currentState == AgathaState.JumpscareAttack || currentState == AgathaState.Inactive) return;
        if (currentBehaviorRoutine != null)
        {
            StopCoroutine(currentBehaviorRoutine);
            currentBehaviorRoutine = null;
        }

        currentState = AgathaState.ChasingPlayer;
        hasVisualContact = true;
        lostSightTimer = 0f;
        lastKnownPlayerPos = player != null ? player.position : transform.position;

        if (enrageScreamAudio != null && audioSource != null)
        {
            audioSource.PlayOneShot(enrageScreamAudio, audioVolume * GameSettings.MasterVolume);
        }
        else if (killScreamAudio != null && audioSource != null)
        {
            audioSource.PlayOneShot(killScreamAudio, audioVolume * GameSettings.MasterVolume);
        }

        if (chaseAudioSource != null && !chaseAudioSource.isPlaying)
        {
            chaseAudioSource.volume = audioVolume * GameSettings.MasterVolume;
            chaseAudioSource.Play();
        }

        Debug.Log("<color=#FF0000><b>[Agatha]</b></color> PLAYER STARED TOO LONG! Agatha is ENRAGED and charging!");
    }

    private void UpdateEvading()
    {
        brackenRetreatTimer -= Time.deltaTime;
        if (brackenRetreatTimer <= 0f)
        {
            currentState = AgathaState.StalkingNeighborhood;
            stareAngerTimer = 0f;
            wanderRepathTimer = 0f;
            Debug.Log("<color=#00FF88><b>[Agatha]</b></color> Agatha finished evading: resuming stealth stalk behind player.");
            return;
        }

        if (player != null)
        {
            float dist = Vector3.Distance(transform.position, player.position);
            if (dist < 3.2f)
            {
                stareAngerTimer = brackenStareEnrageTime;
                StartEnragedChase();
                return;
            }
        }

        Vector3 retreatDest = PickBrackenRetreatPoint();
        MoveTowards(retreatDest, GetEffectiveSpeed(chaseSpeed * 0.95f));
    }

    private Vector3 PickBrackenRetreatPoint()
    {
        if (player == null) return PickSuburbanWanderPoint();

        Vector3 awayFromPlayer = transform.position - player.position;
        awayFromPlayer.y = 0f;
        if (awayFromPlayer.sqrMagnitude < 0.01f) awayFromPlayer = -player.forward;
        awayFromPlayer.Normalize();

        Vector3 candidate = player.position + awayFromPlayer * 25.0f;
        candidate = ClampToPlayableBounds(candidate, moveBoundaryInset);

        if (TrySnapToOutdoorGround(candidate, out Vector3 groundPos))
        {
            if (NavMesh.SamplePosition(groundPos, out NavMeshHit hit, 5.0f, NavMesh.AllAreas) &&
                IsInsidePlayableBounds(hit.position, moveBoundaryInset))
            {
                return hit.position + Vector3.up * groundOffset;
            }
            return groundPos;
        }

        return candidate;
    }

    private bool CheckSightToPlayer()
    {
        if (player == null) return false;
        if (PlayerLockerController.IsInLocker || PlayerVentController.IsInVent) return false;

        Vector3 eyePos = transform.position + Vector3.up * eyeHeight;
        Vector3 playerChest = player.position + Vector3.up * 1.0f;
        float dist = Vector3.Distance(eyePos, playerChest);

        bool flashlightOn = playerFlashlight != null && playerFlashlight.IsOn;
        float maxDist = flashlightOn ? viewDistanceFlashlight : viewDistance;

        if (dist > maxDist) return false;

        Vector3 flatToPlayer = new Vector3(player.position.x - transform.position.x, 0f, player.position.z - transform.position.z);
        float horizDist = flatToPlayer.magnitude;
        float proximityDist = flashlightOn ? 12.0f : 7.0f;
        float effectiveAngle = flashlightOn ? Mathf.Max(viewAngle, 160.0f) : viewAngle;

        if (horizDist > proximityDist)
        {
            Vector3 flatForward = new Vector3(transform.forward.x, 0f, transform.forward.z);
            if (flatForward.sqrMagnitude > 0.001f && flatToPlayer.sqrMagnitude > 0.001f)
            {
                float angle = Vector3.Angle(flatForward.normalized, flatToPlayer.normalized);
                if (angle > effectiveAngle * 0.5f) return false;
            }
        }

        _sampleTargets3[0] = player.position + Vector3.up * 1.45f;
        _sampleTargets3[1] = player.position + Vector3.up * 1.00f;
        _sampleTargets3[2] = player.position + Vector3.up * 0.55f;

        for (int i = 0; i < _sampleTargets3.Length; i++)
        {
            Vector3 toTarget = _sampleTargets3[i] - eyePos;
            float targetDist = toTarget.magnitude;
            if (targetDist <= 0.45f) return true;

            int hitCount = Physics.RaycastNonAlloc(eyePos, toTarget / targetDist, _physicsBuffer, targetDist, ~0, QueryTriggerInteraction.Ignore);
            bool blocked = false;
            for (int h = 0; h < hitCount; h++)
            {
                Transform hitT = _physicsBuffer[h].transform;
                if (hitT == null) continue;
                if (hitT == transform || hitT.IsChildOf(transform)) continue;
                if (hitT == player || hitT.IsChildOf(player) || player.IsChildOf(hitT)) continue;
                if (hitT.name.StartsWith("Chalk_")) continue;

                blocked = true;
                break;
            }

            if (!blocked) return true;
        }

        return false;
    }

    private bool HasUnobstructedLineToPlayer()
    {
        if (player == null) return false;

        Vector3 eyePos = transform.position + Vector3.up * eyeHeight;
        Vector3 target = player.position + Vector3.up * 1.0f;
        Vector3 toTarget = target - eyePos;
        float targetDist = toTarget.magnitude;
        if (targetDist <= 0.45f) return true;

        int hitCount = Physics.RaycastNonAlloc(eyePos, toTarget / targetDist, _physicsBuffer, targetDist, ~0, QueryTriggerInteraction.Ignore);
        for (int h = 0; h < hitCount; h++)
        {
            Transform hitT = _physicsBuffer[h].transform;
            if (hitT == null) continue;
            if (hitT == transform || hitT.IsChildOf(transform)) continue;
            if (hitT == player || hitT.IsChildOf(player) || player.IsChildOf(hitT)) continue;
            if (hitT.name.StartsWith("Chalk_")) continue;
            return false;
        }
        return true;
    }

    private void HandleNoiseHeard(Vector3 noisePos, float radius)
    {
        if (ambushInProgress) return;
        if (currentState == AgathaState.Inactive ||
            currentState == AgathaState.JumpscareAttack ||
            currentState == AgathaState.KnockingAtDoor ||
            currentState == AgathaState.InfiltratingHouse ||
            currentState == AgathaState.SearchingHouse ||
            currentState == AgathaState.LeavingHouse)
        {
            return;
        }
        if (PlayerLockerController.IsInLocker || PlayerVentController.IsInVent) return;

        float dist = Vector3.Distance(transform.position, noisePos);
        if (dist > radius + hearingRadius) return;

        noisePos = ClampToPlayableBounds(noisePos, moveBoundaryInset);

        if (currentState == AgathaState.ChasingPlayer)
        {
            if (!hasVisualContact)
            {
                lastKnownPlayerPos = noisePos;
            }
            return;
        }

        bool playerInHouse = Level94HouseTeleporter.IsPlayerInsideAnyHouse();
        if (currentState == AgathaState.ApproachingShelter)
        {
            if (playerInHouse) return;
            targetShelterHouse = null;
            targetShelterDoor = null;
            currentState = AgathaState.StalkingNeighborhood;
        }

        if (currentState == AgathaState.InvestigatingDoor)
        {
            if (currentBehaviorRoutine != null)
            {
                StopCoroutine(currentBehaviorRoutine);
                currentBehaviorRoutine = null;
            }
            targetedDoor = null;
            currentState = AgathaState.StalkingNeighborhood;
        }

        lastKnownPlayerPos = noisePos;
        heardNoiseTarget = noisePos;
        noiseInvestigateTimer = 8.0f;
        currentFallbackTarget = noisePos;

        if (!playerInHouse && dist <= 14.0f)
        {
            Vector3 flatDir = noisePos - transform.position;
            flatDir.y = 0f;
            if (flatDir.sqrMagnitude > 0.01f)
            {
                transform.rotation = Quaternion.LookRotation(flatDir.normalized);
            }
            hasVisualContact = false;
            lostSightTimer = 0f;
            StartChase();
        }
    }

    // =========================================================================
    // Stalking & Random Door Creaking at Night
    // =========================================================================

    private void UpdateStalking()
    {
        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.stoppingDistance = 0.65f;
        }

        // 1. Shelter invasion check: if player is sheltered inside a house at night
        bool playerInShelter = Level94DayNightCycle.IsNightActive &&
                               Level94HouseTeleporter.Instance != null &&
                               Level94HouseTeleporter.Instance.isInsideHouse &&
                               Level94HouseTeleporter.Instance.currentHouse != null;

        if (shelterInvasionCooldown > 0f) shelterInvasionCooldown -= Time.deltaTime;

        if (playerInShelter && shelterInvasionCooldown <= 0f)
        {
            shelterInvasionCountdown -= Time.deltaTime;
            if (shelterInvasionCountdown <= 0f)
            {
                targetShelterHouse = Level94HouseTeleporter.Instance.currentHouse;
                targetShelterDoor = targetShelterHouse.GetComponentInChildren<BackroomsDoor>();
                if (targetShelterDoor != null)
                {
                    currentState = AgathaState.ApproachingShelter;
                    shelterInvasionCountdown = 50.0f;
                    return;
                }
            }
        }
        else if (!playerInShelter)
        {
            shelterInvasionCountdown = Mathf.Max(shelterInvasionCountdown, 12.0f);
        }

        // 2. Investigate recently heard footsteps/noises continuously instead of overwriting next frame
        if (noiseInvestigateTimer > 0f)
        {
            noiseInvestigateTimer -= Time.deltaTime;
            if (Vector3.Distance(transform.position, heardNoiseTarget) <= 2.0f)
            {
                noiseInvestigateTimer = 0f;
            }
            else
            {
                MoveTowards(heardNoiseTarget, GetEffectiveSpeed(investigateSpeed));
                return;
            }
        }

        // 3. Random door opening countdown (suppressed when player is close outdoors so Agatha hunts the player)
        bool canInvestigateRandomDoors = player == null || playerInShelter || Vector3.Distance(transform.position, player.position) > 18.0f;
        if (canInvestigateRandomDoors)
        {
            doorTimer -= Time.deltaTime;
            if (doorTimer <= 0f)
            {
                doorTimer = doorOpenInterval + Random.Range(-4f, 6f);
                BackroomsDoor doorToOpen = FindNearbyClosedDoor();
                if (doorToOpen != null)
                {
                    targetedDoor = doorToOpen;
                    currentState = AgathaState.InvestigatingDoor;
                    MoveTowards(doorToOpen.transform.position, GetEffectiveSpeed(investigateSpeed));
                    return;
                }
            }
        }

        // 4. Bracken Stealth Stalking: continuously creep behind the player's blind spot!
        if (player != null && !PlayerLockerController.IsInLocker && !PlayerVentController.IsInVent)
        {
            Vector3 stalkTarget = ComputeBrackenPursuitTarget();
            MoveTowards(stalkTarget, GetEffectiveSpeed(stalkSpeed));

            // Stealth Catch Check from behind (neck snap attack)
            Vector3 flatDiff = player.position - transform.position;
            float horizDistToPlayer = new Vector2(flatDiff.x, flatDiff.z).magnitude;
            float vertDiffToPlayer = Mathf.Abs(flatDiff.y);

            if (horizDistToPlayer <= catchDistance && vertDiffToPlayer <= 2.2f && HasUnobstructedLineToPlayer())
            {
                TriggerJumpscare();
            }
            return;
        }

        // 5. Fallback wander if player is hidden in locker or vent
        wanderRepathTimer -= Time.deltaTime;
        if (wanderRepathTimer <= 0f)
        {
            wanderRepathTimer = 5.0f;
            Vector3 randomPoint = PickSuburbanWanderPoint();
            MoveTowards(randomPoint, GetEffectiveSpeed(stalkSpeed));
        }
    }

    private void UpdateApproachingShelter()
    {
        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.stoppingDistance = 0.65f;
        }
        if (targetShelterHouse == null || targetShelterDoor == null)
        {
            currentState = AgathaState.StalkingNeighborhood;
            return;
        }

        bool playerStillInTargetHouse = Level94HouseTeleporter.Instance != null &&
                                        Level94HouseTeleporter.Instance.isInsideHouse &&
                                        Level94HouseTeleporter.Instance.currentHouse == targetShelterHouse;
        if (!playerStillInTargetHouse)
        {
            targetShelterHouse = null;
            targetShelterDoor = null;
            currentState = AgathaState.StalkingNeighborhood;
            return;
        }

        // Porch location right in front of the door
        Vector3 porchTarget = targetShelterHouse.TransformPoint(new Vector3(0.48f, 0.05f, 1.8f));
        porchTarget = SnapToTerrainSurface(porchTarget);

        float distToDoor = Vector3.Distance(transform.position, targetShelterDoor.transform.position);
        float distToPorch = Vector3.Distance(transform.position, porchTarget);

        if (distToDoor <= 2.2f || distToPorch <= 1.6f)
        {
            currentState = AgathaState.KnockingAtDoor;
            if (currentBehaviorRoutine != null) StopCoroutine(currentBehaviorRoutine);
            currentBehaviorRoutine = StartCoroutine(HouseKnockAndInvasionRoutine());
        }
        else
        {
            MoveTowards(porchTarget, GetEffectiveSpeed(investigateSpeed));
        }
    }

    private bool IsPlayerExposedInTargetHouse()
    {
        if (player == null || targetShelterHouse == null) return false;
        if (PlayerLockerController.IsInLocker || PlayerVentController.IsInVent) return false;
        if (Level94HouseTeleporter.Instance == null || !Level94HouseTeleporter.Instance.isInsideHouse) return false;
        if (Level94HouseTeleporter.Instance.currentHouse != targetShelterHouse) return false;
        return true;
    }

    private bool TryReactToExposedPlayerInHouse(float maxDetectDistance = 5.5f)
    {
        if (!IsPlayerExposedInTargetHouse()) return false;

        float distToPlayer = Vector3.Distance(transform.position, player.position);
        if (distToPlayer > maxDetectDistance || !IsInsideHouse()) return false;

        if (distToPlayer <= catchDistance)
        {
            currentBehaviorRoutine = null;
            targetShelterHouse = null;
            targetShelterDoor = null;
            TriggerJumpscare();
            return true;
        }

        Debug.Log("<color=#FF0000><b>[Agatha]</b></color> Spotted exposed player inside the house — initiating physical chase!");
        hasVisualContact = true;
        lostSightTimer = 0f;
        lastKnownPlayerPos = player.position;
        currentBehaviorRoutine = null;
        targetShelterHouse = null;
        targetShelterDoor = null;
        StartChase();
        return true;
    }

    private IEnumerator HouseKnockAndInvasionRoutine()
    {
        if (targetShelterDoor == null || targetShelterHouse == null)
        {
            currentState = AgathaState.StalkingNeighborhood;
            yield break;
        }

        if (agent != null && agent.isOnNavMesh) agent.isStopped = true;

        // 1. Face the door directly
        Vector3 doorPos = targetShelterDoor.transform.position;
        doorPos.y = transform.position.y;
        transform.rotation = Quaternion.LookRotation((doorPos - transform.position).normalized);

        // Ensure door is closed for the suspenseful knock
        if (targetShelterDoor.IsOpen)
        {
            targetShelterDoor.Close();
            yield return new WaitForSeconds(0.6f);
        }

        // 2. First Knock Round (3 clear wooden thumps)
        targetShelterDoor.Knock(heavy: false);
        PlayStalkerWhisper();
        SurvivalDialogueHUD.PostMessage(
            "SURVIVAL WARNING // DOOR KNOCKING",
            "Someone is pounding outside the front door... HIDE IN THE LOCKER NOW!",
            5.5f,
            isAlert: true
        );

        yield return new WaitForSeconds(2.8f);

        // 3. Second Knock Round (Heavy pounding)
        targetShelterDoor.Knock(heavy: true);
        yield return new WaitForSeconds(2.0f);

        // 4. Door Handle Rattles violently
        targetShelterDoor.StartRattle(1.5f);
        yield return new WaitForSeconds(1.6f);

        // 5. Door swings open slowly
        targetShelterDoor.Open(autoClose: false, stayOpenTime: 25.0f);
        yield return new WaitForSeconds(0.7f);

        // 6. Agatha Enters Walking deliberately
        currentState = AgathaState.InfiltratingHouse;
        if (agent != null && agent.isOnNavMesh)
        {
            agent.isStopped = false;
            agent.speed = stalkSpeed;
        }

        Vector3 roomCenter = targetShelterHouse.TransformPoint(new Vector3(0.0f, 0.05f, -2.4f));
        float enterTimer = 0f;

        while (enterTimer < 7.0f)
        {
            enterTimer += Time.deltaTime;
            MoveTowards(roomCenter, stalkSpeed);

            // Distance to center
            float distToCenter = Vector3.Distance(transform.position, roomCenter);

            // CHECK: Is exposed player physically inside this targeted house?
            if (TryReactToExposedPlayerInHouse(5.5f))
            {
                yield break;
            }

            if (distToCenter <= 0.6f) break;
            yield return null;
        }

        // 7. Agatha Searches the Room while Player Hides in Locker
        currentState = AgathaState.SearchingHouse;
        if (agent != null && agent.isOnNavMesh) agent.isStopped = true;

        PlayStalkerWhisper();

        // Agatha turns head and body slowly looking around the bedroom/living room
        Quaternion origRot = transform.rotation;
        Quaternion leftRot = origRot * Quaternion.Euler(0f, -45f, 0f);
        Quaternion rightRot = origRot * Quaternion.Euler(0f, 55f, 0f);

        // Turn left
        float rotTime = 0f;
        while (rotTime < 1.6f)
        {
            rotTime += Time.deltaTime;
            transform.rotation = Quaternion.Slerp(origRot, leftRot, rotTime / 1.6f);
            if (TryReactToExposedPlayerInHouse(5.5f))
            {
                yield break;
            }
            yield return null;
        }

        yield return new WaitForSeconds(0.6f);

        // Turn right (sweeping past locker)
        rotTime = 0f;
        while (rotTime < 2.0f)
        {
            rotTime += Time.deltaTime;
            transform.rotation = Quaternion.Slerp(leftRot, rightRot, rotTime / 2.0f);
            if (TryReactToExposedPlayerInHouse(5.5f))
            {
                yield break;
            }
            yield return null;
        }

        yield return new WaitForSeconds(1.0f);

        // 8. Player survived! Agatha gives up and leaves the house
        currentState = AgathaState.LeavingHouse;
        if (agent != null && agent.isOnNavMesh)
        {
            agent.isStopped = false;
            agent.speed = stalkSpeed;
        }

        Vector3 porchExit = targetShelterHouse.TransformPoint(new Vector3(0.48f, 0.05f, 3.2f));
        porchExit = SnapToTerrainSurface(porchExit);
        float exitTimer = 0f;

        while (exitTimer < 6.0f)
        {
            exitTimer += Time.deltaTime;
            MoveTowards(porchExit, stalkSpeed);

            // If player exits locker prematurely while Agatha is still nearby inside/at threshold
            if (TryReactToExposedPlayerInHouse(4.0f))
            {
                yield break;
            }

            if (Vector3.Distance(transform.position, porchExit) <= 1.2f) break;
            yield return null;
        }

        // Close front door behind her
        targetShelterDoor.Close();

        SurvivalDialogueHUD.PostMessage(
            "SAFE FOR NOW",
            "The entity couldn't find you and vanished into the fog. Stay quiet until dawn.",
            5.2f,
            isAlert: false
        );

        shelterInvasionCooldown = 55.0f; // Cooldown before another knock event can occur
        targetShelterHouse = null;
        targetShelterDoor = null;
        currentState = AgathaState.StalkingNeighborhood;
        currentBehaviorRoutine = null;
    }

    private void UpdateDoorInvestigation()
    {
        if (targetedDoor == null)
        {
            currentState = AgathaState.StalkingNeighborhood;
            return;
        }

        float distToDoor = Vector3.Distance(transform.position, targetedDoor.transform.position);

        if (distToDoor <= 2.2f)
        {
            if (!targetedDoor.IsOpen)
            {
                targetedDoor.Open(autoClose: true, stayOpenTime: 6.5f);
                Debug.Log($"<color=#FF5533><b>[Agatha]</b></color> Agatha reached house door '{targetedDoor.name}' and opened it at night.");
            }

            if (currentBehaviorRoutine == null)
            {
                currentBehaviorRoutine = StartCoroutine(PeepIntoHouseRoutine());
            }
        }
        else
        {
            MoveTowards(targetedDoor.transform.position, GetEffectiveSpeed(investigateSpeed));
        }
    }

    private IEnumerator PeepIntoHouseRoutine()
    {
        if (agent != null && agent.isOnNavMesh) agent.isStopped = true;
        yield return new WaitForSeconds(2.8f);

        if (agent != null && agent.isOnNavMesh) agent.isStopped = false;
        targetedDoor = null;
        currentState = AgathaState.StalkingNeighborhood;
        currentBehaviorRoutine = null;
    }

    private BackroomsDoor FindNearbyClosedDoor()
    {
        BackroomsDoor best = null;
        float bestDist = maxDoorSearchRadius;

        for (int i = 0; i < BackroomsDoor.AllDoors.Count; i++)
        {
            BackroomsDoor d = BackroomsDoor.AllDoors[i];
            if (d == null || d.IsOpen) continue;

            float dist = Vector3.Distance(transform.position, d.transform.position);
            if (dist < bestDist)
            {
                bestDist = dist;
                best = d;
            }
        }

        return best;
    }

    private Vector3 PickSuburbanWanderPoint()
    {
        InitializePlayableBounds();

        bool playerOutdoors = player != null &&
                              !PlayerLockerController.IsInLocker &&
                              !PlayerVentController.IsInVent &&
                              !Level94HouseTeleporter.IsPlayerInsideAnyHouse();

        if (playerOutdoors)
        {
            float distToPlayer = Vector3.Distance(transform.position, player.position);
            if (distToPlayer > 24.0f || Random.value < 0.75f)
            {
                Vector3 safePlayerPos = ClampToPlayableBounds(player.position, spawnBoundaryInset);
                Vector3 toPlayer = safePlayerPos - transform.position;
                toPlayer.y = 0f;
                Vector3 baseTarget = toPlayer.magnitude > 24.0f
                    ? transform.position + toPlayer.normalized * 24.0f
                    : safePlayerPos;

                for (int i = 0; i < 10; i++)
                {
                    float angle = Random.Range(0f, Mathf.PI * 2f);
                    float offsetDist = Random.Range(4.0f, 14.0f);
                    Vector3 candidate = baseTarget + new Vector3(Mathf.Cos(angle) * offsetDist, 0f, Mathf.Sin(angle) * offsetDist);
                    candidate = ClampToPlayableBounds(candidate, spawnBoundaryInset);

                    if (!TrySnapToOutdoorGround(candidate, out Vector3 groundPos)) continue;
                    if (IsPositionInsideAnyHouse(groundPos)) continue;

                    if (NavMesh.SamplePosition(groundPos, out NavMeshHit hit, 5.0f, NavMesh.AllAreas) &&
                        IsInsidePlayableBounds(hit.position, spawnBoundaryInset) &&
                        !IsPositionInsideAnyHouse(hit.position))
                    {
                        return hit.position + Vector3.up * groundOffset;
                    }

                    return groundPos;
                }
            }
        }

        for (int i = 0; i < 20; i++)
        {
            Vector2 offset2D = Random.insideUnitCircle * 24.0f;
            Vector3 candidate = transform.position + new Vector3(offset2D.x, 0f, offset2D.y);
            if (!IsInsidePlayableBounds(candidate, spawnBoundaryInset))
            {
                candidate = ClampToPlayableBounds(candidate, spawnBoundaryInset);
            }

            if (!TrySnapToOutdoorGround(candidate, out Vector3 grounded)) continue;
            if (IsPositionInsideAnyHouse(grounded)) continue;

            if (NavMesh.SamplePosition(grounded, out NavMeshHit hit, 6.0f, NavMesh.AllAreas) &&
                IsInsidePlayableBounds(hit.position, spawnBoundaryInset) &&
                !IsPositionInsideAnyHouse(hit.position))
            {
                return hit.position + Vector3.up * groundOffset;
            }

            return grounded;
        }

        return FindNearestValidInBoundsPosition(transform.position);
    }

    // =========================================================================
    // Chase, House Breaching, and Scary Window / Door Night Ambush
    // =========================================================================

    private bool CheckWindowAmbushTrigger()
    {
        if (ambushInProgress || currentState == AgathaState.JumpscareAttack) return false;
        if (currentState == AgathaState.InfiltratingHouse || currentState == AgathaState.SearchingHouse || currentState == AgathaState.LeavingHouse) return false;
        if (PlayerLockerController.IsInLocker || PlayerVentController.IsInVent) return false;
        if (Level94HouseTeleporter.Instance == null || !Level94HouseTeleporter.Instance.isInsideHouse) return false;

        Transform house = Level94HouseTeleporter.Instance.currentHouse;
        if (house == null || player == null) return false;

        // Front window mesh (Retopo_Object_5.001) spans local X in [-1.36, 1.36], Z ~ -0.03
        // Only detect player through the window when strictly inside near the front window at night.
        Vector3 localPlayer = house.InverseTransformPoint(player.position);
        bool nearFrontWindow = localPlayer.z > -1.35f && localPlayer.z < -0.18f &&
                               Mathf.Abs(localPlayer.x) > 0.42f && Mathf.Abs(localPlayer.x) < 1.65f;

        if (!nearFrontWindow) return false;

        Vector3 windowWorld = house.TransformPoint(new Vector3(Mathf.Clamp(localPlayer.x, -1.25f, 1.25f), 0.5f, 0.35f));
        float distAgathaToWindow = Vector3.Distance(transform.position, windowWorld);

        if (distAgathaToWindow <= 3.8f)
        {
            StartCoroutine(ScaryWindowOrDoorAmbushRoutine(house, isWindowAmbush: true, null));
            return true;
        }

        if (distAgathaToWindow <= 18.0f && currentState == AgathaState.StalkingNeighborhood)
        {
            BackroomsDoor shelterDoor = house.GetComponentInChildren<BackroomsDoor>();
            if (shelterDoor != null)
            {
                targetShelterHouse = house;
                targetShelterDoor = shelterDoor;
                currentState = AgathaState.ApproachingShelter;
            }
        }

        return false;
    }

    public void TriggerDoorAmbushAtNight(BackroomsDoor door)
    {
        if (ambushInProgress || currentState == AgathaState.JumpscareAttack) return;
        if (!Level94DayNightCycle.IsNightActive) return;
        if (!IsWaitingOutsideDoor(door)) return;

        Transform house = Level94HouseTeleporter.Instance != null ? Level94HouseTeleporter.Instance.currentHouse : (door != null ? door.transform.parent : null);
        if (house == null && door != null) house = door.transform;

        StartCoroutine(ScaryWindowOrDoorAmbushRoutine(house, isWindowAmbush: false, door));
    }

    private IEnumerator ScaryWindowOrDoorAmbushRoutine(Transform house, bool isWindowAmbush, BackroomsDoor door)
    {
        ambushInProgress = true;
        if (currentBehaviorRoutine != null)
        {
            StopCoroutine(currentBehaviorRoutine);
            currentBehaviorRoutine = null;
        }

        LocatePlayer();
        if (player == null)
        {
            ambushInProgress = false;
            yield break;
        }

        SetVisibility(true);
        currentState = AgathaState.ChasingPlayer;

        // Disable NavMeshAgent briefly so Agatha can manifest right outside the window / doorway and lunge through!
        if (agent != null && agent.enabled)
        {
            if (agent.isOnNavMesh) agent.isStopped = true;
            agent.enabled = false;
        }
        if (characterController != null) characterController.enabled = false;

        // Compute ambush manifestation spot directly outside the window or open doorway
        Vector3 localPlayer = house != null ? house.InverseTransformPoint(player.position) : Vector3.zero;
        Vector3 ambushStartWorld;
        if (house != null)
        {
            if (isWindowAmbush)
            {
                float winX = Mathf.Clamp(localPlayer.x, -1.25f, 1.25f);
                if (Mathf.Abs(winX) < 0.55f) winX = winX >= 0f ? 0.85f : -0.85f;
                ambushStartWorld = house.TransformPoint(new Vector3(winX, 0.04f, 0.45f));
            }
            else
            {
                ambushStartWorld = house.TransformPoint(new Vector3(0.07f, 0.04f, 0.75f));
            }
        }
        else
        {
            ambushStartWorld = player.position + player.forward * 1.65f;
        }

        transform.position = ambushStartWorld;
        Vector3 lookTarget = new Vector3(player.position.x, transform.position.y, player.position.z);
        if ((lookTarget - transform.position).sqrMagnitude > 0.01f)
        {
            transform.rotation = Quaternion.LookRotation((lookTarget - transform.position).normalized);
        }

        // Violent horror shock: camera shake, VHS glitch burst, and loud jumpscare scream!
        VillainSightShake.TriggerJumpscareShake(4.8f, 1.1f);
        CameraVHSGlitch.TriggerKillBurst();
        if (killScreamAudio != null && audioSource != null)
        {
            audioSource.PlayOneShot(killScreamAudio, audioVolume * GameSettings.MasterVolume);
        }

        if (door != null && !door.IsOpen)
        {
            door.Open(autoClose: false, stayOpenTime: 10f);
        }

        // Fast terrifying lunge straight at the player (0.28s)
        float lungeDuration = 0.28f;
        float elapsed = 0f;
        Vector3 startPos = transform.position;

        while (elapsed < lungeDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / lungeDuration);
            Vector3 targetPos = player.position - (player.position - startPos).normalized * 0.75f;
            targetPos.y = player.position.y;
            transform.position = Vector3.Lerp(startPos, targetPos, t);

            Vector3 look = new Vector3(player.position.x, transform.position.y, player.position.z);
            if ((look - transform.position).sqrMagnitude > 0.01f)
            {
                transform.rotation = Quaternion.LookRotation((look - transform.position).normalized);
            }

            if (Vector3.Distance(transform.position, player.position) <= 2.2f)
            {
                break;
            }
            yield return null;
        }

        ambushInProgress = false;
        TriggerJumpscare();
    }

    private Vector3 ComputeBrackenPursuitTarget()
    {
        if (player == null) return lastKnownPlayerPos;

        if (cachedPlayerCam == null)
        {
            cachedPlayerCam = Camera.main;
            if (cachedPlayerCam == null) cachedPlayerCam = player.GetComponentInChildren<Camera>();
        }

        Vector3 playerLookFwd = cachedPlayerCam != null ? cachedPlayerCam.transform.forward : player.forward;
        playerLookFwd.y = 0f;
        if (playerLookFwd.sqrMagnitude < 0.001f) playerLookFwd = player.forward;
        playerLookFwd.y = 0f;
        playerLookFwd.Normalize();
        Vector3 playerRight = Vector3.Cross(Vector3.up, playerLookFwd).normalized;

        Transform playerHouse = (Level94HouseTeleporter.Instance != null && Level94HouseTeleporter.Instance.isInsideHouse)
            ? Level94HouseTeleporter.Instance.currentHouse
            : FindHouseContainingPoint(player.position);
        Transform agathaHouse = FindHouseContainingPoint(transform.position);

        // Case 1: Player is inside a house while Agatha is outside or in a different house -> route through door
        if (playerHouse != null && agathaHouse != playerHouse)
        {
            if (agathaHouse != null)
            {
                BackroomsDoor agathaDoor = agathaHouse.GetComponentInChildren<BackroomsDoor>();
                if (agathaDoor != null && !agathaDoor.IsOpen && Vector3.Distance(transform.position, agathaDoor.transform.position) < 4.5f)
                {
                    agathaDoor.Open(autoClose: true, stayOpenTime: 8.0f);
                }
                return agathaHouse.TransformPoint(new Vector3(0.07f, 0.08f, 2.2f));
            }

            BackroomsDoor targetDoor = playerHouse.GetComponentInChildren<BackroomsDoor>();
            if (targetDoor != null && !targetDoor.IsOpen && Vector3.Distance(transform.position, targetDoor.transform.position) < 4.5f)
            {
                targetDoor.Open(autoClose: true, stayOpenTime: 8.0f);
            }

            Vector3 porchWorld = playerHouse.TransformPoint(new Vector3(0.07f, 0.08f, 1.55f));
            Vector3 insideEntry = playerHouse.TransformPoint(new Vector3(0.07f, 0.08f, -1.15f));
            Vector3 localAgatha = playerHouse.InverseTransformPoint(transform.position);
            bool alignedOnPorch = Mathf.Abs(localAgatha.x) <= 1.3f && localAgatha.z >= -0.25f && localAgatha.z <= 2.2f;

            return (alignedOnPorch || Vector3.Distance(transform.position, porchWorld) <= 1.8f)
                ? insideEntry
                : porchWorld;
        }

        // Case 2: Agatha is inside a house while the player is outside -> exit cleanly out the front door
        if (agathaHouse != null && playerHouse == null)
        {
            BackroomsDoor exitDoor = agathaHouse.GetComponentInChildren<BackroomsDoor>();
            if (exitDoor != null && !exitDoor.IsOpen && Vector3.Distance(transform.position, exitDoor.transform.position) < 4.5f)
            {
                exitDoor.Open(autoClose: true, stayOpenTime: 8.0f);
            }
            return agathaHouse.TransformPoint(new Vector3(0.07f, 0.08f, 2.2f));
        }

        Vector3 flatFromPlayer = transform.position - player.position;
        flatFromPlayer.y = 0f;
        float horizDist = flatFromPlayer.magnitude;
        float sideSign = Vector3.Dot(playerRight, flatFromPlayer) >= 0f ? 1f : -1f;

        // Case 3: Freshly noticed in front and not yet enraged -> Bracken recoil / shadow flank
        if (brackenRetreatTimer > 0f && stareAngerTimer < brackenStareEnrageTime && playerHouse == null)
        {
            Vector3 retreatTarget = player.position + sideSign * playerRight * 7.5f - playerLookFwd * 6.0f;
            retreatTarget = ClampToPlayableBounds(retreatTarget, moveBoundaryInset);
            if (TrySnapToOutdoorGround(retreatTarget, out Vector3 snappedRetreat) && !IsPositionInsideAnyHouse(snappedRetreat))
            {
                if (NavMesh.SamplePosition(snappedRetreat, out NavMeshHit navRetreat, 4.5f, NavMesh.AllAreas) &&
                    IsInsidePlayableBounds(navRetreat.position, moveBoundaryInset))
                {
                    return navRetreat.position + Vector3.up * groundOffset;
                }
                return snappedRetreat;
            }
            return retreatTarget;
        }

        // Case 4: Same space -> commit to behind the player's back, or circle behind their blind spot
        float dot = horizDist > 0.05f ? Vector3.Dot(playerLookFwd, flatFromPlayer / horizDist) : -1f;
        if (stareAngerTimer >= brackenStareEnrageTime || dot <= -0.25f || horizDist <= 2.4f)
        {
            Vector3 neckTarget = player.position - playerLookFwd * 0.45f;
            return playerHouse == null ? ClampToPlayableBounds(neckTarget, moveBoundaryInset) : neckTarget;
        }

        float flankRadius = playerHouse != null ? 2.2f : Mathf.Clamp(horizDist * 0.65f, 4.5f, 8.5f);
        Vector3 flankPos = player.position + sideSign * playerRight * flankRadius - playerLookFwd * (flankRadius * 0.85f);

        if (playerHouse != null)
        {
            Vector3 localFlank = playerHouse.InverseTransformPoint(flankPos);
            localFlank.x = Mathf.Clamp(localFlank.x, -2.0f, 2.0f);
            localFlank.z = Mathf.Clamp(localFlank.z, -4.4f, -0.5f);
            return playerHouse.TransformPoint(localFlank);
        }

        flankPos = ClampToPlayableBounds(flankPos, moveBoundaryInset);
        if (TrySnapToOutdoorGround(flankPos, out Vector3 snappedFlank) && !IsPositionInsideAnyHouse(snappedFlank))
        {
            if (NavMesh.SamplePosition(snappedFlank, out NavMeshHit navFlank, 4.5f, NavMesh.AllAreas) &&
                IsInsidePlayableBounds(navFlank.position, moveBoundaryInset))
            {
                return navFlank.position + Vector3.up * groundOffset;
            }
            return snappedFlank;
        }

        return flankPos;
    }

    public void OnPlayerHidInLocker()
    {
        if (currentState == AgathaState.Inactive ||
            currentState == AgathaState.JumpscareAttack ||
            currentState == AgathaState.SearchingHouse ||
            currentState == AgathaState.LeavingHouse)
        {
            return;
        }

        hasVisualContact = false;
        lostSightTimer = 0f;
        noticedSfxTimer = 0f;
        brackenRetreatTimer = 0f;
        stareAngerTimer = 0f;
        lockerEscapeTimer = lockerEscapeCooldown;

        if (currentBehaviorRoutine != null)
        {
            StopCoroutine(currentBehaviorRoutine);
            currentBehaviorRoutine = null;
        }

        Transform house = (Level94HouseTeleporter.Instance != null && Level94HouseTeleporter.Instance.isInsideHouse)
            ? Level94HouseTeleporter.Instance.currentHouse
            : (player != null ? FindHouseContainingPoint(player.position) : null);

        if (house != null && Vector3.Distance(transform.position, house.position) <= 14.0f)
        {
            currentBehaviorRoutine = StartCoroutine(SearchRoomAfterLockerHideRoutine(house));
        }
        else
        {
            targetShelterHouse = null;
            targetShelterDoor = null;
            currentState = AgathaState.StalkingNeighborhood;
            if (agent != null && agent.enabled && agent.isOnNavMesh)
            {
                agent.stoppingDistance = 0.65f;
            }
            Vector3 awayPoint = PickSuburbanWanderPoint();
            MoveTowards(awayPoint, GetEffectiveSpeed(stalkSpeed));
        }
    }

    private IEnumerator SearchRoomAfterLockerHideRoutine(Transform house)
    {
        targetShelterHouse = house;
        targetShelterDoor = house.GetComponentInChildren<BackroomsDoor>();

        currentState = AgathaState.InfiltratingHouse;
        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.isStopped = false;
            agent.stoppingDistance = 0.45f;
            agent.speed = stalkSpeed;
        }

        if (targetShelterDoor != null && !targetShelterDoor.IsOpen)
        {
            targetShelterDoor.Open(autoClose: false, stayOpenTime: 20.0f);
        }

        Vector3 roomCenter = house.TransformPoint(new Vector3(0.0f, 0.05f, -2.4f));
        float enterTimer = 0f;
        while (enterTimer < 7.0f)
        {
            enterTimer += Time.deltaTime;
            if (targetShelterDoor != null && !targetShelterDoor.IsOpen && Vector3.Distance(transform.position, targetShelterDoor.transform.position) < 4.5f)
            {
                targetShelterDoor.Open(autoClose: false, stayOpenTime: 20.0f);
            }
            MoveTowards(roomCenter, stalkSpeed);

            if (TryReactToExposedPlayerInHouse(5.5f))
            {
                yield break;
            }

            if (Vector3.Distance(transform.position, roomCenter) <= 0.6f) break;
            yield return null;
        }

        currentState = AgathaState.SearchingHouse;
        if (agent != null && agent.isOnNavMesh) agent.isStopped = true;
        PlayStalkerWhisper();

        Quaternion origRot = transform.rotation;
        Quaternion leftRot = origRot * Quaternion.Euler(0f, -45f, 0f);
        Quaternion rightRot = origRot * Quaternion.Euler(0f, 55f, 0f);

        float rotTime = 0f;
        while (rotTime < 1.4f)
        {
            rotTime += Time.deltaTime;
            transform.rotation = Quaternion.Slerp(origRot, leftRot, rotTime / 1.4f);
            if (TryReactToExposedPlayerInHouse(5.5f)) yield break;
            yield return null;
        }

        yield return new WaitForSeconds(0.4f);

        rotTime = 0f;
        while (rotTime < 1.7f)
        {
            rotTime += Time.deltaTime;
            transform.rotation = Quaternion.Slerp(leftRot, rightRot, rotTime / 1.7f);
            if (TryReactToExposedPlayerInHouse(5.5f)) yield break;
            yield return null;
        }

        yield return new WaitForSeconds(0.6f);

        currentState = AgathaState.LeavingHouse;
        if (agent != null && agent.isOnNavMesh)
        {
            agent.isStopped = false;
            agent.speed = stalkSpeed;
        }

        Vector3 porchExit = house.TransformPoint(new Vector3(0.48f, 0.05f, 3.2f));
        porchExit = SnapToTerrainSurface(porchExit);
        float exitTimer = 0f;
        while (exitTimer < 6.0f)
        {
            exitTimer += Time.deltaTime;
            MoveTowards(porchExit, stalkSpeed);

            if (TryReactToExposedPlayerInHouse(4.0f)) yield break;
            if (Vector3.Distance(transform.position, porchExit) <= 1.2f) break;
            yield return null;
        }

        if (targetShelterDoor != null)
        {
            targetShelterDoor.Close();
        }

        SurvivalDialogueHUD.PostMessage(
            "SAFE FOR NOW",
            "The entity couldn't find you and vanished into the fog. Stay quiet until dawn.",
            5.2f,
            isAlert: false
        );

        lockerEscapeTimer = lockerEscapeCooldown;
        shelterInvasionCooldown = 45.0f;
        targetShelterHouse = null;
        targetShelterDoor = null;
        currentState = AgathaState.StalkingNeighborhood;
        currentBehaviorRoutine = null;
    }

    private void StartChase()
    {
        if (currentBehaviorRoutine != null)
        {
            StopCoroutine(currentBehaviorRoutine);
            currentBehaviorRoutine = null;
        }

        currentState = AgathaState.ChasingPlayer;

        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.stoppingDistance = 0.25f;
        }

        Vector3 chaseTarget = ComputeBrackenPursuitTarget();
        MoveTowards(chaseTarget, GetEffectiveSpeed(investigateSpeed));
    }

    private void UpdateChase()
    {
        if (PlayerLockerController.IsInLocker)
        {
            OnPlayerHidInLocker();
            return;
        }

        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.stoppingDistance = 0.25f;
        }

        // Automatically open any closed door in Agatha's path so doors never block house entry
        BackroomsDoor blockingDoor = FindNearbyClosedDoor();
        if (blockingDoor != null && Vector3.Distance(transform.position, blockingDoor.transform.position) < 4.5f)
        {
            blockingDoor.Open(autoClose: true, stayOpenTime: 8.0f);
        }

        lastKnownPlayerPos = player.position;

        Vector3 flatDiff = player.position - transform.position;
        float horizDistToPlayer = new Vector2(flatDiff.x, flatDiff.z).magnitude;

        // In enraged charge: full aggressive sprint at player!
        float targetSpeed = GetEffectiveSpeed(chaseSpeed * 1.35f);
        Vector3 targetPos = ComputeBrackenPursuitTarget();
        MoveTowards(targetPos, targetSpeed);

        // Catch Distance Check (XZ distance + height tolerance + unobstructed line of sight)
        float vertDiffToPlayer = Mathf.Abs(flatDiff.y);
        if (horizDistToPlayer <= catchDistance && vertDiffToPlayer <= 2.2f &&
            !PlayerLockerController.IsInLocker && !PlayerVentController.IsInVent &&
            HasUnobstructedLineToPlayer())
        {
            TriggerJumpscare();
            return;
        }

        // Drop chase if lost sight for too long and player is far away
        if (!hasVisualContact && horizDistToPlayer > 30.0f)
        {
            lostSightTimer += Time.deltaTime;
            if (lostSightTimer > 8.0f)
            {
                currentState = AgathaState.StalkingNeighborhood;
                stareAngerTimer = 0f;
                if (chaseAudioSource != null && chaseAudioSource.isPlaying)
                {
                    chaseAudioSource.Stop();
                }
            }
        }
    }

    private void UpdateBreach()
    {
        if (PlayerLockerController.IsInLocker)
        {
            OnPlayerHidInLocker();
            return;
        }

        if (targetedDoor != null)
        {
            targetedDoor.Open(autoClose: true, stayOpenTime: 8.0f);
            Debug.Log("<color=#FF0000><b>[Agatha]</b></color> Agatha burst open the house door to chase the player inside!");
        }

        currentState = AgathaState.ChasingPlayer;
        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.stoppingDistance = 0.25f;
        }
        MoveTowards(ComputeBrackenPursuitTarget(), GetEffectiveSpeed(chaseSpeed));
    }

    // =========================================================================
    // Robust Hybrid Movement (NavMesh + Bounded Terrain Fallback)
    // =========================================================================

    private void MoveTowards(Vector3 targetPos, float speed)
    {
        targetPos = ClampToPlayableBounds(targetPos, moveBoundaryInset);
        float distToTarget = Vector3.Distance(transform.position, targetPos);

        if (agent != null && agent.enabled)
        {
            if (!agent.isOnNavMesh)
            {
                if (NavMesh.SamplePosition(transform.position, out NavMeshHit selfHit, 5.0f, NavMesh.AllAreas))
                {
                    agent.Warp(selfHit.position);
                }
            }

            if (agent.isOnNavMesh)
            {
                agent.speed = speed;
                if (agent.isStopped) agent.isStopped = false;

                if (float.IsNaN(lastNavDestination.x) || (targetPos - lastNavDestination).sqrMagnitude > 0.25f || (!agent.hasPath && !agent.pathPending))
                {
                    Vector3 navTarget = targetPos;
                    if (NavMesh.SamplePosition(targetPos, out NavMeshHit targetHit, 4.0f, NavMesh.AllAreas))
                    {
                        navTarget = targetHit.position;
                    }
                    agent.SetDestination(navTarget);
                    lastNavDestination = navTarget;
                }

                bool stalledThisFrame = !agent.pathPending &&
                                        agent.velocity.sqrMagnitude < 0.04f &&
                                        distToTarget > agent.stoppingDistance + 0.35f;
                if (stalledThisFrame)
                {
                    navStallTimer += Time.deltaTime;
                }
                else
                {
                    navStallTimer = 0f;
                }

                bool isPartialEnd = !agent.pathPending &&
                                    agent.pathStatus == NavMeshPathStatus.PathPartial &&
                                    agent.remainingDistance < 0.45f &&
                                    distToTarget > 0.8f;
                bool isCloseCharge = currentState == AgathaState.ChasingPlayer && distToTarget < 4.0f && hasVisualContact;

                if (navStallTimer > 0.45f || isPartialEnd || isCloseCharge)
                {
                    TryManualStepTowards(targetPos, speed, syncNavAgent: true);
                }
                return;
            }
        }

        // Fallback when agent is not active or off NavMesh
        navReattachTimer -= Time.deltaTime;
        if (navReattachTimer <= 0f)
        {
            navReattachTimer = 0.75f;
            if (agent != null)
            {
                if (!agent.enabled) agent.enabled = true;
                if (NavMesh.SamplePosition(transform.position, out NavMeshHit navHit, 5.0f, NavMesh.AllAreas) &&
                    IsInsidePlayableBounds(navHit.position, moveBoundaryInset))
                {
                    agent.Warp(navHit.position);
                    lastNavDestination = new Vector3(float.NaN, float.NaN, float.NaN);
                    return;
                }
            }
        }

        TryManualStepTowards(targetPos, speed, syncNavAgent: false);
        KeepGrounded();
    }

    private void TryManualStepTowards(Vector3 targetPos, float speed, bool syncNavAgent)
    {
        Vector3 flatDir = targetPos - transform.position;
        flatDir.y = 0f;
        if (flatDir.sqrMagnitude <= 0.01f) return;

        Quaternion targetRot = Quaternion.LookRotation(flatDir.normalized);
        transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Time.deltaTime * (syncNavAgent ? 10f : 8f));

        Vector3 moveDelta = transform.forward * speed * Time.deltaTime;
        Vector3 nextPos = transform.position + moveDelta;

        if (!IsInsidePlayableBounds(nextPos, moveBoundaryInset))
        {
            Vector3 clampedNext = ClampToPlayableBounds(nextPos, moveBoundaryInset);
            moveDelta = clampedNext - transform.position;
            moveDelta.y = 0f;
            if (moveDelta.sqrMagnitude <= 0.000001f) return;
        }

        float stepDist = moveDelta.magnitude;
        if (stepDist <= 0.0001f) return;

        Vector3 p1 = transform.position + Vector3.up * 0.45f;
        Vector3 p2 = transform.position + Vector3.up * 1.45f;
        int hitCount = Physics.CapsuleCastNonAlloc(p1, p2, 0.32f, moveDelta / stepDist, _physicsBuffer, stepDist + 0.08f, ~0, QueryTriggerInteraction.Ignore);
        bool blocked = false;
        for (int i = 0; i < hitCount; i++)
        {
            Transform ht = _physicsBuffer[i].transform;
            if (ht == null) continue;
            if (ht == transform || ht.IsChildOf(transform)) continue;
            if (player != null && (ht == player || ht.IsChildOf(player))) continue;
            if (_physicsBuffer[i].normal.y > 0.65f) continue;
            if (ht.GetComponentInParent<BackroomsDoor>() != null ||
                ht.name.IndexOf("Door", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                ht.name.IndexOf("Porch_Step", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                ht.name.IndexOf("Porch_LowerStep", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                ht.name.IndexOf("Welcome_Mat", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                continue;
            }

            blocked = true;
            break;
        }

        if (!blocked)
        {
            transform.position += moveDelta;
            if (syncNavAgent && agent != null && agent.isOnNavMesh)
            {
                agent.nextPosition = transform.position;
            }
        }
    }

    private IEnumerator FlashlightFlickerRoutine()
    {
        if (playerFlashlight == null) yield break;
        bool initialOn = playerFlashlight.IsOn;

        for (int i = 0; i < 4; i++)
        {
            if (playerFlashlight == null) yield break;
            playerFlashlight.SetState(false, playAudio: false);
            yield return new WaitForSeconds(Random.Range(0.04f, 0.12f));
            if (playerFlashlight == null) yield break;
            playerFlashlight.SetState(initialOn, playAudio: false);
            yield return new WaitForSeconds(Random.Range(0.06f, 0.18f));
        }

        if (playerFlashlight != null)
            playerFlashlight.SetState(initialOn, playAudio: false);

        flashlightFlickerRoutine = null;
    }

    /// <summary>
    /// Resets Agatha cleanly after a player rewarded-ad revive.
    /// </summary>
    public void ResetAfterRevive(float calmDuration = 6f)
    {
        if (currentBehaviorRoutine != null)
        {
            StopCoroutine(currentBehaviorRoutine);
            currentBehaviorRoutine = null;
        }
        if (flashlightFlickerRoutine != null)
        {
            StopCoroutine(flashlightFlickerRoutine);
            flashlightFlickerRoutine = null;
        }

        ambushInProgress = false;
        hasVisualContact = false;
        stareAngerTimer = 0f;
        brackenRetreatTimer = 0f;
        noticedSfxTimer = 0f;
        reviveCalmTimer = calmDuration;

        if (chaseAudioSource != null && chaseAudioSource.isPlaying)
        {
            chaseAudioSource.Stop();
        }

        currentState = Level94DayNightCycle.IsNightActive ? AgathaState.StalkingNeighborhood : AgathaState.Inactive;

        if (agent != null)
        {
            agent.enabled = true;
            if (player != null)
            {
                Vector3 awayDir = transform.position - player.position;
                awayDir.y = 0f;
                if (awayDir.sqrMagnitude < 0.01f) awayDir = Vector3.forward;
                Vector3 target = player.position + awayDir.normalized * 26f;
                if (NavMesh.SamplePosition(target, out NavMeshHit hit, 14f, NavMesh.AllAreas))
                {
                    agent.Warp(hit.position);
                }
            }
            if (agent.isOnNavMesh)
            {
                agent.isStopped = false;
                agent.ResetPath();
            }
        }

        ResetAnimatorToIdle();
    }

    // =========================================================================
    // Jumpscare Attack & Defeat
    // =========================================================================

    private void TriggerJumpscare()
    {
        if (currentState == AgathaState.JumpscareAttack) return;
        currentState = AgathaState.JumpscareAttack;
        SetManifestedVisible(true);
        noticedSfxTimer = 0f;

        if (agent != null && agent.isOnNavMesh) agent.isStopped = true;

        if (animator != null)
        {
            animator.speed = 1.0f;
            animator.SetTrigger(JumpscareHash);
        }

        if (chaseAudioSource != null && chaseAudioSource.isPlaying)
        {
            chaseAudioSource.Stop();
        }

        transform.LookAt(new Vector3(player.position.x, transform.position.y, player.position.z));

        if (killScreamAudio != null && audioSource != null)
        {
            audioSource.PlayOneShot(killScreamAudio, audioVolume * GameSettings.MasterVolume);
        }

        GameOverController.TriggerDefeat(transform);
    }

    private void ResetAnimatorToIdle()
    {
        previousFramePosition = transform.position;
        smoothedAnimSpeed = 0f;
        wasSprintingAnim = false;

        if (animator == null) return;
        animator.ResetTrigger(JumpscareHash);
        animator.SetBool(IsChasingHash, false);
        animator.SetFloat(SpeedHash, 0f);
        animator.speed = 1.0f;
        if (animator.isActiveAndEnabled && animator.runtimeAnimatorController != null)
        {
            animator.Play("Idle", 0, 0f);
        }
    }

    private void UpdateAnimation()
    {
        if (animator == null) return;

        float dt = Mathf.Max(0.0001f, Time.deltaTime);
        Vector3 flatDisplacement = transform.position - previousFramePosition;
        flatDisplacement.y = 0f;
        float maxPlausibleSpeed = Mathf.Max(6.0f, GetEffectiveSpeed(chaseSpeed) * 1.35f);
        float transformVelocity = Mathf.Min(flatDisplacement.magnitude / dt, maxPlausibleSpeed);
        previousFramePosition = transform.position;

        float actualSpeed = 0f;
        if (currentState == AgathaState.KnockingAtDoor ||
            currentState == AgathaState.SearchingHouse ||
            currentState == AgathaState.Inactive ||
            currentState == AgathaState.JumpscareAttack)
        {
            actualSpeed = 0f;
        }
        else if (ambushInProgress)
        {
            actualSpeed = GetEffectiveSpeed(chaseSpeed);
        }
        else if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            actualSpeed = agent.isStopped ? 0f : Mathf.Max(transformVelocity, agent.velocity.magnitude);
        }
        else
        {
            actualSpeed = transformVelocity;
        }

        smoothedAnimSpeed = Mathf.MoveTowards(smoothedAnimSpeed, actualSpeed, dt * 10f);

        bool inUrgentState = currentState == AgathaState.ChasingPlayer ||
                             currentState == AgathaState.BreachingHouse ||
                             currentState == AgathaState.EvadingPlayer;

        // Hysteresis + movement requirement so Agatha never runs in place when stopped
        // and never flickers between Run / Jog / Walk while rounding corners.
        bool isSprinting;
        if (ambushInProgress)
        {
            isSprinting = true;
        }
        else if (!inUrgentState || smoothedAnimSpeed < 0.30f)
        {
            isSprinting = false;
        }
        else if (wasSprintingAnim)
        {
            isSprinting = smoothedAnimSpeed >= 2.2f || currentState == AgathaState.ChasingPlayer || currentState == AgathaState.BreachingHouse;
        }
        else
        {
            isSprinting = smoothedAnimSpeed >= 2.8f ||
                          ((currentState == AgathaState.ChasingPlayer || currentState == AgathaState.BreachingHouse) && smoothedAnimSpeed >= 0.55f);
        }
        wasSprintingAnim = isSprinting;

        animator.SetFloat(SpeedHash, smoothedAnimSpeed);
        animator.SetBool(IsChasingHash, isSprinting);

        float scaleNorm = Mathf.Max(1.0f, transform.lossyScale.y);

        if (currentState == AgathaState.JumpscareAttack ||
            currentState == AgathaState.KnockingAtDoor ||
            currentState == AgathaState.SearchingHouse ||
            currentState == AgathaState.Inactive)
        {
            animator.speed = 1.0f;
        }
        else if (isSprinting)
        {
            animator.speed = Mathf.Clamp(smoothedAnimSpeed / (4.1f * scaleNorm), 0.85f, 1.25f);
        }
        else if (smoothedAnimSpeed > 2.0f)
        {
            animator.speed = Mathf.Clamp(smoothedAnimSpeed / (2.75f * scaleNorm), 0.82f, 1.20f);
        }
        else if (smoothedAnimSpeed > 0.15f)
        {
            animator.speed = Mathf.Clamp(smoothedAnimSpeed / (1.50f * scaleNorm), 0.80f, 1.18f);
        }
        else
        {
            animator.speed = 1.0f;
        }
    }

    private void LateUpdate()
    {
        if (!isManifestedVisible || headBone == null || ambushInProgress) return;
        if (currentState == AgathaState.Inactive || currentState == AgathaState.JumpscareAttack) return;

        float t = Time.time + twitchSeed;
        float twitchPulse = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(t * 7.3f) * Mathf.Cos(t * 11.7f)), 8f);
        float intensity = (wasNoticedPreviousFrame || stareAngerTimer > 0.2f) ? 1.5f : 0.8f;

        float tiltRoll = 9.5f + Mathf.Sin(t * 2.1f) * 3.0f + twitchPulse * 14.0f * intensity;
        float twitchYaw = Mathf.Sin(t * 1.4f) * 4.5f + twitchPulse * 16.0f * intensity;
        headBone.localRotation *= Quaternion.Euler(0f, twitchYaw, tiltRoll);
    }

    private void UpdateChaseAudio()
    {
        if (chaseAudioSource == null) return;

        bool isChasing = currentState == AgathaState.ChasingPlayer;
        bool playNoticeSfx = (noticedSfxTimer > 0f || isChasing) &&
                             currentState != AgathaState.Inactive &&
                             currentState != AgathaState.JumpscareAttack;

        if (playNoticeSfx)
        {
            if (!chaseAudioSource.isPlaying)
            {
                chaseAudioSource.volume = 0f;
                chaseAudioSource.Play();
            }

            float targetVol = ((isChasing || noticedSfxTimer > 0.6f) ? 0.90f : 0f) * audioVolume * GameSettings.MasterVolume;
            chaseAudioSource.volume = Mathf.MoveTowards(chaseAudioSource.volume, targetVol, Time.deltaTime * 5.0f);
        }
        else if (chaseAudioSource.isPlaying)
        {
            chaseAudioSource.volume = Mathf.MoveTowards(chaseAudioSource.volume, 0f, Time.deltaTime * 2.5f);
            if (chaseAudioSource.volume <= 0.01f)
            {
                chaseAudioSource.Stop();
            }
        }
    }
}
