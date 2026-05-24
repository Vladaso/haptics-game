using UnityEditor;
using UnityEngine;

public static class HapticPlayerSetup
{
    private static readonly string[] PlayerPrefabPaths =
    {
        "Assets/Prefabs/Player/PlayerYBot.prefab",
        "Assets/Prefabs/Player/PlayerRemy.prefab",
    };

    [MenuItem("Tools/Haptics/Add Haptic Components To Player Prefabs")]
    public static void AddToPlayers()
    {
        int modifiedCount = 0;
        foreach (var path in PlayerPrefabPaths)
        {
            var root = PrefabUtility.LoadPrefabContents(path);
            if (root == null) continue;

            bool changed = false;
            changed |= Ensure<PlayerHealth>(root);
            changed |= Ensure<HealthHeartbeatDriver>(root);
            changed |= Ensure<StareSense>(root);
            changed |= Ensure<DaredevilPing>(root);

            if (root.GetComponent<PlayerFootsteps>() != null)
                changed |= Ensure<FootstepHaptic>(root);
            else
                Debug.LogWarning($"[Haptics] {path} has no PlayerFootsteps — skipped FootstepHaptic.");

            if (changed)
            {
                PrefabUtility.SaveAsPrefabAsset(root, path);
                modifiedCount++;
                Debug.Log($"[Haptics] Added haptic components to {path}.");
            }

            PrefabUtility.UnloadPrefabContents(root);
        }

        EditorUtility.DisplayDialog("Haptic Player Setup",
            modifiedCount > 0
                ? $"Updated {modifiedCount} player prefab(s) with haptic components."
                : "Player prefabs already had the haptic components.",
            "OK");
    }

    private static bool Ensure<T>(GameObject go) where T : Component
    {
        if (go.GetComponent<T>() != null) return false;
        go.AddComponent<T>();
        return true;
    }
}
