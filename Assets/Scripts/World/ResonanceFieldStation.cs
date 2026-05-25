using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class ResonanceFieldStation : MonoBehaviour
{
    private const float VisualWaveSpeed = 34f;

    private static readonly List<ResonanceFieldStation> stations = new();

    private Renderer displayRenderer;
    private Renderer impactPlateRenderer;
    private Renderer telemetryRenderer;
    private Renderer[] geophoneRenderers = new Renderer[0];
    private LineRenderer[] cableLines = new LineRenderer[0];
    private LineRenderer[] traceLines = new LineRenderer[0];
    private MaterialPropertyBlock block;
    private Coroutine acquisitionRoutine;
    private int shotIndex;

    private Color displayBase = new Color(0.08f, 0.45f, 0.5f);
    private Color sensorBase = new Color(0.08f, 0.32f, 0.34f);
    private Color cableBase = new Color(0.02f, 0.025f, 0.026f);
    private Color traceBase = new Color(0.12f, 0.2f, 0.22f);

    private void OnEnable()
    {
        if (!stations.Contains(this))
            stations.Add(this);
    }

    private void OnDisable()
    {
        stations.Remove(this);
    }

    private void Awake()
    {
        block = new MaterialPropertyBlock();
    }

    public void Configure(Renderer display, Renderer impactPlate, Renderer telemetry, Renderer[] geophones, LineRenderer[] cables, LineRenderer[] traces)
    {
        displayRenderer = display;
        impactPlateRenderer = impactPlate;
        telemetryRenderer = telemetry;
        geophoneRenderers = geophones ?? new Renderer[0];
        cableLines = cables ?? new LineRenderer[0];
        traceLines = traces ?? new LineRenderer[0];

        SetRenderer(displayRenderer, displayBase, 0.45f);
        SetRenderer(telemetryRenderer, displayBase, 0.65f);
        for (int i = 0; i < geophoneRenderers.Length; i++)
            SetRenderer(geophoneRenderers[i], sensorBase, 0.2f);
        SetCableColors(cableBase, 0.55f);
        ResetTraceLines();
    }

    public static void NotifyShot(Vector3 origin, ResonanceScanResult result)
    {
        for (int i = 0; i < stations.Count; i++)
        {
            if (stations[i] != null)
                stations[i].Acquire(origin, result);
        }
    }

    private void Acquire(Vector3 origin, ResonanceScanResult result)
    {
        shotIndex++;
        if (acquisitionRoutine != null)
            StopCoroutine(acquisitionRoutine);

        acquisitionRoutine = StartCoroutine(AcquisitionSequence(origin, result, shotIndex));
    }

    private IEnumerator AcquisitionSequence(Vector3 origin, ResonanceScanResult result, int currentShot)
    {
        Color signal = result != null && result.HasHit
            ? EngineeringColorFor(result.Profile.Kind)
            : new Color(0.7f, 0.78f, 0.72f);

        SetRenderer(impactPlateRenderer, signal, 1.8f);
        SetRenderer(displayRenderer, signal, 1.2f);
        SetRenderer(telemetryRenderer, signal, 1.7f);
        SetCableColors(signal, 0.8f);
        ResetTraceLines();

        float[] delays = new float[geophoneRenderers.Length];
        for (int i = 0; i < geophoneRenderers.Length; i++)
        {
            Renderer geophone = geophoneRenderers[i];
            float distance = geophone != null ? Vector3.Distance(origin, geophone.transform.position) : 0f;
            delays[i] = Mathf.Clamp(distance / VisualWaveSpeed, 0.04f, 0.42f);
        }

        float elapsed = 0f;
        float duration = 0.86f;
        bool[] fired = new bool[geophoneRenderers.Length];
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            for (int i = 0; i < geophoneRenderers.Length; i++)
            {
                if (!fired[i] && elapsed >= delays[i])
                {
                    fired[i] = true;
                    StartCoroutine(FlashSensor(i, signal));
                }
            }

            float displayPulse = Mathf.Sin((elapsed * 18f) + currentShot) * 0.5f + 0.5f;
            SetRenderer(displayRenderer, Color.Lerp(displayBase, signal, displayPulse), Mathf.Lerp(0.45f, 1.6f, displayPulse));
            UpdateTraceLines(result, delays, elapsed, signal);
            yield return null;
        }

        SetRenderer(impactPlateRenderer, new Color(0.74f, 0.68f, 0.54f), 0.15f);
        SetRenderer(displayRenderer, displayBase, 0.45f);
        SetRenderer(telemetryRenderer, displayBase, 0.65f);
        SetCableColors(cableBase, 0.55f);
        acquisitionRoutine = null;
    }

    private IEnumerator FlashSensor(int index, Color signal)
    {
        Renderer geophone = index >= 0 && index < geophoneRenderers.Length ? geophoneRenderers[index] : null;
        LineRenderer cable = index >= 0 && index < cableLines.Length ? cableLines[index] : null;

        float elapsed = 0f;
        while (elapsed < 0.34f)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Sin(Mathf.Clamp01(elapsed / 0.34f) * Mathf.PI);
            SetRenderer(geophone, Color.Lerp(sensorBase, signal, t), Mathf.Lerp(0.2f, 2.2f, t));
            SetCableColor(cable, Color.Lerp(cableBase, signal, t), Mathf.Lerp(0.55f, 1f, t));
            yield return null;
        }

        SetRenderer(geophone, sensorBase, 0.2f);
        SetCableColor(cable, cableBase, 0.55f);
    }

    private void ResetTraceLines()
    {
        for (int i = 0; i < traceLines.Length; i++)
            SetTraceLine(i, null, 0f, 0f, traceBase);
    }

    private void UpdateTraceLines(ResonanceScanResult result, float[] delays, float elapsed, Color signal)
    {
        for (int i = 0; i < traceLines.Length; i++)
        {
            float delay = i < delays.Length ? delays[i] : 0.05f;
            float reveal = Mathf.InverseLerp(delay, delay + 0.52f, elapsed);
            SetTraceLine(i, result != null ? result.Waveform : null, reveal, delay, signal);
        }
    }

    private void SetTraceLine(int index, float[] waveform, float reveal, float delay, Color color)
    {
        LineRenderer line = index >= 0 && index < traceLines.Length ? traceLines[index] : null;
        if (line == null)
            return;

        const int pointCount = 28;
        line.positionCount = pointCount;
        line.startColor = Color.Lerp(traceBase, color, Mathf.Clamp01(reveal));
        line.endColor = line.startColor;

        float rowY = 0.615f - index * 0.052f;
        float z = -0.392f;
        for (int i = 0; i < pointCount; i++)
        {
            float x = Mathf.Lerp(-0.31f, 0.31f, i / (pointCount - 1f));
            float sample = 0f;
            float draw = Mathf.Clamp01((i / (pointCount - 1f)) / Mathf.Max(0.001f, reveal));
            if (waveform != null && waveform.Length > 0 && reveal > 0f)
            {
                int sampleIndex = Mathf.Clamp(Mathf.RoundToInt(draw * (waveform.Length - 1)), 0, waveform.Length - 1);
                sample = waveform[sampleIndex] - 0.5f;
            }

            float fade = i / (pointCount - 1f) <= reveal ? 1f : 0f;
            float arrivalKick = Mathf.Sin(Mathf.Clamp01(reveal) * Mathf.PI) * 0.008f;
            line.SetPosition(i, new Vector3(x, rowY + sample * 0.026f * fade + arrivalKick, z - delay * 0.012f));
        }
    }

    private void SetRenderer(Renderer targetRenderer, Color color, float emission)
    {
        if (targetRenderer == null)
            return;

        if (block == null)
            block = new MaterialPropertyBlock();

        targetRenderer.GetPropertyBlock(block);
        block.SetColor("_BaseColor", color);
        block.SetColor("_EmissionColor", color * emission);
        targetRenderer.SetPropertyBlock(block);
    }

    private void SetCableColors(Color color, float alpha)
    {
        for (int i = 0; i < cableLines.Length; i++)
            SetCableColor(cableLines[i], color, alpha);
    }

    private static void SetCableColor(LineRenderer line, Color color, float alpha)
    {
        if (line == null)
            return;

        Color visible = color;
        visible.a = Mathf.Clamp01(alpha);
        line.startColor = visible;
        line.endColor = visible;
    }

    private static Color EngineeringColorFor(ResonanceMaterialKind kind)
    {
        switch (kind)
        {
            case ResonanceMaterialKind.UnstableRift:
                return new Color(1f, 0.58f, 0.18f);
            case ResonanceMaterialKind.RichCrystal:
                return new Color(0.2f, 0.85f, 0.95f);
            case ResonanceMaterialKind.WaterPocket:
                return new Color(0.14f, 0.52f, 1f);
            case ResonanceMaterialKind.LivingRoot:
                return new Color(0.38f, 0.95f, 0.5f);
            case ResonanceMaterialKind.HollowRelic:
                return new Color(0.72f, 0.68f, 1f);
            case ResonanceMaterialKind.CrackedStone:
                return new Color(1f, 0.76f, 0.28f);
            default:
                return new Color(0.7f, 0.86f, 1f);
        }
    }
}
