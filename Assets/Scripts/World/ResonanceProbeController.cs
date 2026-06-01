using FishNet.Object;
using UnityEngine;
using UnityEngine.InputSystem;

public class ResonanceProbeController : MonoBehaviour
{
    [SerializeField] private float scanRadius = 14f;
    [SerializeField] private float scanCooldownSeconds = 1.25f;
    [SerializeField] private float scanFocusAngle = 72f;
    [SerializeField] private float interactRadius = 3.2f;

    private Transform ownerTransform;
    private Camera ownerCamera;
    private ResonanceProbeHud hud;
    private ResonancePointCloudView pointCloudView;
    private ResonanceTomographySlice tomographySlice;
    private GameObject heldProbeVisual;
    private bool initialized;
    private bool probeRaised;
    private float nextScanTime;
    private ResonanceScanMode scanMode = ResonanceScanMode.Pulse;
    private string lastInteractionHint;
    private int ownerNetObjectId = -1;

    // Set by SetProbeRaised on the local player. World-side beacons read this so they
    // only appear when the player is actively using the scanner.
    public static bool IsLocalProbeRaised { get; private set; }

    public void Initialize(Camera camera, Transform playerTransform)
    {
        if (initialized)
            return;

        ownerCamera = camera != null ? camera : Camera.main;
        ownerTransform = playerTransform != null ? playerTransform : transform;
        ResonanceProbeHud.DestroyExisting();
        hud = ResonanceProbeHud.Ensure();
        pointCloudView = ResonancePointCloudView.Ensure();
        tomographySlice = ResonanceTomographySlice.Ensure();
        ResonanceSurveyInventory.Clear();
        ResonanceSurveyMemory.Clear();
        heldProbeVisual = CreateHeldProbeVisual(ownerCamera != null ? ownerCamera.transform : ownerTransform);
        // Note: a third-person world probe is intentionally NOT created here. Remote
        // players see this player's probe via RemoteProbeVisual driven by network
        // broadcasts — creating one locally would double up in the owner's view.
        CacheOwnerNetObjectId();
        SetProbeRaised(false);
        ResonanceDemoField.EnsureDemoSources(ownerTransform);
        ResonanceScanNetBridge.EnsureInstance();
        initialized = true;
    }

    private void CacheOwnerNetObjectId()
    {
        Transform t = ownerTransform != null ? ownerTransform : transform;
        NetworkObject netObj = t.GetComponentInParent<NetworkObject>();
        ownerNetObjectId = netObj != null ? netObj.ObjectId : -1;
    }

    private void BroadcastProbeState(bool raised)
    {
        if (ownerNetObjectId < 0) return;
        ResonanceScanNetBridge.SendProbeState(ownerNetObjectId, raised, (int)scanMode);
    }

    private void Update()
    {
        if (!initialized)
        {
            TryInitializeFromExistingCamera();
            if (!initialized)
                return;
        }

        Keyboard keyboard = Keyboard.current;
        Mouse mouse = Mouse.current;
        if (keyboard == null || mouse == null)
            return;

        if (keyboard.qKey.wasPressedThisFrame)
            SetProbeRaised(!probeRaised);

        if (!probeRaised)
            return;

        // Scan-mode cycling is R only. (Removed TAB — that's the quest log — and the
        // 1/2/3 number keys, which collide with the hotbar slots.)
        if (keyboard.rKey.wasPressedThisFrame)
            CycleMode();

        // T toggles the opt-in animal motion-trail overlay (off by default — it gets fuzzy
        // with many agents on screen). Only meaningful while the echo view is up.
        if (keyboard.tKey.wasPressedThisFrame)
            ResonancePointCloudView.ToggleMotionTrails();

        if (keyboard.eKey.wasPressedThisFrame)
            TryInteract();

        UpdateInteractionHint();

        // Scan is left-mouse only. (Removed F — that toggles the animal-stats overlay.)
        bool scanRequested = mouse.leftButton.wasPressedThisFrame;

        if (scanRequested)
        {
            if (Time.time < nextScanTime)
            {
                hud.ShowCooldown(
                    nextScanTime - Time.time,
                    scanMode,
                    ResonanceSurveyInventory.Summary(),
                    CurrentObjectiveText(),
                    lastInteractionHint,
                    ResonanceSurveyMemory.AcquisitionSummary(),
                    ResonanceSurveyMemory.ClassificationSummary());
                return;
            }

            PerformScan();
        }
    }

