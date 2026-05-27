using System.Collections.Generic;
using FishNet;
using FishNet.Broadcast;
using FishNet.Connection;
using FishNet.Transporting;
using UnityEngine;

// ── Broadcast payloads ───────────────────────────────────────────────────────
// Client → server: "please apply this mutation".
public struct QuestRequestBroadcast : IBroadcast
{
    public string questId;
    public byte   op;      // 0 = start, 1 = add progress, 2 = complete
    public int    amount;  // used by op 1
}

// Server → client: "this is the authoritative state of one quest".
public struct QuestStateBroadcast : IBroadcast
{
    public string questId;
    public byte   status;        // QuestStatus
    public int    progress;
    public bool   completedNow;   // true only on the NotComplete → Complete transition
}

// Client → server on join: "send me everything".
public struct QuestSnapshotRequestBroadcast : IBroadcast
{
    public byte version;
}

// Server → one client: full state, applied without firing completion toasts.
public struct QuestSnapshotBroadcast : IBroadcast
{
    public string[] questIds;
    public byte[]   statuses;
    public int[]    progresses;
}

// Bridges QuestManager mutations across the network. The server owns the authoritative
// quest state; clients send requests and apply whatever the server broadcasts back.
// Scene-scoped (recreated per MainScene) so its broadcast handlers unregister cleanly
// when the scene unloads. Quests are referenced by asset name, resolved on every peer
// from the NPCs in the (identical) scene.
public class QuestNetworkSync : MonoBehaviour
{
    public static QuestNetworkSync Instance { get; private set; }

    public bool NetworkActive => InstanceFinder.IsServerStarted || InstanceFinder.IsClientStarted;

    // Server-only authoritative state, keyed by quest id.
    private readonly Dictionary<string, (QuestStatus status, int progress)> _authority = new();

    // questId → Quest, lazily built from the scene's NPCs.
    private readonly Dictionary<string, Quest> _registry = new();

