using System;
using System.Collections.Generic;
using UnityEngine;

// Per-client local quest state. Quest networking is on the todo list — when added,
// state should be authoritative on the server and synced via FishNet observers.
public class QuestManager : MonoBehaviour
{
    public static QuestManager Instance { get; private set; }

    // Fires on any state change (started / progress / completed). Use for live UI refresh.
    public static event Action QuestStateChanged;

    // Fires once when a specific quest transitions to Completed.
    // Subscribe to this from gameplay scripts to react to completion (rewards, unlocks, etc.).
    public static event Action<Quest> QuestCompleted;

    private readonly Dictionary<Quest, QuestStatus> _states = new();
    private readonly Dictionary<Quest, int>         _progress = new();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
        QuestStateChanged = null;
        QuestCompleted = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void EnsureInstance()
    {
        if (Instance != null) return;
        var go = new GameObject("QuestManager");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<QuestManager>();
    }

    public QuestStatus GetStatus(Quest quest)
    {
        if (quest == null) return QuestStatus.NotStarted;
        return _states.TryGetValue(quest, out var s) ? s : QuestStatus.NotStarted;
    }

    public bool Has(Quest quest) => GetStatus(quest) != QuestStatus.NotStarted;

    public int GetProgress(Quest quest) =>
        quest == null ? 0 : (_progress.TryGetValue(quest, out var p) ? p : 0);

    public int GetTarget(Quest quest) =>
        quest == null ? 0 : Mathf.Max(1, quest.targetCount);

    public bool StartQuest(Quest quest)
    {
        if (quest == null) return false;
        if (GetStatus(quest) != QuestStatus.NotStarted) return false;

        _states[quest]   = QuestStatus.Active;
        _progress[quest] = 0;
        Debug.Log($"[QuestManager] Started: {quest.title} (target {GetTarget(quest)})");
        QuestStateChanged?.Invoke();
        return true;
    }

    // Returns true if progress was actually added. Triggers auto-completion when target is reached.
    public bool AddProgress(Quest quest, int amount = 1)
    {
        if (quest == null || amount <= 0) return false;
        if (GetStatus(quest) != QuestStatus.Active) return false;

        int target  = GetTarget(quest);
        int current = GetProgress(quest);
        int next    = Mathf.Min(target, current + amount);
        if (next == current) return false;

        _progress[quest] = next;
        Debug.Log($"[QuestManager] {quest.title}: {next}/{target}");
        QuestStateChanged?.Invoke();

        if (next >= target) CompleteQuest(quest);
        return true;
    }

    public bool CompleteQuest(Quest quest)
    {
        if (quest == null) return false;
        if (GetStatus(quest) == QuestStatus.Completed) return false;

        _states[quest]   = QuestStatus.Completed;
        _progress[quest] = GetTarget(quest);
        Debug.Log($"[QuestManager] Completed: {quest.title}");
        QuestStateChanged?.Invoke();
        QuestCompleted?.Invoke(quest);
        return true;
    }

    public IEnumerable<Quest> GetByStatus(QuestStatus status)
    {
        foreach (var kvp in _states)
            if (kvp.Value == status)
                yield return kvp.Key;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }
}
