using UnityEngine;

public static class ResonanceScanSimulator
{
    private const int WaveformSampleCount = 72;
    private const float WaveSpeedMetersPerSecond = 18f;

    public static ResonanceScanResult Scan(
        Vector3 scanOrigin,
        Vector3 scanForward,
        Transform playerTransform,
        float scanRadius,
        float focusAngleDegrees,
        ResonanceScanMode mode = ResonanceScanMode.Pulse)
    {
        ResonanceSource[] sources = Object.FindObjectsByType<ResonanceSource>(FindObjectsSortMode.None);
        ResonanceSource bestSource = null;
        float bestScore = 0f;
        float bestDistance = 0f;
        Vector3 bestDirection = Vector3.zero;

        Vector3 flatForward = Vector3.ProjectOnPlane(scanForward, Vector3.up).normalized;
        if (flatForward.sqrMagnitude < 0.01f && playerTransform != null)
            flatForward = Vector3.ProjectOnPlane(playerTransform.forward, Vector3.up).normalized;

        foreach (ResonanceSource source in sources)
        {
            if (source == null || !source.enabled || source.Recovered)
                continue;

            Vector3 offset = source.transform.position - scanOrigin;
            offset.y = 0f;
            float distance = offset.magnitude;
            if (distance <= 0.01f || distance > scanRadius)
                continue;

            Vector3 direction = offset / distance;
            float angle = Vector3.Angle(flatForward, direction);
            float focus = mode == ResonanceScanMode.Depth ? 0.85f : Mathf.InverseLerp(focusAngleDegrees, 0f, angle);
            float proximity = 1f - Mathf.Clamp01(distance / scanRadius);
            float radialFloor = mode == ResonanceScanMode.Assay ? 0.08f : 0.32f;
            float score = (radialFloor + focus * (1f - radialFloor)) * proximity * source.ResponseStrength;
            if (mode == ResonanceScanMode.Depth && source.Recoverable && !source.Revealed)
                score *= 1.45f;
            if (mode == ResonanceScanMode.Assay && angle <= focusAngleDegrees)
                score *= 1.2f;

            if (score > bestScore)
            {
                bestSource = source;
                bestScore = score;
                bestDistance = distance;
                bestDirection = direction;
            }
        }

        if (bestSource == null)
        {
            ResonanceScanResult empty = ResonanceScanResult.NoSignal();
            empty.BiologicalReturns = ScanBiological(scanOrigin, scanForward, scanRadius, focusAngleDegrees, mode);
            return empty;
        }

        ResonanceMaterialProfile profile = bestSource.Profile;
        float distancePenalty = Mathf.Clamp01(bestDistance / scanRadius) * 0.26f;
        float modeBonus = mode == ResonanceScanMode.Assay ? 0.13f : mode == ResonanceScanMode.Depth ? 0.05f : 0f;
        float confidence = Mathf.Clamp01(0.92f - profile.Noise * 0.42f - distancePenalty + bestScore * 0.26f + modeBonus);
        float echoDelay = bestDistance / WaveSpeedMetersPerSecond + profile.EchoDelaySeconds;
        float[] waveform = GenerateWaveform(profile, confidence, bestDistance);
        ResonanceHapticSignal[] haptics = GenerateHapticSignals(profile, confidence, bestDirection, playerTransform);

        ResonanceScanResult result = new ResonanceScanResult(
            bestSource,
            profile,
            bestDistance,
            confidence,
            echoDelay,
            bestDirection,
            waveform,
            haptics);
        result.BiologicalReturns = ScanBiological(scanOrigin, scanForward, scanRadius, focusAngleDegrees, mode);
        return result;
    }

