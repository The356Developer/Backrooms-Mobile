using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Controls the terrifying nocturnal apparitions for Backrooms Level 94:
/// - In the pitch-black 1-meter fog of the night, eerie glowing eyes and shadowy faces
///   peer from the darkness, drifting through the dark fog.
/// - Apparitions manifest at eye height in the mist (3.5m to 12m away) gazing at the player.
/// - They bob, drift slowly, blink, and fade in/out of the void.
/// - If illuminated directly by the player's flashlight or approached closely, they flicker and dissolve.
/// - When the player is sheltered inside a house, apparitions can occasionally be seen peering through
///   the dark windows from the fog outside.
/// </summary>
[DisallowMultipleComponent]
public class Level94NightApparitions : MonoBehaviour
{
    public static Level94NightApparitions Instance { get; private set; }

    [Header("Apparition Settings")]
    [Tooltip("Maximum simultaneous floating apparitions in the dark fog.")]
    public int maxApparitions = 7;
    [Tooltip("Minimum distance from player to spawn eyes/faces.")]
    public float minSpawnDistance = 3.5f;
    [Tooltip("Maximum distance from player to spawn eyes/faces.")]
    public float maxSpawnDistance = 11.0f;
    [Tooltip("Eye height above ground.")]
    public float eyeHeight = 1.6f;
    [Tooltip("Drift speed through the fog.")]
    public float driftSpeed = 0.45f;

    [Header("Materials / Variants")]
    public Material[] apparitionMaterials;

    [Header("Whisper Audio")]
    public AudioClip[] whisperClips;
    [Range(0f, 1f)] public float whisperVolume = 0.45f;

    private Transform player;
    private Camera playerCam;
    private Flashlight playerFlashlight;

    private class ApparitionInstance
    {
        public GameObject gameObject;
        public Transform transform;
        public MeshRenderer renderer;
        public Material materialInstance;
        public AudioSource audioSource;
        public Vector3 driftDirection;
        public float baseHeight;
        public float currentAlpha;
        public float targetAlpha;
        public float lifetime;
        public float age;
        public bool isDissolving;
        public float blinkTimer;
    }

    private List<ApparitionInstance> pool = new List<ApparitionInstance>();
    private float spawnCheckTimer = 0f;
    private MaterialPropertyBlock propBlock;
    private Material fallbackMaterial;
    private static readonly int AlphaPropId = Shader.PropertyToID("_Alpha");

    private void Awake()
    {
        Instance = this;
        propBlock = new MaterialPropertyBlock();
        LoadDefaultAssets();
        BuildPool();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (fallbackMaterial != null)
        {
            Destroy(fallbackMaterial);
        }
    }

    private void OnEnable()
    {
        Level94DayNightCycle.OnNightEnded += HandleNightEnded;
    }

    private void OnDisable()
    {
        Level94DayNightCycle.OnNightEnded -= HandleNightEnded;
    }

    private void Start()
    {
        FindPlayer();
    }

    private void FindPlayer()
    {
        if (player != null && playerCam != null) return;

        GameObject p = GameObject.FindWithTag("Player") ?? GameObject.Find("PlayerCapsule");
        if (p != null)
        {
            player = p.transform;
            playerCam = p.GetComponentInChildren<Camera>();
            playerFlashlight = p.GetComponentInChildren<Flashlight>();
        }
        if (playerCam == null) playerCam = Camera.main;
    }

    private void LoadDefaultAssets()
    {
        if (apparitionMaterials == null || apparitionMaterials.Length == 0)
        {
            List<Material> mats = new List<Material>();
            string[] names = new string[] { "Yellow", "Red", "White" };
            foreach (var n in names)
            {
                Material m = Resources.Load<Material>($"Materials/M_NightApparition_{n}");
#if UNITY_EDITOR
                if (m == null)
                {
                    m = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>($"Assets/_Project/Art/Level94/Materials/M_NightApparition_{n}.mat");
                }
#endif
                if (m != null) mats.Add(m);
            }
            apparitionMaterials = mats.ToArray();
        }

        if (whisperClips == null || whisperClips.Length == 0)
        {
            List<AudioClip> clips = new List<AudioClip>();
            AudioClip c1 = Resources.Load<AudioClip>("SFX/Hound/five-nights-at-freddys-2-full-scream-sound");
            AudioClip c2 = Resources.Load<AudioClip>("SFX/juanjo_ sound - song of entities");
            if (c2 != null) clips.Add(c2);
            whisperClips = clips.ToArray();
        }
    }

