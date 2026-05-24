using UnityEngine;

[CreateAssetMenu(fileName = "NewQuest", menuName = "Haptics/Quest", order = 10)]
public class Quest : ScriptableObject
{
    [Tooltip("Stable identifier (e.g. 'quest_wood'). Used by save data later.")]
    public string id;

    [Tooltip("Display name shown in the Quest log.")]
    public string title;

    [TextArea(3, 8)]
    [Tooltip("Description shown in the Quest log detail pane.")]
    public string description;

    [Min(1)]
    [Tooltip("How many collectables / objectives are needed before the quest auto-completes. Use 1 for non-collection quests.")]
    public int targetCount = 1;
}