    private static BiologicalReturn[] ScanBiological(
        Vector3 origin, Vector3 forward, float radius, float focusDeg, ResonanceScanMode mode)
    {
        var results = new System.Collections.Generic.List<BiologicalReturn>();
        Vector3 flatFwd = Vector3.ProjectOnPlane(forward, Vector3.up).normalized;
        if (flatFwd.sqrMagnitude < 0.01f) flatFwd = Vector3.forward;

        foreach (AnimalAgent agent in AnimalAgent.All)
        {
            if (agent == null) continue;
            float dist = Vector3.Distance(origin, agent.transform.position);
            if (dist > radius) continue;

            Vector3 offset = agent.transform.position - origin;
            offset.y = 0f;
            float angle = offset.sqrMagnitude > 0.01f
                ? Vector3.Angle(flatFwd, offset.normalized) : 0f;
            float focus = mode == ResonanceScanMode.Depth
                ? 0.8f
                : Mathf.InverseLerp(focusDeg, 0f, angle);
            if (focus < 0.05f && mode != ResonanceScanMode.Depth) continue;

            float proximity   = 1f - Mathf.Clamp01(dist / radius);
            float confidence  = Mathf.Clamp01(focus * proximity * 0.9f + 0.1f);

            results.Add(new BiologicalReturn(
                BiologicalReturn.SpeciesName(agent.Role),
                agent.SyncBehavior,
                agent.SyncFear,
                agent.SyncHunger,
                dist,
                confidence));
        }

        // Sort closest first
        results.Sort((a, b) => a.Distance.CompareTo(b.Distance));
        return results.ToArray();
    }

    public static float[] CreateFlatWaveform()
    {
        float[] samples = new float[WaveformSampleCount];
        for (int i = 0; i < samples.Length; i++)
            samples[i] = 0f;
        return samples;
    }

    private static float[] GenerateWaveform(ResonanceMaterialProfile profile, float confidence, float distance)
    {
        float[] samples = new float[WaveformSampleCount];
        float noiseScale = profile.Noise * (1.1f - confidence * 0.45f);

        for (int i = 0; i < samples.Length; i++)
        {
            float x = i / (samples.Length - 1f);
            float value = 0f;

            switch (profile.WaveformType)
            {
                case ResonanceWaveformType.SinglePeak:
                    value = Gaussian(x, 0.25f, 0.035f);
                    break;
                case ResonanceWaveformType.SplitPeak:
                    value = Gaussian(x, 0.25f, 0.032f) * 0.86f + Gaussian(x, 0.36f, 0.028f) * 0.78f;
                    break;
                case ResonanceWaveformType.DelayedEcho:
                    value = Gaussian(x, 0.21f, 0.035f) * 0.8f + Gaussian(x, 0.68f, 0.052f) * 0.72f;
                    break;
                case ResonanceWaveformType.Heartbeat:
                    value = Gaussian(x, 0.18f, 0.025f) * 0.85f + Gaussian(x, 0.29f, 0.018f) * 0.52f + Gaussian(x, 0.72f, 0.044f) * 0.42f;
                    break;
                case ResonanceWaveformType.Ringing:
                    value = Mathf.Sin(x * Mathf.PI * 18f) * Mathf.Exp(-x * 3.2f);
                    value = Mathf.Abs(value);
                    break;
                case ResonanceWaveformType.Damped:
                    value = Gaussian(x, 0.28f, 0.065f) * 0.68f + Gaussian(x, 0.52f, 0.12f) * 0.34f;
                    value += Mathf.Sin(x * Mathf.PI * 7f) * Mathf.Exp(-x * 2.7f) * 0.14f;
                    break;
                case ResonanceWaveformType.Noise:
                    value = Mathf.PerlinNoise(i * 0.37f, distance * 0.19f) * 1.35f - 0.16f;
                    break;
            }

            float noise = (Mathf.PerlinNoise(i * 0.31f, (int)profile.Kind * 1.77f + distance) - 0.5f) * noiseScale;
            samples[i] = Mathf.Clamp01(value * Mathf.Lerp(0.65f, 1f, confidence) + noise);
        }

        return samples;
    }