    private void BuildPool()
    {
        // Procedural vertical quad billboard mesh
        Mesh quadMesh = CreateQuadMesh();

        for (int i = 0; i < maxApparitions; i++)
        {
            GameObject go = new GameObject($"NightApparition_{i}");
            go.transform.SetParent(transform, false);

            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = quadMesh;

            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;

            Material mat = null;
            if (apparitionMaterials != null && apparitionMaterials.Length > 0)
            {
                mat = apparitionMaterials[i % apparitionMaterials.Length];
            }
            else
            {
                if (fallbackMaterial == null)
                {
                    fallbackMaterial = new Material(Shader.Find("Backrooms/NightApparition") ?? Shader.Find("Sprites/Default"));
                }
                mat = fallbackMaterial;
            }
            mr.sharedMaterial = mat;

            AudioSource src = go.AddComponent<AudioSource>();
            src.spatialBlend = 1.0f;
            src.minDistance = 2.0f;
            src.maxDistance = 14.0f;
            src.rolloffMode = AudioRolloffMode.Linear;
            src.playOnAwake = false;

            go.SetActive(false);

            ApparitionInstance inst = new ApparitionInstance
            {
                gameObject = go,
                transform = go.transform,
                renderer = mr,
                materialInstance = mat,
                audioSource = src,
                currentAlpha = 0f,
                targetAlpha = 0f
            };
            pool.Add(inst);
        }
    }

    private Mesh CreateQuadMesh()
    {
        Mesh mesh = new Mesh { name = "ApparitionQuad" };
        float size = 1.4f; // 1.4m wide x 1.4m high billboard
        float h = size * 0.5f;

        Vector3[] vertices = new Vector3[]
        {
            new Vector3(-h, -h, 0),
            new Vector3(h, -h, 0),
            new Vector3(-h, h, 0),
            new Vector3(h, h, 0)
        };

        Vector2[] uv = new Vector2[]
        {
            new Vector2(0, 0),
            new Vector2(1, 0),
            new Vector2(0, 1),
            new Vector2(1, 1)
        };

        int[] triangles = new int[] { 0, 2, 1, 2, 3, 1 };

        mesh.vertices = vertices;
        mesh.uv = uv;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        return mesh;
    }

    private void Update()
    {
        if (!Level94DayNightCycle.IsNightActive)
        {
            return;
        }

        FindPlayer();
        if (player == null || playerCam == null) return;

        float dt = Time.deltaTime;

        // 1. Spawning cycle
        spawnCheckTimer -= dt;
        if (spawnCheckTimer <= 0f)
        {
            spawnCheckTimer = Random.Range(1.8f, 3.5f);
            TrySpawnApparition();
        }

        // 2. Update active apparitions
        bool isInside = Level94HouseTeleporter.Instance != null && Level94HouseTeleporter.Instance.isInsideHouse;

        for (int i = 0; i < pool.Count; i++)
        {
            var app = pool[i];
            if (!app.gameObject.activeInHierarchy) continue;

            app.age += dt;

            // Billboarding: always face player camera
            Vector3 lookDir = playerCam.transform.position - app.transform.position;
            if (lookDir.sqrMagnitude > 0.01f)
            {
                app.transform.rotation = Quaternion.LookRotation(-lookDir.normalized);
            }

            // Floating drift & subtle vertical bobbing
            float bob = Mathf.Sin(app.age * 1.8f + i) * 0.08f;
            Vector3 pos = app.transform.position + app.driftDirection * (driftSpeed * dt);
            pos.y = app.baseHeight + bob;
            app.transform.position = pos;

            // Distance checks
            float distToPlayer = Vector3.Distance(app.transform.position, player.position);

            // Flashlight reaction: shining torchlight directly at the apparition dispels it
            bool illuminatedByFlashlight = false;
            if (playerFlashlight != null && playerFlashlight.IsOn)
            {
                Vector3 toApp = (app.transform.position - playerCam.transform.position).normalized;
                float dot = Vector3.Dot(playerCam.transform.forward, toApp);
                if (dot > 0.88f && distToPlayer < 12.0f)
                {
                    illuminatedByFlashlight = true;
                }
            }

            if (distToPlayer < 2.0f || illuminatedByFlashlight)
            {
                app.isDissolving = true;
                app.targetAlpha = 0f;
            }
            else if (app.age >= app.lifetime)
            {
                app.targetAlpha = 0f;
            }

            // Alpha fading
            float fadeSpeed = app.isDissolving ? 3.5f : (app.targetAlpha > app.currentAlpha ? 1.0f : 0.8f);
            app.currentAlpha = Mathf.MoveTowards(app.currentAlpha, app.targetAlpha, fadeSpeed * dt);

            // Subtle eye blink effect
            app.blinkTimer -= dt;
            float blinkMod = 1f;
            if (app.blinkTimer <= 0f)
            {
                if (app.blinkTimer > -0.15f)
                {
                    blinkMod = 0f; // Blink shut
                }
                else
                {
                    app.blinkTimer = Random.Range(3.5f, 7.5f); // Next blink interval
                }
            }

            // Apply opacity via MaterialPropertyBlock (zero per-frame material cloning)
            if (app.renderer != null)
            {
                propBlock.SetFloat(AlphaPropId, app.currentAlpha * blinkMod);
                app.renderer.SetPropertyBlock(propBlock);
            }

            // Deactivate once completely faded out
            if (app.currentAlpha <= 0.005f && (app.isDissolving || app.age >= app.lifetime))
            {
                app.gameObject.SetActive(false);
            }
        }
    }

