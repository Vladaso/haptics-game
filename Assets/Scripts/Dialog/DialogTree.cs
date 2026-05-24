using System;
using System.Collections.Generic;
using UnityEngine;

public enum DialogActionType
{
    None         = 0,
    GiveQuest    = 1,
    CompleteQuest = 2,
    EndDialog    = 3,
}

[Serializable]
public class DialogChoice
{
    [Tooltip("Button label shown to the player, e.g. \"Accept\".")]
    public string label = "Continue";

    [Tooltip("Index of the next node to show. -1 = end the dialog.")]
    public int nextNodeIndex = -1;

    [Tooltip("Optional action triggered when this choice is picked.")]
    public DialogActionType action = DialogActionType.None;

    [Tooltip("Quest reference used by GiveQuest / CompleteQuest actions.")]
    public Quest actionQuest;
}

[Serializable]
public class DialogNode
{
    [TextArea(2, 6)]
    [Tooltip("What the NPC says on this node.")]
    public string text;

    [Tooltip("Player choices. Leave empty for a single auto-continue \"...\" button to the next node.")]
    public List<DialogChoice> choices = new();
}

[CreateAssetMenu(fileName = "NewDialog", menuName = "Haptics/Dialog Tree", order = 11)]
public class DialogTree : ScriptableObject
{
    [Tooltip("Nodes in display order. The first node (index 0) is the entry point.")]
    public List<DialogNode> nodes = new();

    public bool IsValid => nodes != null && nodes.Count > 0;
}
