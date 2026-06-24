using System;
using System.Collections.Generic;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using UnityEngine;

[RequireComponent(typeof(HeartbeatHaptic))]
[RequireComponent(typeof(SnakebiteHaptic))]
[RequireComponent(typeof(RisingPulseHaptic))]
public class HapticDriver : MonoBehaviour
{
    // Hard ceiling enforced inside SetChannel/SetChannelGain to protect the Hamso actuators.
    // Every write path — adapter, direct writer, test signal — passes through this clamp
    // before reaching ASIO, so no caller can burn out a coil regardless of what they request.
    // Set to 0.25: the 0.15 rework cap roughly halved the felt intensity, so it was raised
    // back toward the original 0.30 strength while staying a little under it for headroom.
    public const float HardwareMaxGain = 0.25f;

    [Header("Device")]
    [SerializeField] private string asioDriverName = "Hamso Multi Haptic Engine";
    [SerializeField] private int sampleRate = 48000;

    [Tooltip("When no ASIO device is found, run in visualization-only mode with this many virtual channels so the on-screen visualizer and gameplay haptics still work without hardware.")]
    [SerializeField, Range(1, 12)] private int fallbackChannelCount = 6;

    [Header("Live test signal — editable while Play is running")]
    [Tooltip("When enabled, the inspector sliders below drive a single channel for bring-up testing. Turn off to let demo scripts (heartbeat, snakebite, ...) own the channels.")]
    [SerializeField] private bool useTestSignal = false;

    [Tooltip("Which output channel receives the signal. 0 and 1 are wired to your two soldered actuators.")]
    [SerializeField, Range(0, 11)] private int channelToDrive = 0;

    [Tooltip("Frequency in Hz. Typical haptic feel range: 30–300 Hz.")]
    [SerializeField, Range(20f, 500f)] private float frequencyHz = 100f;

    [Tooltip("Output gain. Hard-capped at HardwareMaxGain (0.25) in SetChannel to protect the actuators.")]
    [SerializeField, Range(0f, HardwareMaxGain)] private float gain = 0.025f;

    [SerializeField] private SignalGeneratorType waveform = SignalGeneratorType.Sin;

    [Header("Resonance Adapter (tuning)")]
    [Tooltip("If true, the adapter is allowed to write torso channels when no direct driver has touched them in the guard window.")]
    [SerializeField] private bool adapterWriteTorsoWhenFree = true;
    [SerializeField, Range(0.02f, 0.35f)] private float adapterTorsoGuardSeconds = 0.10f;
    [SerializeField, Range(0.05f, 1f)] private float adapterGainScale = 0.75f;
    [Tooltip("Adapter's own gain ceiling. Still hard-capped at HardwareMaxGain (0.25) by SetChannel regardless.")]
    [SerializeField, Range(0.05f, HardwareMaxGain)] private float adapterMaxPhysicalGain = 0.25f;
    [SerializeField] private bool adapterWarnOnTestSignal = true;

    private AsioOut _asio;
    private List<SignalGenerator> _generators;
    private ChannelState[] _state;
    private float[] _lastWriteTimes;
    private HapticWriteSource[] _lastWriteSources;
    private ResonanceHapticDeviceAdapter _adapter;

    public int ChannelCount => _state?.Length ?? 0;
    public bool IsReady => _state != null;

    public bool UseTestSignal
    {
        get => useTestSignal;
        set => useTestSignal = value;
    }

    public IReadOnlyList<ChannelState> Channels => _state;

    public readonly struct ChannelState
    {
        public readonly float Gain;
        public readonly float FrequencyHz;
        public readonly SignalGeneratorType Waveform;

        public ChannelState(float gain, float frequencyHz, SignalGeneratorType waveform)
        {
            Gain = gain;
            FrequencyHz = frequencyHz;
            Waveform = waveform;
        }
    }

