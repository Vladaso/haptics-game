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
    [Header("Device")]
    [SerializeField] private string asioDriverName = "Hamso Multi Haptic Engine";
    [SerializeField] private int sampleRate = 48000;

    [Tooltip("When no ASIO device is found, run in visualization-only mode with this many virtual channels so the on-screen visualizer and gameplay haptics still work without hardware.")]
    [SerializeField, Range(1, 12)] private int fallbackChannelCount = 6;

    [Header("Live test signal — editable while Play is running")]
    [Tooltip("When enabled, the inspector sliders below drive a single channel for bring-up testing. Turn off to let demo scripts (heartbeat, snakebite, ...) own the channels.")]
    [SerializeField] private bool useTestSignal = true;

    [Tooltip("Which output channel receives the signal. 0 and 1 are wired to your two soldered actuators.")]
    [SerializeField, Range(0, 11)] private int channelToDrive = 0;

    [Tooltip("Frequency in Hz. Typical haptic feel range: 30–300 Hz.")]
    [SerializeField, Range(20f, 500f)] private float frequencyHz = 100f;

    [Tooltip("Output gain. Start small — actuators are not speakers.")]
    [SerializeField, Range(0f, 0.5f)] private float gain = 0.05f;

    [SerializeField] private SignalGeneratorType waveform = SignalGeneratorType.Sin;

    private AsioOut _asio;
    private List<SignalGenerator> _generators;
    private ChannelState[] _state;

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
        for (int i = 0; i < channels; i++)
            _state[i] = new ChannelState(0f, frequencyHz, waveform);
    }

    void Update()
    {
        if (_state == null || !useTestSignal) return;

        for (int i = 0; i < _state.Length; i++)
        {
            float channelGain = (i == channelToDrive) ? gain : 0f;
            if (_generators != null)
            {
                var g = _generators[i];
                g.Type = waveform;
                g.Frequency = frequencyHz;
                g.Gain = channelGain;
            }
            _state[i] = new ChannelState(channelGain, frequencyHz, waveform);
        }
    }

    public void SetChannel(int channel, float channelGain, float channelFrequencyHz, SignalGeneratorType channelWaveform = SignalGeneratorType.Sin)
    {
        if (_state == null) return;
        if ((uint)channel >= (uint)_state.Length) return;

        if (_generators != null)
        {
            var g = _generators[channel];
            g.Type = channelWaveform;
            g.Frequency = channelFrequencyHz;
            g.Gain = channelGain;
        }
        _state[channel] = new ChannelState(channelGain, channelFrequencyHz, channelWaveform);
    }

    public void SetChannelGain(int channel, float channelGain)
    {
        if (_state == null) return;
        if ((uint)channel >= (uint)_state.Length) return;
        if (_generators != null) _generators[channel].Gain = channelGain;
        var prev = _state[channel];
        _state[channel] = new ChannelState(channelGain, prev.FrequencyHz, prev.Waveform);
    }

    public void SilenceAll()
    {
        if (_state == null) return;
        for (int i = 0; i < _state.Length; i++)
        {
            if (_generators != null) _generators[i].Gain = 0.0;
            var prev = _state[i];
            _state[i] = new ChannelState(0f, prev.FrequencyHz, prev.Waveform);
        }
    }

    void OnApplicationQuit() => Cleanup();
    void OnDestroy() => Cleanup();

    private void Cleanup()
    {
        try { _asio?.Stop(); } catch { }
        try { _asio?.Dispose(); } catch { }
        _asio = null;
        _generators = null;
        _state = null;
    }
}
