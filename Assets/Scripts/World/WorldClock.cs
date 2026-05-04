using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;

public class WorldClock : NetworkBehaviour
{
    public static WorldClock Instance { get; private set; }

    [Tooltip("How many real seconds a full day/night cycle takes")]
    public float dayLengthSeconds = 120f;

    [Range(0f, 1f)]
    [Tooltip("0 = midnight, 0.25 = sunrise, 0.5 = noon, 0.75 = sunset")]
    public float timeOfDay = 0.25f;

    private readonly SyncVar<float> _syncedTimeOfDay = new SyncVar<float>(0.25f);

    public float TimeOfDay => timeOfDay;

    private void Awake()
    {
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    public override void OnStartClient()
    {
        base.OnStartClient();
        _syncedTimeOfDay.OnChange += OnTimeChanged;
        if (!IsServerInitialized)
            timeOfDay = _syncedTimeOfDay.Value;
    }

    public override void OnStopClient()
    {
        base.OnStopClient();
        _syncedTimeOfDay.OnChange -= OnTimeChanged;
    }

    void Update()
    {
        if (!IsServerInitialized) return;

        float delta = Time.deltaTime / dayLengthSeconds;
        timeOfDay = Mathf.Repeat(timeOfDay + delta, 1f);
        _syncedTimeOfDay.Value = timeOfDay;
    }

    private void OnTimeChanged(float prev, float next, bool asServer)
    {
        if (!asServer) timeOfDay = next;
    }
}