using UnityEngine;
using System.Collections.Generic;

public enum EcosystemWeatherState
{
    Clear,
    Mist,
    MistRain,
    Rain,
    Storm
}

public readonly struct EcosystemSample
{
    public readonly float Rift;
    public readonly float Moisture;
    public readonly float Storm;
    public readonly float Shelter;
    public readonly float Predator;

    public EcosystemSample(float rift, float moisture, float storm, float shelter, float predator)
    {
        Rift = Mathf.Clamp01(rift);
        Moisture = Mathf.Clamp01(moisture);
        Storm = Mathf.Clamp01(storm);
        Shelter = Mathf.Clamp01(shelter);
        Predator = Mathf.Clamp01(predator);
    }
}

public static class EcosystemEnvironmentField
{
    private static EcosystemWeatherState weatherState = EcosystemWeatherState.Clear;
    private static float weatherIntensity;
    private static float lastLightningTime = -100f;
    private static Vector3 lastLightningPosition;
    private static readonly List<ResonanceSource> riftSources = new();
    private static readonly List<AnimalEcosystemDemoAgent> predatorAgents = new();
    private static float nextRiftRefreshTime;
    private static float nextPredatorRefreshTime;

    public static EcosystemWeatherState WeatherState => weatherState;
    public static float WeatherIntensity => weatherIntensity;
    public static float RecentLightning => Mathf.Clamp01(1f - (Time.time - lastLightningTime) / 7f);
    public static Vector3 LastLightningPosition => lastLightningPosition;

    public static void SetWeather(EcosystemWeatherState state, float intensity)
    {
        weatherState = state;
        weatherIntensity = Mathf.Clamp01(intensity);
    }

    public static void RegisterLightning(Vector3 position)
    {
        lastLightningTime = Time.time;
        lastLightningPosition = position;
    }

    public static EcosystemSample Sample(Vector3 position)
    {
        float rift = RiftPressure(position);
        float moisture = Moisture(position);
        float shelter = Shelter(position);
        float predator = PredatorPressure(position);
        float storm = StormPressure(position);
        return new EcosystemSample(rift, moisture, storm, shelter, predator);
    }

    private static float StormPressure(Vector3 position)
    {
        float pressure = weatherState == EcosystemWeatherState.Storm ? weatherIntensity
            : weatherState == EcosystemWeatherState.Rain || weatherState == EcosystemWeatherState.MistRain ? weatherIntensity * 0.45f
            : 0f;
        if (RecentLightning > 0f)
        {
            float distance = Vector3.Distance(position, lastLightningPosition);
            pressure = Mathf.Max(pressure, RecentLightning * Mathf.Exp(-distance * 0.07f));
        }

        return Mathf.Clamp01(pressure);
    }

    private static float RiftPressure(Vector3 position)
    {
        RefreshRiftSources();
        float pressure = 0f;
        for (int i = 0; i < riftSources.Count; i++)
        {
            ResonanceSource source = riftSources[i];
            if (source == null || source.Recovered)
                continue;

            float radius = source.MaterialKind == ResonanceMaterialKind.UnstableRift ? 18f : 7f;
            float weight = source.MaterialKind == ResonanceMaterialKind.UnstableRift ? 1f : 0.18f;
            float distance = Vector3.Distance(position, source.transform.position);
            pressure = Mathf.Max(pressure, weight * (1f - Mathf.Clamp01(distance / radius)));
        }

        return Mathf.Clamp01(pressure);
    }

    private static float Moisture(Vector3 position)
    {
        float moisture = weatherState == EcosystemWeatherState.Rain ? 0.62f * weatherIntensity
            : weatherState == EcosystemWeatherState.Storm ? 0.85f * weatherIntensity
            : weatherState == EcosystemWeatherState.MistRain ? 0.76f * weatherIntensity
            : weatherState == EcosystemWeatherState.Mist ? 0.48f * weatherIntensity
            : 0.08f;

        var zones = WaterZone.All;
        for (int i = 0; i < zones.Count; i++)
        {
            WaterZone zone = zones[i];
            if (zone == null)
                continue;

            float distance = zone.HorizontalDistance(position);
            moisture = Mathf.Max(moisture, 1f - Mathf.Clamp01(distance / 16f));
        }

        return Mathf.Clamp01(moisture);
    }

    private static float Shelter(Vector3 position)
    {
        Collider[] colliders = Physics.OverlapSphere(position, 5.2f, ~0, QueryTriggerInteraction.Ignore);
        float shelter = 0f;
        for (int i = 0; i < colliders.Length; i++)
        {
            Collider collider = colliders[i];
            if (collider == null)
                continue;

            Renderer renderer = collider.GetComponentInParent<Renderer>();
            if (renderer == null)
                continue;

            string text = renderer.name.ToLowerInvariant();
            if (renderer.sharedMaterial != null)
                text += " " + renderer.sharedMaterial.name.ToLowerInvariant();

            if (text.Contains("tree") || text.Contains("bush") || text.Contains("willow") || text.Contains("fir"))
                shelter = Mathf.Max(shelter, 1f - Mathf.Clamp01(Vector3.Distance(position, renderer.bounds.ClosestPoint(position)) / 5.2f));
        }

        return Mathf.Clamp01(shelter);
    }

    private static float PredatorPressure(Vector3 position)
    {
        RefreshPredatorAgents();
        float pressure = 0f;
        for (int i = 0; i < predatorAgents.Count; i++)
        {
            AnimalEcosystemDemoAgent agent = predatorAgents[i];
            if (agent == null)
                continue;

            float distance = Vector3.Distance(position, agent.transform.position);
            pressure = Mathf.Max(pressure, 1f - Mathf.Clamp01(distance / 13f));
        }

        return Mathf.Clamp01(pressure);
    }

    private static void RefreshRiftSources()
    {
        if (Time.time < nextRiftRefreshTime)
            return;

        nextRiftRefreshTime = Time.time + 1.25f;
        riftSources.Clear();
        ResonanceSource[] sources = Object.FindObjectsByType<ResonanceSource>(FindObjectsSortMode.None);
        for (int i = 0; i < sources.Length; i++)
        {
            ResonanceSource source = sources[i];
            if (source != null && !source.Recovered)
                riftSources.Add(source);
        }
    }

    private static void RefreshPredatorAgents()
    {
        if (Time.time < nextPredatorRefreshTime)
            return;

        nextPredatorRefreshTime = Time.time + 0.55f;
        predatorAgents.Clear();
        AnimalEcosystemDemoAgent[] agents = Object.FindObjectsByType<AnimalEcosystemDemoAgent>(FindObjectsSortMode.None);
        for (int i = 0; i < agents.Length; i++)
        {
            AnimalEcosystemDemoAgent agent = agents[i];
            if (agent != null && agent.Role == AnimalEcosystemRole.Predator)
                predatorAgents.Add(agent);
        }
    }
}
