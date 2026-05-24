#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Editor utility for stripping unused assets from the GanzSe Modular Character Pack
// after the NPC looks have been baked.
//
// Workflow:
//   1) Bake NPCs (existing  Tools → Haptics → Bake Random Looks for All NPCs)
//   2) Tools → Haptics → GanzSe Cleanup → 1. Unpack NPC Prefab Instances
//   3) Tools → Haptics → GanzSe Cleanup → 2. Find Unused Assets (Dry Run)
//   4) Review the Console list
//   5) Tools → Haptics → GanzSe Cleanup → 3. Delete Unused Assets
//
// **Commit to git before step 3.** This deletes files irreversibly.
public static class GanzSeAssetCleaner
{
    private const string PackRoot = "Assets/URP GanzSe Free Modular Character Pack";

    // ── Step 1 ──────────────────────────────────────────────────────────────
    [MenuItem("Tools/Haptics/GanzSe Cleanup/1. Unpack NPC Prefab Instances")]
    public static void UnpackNpcInstances()
    {
        var npcs = Object.FindObjectsOfType<Npc>();
        if (npcs.Length == 0)
        {
            EditorUtility.DisplayDialog(
                "No NPCs",
                "No GameObjects with an Npc component found in the active scene.\n\nOpen MainScene first.",
                "OK");
            return;
        }

        if (!EditorUtility.DisplayDialog(
                "Unpack NPC Prefab Instances",
                $"This will fully unpack {npcs.Length} NPC GameObject(s), disconnecting them from the source GanzSe Modular Character prefab.\n\n" +
                "After this, the scene won't pull in the whole pack through prefab dependencies — that's what makes the next step able to find unused assets.\n\n" +
                "Continue?",
                "Unpack", "Cancel"))
            return;

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Unpack NPC Prefab Instances");

        int unpacked = 0;
        foreach (var npc in npcs)
        {
            var root = PrefabUtility.GetOutermostPrefabInstanceRoot(npc.gameObject);
            if (root != null)
            {
                PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.Completely, InteractionMode.UserAction);
                unpacked++;
            }
        }

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log($"[GanzSeAssetCleaner] Unpacked {unpacked} NPC instance(s). Save the scene (Cmd+S) to persist before running step 2.");
    }

    // ── Step 2 ──────────────────────────────────────────────────────────────
    [MenuItem("Tools/Haptics/GanzSe Cleanup/2. Find Unused Assets (Dry Run)")]
    public static void FindUnused() => RunReport(deleteAfter: false);

    // ── Step 3 ──────────────────────────────────────────────────────────────
    [MenuItem("Tools/Haptics/GanzSe Cleanup/3. Delete Unused Assets")]
    public static void DeleteUnused() => RunReport(deleteAfter: true);

    // ── Shared implementation ───────────────────────────────────────────────
    private static void RunReport(bool deleteAfter)
    {
        if (!AssetDatabase.IsValidFolder(PackRoot))
        {
            EditorUtility.DisplayDialog("GanzSe pack not found", $"Expected folder:\n{PackRoot}", "OK");
            return;
        }

        // Save current scene first — its dependencies are what we read.
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.isDirty)
        {
            if (EditorUtility.DisplayDialog(
                    "Save scene first?",
                    "The active scene has unsaved changes. We need to save before computing dependencies, otherwise the report will be wrong.",
                    "Save and Continue", "Cancel"))
            {
                EditorSceneManager.SaveScene(scene);
            }
            else return;
        }

        // All assets inside the pack (skip folders).
        var packAssets = new HashSet<string>(AssetDatabase
            .FindAssets("", new[] { PackRoot })
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(p => !string.IsNullOrEmpty(p) && !AssetDatabase.IsValidFolder(p)));

        // User content = every scene / prefab / SO outside the pack.
        var userContent = new List<string>();
        foreach (var g in AssetDatabase.FindAssets("t:Scene"))
        {
            var p = AssetDatabase.GUIDToAssetPath(g);
            if (!p.StartsWith(PackRoot)) userContent.Add(p);
        }
        foreach (var g in AssetDatabase.FindAssets("t:Prefab"))
        {
            var p = AssetDatabase.GUIDToAssetPath(g);
            if (!p.StartsWith(PackRoot)) userContent.Add(p);
        }
        foreach (var g in AssetDatabase.FindAssets("t:ScriptableObject"))
        {
            var p = AssetDatabase.GUIDToAssetPath(g);
            if (!p.StartsWith(PackRoot)) userContent.Add(p);
        }

        // Used = every dependency of any user content.
        var used = new HashSet<string>();
        for (int i = 0; i < userContent.Count; i++)
        {
            EditorUtility.DisplayProgressBar("Computing dependencies", userContent[i], (float)i / userContent.Count);
            foreach (var d in AssetDatabase.GetDependencies(userContent[i], true))
                used.Add(d);
        }
        EditorUtility.ClearProgressBar();

        var unused = packAssets.Where(a => !used.Contains(a)).OrderBy(a => a).ToList();

        if (unused.Count == 0)
        {
            EditorUtility.DisplayDialog("Nothing to clean", "Every asset in the GanzSe pack is referenced by your scenes/prefabs.", "OK");
            return;
        }

        // Always log the full list so the user can audit.
        Debug.Log($"[GanzSeAssetCleaner] Unused assets ({unused.Count}):\n  " + string.Join("\n  ", unused));

        if (!deleteAfter)
        {
            EditorUtility.DisplayDialog(
                "Dry Run Complete",
                $"Found {unused.Count} unused asset(s). Full list in Console.\n\nReview, then run step 3 to delete.",
                "OK");
            return;
        }

        // Final destructive confirmation.
        if (!EditorUtility.DisplayDialog(
                "DELETE Unused Assets?",
                $"About to permanently delete {unused.Count} asset(s) from the GanzSe pack.\n\n" +
                "This cannot be undone except via source control.\n\n" +
                "If you have NOT committed to git yet, click Cancel.",
                "Delete", "Cancel"))
            return;

        var failures = new List<string>();
        AssetDatabase.StartAssetEditing();
        try
        {
            for (int i = 0; i < unused.Count; i++)
            {
                EditorUtility.DisplayProgressBar("Deleting", unused[i], (float)i / unused.Count);
                if (!AssetDatabase.DeleteAsset(unused[i])) failures.Add(unused[i]);
            }
        }
        finally
        {
            EditorUtility.ClearProgressBar();
            AssetDatabase.StopAssetEditing();
            AssetDatabase.Refresh();
        }

        Debug.Log($"[GanzSeAssetCleaner] Deleted {unused.Count - failures.Count} asset(s). {failures.Count} failure(s).");
        if (failures.Count > 0)
            Debug.LogWarning("[GanzSeAssetCleaner] Failed to delete:\n  " + string.Join("\n  ", failures));
    }
}
#endif