    private void TryInitializeFromExistingCamera()
    {
        Camera mainCamera = Camera.main;
        if (mainCamera == null || !mainCamera.transform.IsChildOf(transform))
            return;

        Initialize(mainCamera, transform);
    }

    private void PerformScan()
    {
        nextScanTime = Time.time + scanCooldownSeconds;
        Vector3 origin = GetGroundPulseOrigin();
        Vector3 forward = ownerCamera != null ? ownerCamera.transform.forward : ownerTransform.forward;
        float radius = CurrentScanRadius();
        float focus = CurrentFocusAngle();

        ResonanceScanResult result = ResonanceScanSimulator.Scan(origin, forward, ownerTransform, radius, focus, scanMode);
        if (result.HasHit)
            result.Source.NotifyScanned(result, scanMode);

        ResonanceSurveyMemory.Record(origin, forward, scanMode, result);
        if (pointCloudView != null)
            pointCloudView.Pulse(origin, forward, Mathf.Max(radius, 16f), scanMode, ViewTransform());
        if (tomographySlice != null)
        {
            if (scanMode == ResonanceScanMode.Depth)
                tomographySlice.RecordShot(origin, forward, scanMode, result);
            else
                tomographySlice.Hide();
        }

        hud.ShowResult(
            result,
            scanMode,
            ResonanceSurveyInventory.Summary(),
            CurrentObjectiveText(),
            lastInteractionHint,
            ResonanceSurveyMemory.AcquisitionSummary(),
            ResonanceSurveyMemory.ClassificationSummary(),
            ResonanceSurveyMemory.Recommendation);

        ResonanceHapticSemantic semantic = result.Profile != null && result.Profile.Kind == ResonanceMaterialKind.UnstableRift
            ? ResonanceHapticSemantic.Rift
            : ResonanceHapticSemantic.ScanReturn;
        ResonanceHapticBridge.EmitSignals(semantic, result.HapticSignals, result.HasHit ? 70 : 35);
        ResonanceFieldStation.NotifyShot(origin, result);

        // Drive the Field Survey calibration quest.
        ResonanceSurveyQuest.Instance?.NotifyScan(scanMode, result);

        Color pulseColor = result.Profile != null ? result.Profile.SignalColor : new Color(0.86f, 0.8f, 0.62f);
        // Slightly larger radius for the directional fire so the aim cone reads clearly.
        CreatePulse(origin, pulseColor, 3.4f, forward, focus);
        ResonanceScanNetBridge.SendScanPulse(origin, pulseColor, 1.9f);
        // Sound-propagation visualisation: a tight, short-lived ring at scan origin.
        // Kept small + fast so it reads as a localized probe ping, not a world-spanning wave.
        SoundPropagationRing.Emit(origin, SoundPropagationRing.ScannerColor,
                                   radius: 5.5f, lifetime: 0.7f, width: 0.045f);
    }

    private Vector3 GetGroundPulseOrigin()
    {
        Vector3 basePosition = ownerTransform != null ? ownerTransform.position : transform.position;
        Vector3 forward = ownerCamera != null ? ownerCamera.transform.forward : transform.forward;
        Vector3 preferred = basePosition + Vector3.ProjectOnPlane(forward, Vector3.up).normalized * 1.35f;

        Vector3 start = preferred + Vector3.up * 8f;
        if (Physics.Raycast(start, Vector3.down, out RaycastHit hit, 20f, ~0, QueryTriggerInteraction.Ignore))
            return hit.point;

        return basePosition;
    }

