#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Editor-only utility for picking a random outfit per NPC in the GanzSe modular character pack
// and PERMANENTLY DELETING all unused part siblings. Result: each NPC keeps only the meshes
// it actually uses, no SetActive juggling at runtime.
//
// Use:  Tools -> Haptics -> Bake Random Looks for All NPCs
//       Tools -> Haptics -> Bake Random Look for Selected
public static class NpcAppearanceBaker
{
    private const string ArmorRootName     = "ARMOR PARTS";
    private const string FaceRootName      = "FACE DETAILS PARTS";
    private const string HeadsCategoryName = "HEADS";

    [MenuItem("Tools/Haptics/Bake Random Looks for All NPCs")]
    public static void BakeAll()
    {
        var npcs = Object.FindObjectsOfType<Npc>();
        if (npcs == null || npcs.Length == 0)
        {
            EditorUtility.DisplayDialog(
                "No NPCs Found",
                "No GameObjects with an Npc component were found in the active scene.",
                "OK");
            return;
        }

        if (!EditorUtility.DisplayDialog(
                "Bake Random NPC Looks",
                $"This will pick one random part per category for {npcs.Length} NPC(s) and PERMANENTLY DELETE the unused parts.\n\n" +
                "Use Edit → Undo to revert if you don't like the result.\n\nContinue?",
                "Bake", "Cancel"))
            return;

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Bake Random NPC Looks");
        int group = Undo.GetCurrentGroup();

        int baked = 0;
        foreach (var npc in npcs)
            if (BakeOne(npc.gameObject)) baked++;

        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log($"[NpcAppearanceBaker] Baked random looks on {baked} of {npcs.Length} NPC(s). Use Edit → Undo to revert.");
    }

    [MenuItem("Tools/Haptics/Bake Random Look for Selected")]
    public static void BakeSelected()
    {
        var gos = Selection.gameObjects;
        if (gos == null || gos.Length == 0)
        {
            EditorUtility.DisplayDialog(
                "Nothing Selected",
                "Select one or more NPC GameObjects in the Hierarchy first.",
                "OK");
            return;
        }

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Bake Random Look (Selected)");
        int group = Undo.GetCurrentGroup();

        int count = 0;
        foreach (var go in gos)
            if (BakeOne(go)) count++;

        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log($"[NpcAppearanceBaker] Baked random look on {count} of {gos.Length} GameObject(s).");
    }

    private static bool BakeOne(GameObject npcGo)
    {
        Transform armorRoot = FindChildByName(npcGo.transform, ArmorRootName);
        Transform faceRoot  = FindChildByName(npcGo.transform, FaceRootName);

        if (armorRoot == null && faceRoot == null)
        {
            Debug.LogWarning($"[NpcAppearanceBaker] Skipping '{npcGo.name}': no '{ArmorRootName}' or '{FaceRootName}' found in children. Is this a GanzSe modular character?");
            return false;
        }

        // Different seed per call so re-running on the same NPC gives a new look.
        Npc npc = npcGo.GetComponent<Npc>();
        string seedSource = (npc != null && !string.IsNullOrEmpty(npc.displayName)) ? npc.displayName : npcGo.name;
        int seed = seedSource.GetHashCode() ^ System.Environment.TickCount ^ npcGo.GetInstanceID();
        var rng = new System.Random(seed);

        // 15% wear a helmet (HEADS shown, face details deleted). Otherwise face is shown, HEADS deleted.
        bool wearHelmet = rng.NextDouble() < 0.15;

        if (armorRoot != null)
        {
            // Snapshot category list first so we can mutate during iteration.
            var categories = new List<Transform>(armorRoot.childCount);
            foreach (Transform c in armorRoot) categories.Add(c);

            foreach (Transform category in categories)
            {
                if (!wearHelmet && category.name == HeadsCategoryName)
                {
                    // Delete the whole HEADS category — no helmet on this NPC.
                    Undo.DestroyObjectImmediate(category.gameObject);
                    continue;
                }
                KeepOneRandomChild(category, rng);
            }
        }

        if (faceRoot != null)
        {
            if (wearHelmet)
            {
                // Helmet covers the face — delete the whole face details container.
                Undo.DestroyObjectImmediate(faceRoot.gameObject);
            }
            else
            {
                var categories = new List<Transform>(faceRoot.childCount);
                foreach (Transform c in faceRoot) categories.Add(c);
                foreach (Transform category in categories)
                    KeepOneRandomChild(category, rng);
            }
        }

        return true;
    }

    private static void KeepOneRandomChild(Transform category, System.Random rng)
    {
        if (category == null || category.childCount == 0) return;

        var children = new List<Transform>(category.childCount);
        foreach (Transform c in category) children.Add(c);

        int keepIndex = rng.Next(0, children.Count);
        for (int i = 0; i < children.Count; i++)
        {
            if (i == keepIndex)
            {
                if (!children[i].gameObject.activeSelf) children[i].gameObject.SetActive(true);
                continue;
            }
            Undo.DestroyObjectImmediate(children[i].gameObject);
        }
    }

    private static Transform FindChildByName(Transform root, string targetName)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            if (t.name == targetName) return t;
        return null;
    }
}
#endif
