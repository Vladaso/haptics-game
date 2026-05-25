using System;
using NAudio.Wave.SampleProviders;
using UnityEngine;

/// <summary>
/// Converts semantic resonance/weather/ecology haptic events into the 6-channel physical rig.
/// Plain C# class owned by HapticDriver; not a MonoBehaviour, so its lifetime is bound to the
/// driver and there is no possibility of the adapter failing to instantiate via component
/// lifecycle. HapticDriver constructs it in Start, calls Tick() each frame from Update, and
/// deactivates it in Cleanup.
/// </summary>
public sealed class ResonanceHapticDeviceAdapter
{
    private const int LogicalChannelCount = 4;
    private const int PhysicalChannelCount = 6;
    private const float DefaultDurationSeconds = 0.18f;
    private const float FootPulseToeDelaySeconds = 0.03f;
    private const float FootEchoToeDelaySeconds = 0.055f;
    private const float ExpiryPadSeconds = 0.08f;

    [Serializable]
    public struct Settings
    {
        public bool WriteTorsoWhenFree;
        public float TorsoGuardSeconds;
        public float GainScale;
        public float MaxPhysicalGain;
        public bool WarnOnTestSignal;

        public static Settings Default => new Settings
        {
            WriteTorsoWhenFree = true,
            TorsoGuardSeconds = 0.10f,
            GainScale = 0.75f,
            MaxPhysicalGain = 0.28f,
            WarnOnTestSignal = true,
        };
    }

    private readonly HapticDriver driver;
    private Settings settings;

    private readonly LogicalPlayback[] logical = new LogicalPlayback[LogicalChannelCount];
    private readonly float[] targetGains = new float[PhysicalChannelCount];
    private readonly float[] targetFrequencies = new float[PhysicalChannelCount];
    private readonly SignalGeneratorType[] targetWaveforms = new SignalGeneratorType[PhysicalChannelCount];
    private readonly bool[] targetTouched = new bool[PhysicalChannelCount];
    private readonly bool[] adapterHolding = new bool[PhysicalChannelCount];

    private ResonanceHapticSemantic lastSemantic = ResonanceHapticSemantic.None;
    private bool warnedTestSignal;
    private bool subscribed;

    public ResonanceHapticDeviceAdapter(HapticDriver driver, Settings settings)
    {
        this.driver = driver;
        this.settings = settings;
    }

    public void ApplySettings(Settings updated)
    {
        settings = updated;
    }

    public void Activate()
    {
        if (subscribed)
            return;
        ResonanceHapticBridge.EventEmitted += OnEventEmitted;
        ResonanceHapticBridge.SignalsEmitted += OnSignalsEmitted;
        subscribed = true;
    }

    public void Deactivate()
    {
        if (!subscribed)
            return;
        ResonanceHapticBridge.EventEmitted -= OnEventEmitted;
        ResonanceHapticBridge.SignalsEmitted -= OnSignalsEmitted;
        subscribed = false;
        SilenceAdapterOwnedChannels(includeTorso: false);
    }

    public void Tick(float now)
    {
        if (driver == null || !driver.IsReady)
            return;

        if (driver.UseTestSignal)
            return;

        Array.Clear(targetGains, 0, targetGains.Length);
        Array.Clear(targetFrequencies, 0, targetFrequencies.Length);
        Array.Clear(targetTouched, 0, targetTouched.Length);

        for (int i = 0; i < logical.Length; i++)
        {
            if (!logical[i].Active)
                continue;

            if (now > logical[i].StartTime + logical[i].DurationSeconds + FootEchoToeDelaySeconds + ExpiryPadSeconds)
            {
                logical[i].Active = false;
                continue;
            }

            RouteLogicalChannel(logical[i], now);
        }

        ApplyTargets();
    }

    private void OnEventEmitted(ResonanceHapticEvent hapticEvent)
    {
        lastSemantic = hapticEvent.Semantic;
        if (hapticEvent.Semantic == ResonanceHapticSemantic.Stop)
        {
            ClearLogical();
            SilenceAdapterOwnedChannels(includeTorso: true);
        }
    }

    private void OnSignalsEmitted(ResonanceHapticSignal[] signals)
    {
        if (driver == null || !driver.IsReady || signals == null)
            return;

        if (lastSemantic == ResonanceHapticSemantic.Stop)
        {
            ClearLogical();
            SilenceAdapterOwnedChannels(includeTorso: true);
            return;
        }

        if (driver.UseTestSignal)
        {
            if (settings.WarnOnTestSignal && !warnedTestSignal)
            {
                Debug.Log("[Haptic] Resonance event received while HapticDriver.useTestSignal was enabled. Disabling test signal so gameplay haptics can reach the device (toggle the inspector field to re-enable for hardware bring-up).");
                warnedTestSignal = true;
            }
            driver.UseTestSignal = false;
        }

        float now = Time.time;
        for (int i = 0; i < signals.Length; i++)
        {
            ResonanceHapticSignal signal = signals[i];
            int index = LogicalIndex(signal.Channel);
            if (index < 0)
                continue;

            if (signal.Amplitude <= 0.001f || signal.DurationSeconds <= 0f)
            {
                logical[index].Active = false;
                continue;
            }

            logical[index] = new LogicalPlayback
            {
                Active = true,
                Channel = signal.Channel,
                Pattern = signal.Pattern,
                Amplitude = Mathf.Clamp01(signal.Amplitude) * settings.GainScale,
                FrequencyHz = Mathf.Max(1f, signal.FrequencyHz),
                DurationSeconds = Mathf.Max(DefaultDurationSeconds, signal.DurationSeconds),
                StartTime = now
            };
        }
    }