    private static ResonanceHapticSignal[] GenerateHapticSignals(
        ResonanceMaterialProfile profile,
        float confidence,
        Vector3 worldDirection,
        Transform playerTransform)
    {
        Vector3 localDirection = worldDirection;
        if (playerTransform != null)
            localDirection = playerTransform.InverseTransformDirection(worldDirection);

        localDirection.y = 0f;
        if (localDirection.sqrMagnitude > 0.01f)
            localDirection.Normalize();

        float front = Mathf.Clamp01(localDirection.z);
        float back = Mathf.Clamp01(-localDirection.z);
        float left = Mathf.Clamp01(-localDirection.x);
        float right = Mathf.Clamp01(localDirection.x);
        float baseAmplitude = Mathf.Lerp(0.26f, 0.92f, confidence) * profile.ResponseStrength;
        float duration = Mathf.Lerp(0.16f, 0.42f, confidence);

        ResonanceHapticPattern pattern = ResonanceHapticPattern.Pulse;
        float chest = front * baseAmplitude;
        float rear = back * baseAmplitude;
        float leftLeg = left * baseAmplitude;
        float rightLeg = right * baseAmplitude;

        switch (profile.Kind)
        {
            case ResonanceMaterialKind.CrackedStone:
                pattern = ResonanceHapticPattern.Jitter;
                leftLeg = Mathf.Max(leftLeg, baseAmplitude * 0.56f);
                rightLeg = Mathf.Max(rightLeg, baseAmplitude * 0.56f);
                duration *= 1.08f;
                break;
            case ResonanceMaterialKind.HollowRelic:
                pattern = ResonanceHapticPattern.Echo;
                chest = Mathf.Max(chest, baseAmplitude * 0.5f);
                rear = Mathf.Max(rear, baseAmplitude * 0.82f);
                duration *= 1.35f;
                break;
            case ResonanceMaterialKind.LivingRoot:
                pattern = ResonanceHapticPattern.Heartbeat;
                chest = Mathf.Max(chest, baseAmplitude * 0.7f);
                rear = Mathf.Max(rear, baseAmplitude * 0.46f);
                duration *= 1.5f;
                break;
            case ResonanceMaterialKind.RichCrystal:
                pattern = ResonanceHapticPattern.Resonance;
                chest = Mathf.Max(chest, baseAmplitude * 0.48f);
                rear = Mathf.Max(rear, baseAmplitude * 0.38f);
                leftLeg = Mathf.Max(leftLeg, baseAmplitude * 0.32f);
                rightLeg = Mathf.Max(rightLeg, baseAmplitude * 0.32f);
                duration *= 1.25f;
                break;
            case ResonanceMaterialKind.WaterPocket:
                pattern = ResonanceHapticPattern.Echo;
                chest = Mathf.Max(chest, baseAmplitude * 0.36f);
                rear = Mathf.Max(rear, baseAmplitude * 0.48f);
                leftLeg = Mathf.Max(leftLeg, baseAmplitude * 0.52f);
                rightLeg = Mathf.Max(rightLeg, baseAmplitude * 0.52f);
                duration *= 1.45f;
                break;
            case ResonanceMaterialKind.UnstableRift:
                pattern = ResonanceHapticPattern.Noise;
                chest = Mathf.Max(chest, baseAmplitude * 0.74f);
                rear = Mathf.Max(rear, baseAmplitude * 0.86f);
                leftLeg = Mathf.Max(leftLeg, baseAmplitude * 0.72f);
                rightLeg = Mathf.Max(rightLeg, baseAmplitude * 0.68f);
                duration *= 1.6f;
                break;
        }

        return new ResonanceHapticSignal[4]
        {
            new ResonanceHapticSignal(ResonanceHapticChannel.Chest, pattern, Mathf.Clamp01(chest), profile.BaseFrequencyHz, duration),
            new ResonanceHapticSignal(ResonanceHapticChannel.Back, pattern, Mathf.Clamp01(rear), profile.BaseFrequencyHz, duration),
            new ResonanceHapticSignal(ResonanceHapticChannel.LeftLeg, pattern, Mathf.Clamp01(leftLeg), profile.BaseFrequencyHz, duration),
            new ResonanceHapticSignal(ResonanceHapticChannel.RightLeg, pattern, Mathf.Clamp01(rightLeg), profile.BaseFrequencyHz, duration)
        };
    }

    private static float Gaussian(float x, float mean, float width)
    {
        float n = (x - mean) / Mathf.Max(width, 0.001f);
        return Mathf.Exp(-n * n);
    }
}
