using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using StarterAssets;

/// <summary>
/// Central director orchestrating the complete Level 94 gameplay:
/// 1. Day (1 min) / Night (2 min) cycle with dense nocturnal fog and rare blink night trigger.
/// 2. Player torchlight (Flashlight like Level 0) auto-equipped and activated at night.
/// 3. Interactive house doors with open/close logic for player and stalkers.
/// 4. Objective: Find the right house that holds the non-glowing Level 0 exit door.
/// 5. Undetectable 30-second house stay teleportation to other houses.
/// 6. Agatha scary stalker entity roaming at night, breaching houses, and opening doors.
/// </summary>
[DisallowMultipleComponent]
public class Level94GameplayDirector : MonoBehaviour
{
    public static Level94GameplayDirector Instance { get; private set; }

    [Header("Exit House & Objective")]
    [Tooltip("The designated house that conceals the escape threshold.")]
    public Transform exitHouse;
    [Tooltip("World position of the non-glowing exit portal inside the exit house.")]
    public GameObject spawnedExitPortal;

    [Header("Agatha Night Stalker")]
    public GameObject agathaInstance;
    public GameObject agathaPrefab;

    private readonly List<Light> _interiorWarmLights = new List<Light>();
    private readonly List<Light> _interiorLampLights = new List<Light>();
    private Transform _cachedPlayerTr;
    private float _nextLightCullTime;

