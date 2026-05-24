using System.Collections;
using FishNet.Object;
using NAudio.Wave.SampleProviders;
using UnityEngine;
using UnityEngine.InputSystem;

// Owner-only. Press the ping key → chest spike now, then a delayed foot pulse
// on the side+direction of the nearest other player. Distance is encoded as
// the delay between the two pulses (further = longer wait).
public class DaredevilPing : NetworkBehaviour
{
    [SerializeField] private Key pingKey = Key.Q;
    [SerializeField] private float cooldownSec = 3f;
    [SerializeField] private float maxRange = 30f;

    [Header("Chest spike")]
    [SerializeField] private float chestGain = 0.10f;
    [SerializeField] private float chestFreqHz = 60f;
    [SerializeField] private float chestDurationSec = 0.06f;

    [Header("Echo foot pulse")]
    [SerializeField] private float footGain = 0.12f;
    [SerializeField] private float footFreqHz = 40f;
    [SerializeField] private float footDurationSec = 0.10f;
    [SerializeField] private float minDelay = 0.06f;
    [SerializeField] private float maxDelay = 0.26f;

    private HapticDriver _driver;
    private float _nextAllowedTime;

    public override void OnStartClient()
    {
        base.OnStartClient();
        if (!IsOwner) { enabled = false; return; }
        _driver = FindObjectOfType<HapticDriver>();
    }

    private void Update()
    {
        if (_driver == null) return;
        if (Time.time < _nextAllowedTime) return;
        var kb = Keyboard.current;
        if (kb == null || !kb[pingKey].wasPressedThisFrame) return;

        _nextAllowedTime = Time.time + cooldownSec;
        StartCoroutine(PingRoutine());
    }

    private IEnumerator PingRoutine()
    {
        yield return Pulse(HapticBodyChannels.Chest, chestGain, chestFreqHz, chestDurationSec);

        Transform target = FindNearestRemotePlayer();
        if (target == null) yield break;

        Vector3 local = transform.InverseTransformPoint(target.position);
        float dist = new Vector2(local.x, local.z).magnitude;
        if (dist > maxRange) yield break;

        float delay = Mathf.Lerp(minDelay, maxDelay, Mathf.Clamp01(dist / maxRange));
        yield return new WaitForSeconds(delay);

        bool rightSide = local.x > 0f;
        bool inFront = local.z > 0f;
        int channel = rightSide
            ? (inFront ? HapticBodyChannels.FootBToe : HapticBodyChannels.FootBHeel)
            : (inFront ? HapticBodyChannels.FootAToe : HapticBodyChannels.FootAHeel);
        yield return Pulse(channel, footGain, footFreqHz, footDurationSec);
    }

    private IEnumerator Pulse(int channel, float gain, float freqHz, float duration)
    {
        float t = 0f;
        while (t < duration)
        {
            float k = 1f - (t / duration);
            _driver.SetChannel(channel, gain * k, freqHz, SignalGeneratorType.Sin);
            t += Time.deltaTime;
            yield return null;
        }
        _driver.SetChannelGain(channel, 0f);
    }

    private Transform FindNearestRemotePlayer()
    {
        var movers = FindObjectsByType<PlayerMovement>(FindObjectsSortMode.None);
        Transform best = null;
        float bestDist = float.PositiveInfinity;
        Vector3 myPos = transform.position;

        for (int i = 0; i < movers.Length; i++)
        {
            var m = movers[i];
            if (m == null) continue;
            var nob = m.GetComponent<NetworkObject>();
            if (nob != null && nob.IsOwner) continue;
            if (m.transform == transform) continue;
            float d = Vector3.Distance(m.transform.position, myPos);
            if (d < bestDist)
            {
                bestDist = d;
                best = m.transform;
            }
        }
        return best;
    }
}
