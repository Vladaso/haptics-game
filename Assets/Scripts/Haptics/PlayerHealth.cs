using System;
using System.Collections;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using NAudio.Wave.SampleProviders;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerHealth : NetworkBehaviour
{
    [Header("Health")]
    [SerializeField] private float maxHp = 100f;

    [Header("Damage haptic")]
    [SerializeField] private float strikeGain = 0.25f;
    [SerializeField] private float strikeFreqHz = 55f;
    [SerializeField] private float strikeDurationSec = 0.25f;
    [Tooltip("Debug: press this key to self-damage from a cycling direction so the strike haptic can be tested.")]
    [SerializeField] private Key debugSelfDamageKey = Key.K;
    [SerializeField] private float debugDamageAmount = 15f;

    private readonly SyncVar<float> _hp = new SyncVar<float>(100f);
    private HapticDriver _driver;
    private int _debugDirIdx;

    public float Hp => _hp.Value;
    public float MaxHp => maxHp;
    public event Action<float, float> OnHpChanged;

    public override void OnStartServer()
    {
        base.OnStartServer();
        _hp.Value = maxHp;
    }

    public override void OnStartClient()
    {
        base.OnStartClient();
        _hp.OnChange += HandleHpChange;
        _driver = FindObjectOfType<HapticDriver>();
    }

    public override void OnStopClient()
    {
        base.OnStopClient();
        _hp.OnChange -= HandleHpChange;
    }

    private void HandleHpChange(float prev, float next, bool asServer)
    {
        if (asServer) return;
        OnHpChanged?.Invoke(prev, next);
    }

    private void Update()
    {
        if (!IsOwner) return;
        var kb = Keyboard.current;
        if (kb != null && kb[debugSelfDamageKey].wasPressedThisFrame)
        {
            Vector3[] dirs =
            {
                transform.forward,
                -transform.forward,
                transform.right,
                -transform.right,
            };
            Vector3 from = transform.position + dirs[_debugDirIdx] * 2f;
            _debugDirIdx = (_debugDirIdx + 1) % dirs.Length;
            CmdTakeDamage(from, debugDamageAmount);
        }
    }

    [ServerRpc(RequireOwnership = false)]
    public void CmdTakeDamage(Vector3 sourceWorldPos, float amount)
    {
        if (_hp.Value <= 0f) return;
        _hp.Value = Mathf.Max(0f, _hp.Value - amount);
        RpcDamaged(sourceWorldPos);
    }

    [ObserversRpc]
    private void RpcDamaged(Vector3 sourceWorldPos)
    {
        if (!IsOwner || _driver == null) return;
        int channel = ChannelForSource(sourceWorldPos);
        StartCoroutine(PlayStrike(channel));
    }

    private int ChannelForSource(Vector3 sourceWorldPos)
    {
        Vector3 local = transform.InverseTransformDirection(sourceWorldPos - transform.position).normalized;
        if (Mathf.Abs(local.x) > 0.6f && local.y < 0f)
            return local.x > 0f ? HapticBodyChannels.FootBHeel : HapticBodyChannels.FootAHeel;
        if (local.z > 0.3f)  return HapticBodyChannels.Chest;
        if (local.z < -0.3f) return HapticBodyChannels.Back;
        return HapticBodyChannels.Chest;
    }

    private IEnumerator PlayStrike(int channel)
    {
        float t = 0f;
        while (t < strikeDurationSec)
        {
            float u = t / strikeDurationSec;
            float gain = strikeGain * (1f - u);
            _driver.SetChannel(channel, gain, strikeFreqHz, SignalGeneratorType.SawTooth);
            t += Time.deltaTime;
            yield return null;
        }
        _driver.SetChannelGain(channel, 0f);
    }
}
