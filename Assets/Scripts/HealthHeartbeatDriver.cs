using FishNet.Object;
using UnityEngine;

// Drives the scene's HeartbeatHaptic from the local player's HP:
// stays silent above hpThreshold; below it, starts looping with a BPM
// that ramps from restingBpm (at hpThreshold) to maxBpm (at 0 HP).
[RequireComponent(typeof(PlayerHealth))]
public class HealthHeartbeatDriver : NetworkBehaviour
{
    [SerializeField] private float hpThreshold = 40f;
    [SerializeField] private float restingBpm = 60f;
    [SerializeField] private float maxBpm = 140f;

    private PlayerHealth _health;
    private HeartbeatHaptic _heartbeat;

    public override void OnStartClient()
    {
        base.OnStartClient();
        if (!IsOwner) { enabled = false; return; }

        _health = GetComponent<PlayerHealth>();
        _heartbeat = FindObjectOfType<HeartbeatHaptic>();
        if (_heartbeat == null)
        {
            Debug.LogWarning("[HealthHeartbeatDriver] No HeartbeatHaptic in scene.");
            enabled = false;
            return;
        }

        _health.OnHpChanged += OnHpChanged;
        Apply(_health.Hp, _health.MaxHp);
    }

    public override void OnStopClient()
    {
        base.OnStopClient();
        if (_health != null) _health.OnHpChanged -= OnHpChanged;
        if (_heartbeat != null) _heartbeat.AutoLoop = false;
    }

    private void OnHpChanged(float prev, float next) => Apply(next, _health.MaxHp);

    private void Apply(float hp, float maxHp)
    {
        if (hp >= hpThreshold)
        {
            _heartbeat.AutoLoop = false;
            return;
        }

        float u = Mathf.Clamp01(1f - hp / Mathf.Max(0.001f, hpThreshold));
        _heartbeat.Bpm = Mathf.Lerp(restingBpm, maxBpm, u);
        _heartbeat.AutoLoop = true;
    }
}
