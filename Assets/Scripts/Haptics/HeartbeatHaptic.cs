using System.Collections;
using NAudio.Wave.SampleProviders;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(HapticDriver))]
public class HeartbeatHaptic : MonoBehaviour
{
    [Header("Routing")]
    [Tooltip("Channel for the main 'lub' (S1) thump. Defaults to chest.")]
    [SerializeField, Range(0, 11)] private int chestChannel = HapticBodyChannels.Chest;

    [Tooltip("Channel for the 'dub' (S2) follow-up. Defaults to back, which gives a satisfying through-the-torso feel. Set equal to chestChannel to play both on the chest.")]
    [SerializeField, Range(0, 11)] private int backChannel = HapticBodyChannels.Back;

    [Header("Rhythm")]
    [Tooltip("Beats per minute. 60–80 feels relaxed; 120+ feels stressed/exerted.")]
    [SerializeField, Range(30f, 180f)] private float bpm = 65f;

    [Tooltip("Gap between the 'lub' and the 'dub' within one heartbeat, in seconds.")]
    [SerializeField, Range(0.05f, 0.4f)] private float lubDubGap = 0.18f;

    [Header("Lub (S1) — louder, lower")]
    [SerializeField, Range(20f, 200f)] private float lubFrequencyHz = 55f;
    [SerializeField, Range(0f, 0.5f)]  private float lubGain = 0.22f;
    [SerializeField, Range(0.04f, 0.4f)] private float lubDurationSec = 0.14f;

    [Header("Dub (S2) — softer, slightly higher")]
    [SerializeField, Range(20f, 200f)] private float dubFrequencyHz = 70f;
    [SerializeField, Range(0f, 0.5f)]  private float dubGain = 0.15f;
    [SerializeField, Range(0.04f, 0.4f)] private float dubDurationSec = 0.12f;

    [Header("Trigger")]
    [Tooltip("If on, the heartbeat plays continuously at the configured BPM. Off by default — press the trigger key for a single beat.")]
    [SerializeField] private bool autoLoop = false;

    [Tooltip("Press to fire a single lub-dub. Held: keeps looping while down.")]
    [SerializeField] private Key triggerKey = Key.H;

    private HapticDriver _driver;
    private Coroutine _loopRoutine;

    public float Bpm
    {
        get => bpm;
        set => bpm = Mathf.Max(1f, value);
    }

    public bool AutoLoop
    {
        get => autoLoop;
        set
        {
            if (autoLoop == value) return;
            autoLoop = value;
            if (!isActiveAndEnabled) return;
            if (autoLoop && _loopRoutine == null)
                _loopRoutine = StartCoroutine(LoopRoutine());
            else if (!autoLoop && _loopRoutine != null)
            {
                StopCoroutine(_loopRoutine);
                _loopRoutine = null;
                Silence();
            }
        }
    }

    void Awake() => _driver = GetComponent<HapticDriver>();

    void OnEnable()
    {
        if (autoLoop) _loopRoutine = StartCoroutine(LoopRoutine());
    }

    void OnDisable()
    {
        if (_loopRoutine != null) StopCoroutine(_loopRoutine);
        _loopRoutine = null;
        Silence();
    }

    void Update()
    {
        var kb = Keyboard.current;
        if (kb != null && kb[triggerKey].wasPressedThisFrame && !autoLoop)
            StartCoroutine(SingleBeat());
    }

    public void TriggerOnce()
    {
        if (isActiveAndEnabled) StartCoroutine(SingleBeat());
    }

    private IEnumerator LoopRoutine()
    {
        while (true)
        {
            yield return SingleBeat();
            float beatPeriod = 60f / Mathf.Max(1f, bpm);
            float spent = lubDurationSec + lubDubGap + dubDurationSec;
            float rest = Mathf.Max(0.05f, beatPeriod - spent);
            yield return new WaitForSeconds(rest);
        }
    }

    private IEnumerator SingleBeat()
    {
        if (_driver == null || !_driver.IsReady) yield break;

        yield return Pulse(chestChannel, lubFrequencyHz, lubGain, lubDurationSec);
        yield return new WaitForSeconds(lubDubGap);
        yield return Pulse(backChannel, dubFrequencyHz, dubGain, dubDurationSec);
    }

    // Short pulse with a soft attack/decay so it feels like a thump, not a click.
    private IEnumerator Pulse(int channel, float freqHz, float peakGain, float durationSec)
    {
        float attack = durationSec * 0.25f;
        float decay  = durationSec * 0.75f;
        float t = 0f;

        while (t < attack)
        {
            float k = t / attack;
            _driver.SetChannel(channel, peakGain * k, freqHz, SignalGeneratorType.Sin);
            t += Time.deltaTime;
            yield return null;
        }

        t = 0f;
        while (t < decay)
        {
            float k = 1f - (t / decay);
            _driver.SetChannel(channel, peakGain * k, freqHz, SignalGeneratorType.Sin);
            t += Time.deltaTime;
            yield return null;
        }

        _driver.SetChannelGain(channel, 0f);
    }

    private void Silence()
    {
        if (_driver == null || !_driver.IsReady) return;
        _driver.SetChannelGain(chestChannel, 0f);
        _driver.SetChannelGain(backChannel, 0f);
    }
}
