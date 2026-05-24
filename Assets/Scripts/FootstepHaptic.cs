using System.Collections;
using FishNet.Object;
using NAudio.Wave.SampleProviders;
using UnityEngine;

// Sits on each Player prefab next to PlayerFootsteps. When the owner of THIS
// player object takes a step, it broadcasts the world position. Every client
// receiving the broadcast routes a brief haptic pulse to their local owned
// player's feet, side- and direction-attenuated by where the source was.
[RequireComponent(typeof(PlayerFootsteps))]
public class FootstepHaptic : NetworkBehaviour
{
    [SerializeField] private float maxRange = 15f;
    [SerializeField] private float maxGain = 0.06f;
    [SerializeField] private float pulseFreqHz = 45f;
    [SerializeField] private float pulseDurationSec = 0.18f;

    private PlayerFootsteps _footsteps;
    private HapticDriver _driver;

    public override void OnStartClient()
    {
        base.OnStartClient();
        _footsteps = GetComponent<PlayerFootsteps>();
        _driver = FindObjectOfType<HapticDriver>();
        if (IsOwner)
            _footsteps.Stepped += OnLocalStep;
    }

    public override void OnStopClient()
    {
        base.OnStopClient();
        if (_footsteps != null) _footsteps.Stepped -= OnLocalStep;
    }

    private void OnLocalStep(Vector3 worldPos) => RpcStep(worldPos);

    [ObserversRpc(ExcludeOwner = true)]
    private void RpcStep(Vector3 worldPos)
    {
        if (_driver == null) return;
        Transform localPlayer = FindLocalOwnedPlayer();
        if (localPlayer == null) return;

        Vector3 local = localPlayer.InverseTransformPoint(worldPos);
        float dist = new Vector2(local.x, local.z).magnitude;
        if (dist > maxRange) return;

        float intensity = SmoothFalloff(dist / maxRange) * maxGain;
        if (intensity < 0.001f) return;

        bool rightSide = local.x > 0f;
        bool inFront = local.z > 0f;
        int channel = rightSide
            ? (inFront ? HapticBodyChannels.FootBToe  : HapticBodyChannels.FootBHeel)
            : (inFront ? HapticBodyChannels.FootAToe  : HapticBodyChannels.FootAHeel);

        StartCoroutine(PlayPulse(channel, intensity));
    }

    private IEnumerator PlayPulse(int channel, float gain)
    {
        float attack = pulseDurationSec * 0.2f;
        float decay = pulseDurationSec * 0.8f;
        float t = 0f;
        while (t < attack)
        {
            _driver.SetChannel(channel, gain * (t / attack), pulseFreqHz, SignalGeneratorType.Sin);
            t += Time.deltaTime;
            yield return null;
        }
        t = 0f;
        while (t < decay)
        {
            _driver.SetChannel(channel, gain * (1f - t / decay), pulseFreqHz, SignalGeneratorType.Sin);
            t += Time.deltaTime;
            yield return null;
        }
        _driver.SetChannelGain(channel, 0f);
    }

    private static Transform FindLocalOwnedPlayer()
    {
        var movers = FindObjectsByType<PlayerMovement>(FindObjectsSortMode.None);
        for (int i = 0; i < movers.Length; i++)
        {
            var nob = movers[i].GetComponent<NetworkObject>();
            if (nob != null && nob.IsOwner) return movers[i].transform;
        }
        return null;
    }

    private static float SmoothFalloff(float x)
    {
        x = Mathf.Clamp01(x);
        float t = 1f - x;
        return t * t * (3f - 2f * t);
    }
}
