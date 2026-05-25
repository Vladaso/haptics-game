using System.Collections.Generic;
using UnityEngine;

public static class ResonanceSurveyMemory
{
    public sealed class Observation
    {
        public ResonanceSource Source;
        public ResonanceMaterialKind Kind;
        public string DisplayName;
        public Vector3 Position;
        public float Confidence;
        public float Noise;
        public float LastDistance;
        public float LastFirstBreak;
        public int ScanCount;
        public Vector3 LastShotOrigin;
        public Vector3 LastShotDirection;
    }

    private static readonly List<Observation> observations = new();
    private static readonly Dictionary<int, Observation> observationBySource = new();

    private static int totalShots;
    private static float modelConfidence;
    private static float noiseFloor;
    private static string recommendation = "Raise the kit and fire an offset shot.";

    public static IReadOnlyList<Observation> Observations => observations;
    public static int TotalShots => totalShots;
    public static float ModelConfidence => modelConfidence;
    public static float NoiseFloor => noiseFloor;
    public static string Recommendation => recommendation;

    public static void Clear()
    {
        observations.Clear();
        observationBySource.Clear();
        totalShots = 0;
        modelConfidence = 0f;
        noiseFloor = 0f;
        recommendation = "Raise the kit and fire an offset shot.";
    }

    public static void Record(Vector3 shotOrigin, Vector3 shotDirection, ResonanceScanMode mode, ResonanceScanResult result)
    {
        totalShots++;

        if (result == null || !result.HasHit || result.Source == null)
        {
            noiseFloor = Mathf.Clamp01(noiseFloor * 0.75f + 0.24f);
            recommendation = "No coherent first break. Step sideways or closer to a visible structure.";
            modelConfidence = RecalculateModelConfidence();
            return;
        }

        Observation observation = GetOrCreateObservation(result.Source);
        ResonanceMaterialProfile profile = result.Profile;
        float modeWeight = mode == ResonanceScanMode.Depth ? 1.16f : mode == ResonanceScanMode.Assay ? 1.08f : 0.94f;
        float quality = Mathf.Clamp01(result.Confidence * modeWeight * Mathf.Lerp(0.92f, 1.08f, result.Source.ResponseStrength));

        observation.Kind = profile.Kind;
        observation.DisplayName = profile.DisplayName;
        observation.Position = result.Source.transform.position;
        observation.LastDistance = result.DistanceMeters;
        observation.LastFirstBreak = result.EchoDelaySeconds;
        observation.LastShotOrigin = shotOrigin;
        observation.LastShotDirection = Vector3.ProjectOnPlane(shotDirection, Vector3.up).normalized;
        observation.ScanCount++;
        observation.Confidence = 1f - (1f - observation.Confidence) * (1f - quality * 0.58f);
        observation.Noise = Mathf.Clamp01(profile.Noise * (1.08f - result.Confidence * 0.45f));

        noiseFloor = Mathf.Clamp01(noiseFloor * 0.68f + observation.Noise * 0.32f);
        modelConfidence = RecalculateModelConfidence();
        recommendation = BuildRecommendation(mode, result, observation);
    }

    public static float ConfidenceFor(ResonanceSource source)
    {
        if (source == null)
            return 0f;

        Observation observation;
        return observationBySource.TryGetValue(source.GetInstanceID(), out observation)
            ? observation.Confidence
            : 0f;
    }

    public static string AcquisitionSummary()
    {
        if (totalShots <= 0)
            return "Shots:0  model:--  noise:--";

        return $"Shots:{totalShots}  model:{modelConfidence * 100f:0}%  noise:{noiseFloor * 100f:0}%";
    }

    public static string ClassificationSummary()
    {
        if (observations.Count == 0)
            return "No classified volume yet.";

        float stable = Mathf.Clamp01(ScoreFor(ResonanceMaterialKind.StableStone) + ScoreFor(ResonanceMaterialKind.CrackedStone) * 0.35f);
        float root = ScoreFor(ResonanceMaterialKind.LivingRoot);
        float crystal = ScoreFor(ResonanceMaterialKind.RichCrystal);
        float water = ScoreFor(ResonanceMaterialKind.WaterPocket);
        float rift = ScoreFor(ResonanceMaterialKind.UnstableRift);
        float relic = ScoreFor(ResonanceMaterialKind.HollowRelic);

        return $"Stone {stable * 100f:0}%  Root {root * 100f:0}%  Crystal {crystal * 100f:0}%  Water {water * 100f:0}%  Rift {rift * 100f:0}%  Relic {relic * 100f:0}%";
    }

    private static Observation GetOrCreateObservation(ResonanceSource source)
    {
        int key = source.GetInstanceID();
        Observation observation;
        if (observationBySource.TryGetValue(key, out observation))
            return observation;

        observation = new Observation
        {
            Source = source,
            Kind = source.MaterialKind,
            DisplayName = source.Profile.DisplayName,
            Position = source.transform.position,
            Confidence = 0f,
            Noise = source.Profile.Noise
        };
        observationBySource.Add(key, observation);
        observations.Add(observation);
        return observation;
    }

    private static float ScoreFor(ResonanceMaterialKind kind)
    {
        float score = 0f;
        for (int i = 0; i < observations.Count; i++)
        {
            Observation observation = observations[i];
            if (observation.Kind == kind)
                score = Mathf.Max(score, observation.Confidence);
        }

        return Mathf.Clamp01(score);
    }

    private static float RecalculateModelConfidence()
    {
        if (observations.Count == 0)
            return Mathf.Clamp01(totalShots * 0.04f);

        float combined = 0f;
        for (int i = 0; i < observations.Count; i++)
            combined = 1f - (1f - combined) * (1f - observations[i].Confidence * 0.38f);

        return Mathf.Clamp01(combined - noiseFloor * 0.18f);
    }

    private static string BuildRecommendation(ResonanceScanMode mode, ResonanceScanResult result, Observation observation)
    {
        if (observation.Kind == ResonanceMaterialKind.UnstableRift)
            return "Rift noise dominates. Back off and cross-shoot from the side.";

        if (mode != ResonanceScanMode.Depth && observation.Confidence < 0.72f)
            return "Weak classification. Switch to tomography depth and repeat from another angle.";

        if (observation.ScanCount < 2 && observation.Source != null && observation.Source.Recoverable)
            return "Take one offset assay to sharpen the recoverable volume.";

        if (result.Confidence >= 0.82f)
            return "Coherent model. Move to the highlighted sample and recover if assay is complete.";

        return "Move 3m laterally before the next shot to improve triangulation.";
    }
}