    private void SetProbeRaised(bool raised)
    {
        probeRaised = raised;
        IsLocalProbeRaised = raised;
        if (heldProbeVisual != null)
            heldProbeVisual.SetActive(raised);

        BroadcastProbeState(raised);

        // Auto-start the survey quest the first time the player raises the probe.
        if (raised) ResonanceSurveyQuest.Instance?.EnsureStarted();

        if (raised && hud == null)
            hud = ResonanceProbeHud.Ensure();

        if (hud != null)
            hud.SetArmed(raised, scanMode, ResonanceSurveyInventory.Summary(), CurrentObjectiveText(), ResonanceSurveyMemory.AcquisitionSummary());

        if (!raised)
        {
            ResonanceHapticBridge.Stop();
            if (pointCloudView != null)
                pointCloudView.Hide();
            if (tomographySlice != null)
                tomographySlice.Hide();
        }
        else
        {
            Vector3 origin = GetGroundPulseOrigin();
            Vector3 forward = ownerCamera != null ? ownerCamera.transform.forward : ownerTransform.forward;
            if (pointCloudView != null)
                pointCloudView.Pulse(origin, forward, Mathf.Max(CurrentScanRadius(), 16f), scanMode, ViewTransform());
            if (tomographySlice != null)
            {
                if (scanMode == ResonanceScanMode.Depth)
                    tomographySlice.ShowIdle(origin, forward);
                else
                    tomographySlice.Hide();
            }
        }
    }

    private void CycleMode()
    {
        ResonanceScanMode next = scanMode == ResonanceScanMode.Pulse
            ? ResonanceScanMode.Assay
            : scanMode == ResonanceScanMode.Assay
                ? ResonanceScanMode.Depth
                : ResonanceScanMode.Pulse;
        SetMode(next);
    }

    private void SetMode(ResonanceScanMode mode)
    {
        scanMode = mode;
        BroadcastProbeState(probeRaised);

        if (hud != null)
            hud.ShowMode(scanMode, ResonanceSurveyInventory.Summary(), CurrentObjectiveText(), lastInteractionHint, ResonanceSurveyMemory.AcquisitionSummary(), ResonanceSurveyMemory.ClassificationSummary());

        if (probeRaised && pointCloudView != null)
        {
            Vector3 origin = GetGroundPulseOrigin();
            Vector3 forward = ownerCamera != null ? ownerCamera.transform.forward : ownerTransform.forward;
            pointCloudView.Pulse(origin, forward, Mathf.Max(CurrentScanRadius(), 16f), scanMode, ViewTransform());
            if (tomographySlice != null)
            {
                if (scanMode == ResonanceScanMode.Depth)
                    tomographySlice.ShowIdle(origin, forward);
                else
                    tomographySlice.Hide();
            }
        }
    }

    private float CurrentScanRadius()
    {
        switch (scanMode)
        {
            case ResonanceScanMode.Assay: return 9f;
            case ResonanceScanMode.Depth: return 16f;
            default: return Mathf.Max(scanRadius, 18f);
        }
    }

    private float CurrentFocusAngle()
    {
        switch (scanMode)
        {
            case ResonanceScanMode.Assay: return 24f;
            case ResonanceScanMode.Depth: return 180f;
            default: return scanFocusAngle;
        }
    }

    private void TryInteract()
    {
        ResonanceSource source = FindNearestRecoverableSource();
        if (source != null && source.TryRecover())
        {
            lastInteractionHint = $"Recovered {source.Profile.DisplayName}.";
            if (hud != null)
                hud.ShowInteraction(lastInteractionHint, scanMode, ResonanceSurveyInventory.Summary(), CurrentObjectiveText(), ResonanceSurveyMemory.AcquisitionSummary(), ResonanceSurveyMemory.ClassificationSummary());
            return;
        }

        ResonanceSocket socket = FindNearestSocket();
        if (socket != null && socket.TryActivate(ownerTransform.position))
        {
            lastInteractionHint = "Socket stabilized. The return signal is clean.";
            if (hud != null)
                hud.ShowInteraction(lastInteractionHint, scanMode, ResonanceSurveyInventory.Summary(), "Survey objective complete.", ResonanceSurveyMemory.AcquisitionSummary(), ResonanceSurveyMemory.ClassificationSummary());
            return;
        }

        if (hud != null)
            hud.ShowInteraction(string.IsNullOrEmpty(lastInteractionHint) ? "No recoverable survey target in reach." : lastInteractionHint, scanMode, ResonanceSurveyInventory.Summary(), CurrentObjectiveText(), ResonanceSurveyMemory.AcquisitionSummary(), ResonanceSurveyMemory.ClassificationSummary());
    }