    private bool _subscribed;
    private bool _serverRegistered;
    private bool _clientRegistered;

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        QuestManager.Net = this;
    }

    private void Start()
    {
        // Subscribe after all scene Awakes so InstanceFinder managers are resolved.
        var sm = InstanceFinder.ServerManager;
        var cm = InstanceFinder.ClientManager;
        if (sm != null) sm.OnServerConnectionState += OnServerConnectionState;
        if (cm != null) cm.OnClientConnectionState += OnClientConnectionState;
        _subscribed = true;

        // The network may already be running by the time we spawn.
        if (InstanceFinder.IsServerStarted) RegisterServer();
        if (InstanceFinder.IsClientStarted) { RegisterClient(); RequestSnapshot(); }
    }

    private void OnDestroy()
    {
        if (_subscribed)
        {
            var sm = InstanceFinder.ServerManager;
            var cm = InstanceFinder.ClientManager;
            if (sm != null) sm.OnServerConnectionState -= OnServerConnectionState;
            if (cm != null) cm.OnClientConnectionState -= OnClientConnectionState;
        }
        UnregisterServer();
        UnregisterClient();

        if (QuestManager.Net == this) QuestManager.Net = null;
        if (Instance == this) Instance = null;
    }

    // ── Connection lifecycle ─────────────────────────────────────────────────
    private void OnServerConnectionState(ServerConnectionStateArgs args)
    {
        if (args.ConnectionState == LocalConnectionState.Started) RegisterServer();
        else if (args.ConnectionState == LocalConnectionState.Stopped) { UnregisterServer(); _authority.Clear(); }
    }

    private void OnClientConnectionState(ClientConnectionStateArgs args)
    {
        if (args.ConnectionState == LocalConnectionState.Started) { RegisterClient(); RequestSnapshot(); }
        else if (args.ConnectionState == LocalConnectionState.Stopped) UnregisterClient();
    }

    private void RegisterServer()
    {
        if (_serverRegistered) return;
        var sm = InstanceFinder.ServerManager;
        if (sm == null) return;
        sm.RegisterBroadcast<QuestRequestBroadcast>(OnServerRequest);
        sm.RegisterBroadcast<QuestSnapshotRequestBroadcast>(OnServerSnapshotRequest);
        _serverRegistered = true;
    }

    private void UnregisterServer()
    {
        if (!_serverRegistered) return;
        var sm = InstanceFinder.ServerManager;
        if (sm != null)
        {
            sm.UnregisterBroadcast<QuestRequestBroadcast>(OnServerRequest);
            sm.UnregisterBroadcast<QuestSnapshotRequestBroadcast>(OnServerSnapshotRequest);
        }
        _serverRegistered = false;
    }

    private void RegisterClient()
    {
        if (_clientRegistered) return;
        var cm = InstanceFinder.ClientManager;
        if (cm == null) return;
        cm.RegisterBroadcast<QuestStateBroadcast>(OnClientState);
        cm.RegisterBroadcast<QuestSnapshotBroadcast>(OnClientSnapshot);
        _clientRegistered = true;
    }

    private void UnregisterClient()
    {
        if (!_clientRegistered) return;
        var cm = InstanceFinder.ClientManager;
        if (cm != null)
        {
            cm.UnregisterBroadcast<QuestStateBroadcast>(OnClientState);
            cm.UnregisterBroadcast<QuestSnapshotBroadcast>(OnClientSnapshot);
        }
        _clientRegistered = false;
    }

    private void RequestSnapshot()
    {
        if (InstanceFinder.IsClientStarted)
            InstanceFinder.ClientManager.Broadcast(new QuestSnapshotRequestBroadcast { version = 1 });
    }

    // ── Client → server requests (called by QuestManager) ────────────────────
    public void RequestStart(Quest q)                => SendRequest(q, 0, 0);
    public void RequestProgress(Quest q, int amount) => SendRequest(q, 1, amount);
    public void RequestComplete(Quest q)             => SendRequest(q, 2, 0);

    private void SendRequest(Quest q, byte op, int amount)
    {
        if (q == null) return;
        Remember(q);
        var msg = new QuestRequestBroadcast { questId = Key(q), op = op, amount = amount };

        if (InstanceFinder.IsClientStarted)
            InstanceFinder.ClientManager.Broadcast(msg);
        else if (InstanceFinder.IsServerStarted)
            ProcessRequest(msg); // server-only peer mutating directly (uncommon)
    }

    // ── Server logic ─────────────────────────────────────────────────────────
    private void OnServerRequest(NetworkConnection conn, QuestRequestBroadcast msg, Channel channel)
        => ProcessRequest(msg);

    private void ProcessRequest(QuestRequestBroadcast msg)
    {
        Quest q = Resolve(msg.questId);
        if (q == null)
        {
            Debug.LogWarning($"[QuestNetworkSync] Server can't resolve quest id '{msg.questId}'.");
            return;
        }

        _authority.TryGetValue(msg.questId, out var cur);
        QuestStatus status = cur.status;
        int progress = cur.progress;
        int target = Mathf.Max(1, q.targetCount);
        bool changed = false;
        bool completedNow = false;

        switch (msg.op)
        {
            case 0: // start
                if (status == QuestStatus.NotStarted) { status = QuestStatus.Active; progress = 0; changed = true; }
                break;

            case 1: // add progress
                if (status == QuestStatus.Active)
                {
                    int next = Mathf.Min(target, progress + Mathf.Max(1, msg.amount));
                    if (next != progress)
                    {
                        progress = next;
                        changed = true;
                        if (progress >= target) { status = QuestStatus.Completed; completedNow = true; }
                    }
                }
                break;

            case 2: // complete
                if (status != QuestStatus.Completed)
                {
                    status = QuestStatus.Completed;
                    progress = target;
                    changed = true;
                    completedNow = true;
                }
                break;
        }

        if (!changed) return;
        _authority[msg.questId] = (status, progress);

        InstanceFinder.ServerManager.Broadcast(new QuestStateBroadcast
        {
            questId = msg.questId,
            status = (byte)status,
            progress = progress,
            completedNow = completedNow
        });
    }

    private void OnServerSnapshotRequest(NetworkConnection conn, QuestSnapshotRequestBroadcast msg, Channel channel)
    {
        int n = _authority.Count;
        var ids = new string[n];
        var st  = new byte[n];
        var pr  = new int[n];
        int i = 0;
        foreach (var kvp in _authority)
        {
            ids[i] = kvp.Key;
            st[i]  = (byte)kvp.Value.status;
            pr[i]  = kvp.Value.progress;
            i++;
        }
        InstanceFinder.ServerManager.Broadcast(conn, new QuestSnapshotBroadcast { questIds = ids, statuses = st, progresses = pr });
    }

    // ── Server → client application ──────────────────────────────────────────
    private void OnClientState(QuestStateBroadcast msg, Channel channel)
    {
        Quest q = Resolve(msg.questId);
        QuestManager.Instance?.ApplyNetworkState(q, (QuestStatus)msg.status, msg.progress, msg.completedNow);
    }

    private void OnClientSnapshot(QuestSnapshotBroadcast msg, Channel channel)
    {
        if (msg.questIds == null) return;
        for (int i = 0; i < msg.questIds.Length; i++)
        {
            Quest q = Resolve(msg.questIds[i]);
            QuestManager.Instance?.ApplyNetworkState(q, (QuestStatus)msg.statuses[i], msg.progresses[i], false);
        }
    }

    // ── Quest id registry ────────────────────────────────────────────────────
    private static string Key(Quest q) => q != null ? q.name : "";

    private void Remember(Quest q)
    {
        if (q != null) _registry[Key(q)] = q;
    }

    private Quest Resolve(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        if (_registry.TryGetValue(id, out var q) && q != null) return q;

        // Build from the scene's NPCs (every peer loads the same MainScene).
        foreach (var npc in Npc.All)
            if (npc != null && npc.quest != null) _registry[Key(npc.quest)] = npc.quest;

        if (!_registry.ContainsKey(id))
            foreach (var npc in FindObjectsByType<Npc>(FindObjectsSortMode.None))
                if (npc != null && npc.quest != null) _registry[Key(npc.quest)] = npc.quest;

        return _registry.TryGetValue(id, out var found) ? found : null;
    }
}
