using UnityEngine;

/// <summary>
/// Spawns sparse, nonsensical, surreal floating anomalies across Level 94.
/// Defies gravity and logic without blocking player movement or saturating the map.
/// Amplifies the dreamlike, liminal psychological horror of Backrooms "Motion".
/// </summary>
public class Level94SurrealAnomalies : MonoBehaviour
{
    private const string ContainerName = "LEVEL 94 Surreal Anomalies";

    public static Level94SurrealAnomalies Instance { get; private set; }

    [Header("Anomalies Settings")]
    [Tooltip("Re-spawns surreal anomalies on Start.")]
    public bool spawnOnStart = true;

    private void Awake()
    {
        Instance = this;
    }

    private void Start()
    {
        if (spawnOnStart)
        {
            BuildSurrealAnomalies();
        }
    }

    [ContextMenu("Rebuild Surreal Anomalies")]
    public void BuildSurrealAnomalies()
    {
        GameObject existing = GameObject.Find(ContainerName);
        if (existing != null)
        {
            if (Application.isPlaying) Destroy(existing);
            else DestroyImmediate(existing);
        }

        GameObject root = new GameObject(ContainerName);
        root.transform.position = Vector3.zero;
        root.transform.rotation = Quaternion.identity;

        // Helper: ensure every floating anomaly hovers safely above the actual terrain surface
        Vector3 AboveGround(float x, float minAltitudeAboveGround, float z)
        {
            float groundY = 0f;
            if (Physics.Raycast(new Vector3(x, 120f, z), Vector3.down, out RaycastHit hit, 240f, ~0, QueryTriggerInteraction.Ignore))
            {
                groundY = hit.point.y;
            }
            return new Vector3(x, groundY + minAltitudeAboveGround, z);
        }

        // 1. Inverted Floating Door (Suspended in the sky above a hill)
        SpawnFloatingDoor(root.transform, AboveGround(-22f, 7.5f, 25f), Quaternion.Euler(35f, 45f, 15f));

        // 2. Levitating Static CRT Television (Hovering above the asphalt road with eerie glow)
        SpawnFloatingTV(root.transform, AboveGround(12f, 6.2f, -18f), Quaternion.Euler(-15f, 120f, 0f));

        // 3. Upside-down Suspended Picket Fence Segment (Floating high in the cloudless sky)
        SpawnFloatingFence(root.transform, AboveGround(-38f, 10.5f, -32f), Quaternion.Euler(180f, 25f, 10f));

        // 4. Void Wooden Chair (Tilted impossibly over a lonely crest)
        SpawnFloatingChair(root.transform, AboveGround(35f, 6.8f, 20f), Quaternion.Euler(45f, -60f, 20f));

        // 5. The Solitary Crimson Balloon (Hovering with a trailing thread in the breeze)
        SpawnFloatingBalloon(root.transform, AboveGround(-6f, 5.5f, -42f));

        // 6. Tilted Mid-Air Suburban Lamp (Casting faint eerie downlight into nothingness)
        SpawnFloatingLamp(root.transform, AboveGround(28f, 8.5f, -50f), Quaternion.Euler(65f, 30f, 0f));

        // 7. Skybound Chair / Anomaly (Hovering dreamily at the distant hill boundary)
        SpawnFloatingChair(root.transform, AboveGround(-52f, 7.5f, 8f), Quaternion.Euler(-25f, 160f, 40f));

        Debug.Log("[Level94] Built 7 surreal floating anomalies across the liminal sky.");
    }

    private static bool TryCopyMeshAndMaterial(GameObject source, GameObject target)
    {
        if (source == null || target == null) return false;

        MeshFilter refMf = source.GetComponent<MeshFilter>();
        if (refMf == null) refMf = source.GetComponentInChildren<MeshFilter>(true);

        MeshRenderer refMr = source.GetComponent<MeshRenderer>();
        if (refMr == null) refMr = source.GetComponentInChildren<MeshRenderer>(true);

        if (refMf == null || refMf.sharedMesh == null) return false;

        MeshFilter mf = target.AddComponent<MeshFilter>();
        mf.sharedMesh = refMf.sharedMesh;

        MeshRenderer mr = target.AddComponent<MeshRenderer>();
        if (refMr != null) mr.sharedMaterials = refMr.sharedMaterials;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return true;
    }

