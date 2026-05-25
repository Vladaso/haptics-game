#if UNITY_EDITOR
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

public static class EcologyNavMeshBakeUtility
{
    private const string SurfaceName = "Animal Ecology NavMesh Surface";

    [MenuItem("Tools/Ecology/Rebuild Animal NavMesh")]
    public static void RebuildAnimalNavMesh()
    {
        NavMeshSurface surface = FindOrCreateSurface();
        Bounds bounds = CalculateSceneBounds();

        surface.collectObjects = CollectObjects.Volume;
        surface.center = surface.transform.InverseTransformPoint(bounds.center);
        surface.size = bounds.size + new Vector3(14f, 24f, 14f);
        surface.layerMask = ~0;
        surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
        surface.ignoreNavMeshAgent = true;
        surface.ignoreNavMeshObstacle = false;
        surface.overrideTileSize = true;
        surface.tileSize = 128;
        surface.overrideVoxelSize = true;
        surface.voxelSize = 0.28f;
        surface.minRegionArea = 3f;
        surface.buildHeightMesh = false;

        surface.BuildNavMesh();
        Selection.activeGameObject = surface.gameObject;
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());

        Debug.Log("Rebuilt animal ecology NavMesh. If the generated surface is noisy, mark foliage-only objects as non-navigation or move them to an ignored layer.");
    }

    private static NavMeshSurface FindOrCreateSurface()
    {
        NavMeshSurface[] surfaces = Object.FindObjectsByType<NavMeshSurface>(FindObjectsSortMode.None);
        for (int i = 0; i < surfaces.Length; i++)
        {
            if (surfaces[i] != null && surfaces[i].name == SurfaceName)
                return surfaces[i];
        }

        GameObject go = new GameObject(SurfaceName);
        return go.AddComponent<NavMeshSurface>();
    }

    private static Bounds CalculateSceneBounds()
    {
        Renderer[] renderers = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None);
        Bounds bounds = new(Vector3.zero, new Vector3(120f, 50f, 120f));
        bool initialized = false;

        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];
            if (renderer == null || !renderer.enabled || ShouldIgnore(renderer.gameObject))
                continue;

            if (!initialized)
            {
                bounds = renderer.bounds;
                initialized = true;
            }
            else
            {
                bounds.Encapsulate(renderer.bounds);
            }
        }

        if (!initialized)
            return bounds;

        bounds.Expand(new Vector3(8f, 8f, 8f));
        return bounds;
    }

    private static bool ShouldIgnore(GameObject go)
    {
        string name = go.name.ToLowerInvariant();
        return name.Contains("camera")
            || name.Contains("canvas")
            || name.Contains("ui")
            || name.Contains("fishnet")
            || name.Contains("animal ecology")
            || name.Contains("resonance surveyor");
    }
}
#endif
