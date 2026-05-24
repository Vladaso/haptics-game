using FishNet.Object;
using NAudio.Wave.SampleProviders;
using UnityEngine;

// Attach to the Player prefab (sibling of PlayerMovement). When another player's
// forward vector points at this local player, drive a low-frequency hum on the
// chest (observer in front of me) or back (observer behind me) channel.
public class StareSense : NetworkBehaviour
{
    [Header("Detection")]
    [SerializeField] private float stareConeDeg = 25f;
    [SerializeField] private float maxStareRange = 20f;
    [SerializeField] private float scanIntervalSec = 0.05f;

    [Header("Output")]
    [SerializeField] private float maxGain = 0.10f;
    [SerializeField] private float chestFreqHz = 32f;
    [SerializeField] private float backFreqHz = 32f;
    [SerializeField] private float smoothingTau = 0.15f;
    [SerializeField] private float enterHysteresis = 0.02f;
    [SerializeField] private float exitHysteresis = 0.005f;
    [Tooltip("Cross-fade between chest and back inside |dot| < this. 0 = hard switch.")]
    [SerializeField] private float regionBlendBand = 0.15f;

    [Header("Line of sight (optional)")]
    [SerializeField] private bool useLineOfSight = false;
    [SerializeField] private LayerMask losMask = ~0;
    [SerializeField] private float eyeHeight = 1.6f;

    private HapticDriver _driver;
    private float _scanTimer;
    private float _targetChest;
    private float _targetBack;
    private float _smoothChest;
    private float _smoothBack;
    private bool _chestActive;
    private bool _backActive;

    public override void OnStartClient()
    {
        base.OnStartClient();
        if (!IsOwner) { enabled = false; return; }

        _driver = FindObjectOfType<HapticDriver>();
        if (_driver == null)
            Debug.LogWarning("[StareSense] No HapticDriver in scene; no output will play.");
        else if (_driver.UseTestSignal)
            Debug.LogWarning("[StareSense] HapticDriver.useTestSignal is on — SetChannel calls will be overwritten each frame.");
    }

    public override void OnStopClient()
    {
        base.OnStopClient();
        Silence();
    }

    private void OnDisable() => Silence();

    private void Update()
    {
        if (_driver == null) return;

        _scanTimer -= Time.deltaTime;
        if (_scanTimer <= 0f)
        {
            _scanTimer = scanIntervalSec;
            Scan();
        }

        float alpha = 1f - Mathf.Exp(-Time.deltaTime / Mathf.Max(0.001f, smoothingTau));
        _smoothChest = Mathf.Lerp(_smoothChest, _targetChest, alpha);
        _smoothBack = Mathf.Lerp(_smoothBack, _targetBack, alpha);

        Emit(HapticBodyChannels.Chest, chestFreqHz, _smoothChest, ref _chestActive);
        Emit(HapticBodyChannels.Back, backFreqHz, _smoothBack, ref _backActive);
    }

    private void Scan()
    {
        _targetChest = 0f;
        _targetBack = 0f;

        var movers = FindObjectsByType<PlayerMovement>(FindObjectsSortMode.None);
        Vector3 myPos = transform.position;
        Vector3 myForward = transform.forward;
        float coneRad = stareConeDeg * Mathf.Deg2Rad;

        for (int i = 0; i < movers.Length; i++)
        {
            var other = movers[i];
            if (other == null) continue;
            var nob = other.GetComponent<NetworkObject>();
            if (nob != null && nob.IsOwner) continue;
            if (other.transform == transform) continue;

            Vector3 theirPos = other.transform.position;
            Vector3 dirPtoMe = myPos - theirPos;
            float dist = dirPtoMe.magnitude;
            if (dist > maxStareRange || dist < 0.001f) continue;
            dirPtoMe /= dist;

            float cosAngle = Vector3.Dot(other.transform.forward, dirPtoMe);
            float angleRad = Mathf.Acos(Mathf.Clamp(cosAngle, -1f, 1f));
            if (angleRad > coneRad) continue;

            if (useLineOfSight)
            {
                Vector3 fromEye = theirPos + Vector3.up * eyeHeight;
                if (Physics.Linecast(fromEye, myPos + Vector3.up * eyeHeight, losMask, QueryTriggerInteraction.Ignore))
                    continue;
            }

            float gazeFalloff = SmoothFalloff(angleRad / coneRad);
            float distFalloff = SmoothFalloff(dist / maxStareRange);
            float contrib = maxGain * gazeFalloff * distFalloff;

            float facing = Vector3.Dot(myForward, -dirPtoMe);
            float chestShare = Mathf.Clamp01(0.5f + facing / (2f * Mathf.Max(0.001f, regionBlendBand)));
            _targetChest += contrib * chestShare;
            _targetBack += contrib * (1f - chestShare);
        }

        _targetChest = Mathf.Min(_targetChest, maxGain);
        _targetBack = Mathf.Min(_targetBack, maxGain);
    }

    private void Emit(int channel, float freq, float smoothedGain, ref bool active)
    {
        if (active)
        {
            if (smoothedGain < exitHysteresis)
            {
                _driver.SetChannelGain(channel, 0f);
                active = false;
            }
            else
            {
                _driver.SetChannel(channel, smoothedGain, freq, SignalGeneratorType.Sin);
            }
        }
        else if (smoothedGain > enterHysteresis)
        {
            _driver.SetChannel(channel, smoothedGain, freq, SignalGeneratorType.Sin);
            active = true;
        }
    }

    private void Silence()
    {
        if (_driver == null) return;
        if (_chestActive) { _driver.SetChannelGain(HapticBodyChannels.Chest, 0f); _chestActive = false; }
        if (_backActive)  { _driver.SetChannelGain(HapticBodyChannels.Back,  0f); _backActive  = false; }
    }

    private static float SmoothFalloff(float x)
    {
        x = Mathf.Clamp01(x);
        float t = 1f - x;
        return t * t * (3f - 2f * t);
    }
}