    public static string GetChannelLabel(int channel)
    {
        switch (channel)
        {
            case HapticBodyChannels.Back:      return "Back";
            case HapticBodyChannels.Chest:     return "Chest";
            case HapticBodyChannels.FootAHeel: return "Foot A Heel";
            case HapticBodyChannels.FootAToe:  return "Foot A Toe";
            case HapticBodyChannels.FootBHeel: return "Foot B Heel";
            case HapticBodyChannels.FootBToe:  return "Foot B Toe";
            default: return $"Ch {channel}";
        }
    }

    void Start()
    {
        int channels = fallbackChannelCount;
        bool deviceReady = false;

        // Any failure here (driver missing, installed-but-box-unplugged, Init/Play throwing)
        // must drop cleanly into visualization-only mode so the on-screen scope still runs.
        try
        {
            var available = AsioOut.GetDriverNames();
            Debug.Log($"[Haptic] Available ASIO drivers: [{string.Join(", ", available)}]");

            if (Array.IndexOf(available, asioDriverName) >= 0)
            {
                _asio = new AsioOut(asioDriverName);
                int deviceChannels = _asio.DriverOutputChannelCount;
                if (deviceChannels <= 0)
                    throw new Exception($"driver reported {deviceChannels} output channels (box not connected?)");

                channels = deviceChannels;
                _generators = new List<SignalGenerator>(channels);
                for (int i = 0; i < channels; i++)
                {
                    _generators.Add(new SignalGenerator(sampleRate, 1)
                    {
                        Type = waveform,
                        Frequency = frequencyHz,
                        Gain = 0.0,
                    });
                }

                var mux = new MultiplexingSampleProvider(_generators, channels);
                _asio.Init(mux);
                _asio.Play();
                deviceReady = true;
                Debug.Log($"[Haptic] Opened '{asioDriverName}' — {channels} output channels at {sampleRate} Hz.");
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[Haptic] ASIO device unavailable ({e.Message}). Falling back to visualization-only mode.");
            try { _asio?.Dispose(); } catch { }
            _asio = null;
            _generators = null;
            channels = fallbackChannelCount;
            deviceReady = false;
        }

        if (!deviceReady)
            Debug.LogWarning($"[Haptic] Visualization-only mode with {fallbackChannelCount} virtual channels — the on-screen scope runs; there is no physical output.");

        if (channelToDrive >= channels)
        {
            Debug.LogWarning($"[Haptic] channelToDrive {channelToDrive} >= channel count {channels}. Clamping.");
            channelToDrive = channels - 1;
        }

        _state = new ChannelState[channels];
        _lastWriteTimes = new float[channels];
        _lastWriteSources = new HapticWriteSource[channels];
        for (int i = 0; i < channels; i++)
        {
            _state[i] = new ChannelState(0f, frequencyHz, waveform);
            _lastWriteTimes[i] = -1000f;
            _lastWriteSources[i] = HapticWriteSource.Direct;
        }

        _adapter = new ResonanceHapticDeviceAdapter(this, new ResonanceHapticDeviceAdapter.Settings
        {
            WriteTorsoWhenFree = adapterWriteTorsoWhenFree,
            TorsoGuardSeconds = adapterTorsoGuardSeconds,
            GainScale = adapterGainScale,
            MaxPhysicalGain = adapterMaxPhysicalGain,
            WarnOnTestSignal = adapterWarnOnTestSignal,
        });
        _adapter.Activate();
        Debug.Log("[Haptic] ResonanceHapticDeviceAdapter created and activated by HapticDriver.");
    }

    private bool _wasTestSignalActive;

    void Update()
    {
        if (_state != null && useTestSignal)
        {
            for (int i = 0; i < _state.Length; i++)
            {
                float channelGain = (i == channelToDrive) ? gain : 0f;
                SetChannel(i, channelGain, frequencyHz, waveform, HapticWriteSource.TestSignal);
            }
            _wasTestSignalActive = true;
        }
        else if (_wasTestSignalActive && _state != null)
        {
            // Test signal just flipped off — silence any channel we still own so the
            // last-written gain doesn't keep humming. Without this, the generator
            // sits at whatever value the last frame wrote.
            for (int i = 0; i < _state.Length; i++)
                if (GetLastWriteSource(i) == HapticWriteSource.TestSignal)
                    SetChannelGain(i, 0f, HapticWriteSource.TestSignal);
            _wasTestSignalActive = false;
        }

        _adapter?.Tick(Time.time);
    }

    public void SetChannel(int channel, float channelGain, float channelFrequencyHz, SignalGeneratorType channelWaveform = SignalGeneratorType.Sin)
    {
        SetChannel(channel, channelGain, channelFrequencyHz, channelWaveform, HapticWriteSource.Direct);
    }

    public void SetChannel(int channel, float channelGain, float channelFrequencyHz, SignalGeneratorType channelWaveform, HapticWriteSource source)
    {
        if (_state == null) return;
        if ((uint)channel >= (uint)_state.Length) return;

        channelGain = ClampGain(channelGain);
        if (_generators != null)
        {
            var g = _generators[channel];
            g.Type = channelWaveform;
            g.Frequency = channelFrequencyHz;
            g.Gain = channelGain;
        }
        _state[channel] = new ChannelState(channelGain, channelFrequencyHz, channelWaveform);
        RecordWrite(channel, source);
    }

    public void SetChannelGain(int channel, float channelGain)
    {
        SetChannelGain(channel, channelGain, HapticWriteSource.Direct);
    }

    public void SetChannelGain(int channel, float channelGain, HapticWriteSource source)
    {
        if (_state == null) return;
        if ((uint)channel >= (uint)_state.Length) return;
        channelGain = ClampGain(channelGain);
        if (_generators != null) _generators[channel].Gain = channelGain;
        var prev = _state[channel];
        _state[channel] = new ChannelState(channelGain, prev.FrequencyHz, prev.Waveform);
        RecordWrite(channel, source);
    }

    private bool _warnedClamp;
    private float ClampGain(float requested)
    {
        // Safety clamp lives in HapticMath (unit-tested). Warn-once logging stays here.
        if (requested > HardwareMaxGain && !_warnedClamp)
        {
            _warnedClamp = true;
            Debug.LogWarning($"[Haptic] Gain {requested:F2} clamped to {HardwareMaxGain:F2} (actuator burn-out protection). Shown once per session.");
        }
        return HapticMath.ClampGain(requested, HardwareMaxGain);
    }

    public void SilenceAll()
    {
        if (_state == null) return;
        for (int i = 0; i < _state.Length; i++)
            SetChannelGain(i, 0f, HapticWriteSource.Direct);
    }

    public bool WasRecentlyWrittenByOther(int channel, HapticWriteSource source, float windowSeconds)
    {
        if (_lastWriteTimes == null || _lastWriteSources == null) return false;
        if ((uint)channel >= (uint)_lastWriteTimes.Length) return false;
        if (_lastWriteSources[channel] == source) return false;
        return Time.time - _lastWriteTimes[channel] <= Mathf.Max(0f, windowSeconds);
    }

    public HapticWriteSource GetLastWriteSource(int channel)
    {
        if (_lastWriteSources == null) return HapticWriteSource.Direct;
        if ((uint)channel >= (uint)_lastWriteSources.Length) return HapticWriteSource.Direct;
        return _lastWriteSources[channel];
    }

    public float GetLastWriteTime(int channel)
    {
        if (_lastWriteTimes == null) return -1000f;
        if ((uint)channel >= (uint)_lastWriteTimes.Length) return -1000f;
        return _lastWriteTimes[channel];
    }

    private void RecordWrite(int channel, HapticWriteSource source)
    {
        if (_lastWriteTimes == null || _lastWriteSources == null) return;
        if ((uint)channel >= (uint)_lastWriteTimes.Length) return;
        _lastWriteTimes[channel] = Time.time;
        _lastWriteSources[channel] = source;
    }

    void OnApplicationQuit() => Cleanup();
    void OnDestroy() => Cleanup();

    private void Cleanup()
    {
        try { _adapter?.Deactivate(); } catch { }
        _adapter = null;
        try { _asio?.Stop(); } catch { }
        try { _asio?.Dispose(); } catch { }
        _asio = null;
        _generators = null;
        _state = null;
        _lastWriteTimes = null;
        _lastWriteSources = null;
    }
}