    private void TrySpawnApparition()
    {
        // Count active
        int activeCount = 0;
        ApparitionInstance available = null;
        for (int i = 0; i < pool.Count; i++)
        {
            if (pool[i].gameObject.activeInHierarchy) activeCount++;
            else if (available == null) available = pool[i];
        }

        if (activeCount >= maxApparitions || available == null) return;

        // Choose random angle around player, preferentially in front or in peripheral view
        float angleOffset = Random.Range(-95f, 95f);
        Quaternion rot = Quaternion.AngleAxis(angleOffset, Vector3.up);
        Vector3 forward = playerCam != null ? playerCam.transform.forward : player.forward;
        forward.y = 0f;
        forward.Normalize();

        Vector3 spawnDir = rot * forward;
        float dist = Random.Range(minSpawnDistance, maxSpawnDistance);
        Vector3 candidatePos = player.position + spawnDir * dist;

        // Ground snap
        if (Physics.Raycast(candidatePos + Vector3.up * 40f, Vector3.down, out RaycastHit hit, 60f, ~0, QueryTriggerInteraction.Ignore))
        {
            candidatePos.y = hit.point.y + eyeHeight;
        }
        else
        {
            candidatePos.y = player.position.y + eyeHeight;
        }

        // Randomize material variant (Yellow, Red, or White eyes) without allocating new Materials
        if (apparitionMaterials != null && apparitionMaterials.Length > 0)
        {
            int matIdx = Random.Range(0, apparitionMaterials.Length);
            available.renderer.sharedMaterial = apparitionMaterials[matIdx];
            available.materialInstance = apparitionMaterials[matIdx];
        }

        available.transform.position = candidatePos;
        available.baseHeight = candidatePos.y;
        available.driftDirection = (Quaternion.AngleAxis(Random.Range(45f, 135f) * (Random.value > 0.5f ? 1 : -1), Vector3.up) * spawnDir).normalized;
        available.currentAlpha = 0f;
        available.targetAlpha = Random.Range(0.75f, 1.0f);
        available.age = 0f;
        available.lifetime = Random.Range(4.5f, 9.0f);
        available.isDissolving = false;
        available.blinkTimer = Random.Range(2.0f, 4.0f);

        available.gameObject.SetActive(true);

        // Play eerie subtle whisper
        if (whisperClips != null && whisperClips.Length > 0 && Random.value < 0.40f)
        {
            AudioClip clip = whisperClips[Random.Range(0, whisperClips.Length)];
            available.audioSource.clip = clip;
            available.audioSource.volume = whisperVolume * GameSettings.MasterVolume;
            available.audioSource.Play();
        }
    }

    private void HandleNightEnded()
    {
        // Immediately fade out all active apparitions when daytime returns
        foreach (var app in pool)
        {
            if (app.gameObject.activeInHierarchy)
            {
                app.isDissolving = true;
                app.targetAlpha = 0f;
            }
        }
    }
}
