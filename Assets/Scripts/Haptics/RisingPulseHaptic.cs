using System.Collections;
using System.Collections.Generic;
using NAudio.Wave.SampleProviders;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(HapticDriver))]
public class RisingPulseHaptic : MonoBehaviour
{
    // A pulse that starts at both feet and rises up the body: feet → back → chest.
    // Each region's envelope is staggered, with overlap, so it feels like one
    // continuous swell climbing up rather than three discrete thumps.

    [Header("Path (bottom → top). Each entry pulses once per wave.")]
    [SerializeField]
    private List<RegionStep> path = new List<RegionStep>
    {
        // Feet first: both heels and both toes together so the floor of the body lights up.
        new RegionStep
        {
            label = "Feet",
            channels = new int[] { HapticBodyChannels.FootAHeel, HapticBodyChannels.FootAToe, HapticBodyChannels.FootBHeel, HapticBodyChannels.FootBToe },
            gainScale = 1.0f,
        },
        new RegionStep
        {
            label = "Back",
            channels = new int[] { HapticBodyChannels.Back },
            gainScale = 0.9f,
        },
        new RegionStep
        {
            label = "Chest",
            channels = new int[] { HapticBodyChannels.Chest },
            gainScale = 0.85f,
        },
    };

    [Header("Wave shape")]
    [Tooltip("How long each region takes to ramp up to its peak.")]
    [SerializeField, Range(0.05f, 1.5f)] private float riseSec = 0.35f;

    [Tooltip("How long each region takes to fade back to silence after its peak.")]
    [SerializeField, Range(0.05f, 1.5f)] private float fallSec = 0.45f;

    [Tooltip("Delay between one region starting and the next region starting. Smaller = waves overlap more (smoother swell). Larger = more discrete steps.")]
    [SerializeField, Range(0.05f, 1f)] private float staggerSec = 0.25f;

    [Header("Tone")]
    [SerializeField, Range(20f, 200f)] private float frequencyHz = 60f;
    [SerializeField, Range(0f, 0.5f)]  private float peakGain = 0.22f;
    [SerializeField] private SignalGeneratorType waveform = SignalGeneratorType.Sin;

    [Header("Trigger")]
    [Tooltip("If on, the wave fires repeatedly with a gap between sweeps.")]
    [SerializeField] private bool autoLoop = false;

    [Tooltip("Pause between repeated waves when autoLoop is on.")]
    [SerializeField, Range(0f, 3f)] private float restBetweenWavesSec = 0.4f;

    [SerializeField] private Key triggerKey = Key.P;

    [Tooltip("Block re-triggering while a wave is already playing.")]
    [SerializeField] private bool ignoreRetriggerWhileActive = true;

    [System.Serializable]
    public struct RegionStep
    {
        public string label;
        public int[] channels;
        [Range(0f, 1f)] public float gainScale;
    }

    private HapticDriver _driver;
    private bool _playing;
    private Coroutine _loopRoutine;

    void Awake() => _driver = GetComponent<HapticDriver>();

    void OnEnable()
    {
        if (autoLoop) _loopRoutine = StartCoroutine(LoopRoutine());
    }

    void OnDisable()
    {
        if (_loopRoutine != null) StopCoroutine(_loopRoutine);
        _loopRoutine = null;
        SilenceAllUsed();
    }

    void Update()
    {
        if (autoLoop) return;
        var kb = Keyboard.current;
        if (kb != null && kb[triggerKey].wasPressedThisFrame) Trigger();
    }

    public void Trigger()
    {
        if (!isActiveAndEnabled) return;
        if (_playing && ignoreRetriggerWhileActive) return;
        StartCoroutine(WaveRoutine());
    }

    private IEnumerator LoopRoutine()
    {
        while (true)
        {
            yield return WaveRoutine();
            yield return new WaitForSeconds(restBetweenWavesSec);
        }
    }

    private IEnumerator WaveRoutine()
    {
        _playing = true;
        try
        {
            if (_driver == null || !_driver.IsReady) yield break;

            // Kick off each region staggered in time so they overlap into one rising swell.
            for (int i = 0; i < path.Count; i++)
            {
                StartCoroutine(EnvelopeRegion(path[i]));
                if (i < path.Count - 1) yield return new WaitForSeconds(staggerSec);
            }

            // Wait for the last region to fully decay before reporting done.
            yield return new WaitForSeconds(riseSec + fallSec);
        }
        finally
        {
            _playing = false;
        }
    }

    private IEnumerator EnvelopeRegion(RegionStep region)
    {
        if (region.channels == null || region.channels.Length == 0) yield break;

        float peak = peakGain * Mathf.Clamp01(region.gainScale);

        float t = 0f;
        while (t < riseSec)
        {
            float k = Mathf.SmoothStep(0f, 1f, t / riseSec);
            WriteAll(region.channels, peak * k);
            t += Time.deltaTime;
            yield return null;
        }

        t = 0f;
        while (t < fallSec)
        {
            float k = Mathf.SmoothStep(1f, 0f, t / fallSec);
            WriteAll(region.channels, peak * k);
            t += Time.deltaTime;
            yield return null;
        }

        for (int i = 0; i < region.channels.Length; i++)
            _driver.SetChannelGain(region.channels[i], 0f);
    }

    private void WriteAll(int[] channels, float gain)
    {
        for (int i = 0; i < channels.Length; i++)
            _driver.SetChannel(channels[i], gain, frequencyHz, waveform);
    }

    private void SilenceAllUsed()
    {
        if (_driver == null || !_driver.IsReady) return;
        for (int r = 0; r < path.Count; r++)
        {
            var ch = path[r].channels;
            if (ch == null) continue;
            for (int i = 0; i < ch.Length; i++) _driver.SetChannelGain(ch[i], 0f);
        }
    }
}
