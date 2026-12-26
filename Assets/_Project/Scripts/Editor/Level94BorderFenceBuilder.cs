#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

/// <summary>
/// Builds a complete perimeter fence enclosing the village in LEVEL 94:
/// - Connects South (front boundary), West (left hillside), North (back ridge behind houses & water tower), and East (right flank).
/// - Conforms smoothly to ground topography using Raycast sampling.
/// - Calculates pitch and yaw rotations along slopes to prevent gaps or floating posts.
/// - Adds continuous 40-meter tall invisible perimeter boundary walls and solid 5m fence colliders
///   guaranteeing the player cannot jump over, crawl under, or pass through the village perimeter.
/// - Organizes all perimeter fences neatly under 'LEVEL 94 Border Fences' with sub-groups.
/// </summary>
public static class Level94BorderFenceBuilder
{
    private const string FenceGlbPath = "Assets/_Project/Art/Level94/Fences.glb";
    public const float FenceScale = 0.0125f;
    public const float SegmentLength = 2.495f;
    public const float PivotBottomOffset = 0.90f; // Pivot height above ground so posts sit slightly embedded

    public const float MinX = -83.01f;
    public const float MaxX = 74.20f;
    public const float MinZ = -78.16f;
    public const float MaxZ = 105.0f;

    [MenuItem("Tools/Backrooms/Scene Setup/Level 94/3. Build Perimeter Border Fences Around Village", priority = 3)]
    public static void BuildBorderFences()
    {
        Scene currentScene = SceneManager.GetActiveScene();

        // 1. Load fence model
        GameObject fencePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(FenceGlbPath);
        if (fencePrefab == null)
        {
            EditorUtility.DisplayDialog("Fence Missing", $"Could not find fence model at {FenceGlbPath}!", "OK");
            return;
        }

        // 2. Clean up any duplicated fences under House_Exit_Target (from earlier manual placement)
        GameObject exitHouse = GameObject.Find("House_Exit_Target");
        if (exitHouse != null)
        {
            List<GameObject> toDestroy = new List<GameObject>();
            foreach (Transform child in exitHouse.transform)
            {
                if (child.name.StartsWith("Fence_10_L ("))
                {
                    toDestroy.Add(child.gameObject);
                }
            }
            foreach (var go in toDestroy)
            {
                Undo.DestroyObjectImmediate(go);
            }
            if (toDestroy.Count > 0)
            {
                Debug.Log($"[Border Fences] Cleaned up {toDestroy.Count} legacy duplicate fences under House_Exit_Target.");
            }
        }

        // 3. Remove old / inactive LEVEL 94 Border Fences container
        GameObject existingContainer = GameObject.Find("LEVEL 94 Border Fences");
        if (existingContainer == null)
        {
            foreach (var r in currentScene.GetRootGameObjects())
            {
                if (r.name == "LEVEL 94 Border Fences")
                {
                    existingContainer = r;
                    break;
                }
            }
        }
        if (existingContainer != null)
        {
            Undo.DestroyObjectImmediate(existingContainer);
        }

        // 4. Create fresh, active container
        GameObject borderContainer = new GameObject("LEVEL 94 Border Fences");
        Undo.RegisterCreatedObjectUndo(borderContainer, "Build Perimeter Border Fences Around Village");

        GameObject southGroup = new GameObject("South_Fences (Front)");
        southGroup.transform.SetParent(borderContainer.transform, false);

        GameObject westGroup = new GameObject("West_Fences (Left Hill)");
        westGroup.transform.SetParent(borderContainer.transform, false);

        GameObject northGroup = new GameObject("North_Fences (Back Ridge)");
        northGroup.transform.SetParent(borderContainer.transform, false);

        GameObject eastGroup = new GameObject("East_Fences (Right Flank)");
        eastGroup.transform.SetParent(borderContainer.transform, false);

        int totalFences = 0;

        // Ground height helper via Physics Raycast
        float GetGroundHeight(float x, float z)
        {
            if (Physics.Raycast(new Vector3(x, 150f, z), Vector3.down, out RaycastHit hit, 300f))
            {
                return hit.point.y;
            }
            return 0f;
        }

        // Helper to spawn a segment aligned between two ground points
        void SpawnSegment(Vector3 p0, Vector3 p1, Transform parent, string prefix, int index)
        {
            Vector3 tangent = (p1 - p0).normalized;
            Vector3 normalFlat = new Vector3(-tangent.z, 0f, tangent.x).normalized;
            Vector3 binormal = Vector3.Cross(normalFlat, tangent).normalized;
            if (binormal.y < 0)
            {
                normalFlat = -normalFlat;
                binormal = Vector3.Cross(normalFlat, tangent).normalized;
            }

            var matrix = new Matrix4x4();
            matrix.SetColumn(0, new Vector4(tangent.x, tangent.y, tangent.z, 0));
            matrix.SetColumn(1, new Vector4(binormal.x, binormal.y, binormal.z, 0));
            matrix.SetColumn(2, new Vector4(normalFlat.x, normalFlat.y, normalFlat.z, 0));
            matrix.SetColumn(3, new Vector4(0, 0, 0, 1));
            Quaternion rot = matrix.rotation;

            Vector3 midGround = (p0 + p1) * 0.5f;
            Vector3 spawnPos = midGround + rot * new Vector3(0f, PivotBottomOffset, 0f);

            GameObject fence = (GameObject)PrefabUtility.InstantiatePrefab(fencePrefab);
            fence.name = $"{prefix}_{index + 1}";
            fence.transform.SetParent(parent, false);
            fence.transform.localScale = Vector3.one * FenceScale;
            fence.transform.rotation = rot;
            fence.transform.position = spawnPos;

            // Add solid 5-meter tall BoxCollider on each individual segment
            BoxCollider col = fence.GetComponent<BoxCollider>();
            if (col == null) col = fence.AddComponent<BoxCollider>();
            col.size = new Vector3(250f, 400f, 30f);
            col.center = new Vector3(0f, 100f, 0f);

            totalFences++;
        }

        // Side 1: South Edge (Front line, minZ, along X from MinX to MaxX)
        int southSteps = Mathf.RoundToInt((MaxX - MinX) / SegmentLength);
        float southStepX = (MaxX - MinX) / southSteps;
        for (int i = 0; i < southSteps; i++)
        {
            float x0 = MinX + i * southStepX;
            float x1 = MinX + (i + 1) * southStepX;
            Vector3 p0 = new Vector3(x0, GetGroundHeight(x0, MinZ), MinZ);
            Vector3 p1 = new Vector3(x1, GetGroundHeight(x1, MinZ), MinZ);
            SpawnSegment(p0, p1, southGroup.transform, "Fence_South", i);
        }

        // Side 2: West Edge (Left Hill, minX, along Z from MinZ to MaxZ)
        int westSteps = Mathf.RoundToInt((MaxZ - MinZ) / SegmentLength);
        float westStepZ = (MaxZ - MinZ) / westSteps;
        for (int i = 0; i < westSteps; i++)
        {
            float z0 = MinZ + i * westStepZ;
            float z1 = MinZ + (i + 1) * westStepZ;
            Vector3 p0 = new Vector3(MinX, GetGroundHeight(MinX, z0), z0);
            Vector3 p1 = new Vector3(MinX, GetGroundHeight(MinX, z1), z1);
            SpawnSegment(p0, p1, westGroup.transform, "Fence_West", i);
        }

        // Side 3: North Edge (Back Ridge, maxZ, along X from MinX to MaxX)
        int northSteps = Mathf.RoundToInt((MaxX - MinX) / SegmentLength);
        float northStepX = (MaxX - MinX) / northSteps;
        for (int i = 0; i < northSteps; i++)
        {
            float x0 = MinX + i * northStepX;
            float x1 = MinX + (i + 1) * northStepX;
            Vector3 p0 = new Vector3(x0, GetGroundHeight(x0, MaxZ), MaxZ);
            Vector3 p1 = new Vector3(x1, GetGroundHeight(x1, MaxZ), MaxZ);
            SpawnSegment(p0, p1, northGroup.transform, "Fence_North", i);
        }

        // Side 4: East Edge (Right Flank, maxX, along Z from MaxZ down to MinZ)
        int eastSteps = Mathf.RoundToInt((MaxZ - MinZ) / SegmentLength);
        float eastStepZ = (MaxZ - MinZ) / eastSteps;
        for (int i = 0; i < eastSteps; i++)
        {
            float z0 = MaxZ - i * eastStepZ;
            float z1 = MaxZ - (i + 1) * eastStepZ;
            Vector3 p0 = new Vector3(MaxX, GetGroundHeight(MaxX, z0), z0);
            Vector3 p1 = new Vector3(MaxX, GetGroundHeight(MaxX, z1), z1);
            SpawnSegment(p0, p1, eastGroup.transform, "Fence_East", i);
        }

        // 5. Continuous 40m Tall Invisible Barrier Walls to completely prevent player passing or jumping
        GameObject boundsParent = new GameObject("Boundary_Colliders");
        boundsParent.transform.SetParent(borderContainer.transform, false);

        float wallThickness = 1.5f;
        float wallHeight = 40.0f;
        float lengthX = (MaxX - MinX) + wallThickness * 2f;
        float lengthZ = (MaxZ - MinZ) + wallThickness * 2f;

        void CreateBoundaryWall(string wallName, Vector3 center, Vector3 size)
        {
            GameObject wall = new GameObject($"Boundary_Wall_{wallName}");
            wall.transform.SetParent(boundsParent.transform, false);
            wall.transform.position = center;
            BoxCollider box = wall.AddComponent<BoxCollider>();
            box.size = size;

            NavMeshObstacle obstacle = wall.AddComponent<NavMeshObstacle>();
            obstacle.shape = NavMeshObstacleShape.Box;
            obstacle.center = box.center;
            obstacle.size = size;
            obstacle.carving = true;
            obstacle.carveOnlyStationary = true;
        }

        CreateBoundaryWall("South", new Vector3((MinX + MaxX) * 0.5f, 18.0f, MinZ), new Vector3(lengthX, wallHeight, wallThickness));
        CreateBoundaryWall("North", new Vector3((MinX + MaxX) * 0.5f, 22.0f, MaxZ), new Vector3(lengthX, wallHeight, wallThickness));
        CreateBoundaryWall("West", new Vector3(MinX, 20.0f, (MinZ + MaxZ) * 0.5f), new Vector3(wallThickness, wallHeight, lengthZ));
        CreateBoundaryWall("East", new Vector3(MaxX, 20.0f, (MinZ + MaxZ) * 0.5f), new Vector3(wallThickness, wallHeight, lengthZ));

        EditorSceneManager.MarkSceneDirty(currentScene);
        EditorSceneManager.SaveScene(currentScene);

        Debug.Log($"<color=#00FF88><b>[Border Fences]</b></color> Successfully created {totalFences} fences and 4 impassable boundary barrier walls enclosing LEVEL 94 village!");
    }
}
#endif