    private void RouteLogicalChannel(LogicalPlayback playback, float now)
    {
        switch (playback.Channel)
        {
            case ResonanceHapticChannel.Chest:
                Accumulate(HapticBodyChannels.Chest, EvaluateEnvelope(playback, now, 0f) * playback.Amplitude, playback.FrequencyHz, Waveform(playback.Pattern));
                break;
            case ResonanceHapticChannel.Back:
                Accumulate(HapticBodyChannels.Back, EvaluateEnvelope(playback, now, 0f) * playback.Amplitude, playback.FrequencyHz, Waveform(playback.Pattern));
                break;
            case ResonanceHapticChannel.LeftLeg:
                RouteFootPair(HapticBodyChannels.FootAHeel, HapticBodyChannels.FootAToe, playback, now);
                break;
            case ResonanceHapticChannel.RightLeg:
                RouteFootPair(HapticBodyChannels.FootBHeel, HapticBodyChannels.FootBToe, playback, now);
                break;
        }
    }

    private void RouteFootPair(int heelChannel, int toeChannel, LogicalPlayback playback, float now)
    {
        float heelDelay = 0f;
        float toeDelay = 0f;
        float pairScale = 0.72f;

        switch (playback.Pattern)
        {
            case ResonanceHapticPattern.Pulse:
                toeDelay = FootPulseToeDelaySeconds;
                pairScale = 0.9f;
                break;
            case ResonanceHapticPattern.Echo:
                toeDelay = FootEchoToeDelaySeconds;
                pairScale = 0.86f;
                break;
            case ResonanceHapticPattern.Jitter:
                pairScale = 0.72f;
                break;
            case ResonanceHapticPattern.Noise:
                pairScale = 0.55f;
                break;
            case ResonanceHapticPattern.Heartbeat:
            case ResonanceHapticPattern.Resonance:
                pairScale = 0.68f;
                break;
        }

        SignalGeneratorType waveform = Waveform(playback.Pattern);
        float heelGain = EvaluateEnvelope(playback, now, heelDelay) * playback.Amplitude * pairScale;
        float toeGain = EvaluateEnvelope(playback, now, toeDelay) * playback.Amplitude * pairScale;
        float frequency = ModulatedFrequency(playback, now);

        Accumulate(heelChannel, heelGain, frequency, waveform);
        Accumulate(toeChannel, toeGain, frequency, waveform);
    }

    private float EvaluateEnvelope(LogicalPlayback playback, float now, float delaySeconds)
    {
        float t = now - playback.StartTime - delaySeconds;
        if (t < 0f)
            return 0f;

        float duration = Mathf.Max(0.08f, playback.DurationSeconds);
        float u = t / duration;
        if (u >= 1f)
            return 0f;

        switch (playback.Pattern)
        {
            case ResonanceHapticPattern.Pulse:
            case ResonanceHapticPattern.Echo:
                return AttackRelease(u, 0.18f);
            case ResonanceHapticPattern.Jitter:
                return AttackRelease(u, 0.12f) * (0.76f + 0.24f * Mathf.PerlinNoise(Time.time * 19.1f, (int)playback.Channel * 3.7f));
            case ResonanceHapticPattern.Heartbeat:
                return Mathf.Max(Peak(u, 0.10f, 0.06f), 0.62f * Peak(u, 0.32f, 0.08f));
            case ResonanceHapticPattern.Resonance:
                return SmoothWindow(u) * (0.65f + 0.35f * Mathf.Sin(Time.time * Mathf.PI * 4f));
            case ResonanceHapticPattern.Noise:
                return SmoothWindow(u) * (0.72f + 0.28f * Mathf.PerlinNoise(Time.time * 31.3f, (int)playback.Channel * 2.1f));
            default:
                return AttackRelease(u, 0.18f);
        }
    }

    private static float AttackRelease(float u, float attackFraction)
    {
        float attack = Mathf.Max(0.01f, attackFraction);
        if (u < attack)
            return Mathf.SmoothStep(0f, 1f, u / attack);

        float releaseU = Mathf.InverseLerp(attack, 1f, u);
        return 1f - Mathf.SmoothStep(0f, 1f, releaseU);
    }

