using System.Collections.Generic;
using NAudio.Wave.SampleProviders;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class HapticVisualizer : MonoBehaviour
{
    [Header("Source")]
    [SerializeField] private HapticDriver driver;

    [Header("Strip rendering")]
    [Tooltip("One HapticStripGraphic per channel. If empty, all children of stripsContainer are used.")]
    [SerializeField] private HapticStripGraphic[] strips;
    [SerializeField] private Transform stripsContainer;
    [SerializeField] private Text[] stripLabels;

    [Header("Body diagram")]
    [Tooltip("Per-channel glow images. Index = channel number. Length should be >= ChannelCount.")]
    [SerializeField] private Image[] bodyGlows;
    [Tooltip("Gain → glow alpha multiplier. Tune so typical gains around 0.05–0.2 are visible.")]
    [SerializeField] private float glowGainMultiplier = 5f;

    [Header("Buffer")]
    [Tooltip("Time window per strip. Short (0.05–0.15s) so individual haptic oscillations are visible; haptic frequencies are 30–300Hz so a long window would cram hundreds of cycles into the strip and look like a solid block.")]
    [SerializeField, Range(0.02f, 1f)] private float historySeconds = 0.1f;
    [SerializeField, Range(64, 2048)] private int samplesPerStrip = 480;
    [Tooltip("Haptic gains are small (0.05–0.25). The wave height is gain × this, so a typical pulse fills the strip. Clamped to the strip height.")]
    [SerializeField, Range(1f, 20f)] private float amplitudeScale = 6f;

    [Header("Visibility")]
    [SerializeField] private GameObject root;
    [SerializeField] private Key toggleKey = Key.F2;
    [SerializeField] private bool startVisible = true;

    private float[][] _rings;
    private int[] _heads;
    private int[] _filled;
    private double[] _phases;
    private bool _warnedTestSignal;

    private void Awake()
    {
        if (driver == null) driver = FindObjectOfType<HapticDriver>();
        if (root == null) root = gameObject;
        root.SetActive(startVisible);

        if ((strips == null || strips.Length == 0) && stripsContainer != null)
        {
            var list = new List<HapticStripGraphic>(stripsContainer.childCount);
            for (int i = 0; i < stripsContainer.childCount; i++)
            {
                var s = stripsContainer.GetChild(i).GetComponent<HapticStripGraphic>();
                if (s != null) list.Add(s);
            }
            strips = list.ToArray();
        }
    }

    private void Start()
    {
        if (driver == null)
        {
            Debug.LogWarning("[HapticVisualizer] No HapticDriver found.");
            enabled = false;
            return;
        }
    }

    private void Update()
    {
        var kb = Keyboard.current;
        if (kb != null && kb[toggleKey].wasPressedThisFrame && root != null)
            root.SetActive(!root.activeSelf);

        if (!root.activeSelf || !driver.IsReady) return;

        if (!_warnedTestSignal && driver.UseTestSignal)
        {
            Debug.LogWarning("[HapticVisualizer] HapticDriver.useTestSignal is enabled — it overwrites every channel each frame, so SetChannel calls from gameplay scripts will be ignored.");
            _warnedTestSignal = true;
        }

        int n = driver.ChannelCount;
        EnsureBuffers(n);

        float dt = Time.deltaTime;
        var channels = driver.Channels;

        for (int c = 0; c < n; c++)
        {
            var state = channels[c];
            double phase = _phases[c];
            float freq = state.FrequencyHz;
            float gain = state.Gain;
            var ring = _rings[c];

            float displayRate = samplesPerStrip / historySeconds;
            int samplesToPush = Mathf.Clamp(Mathf.RoundToInt(dt * displayRate), 1, samplesPerStrip);
            double phaseStep = (2.0 * System.Math.PI * freq) / displayRate;
            float amp = gain * amplitudeScale;

            for (int s = 0; s < samplesToPush; s++)
            {
                phase += phaseStep;
                if (phase > 2.0 * System.Math.PI) phase -= 2.0 * System.Math.PI;
                ring[_heads[c]] = amp * WaveformSample(state.Waveform, phase);
                _heads[c]++;
                if (_heads[c] >= ring.Length) _heads[c] = 0;
                if (_filled[c] < ring.Length) _filled[c]++;
            }
            _phases[c] = phase;

            if (c < strips.Length && strips[c] != null)
                strips[c].SetSamples(ring, _heads[c], _filled[c]);

            if (bodyGlows != null && c < bodyGlows.Length && bodyGlows[c] != null)
            {
                var col = bodyGlows[c].color;
                col.a = Mathf.Clamp01(gain * glowGainMultiplier);
                bodyGlows[c].color = col;
            }

            if (stripLabels != null && c < stripLabels.Length && stripLabels[c] != null)
            {
                stripLabels[c].text = $"{HapticDriver.GetChannelLabel(c)}   {state.FrequencyHz:F0}Hz   g={state.Gain:F2}";
            }
        }
    }

    private void EnsureBuffers(int n)
    {
        if (_rings != null && _rings.Length == n && _rings[0].Length == samplesPerStrip) return;
        _rings = new float[n][];
        _heads = new int[n];
        _filled = new int[n];
        _phases = new double[n];
        for (int i = 0; i < n; i++) _rings[i] = new float[samplesPerStrip];
    }

    private static float WaveformSample(SignalGeneratorType type, double phase)
    {
        switch (type)
        {
            case SignalGeneratorType.Sin:      return (float)System.Math.Sin(phase);
            case SignalGeneratorType.Square:   return System.Math.Sin(phase) >= 0.0 ? 1f : -1f;
            case SignalGeneratorType.Triangle: return (float)(System.Math.Asin(System.Math.Sin(phase)) * (2.0 / System.Math.PI));
            case SignalGeneratorType.SawTooth:
                double t = phase / (2.0 * System.Math.PI);
                return (float)(2.0 * (t - System.Math.Floor(t + 0.5)));
            default:                           return (float)System.Math.Sin(phase);
        }
    }
}
