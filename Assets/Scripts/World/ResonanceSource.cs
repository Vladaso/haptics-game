using System.Collections;
using FishNet;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;

public class ResonanceSource : NetworkBehaviour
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
    private readonly SyncVar<bool> _revealed = new();
    private readonly SyncVar<bool> _recovered = new();
    // Local mirrors used when this source is NOT a spawned network object (e.g. the runtime
    // demo sources created by ResonanceDemoField). Reading a SyncVar's .Value before the
    // owning NetworkBehaviour is network-initialized throws inside FishNet's SyncBase, which
    // was flooding the console with NullReferenceExceptions every frame the probe was up.
    private bool _revealedLocal;
    private bool _recoveredLocal;
    private int coherentScanCount;

    // True only when this object is a live, spawned network object. When false we use the
    // local mirrors above instead of touching the SyncVars.
    private bool NetReady => NetworkObject != null && IsSpawned;

    public ResonanceMaterialKind MaterialKind => materialKind;
    public ResonanceMaterialProfile Profile => ResonanceMaterialProfile.Get(materialKind);
    public float ResponseStrength => Mathf.Max(0.05f, responseStrength);
    public string DisplayName => string.IsNullOrWhiteSpace(displayNameOverride) ? Profile.DisplayName : displayNameOverride;
    public bool Recoverable => recoverable;
    public bool Recovered => NetReady ? _recovered.Value : _recoveredLocal;
    public bool Revealed => !startHidden || (NetReady ? _revealed.Value : _revealedLocal);
    public int CoherentScanCount => coherentScanCount;
    public int ScansRequiredToRecover => Mathf.Max(1, scansRequiredToRecover);

    private void Awake()
    {
        renderers = GetComponentsInChildren<Renderer>(true);
        propertyBlock = new MaterialPropertyBlock();

        if (startHidden)
            SetRenderersVisible(false);

        _revealed.OnChange += OnRevealedChanged;
        _recovered.OnChange += OnRecoveredChanged;
    }

    public override void OnStartClient()
    {
        base.OnStartClient();
        if (_revealed.Value && startHidden)
            SetRenderersVisible(true);
        if (_recovered.Value)
            ApplyRecoveredVisuals();
    }

    private void OnRevealedChanged(bool prev, bool next, bool asServer)
    {
        if (next && startHidden)
            SetRenderersVisible(true);
    }

    private void OnRecoveredChanged(bool prev, bool next, bool asServer)
    {
        if (next)
            ApplyRecoveredVisuals();
    }

    private void ApplyRecoveredVisuals()
    {
        SetRenderersVisible(false);
        Collider[] cols = GetComponentsInChildren<Collider>();
        for (int i = 0; i < cols.Length; i++)
            cols[i].enabled = false;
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
        if (Recovered)
            return;

        bool isAuthority = !NetReady || IsServerInitialized;
        if (isAuthority && startHidden && revealPermanentlyOnScan && (mode == ResonanceScanMode.Depth || (result != null && result.Confidence >= 0.82f)))
            SetRevealed();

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
        return recoverable && !Recovered && Revealed && coherentScanCount >= ScansRequiredToRecover;
    }

    public bool TryRecover()
    {
        if (!CanRecover())
            return false;

        bool isAuthority = !NetReady || IsServerInitialized;
        if (!isAuthority)
            return false;

        SetRecovered();
        ResonanceSurveyInventory.Recover(materialKind);
        return true;
    }

    // Sets the revealed/recovered state via the SyncVar when networked, or the local mirror
    // (and applies the matching visual) when this is a non-networked runtime source.
    private void SetRevealed()
    {
        if (NetReady) { _revealed.Value = true; return; }
        _revealedLocal = true;
        if (startHidden) SetRenderersVisible(true);
    }

    private void SetRecovered()
    {
        if (NetReady) { _recovered.Value = true; return; }
        _recoveredLocal = true;
        ApplyRecoveredVisuals();
    }

    public string InteractionHint()
    {
        if (!recoverable || Recovered)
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

        if (startHidden && !Revealed)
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