    private void Awake()
    {
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Start()
    {
        InitializeLevel94Gameplay();
        StartCoroutine(PlayLevel94IntroRoutine());
    }

    [ContextMenu("Initialize / Refresh Level 94 Gameplay")]
    public void InitializeLevel94Gameplay()
    {
        EnsureWorldAndFloorColliders();
        SetupPlayerSystems();
        SetupHouseDoorsAndInteriorZones();
        VerifyPlayerSpawnGrounded();
        SetupExitHouseAndPortal();
        SetupTeleporter();
        SetupAgathaStalker();
        SetupDayNightAndFog();
        CacheInteriorLights();
        UpdateInteriorLightCulling(force: true);
    }

    private void Update()
    {
        if (Time.time >= _nextLightCullTime)
        {
            _nextLightCullTime = Time.time + 0.25f;
            UpdateInteriorLightCulling(force: false);
        }
    }

    /// <summary>
    /// Guarantees solid non-trigger terrain/floor colliders and an under-world safety slab
    /// so mobile frame drops cannot leave or tunnel through the suburban ground mesh.
    /// </summary>
    private void EnsureWorldAndFloorColliders()
    {
        GameObject levelRoot = GameObject.Find("LEVEL 94");
        if (levelRoot != null)
        {
            foreach (MeshCollider mc in levelRoot.GetComponentsInChildren<MeshCollider>(true))
            {
                if (mc == null) continue;
                string lower = mc.name.ToLowerInvariant();
                if (lower.Contains("door") || lower.Contains("latch") || lower.Contains("handle")) continue;
                mc.enabled = true;
                mc.isTrigger = false;
            }
        }

        // Strip shadow casters and stray colliders from distant horizon scenery if present
        GameObject horizonRoot = GameObject.Find("LEVEL 94 Horizon Landscape");
        if (horizonRoot != null)
        {
            foreach (MeshRenderer mr in horizonRoot.GetComponentsInChildren<MeshRenderer>(true))
            {
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            foreach (Collider col in horizonRoot.GetComponentsInChildren<Collider>(true))
            {
                if (col.gameObject.name == "Horizon_Rolling_Hills") continue;
                col.enabled = false;
            }
        }

        // Under-world safety floor slab prevents infinite falling if a collider seam ever opens
        if (GameObject.Find("Level94_SafetyFloor") == null)
        {
            GameObject safety = new GameObject("Level94_SafetyFloor");
            safety.transform.SetParent(transform, false);
            safety.transform.position = new Vector3(0f, -14f, 0f);
            BoxCollider bc = safety.AddComponent<BoxCollider>();
            bc.size = new Vector3(600f, 8f, 600f);
            bc.isTrigger = false;
        }
    }

    private void VerifyPlayerSpawnGrounded()
    {
        if (_cachedPlayerTr == null)
        {
            GameObject p = GameObject.FindWithTag("Player") ?? GameObject.Find("PlayerCapsule");
            if (p != null) _cachedPlayerTr = p.transform;
        }
        if (_cachedPlayerTr == null) return;

        Vector3 pos = _cachedPlayerTr.position;
        int mask = ~(1 << 8);
        if (!Physics.Raycast(pos + Vector3.up * 0.5f, Vector3.down, 4.0f, mask, QueryTriggerInteraction.Ignore))
        {
            if (Physics.Raycast(new Vector3(pos.x, pos.y + 30f, pos.z), Vector3.down, out RaycastHit hit, 80f, mask, QueryTriggerInteraction.Ignore))
            {
                CharacterController cc = _cachedPlayerTr.GetComponent<CharacterController>();
                if (cc != null) cc.enabled = false;
                _cachedPlayerTr.position = hit.point + Vector3.up * 0.12f;
                Physics.SyncTransforms();
                if (cc != null) cc.enabled = true;
            }
        }
    }

    private void CacheInteriorLights()
    {
        _interiorWarmLights.Clear();
        _interiorLampLights.Clear();

        GameObject housesContainer = GameObject.Find("LEVEL 94 Neighborhood") ?? GameObject.Find("LEVEL 94 Houses (Randomized)");
        if (housesContainer == null) return;

        for (int i = 0; i < housesContainer.transform.childCount; i++)
        {
            Transform house = housesContainer.transform.GetChild(i);
            Transform warm = house.Find("House_Interior_WarmLight");
            if (warm != null && warm.TryGetComponent(out Light warmL)) _interiorWarmLights.Add(warmL);

            Transform lamp = house.Find("House_Interior_LampGlow");
            if (lamp != null && lamp.TryGetComponent(out Light lampL)) _interiorLampLights.Add(lampL);
        }
    }

    private void UpdateInteriorLightCulling(bool force)
    {
        if (_cachedPlayerTr == null)
        {
            GameObject p = GameObject.FindWithTag("Player") ?? GameObject.Find("PlayerCapsule");
            if (p != null) _cachedPlayerTr = p.transform;
            if (_cachedPlayerTr == null) return;
        }

        Vector3 playerPos = _cachedPlayerTr.position;
        bool isMobile = PlatformUtils.IsMobile;
        int quality = GameSettings.QualityLevel;
        float warmCullDist = isMobile ? (quality <= 0 ? 15f : 20f) : 30f;
        float warmCullSq = warmCullDist * warmCullDist;
        bool allowSecondaryLamp = !isMobile || quality >= 1;
        float lampCullSq = isMobile ? 14f * 14f : 24f * 24f;

        for (int i = 0; i < _interiorWarmLights.Count; i++)
        {
            Light l = _interiorWarmLights[i];
            if (l == null) continue;
            bool shouldEnable = (l.transform.position - playerPos).sqrMagnitude <= warmCullSq;
            if (force || l.enabled != shouldEnable) l.enabled = shouldEnable;
        }

        for (int i = 0; i < _interiorLampLights.Count; i++)
        {
            Light l = _interiorLampLights[i];
            if (l == null) continue;
            bool shouldEnable = allowSecondaryLamp && (l.transform.position - playerPos).sqrMagnitude <= lampCullSq;
            if (force || l.enabled != shouldEnable) l.enabled = shouldEnable;
        }
    }

    // =========================================================================
    // 1. Player Systems: Torchlight, Door Interaction, Blinking
    // =========================================================================

    private void SetupPlayerSystems()
    {
        GameObject player = GameObject.FindWithTag("Player") ?? GameObject.Find("PlayerCapsule");
        if (player == null) return;

        // PlayerStamina
        if (player.GetComponent<PlayerStamina>() == null)
        {
            player.AddComponent<PlayerStamina>();
        }

        // Exhaustion & Natural Blinking Effect
        if (player.GetComponent<PlayerExhaustionBlinkEffect>() == null)
        {
            player.AddComponent<PlayerExhaustionBlinkEffect>();
        }

        // Footstep & Sprint Noise Emission for Agatha Hearing
        if (player.GetComponent<PlayerNoiseEmitter>() == null)
        {
            player.AddComponent<PlayerNoiseEmitter>();
        }

        // CharacterController sizing for standard house doorways and stable mobile ground tracking
        CharacterController cc = player.GetComponent<CharacterController>();
        if (cc != null)
        {
            cc.radius = 0.22f; // 0.44m diameter glides effortlessly through 0.87m doorways
            cc.height = 1.56f; // 1.56m height provides clearance below porch lintels
            cc.center = new Vector3(0f, 0.78f, 0f);
            cc.stepOffset = 0.32f; // Safe step-up ratio vs radius prevents snagging on terrain triangles
            cc.slopeLimit = 55.0f;
            cc.skinWidth = 0.03f;
            cc.minMoveDistance = 0.0f;
        }

        // Balanced movement speed for Level 94
        FirstPersonController fpc = player.GetComponent<FirstPersonController>();
        if (fpc != null)
        {
            fpc.MoveSpeed = 2.85f;
            fpc.SprintSpeed = 4.75f;
        }

        // Door Interaction ([E] / Mobile Tap prompt)
        if (player.GetComponent<PlayerDoorInteraction>() == null)
        {
            player.AddComponent<PlayerDoorInteraction>();
        }

        // Torchlight (Flashlight like Level 0) on PlayerCameraRoot
        Transform camRoot = player.transform.Find("PlayerCameraRoot") ?? player.transform;
        Flashlight fl = camRoot.GetComponentInChildren<Flashlight>();
        if (fl == null)
        {
            GameObject flGo = new GameObject("Flashlight");
            flGo.transform.SetParent(camRoot, false);
            flGo.transform.localPosition = new Vector3(0.18f, -0.16f, 0.20f);
            flGo.transform.localRotation = Quaternion.identity;

            fl = flGo.AddComponent<Flashlight>();
            fl.intensity = 3.6f;
            fl.range = 26f;
            fl.startOn = false; // Starts off during day, turns on at night
        }
    }

    // =========================================================================
    // 2. Interactive House Doors & Colliders
    // =========================================================================

    private void SetupHouseDoorsAndInteriorZones()
    {
        GameObject housesContainer = GameObject.Find("LEVEL 94 Neighborhood") ?? GameObject.Find("LEVEL 94 Houses (Randomized)");
        if (housesContainer == null) return;

        for (int i = 0; i < housesContainer.transform.childCount; i++)
        {
            Transform house = housesContainer.transform.GetChild(i);
            ConfigureHouseDoor(house);
            StandardizeHouseInteriorAndLights(house);
        }
    }

    public static void StandardizeHouseInteriorAndLights(Transform house)
    {
        if (house == null) return;

        // 1. Standardize Locker placement & reset internal child offsets so no locker floats or turns sideways
        Transform locker = house.Find("LockerHideSpot");
        if (locker != null)
        {
            locker.localPosition = new Vector3(-2.10f, 0.08f, -1.05f);
            locker.localRotation = Quaternion.Euler(0f, 90f, 0f);
            locker.localScale = new Vector3(0.75f, 0.75f, 0.75f);

            Transform body = locker.Find("LockerBody");
            if (body != null)
            {
                body.localPosition = Vector3.zero;
                body.localRotation = Quaternion.identity;
                body.localScale = Vector3.one;
            }

            Transform doorPivot = locker.Find("LockerDoorPivot");
            if (doorPivot != null)
            {
                doorPivot.localPosition = new Vector3(-0.41f, 0f, 0.395f);
                doorPivot.localRotation = Quaternion.identity;
                doorPivot.localScale = Vector3.one;

                Transform doorMesh = doorPivot.Find("LockerDoorMesh");
                if (doorMesh != null)
                {
                    doorMesh.localPosition = Vector3.zero;
                    doorMesh.localRotation = Quaternion.identity;
                    doorMesh.localScale = Vector3.one;
                }
            }
        }

        // 2. Standardize TV, Dresser, Bed, Chair, Nightstand & Painting inside House_Decorations
        Transform dec = house.Find("House_Decorations");
        if (dec != null)
        {
            dec.localPosition = Vector3.zero;
            dec.localRotation = Quaternion.identity;
            dec.localScale = Vector3.one;

            Transform bed = dec.Find("Bedroom_Bed");
            if (bed != null)
            {
                bed.localPosition = new Vector3(-0.45f, 0.21f, -3.85f);
                bed.localRotation = Quaternion.Euler(0f, 90f, 0f);
                bed.localScale = new Vector3(0.60f, 0.60f, 0.60f);
            }

            Transform nightstand = dec.Find("Bedroom_Nightstand_Lamp");
            if (nightstand != null)
            {
                nightstand.localPosition = new Vector3(-1.35f, 0.46f, -3.95f);
                nightstand.localRotation = Quaternion.identity;
                nightstand.localScale = Vector3.one;
            }

            Transform dresser = dec.Find("Bedroom_Vintage_Dresser");
            if (dresser != null)
            {
                dresser.localPosition = new Vector3(-1.95f, 0.50f, -2.10f);
                dresser.localRotation = Quaternion.Euler(0f, 90f, 0f);
                dresser.localScale = new Vector3(0.75f, 0.75f, 0.75f);
            }

            Transform tv = dec.Find("Bedroom_CRT_TV");
            if (tv != null)
            {
                tv.localPosition = new Vector3(-1.95f, 1.06f, -2.10f);
                tv.localRotation = Quaternion.Euler(0f, 90f, 0f);
                tv.localScale = new Vector3(0.80f, 0.80f, 0.80f);
            }

            Transform painting = dec.Find("Bedroom_Wall_Painting");
            if (painting != null)
            {
                painting.localPosition = new Vector3(-2.36f, 1.45f, -2.10f);
                painting.localRotation = Quaternion.Euler(0f, 90f, 0f);
                painting.localScale = Vector3.one;
            }

            Transform chair = dec.Find("Bedroom_Chair");
            if (chair != null)
            {
                chair.localPosition = new Vector3(-1.40f, 0.43f, -2.10f);
                chair.localRotation = Quaternion.Euler(0f, 110f, 0f);
                chair.localScale = new Vector3(0.80f, 0.80f, 0.80f);
            }
        }

        // 3. Ensure Bright, Warm & Comfortable Interior Lighting (Always On Day & Night)
        Transform warmLightTr = house.Find("House_Interior_WarmLight");
        if (warmLightTr == null)
        {
            GameObject wlGo = new GameObject("House_Interior_WarmLight");
            wlGo.transform.SetParent(house, false);
            warmLightTr = wlGo.transform;
        }
        warmLightTr.localPosition = new Vector3(0.0f, 2.35f, -2.20f);

        Light mainLight = warmLightTr.GetComponent<Light>();
        if (mainLight == null) mainLight = warmLightTr.gameObject.AddComponent<Light>();
        mainLight.type = LightType.Point;
        mainLight.color = new Color(1.0f, 0.90f, 0.72f);
        mainLight.intensity = 2.65f;
        mainLight.range = 11.0f;
        mainLight.shadows = LightShadows.None;
        mainLight.enabled = true;

        Transform lampLightTr = house.Find("House_Interior_LampGlow");
        if (lampLightTr == null)
        {
            GameObject llGo = new GameObject("House_Interior_LampGlow");
            llGo.transform.SetParent(house, false);
            lampLightTr = llGo.transform;
        }
        lampLightTr.localPosition = new Vector3(-1.30f, 1.25f, -3.70f);

        Light lampLight = lampLightTr.GetComponent<Light>();
        if (lampLight == null) lampLight = lampLightTr.gameObject.AddComponent<Light>();
        lampLight.type = LightType.Point;
        lampLight.color = new Color(1.0f, 0.84f, 0.60f);
        lampLight.intensity = 1.55f;
        lampLight.range = 7.5f;
        lampLight.shadows = LightShadows.None;
        lampLight.enabled = true;
    }

    public static void ConfigureHouseDoor(Transform house)
    {
        if (house == null) return;

        // Find Door parent node
        Transform doorRoot = house.Find("Animated Interior Door");
        if (doorRoot == null)
        {
            // Search deeper in children
            doorRoot = FindDeepChild(house, "Animated Interior Door");
        }

        if (doorRoot == null) return;

        Transform doorLeaf = doorRoot.Find("Door");
        if (doorLeaf == null) doorLeaf = FindDeepChild(doorRoot, "Door");

        // Ensure BackroomsDoor component on Animated Interior Door
        BackroomsDoor bd = doorRoot.GetComponent<BackroomsDoor>();
        if (bd == null)
        {
            bd = doorRoot.gameObject.AddComponent<BackroomsDoor>();
        }

        if (doorLeaf != null)
        {
            bd.customHingePivot = doorLeaf;
            bd.openAngle = -100f; // Wide swing opens completely flat against interior wall
            bd.openDuration = 0.50f;
            bd.closeDuration = 0.60f;
            bd.autoCloseDelay = 4.5f;
            bd.monsterDetectRadius = 3.8f;
            bd.EnsureHingeBinding();

            // 1. Remove static MeshColliders from rotating parts so PhysX doesn't block the doorway!
            MeshCollider[] meshCols = doorRoot.GetComponentsInChildren<MeshCollider>(true);
            foreach (var mc in meshCols)
            {
                if (mc.name.Contains("Door") || mc.name.Contains("Cube") || mc.name.Contains("Latch") || mc.name.Contains("Handle"))
                {
                    if (Application.isPlaying) Object.Destroy(mc);
                    else Object.DestroyImmediate(mc);
                }
            }

            // 2. Add rotating BoxCollider to the door leaf that swings out of the opening when opened
            BoxCollider bc = doorLeaf.GetComponent<BoxCollider>();
            if (bc == null) bc = doorLeaf.gameObject.AddComponent<BoxCollider>();
            bc.center = new Vector3(-0.41f, -0.04f, -0.02f);
            bc.size = new Vector3(0.82f, 2.03f, 0.08f);
            bc.isTrigger = false;
        }

        // 3. Connect Porch and Interior Room with dynamic OffMeshLink for seamless monster navigation
        Transform linkTrans = house.Find("Doorway_NavMeshLink");
        if (linkTrans == null)
        {
            GameObject linkGo = new GameObject("Doorway_NavMeshLink");
            linkGo.transform.SetParent(house, false);
            linkTrans = linkGo.transform;
        }

        Transform startTrans = linkTrans.Find("Start");
        if (startTrans == null)
        {
            GameObject sGo = new GameObject("Start");
            sGo.transform.SetParent(linkTrans, false);
            startTrans = sGo.transform;
        }

        Transform endTrans = linkTrans.Find("End");
        if (endTrans == null)
        {
            GameObject eGo = new GameObject("End");
            eGo.transform.SetParent(linkTrans, false);
            endTrans = eGo.transform;
        }

        Vector3 porchWorld = house.TransformPoint(new Vector3(0.15f, 0.12f, 1.35f));
        Vector3 insideWorld = house.TransformPoint(new Vector3(0.07f, 0.12f, -1.00f));

        if (UnityEngine.AI.NavMesh.SamplePosition(porchWorld, out UnityEngine.AI.NavMeshHit hOut, 1.35f, UnityEngine.AI.NavMesh.AllAreas))
        {
            startTrans.position = hOut.position;
        }
        else
        {
            startTrans.localPosition = new Vector3(0.15f, 0.12f, 1.35f);
        }

        if (UnityEngine.AI.NavMesh.SamplePosition(insideWorld, out UnityEngine.AI.NavMeshHit hIn, 1.15f, UnityEngine.AI.NavMesh.AllAreas))
        {
            endTrans.position = hIn.position;
        }
        else
        {
            endTrans.localPosition = new Vector3(0.07f, 0.12f, -1.00f);
        }

        var oml = linkTrans.GetComponent<UnityEngine.AI.OffMeshLink>();
        if (oml == null) oml = linkTrans.gameObject.AddComponent<UnityEngine.AI.OffMeshLink>();
        oml.startTransform = startTrans;
        oml.endTransform = endTrans;
        oml.biDirectional = true;
        oml.activated = true;
        oml.UpdatePositions();
    }

    private static Transform FindDeepChild(Transform parent, string childName)
    {
        foreach (Transform child in parent)
        {
            if (child.name == childName) return child;
            Transform result = FindDeepChild(child, childName);
            if (result != null) return result;
        }
        return null;
    }

    // =========================================================================
    // 3. Objective: Exit House with Non-Glowing Level 0 Exit Door
    // =========================================================================

    private void SetupExitHouseAndPortal()
    {
        if (exitHouse == null)
        {
            GameObject exitObj = GameObject.Find("House_Exit_Target");
            if (exitObj != null)
            {
                exitHouse = exitObj.transform;
            }
            else
            {
                GameObject housesContainer = GameObject.Find("LEVEL 94 Neighborhood") ?? GameObject.Find("LEVEL 94 Houses (Randomized)");
                if (housesContainer != null && housesContainer.transform.childCount > 0)
                {
                    Transform bestHouse = null;
                    float maxDistSqr = -1f;

                    for (int i = 0; i < housesContainer.transform.childCount; i++)
                    {
                        Transform h = housesContainer.transform.GetChild(i);
                        if (h.name == "House_Exit_Target")
                        {
                            bestHouse = h;
                            break;
                        }
                        float d2 = h.position.sqrMagnitude;
                        if (d2 > maxDistSqr)
                        {
                            maxDistSqr = d2;
                            bestHouse = h;
                        }
                    }
                    exitHouse = bestHouse ?? housesContainer.transform.GetChild(0);
                }
            }
        }

        if (exitHouse == null) return;
        exitHouse.name = "House_Exit_Target";

        // Check if exit portal already spawned inside this house
        Transform existingPortal = exitHouse.Find("BackroomsExit") ?? exitHouse.Find("BackroomsExit_NonGlowing");
        if (existingPortal != null)
        {
            spawnedExitPortal = existingPortal.gameObject;
            return;
        }

        // Interior back wall is at local Z = -5.10m
        // Place portal centered against the back wall at local Z = -4.92m, Y = 0.25m
        Vector3 portalLocalPos = new Vector3(0.0f, 0.25f, -4.92f);
        // Face forward towards the front entrance (+Z in house local space)
        Quaternion portalLocalRot = Quaternion.Euler(0f, 180f, 0f);

        Vector3 portalWorldPos = exitHouse.TransformPoint(portalLocalPos);
        Quaternion portalWorldRot = exitHouse.rotation * portalLocalRot;

        Material frameMat = Resources.Load<Material>("Materials/M_Backrooms_DoorFrame");
#if UNITY_EDITOR
        if (frameMat == null)
        {
            frameMat = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Environment/Backrooms/Materials/M_Backrooms_DoorFrame.mat");
        }
#endif

        spawnedExitPortal = BackroomsExitZone.BuildNonGlowingExitPortal(portalWorldPos, portalWorldRot, frameMat);
        spawnedExitPortal.transform.SetParent(exitHouse, true);

        // Move bed in exit house to the side so doorway is 100% clear from the front door
        Transform bed = exitHouse.Find("House_Decorations/Bedroom_Bed");
        if (bed != null)
        {
            bed.localPosition = new Vector3(1.45f, 0.38f, -3.85f);
        }

        // Lift and expand damp carpet so it covers the entire floor cleanly
        Transform carpet = exitHouse.Find("House_Carpet_Floor");
        if (carpet != null)
        {
            carpet.localPosition = new Vector3(-0.15f, 0.25f, -2.55f);
            carpet.localScale = new Vector3(6.20f, 0.10f, 5.50f);
        }

        Debug.Log($"<color=#00FF88><b>[Objective Setup]</b></color> Successfully placed Exit Portal in '{exitHouse.name}' facing the front door!");
    }

    // =========================================================================
    // 4. Undetectable 30-Second House Stay Teleportation
    // =========================================================================

    private void SetupTeleporter()
    {
        Level94HouseTeleporter teleporter = GetComponent<Level94HouseTeleporter>();
        if (teleporter == null) teleporter = gameObject.AddComponent<Level94HouseTeleporter>();

        teleporter.requiredStayDuration = 30.0f;
        teleporter.houseInteriorCenterOffset = new Vector3(0f, 1.2f, -2.5f);
        teleporter.houseInteriorHalfExtents = new Vector3(2.6f, 1.8f, 2.5f);

        if (exitHouse != null)
        {
            teleporter.RegisterExitHouse(exitHouse);
        }

        teleporter.CollectHouses();
    }

    // =========================================================================
    // 5. Agatha Scary Stalker Entity
    // =========================================================================

    private void SetupAgathaStalker()
    {
        if (agathaInstance == null)
        {
            agathaInstance = GameObject.Find("Agatha_Stalker");
            if (agathaInstance == null)
            {
                // Look for any AgathaAI in scene
                AgathaAI existingAi = FindAnyObjectByType<AgathaAI>();
                if (existingAi != null) agathaInstance = existingAi.gameObject;
            }
        }

        if (agathaInstance == null)
        {
            // Load Agatha prefab if present
            if (agathaPrefab == null)
            {
                agathaPrefab = Resources.Load<GameObject>("Prefabs/Agatha_Stalker");
            }

            if (agathaPrefab != null)
            {
                agathaInstance = Instantiate(agathaPrefab);
                agathaInstance.name = "Agatha_Stalker";
            }
        }
    }

    // =========================================================================
    // 6. Day/Night Cycle, Fog & Lighting
    // =========================================================================

    private void SetupDayNightAndFog()
    {
        Level94DayNightCycle dnc = GetComponent<Level94DayNightCycle>();
        if (dnc == null) dnc = gameObject.AddComponent<Level94DayNightCycle>();

        dnc.dayDuration = 60.0f;   // 1 minute day
        dnc.nightDuration = 120.0f;// 2 minutes night
        dnc.rareBlinkNightChance = 0.08f;
        dnc.enableBlinkNightTrigger = true;
        dnc.dayFogStart = 20.0f;
        dnc.dayFogEnd = 76.0f;
        dnc.nightFogStart = 4.5f;
        dnc.nightFogEnd = 26.0f;
        dnc.indoorFogStart = 6.5f;
        dnc.indoorFogEnd = 28.0f;
        dnc.nightMoonIntensity = 0.24f;
        dnc.enableShelterWarnings = false;
        dnc.autoActivateFlashlightAtNight = true;

        if (GetComponent<Level94NightApparitions>() == null)
        {
            gameObject.AddComponent<Level94NightApparitions>();
        }

        if (GetComponent<Level94NatureDecorator>() == null)
        {
            gameObject.AddComponent<Level94NatureDecorator>();
        }
    }

    // =========================================================================
    // Level 94 Atmospheric Intro & Objective Display
    // =========================================================================

    private IEnumerator PlayLevel94IntroRoutine()
    {
        // 1. Temporarily freeze player movement during the initial black screen
        GameObject player = GameObject.FindWithTag("Player") ?? GameObject.Find("PlayerCapsule");
        FirstPersonController fpc = player != null ? player.GetComponent<FirstPersonController>() : null;
        if (fpc != null) fpc.enabled = false;

        // 2. Setup UI Toolkit document for intro overlay
        UIDocument introDoc = gameObject.GetComponent<UIDocument>();
        if (introDoc == null) introDoc = gameObject.AddComponent<UIDocument>();

        PanelSettings panelSettings = Resources.Load<PanelSettings>("MenuPanelSettings");
        if (panelSettings == null)
        {
            panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            panelSettings.name = "Level94IntroPanelSettings";
            panelSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panelSettings.referenceResolution = new Vector2Int(1920, 1080);
            panelSettings.match = 0.5f;
            panelSettings.sortingOrder = 95;
        }
        introDoc.panelSettings = panelSettings;

        VisualElement root = introDoc.rootVisualElement;
        root.Clear();

        // Screen fade overlay (starts solid black)
        VisualElement fadeOverlay = new VisualElement();
        fadeOverlay.pickingMode = PickingMode.Ignore;
        fadeOverlay.style.position = Position.Absolute;
        fadeOverlay.style.left = 0f;
        fadeOverlay.style.top = 0f;
        fadeOverlay.style.right = 0f;
        fadeOverlay.style.bottom = 0f;
        fadeOverlay.style.backgroundColor = Color.black;
        fadeOverlay.style.opacity = 1f;
        root.Add(fadeOverlay);

        // Intro Text Container
        VisualElement introContainer = new VisualElement();
        introContainer.pickingMode = PickingMode.Ignore;
        introContainer.style.position = Position.Absolute;
        introContainer.style.left = 0f;
        introContainer.style.right = 0f;
        introContainer.style.top = Length.Percent(36);
        introContainer.style.alignItems = Align.Center;
        introContainer.style.justifyContent = Justify.Center;
        introContainer.style.opacity = 0f;

        Font monoFont = Resources.Load<Font>("Fonts/RobotoMono-Regular");

        // Classification Header: "[ LEVEL 94 // MOTION ]"
        Label headerLabel = new Label("[ LEVEL 94 // MOTION ]");
        headerLabel.pickingMode = PickingMode.Ignore;
        if (monoFont != null) headerLabel.style.unityFontDefinition = new StyleFontDefinition(monoFont);
        headerLabel.style.fontSize = 18f;
        headerLabel.style.letterSpacing = 6f;
        headerLabel.style.color = new Color(0.55f, 0.82f, 1.0f, 0.95f);
        headerLabel.style.marginBottom = 10f;
        introContainer.Add(headerLabel);

        // Primary Objective: "YOU HAVE TO FIND THE EXIT"
        Label exitLabel = new Label("YOU HAVE TO FIND THE EXIT");
        exitLabel.pickingMode = PickingMode.Ignore;
        if (monoFont != null) exitLabel.style.unityFontDefinition = new StyleFontDefinition(monoFont);
        exitLabel.style.fontSize = 32f;
        exitLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
        exitLabel.style.letterSpacing = 8f;
        exitLabel.style.color = new Color(0.95f, 0.92f, 0.55f, 1f);
        exitLabel.style.backgroundColor = new Color(0.03f, 0.04f, 0.02f, 0.80f);
        exitLabel.style.paddingLeft = 28f;
        exitLabel.style.paddingRight = 28f;
        exitLabel.style.paddingTop = 12f;
        exitLabel.style.paddingBottom = 12f;
        exitLabel.style.borderLeftWidth = 4f;
        exitLabel.style.borderLeftColor = new Color(0.55f, 0.82f, 1.0f, 0.95f);
        introContainer.Add(exitLabel);

        // Survival Warning: "HIDE INSIDE DURING THE NIGHT"
        Label nightLabel = new Label("HIDE INSIDE DURING THE NIGHT");
        nightLabel.pickingMode = PickingMode.Ignore;
        if (monoFont != null) nightLabel.style.unityFontDefinition = new StyleFontDefinition(monoFont);
        nightLabel.style.fontSize = 22f;
        nightLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
        nightLabel.style.letterSpacing = 6f;
        nightLabel.style.color = new Color(1.0f, 0.75f, 0.45f, 1f);
        nightLabel.style.backgroundColor = new Color(0.08f, 0.04f, 0.02f, 0.80f);
        nightLabel.style.paddingLeft = 22f;
        nightLabel.style.paddingRight = 22f;
        nightLabel.style.paddingTop = 8f;
        nightLabel.style.paddingBottom = 8f;
        nightLabel.style.borderLeftWidth = 3f;
        nightLabel.style.borderLeftColor = new Color(1.0f, 0.60f, 0.25f, 0.9f);
        nightLabel.style.marginTop = 10f;
        introContainer.Add(nightLabel);

        root.Add(introContainer);

        // Step 1: Fade in text while screen is black (1.0s)
        float elapsed = 0f;
        float textFadeInDur = 1.0f;
        while (elapsed < textFadeInDur)
        {
            elapsed += Time.deltaTime;
            introContainer.style.opacity = Mathf.Clamp01(elapsed / textFadeInDur);
            yield return null;
        }
        introContainer.style.opacity = 1f;

        yield return new WaitForSeconds(0.4f);

        // Step 2: Fade out the black screen, revealing Level 94 underneath (1.6s)
        if (fpc != null) fpc.enabled = true; // Restore player controls as light breaks

        elapsed = 0f;
        float fadeFromBlackDur = 1.6f;
        while (elapsed < fadeFromBlackDur)
        {
            elapsed += Time.deltaTime;
            fadeOverlay.style.opacity = 1f - Mathf.Clamp01(elapsed / fadeFromBlackDur);
            yield return null;
        }
        fadeOverlay.style.opacity = 0f;
        fadeOverlay.style.display = DisplayStyle.None;

        // Step 3: Hold the objectives clearly visible over gameplay (4.0s)
        yield return new WaitForSeconds(4.0f);

        // Step 4: Fade out the objectives (1.5s)
        elapsed = 0f;
        float textFadeOutDur = 1.5f;
        while (elapsed < textFadeOutDur)
        {
            elapsed += Time.deltaTime;
            introContainer.style.opacity = 1f - Mathf.Clamp01(elapsed / textFadeOutDur);
            yield return null;
        }
        introContainer.style.opacity = 0f;
        introContainer.style.display = DisplayStyle.None;

        // Clean up UI Document
        if (introDoc != null)
        {
            Destroy(introDoc);
        }
    }
}