    private void UpdateInteractionHint()
    {
        string hint = string.Empty;
        ResonanceSource source = FindNearestRecoverableSource();
        if (source != null)
            hint = source.InteractionHint();

        if (string.IsNullOrEmpty(hint))
        {
            ResonanceSocket socket = FindNearestSocket();
            if (socket != null)
                hint = socket.InteractionHint(ownerTransform.position);
        }

        if (hint == lastInteractionHint)
            return;

        lastInteractionHint = hint;
        if (hud != null)
            hud.ShowMode(scanMode, ResonanceSurveyInventory.Summary(), CurrentObjectiveText(), lastInteractionHint, ResonanceSurveyMemory.AcquisitionSummary(), ResonanceSurveyMemory.ClassificationSummary());
    }

    private ResonanceSource FindNearestRecoverableSource()
    {
        ResonanceSource[] sources = FindObjectsByType<ResonanceSource>(FindObjectsSortMode.None);
        ResonanceSource nearest = null;
        float nearestDistance = float.MaxValue;
        Vector3 position = ownerTransform != null ? ownerTransform.position : transform.position;

        for (int i = 0; i < sources.Length; i++)
        {
            ResonanceSource source = sources[i];
            if (source == null || source.Recovered || !source.Recoverable)
                continue;

            float distance = Vector3.Distance(position, source.transform.position);
            if (distance <= interactRadius && distance < nearestDistance)
            {
                nearest = source;
                nearestDistance = distance;
            }
        }

        return nearest;
    }

    private ResonanceSocket FindNearestSocket()
    {
        ResonanceSocket[] sockets = FindObjectsByType<ResonanceSocket>(FindObjectsSortMode.None);
        ResonanceSocket nearest = null;
        float nearestDistance = float.MaxValue;
        Vector3 position = ownerTransform != null ? ownerTransform.position : transform.position;

        for (int i = 0; i < sockets.Length; i++)
        {
            ResonanceSocket socket = sockets[i];
            if (socket == null || socket.Activated)
                continue;

            float distance = Vector3.Distance(position, socket.transform.position);
            if (distance <= interactRadius && distance < nearestDistance)
            {
                nearest = socket;
                nearestDistance = distance;
            }
        }

        return nearest;
    }

    private string CurrentObjectiveText()
    {
        if (ResonanceSurveyInventory.HasCoreRepairSet())
            return "Return to the ancient socket and press E to stabilize it.";
        return "Recover stable stone, living root, and rich crystal.";
    }

    private void CreatePulse(Vector3 origin, Color color, float radius)
    {
        GameObject pulseGo = new GameObject("Resonance Pulse");
        ResonancePulseVisual pulse = pulseGo.AddComponent<ResonancePulseVisual>();
        pulse.Play(origin, radius, color, 1.55f);
    }

    // Directional variant — draws the aim cone in the scan direction so the focus is explicit.
    private void CreatePulse(Vector3 origin, Color color, float radius, Vector3 forward, float focusAngle)
    {
        GameObject pulseGo = new GameObject("Resonance Pulse");
        ResonancePulseVisual pulse = pulseGo.AddComponent<ResonancePulseVisual>();
        pulse.Play(origin, radius, color, 1.55f, forward, focusAngle);
    }

    private Transform ViewTransform()
    {
        return ownerCamera != null ? ownerCamera.transform : ownerTransform;
    }

