using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class ResonanceProbeHud : MonoBehaviour
{
    private static ResonanceProbeHud instance;

    private GameObject panel;
    private GameObject reticle;
    private TextMeshProUGUI modeText;
    private TextMeshProUGUI statusText;
    private TextMeshProUGUI objectiveText;
    private TextMeshProUGUI resultText;
    private TextMeshProUGUI diagnosticText;
    private TextMeshProUGUI inventoryText;
    private TextMeshProUGUI hintText;
    private TextMeshProUGUI surveyText;
    private TextMeshProUGUI classificationText;
    private ResonanceWaveformGraphic waveform;

    public static ResonanceProbeHud Ensure()
    {
        if (instance != null && instance.panel != null && instance.waveform != null)
            return instance;

        if (instance != null)
            Destroy(instance.gameObject);

        GameObject go = new GameObject("Resonance Probe HUD");
        instance = go.AddComponent<ResonanceProbeHud>();
        instance.Build();
        return instance;
    }

    public static void DestroyExisting()
    {
        ResonanceProbeHud[] huds = FindObjectsByType<ResonanceProbeHud>(FindObjectsSortMode.None);
        for (int i = 0; i < huds.Length; i++)
        {
            if (huds[i] != null)
                Destroy(huds[i].gameObject);
        }

        instance = null;
    }

    private void OnDestroy()
    {
        if (instance == this)
            instance = null;
    }

    public void SetArmed(bool armed)
    {
        SetArmed(armed, ResonanceScanMode.Pulse, string.Empty, string.Empty, string.Empty);
    }

    public void SetArmed(bool armed, ResonanceScanMode mode, string inventory, string objective, string survey = "")
    {
        if (panel != null)
            panel.SetActive(armed);

        if (reticle != null)
            reticle.SetActive(armed);

        if (!armed)
        {
            statusText.text = "Surveyor stowed.";
            return;
        }

        ApplyContext(mode, inventory, objective, string.Empty, survey, "No classified volume yet.");
        resultText.text = "No scan yet";
        diagnosticText.text = "LMB/F fires the impulse source. Static geometry is dim context; warm traces mark biological and rift evidence.";
        waveform.SetSamples(ResonanceScanSimulator.CreateFlatWaveform(), new Color(0.55f, 0.7f, 0.85f, 0.7f));
    }

    public void ShowCooldown(float secondsRemaining)
    {
        ShowCooldown(secondsRemaining, ResonanceScanMode.Pulse, string.Empty, string.Empty, string.Empty);
    }

    public void ShowCooldown(float secondsRemaining, ResonanceScanMode mode, string inventory, string objective, string hint, string survey = "", string classification = "")
    {
        if (panel != null)
            panel.SetActive(true);

        ApplyContext(mode, inventory, objective, hint, survey, classification);
        statusText.text = $"Capacitors recovering: {secondsRemaining:0.0}s";
    }

    public void ShowMode(ResonanceScanMode mode, string inventory, string objective, string hint, string survey = "", string classification = "")
    {
        if (panel != null)
            panel.SetActive(true);

        ApplyContext(mode, inventory, objective, hint, survey, classification);
    }

    public void ShowInteraction(string message, ResonanceScanMode mode, string inventory, string objective, string survey = "", string classification = "")
    {
        if (panel != null)
            panel.SetActive(true);

        ApplyContext(mode, inventory, objective, message, survey, classification);
        resultText.text = string.IsNullOrEmpty(message) ? "No interaction" : message;
    }

    public void ShowResult(ResonanceScanResult result)
    {
        ShowResult(result, ResonanceScanMode.Pulse, string.Empty, string.Empty, string.Empty);
    }

    public void ShowResult(ResonanceScanResult result, ResonanceScanMode mode, string inventory, string objective, string hint, string survey = "", string classification = "", string recommendation = "")
    {
        if (panel != null)
            panel.SetActive(true);

        ApplyContext(mode, inventory, objective, hint, survey, classification);

        string bio = result != null ? FormatBiologicalReturns(result.BiologicalReturns) : string.Empty;

        if (result == null || !result.HasHit)
        {
            resultText.text = "No coherent return";
            string noSig = string.IsNullOrEmpty(recommendation)
                ? "The pulse dissipated without a stable echo."
                : recommendation;
            diagnosticText.text = string.IsNullOrEmpty(bio) ? noSig : $"{noSig}\n{bio}";
            waveform.SetSamples(ResonanceScanSimulator.CreateFlatWaveform(), new Color(0.55f, 0.7f, 0.85f, 0.7f));
            return;
        }

        string assayText = string.Empty;
        if (result.Source != null && result.Source.Recoverable)
            assayText = $"  |  assay {result.Source.CoherentScanCount}/{result.Source.ScansRequiredToRecover}";

        resultText.text = $"{result.Profile.DisplayName}  |  confidence {result.Confidence * 100f:0}%  |  first break {result.EchoDelaySeconds:0.00}s  |  offset {result.DistanceMeters:0.0}m{assayText}";

        string diagBase = $"{ModeResultPrefix(mode)} {result.Profile.DiagnosticText}";
        diagnosticText.text = string.IsNullOrEmpty(bio)
            ? $"{diagBase} {recommendation}"
            : $"{diagBase}\n{bio}";

        waveform.SetSamples(result.Waveform, result.Profile.SignalColor);
    }

    private static string FormatBiologicalReturns(BiologicalReturn[] bio)
    {
        if (bio == null || bio.Length == 0) return string.Empty;
        var sb = new System.Text.StringBuilder();
        sb.Append("<color=#7fff9a>BIOLOGICAL:</color>");
        int shown = System.Math.Min(bio.Length, 3); // cap at 3 lines
        for (int i = 0; i < shown; i++)
        {
            BiologicalReturn b = bio[i];
            string fearBar    = DriveBar(b.Fear);
            string hungerBar  = DriveBar(b.Hunger);
            sb.Append($"\n  {b.Species} ({b.Behavior}) "
                    + $"Fear {fearBar} {b.Fear:0.00}  "
                    + $"Hunger {hungerBar} {b.Hunger:0.00}  "
                    + $"@ {b.Distance:0.0}m");
        }
        if (bio.Length > shown) sb.Append($"\n  +{bio.Length - shown} more");
        return sb.ToString();
    }

    private static string DriveBar(float v)
    {
        int filled = Mathf.RoundToInt(v * 5f);
        return new string('▓', filled) + new string('░', 5 - filled);
    }

    private void Build()
    {
        Canvas canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 40;

        CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280f, 720f);
        scaler.matchWidthOrHeight = 0.5f;

        panel = new GameObject("Panel", typeof(RectTransform), typeof(Image));
        panel.transform.SetParent(transform, false);
        panel.SetActive(false);
        RectTransform panelRect = panel.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0.5f, 0f);
        panelRect.anchorMax = new Vector2(0.5f, 0f);
        panelRect.pivot = new Vector2(0.5f, 0f);
        panelRect.anchoredPosition = new Vector2(0f, 18f);
        panelRect.sizeDelta = new Vector2(960f, 222f);

        Image panelImage = panel.GetComponent<Image>();
        panelImage.color = new Color(0.015f, 0.025f, 0.027f, 0.76f);
        panelImage.raycastTarget = false;

        TextMeshProUGUI title = CreateText("Title", panelRect, "RESONANCE ECHO ANALYSIS", 20, FontStyles.Bold, new Color(0.8f, 0.95f, 1f));
        SetRect(title.rectTransform, new Vector2(20f, -14f), new Vector2(430f, 26f), new Vector2(0f, 1f));

        modeText = CreateText("Mode", panelRect, "", 15, FontStyles.Bold, new Color(0.55f, 0.95f, 1f));
        modeText.alignment = TextAlignmentOptions.Right;
        SetRect(modeText.rectTransform, new Vector2(650f, -17f), new Vector2(280f, 24f), new Vector2(0f, 1f));

        statusText = CreateText("Status", panelRect, "", 13, FontStyles.Normal, new Color(0.82f, 0.88f, 0.9f));
        SetRect(statusText.rectTransform, new Vector2(20f, -44f), new Vector2(585f, 22f), new Vector2(0f, 1f));

        objectiveText = CreateText("Objective", panelRect, "", 12, FontStyles.Normal, new Color(0.7f, 0.9f, 0.74f));
        SetRect(objectiveText.rectTransform, new Vector2(20f, -67f), new Vector2(585f, 22f), new Vector2(0f, 1f));

        resultText = CreateText("Result", panelRect, "No scan yet", 15, FontStyles.Bold, Color.white);
        SetRect(resultText.rectTransform, new Vector2(20f, -96f), new Vector2(585f, 26f), new Vector2(0f, 1f));

        diagnosticText = CreateText("Diagnostic", panelRect, "", 12, FontStyles.Normal, new Color(0.86f, 0.84f, 0.74f), true);
        SetRect(diagnosticText.rectTransform, new Vector2(20f, -122f), new Vector2(585f, 42f), new Vector2(0f, 1f));

        GameObject graphBgGo = new GameObject("Waveform Background", typeof(RectTransform), typeof(Image));
        graphBgGo.transform.SetParent(panel.transform, false);
        RectTransform graphRect = graphBgGo.GetComponent<RectTransform>();
        SetRect(graphRect, new Vector2(20f, -176f), new Vector2(585f, 34f), new Vector2(0f, 1f));
        Image graphImage = graphBgGo.GetComponent<Image>();
        graphImage.color = new Color(0f, 0f, 0f, 0.34f);
        graphImage.raycastTarget = false;

        GameObject waveformGo = new GameObject("Waveform", typeof(RectTransform), typeof(ResonanceWaveformGraphic));
        waveformGo.transform.SetParent(graphBgGo.transform, false);
        RectTransform waveformRect = waveformGo.GetComponent<RectTransform>();
        waveformRect.anchorMin = Vector2.zero;
        waveformRect.anchorMax = Vector2.one;
        waveformRect.offsetMin = Vector2.zero;
        waveformRect.offsetMax = Vector2.zero;
        waveform = waveformGo.GetComponent<ResonanceWaveformGraphic>();
        waveform.raycastTarget = false;
        waveform.SetSamples(ResonanceScanSimulator.CreateFlatWaveform(), new Color(0.55f, 0.7f, 0.85f, 0.7f));

        inventoryText = CreateText("Inventory", panelRect, "", 12, FontStyles.Bold, new Color(0.95f, 0.92f, 0.74f));
        SetRect(inventoryText.rectTransform, new Vector2(635f, -47f), new Vector2(300f, 20f), new Vector2(0f, 1f));

        hintText = CreateText("Hint", panelRect, "", 12, FontStyles.Normal, new Color(0.92f, 0.96f, 1f), true);
        SetRect(hintText.rectTransform, new Vector2(635f, -72f), new Vector2(300f, 28f), new Vector2(0f, 1f));

        surveyText = CreateText("Survey", panelRect, "", 11, FontStyles.Bold, new Color(0.76f, 0.92f, 1f), true);
        SetRect(surveyText.rectTransform, new Vector2(635f, -104f), new Vector2(300f, 22f), new Vector2(0f, 1f));

        classificationText = CreateText("Classification", panelRect, "", 10, FontStyles.Normal, new Color(0.78f, 0.95f, 0.82f), true);
        SetRect(classificationText.rectTransform, new Vector2(635f, -126f), new Vector2(300f, 34f), new Vector2(0f, 1f));

        BuildReticle();
        SetArmed(false);
    }

    private void BuildReticle()
    {
        reticle = new GameObject("Reticle", typeof(RectTransform));
        reticle.transform.SetParent(transform, false);
        RectTransform root = reticle.GetComponent<RectTransform>();
        root.anchorMin = new Vector2(0.5f, 0.5f);
        root.anchorMax = new Vector2(0.5f, 0.5f);
        root.pivot = new Vector2(0.5f, 0.5f);
        root.anchoredPosition = Vector2.zero;
        root.sizeDelta = new Vector2(88f, 88f);

        CreateReticleBar(root, "Left", new Vector2(-25f, 0f), new Vector2(18f, 2f));
        CreateReticleBar(root, "Right", new Vector2(25f, 0f), new Vector2(18f, 2f));
        CreateReticleBar(root, "Top", new Vector2(0f, 25f), new Vector2(2f, 18f));
        CreateReticleBar(root, "Bottom", new Vector2(0f, -25f), new Vector2(2f, 18f));
        CreateReticleBar(root, "Core", Vector2.zero, new Vector2(4f, 4f));
        reticle.SetActive(false);
    }

    private static void CreateReticleBar(RectTransform parent, string name, Vector2 position, Vector2 size)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;

        Image image = go.GetComponent<Image>();
        image.color = new Color(0.42f, 0.92f, 1f, 0.72f);
        image.raycastTarget = false;
    }

    private void ApplyContext(ResonanceScanMode mode, string inventory, string objective, string hint, string survey = "", string classification = "")
    {
        modeText.text = ModeLabel(mode);
        statusText.text = ModeDescription(mode);
        objectiveText.text = string.IsNullOrEmpty(objective) ? "Survey objective unavailable." : objective;
        inventoryText.text = string.IsNullOrEmpty(inventory) ? "Stone:--  Root:--  Crystal:--" : inventory;
        hintText.text = string.IsNullOrEmpty(hint) ? "LMB/F: impulse source. E: recover classified sample." : hint;
        surveyText.text = string.IsNullOrEmpty(survey) ? "Shots:0  model:--  noise:--" : survey;
        classificationText.text = string.IsNullOrEmpty(classification) ? "No classified volume yet." : classification;
    }

    private static string ModeLabel(ResonanceScanMode mode)
    {
        switch (mode)
        {
            case ResonanceScanMode.Assay:
                return "2 MATERIAL ASSAY";
            case ResonanceScanMode.Depth:
                return "3 TRACE FUSION";
            default:
                return "1 ECHO SURFACE";
        }
    }

    private static string ModeDescription(ResonanceScanMode mode)
    {
        switch (mode)
        {
            case ResonanceScanMode.Assay:
                return "Narrow aperture. Repeated coherent picks classify material.";
            case ResonanceScanMode.Depth:
                return "Wide aperture. Fuses wave delay, thermal traces, and hidden-source memory.";
            default:
                return "Sparse surface echo plus high-contrast biological/rift evidence.";
        }
    }

    private static string ModeResultPrefix(ResonanceScanMode mode)
    {
        switch (mode)
        {
            case ResonanceScanMode.Assay:
                return "Assay pick.";
            case ResonanceScanMode.Depth:
                return "Refraction pick.";
            default:
                return "Surface pick.";
        }
    }

    private static TextMeshProUGUI CreateText(string name, RectTransform parent, string text, int fontSize, FontStyles style, Color color, bool wrap = false)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        TextMeshProUGUI label = go.AddComponent<TextMeshProUGUI>();
        label.text = text;
        label.fontSize = fontSize;
        label.fontStyle = style;
        label.color = color;
        label.alignment = TextAlignmentOptions.Left;
        label.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
        label.raycastTarget = false;
        return label;
    }

    private static void SetRect(RectTransform rect, Vector2 anchoredPosition, Vector2 sizeDelta, Vector2 topLeftAnchor)
    {
        rect.anchorMin = topLeftAnchor;
        rect.anchorMax = topLeftAnchor;
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = anchoredPosition;
        rect.sizeDelta = sizeDelta;
    }
}
