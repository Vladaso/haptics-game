using System.Collections;
using UnityEngine;

public class ResonanceSource : MonoBehaviour
{
    [SerializeField] private ResonanceMaterialKind materialKind = ResonanceMaterialKind.StableStone;
    [SerializeField] private string displayNameOverride;
    [SerializeField] private float responseStrength = 1f;
    [SerializeField] private bool startHidden;
    [SerializeField] private bool revealPermanentlyOnScan;
    [SerializeField] private bool recoverable;
    [SerializeField] private int scansRequiredToRecover = 1;

    private Renderer[] renderers;
    private MaterialPropertyBlock propertyBlock;
    private Coroutine flashRoutine;
    private bool hasBeenRevealed;
    private bool recovered;
    private int coherentScanCount;

    public ResonanceMaterialKind MaterialKind => materialKind;
    public ResonanceMaterialProfile Profile => ResonanceMaterialProfile.Get(materialKind);
    public float ResponseStrength => Mathf.Max(0.05f, responseStrength);
    public string DisplayName => string.IsNullOrWhiteSpace(displayNameOverride) ? Profile.DisplayName : displayNameOverride;
    public bool Recoverable => recoverable;
    public bool Recovered => recovered;
    public bool Revealed => !startHidden || hasBeenRevealed;
    public int CoherentScanCount => coherentScanCount;
    public int ScansRequiredToRecover => Mathf.Max(1, scansRequiredToRecover);

    private void Awake()
    {
        renderers = GetComponentsInChildren<Renderer>(true);
        propertyBlock = new MaterialPropertyBlock();

        if (startHidden)
            SetRenderersVisible(false);
    }

    public void Configure(
        ResonanceMaterialKind kind,
        string sourceName,
        float strength = 1f,
        bool hidden = false,
        bool revealOnScan = false,
        bool canRecover = false,
        int requiredScans = 1)
    {
        materialKind = kind;
        displayNameOverride = sourceName;
        responseStrength = strength;
        startHidden = hidden;
        revealPermanentlyOnScan = revealOnScan;
        recoverable = canRecover;
        scansRequiredToRecover = Mathf.Max(1, requiredScans);
        gameObject.name = sourceName;

        if (renderers == null || renderers.Length == 0)
            renderers = GetComponentsInChildren<Renderer>(true);

        SetRenderersVisible(!hidden);
    }

    public void NotifyScanned(ResonanceScanResult result, ResonanceScanMode mode = ResonanceScanMode.Pulse)
    {
        if (recovered)
            return;

        if (startHidden && revealPermanentlyOnScan && (mode == ResonanceScanMode.Depth || (result != null && result.Confidence >= 0.82f)))
        {
            hasBeenRevealed = true;
            SetRenderersVisible(true);
        }

        bool coherentAssay = mode == ResonanceScanMode.Assay && result != null && result.Confidence >= 0.62f;
        bool coherentDepthReveal = startHidden && mode == ResonanceScanMode.Depth && result != null && result.Confidence >= 0.62f;
        if (coherentAssay || coherentDepthReveal)
            coherentScanCount = Mathf.Min(coherentScanCount + 1, ScansRequiredToRecover);

        if (flashRoutine != null)
            StopCoroutine(flashRoutine);

        Color signalColor = result != null ? result.Profile.SignalColor : Profile.SignalColor;
        flashRoutine = StartCoroutine(Flash(signalColor, 1.1f));
    }

    public bool CanRecover()
    {
        return recoverable && !recovered && Revealed && coherentScanCount >= ScansRequiredToRecover;
    }

    public bool TryRecover()
    {
        if (!CanRecover())
            return false;

        recovered = true;
        ResonanceSurveyInventory.Recover(materialKind);
        SetRenderersVisible(false);
        Collider[] colliders = GetComponentsInChildren<Collider>();
        for (int i = 0; i < colliders.Length; i++)
            colliders[i].enabled = false;

        return true;
    }

    public string InteractionHint()
    {
        if (!recoverable || recovered)
            return string.Empty;

        if (!Revealed)
            return "Depth ping required before recovery.";

        if (coherentScanCount < ScansRequiredToRecover)
            return $"Assay required: {coherentScanCount}/{ScansRequiredToRecover} coherent scans.";

        return $"Press E to recover {Profile.DisplayName}.";
    }

    private IEnumerator Flash(Color signalColor, float duration)
    {
        if (renderers == null || renderers.Length == 0)
            yield break;

        SetRenderersVisible(true);

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float pulse = Mathf.Sin(Time.time * 18f) * 0.5f + 0.5f;
            Color color = Color.Lerp(signalColor, Color.white, pulse * 0.3f);
            float intensity = Mathf.Lerp(0.7f, 2.4f, pulse);

            foreach (Renderer renderer in renderers)
            {
                if (renderer == null)
                    continue;

                renderer.GetPropertyBlock(propertyBlock);
                propertyBlock.SetColor("_BaseColor", color);
                propertyBlock.SetColor("_EmissionColor", signalColor * intensity);
                renderer.SetPropertyBlock(propertyBlock);
            }

            yield return null;
        }

        foreach (Renderer renderer in renderers)
        {
            if (renderer != null)
                renderer.SetPropertyBlock(null);
        }

        if (startHidden && !hasBeenRevealed)
            SetRenderersVisible(false);

        flashRoutine = null;
    }

    private void SetRenderersVisible(bool visible)
    {
        if (renderers == null)
            return;

        foreach (Renderer renderer in renderers)
        {
            if (renderer != null)
                renderer.enabled = visible;
        }
    }
}
