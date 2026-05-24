using System.Collections;
using NAudio.Wave.SampleProviders;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(HapticDriver))]
public class SnakebiteHaptic : MonoBehaviour
{
    // Pattern: a sharp two-fang strike on the foot, a brief stunned silence,
    // then a slow venom throb that crawls up the leg → back → chest as the
    // poison spreads. Loud at the bite, fading as it moves inward.

    [Header("Bite location")]
    [Tooltip("Heel channel of the bitten foot.")]
    [SerializeField, Range(0, 11)] private int biteHeelChannel = HapticBodyChannels.FootAHeel;

    [Tooltip("Toe channel of the bitten foot. The two fangs alternate heel/toe to feel like puncture points.")]
    [SerializeField, Range(0, 11)] private int biteToeChannel = HapticBodyChannels.FootAToe;

    [Header("Spread path (venom travels up the body)")]
    [SerializeField, Range(0, 11)] private int travelChannel1 = HapticBodyChannels.Back;
    [SerializeField, Range(0, 11)] private int travelChannel2 = HapticBodyChannels.Chest;

    [Header("Strike (the bite itself)")]
    [Tooltip("Sharp/buzzy waveform sells the puncture.")]
    [SerializeField] private SignalGeneratorType strikeWaveform = SignalGeneratorType.SawTooth;
    [SerializeField, Range(20f, 500f)] private float strikeFrequencyHz = 180f;
    [SerializeField, Range(0f, 0.5f)]  private float strikeGain = 0.35f;
    [SerializeField, Range(0.02f, 0.2f)] private float strikeDurationSec = 0.06f;
    [SerializeField, Range(0.01f, 0.2f)] private float gapBetweenFangs = 0.04f;

    [Header("Venom throb (slow pulse fading from foot up to chest)")]
    [SerializeField, Range(20f, 200f)] private float throbFrequencyHz = 45f;
    [SerializeField, Range(0f, 0.5f)]  private float throbPeakGain = 0.18f;

    [Tooltip("Number of throbs at the bite site before the venom starts climbing.")]
    [SerializeField, Range(1, 8)] private int localThrobCount = 3;

    [Tooltip("Seconds per throb cycle (ramp up + ramp down).")]
    [SerializeField, Range(0.3f, 2f)] private float throbPeriodSec = 0.7f;

    [Tooltip("How much each step up the body attenuates (0.5 = each next region half as strong).")]
    [SerializeField, Range(0.2f, 1f)] private float spreadAttenuation = 0.65f;

    [Header("Trigger")]
    [SerializeField] private Key triggerKey = Key.B;

    [Tooltip("Block re-triggering while a snakebite sequence is already playing.")]
    [SerializeField] private bool ignoreRetriggerWhileActive = true;

    private HapticDriver _driver;
    private bool _playing;

    void Awake() => _driver = GetComponent<HapticDriver>();

    void Update()
    {
        var kb = Keyboard.current;
        if (kb != null && kb[triggerKey].wasPressedThisFrame)
            Trigger();
    }

    public void Trigger()
    {
        if (!isActiveAndEnabled) return;
        if (_playing && ignoreRetriggerWhileActive) return;
        StartCoroutine(BiteRoutine());
    }

    private IEnumerator BiteRoutine()
    {
        _playing = true;
        try
        {
            if (_driver == null || !_driver.IsReady) yield break;

            // Two fangs: heel-strike, then toe-strike.
            yield return Strike(biteHeelChannel);
            yield return new WaitForSeconds(gapBetweenFangs);
            yield return Strike(biteToeChannel);

            // Beat of stunned silence.
            yield return new WaitForSeconds(0.15f);

            // Local throb at the bite (heel + toe together) to sell the wound.
            for (int i = 0; i < localThrobCount; i++)
                yield return ThrobPair(biteHeelChannel, biteToeChannel, throbPeakGain);

            // Venom climbing: each region throbs softer than the last.
            float g1 = throbPeakGain * spreadAttenuation;
            yield return ThrobSingle(travelChannel1, g1);
            yield return ThrobSingle(travelChannel1, g1 * 0.8f);

            float g2 = g1 * spreadAttenuation;
            yield return ThrobSingle(travelChannel2, g2);
            yield return ThrobSingle(travelChannel2, g2 * 0.6f);

            SilenceAllUsed();
        }
        finally
        {
            _playing = false;
        }
    }

    private IEnumerator Strike(int channel)
    {
        // Near-instant attack, quick decay — punctures don't ramp in.
        float t = 0f;
        while (t < strikeDurationSec)
        {
            float k = 1f - (t / strikeDurationSec);
            _driver.SetChannel(channel, strikeGain * k, strikeFrequencyHz, strikeWaveform);
            t += Time.deltaTime;
            yield return null;
        }
        _driver.SetChannelGain(channel, 0f);
    }

    private IEnumerator ThrobSingle(int channel, float peakGain)
    {
        float half = throbPeriodSec * 0.5f;
        float t = 0f;
        while (t < half)
        {
            float k = t / half;
            _driver.SetChannel(channel, peakGain * k, throbFrequencyHz, SignalGeneratorType.Sin);
            t += Time.deltaTime;
            yield return null;
        }
        t = 0f;
        while (t < half)
        {
            float k = 1f - (t / half);
            _driver.SetChannel(channel, peakGain * k, throbFrequencyHz, SignalGeneratorType.Sin);
            t += Time.deltaTime;
            yield return null;
        }
        _driver.SetChannelGain(channel, 0f);
    }

    private IEnumerator ThrobPair(int chA, int chB, float peakGain)
    {
        float half = throbPeriodSec * 0.5f;
        float t = 0f;
        while (t < half)
        {
            float k = t / half;
            float v = peakGain * k;
            _driver.SetChannel(chA, v, throbFrequencyHz, SignalGeneratorType.Sin);
            _driver.SetChannel(chB, v, throbFrequencyHz, SignalGeneratorType.Sin);
            t += Time.deltaTime;
            yield return null;
        }
        t = 0f;
        while (t < half)
        {
            float k = 1f - (t / half);
            float v = peakGain * k;
            _driver.SetChannel(chA, v, throbFrequencyHz, SignalGeneratorType.Sin);
            _driver.SetChannel(chB, v, throbFrequencyHz, SignalGeneratorType.Sin);
            t += Time.deltaTime;
            yield return null;
        }
        _driver.SetChannelGain(chA, 0f);
        _driver.SetChannelGain(chB, 0f);
    }

    private void SilenceAllUsed()
    {
        _driver.SetChannelGain(biteHeelChannel, 0f);
        _driver.SetChannelGain(biteToeChannel, 0f);
        _driver.SetChannelGain(travelChannel1, 0f);
        _driver.SetChannelGain(travelChannel2, 0f);
    }

    void OnDisable() { if (_driver != null && _driver.IsReady) SilenceAllUsed(); }
}
