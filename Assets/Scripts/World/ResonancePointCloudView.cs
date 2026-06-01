using System.Collections.Generic;
using UnityEngine;

public class ResonancePointCloudView : MonoBehaviour
{
    private const int MaxStoredPoints = 9000;
    private const int MaxRenderedPoints = 900;
    private const int MaxScreenSpacePoints = 90;
    private const int MaxEvidenceMarks = 128;
    private const int MaxEvidenceTrails = 256;
    // Motion trails (the fading "where did it walk" ribbons) are an opt-in overlay — they
    // get visually fuzzy with 20 agents on screen, so they default OFF and are toggled with T.
    // When on, only the nearest few agents draw trails, to keep it legible.
    private const int TrailAgentLimit = 5;

    /// Opt-in: animal motion-trail tracing. Off by default; toggled by the probe (T key).
    public static bool ShowMotionTrails { get; private set; }
    public static void ToggleMotionTrails() => ShowMotionTrails = !ShowMotionTrails;
    private const float PointLifetimeSeconds = 3.8f;
    private const float SweepSeconds = 1.35f;
    private const float OverlayFadeSpeed = 4.2f;

    private static ResonancePointCloudView instance;

    private readonly List<CloudPoint> points = new(MaxStoredPoints);
    private readonly List<Vector3> vertices = new(MaxRenderedPoints * 4);
    private readonly List<int> triangles = new(MaxRenderedPoints * 6);
    private readonly List<Color> colors = new(MaxRenderedPoints * 4);
    private readonly List<EvidenceMark> evidenceMarks = new(MaxEvidenceMarks);
    private readonly List<EvidenceTrail> evidenceTrails = new(MaxEvidenceTrails);
    private readonly Dictionary<int, Vector3> previousEvidencePositions = new();
    private readonly Vector3[] animalTraceBuffer = new Vector3[32];
    private readonly List<float> trailDistanceScratch = new(32);

    private MeshFilter filter;
    private Mesh mesh;
    private Material material;
    private Transform cameraTransform;
    private Camera viewCamera;
    private float sensorViewUntil;
    private float lastPulseTime;
    private float lastPulseRange;
    private Vector3 lastPulseOrigin;
    private Vector3 lastPulseForward;
    private float overlayAlpha;
    private float nextCullTime;
    private bool visible;
    private ResonanceScanMode currentMode = ResonanceScanMode.Pulse;

    private struct CloudPoint
    {
        public Vector3 Position;
        public Color Color;
        public float RevealTime;
        public float ExpireTime;
        public float Size;
        public bool IsContext;
    }

    private struct EvidenceMark
    {
        public Vector3 Position;
        public Vector3 Direction;
        public Color Color;
        public string Label;
        public float RevealTime;
        public float ExpireTime;
        public float Size;
        public float Intensity;
    }

    private struct EvidenceTrail
    {
        public Vector3 Start;
        public Vector3 End;
        public Color Color;
        public float RevealTime;
        public float ExpireTime;
        public float Width;
        public float Intensity;
        public bool IsTerminal;
    }

    private enum CloudClass
    {
        Terrain,
        Vegetation,
        Bio,
        Stone,
        Root,
        Crystal,
        Water,
        Rift,
        Relic
    }

    public static ResonancePointCloudView Ensure()
    {
        if (instance != null)
            return instance;

        GameObject go = new GameObject("Resonance Echo Reconstruction View");
        instance = go.AddComponent<ResonancePointCloudView>();
        instance.Build();
        go.SetActive(false);
        return instance;
    }

    public void Hide()
    {
        visible = false;
        overlayAlpha = 0f;
        gameObject.SetActive(false);
    }

    public void Pulse(Vector3 origin, Vector3 forward, float range, ResonanceScanMode mode, Transform camera)
    {
        cameraTransform = camera != null ? camera : Camera.main != null ? Camera.main.transform : null;
        viewCamera = cameraTransform != null ? cameraTransform.GetComponent<Camera>() : Camera.main;
        lastPulseOrigin = origin;
        lastPulseForward = Vector3.ProjectOnPlane(forward, Vector3.up);
        if (lastPulseForward.sqrMagnitude < 0.01f)
            lastPulseForward = Vector3.forward;
        lastPulseForward.Normalize();
        lastPulseRange = Mathf.Max(4f, range);
        lastPulseTime = Time.time;
        currentMode = mode;
        AppendSweep(origin, forward, Mathf.Max(4f, range), mode);
        sensorViewUntil = Time.time + 4.5f;
        visible = true;
        gameObject.SetActive(true);
        RebuildMesh();
    }

    private void Awake()
    {
        if (instance == null)
            instance = this;
    }

    private void OnDestroy()
    {
        if (instance == this)
            instance = null;
    }

    private void Update()
    {
        if (!visible)
            return;

        float targetAlpha = Time.time <= sensorViewUntil ? 0.26f : 0.035f;
        overlayAlpha = Mathf.MoveTowards(overlayAlpha, targetAlpha, OverlayFadeSpeed * Time.deltaTime);

        if (Time.time >= nextCullTime)
        {
            CullExpired();
            nextCullTime = Time.time + 1.4f;
        }

        RebuildMesh();
    }

    private void OnGUI()
    {
        if (!visible || overlayAlpha <= 0.01f)
            return;

        GUI.depth = 1000;
        Color previous = GUI.color;
        GUI.color = new Color(0.005f, 0.018f, 0.026f, overlayAlpha * 0.46f);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);

        GUI.color = new Color(0.18f, 0.78f, 0.86f, overlayAlpha * 0.040f);
        float spacing = 42f;
        for (float y = 0f; y < Screen.height; y += spacing)
            GUI.DrawTexture(new Rect(0f, y, Screen.width, 1f), Texture2D.whiteTexture);