    private static float SmoothWindow(float u)
    {
        float fadeIn = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u / 0.12f));
        float fadeOut = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((u - 0.82f) / 0.18f));
        return fadeIn * fadeOut;
    }

    private static float Peak(float u, float center, float width)
    {
        float x = (u - center) / Mathf.Max(0.001f, width);
        return Mathf.Exp(-x * x);
    }

    private float ModulatedFrequency(LogicalPlayback playback, float now)
    {
        float frequency = playback.FrequencyHz;
        if (playback.Pattern == ResonanceHapticPattern.Jitter || playback.Pattern == ResonanceHapticPattern.Noise)
        {
            float wobble = Mathf.PerlinNoise(now * 15.7f, (int)playback.Channel * 9.1f) - 0.5f;
            frequency *= 1f + wobble * 0.16f;
        }
        return Mathf.Clamp(frequency, 10f, 220f);
    }

    private static SignalGeneratorType Waveform(ResonanceHapticPattern pattern)
    {
        switch (pattern)
        {
            case ResonanceHapticPattern.Jitter: return SignalGeneratorType.SawTooth;
            case ResonanceHapticPattern.Noise:  return SignalGeneratorType.White;
            default:                            return SignalGeneratorType.Sin;
        }
    }

    private void Accumulate(int channel, float gain, float frequency, SignalGeneratorType waveform)
    {
        if ((uint)channel >= PhysicalChannelCount)
            return;

        gain = Mathf.Clamp(gain, 0f, settings.MaxPhysicalGain);
        if (gain <= 0.001f)
            return;

        if (!targetTouched[channel] || gain > targetGains[channel])
        {
            targetTouched[channel] = true;
            targetGains[channel] = gain;
            targetFrequencies[channel] = frequency;
            targetWaveforms[channel] = waveform;
        }
    }

    private void ApplyTargets()
    {
        for (int channel = 0; channel < PhysicalChannelCount; channel++)
        {
            if (targetTouched[channel])
            {
                if (CanWritePhysical(channel))
                {
                    driver.SetChannel(channel, targetGains[channel], targetFrequencies[channel], targetWaveforms[channel], HapticWriteSource.ResonanceAdapter);
                    adapterHolding[channel] = true;
                }
            }
            else if (adapterHolding[channel] && driver.GetLastWriteSource(channel) == HapticWriteSource.ResonanceAdapter && CanWritePhysical(channel))
            {
                driver.SetChannelGain(channel, 0f, HapticWriteSource.ResonanceAdapter);
                adapterHolding[channel] = false;
            }
            else if (driver.GetLastWriteSource(channel) != HapticWriteSource.ResonanceAdapter)
            {
                adapterHolding[channel] = false;
            }
        }
    }

    private bool CanWritePhysical(int channel)
    {
        if (driver == null || !driver.IsReady)
            return false;

        if ((uint)channel >= (uint)driver.ChannelCount)
            return false;

        bool torso = channel == HapticBodyChannels.Back || channel == HapticBodyChannels.Chest;
        if (!torso)
            return true;

        if (!settings.WriteTorsoWhenFree)
            return false;

        HapticWriteSource lastSource = driver.GetLastWriteSource(channel);
        if (lastSource == HapticWriteSource.ResonanceAdapter)
            return true;

        return !driver.WasRecentlyWrittenByOther(channel, HapticWriteSource.ResonanceAdapter, settings.TorsoGuardSeconds);
    }

    private void SilenceAdapterOwnedChannels(bool includeTorso)
    {
        if (driver == null || !driver.IsReady)
            return;

        SilenceIfOwned(HapticBodyChannels.FootAHeel);
        SilenceIfOwned(HapticBodyChannels.FootAToe);
        SilenceIfOwned(HapticBodyChannels.FootBHeel);
        SilenceIfOwned(HapticBodyChannels.FootBToe);

        if (includeTorso)
        {
            SilenceIfOwned(HapticBodyChannels.Back);
            SilenceIfOwned(HapticBodyChannels.Chest);
        }
    }

    private void SilenceIfOwned(int channel)
    {
        if ((uint)channel >= (uint)driver.ChannelCount)
            return;

        HapticWriteSource source = driver.GetLastWriteSource(channel);
        if (source == HapticWriteSource.ResonanceAdapter)
            driver.SetChannelGain(channel, 0f, HapticWriteSource.ResonanceAdapter);

        if ((uint)channel < (uint)adapterHolding.Length)
            adapterHolding[channel] = false;
    }

    private void ClearLogical()
    {
        for (int i = 0; i < logical.Length; i++)
            logical[i].Active = false;
    }

    private static int LogicalIndex(ResonanceHapticChannel channel)
    {
        switch (channel)
        {
            case ResonanceHapticChannel.Chest: return 0;
            case ResonanceHapticChannel.Back: return 1;
            case ResonanceHapticChannel.LeftLeg: return 2;
            case ResonanceHapticChannel.RightLeg: return 3;
            default: return -1;
        }
    }

    private struct LogicalPlayback
    {
        public bool Active;
        public ResonanceHapticChannel Channel;
        public ResonanceHapticPattern Pattern;
        public float Amplitude;
        public float FrequencyHz;
        public float DurationSeconds;
        public float StartTime;
    }
}