    private GameObject CreateHeldProbeVisual(Transform parent)
    {
        if (parent == null)
            return null;

        GameObject root = new GameObject("Held Resonance Surveyor");
        root.transform.SetParent(parent, false);
        root.transform.localPosition = new Vector3(0.42f, -0.46f, 0.82f);
        root.transform.localRotation = Quaternion.Euler(74f, 0f, -14f);
        root.transform.localScale = Vector3.one * 0.82f;

        Material bronze = CreateMaterial(new Color(0.62f, 0.45f, 0.24f), 0f);
        Material dark = CreateMaterial(new Color(0.08f, 0.09f, 0.095f), 0f);
        Material conductor = CreateMaterial(new Color(0.84f, 0.72f, 0.42f), 0.15f);
        Material glow = CreateMaterial(new Color(0.25f, 0.8f, 1f), 1.7f);

        CreateProbePart(root.transform, PrimitiveType.Cylinder, "Insulated Hammer Handle", new Vector3(0f, -0.11f, 0f), new Vector3(0.032f, 0.43f, 0.032f), Vector3.zero, dark);
        CreateProbePart(root.transform, PrimitiveType.Cube, "Impulse Hammer Head", new Vector3(0f, 0.3f, 0f), new Vector3(0.24f, 0.08f, 0.1f), Vector3.zero, bronze);
        CreateProbePart(root.transform, PrimitiveType.Cube, "Sensor Readout Slab", new Vector3(0f, 0.255f, -0.058f), new Vector3(0.13f, 0.036f, 0.012f), Vector3.zero, glow);
        CreateProbePart(root.transform, PrimitiveType.Cylinder, "Left Pulse Capacitor", new Vector3(-0.11f, 0.24f, 0.015f), new Vector3(0.024f, 0.074f, 0.024f), new Vector3(0f, 0f, 90f), conductor);
        CreateProbePart(root.transform, PrimitiveType.Cylinder, "Right Pulse Capacitor", new Vector3(0.11f, 0.24f, 0.015f), new Vector3(0.024f, 0.074f, 0.024f), new Vector3(0f, 0f, 90f), conductor);
        CreateProbePart(root.transform, PrimitiveType.Cylinder, "Contact Receiver Plate", new Vector3(0f, 0.39f, 0f), new Vector3(0.105f, 0.012f, 0.105f), Vector3.zero, bronze);
        CreateProbePart(root.transform, PrimitiveType.Cube, "Left Receiver Prong", new Vector3(-0.092f, 0.435f, 0f), new Vector3(0.024f, 0.115f, 0.024f), new Vector3(0f, 0f, -6f), conductor);
        CreateProbePart(root.transform, PrimitiveType.Cube, "Right Receiver Prong", new Vector3(0.092f, 0.435f, 0f), new Vector3(0.024f, 0.115f, 0.024f), new Vector3(0f, 0f, 6f), conductor);
        CreateProbePart(root.transform, PrimitiveType.Sphere, "Resonance Lens", new Vector3(0f, 0.48f, 0f), new Vector3(0.058f, 0.058f, 0.058f), Vector3.zero, glow);
        CreateProbePart(root.transform, PrimitiveType.Sphere, "Mode Diode A", new Vector3(-0.045f, 0.31f, -0.057f), new Vector3(0.016f, 0.016f, 0.016f), Vector3.zero, glow);
        CreateProbePart(root.transform, PrimitiveType.Sphere, "Mode Diode B", new Vector3(0f, 0.314f, -0.057f), new Vector3(0.016f, 0.016f, 0.016f), Vector3.zero, glow);
        CreateProbePart(root.transform, PrimitiveType.Sphere, "Mode Diode C", new Vector3(0.045f, 0.31f, -0.057f), new Vector3(0.016f, 0.016f, 0.016f), Vector3.zero, glow);

        root.SetActive(false);
        return root;
    }

    private static GameObject CreateProbePart(Transform parent, PrimitiveType type, string name, Vector3 localPosition, Vector3 localScale, Vector3 localRotation, Material material)
    {
        GameObject part = GameObject.CreatePrimitive(type);
        part.name = name;
        part.transform.SetParent(parent, false);
        part.transform.localPosition = localPosition;
        part.transform.localScale = localScale;
        part.transform.localRotation = Quaternion.Euler(localRotation);
        part.GetComponent<Renderer>().material = material;
        Object.Destroy(part.GetComponent<Collider>());
        return part;
    }

    private static Material CreateMaterial(Color color, float emission)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null)
            shader = Shader.Find("Standard");

        Material material = new Material(shader);
        material.color = color;
        material.SetColor("_BaseColor", color);

        if (emission > 0f)
        {
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", color * emission);
        }

        return material;
    }
}
