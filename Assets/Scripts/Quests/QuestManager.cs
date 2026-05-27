using System;
using System.Collections.Generic;
using UnityEngine;

// Quest state. In single-player / no-network it is applied locally. In a networked
// session it is fully shared: every mutation is routed to the server (the authority)
// through QuestNetworkSync, which validates it and broadcasts the resulting state to
// all clients. Each client then applies that state here and fires the same events, so
// everyone sees identical quest progress and completion.
public class QuestManager : MonoBehaviour
{
    public static QuestManager Instance { get; private set; }

    // Fires on any state change (started / progress / completed). Use for live UI refresh.
    public static event Action QuestStateChanged;

    // Fires once when a specific quest transitions to Completed.
    // Subscribe to this from gameplay scripts to react to completion (rewards, unlocks, etc.).
    public static event Action<Quest> QuestCompleted;

    // Set by QuestNetworkSync while a networked session is active. When present and the
    // network is up, mutations are routed through it instead of being applied locally.
    internal static QuestNetworkSync Net;

    private readonly Dictionary<Quest, QuestStatus> _states = new();
    private readonly Dictionary<Quest, int>         _progress = new();

    private bool Networked => Net != null && Net.NetworkActive;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
        QuestStateChanged = null;
        QuestCompleted = null;
        Net = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void EnsureInstance()
    {
        if (Instance != null) return;
        var go = new GameObject("QuestManager");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<QuestManager>();
    }

    // ── Reads (always served from local synced state) ────────────────────────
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

    public IEnumerable<Quest> GetByStatus(QuestStatus status)
    {
        foreach (var kvp in _states)
            if (kvp.Value == status)
                yield return kvp.Key;
    }

    // ── Mutations (routed to server when networked) ──────────────────────────
    public bool StartQuest(Quest quest)
    {
        if (quest == null) return false;
        if (Networked) { Net.RequestStart(quest); return true; }
        return StartLocal(quest);
    }

    public bool AddProgress(Quest quest, int amount = 1)
    {
        if (quest == null || amount <= 0) return false;
        if (Networked) { Net.RequestProgress(quest, amount); return true; }
        return AddProgressLocal(quest, amount);
    }

    public bool CompleteQuest(Quest quest)
    {
        if (quest == null) return false;
        if (Networked) { Net.RequestComplete(quest); return true; }
        return CompleteLocal(quest);
    }

    // ── Local application (single-player / no network) ───────────────────────
    private bool StartLocal(Quest quest)
    {
        if (GetStatus(quest) != QuestStatus.NotStarted) return false;

        _states[quest]   = QuestStatus.Active;
        _progress[quest] = 0;
        Debug.Log($"[QuestManager] Started: {quest.title} (target {GetTarget(quest)})");
        QuestStateChanged?.Invoke();
        return true;
    }

    private bool AddProgressLocal(Quest quest, int amount)
    {
        if (GetStatus(quest) != QuestStatus.Active) return false;

        int target  = GetTarget(quest);
        int current = GetProgress(quest);
        int next    = Mathf.Min(target, current + amount);
        if (next == current) return false;

        _progress[quest] = next;
        Debug.Log($"[QuestManager] {quest.title}: {next}/{target}");
        QuestStateChanged?.Invoke();

        if (next >= target) CompleteLocal(quest);
        return true;
    }

    private bool CompleteLocal(Quest quest)
    {
        if (GetStatus(quest) == QuestStatus.Completed) return false;
        OutlineQuestItem outlineQuestItem = GameObject.Find("OutlineQuestScript").GetComponent<OutlineQuestItem>();
        outlineQuestItem.RemoveOutlineObjects(quest);
        _states[quest]   = QuestStatus.Completed;
        _progress[quest] = GetTarget(quest);
        Debug.Log($"[QuestManager] Completed: {quest.title}");
        QuestStateChanged?.Invoke();
        QuestCompleted?.Invoke(quest);
        return true;
    }

    // ── Authoritative state pushed from the server (networked) ───────────────
    // Called on every client by QuestNetworkSync when it receives a state broadcast.
    // It never re-broadcasts; it only updates local state and fires the events the UI
    // and gameplay listen to. `fireCompleted` is false for join snapshots so a new
    // player doesn't replay every "Quest Completed!" toast.
    internal void ApplyNetworkState(Quest quest, QuestStatus status, int progress, bool fireCompleted)
    {
        if (quest == null) return;

        bool wasCompleted = GetStatus(quest) == QuestStatus.Completed;

        _states[quest]   = status;
        _progress[quest] = Mathf.Clamp(progress, 0, GetTarget(quest));
        QuestStateChanged?.Invoke();

        if (fireCompleted && status == QuestStatus.Completed && !wasCompleted)
            QuestCompleted?.Invoke(quest);
    }

    // Wipe all quest state so a fresh session (e.g. after returning to the menu and
    // playing again) doesn't start with everything already completed. The QuestManager
    // is DontDestroyOnLoad, so it survives scene changes within one play session.
    public void ResetForNewGame()
    {
        _states.Clear();
        _progress.Clear();
        QuestStateChanged?.Invoke();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }
}