    private void SpawnFloatingDoor(Transform parent, Vector3 pos, Quaternion rot)
    {
        GameObject go = new GameObject("Anomaly_FloatingDoor");
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        go.transform.rotation = rot;

        // Find reference door mesh (Retopo_Door.001 holds the actual door leaf MeshFilter)
        GameObject refDoor = GameObject.Find("LEVEL 94 Neighborhood/House_1/Animated Interior Door/Retopo_Door.001");
        if (refDoor == null) refDoor = GameObject.Find("Retopo_Door.001");
        if (refDoor == null) refDoor = GameObject.Find("LEVEL 94 Neighborhood/House_1/Animated Interior Door");

        if (TryCopyMeshAndMaterial(refDoor, go))
        {
            Vector3 s = refDoor.transform.lossyScale;
            if (s.sqrMagnitude > 0.0001f) go.transform.localScale = s;
        }

        // Add slow dreamlike bobbing
        SurrealHoverBobber bobber = go.AddComponent<SurrealHoverBobber>();
        bobber.bobSpeed = 0.55f;
        bobber.bobHeight = 0.28f;
        bobber.rotationSpeed = 1.2f;
    }

    private void SpawnFloatingTV(Transform parent, Vector3 pos, Quaternion rot)
    {
        GameObject go = new GameObject("Anomaly_FloatingCRT_TV");
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        go.transform.rotation = rot;

        // Find reference TV
        GameObject refTv = GameObject.Find("Bedroom_CRT_TV");
        if (TryCopyMeshAndMaterial(refTv, go))
        {
            go.transform.localScale = refTv.transform.localScale * 1.35f;
        }

        // Add soft eerie TV glow (skip extra real-time light on mobile Performance/Balanced tiers)
        if (!PlatformUtils.IsMobile || GameSettings.QualityLevel >= 2)
        {
            GameObject lightGo = new GameObject("TV_StaticGlow");
            lightGo.transform.SetParent(go.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 0f, 0.45f);

            Light glow = lightGo.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = new Color(0.65f, 0.85f, 1.0f);
            glow.intensity = 1.6f;
            glow.range = 7.5f;
            glow.shadows = LightShadows.None;
        }

        SurrealHoverBobber bobber = go.AddComponent<SurrealHoverBobber>();
        bobber.bobSpeed = 0.7f;
        bobber.bobHeight = 0.22f;
        bobber.rotationSpeed = 2.5f;
    }

    private void SpawnFloatingFence(Transform parent, Vector3 pos, Quaternion rot)
    {
        GameObject go = new GameObject("Anomaly_FloatingInvertedFence");
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        go.transform.rotation = rot;

        GameObject refFence = GameObject.Find("Fence_South_19");
        if (refFence == null)
        {
            GameObject fenceRoot = GameObject.Find("LEVEL 94 Border Fences");
            if (fenceRoot != null)
            {
                MeshFilter firstMf = fenceRoot.GetComponentInChildren<MeshFilter>(true);
                if (firstMf != null) refFence = firstMf.gameObject;
            }
        }

        if (TryCopyMeshAndMaterial(refFence, go))
        {
            Vector3 s = refFence.transform.lossyScale;
            if (s.sqrMagnitude < 0.00001f) s = Vector3.one;
            go.transform.localScale = s * 1.2f;
        }

        SurrealHoverBobber bobber = go.AddComponent<SurrealHoverBobber>();
        bobber.bobSpeed = 0.45f;
        bobber.bobHeight = 0.35f;
        bobber.rotationSpeed = 0.8f;
    }

