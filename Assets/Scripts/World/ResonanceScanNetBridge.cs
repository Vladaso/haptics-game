using FishNet;
using FishNet.Broadcast;
using FishNet.Connection;
using FishNet.Transporting;
using UnityEngine;
using UnityEngine.SceneManagement;

// Routes scanner pulses and probe state across the network using FishNet Broadcasts.
// Works without any NetworkBehaviour on the player prefab — uses InstanceFinder
// only, matching the pattern used by EcosystemWeatherController.
//
// Bootstrap pattern: listens to SceneManager.sceneLoaded so the bridge is created
// when MainScene loads (not at app start when the active scene is MenuScene).

public struct ScanPulseBroadcast : IBroadcast
{
    public int SenderConnectionId;
    public Vector3 Origin;
    public float ColorR;
    public float ColorG;
    public float ColorB;
    public float Radius;
}

public struct ProbeStateBroadcast : IBroadcast
{
    public int SenderConnectionId;
    public int OwnerNetObjectId;
    public bool Raised;
    public int Mode; // 0=Pulse, 1=Assay, 2=Depth
}

public sealed class ResonanceScanNetBridge : MonoBehaviour
{
    private static ResonanceScanNetBridge instance;
    private bool isNetworked;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterSceneHook()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!scene.IsValid()) return;
        string name = scene.name;
        if (string.IsNullOrEmpty(name)) return;
        if (!name.ToLowerInvariant().Contains("main")) return;
        EnsureInstance();
    }

    public static ResonanceScanNetBridge EnsureInstance()
    {
        if (instance != null) return instance;
        GameObject go = new GameObject("Resonance Scan Net Bridge");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<ResonanceScanNetBridge>();
        return instance;
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
        isNetworked = InstanceFinder.NetworkManager != null;
        if (!isNetworked)
            return;

        if (InstanceFinder.ClientManager != null)
        {
            InstanceFinder.ClientManager.RegisterBroadcast<ScanPulseBroadcast>(OnClientReceivedScanPulse);
            InstanceFinder.ClientManager.RegisterBroadcast<ProbeStateBroadcast>(OnClientReceivedProbeState);
        }
        if (InstanceFinder.ServerManager != null)
        {
            InstanceFinder.ServerManager.RegisterBroadcast<ScanPulseBroadcast>(OnServerReceivedScanPulse, false);
            InstanceFinder.ServerManager.RegisterBroadcast<ProbeStateBroadcast>(OnServerReceivedProbeState, false);
        }
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
        if (!isNetworked) return;
        if (InstanceFinder.ClientManager != null)
        {
            InstanceFinder.ClientManager.UnregisterBroadcast<ScanPulseBroadcast>(OnClientReceivedScanPulse);
            InstanceFinder.ClientManager.UnregisterBroadcast<ProbeStateBroadcast>(OnClientReceivedProbeState);
        }
        if (InstanceFinder.ServerManager != null)
        {
            InstanceFinder.ServerManager.UnregisterBroadcast<ScanPulseBroadcast>(OnServerReceivedScanPulse);
            InstanceFinder.ServerManager.UnregisterBroadcast<ProbeStateBroadcast>(OnServerReceivedProbeState);
        }
    }

    // ── Scan pulse ────────────────────────────────────────────────────────────

    public static void SendScanPulse(Vector3 origin, Color color, float radius)
    {
        if (InstanceFinder.NetworkManager == null) return;
        if (!InstanceFinder.IsClientStarted) return;

        ScanPulseBroadcast msg = new ScanPulseBroadcast
        {
            SenderConnectionId = LocalConnectionId(),
            Origin = origin,
            ColorR = color.r,
            ColorG = color.g,
            ColorB = color.b,
            Radius = radius,
        };
        InstanceFinder.ClientManager.Broadcast(msg);
    }

    private void OnServerReceivedScanPulse(NetworkConnection conn, ScanPulseBroadcast msg, Channel channel)
    {
        if (!InstanceFinder.IsServerStarted) return;
        InstanceFinder.ServerManager.Broadcast(msg);
    }

    private void OnClientReceivedScanPulse(ScanPulseBroadcast msg, Channel channel)
    {
        if (msg.SenderConnectionId == LocalConnectionId())
            return; // already played locally for responsiveness

        SpawnLocalPulse(msg.Origin, new Color(msg.ColorR, msg.ColorG, msg.ColorB, 1f), msg.Radius);
    }

    private static void SpawnLocalPulse(Vector3 origin, Color color, float radius)
    {
        GameObject pulseGo = new GameObject("Resonance Pulse (Remote)");
        ResonancePulseVisual pulse = pulseGo.AddComponent<ResonancePulseVisual>();
        pulse.Play(origin, radius, color, 1.55f);
    }

    // ── Probe state (raised/lowered, mode) ────────────────────────────────────

    public static void SendProbeState(int ownerNetObjectId, bool raised, int mode)
    {
        if (InstanceFinder.NetworkManager == null) return;
        if (!InstanceFinder.IsClientStarted) return;

        ProbeStateBroadcast msg = new ProbeStateBroadcast
        {
            SenderConnectionId = LocalConnectionId(),
            OwnerNetObjectId = ownerNetObjectId,
            Raised = raised,
            Mode = mode,
        };
        InstanceFinder.ClientManager.Broadcast(msg);
    }

    private void OnServerReceivedProbeState(NetworkConnection conn, ProbeStateBroadcast msg, Channel channel)
    {
        if (!InstanceFinder.IsServerStarted) return;
        InstanceFinder.ServerManager.Broadcast(msg);
    }

    private void OnClientReceivedProbeState(ProbeStateBroadcast msg, Channel channel)
    {
        if (msg.SenderConnectionId == LocalConnectionId())
            return; // owner already shows its own probe locally

        RemoteProbeVisual.Apply(msg.OwnerNetObjectId, msg.Raised, msg.Mode);
    }

    private static int LocalConnectionId()
    {
        return InstanceFinder.ClientManager.Connection != null
            ? InstanceFinder.ClientManager.Connection.ClientId
            : -1;
    }
}
