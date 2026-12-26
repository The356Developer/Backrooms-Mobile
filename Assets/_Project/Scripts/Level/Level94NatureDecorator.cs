using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Populates Backrooms Level 94 ("Motion") with high-performance procedural 3D grass blade tufts
/// and low-poly liminal rocks / boulders across the rolling hills:
/// - Builds real 3D tapered grass blade clusters (curved vertical blades with vertex-to-tip shading)
///   and combines them into a single static-batched mesh (1 draw call, ShadowCastingMode.Off, zero extra colliders).
/// - Combines procedural rock clusters into a single static-batched mesh for ultra-smooth mobile & PC performance.
/// - Also disables the flat 10m x 10m Blender emitter plane ('_Grass Generic Medium Sparse') if present.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public class Level94NatureDecorator : MonoBehaviour
{
    private const string ContainerName = "LEVEL 94 Nature & Foliage";

    [Header("3D Grass Blade Clusters")]
    public int grassClusterCount = 220;
    public int bladesPerCluster = 7;
    public Vector2 bladeHeightRange = new Vector2(0.24f, 0.48f);
    public Vector2 bladeWidthRange = new Vector2(0.045f, 0.085f);

    [Header("Liminal Rocks & Boulders")]
    public int rockClusterCount = 48;
    public Vector2 rockScaleRange = new Vector2(0.55f, 1.85f);

    private void Start()
    {
        EnsureNature();
    }

    [ContextMenu("Rebuild Level 94 Nature & Rocks")]
    public void RebuildNature()
    {
        GameObject existing = GameObject.Find(ContainerName);
        if (existing != null)
        {
            if (Application.isPlaying) Destroy(existing);
            else DestroyImmediate(existing);
        }
        BuildNature();
    }

    public void EnsureNature()
    {
        HideFlatBlenderEmitterPlane();
        if (GameObject.Find(ContainerName) == null)
        {
            BuildNature();
        }
    }

    private void HideFlatBlenderEmitterPlane()
    {
        GameObject terrainRoot = GameObject.Find("LEVEL 94");
        if (terrainRoot != null)
        {
            Transform flatPlane = terrainRoot.transform.Find("_Grass Generic Medium Sparse");
            if (flatPlane != null && flatPlane.gameObject.activeSelf)
            {
                flatPlane.gameObject.SetActive(false);
            }
        }
    }

    public void BuildNature()
    {
        GameObject terrainRoot = GameObject.Find("LEVEL 94");
        if (terrainRoot == null) return;

        HideFlatBlenderEmitterPlane();

        GameObject container = new GameObject(ContainerName);
        container.transform.position = Vector3.zero;
        container.transform.rotation = Quaternion.identity;
        container.isStatic = true;

        // Collect house positions so we never spawn rocks/grass inside houses
        List<Vector3> housePositions = new List<Vector3>();
        GameObject neighborhood = GameObject.Find("LEVEL 94 Neighborhood") ?? GameObject.Find("LEVEL 94 Houses (Randomized)");
        if (neighborhood != null)
        {
            for (int i = 0; i < neighborhood.transform.childCount; i++)
            {
                housePositions.Add(neighborhood.transform.GetChild(i).position);
            }
        }

        Random.State oldState = Random.state;
        Random.InitState(940094);

        SpawnCombined3DGrassTufts(container.transform, housePositions);
        SpawnCombinedRocks(container.transform, housePositions);

        Random.state = oldState;
    }

    private void SpawnCombined3DGrassTufts(Transform parent, List<Vector3> housePositions)
    {
        GameObject grassGroup = new GameObject("Grass_Tufts_Combined");
        grassGroup.transform.SetParent(parent, false);
        grassGroup.isStatic = true;

        int effectiveClusters = PlatformUtils.IsMobile ? Mathf.Min(grassClusterCount, 95) : grassClusterCount;
        int effectiveBlades = PlatformUtils.IsMobile ? Mathf.Min(bladesPerCluster, 4) : bladesPerCluster;

        List<Vector3> verts = new List<Vector3>(effectiveClusters * effectiveBlades * 7);
        List<Vector3> norms = new List<Vector3>(effectiveClusters * effectiveBlades * 7);
        List<Vector2> uvs = new List<Vector2>(effectiveClusters * effectiveBlades * 7);
        List<int> tris = new List<int>(effectiveClusters * effectiveBlades * 15);

        int spawned = 0;
        int attempts = 0;
        while (spawned < effectiveClusters && attempts < effectiveClusters * 5)
        {
            attempts++;
            float x = Random.Range(-70f, 70f);
            float z = Random.Range(-70f, 70f);

            if (!TrySampleGrassGround(x, z, housePositions, 6.2f, out RaycastHit hit))
                continue;

            Vector3 clusterCenter = hit.point;
            Quaternion slopeAlign = Quaternion.FromToRotation(Vector3.up, hit.normal);

            int bladeCount = Mathf.Max(2, effectiveBlades + Random.Range(-1, 2));
            for (int b = 0; b < bladeCount; b++)
            {
                Vector2 offset2D = Random.insideUnitCircle * 0.42f;
                Vector3 bladeBase = clusterCenter + slopeAlign * new Vector3(offset2D.x, -0.02f, offset2D.y);

                float yaw = Random.Range(0f, 360f);
                float bend = Random.Range(0.05f, 0.16f);
                float h = Random.Range(bladeHeightRange.x, bladeHeightRange.y);
                float w = Random.Range(bladeWidthRange.x, bladeWidthRange.y);

                Quaternion bladeRot = slopeAlign * Quaternion.Euler(0f, yaw, 0f);
                AddDoubleSidedGrassBlade(verts, norms, uvs, tris, bladeBase, bladeRot, w, h, bend);
            }

            spawned++;
        }

        if (verts.Count > 0)
        {
            Mesh grassMesh = new Mesh
            {
                name = "Level94_3DGrassTufts_Mesh",
                indexFormat = verts.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16
            };
            grassMesh.SetVertices(verts);
            grassMesh.SetNormals(norms);
            grassMesh.SetUVs(0, uvs);
            grassMesh.SetTriangles(tris, 0);
            grassMesh.RecalculateBounds();

            Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material bladeMat = new Material(litShader)
            {
                name = "Level94_3DGrassBlade_Mat",
                color = new Color(0.36f, 0.49f, 0.19f),
                enableInstancing = true
            };
            if (bladeMat.HasProperty("_BaseColor")) bladeMat.SetColor("_BaseColor", new Color(0.36f, 0.49f, 0.19f));
            if (bladeMat.HasProperty("_Smoothness")) bladeMat.SetFloat("_Smoothness", 0.12f);
            if (bladeMat.HasProperty("_Cull")) bladeMat.SetFloat("_Cull", 0f); // Double-sided if supported

            MeshFilter mf = grassGroup.AddComponent<MeshFilter>();
            mf.sharedMesh = grassMesh;

            MeshRenderer mr = grassGroup.AddComponent<MeshRenderer>();
            mr.sharedMaterial = bladeMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = true;
        }
    }

    /// <summary>
    /// Adds a 3-segment curved tapered 3D grass blade (double-sided so visible from all camera angles).
    /// </summary>
    private static void AddDoubleSidedGrassBlade(
        List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int> tris,
        Vector3 basePos, Quaternion rot, float width, float height, float bendForward)
    {
        float hw0 = width * 0.5f;
        float hw1 = width * 0.34f;
        float y1 = height * 0.52f;
        float z1 = bendForward * 0.42f;
        float z2 = bendForward;

        Vector3 v0 = basePos + rot * new Vector3(-hw0, 0f, 0f);
        Vector3 v1 = basePos + rot * new Vector3( hw0, 0f, 0f);
        Vector3 v2 = basePos + rot * new Vector3(-hw1, y1, z1);
        Vector3 v3 = basePos + rot * new Vector3( hw1, y1, z1);
        Vector3 v4 = basePos + rot * new Vector3( 0f, height, z2);

        // Upward-biased normal so grass blends smoothly with terrain hill lighting
        Vector3 nFront = (rot * new Vector3(0f, 0.85f, -0.52f)).normalized;
        Vector3 nBack  = (rot * new Vector3(0f, 0.85f,  0.52f)).normalized;

        // Front face vertices
        int fIdx = verts.Count;
        verts.Add(v0); verts.Add(v1); verts.Add(v2); verts.Add(v3); verts.Add(v4);
        norms.Add(nFront); norms.Add(nFront); norms.Add(nFront); norms.Add(nFront); norms.Add(nFront);
        uvs.Add(new Vector2(0f, 0f));
        uvs.Add(new Vector2(1f, 0f));
        uvs.Add(new Vector2(0.15f, 0.5f));
        uvs.Add(new Vector2(0.85f, 0.5f));
        uvs.Add(new Vector2(0.5f, 1f));

        tris.Add(fIdx + 0); tris.Add(fIdx + 2); tris.Add(fIdx + 1);
        tris.Add(fIdx + 1); tris.Add(fIdx + 2); tris.Add(fIdx + 3);
        tris.Add(fIdx + 2); tris.Add(fIdx + 4); tris.Add(fIdx + 3);

        // Back face vertices
        int bIdx = verts.Count;
        verts.Add(v0); verts.Add(v1); verts.Add(v2); verts.Add(v3); verts.Add(v4);
        norms.Add(nBack); norms.Add(nBack); norms.Add(nBack); norms.Add(nBack); norms.Add(nBack);
        uvs.Add(new Vector2(0f, 0f));
        uvs.Add(new Vector2(1f, 0f));
        uvs.Add(new Vector2(0.15f, 0.5f));
        uvs.Add(new Vector2(0.85f, 0.5f));
        uvs.Add(new Vector2(0.5f, 1f));

        tris.Add(bIdx + 0); tris.Add(bIdx + 1); tris.Add(bIdx + 2);
        tris.Add(bIdx + 1); tris.Add(bIdx + 3); tris.Add(bIdx + 2);
        tris.Add(bIdx + 2); tris.Add(bIdx + 3); tris.Add(bIdx + 4);
    }

    private void SpawnCombinedRocks(Transform parent, List<Vector3> housePositions)
    {
        GameObject rocksGroup = new GameObject("Liminal_Rocks");
        rocksGroup.transform.SetParent(parent, false);
        rocksGroup.isStatic = true;

        Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material rockMat = new Material(litShader)
        {
            name = "Level94_Rock_Mat",
            color = new Color(0.38f, 0.40f, 0.37f),
            enableInstancing = true
        };
        if (rockMat.HasProperty("_BaseColor")) rockMat.SetColor("_BaseColor", new Color(0.38f, 0.40f, 0.37f));
        if (rockMat.HasProperty("_Smoothness")) rockMat.SetFloat("_Smoothness", 0.14f);

        Mesh baseRockMesh = BuildLowPolyRockMesh();
        List<CombineInstance> combines = new List<CombineInstance>();

        int effectiveRockClusters = PlatformUtils.IsMobile ? Mathf.Min(rockClusterCount, 28) : rockClusterCount;
        int spawned = 0;
        int attempts = 0;
        while (spawned < effectiveRockClusters && attempts < effectiveRockClusters * 6)
        {
            attempts++;
            float x = Random.Range(-70f, 70f);
            float z = Random.Range(-70f, 70f);

            // Keep rocks clear of player spawn on road and house yards
            if (Vector2.Distance(new Vector2(x, z), new Vector2(-56f, -72f)) < 8f) continue;

            if (!TrySampleGrassGround(x, z, housePositions, 8.2f, out RaycastHit hit))
                continue;

            int subRocks = Random.value < 0.45f ? 2 : 1;
            for (int r = 0; r < subRocks; r++)
            {
                Vector3 offset = r == 0 ? Vector3.zero : new Vector3(Random.Range(-1.1f, 1.1f), -0.08f, Random.Range(-1.1f, 1.1f));
                Vector3 pos = hit.point + offset - Vector3.up * 0.08f;
                Quaternion rot = Quaternion.Euler(Random.Range(-14f, 14f), Random.Range(0f, 360f), Random.Range(-14f, 14f));
                float scaleBase = Random.Range(rockScaleRange.x, rockScaleRange.y) * (r == 0 ? 1f : 0.58f);
                Vector3 scale = new Vector3(
                    scaleBase * Random.Range(0.85f, 1.30f),
                    scaleBase * Random.Range(0.55f, 0.95f),
                    scaleBase * Random.Range(0.85f, 1.25f)
                );

                combines.Add(new CombineInstance
                {
                    mesh = baseRockMesh,
                    transform = Matrix4x4.TRS(pos, rot, scale)
                });
            }

            spawned++;
        }

        if (combines.Count > 0)
        {
            Mesh combinedRocks = new Mesh { name = "Level94_CombinedRocks" };
            combinedRocks.CombineMeshes(combines.ToArray(), true, true);
            combinedRocks.RecalculateNormals();
            combinedRocks.RecalculateBounds();

            MeshFilter mf = rocksGroup.AddComponent<MeshFilter>();
            mf.sharedMesh = combinedRocks;

            MeshRenderer mr = rocksGroup.AddComponent<MeshRenderer>();
            mr.sharedMaterial = rockMat;
            mr.shadowCastingMode = PlatformUtils.IsMobile ? ShadowCastingMode.Off : ShadowCastingMode.On;
            mr.receiveShadows = true;
        }
    }

    private bool TrySampleGrassGround(float x, float z, List<Vector3> housePositions, float minHouseDist, out RaycastHit validHit)
    {
        validHit = default;

        for (int i = 0; i < housePositions.Count; i++)
        {
            Vector3 hp = housePositions[i];
            if (Vector2.Distance(new Vector2(x, z), new Vector2(hp.x, hp.z)) < minHouseDist)
                return false;
        }

        Ray ray = new Ray(new Vector3(x, 85f, z), Vector3.down);
        if (!Physics.Raycast(ray, out RaycastHit hit, 160f, ~0, QueryTriggerInteraction.Ignore))
            return false;

        string hitName = hit.collider.name.ToLowerInvariant();
        // Avoid road (Object_14), houses, fences, or water towers
        if (hitName.Contains("14") || hitName.Contains("road") || hitName.Contains("house") ||
            hitName.Contains("retopo") || hitName.Contains("fence") || hitName.Contains("porch"))
            return false;

        if (Vector3.Angle(hit.normal, Vector3.up) > 32f)
            return false;

        validHit = hit;
        return true;
    }

    private Mesh BuildLowPolyRockMesh()
    {
        // Build a lightweight 42-vertex subdivided icosahedron boulder (~12x fewer verts than Unity's Sphere primitive)
        float t = (1f + Mathf.Sqrt(5f)) * 0.5f;
        List<Vector3> verts = new List<Vector3>(42)
        {
            new Vector3(-1,  t,  0).normalized, new Vector3( 1,  t,  0).normalized,
            new Vector3(-1, -t,  0).normalized, new Vector3( 1, -t,  0).normalized,
            new Vector3( 0, -1,  t).normalized, new Vector3( 0,  1,  t).normalized,
            new Vector3( 0, -1, -t).normalized, new Vector3( 0,  1, -t).normalized,
            new Vector3( t,  0, -1).normalized, new Vector3( t,  0,  1).normalized,
            new Vector3(-t,  0, -1).normalized, new Vector3(-t,  0,  1).normalized
        };

        int[] baseTris =
        {
            0,11,5,  0,5,1,  0,1,7,  0,7,10,  0,10,11,
            1,5,9,   5,11,4, 11,10,2, 10,7,6,  7,1,8,
            3,9,4,   3,4,2,  3,2,6,  3,6,8,   3,8,9,
            4,9,5,   2,4,11, 6,2,10, 8,6,7,   9,8,1
        };

        Dictionary<long, int> midpointCache = new Dictionary<long, int>(60);
        int GetMidpoint(int i1, int i2)
        {
            long key = i1 < i2 ? (((long)i1 << 32) | (uint)i2) : (((long)i2 << 32) | (uint)i1);
            if (midpointCache.TryGetValue(key, out int existing)) return existing;
            Vector3 mid = ((verts[i1] + verts[i2]) * 0.5f).normalized;
            int idx = verts.Count;
            verts.Add(mid);
            midpointCache[key] = idx;
            return idx;
        }

        List<int> subTris = new List<int>(80 * 3);
        for (int i = 0; i < baseTris.Length; i += 3)
        {
            int a = baseTris[i], b = baseTris[i + 1], c = baseTris[i + 2];
            int ab = GetMidpoint(a, b);
            int bc = GetMidpoint(b, c);
            int ca = GetMidpoint(c, a);
            subTris.Add(a); subTris.Add(ab); subTris.Add(ca);
            subTris.Add(b); subTris.Add(bc); subTris.Add(ab);
            subTris.Add(c); subTris.Add(ca); subTris.Add(bc);
            subTris.Add(ab); subTris.Add(bc); subTris.Add(ca);
        }

        for (int i = 0; i < verts.Count; i++)
        {
            Vector3 v = verts[i];
            float n = Mathf.PerlinNoise(v.x * 2.4f + 4.1f, v.z * 2.4f + 7.3f);
            float n2 = Mathf.PerlinNoise(v.y * 2.8f + 1.9f, v.x * 2.8f + 3.7f);
            float scale = 0.72f + 0.36f * n + 0.18f * n2;
            v *= scale;
            if (v.y < 0f) v.y *= 0.45f;
            verts[i] = v;
        }

        Mesh rock = new Mesh { name = "ProceduralBoulder" };
        rock.SetVertices(verts);
        rock.SetTriangles(subTris, 0);
        rock.RecalculateNormals();
        rock.RecalculateBounds();
        return rock;
    }
}
