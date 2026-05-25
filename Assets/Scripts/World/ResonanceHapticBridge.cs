using System;
using UnityEngine;

public static class ResonanceHapticBridge
{
    public static event Action<ResonanceHapticSignal[]> SignalsEmitted;
    public static event Action<ResonanceHapticEvent> EventEmitted;

    public static ResonanceHapticSignal[] LastSignals { get; private set; }
    public static ResonanceHapticEvent LastEvent { get; private set; }
    public static float LastEmitTime { get; private set; } = -100f;
    public static float LastExplicitEmitTime { get; private set; } = -100f;

    private static int activePriority;
    private static float activeUntil = -100f;

    public static void Emit(ResonanceHapticSignal[] signals)
    {
        EmitSignals(ResonanceHapticSemantic.None, signals, 50);
    }

    public static bool Emit(ResonanceHapticEvent hapticEvent)
    {
        LastExplicitEmitTime = Time.time;
        if (!CanPublish(hapticEvent.Priority))
            return false;

        Publish(ToSignals(hapticEvent), hapticEvent);
        return true;
    }

    public static void EmitSignals(ResonanceHapticSemantic semantic, ResonanceHapticSignal[] signals, int priority)
    {
        LastExplicitEmitTime = Time.time;
        if (!CanPublish(priority))
            return;

        Publish(signals, InferEvent(semantic, signals, priority));
    }

    public static bool EmitAmbient(ResonanceHapticSignal[] signals, float suppressAfterExplicitSeconds = 0.55f)
    {
        if (Time.time - LastExplicitEmitTime < suppressAfterExplicitSeconds)
            return false;

        if (!CanPublish(10))
            return false;

        Publish(signals, InferEvent(ResonanceHapticSemantic.None, signals, 10));
        return true;
    }

    public static bool EmitAmbient(ResonanceHapticEvent hapticEvent, float suppressAfterExplicitSeconds = 0.55f)
    {
        if (Time.time - LastExplicitEmitTime < suppressAfterExplicitSeconds)
            return false;

        if (!CanPublish(hapticEvent.Priority))
            return false;

        Publish(ToSignals(hapticEvent), hapticEvent);
        return true;
    }

    public static void Stop()
    {
        EmitSignals(ResonanceHapticSemantic.Stop, new ResonanceHapticSignal[4]
        {
            new ResonanceHapticSignal(ResonanceHapticChannel.Chest, ResonanceHapticPattern.Pulse, 0f, 0f, 0f),
            new ResonanceHapticSignal(ResonanceHapticChannel.Back, ResonanceHapticPattern.Pulse, 0f, 0f, 0f),
            new ResonanceHapticSignal(ResonanceHapticChannel.LeftLeg, ResonanceHapticPattern.Pulse, 0f, 0f, 0f),
            new ResonanceHapticSignal(ResonanceHapticChannel.RightLeg, ResonanceHapticPattern.Pulse, 0f, 0f, 0f)
        }, 1000);
    }

    private static bool CanPublish(int priority)
    {
        return Time.time >= activeUntil || priority >= activePriority;
    }

    private static void Publish(ResonanceHapticSignal[] signals, ResonanceHapticEvent hapticEvent)
    {
        LastSignals = signals;
        LastEvent = hapticEvent;
        LastEmitTime = Time.time;
        activePriority = hapticEvent.Priority;
        activeUntil = Time.time + Mathf.Min(Mathf.Max(hapticEvent.DurationSeconds, 0.08f), 0.85f);
        EventEmitted?.Invoke(hapticEvent);
        SignalsEmitted?.Invoke(signals);
    }

    private static ResonanceHapticEvent InferEvent(ResonanceHapticSemantic semantic, ResonanceHapticSignal[] signals, int priority)
    {
        if (signals == null || signals.Length == 0)
            return new ResonanceHapticEvent(semantic, ResonanceHapticPattern.Pulse, 0f, 0f, 0f, priority);

        ResonanceHapticSignal strongest = signals[0];
        float amplitudeSum = 0f;
        float weightedFrequency = 0f;
        float duration = 0f;
        for (int i = 0; i < signals.Length; i++)
        {
            ResonanceHapticSignal signal = signals[i];
            amplitudeSum += signal.Amplitude;
            weightedFrequency += signal.FrequencyHz * signal.Amplitude;
            duration = Mathf.Max(duration, signal.DurationSeconds);
            if (signal.Amplitude > strongest.Amplitude)
                strongest = signal;
        }

        float averageAmplitude = Mathf.Clamp01(amplitudeSum / Mathf.Max(1, signals.Length));
        float frequency = amplitudeSum > 0.001f ? weightedFrequency / amplitudeSum : strongest.FrequencyHz;
        return new ResonanceHapticEvent(semantic, strongest.Pattern, averageAmplitude, frequency, duration, priority);
    }

    private static ResonanceHapticSignal[] ToSignals(ResonanceHapticEvent hapticEvent)
    {
        float amplitude = Mathf.Clamp01(hapticEvent.Amplitude);
        float chest = amplitude;
        float back = amplitude;
        float left = amplitude;
        float right = amplitude;

        if (hapticEvent.Directional)
        {
            Vector3 direction = hapticEvent.LocalDirection;
            direction.y = 0f;
            if (direction.sqrMagnitude > 0.01f)
                direction.Normalize();

            chest = Mathf.Clamp01(direction.z) * amplitude;
            back = Mathf.Clamp01(-direction.z) * amplitude;
            left = Mathf.Clamp01(-direction.x) * amplitude;
            right = Mathf.Clamp01(direction.x) * amplitude;

            float floor = amplitude * 0.12f * Mathf.Lerp(0.5f, 1f, hapticEvent.Confidence);
            chest = Mathf.Max(chest, floor);
            back = Mathf.Max(back, floor);
            left = Mathf.Max(left, floor);
            right = Mathf.Max(right, floor);
        }
        else
        {
            switch (hapticEvent.Semantic)
            {
                case ResonanceHapticSemantic.Rain:
                    chest *= 0.34f;
                    back *= 0.46f;
                    left *= 0.86f;
                    right *= 0.86f;
                    break;
                case ResonanceHapticSemantic.Storm:
                    chest *= 0.58f;
                    back *= 0.74f;
                    left *= 1f;
                    right *= 1f;
                    break;
                case ResonanceHapticSemantic.Lightning:
                    chest *= 0.86f;
                    back *= 1f;
                    left *= 0.74f;
                    right *= 0.74f;
                    break;
                case ResonanceHapticSemantic.Water:
                    chest *= 0.18f;
                    back *= 0.34f;
                    left *= 0.72f;
                    right *= 0.72f;
                    break;
            }
        }

        return new ResonanceHapticSignal[4]
        {
            new ResonanceHapticSignal(ResonanceHapticChannel.Chest, hapticEvent.Pattern, Mathf.Clamp01(chest), hapticEvent.FrequencyHz, hapticEvent.DurationSeconds),
            new ResonanceHapticSignal(ResonanceHapticChannel.Back, hapticEvent.Pattern, Mathf.Clamp01(back), hapticEvent.FrequencyHz, hapticEvent.DurationSeconds),
            new ResonanceHapticSignal(ResonanceHapticChannel.LeftLeg, hapticEvent.Pattern, Mathf.Clamp01(left), hapticEvent.FrequencyHz, hapticEvent.DurationSeconds),
            new ResonanceHapticSignal(ResonanceHapticChannel.RightLeg, hapticEvent.Pattern, Mathf.Clamp01(right), hapticEvent.FrequencyHz, hapticEvent.DurationSeconds)
        };
    }
}