        DrawPulseSweepOverlay();
        if (ShowMotionTrails)
            DrawEvidenceTrails();
        DrawScreenSpaceReconstruction();
        DrawEvidenceOverlay();
        GUI.color = previous;
    }

    private void Build()
    {
        filter = gameObject.AddComponent<MeshFilter>();
        MeshRenderer renderer = gameObject.AddComponent<MeshRenderer>();
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;

        mesh = new Mesh();
        mesh.name = "Accumulated Resonance Echo Cloud";
        mesh.MarkDynamic();
        filter.sharedMesh = mesh;

        material = CreatePointMaterial();
        renderer.material = material;
    }

    private void AppendSweep(Vector3 origin, Vector3 forward, float range, ResonanceScanMode mode)
    {
        Vector3 flatForward = Vector3.ProjectOnPlane(forward, Vector3.up).normalized;
        if (flatForward.sqrMagnitude < 0.01f)
            flatForward = Vector3.forward;

        int startIndex = points.Count;
        SampleAngularLiDAR(origin, flatForward, range, mode);
        if (mode != ResonanceScanMode.Depth)
            SampleGroundRaster(origin, flatForward, range, mode);
        SampleKnownResonanceReturns(origin, range, mode);
        SampleRendererProxies(origin, flatForward, range, mode);
        CaptureEvidence(origin, flatForward, range, mode);
        TrimStoredPoints();

        int added = Mathf.Max(0, points.Count - startIndex);
        if (added <= 0)
            return;

        for (int i = startIndex; i < points.Count; i++)
        {
            CloudPoint point = points[i];
            float order = added <= 1 ? 0f : (i - startIndex) / (float)(added - 1);
            point.RevealTime = Time.time + order * SweepSeconds;
            point.ExpireTime = Time.time + PointLifetimeSeconds;
            points[i] = point;
        }
    }

    private void SampleAngularLiDAR(Vector3 origin, Vector3 forward, float range, ResonanceScanMode mode)
    {
        Vector3 scannerOrigin = origin + Vector3.up * 1.45f;
        Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
        int yawSteps = mode == ResonanceScanMode.Assay ? 18 : mode == ResonanceScanMode.Depth ? 28 : 34;
        int pitchSteps = mode == ResonanceScanMode.Assay ? 6 : mode == ResonanceScanMode.Depth ? 8 : 8;
        float yawArc = mode == ResonanceScanMode.Assay ? 52f : mode == ResonanceScanMode.Depth ? 118f : 92f;
        float minPitch = mode == ResonanceScanMode.Depth ? -48f : -34f;
        float maxPitch = mode == ResonanceScanMode.Depth ? 18f : 24f;

        for (int y = 0; y < yawSteps; y++)
        {
            float yawU = yawSteps <= 1 ? 0.5f : y / (yawSteps - 1f);
            float yaw = Mathf.Lerp(-yawArc * 0.5f, yawArc * 0.5f, yawU);
            Vector3 yawed = Quaternion.AngleAxis(yaw, Vector3.up) * forward;
            Vector3 yawRight = Vector3.Cross(Vector3.up, yawed).normalized;
            if (yawRight.sqrMagnitude < 0.01f)
                yawRight = right;

            for (int p = 0; p < pitchSteps; p++)
            {
                float pitchU = pitchSteps <= 1 ? 0.5f : p / (pitchSteps - 1f);
                float pitch = Mathf.Lerp(minPitch, maxPitch, pitchU);
                Vector3 direction = Quaternion.AngleAxis(pitch, yawRight) * yawed;

                if (!Physics.Raycast(scannerOrigin, direction, out RaycastHit hit, range, ~0, QueryTriggerInteraction.Ignore))
                    continue;
                if (hit.distance < 0.55f)
                    continue;

                CloudClass cloudClass = ClassifyCollider(hit.collider);
                float incidence = Mathf.Clamp01(Vector3.Dot(-direction, hit.normal));
                AddMeasuredPoint(
                    hit.point + hit.normal * 0.018f,
                    cloudClass,
                    origin,
                    range,
                    hit.distance,
                    incidence,
                    PointSizeFor(cloudClass, mode));

                int secondaryReturns = mode != ResonanceScanMode.Depth && (cloudClass == CloudClass.Vegetation || cloudClass == CloudClass.Water) ? 1 : 0;
                Vector3 tangentA = Vector3.Cross(hit.normal, Vector3.up);
                if (tangentA.sqrMagnitude < 0.01f)
                    tangentA = Vector3.Cross(hit.normal, right);
                tangentA.Normalize();
                Vector3 tangentB = Vector3.Cross(hit.normal, tangentA).normalized;

                for (int r = 0; r < secondaryReturns; r++)
                {
                    int seed = y * 917 + p * 113 + r * 37;
                    float spread = cloudClass == CloudClass.Vegetation ? 0.16f : 0.055f;
                    Vector3 jitter = tangentA * (Hash01(seed) - 0.5f) * spread + tangentB * (Hash01(seed + 19) - 0.5f) * spread;
                    AddMeasuredPoint(hit.point + hit.normal * 0.022f + jitter, cloudClass, origin, range, hit.distance, incidence * 0.85f, PointSizeFor(cloudClass, mode) * 0.78f);
                }
            }
        }
    }

    private void SampleGroundRaster(Vector3 origin, Vector3 forward, float range, ResonanceScanMode mode)
    {
        int lateralSteps = mode == ResonanceScanMode.Assay ? 8 : 14;
        int depthSteps = mode == ResonanceScanMode.Assay ? 10 : 14;
        float width = mode == ResonanceScanMode.Assay ? 5f : 12f;
        Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;

        for (int z = 0; z < depthSteps; z++)
        {
            float depthU = (z + 0.5f) / depthSteps;
            float depth = Mathf.Lerp(1.2f, range, depthU);
            for (int x = 0; x < lateralSteps; x++)
            {
                float lateralU = (x + 0.5f) / lateralSteps;
                float lateral = Mathf.Lerp(-width * 0.5f, width * 0.5f, lateralU) * Mathf.Lerp(0.28f, 1f, depthU);
                Vector3 sample = origin + forward * depth + right * lateral;
                Vector3 start = sample + Vector3.up * 24f;
                if (!Physics.Raycast(start, Vector3.down, out RaycastHit hit, 52f, ~0, QueryTriggerInteraction.Ignore))
                    continue;

                CloudClass cloudClass = ClassifyCollider(hit.collider);
                if (cloudClass == CloudClass.Vegetation && Hash01(x * 71 + z * 191) < 0.45f)
                    continue;

                float incidence = Mathf.Clamp01(Vector3.Dot(Vector3.up, hit.normal));
                AddMeasuredPoint(hit.point + Vector3.up * 0.025f, cloudClass, origin, range, depth, incidence, PointSizeFor(cloudClass, mode) * 0.82f);
            }
        }
    }

    private void SampleKnownResonanceReturns(Vector3 origin, float range, ResonanceScanMode mode)
    {
        ResonanceSource[] sources = FindObjectsByType<ResonanceSource>(FindObjectsSortMode.None);
        for (int i = 0; i < sources.Length; i++)
        {
            ResonanceSource source = sources[i];
            if (source == null || source.Recovered)
                continue;

            float distance = Vector3.Distance(origin, source.transform.position);
            if (distance > range + 4f)
                continue;

            float confidence = Mathf.Max(ResonanceSurveyMemory.ConfidenceFor(source), source.Revealed ? 0.42f : 0.12f);
            int count = Mathf.RoundToInt(Mathf.Lerp(8, 28, confidence));
            Bounds bounds = BoundsFor(source.transform);
            if (bounds.size.sqrMagnitude < 0.001f)
                bounds = new Bounds(source.transform.position + Vector3.up * 0.35f, Vector3.one * 1.2f);

            CloudClass cloudClass = ClassForMaterial(source.MaterialKind);
            for (int p = 0; p < count; p++)
            {
                Vector3 point = source.Revealed ? SurfacePoint(bounds, i * 181 + p * 23) : SubsurfacePoint(source, i * 359 + p * 29);
                float jitter = source.MaterialKind == ResonanceMaterialKind.UnstableRift ? 0.18f : 0.045f;
                point += HashVector(i * 251 + p * 19) * jitter;
                AddMeasuredPoint(point, cloudClass, origin, range + 4f, distance, confidence, PointSizeFor(cloudClass, mode) * Mathf.Lerp(0.7f, 1.15f, confidence));
            }
        }
    }

    private void SampleRendererProxies(Vector3 origin, Vector3 forward, float range, ResonanceScanMode mode)
    {
        Renderer[] renderers = FindObjectsByType<Renderer>(FindObjectsSortMode.None);
        int sampled = 0;

        for (int i = 0; i < renderers.Length && sampled < 18; i++)
        {
            Renderer renderer = renderers[i];
            if (renderer == null || !renderer.enabled || renderer.GetComponentInParent<ResonanceSource>() != null)
                continue;

            Bounds bounds = renderer.bounds;
            Vector3 toRenderer = bounds.center - origin;
            float forwardDistance = Vector3.Dot(Vector3.ProjectOnPlane(toRenderer, Vector3.up), forward);
            float distance = Vector3.Distance(origin, bounds.center);
            if (forwardDistance < -1f || distance > range || Mathf.Max(bounds.extents.x, Mathf.Max(bounds.extents.y, bounds.extents.z)) > 15f)
                continue;

            CloudClass cloudClass = ClassifyRenderer(renderer);
            if (cloudClass == CloudClass.Terrain)
                continue;

            sampled++;
            int count = cloudClass == CloudClass.Vegetation ? 5 : 4;
            for (int p = 0; p < count; p++)
            {
                Vector3 point = SurfacePoint(bounds, i * 97 + p * 31);
                AddMeasuredPoint(point, cloudClass, origin, range, distance, 0.72f, PointSizeFor(cloudClass, mode) * 0.68f);
            }
        }
    }

    private void CaptureEvidence(Vector3 origin, Vector3 forward, float range, ResonanceScanMode mode)
    {
        CaptureAnimalEvidence(origin, forward, range, mode);
        CaptureSourceEvidence(origin, forward, range);
        CaptureSocketEvidence(origin, forward, range);
        TrimEvidence();
    }

    private void CaptureAnimalEvidence(Vector3 origin, Vector3 forward, float range, ResonanceScanMode mode)
    {
        AnimalEcosystemDemoAgent[] agents = FindObjectsByType<AnimalEcosystemDemoAgent>(FindObjectsSortMode.None);
        bool traceMode = mode == ResonanceScanMode.Depth;

        // Trails are opt-in (T). When on, only the nearest few agents draw a ribbon so the
        // overlay stays readable instead of turning into spaghetti.
        float trailCutoffSqr = ShowMotionTrails ? NearestTrailCutoffSqr(agents, origin, range) : -1f;

        for (int i = 0; i < agents.Length; i++)
        {
            AnimalEcosystemDemoAgent agent = agents[i];
            if (agent == null)
                continue;

            Vector3 position = agent.transform.position + Vector3.up * 1.05f;
            Vector3 toAgent = position - origin;
            float distance = toAgent.magnitude;
            if (distance > range * 1.35f)
                continue;

            Vector3 flatToAgent = Vector3.ProjectOnPlane(toAgent, Vector3.up);
            if (!traceMode && flatToAgent.sqrMagnitude > 0.01f && Vector3.Dot(flatToAgent.normalized, forward) < -0.18f)
                continue;

            bool drawTrail = ShowMotionTrails && toAgent.sqrMagnitude <= trailCutoffSqr;

            float intensity = Mathf.Clamp01(0.35f + agent.Fear * 0.55f);
            if (agent.Role == AnimalEcosystemRole.Predator)
                intensity = agent.IsHunting ? 1f : 0.78f;
            else if (agent.Role == AnimalEcosystemRole.Companion)
                intensity = agent.IsHunting ? 0.72f : 0.48f;
            else if (agent.IsFleeing)
                intensity = Mathf.Max(intensity, 0.82f);

            Vector3 direction = Vector3.zero;
            int traceCount = agent.CopyRecentTrace(animalTraceBuffer, agent.Role == AnimalEcosystemRole.Predator ? 16f : 12f);
            if (traceCount >= 2)
            {
                if (drawTrail)
                {
                    int step = Mathf.Max(1, traceCount / 6);
                    for (int t = step; t < traceCount; t += step)
                    {
                        Vector3 start = animalTraceBuffer[Mathf.Max(0, t - step)] + Vector3.up * 0.34f;
                        Vector3 end = animalTraceBuffer[t] + Vector3.up * 0.34f;
                        float ageWeight = t / Mathf.Max(1f, traceCount - 1f);
                        bool isTerminal = (t + step) >= traceCount;
                        AddEvidenceTrail(
                            start,
                            end,
                            EvidenceColorFor(agent),
                            intensity * Mathf.Lerp(0.30f, 1f, ageWeight),
                            agent.Role == AnimalEcosystemRole.Predator ? 4.5f : traceMode ? 3.6f : 2.6f,
                            agent.Role == AnimalEcosystemRole.Predator || agent.IsFleeing || traceMode ? 6.0f : 4.0f,
                            isTerminal);
                    }
                }

                direction = animalTraceBuffer[traceCount - 1] - animalTraceBuffer[Mathf.Max(0, traceCount - 3)];
                direction.y = 0f;
                if (direction.sqrMagnitude > 0.01f)
                    direction.Normalize();
            }
            else
            {
                int id = agent.GetInstanceID();
                if (previousEvidencePositions.TryGetValue(id, out Vector3 previous))
                {
                    direction = position - previous;
                    direction.y = 0f;
                    if (direction.sqrMagnitude > 0.01f)
                        direction.Normalize();

                    float moved = Vector3.Distance(previous, position);
                    if (drawTrail && moved > 0.22f)
                        AddEvidenceTrail(previous, position, EvidenceColorFor(agent), intensity, agent.Role == AnimalEcosystemRole.Predator ? 4.0f : 2.4f, 4.0f, isTerminal: true);
                }

                previousEvidencePositions[id] = position;
            }

            AddEvidenceMark(
                position,
                direction,
                EvidenceColorFor(agent),
                EvidenceLabelFor(agent),
                intensity,
                agent.Role == AnimalEcosystemRole.Predator ? 1.24f : traceMode ? 1.02f : 0.86f,
                agent.Role == AnimalEcosystemRole.Predator || agent.IsFleeing || traceMode ? 7.8f : 4.6f);

            CaptureAnimalThermalPoints(agent, origin, range, intensity, i);
        }
    }

    private void CaptureAnimalThermalPoints(AnimalEcosystemDemoAgent agent, Vector3 origin, float range, float intensity, int agentIndex)
    {
        Bounds bounds = BoundsFor(agent.transform);
        if (bounds.size.sqrMagnitude < 0.001f)
            bounds = new Bounds(agent.transform.position + Vector3.up * 0.8f, new Vector3(0.9f, 1.45f, 0.9f));

        Color color = EvidenceColorFor(agent);
        int count = agent.Role == AnimalEcosystemRole.Predator ? 22 : agent.IsFleeing ? 14 : 8;
        float size = agent.Role == AnimalEcosystemRole.Predator ? 0.048f : agent.IsFleeing ? 0.038f : 0.031f;
        float distance = Vector3.Distance(origin, bounds.center);
        for (int p = 0; p < count; p++)
        {
            Vector3 point = SurfacePoint(bounds, agentIndex * 997 + p * 43);
            point += HashVector(agentIndex * 311 + p * 53) * 0.025f;
            AddThermalPoint(point, color, origin, range, distance, intensity, size);
        }
    }

    // Squared distance of the TrailAgentLimit-th nearest in-range agent. Agents within this
    // get a motion trail; everything farther is mark-only. Returns +inf when there are few
    // enough agents that all of them qualify.
    private float NearestTrailCutoffSqr(AnimalEcosystemDemoAgent[] agents, Vector3 origin, float range)
    {
        trailDistanceScratch.Clear();
        float maxSqr = (range * 1.35f) * (range * 1.35f);
        for (int i = 0; i < agents.Length; i++)
        {
            if (agents[i] == null)
                continue;
            float sqr = ((agents[i].transform.position + Vector3.up * 1.05f) - origin).sqrMagnitude;
            if (sqr <= maxSqr)
                trailDistanceScratch.Add(sqr);
        }

        if (trailDistanceScratch.Count <= TrailAgentLimit)
            return float.PositiveInfinity;

        trailDistanceScratch.Sort();
        return trailDistanceScratch[TrailAgentLimit - 1];
    }

    private void CaptureSourceEvidence(Vector3 origin, Vector3 forward, float range)
    {
        ResonanceSource[] sources = FindObjectsByType<ResonanceSource>(FindObjectsSortMode.None);
        for (int i = 0; i < sources.Length; i++)
        {
            ResonanceSource source = sources[i];
            if (source == null || source.Recovered)
                continue;

            Vector3 position = source.transform.position + Vector3.up * 0.65f;
            Vector3 toSource = position - origin;
            float distance = toSource.magnitude;
            if (distance > range * 1.25f)
                continue;

            Vector3 flat = Vector3.ProjectOnPlane(toSource, Vector3.up);
            if (flat.sqrMagnitude > 0.01f && Vector3.Dot(flat.normalized, forward) < -0.18f)
                continue;

            float confidence = Mathf.Clamp01(Mathf.Max(source.Revealed ? 0.72f : 0.35f, ResonanceSurveyMemory.ConfidenceFor(source)));
            Color color = source.MaterialKind == ResonanceMaterialKind.UnstableRift
                ? new Color(1f, 0.16f, 0.62f, 0.88f)
                : source.MaterialKind == ResonanceMaterialKind.WaterPocket
                    ? new Color(0.16f, 0.74f, 1f, 0.78f)
                    : new Color(0.78f, 0.95f, 1f, 0.82f);
            string label = source.MaterialKind == ResonanceMaterialKind.UnstableRift
                ? "RIFT ANOMALY"
                : source.Profile != null ? source.Profile.DisplayName.ToUpperInvariant() : "RESONANT OBJECT";

            AddEvidenceMark(position, Vector3.zero, color, label, confidence, 1.05f, 7.5f);
        }
    }

    private void CaptureSocketEvidence(Vector3 origin, Vector3 forward, float range)
    {
        ResonanceSocket[] sockets = FindObjectsByType<ResonanceSocket>(FindObjectsSortMode.None);
        for (int i = 0; i < sockets.Length; i++)
        {
            ResonanceSocket socket = sockets[i];
            if (socket == null)
                continue;

            Vector3 position = socket.transform.position + Vector3.up * 0.82f;
            Vector3 toSocket = position - origin;
            float distance = toSocket.magnitude;
            if (distance > range * 1.35f)
                continue;

            Vector3 flat = Vector3.ProjectOnPlane(toSocket, Vector3.up);
            if (flat.sqrMagnitude > 0.01f && Vector3.Dot(flat.normalized, forward) < -0.2f)
                continue;

            Color color = socket.Activated
                ? new Color(0.58f, 1f, 0.86f, 0.95f)
                : new Color(0.26f, 0.92f, 1f, 0.88f);
            string label = socket.Activated ? "PORTAL LOCKED" : "PORTAL SOCKET";
            float intensity = socket.Activated ? 1f : 0.78f;
            AddEvidenceMark(position, Vector3.zero, color, label, intensity, 1.18f, 8.5f);

            Bounds bounds = BoundsFor(socket.transform);
            if (bounds.size.sqrMagnitude < 0.001f)
                bounds = new Bounds(position, Vector3.one * 1.6f);

            int count = socket.Activated ? 54 : 36;
            for (int p = 0; p < count; p++)
            {
                Vector3 point = SurfacePoint(bounds, i * 1409 + p * 41);
                AddThermalPoint(point, color, origin, range, distance, intensity, socket.Activated ? 0.042f : 0.035f);
            }
        }
    }

    private void AddEvidenceMark(Vector3 position, Vector3 direction, Color color, string label, float intensity, float size, float lifetime)
    {
        evidenceMarks.Add(new EvidenceMark
        {
            Position = position,
            Direction = direction,
            Color = color,
            Label = label,
            RevealTime = Time.time,
            ExpireTime = Time.time + lifetime,
            Size = size,
            Intensity = Mathf.Clamp01(intensity)
        });
    }

    private void AddEvidenceTrail(Vector3 start, Vector3 end, Color color, float intensity, float width, float lifetime, bool isTerminal = false)
    {
        color.a = Mathf.Clamp01(color.a);
        evidenceTrails.Add(new EvidenceTrail
        {
            Start = start,
            End = end,
            Color = color,
            RevealTime = Time.time,
            ExpireTime = Time.time + lifetime,
            Width = width,
            Intensity = Mathf.Clamp01(intensity),
            IsTerminal = isTerminal
        });

        Vector3 delta = end - start;
        float length = delta.magnitude;
        if (length < 0.25f)
            return;

        int tracePoints = Mathf.Clamp(Mathf.RoundToInt(length * 1.4f), 2, 10);
        for (int i = 0; i < tracePoints; i++)
        {
            float t = (i + 0.5f) / tracePoints;
            Vector3 point = Vector3.Lerp(start, end, t) + Vector3.up * 0.18f;
            float falloff = 1f - t * 0.55f;
            AddThermalPoint(point, color, lastPulseOrigin, Mathf.Max(1f, lastPulseRange), Vector3.Distance(lastPulseOrigin, point), intensity * falloff, 0.032f + width * 0.004f);
        }
    }

    private void AddMeasuredPoint(Vector3 position, CloudClass cloudClass, Vector3 scanOrigin, float range, float distance, float intensity, float size)
    {
        Color color = ColorForPoint(position, cloudClass, scanOrigin, range, distance, intensity);
        points.Add(new CloudPoint
        {
            Position = position,
            Color = color,
            RevealTime = Time.time,
            ExpireTime = Time.time + PointLifetimeSeconds,
            Size = size,
            IsContext = true
        });
    }

    private void AddThermalPoint(Vector3 position, Color color, Vector3 scanOrigin, float range, float distance, float intensity, float size)
    {
        float distanceFade = 1f - Mathf.Clamp01(distance / Mathf.Max(0.01f, range));
        color.a = Mathf.Lerp(0.34f, 0.76f, Mathf.Clamp01(intensity * 0.7f + distanceFade * 0.3f));
        points.Add(new CloudPoint
        {
            Position = position,
            Color = color,
            RevealTime = Time.time,
            ExpireTime = Time.time + PointLifetimeSeconds,
            Size = size,
            IsContext = false
        });
    }

    private void RebuildMesh()
    {
        if (mesh == null)
            return;

        Vector3 right = cameraTransform != null ? cameraTransform.right : Vector3.right;
        Vector3 up = cameraTransform != null ? cameraTransform.up : Vector3.up;
        float now = Time.time;

        vertices.Clear();
        triangles.Clear();
        colors.Clear();

        bool traceMode = currentMode == ResonanceScanMode.Depth;
        int stride = Mathf.Max(1, Mathf.CeilToInt(points.Count / (float)MaxRenderedPoints));
        int rendered = 0;

        for (int i = points.Count - 1; i >= 0 && rendered < MaxRenderedPoints; i -= stride)
        {
            CloudPoint point = points[i];
            if (point.RevealTime > now || point.ExpireTime <= now)
                continue;
            if (traceMode && point.IsContext && (i & 7) != 0)
                continue;

            float fadeIn = Mathf.Clamp01((now - point.RevealTime) / 0.16f);
            float fadeOut = Mathf.Clamp01((point.ExpireTime - now) / 3.5f);
            float pulse = Mathf.Sin((now + point.Position.x * 0.2f + point.Position.z * 0.13f) * 8f) * 0.08f + 0.92f;
            float size = point.Size * Mathf.Lerp(0.25f, 1f, fadeIn) * pulse;
            Color color = point.Color;
            color.a *= Mathf.Min(fadeIn, fadeOut);
            if (traceMode)
            {
                if (point.IsContext)
                {
                    color.a *= 0.10f;
                    size *= 0.58f;
                }
                else
                {
                    color.a = Mathf.Clamp01(color.a * 1.42f);
                    size *= 1.22f;
                }
            }

            int cursor = vertices.Count;
            Vector3 r = right * size;
            Vector3 u = up * size;
            vertices.Add(point.Position - r - u);
            vertices.Add(point.Position - r + u);
            vertices.Add(point.Position + r + u);
            vertices.Add(point.Position + r - u);

            colors.Add(color);
            colors.Add(color);
            colors.Add(color);
            colors.Add(color);

            triangles.Add(cursor);
            triangles.Add(cursor + 1);
            triangles.Add(cursor + 2);
            triangles.Add(cursor);
            triangles.Add(cursor + 2);
            triangles.Add(cursor + 3);
            rendered++;
        }

        mesh.Clear();
        if (vertices.Count == 0)
            return;

        mesh.SetVertices(vertices);
        mesh.SetColors(colors);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateBounds();
    }

    private void DrawScreenSpaceReconstruction()
    {
        Camera camera = viewCamera != null ? viewCamera : Camera.main;
        if (camera == null || points.Count == 0)
            return;

        float now = Time.time;
        bool traceMode = currentMode == ResonanceScanMode.Depth;
        int stride = Mathf.Max(1, Mathf.CeilToInt(points.Count / (float)MaxScreenSpacePoints));
        int drawn = 0;
        int contextDrawn = 0;
        int evidenceDrawn = 0;

        for (int i = points.Count - 1; i >= 0 && drawn < MaxScreenSpacePoints; i -= stride)
        {
            CloudPoint point = points[i];
            if (point.RevealTime > now || point.ExpireTime <= now)
                continue;
            if (traceMode && point.IsContext && ((i & 7) != 0 || contextDrawn > 24))
                continue;

            Vector3 screen = camera.WorldToScreenPoint(point.Position);
            if (screen.z <= 0.05f || screen.x < -16f || screen.x > Screen.width + 16f || screen.y < -16f || screen.y > Screen.height + 16f)
                continue;

            float fadeIn = Mathf.Clamp01((now - point.RevealTime) / 0.12f);
            float fadeOut = Mathf.Clamp01((point.ExpireTime - now) / 3.5f);
            float size = Mathf.Clamp(1.1f + point.Size * 28f / Mathf.Sqrt(Mathf.Max(0.2f, screen.z)), 1.1f, traceMode && !point.IsContext ? 4.6f : 3.6f);
            Color color = point.Color;
            float alphaScale = traceMode
                ? (point.IsContext ? 0.012f : 0.92f)
                : (point.IsContext ? 0.04f : 0.66f);
            color.a = Mathf.Clamp01(color.a * Mathf.Min(fadeIn, fadeOut) * alphaScale);

            GUI.color = color;
            GUI.DrawTexture(new Rect(screen.x - size * 0.5f, Screen.height - screen.y - size * 0.5f, size, size), Texture2D.whiteTexture);
            if (point.IsContext)
                contextDrawn++;
            else
                evidenceDrawn++;
            drawn++;
        }

        GUI.color = new Color(0.58f, 0.86f, 0.9f, 0.58f);
        string trailTag = ShowMotionTrails ? $"trails ON ({evidenceTrails.Count}) · [T] off" : "trails off · [T] on";
        string label = traceMode
            ? $"trace-fusion memory  context:{contextDrawn}  bio/source evidence:{evidenceDrawn + evidenceMarks.Count}  {trailTag}"
            : $"echo-thermal reconstruction  context returns:{drawn}  evidence:{evidenceMarks.Count}  {trailTag}";
        GUI.Label(new Rect(18f, Screen.height - 44f, 820f, 24f), label);
    }

    private void DrawPulseSweepOverlay()
    {
        Camera camera = viewCamera != null ? viewCamera : Camera.main;
        if (camera == null || lastPulseTime <= 0f)
            return;

        float age = Time.time - lastPulseTime;
        if (age < 0f || age > 2.2f)
            return;

        float progress = Mathf.Clamp01(age / 1.45f);
        float radius = Mathf.Lerp(0.8f, lastPulseRange, progress);
        Vector3 lift = Vector3.up * 0.2f;
        Vector3 o = lastPulseOrigin + lift;

        // Faint expanding ring = the omnidirectional "sensitivity footprint".
        float ringA = Mathf.Sin(progress * Mathf.PI) * 0.22f * overlayAlpha;
        if (ringA > 0.005f)
            DrawWorldCircle(camera, o, radius, new Color(0.18f, 0.92f, 1f, ringA), 2.0f);

        // Bright directional aim cone — THIS is the explicit "where am I scanning" cue. Its
        // alpha is independent of the faint overlay so it actually reads. Width tracks the
        // mode's focus: narrow in Assay, wide in Pulse, very wide (tomographic) in Depth.
        float coneA = Mathf.Sin(progress * Mathf.PI) * 0.9f;
        if (coneA <= 0.01f)
            return;

        float half = currentMode == ResonanceScanMode.Assay ? 12f
                   : currentMode == ResonanceScanMode.Depth ? 78f : 36f;
        float len = Mathf.Lerp(2.5f, lastPulseRange, progress);
        Vector3 fwd = lastPulseForward;
        Vector3 leftDir  = Quaternion.AngleAxis(-half, Vector3.up) * fwd;
        Vector3 rightDir = Quaternion.AngleAxis( half, Vector3.up) * fwd;

        Color edge = new Color(0.30f, 0.95f, 1f, coneA);
        DrawWorldLine(camera, o, o + leftDir  * len, edge, 2.6f);
        DrawWorldLine(camera, o, o + rightDir * len, edge, 2.6f);

        // Arc cap closing the cone at the current range.
        const int arcSeg = 14;
        Vector3 prev = o + leftDir * len;
        for (int i = 1; i <= arcSeg; i++)
        {
            float u = i / (float)arcSeg;
            Vector3 d = Quaternion.AngleAxis(Mathf.Lerp(-half, half, u), Vector3.up) * fwd;
            Vector3 cur = o + d * len;
            DrawWorldLine(camera, prev, cur, new Color(0.30f, 0.95f, 1f, coneA * 0.7f), 1.8f);
            prev = cur;
        }

        // A single bright sweep line crossing the cone once, like a focused radar sweep.
        float sweepU = Mathf.Clamp01(age / 0.9f);
        Vector3 sweepDir = Quaternion.AngleAxis(Mathf.Lerp(-half, half, sweepU), Vector3.up) * fwd;
        DrawWorldLine(camera, o, o + sweepDir * len, new Color(0.7f, 1f, 1f, coneA), 3.2f);
    }

    private void DrawEvidenceTrails()
    {
        Camera camera = viewCamera != null ? viewCamera : Camera.main;
        if (camera == null || evidenceTrails.Count == 0)
            return;

        float now = Time.time;
        for (int i = evidenceTrails.Count - 1; i >= 0; i--)
        {
            EvidenceTrail trail = evidenceTrails[i];
            if (trail.RevealTime > now || trail.ExpireTime <= now)
                continue;

            float fadeIn = Mathf.Clamp01((now - trail.RevealTime) / 0.18f);
            float fadeOut = Mathf.Clamp01((trail.ExpireTime - now) / 2.4f);
            float alpha = Mathf.Min(fadeIn, fadeOut);
            Vector3 lift = Vector3.up * 0.18f;
            Color color = trail.Color;

            // Two passes only — a soft glow and a bright core. (The old wide shadow + 3.6×
            // glow passes were what made the trails read as fuzzy spaghetti.)
            Color glow = color;
            glow.a = Mathf.Clamp01(0.22f * alpha);
            DrawWorldLine(camera, trail.Start + lift, trail.End + lift, glow, trail.Width * 1.6f);

            Color core = color;
            core.a = Mathf.Clamp01((0.72f + trail.Intensity * 0.28f) * alpha);
            DrawWorldLine(camera, trail.Start + lift, trail.End + lift, core, trail.Width * 0.55f);

            // Arrow and terminal bead only at the head of the trail
            if (trail.IsTerminal)
            {
                Vector3 delta = trail.End - trail.Start;
                delta.y = 0f;
                if (delta.sqrMagnitude > 0.08f)
                {
                    Vector3 dir = delta.normalized;
                    Vector3 side = Vector3.Cross(Vector3.up, dir);
                    Vector3 arrowBase = trail.End - dir * 0.60f + lift;
                    Color arrowColor = color;
                    arrowColor.a = Mathf.Clamp01(0.90f * alpha);
                    DrawWorldLine(camera, trail.End + lift, arrowBase + side * 0.34f, arrowColor, trail.Width * 0.78f);
                    DrawWorldLine(camera, trail.End + lift, arrowBase - side * 0.34f, arrowColor, trail.Width * 0.78f);
                }

                DrawWorldBead(camera, trail.End + lift, color, trail.Width * 1.2f, alpha * 0.88f);
            }
        }
    }

    private static void DrawWorldBead(Camera camera, Vector3 position, Color color, float worldRadius, float alpha)
    {
        Vector3 screen = camera.WorldToScreenPoint(position);
        if (screen.z <= 0.05f)
            return;

        float pixelSize = Mathf.Clamp(worldRadius * 18f / Mathf.Max(0.1f, screen.z), 3f, 20f);
        Vector2 center = new(screen.x, Screen.height - screen.y);

        Color outer = color;
        outer.a = alpha * 0.20f;
        GUI.color = outer;
        GUI.DrawTexture(new Rect(center.x - pixelSize, center.y - pixelSize, pixelSize * 2f, pixelSize * 2f), Texture2D.whiteTexture);

        Color inner = color;
        inner.a = alpha * 0.72f;
        GUI.color = inner;
        GUI.DrawTexture(new Rect(center.x - pixelSize * 0.36f, center.y - pixelSize * 0.36f, pixelSize * 0.72f, pixelSize * 0.72f), Texture2D.whiteTexture);
    }

    private void DrawEvidenceOverlay()
    {
        Camera camera = viewCamera != null ? viewCamera : Camera.main;
        if (camera == null || evidenceMarks.Count == 0)
            return;

        float now = Time.time;
        for (int i = evidenceMarks.Count - 1; i >= 0; i--)
        {
            EvidenceMark mark = evidenceMarks[i];
            if (mark.RevealTime > now || mark.ExpireTime <= now)
                continue;

            DrawEvidenceMark(camera, mark, now);
        }
    }

    private static void DrawEvidenceMark(Camera camera, EvidenceMark mark, float now)
    {
        Vector3 screen = camera.WorldToScreenPoint(mark.Position);
        if (screen.z <= 0.05f || screen.x < -64f || screen.x > Screen.width + 64f || screen.y < -64f || screen.y > Screen.height + 64f)
            return;

        float fadeIn = Mathf.Clamp01((now - mark.RevealTime) / 0.18f);
        float fadeOut = Mathf.Clamp01((mark.ExpireTime - now) / 1.4f);
        float alpha = Mathf.Min(fadeIn, fadeOut);
        float size = Mathf.Clamp((34f + mark.Size * 42f) / Mathf.Sqrt(Mathf.Max(0.35f, screen.z)), 22f, 78f);
        Vector2 center = new(screen.x, Screen.height - screen.y);

        Color glow = mark.Color;
        glow.a = Mathf.Clamp01(0.035f * alpha + 0.12f * alpha * mark.Intensity);
        Rect outer = new(center.x - size * 0.84f, center.y - size * 0.84f, size * 1.68f, size * 1.68f);
        GUI.color = glow;
        GUI.DrawTexture(outer, Texture2D.whiteTexture);

        Rect box = new(center.x - size * 0.5f, center.y - size * 0.5f, size, size);
        DrawGuiCornerBox(box, new Color(mark.Color.r, mark.Color.g, mark.Color.b, 0.95f * alpha), 2f, Mathf.Clamp(size * 0.22f, 7f, 16f));

        Color core = mark.Color;
        core.a = Mathf.Clamp01(0.12f * alpha + 0.20f * alpha * mark.Intensity);
        Rect inner = new(center.x - size * 0.12f, center.y - size * 0.12f, size * 0.24f, size * 0.24f);
        GUI.color = core;
        GUI.DrawTexture(inner, Texture2D.whiteTexture);

        if (mark.Direction.sqrMagnitude > 0.01f)
        {
            Vector3 endWorld = mark.Position + mark.Direction.normalized * Mathf.Lerp(1.4f, 3.6f, mark.Intensity);
            Vector3 endScreen = camera.WorldToScreenPoint(endWorld);
            if (endScreen.z > 0.05f)
                DrawGuiLine(center, new Vector2(endScreen.x, Screen.height - endScreen.y), new Color(mark.Color.r, mark.Color.g, mark.Color.b, 0.74f * alpha), 2.5f);
        }

        GUI.color = new Color(0f, 0f, 0f, 0.50f * alpha);
        Rect labelBack = new(center.x + size * 0.44f, center.y - 12f, 144f, 22f);
        GUI.DrawTexture(labelBack, Texture2D.whiteTexture);
        GUI.color = new Color(mark.Color.r, mark.Color.g, mark.Color.b, 0.98f * alpha);
        GUI.Label(new Rect(labelBack.x + 6f, labelBack.y + 2f, labelBack.width - 10f, labelBack.height), mark.Label);
    }

    private static void DrawGuiOutline(Rect rect, Color color, float thickness)
    {
        GUI.color = color;
        GUI.DrawTexture(new Rect(rect.xMin, rect.yMin, rect.width, thickness), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(rect.xMin, rect.yMax - thickness, rect.width, thickness), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(rect.xMin, rect.yMin, thickness, rect.height), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(rect.xMax - thickness, rect.yMin, thickness, rect.height), Texture2D.whiteTexture);
    }

    private static void DrawGuiCornerBox(Rect rect, Color color, float thickness, float corner)
    {
        GUI.color = color;
        GUI.DrawTexture(new Rect(rect.xMin, rect.yMin, corner, thickness), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(rect.xMin, rect.yMin, thickness, corner), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(rect.xMax - corner, rect.yMin, corner, thickness), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(rect.xMax - thickness, rect.yMin, thickness, corner), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(rect.xMin, rect.yMax - thickness, corner, thickness), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(rect.xMin, rect.yMax - corner, thickness, corner), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(rect.xMax - corner, rect.yMax - thickness, corner, thickness), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(rect.xMax - thickness, rect.yMax - corner, thickness, corner), Texture2D.whiteTexture);
    }

    private static void DrawWorldCircle(Camera camera, Vector3 center, float radius, Color color, float width)
    {
        const int Segments = 72;
        Vector3 previous = center + new Vector3(radius, 0f, 0f);
        for (int i = 1; i <= Segments; i++)
        {
            float angle = i / (float)Segments * Mathf.PI * 2f;
            Vector3 next = center + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
            DrawWorldLine(camera, previous, next, color, width);
            previous = next;
        }
    }

    private static void DrawWorldLine(Camera camera, Vector3 start, Vector3 end, Color color, float width)
    {
        Vector3 a = camera.WorldToScreenPoint(start);
        Vector3 b = camera.WorldToScreenPoint(end);
        if (a.z <= 0.05f || b.z <= 0.05f)
            return;

        DrawGuiLine(new Vector2(a.x, Screen.height - a.y), new Vector2(b.x, Screen.height - b.y), color, width);
    }

    private static void DrawGuiLine(Vector2 start, Vector2 end, Color color, float width)
    {
        Vector2 delta = end - start;
        if (delta.sqrMagnitude < 1f)
            return;

        Matrix4x4 matrix = GUI.matrix;
        GUI.color = color;
        float angle = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;
        GUIUtility.RotateAroundPivot(angle, start);
        GUI.DrawTexture(new Rect(start.x, start.y - width * 0.5f, delta.magnitude, width), Texture2D.whiteTexture);
        GUI.matrix = matrix;
    }

    private void TrimStoredPoints()
    {
        int overflow = points.Count - MaxStoredPoints;
        if (overflow > 0)
            points.RemoveRange(0, overflow);
    }

    private void TrimEvidence()
    {
        int overflow = evidenceMarks.Count - MaxEvidenceMarks;
        if (overflow > 0)
            evidenceMarks.RemoveRange(0, overflow);

        overflow = evidenceTrails.Count - MaxEvidenceTrails;
        if (overflow > 0)
            evidenceTrails.RemoveRange(0, overflow);
    }

    private void CullExpired()
    {
        float now = Time.time;
        for (int i = points.Count - 1; i >= 0; i--)
        {
            if (points[i].ExpireTime <= now)
                points.RemoveAt(i);
        }

        for (int i = evidenceMarks.Count - 1; i >= 0; i--)
        {
            if (evidenceMarks[i].ExpireTime <= now)
                evidenceMarks.RemoveAt(i);
        }

        for (int i = evidenceTrails.Count - 1; i >= 0; i--)
        {
            if (evidenceTrails[i].ExpireTime <= now)
                evidenceTrails.RemoveAt(i);
        }

        if (points.Count == 0 && evidenceMarks.Count == 0 && evidenceTrails.Count == 0 && Time.time > sensorViewUntil)
            visible = false;
    }

    private static Color ColorForPoint(Vector3 position, CloudClass cloudClass, Vector3 scanOrigin, float range, float distance, float intensity)
    {
        float height = Mathf.InverseLerp(scanOrigin.y - 2.5f, scanOrigin.y + 7.5f, position.y);
        float distanceFade = 1f - Mathf.Clamp01(distance / Mathf.Max(0.01f, range));
        Color heat = HeatRamp(height);
        Color semantic = SemanticColor(cloudClass);
        float semanticWeight = cloudClass == CloudClass.Terrain ? 0.88f
            : cloudClass == CloudClass.Vegetation ? 0.82f
            : cloudClass == CloudClass.Stone ? 0.76f
            : cloudClass == CloudClass.Bio ? 0.12f
            : 0.58f;
        Color color = Color.Lerp(heat, semantic, semanticWeight);
        float value = Mathf.Lerp(0.34f, 0.94f, Mathf.Clamp01(intensity * 0.58f + distanceFade * 0.28f));
        color.r *= value;
        color.g *= value;
        color.b *= value;
        color.a = cloudClass == CloudClass.Terrain
            ? Mathf.Lerp(0.06f, 0.18f, Mathf.Clamp01(intensity))
            : cloudClass == CloudClass.Vegetation
                ? Mathf.Lerp(0.08f, 0.24f, Mathf.Clamp01(intensity))
                : Mathf.Lerp(0.16f, 0.48f, Mathf.Clamp01(intensity));
        return color;
    }

    private static Color HeatRamp(float t)
    {
        t = Mathf.Clamp01(t);
        if (t < 0.2f)
            return Color.Lerp(new Color(0.01f, 0.06f, 0.13f, 0.34f), new Color(0.02f, 0.32f, 0.52f, 0.42f), t / 0.2f);
        if (t < 0.46f)
            return Color.Lerp(new Color(0.02f, 0.32f, 0.52f, 0.42f), new Color(0.04f, 0.68f, 0.72f, 0.50f), (t - 0.2f) / 0.26f);
        if (t < 0.72f)
            return Color.Lerp(new Color(0.04f, 0.68f, 0.72f, 0.50f), new Color(0.46f, 0.24f, 0.72f, 0.56f), (t - 0.46f) / 0.26f);
        if (t < 0.88f)
            return Color.Lerp(new Color(0.46f, 0.24f, 0.72f, 0.56f), new Color(0.95f, 0.22f, 0.08f, 0.70f), (t - 0.72f) / 0.16f);
        return Color.Lerp(new Color(0.95f, 0.22f, 0.08f, 0.70f), new Color(1f, 0.76f, 0.10f, 0.76f), (t - 0.88f) / 0.12f);
    }

    private static Color SemanticColor(CloudClass cloudClass)
    {
        switch (cloudClass)
        {
            case CloudClass.Vegetation:
                return new Color(0.12f, 0.46f, 0.36f, 0.34f);
            case CloudClass.Bio:
                return new Color(1f, 0.62f, 0.18f, 0.78f);
            case CloudClass.Stone:
                return new Color(0.16f, 0.46f, 0.62f, 0.32f);
            case CloudClass.Root:
                return new Color(0.36f, 0.78f, 0.48f, 0.58f);
            case CloudClass.Crystal:
                return new Color(0.32f, 0.88f, 0.9f, 0.68f);
            case CloudClass.Water:
                return new Color(0.08f, 0.34f, 0.78f, 0.36f);
            case CloudClass.Rift:
                return new Color(1f, 0.12f, 0.46f, 0.82f);
            case CloudClass.Relic:
                return new Color(0.66f, 0.52f, 1f, 0.58f);
            default:
                return new Color(0.10f, 0.42f, 0.52f, 0.18f);
        }
    }

    private static Color EvidenceColorFor(AnimalEcosystemDemoAgent agent)
    {
        if (agent == null)
            return new Color(0.78f, 0.95f, 1f, 0.8f);

        switch (agent.Role)
        {
            case AnimalEcosystemRole.Predator:
                return agent.IsHunting ? new Color(1f, 0.22f, 0.08f, 0.95f) : new Color(1f, 0.52f, 0.12f, 0.84f);
            case AnimalEcosystemRole.Skittish:
                return agent.IsFleeing ? new Color(1f, 0.88f, 0.18f, 0.92f) : new Color(0.9f, 0.72f, 0.32f, 0.72f);
            case AnimalEcosystemRole.Grazer:
                return agent.IsFleeing ? new Color(1f, 0.70f, 0.24f, 0.86f) : new Color(0.42f, 0.88f, 0.55f, 0.72f);
            case AnimalEcosystemRole.Companion:
                return agent.IsHunting ? new Color(0.56f, 0.86f, 1f, 0.9f) : new Color(0.36f, 0.58f, 0.86f, 0.72f);
            default:
                return new Color(0.78f, 0.95f, 1f, 0.8f);
        }
    }

    private static string EvidenceLabelFor(AnimalEcosystemDemoAgent agent)
    {
        if (agent == null)
            return "EVIDENCE";

        return agent.Role switch
        {
            AnimalEcosystemRole.Predator => agent.IsHunting ? "PREDATOR TRACE" : "PREDATOR HEAT",
            AnimalEcosystemRole.Skittish => agent.IsFleeing ? "PREY PANIC" : "SKITTISH HEAT",
            AnimalEcosystemRole.Grazer => agent.IsFleeing ? "HERD FLIGHT" : "GRAZER HEAT",
            AnimalEcosystemRole.Companion => agent.IsHunting ? "DOG WARNING" : "COMPANION",
            _ => "BIO TRACE"
        };
    }

    private static float PointSizeFor(CloudClass cloudClass, ResonanceScanMode mode)
    {
        float modeScale = mode == ResonanceScanMode.Assay ? 0.8f : mode == ResonanceScanMode.Depth ? 1.05f : 0.92f;
        switch (cloudClass)
        {
            case CloudClass.Vegetation:
                return 0.023f * modeScale;
            case CloudClass.Bio:
                return 0.04f * modeScale;
            case CloudClass.Rift:
                return 0.042f * modeScale;
            case CloudClass.Crystal:
                return 0.034f * modeScale;
            case CloudClass.Water:
                return 0.029f * modeScale;
            case CloudClass.Root:
                return 0.029f * modeScale;
            default:
                return 0.022f * modeScale;
        }
    }

    private static CloudClass ClassForMaterial(ResonanceMaterialKind kind)
    {
        switch (kind)
        {
            case ResonanceMaterialKind.LivingRoot:
                return CloudClass.Root;
            case ResonanceMaterialKind.RichCrystal:
                return CloudClass.Crystal;
            case ResonanceMaterialKind.WaterPocket:
                return CloudClass.Water;
            case ResonanceMaterialKind.UnstableRift:
                return CloudClass.Rift;
            case ResonanceMaterialKind.HollowRelic:
                return CloudClass.Relic;
            default:
                return CloudClass.Stone;
        }
    }

    private static CloudClass ClassifyCollider(Collider collider)
    {
        if (collider == null)
            return CloudClass.Terrain;

        Renderer renderer = collider.GetComponentInParent<Renderer>();
        return renderer != null ? ClassifyRenderer(renderer) : CloudClass.Terrain;
    }

    private static CloudClass ClassifyRenderer(Renderer renderer)
    {
        string text = renderer.name.ToLowerInvariant();
        if (renderer.sharedMaterial != null)
            text += " " + renderer.sharedMaterial.name.ToLowerInvariant();

        if (text.Contains("water") || text.Contains("pond") || text.Contains("river"))
            return CloudClass.Water;
        if (text.Contains("tree") || text.Contains("bush") || text.Contains("grass") || text.Contains("plant") || text.Contains("flower") || text.Contains("reed") || text.Contains("leaf"))
            return CloudClass.Vegetation;
        if (text.Contains("rock") || text.Contains("stone") || text.Contains("cliff") || text.Contains("boulder"))
            return CloudClass.Stone;

        return CloudClass.Terrain;
    }

    private static Bounds BoundsFor(Transform root)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        bool initialized = false;
        Bounds bounds = new Bounds(root.position, Vector3.zero);

        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];
            if (renderer == null)
                continue;

            if (!initialized)
            {
                bounds = renderer.bounds;
                initialized = true;
            }
            else
            {
                bounds.Encapsulate(renderer.bounds);
            }
        }

        return bounds;
    }

    private static Vector3 SurfacePoint(Bounds bounds, int seed)
    {
        Vector3 min = bounds.min;
        Vector3 max = bounds.max;
        int face = Mathf.FloorToInt(Hash01(seed) * 6f);
        float u = Hash01(seed + 11);
        float v = Hash01(seed + 23);

        switch (face)
        {
            case 0:
                return new Vector3(min.x, Mathf.Lerp(min.y, max.y, u), Mathf.Lerp(min.z, max.z, v));
            case 1:
                return new Vector3(max.x, Mathf.Lerp(min.y, max.y, u), Mathf.Lerp(min.z, max.z, v));
            case 2:
                return new Vector3(Mathf.Lerp(min.x, max.x, u), min.y, Mathf.Lerp(min.z, max.z, v));
            case 3:
                return new Vector3(Mathf.Lerp(min.x, max.x, u), max.y, Mathf.Lerp(min.z, max.z, v));
            case 4:
                return new Vector3(Mathf.Lerp(min.x, max.x, u), Mathf.Lerp(min.y, max.y, v), min.z);
            default:
                return new Vector3(Mathf.Lerp(min.x, max.x, u), Mathf.Lerp(min.y, max.y, v), max.z);
        }
    }

    private static Vector3 SubsurfacePoint(ResonanceSource source, int seed)
    {
        Vector3 center = source.transform.position;
        float rx = source.MaterialKind == ResonanceMaterialKind.WaterPocket ? 1.7f : source.MaterialKind == ResonanceMaterialKind.UnstableRift ? 1.45f : 1.2f;
        float ry = source.MaterialKind == ResonanceMaterialKind.WaterPocket ? 0.32f : 0.55f;
        float rz = source.MaterialKind == ResonanceMaterialKind.WaterPocket ? 1.0f : 1.25f;
        float depth = source.MaterialKind == ResonanceMaterialKind.WaterPocket ? 1.2f : source.MaterialKind == ResonanceMaterialKind.UnstableRift ? 0.85f : 0.55f;

        float a = Hash01(seed) * Mathf.PI * 2f;
        float b = Hash01(seed + 11) * Mathf.PI * 2f;
        float r = Mathf.Pow(Hash01(seed + 23), 0.34f);
        return center
            + new Vector3(Mathf.Cos(a) * Mathf.Sin(b) * rx, Mathf.Cos(b) * ry - depth, Mathf.Sin(a) * Mathf.Sin(b) * rz) * r;
    }

    private static Vector3 HashVector(int seed)
    {
        return new Vector3(Hash01(seed) - 0.5f, Hash01(seed + 37) - 0.5f, Hash01(seed + 79) - 0.5f);
    }

    private static float Hash01(int seed)
    {
        float value = Mathf.Sin(seed * 12.9898f + 78.233f) * 43758.5453f;
        return value - Mathf.Floor(value);
    }

    private static Material CreatePointMaterial()
    {
        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null)
            shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null)
            shader = Shader.Find("Standard");

        Material material = new Material(shader);
        material.SetFloat("_Surface", 1f);
        material.SetFloat("_Blend", 1f);
        material.SetOverrideTag("RenderType", "Transparent");
        material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
        material.SetInt("_ZWrite", 0);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        return material;
    }
}