    private void SpawnFloatingChair(Transform parent, Vector3 pos, Quaternion rot)
    {
        GameObject go = new GameObject("Anomaly_FloatingChair");
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        go.transform.rotation = rot;

        GameObject refChair = GameObject.Find("Bedroom_Chair");
        if (refChair == null) refChair = GameObject.Find("Suburban_Wooden_Chair");
        if (TryCopyMeshAndMaterial(refChair, go))
        {
            go.transform.localScale = new Vector3(1.25f, 1.25f, 1.25f);
        }

        SurrealHoverBobber bobber = go.AddComponent<SurrealHoverBobber>();
        bobber.bobSpeed = 0.6f;
        bobber.bobHeight = 0.25f;
        bobber.rotationSpeed = 1.8f;
    }

    private void SpawnFloatingBalloon(Transform parent, Vector3 pos)
    {
        GameObject go = new GameObject("Anomaly_LiminalBalloon");
        go.transform.SetParent(parent, false);
        go.transform.position = pos;

        // Create low-poly balloon sphere
        GameObject balloonSphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        balloonSphere.name = "Balloon_Body";
        balloonSphere.transform.SetParent(go.transform, false);
        balloonSphere.transform.localScale = new Vector3(0.55f, 0.70f, 0.55f);

        Collider bc = balloonSphere.GetComponent<Collider>();
        if (bc != null)
        {
            if (Application.isPlaying) Destroy(bc);
            else DestroyImmediate(bc);
        }

        // Deep crimson rubber material
        MeshRenderer mr = balloonSphere.GetComponent<MeshRenderer>();
        if (mr != null)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material mat = new Material(sh);
            mat.name = "Surreal_CrimsonBalloon_Mat";
            mat.color = new Color(0.85f, 0.08f, 0.12f);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.65f);
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        // Add a thin string hanging downward
        GameObject stringObj = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        stringObj.name = "Balloon_String";
        stringObj.transform.SetParent(go.transform, false);
        stringObj.transform.localPosition = new Vector3(0f, -0.95f, 0f);
        stringObj.transform.localScale = new Vector3(0.012f, 0.65f, 0.012f);

        Collider sc = stringObj.GetComponent<Collider>();
        if (sc != null)
        {
            if (Application.isPlaying) Destroy(sc);
            else DestroyImmediate(sc);
        }

        MeshRenderer smr = stringObj.GetComponent<MeshRenderer>();
        if (smr != null)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material stringMat = new Material(sh);
            stringMat.name = "Surreal_String_Mat";
            stringMat.color = new Color(0.9f, 0.88f, 0.85f);
            smr.sharedMaterial = stringMat;
            smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        SurrealHoverBobber bobber = go.AddComponent<SurrealHoverBobber>();
        bobber.bobSpeed = 0.9f;
        bobber.bobHeight = 0.35f;
        bobber.rotationSpeed = 0.5f;
    }

    private void SpawnFloatingLamp(Transform parent, Vector3 pos, Quaternion rot)
    {
        GameObject go = new GameObject("Anomaly_FloatingLamp");
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        go.transform.rotation = rot;

        GameObject refLamp = GameObject.Find("Bedroom_Nightstand_Lamp");
        if (TryCopyMeshAndMaterial(refLamp, go))
        {
            go.transform.localScale = new Vector3(2.0f, 2.0f, 2.0f);
        }

        // Faint mysterious downlight (skip extra real-time spot light on mobile Performance/Balanced tiers)
        if (!PlatformUtils.IsMobile || GameSettings.QualityLevel >= 2)
        {
            GameObject lightGo = new GameObject("Lamp_PaleLight");
            lightGo.transform.SetParent(go.transform, false);
            lightGo.transform.localPosition = Vector3.forward * 0.2f;

            Light lampLight = lightGo.AddComponent<Light>();
            lampLight.type = LightType.Spot;
            lampLight.spotAngle = 60f;
            lampLight.color = new Color(1.0f, 0.92f, 0.75f);
            lampLight.intensity = 2.2f;
            lampLight.range = 14f;
            lampLight.shadows = LightShadows.None;
        }

        SurrealHoverBobber bobber = go.AddComponent<SurrealHoverBobber>();
        bobber.bobSpeed = 0.5f;
        bobber.bobHeight = 0.2f;
        bobber.rotationSpeed = 1.0f;
    }
}
