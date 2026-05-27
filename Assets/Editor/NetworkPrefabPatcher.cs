#if UNITY_EDITOR
using FishNet.Component.Transforming;
using FishNet.Object;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class NetworkPrefabPatcher
{
    static NetworkPrefabPatcher()
    {
        EditorApplication.delayCall += PatchAnimalPrefabs;
    }

    private static void PatchAnimalPrefabs()
    {
        string[] paths =
        {
            "Assets/External/ithappy/Animals_FREE/Prefabs/Chicken_001.prefab",
            "Assets/External/ithappy/Animals_FREE/Prefabs/Deer_001.prefab",
            "Assets/External/ithappy/Animals_FREE/Prefabs/Dog_001.prefab",
            "Assets/External/ithappy/Animals_FREE/Prefabs/Horse_001.prefab",
            "Assets/External/ithappy/Animals_FREE/Prefabs/Tiger_001.prefab",
        };

        bool anyChanged = false;
        foreach (string path in paths)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
                continue;

            using (PrefabUtility.EditPrefabContentsScope scope = new PrefabUtility.EditPrefabContentsScope(path))
            {
                GameObject root = scope.prefabContentsRoot;
                bool changed = false;

                if (root.GetComponent<NetworkObject>() == null)
                {
                    root.AddComponent<NetworkObject>();
                    changed = true;
                }
                if (root.GetComponent<NetworkTransform>() == null)
                {
                    root.AddComponent<NetworkTransform>();
                    changed = true;
                }

                if (changed)
                {
                    Debug.Log($"[NetworkPrefabPatcher] Patched {path}");
                    anyChanged = true;
                }
            }
        }

        if (anyChanged)
            AssetDatabase.SaveAssets();
    }
}
#endif
