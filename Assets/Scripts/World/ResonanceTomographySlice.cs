using System.Collections.Generic;
using UnityEngine;

public class ResonanceTomographySlice : MonoBehaviour
{
    private const float VolumeWidth = 12f;
    private const float VolumeLength = 15f;
    private const float VolumeHeight = 6f;
    private const float AboveGround = 1.6f;
    private const int GridColumns = 8;
    private const int GridRows = 7;

    private static ResonanceTomographySlice instance;

    private readonly List<Transform> pulseTransforms = new();
    private Transform dynamicRoot;
    private Transform sliceRoot;
    private Material lineMaterial;
    private Material sliceMaterial;
    private Material volumeMaterial;
    private ResonanceTomographyField tomographyField;
    private Vector3 volumeOrigin;
    private Vector3 volumeForward;
    private Vector3 volumeRight;
    private float lastShotTime;
    private bool built;
    private bool hasShot;

    public static ResonanceTomographySlice Ensure()
    {
        if (instance != null)
            return instance;

        GameObject go = new GameObject("World Anchored Resonance Tomography");
        instance = go.AddComponent<ResonanceTomographySlice>();
        instance.Build();
        go.SetActive(false);
        return instance;
    }

    public void Hide()
    {
        gameObject.SetActive(false);
    }

    public void ShowIdle(Vector3 origin, Vector3 forward)
    {
        if (!built)
            Build();

        ConfigureVolume(origin, forward);
        ClearDynamic();
        DrawSurveyVolume(false, ResonanceScanMode.Pulse);
        DrawTomographyField(origin, ResonanceScanMode.Pulse, null, false);
        DrawAllKnownAnomalies(null);
        gameObject.SetActive(true);
    }

    public void RecordShot(Vector3 origin, Vector3 forward, ResonanceScanMode mode, ResonanceScanResult result)
    {
        if (!built)
            Build();

        ConfigureVolume(origin, forward);
        ClearDynamic();
        DrawSurveyVolume(true, mode);
        DrawTomographyField(origin, mode, result, true);
        DrawSurfaceShot(origin, mode);
        DrawAllKnownAnomalies(result);
        DrawRayBundle(origin, result);
        lastShotTime = Time.time;
        hasShot = true;
        gameObject.SetActive(true);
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
        if (!gameObject.activeSelf)
            return;

        AnimateSlicePlanes();
        AnimatePulseObjects();
    }

    private void Build()
    {
        built = true;
        lineMaterial = CreateLineMaterial();
        volumeMaterial = CreateTransparentMaterial(new Color(0.08f, 0.3f, 0.36f, 0.028f), 0.06f);
        sliceMaterial = CreateTransparentMaterial(new Color(0.28f, 0.95f, 1f, 0.055f), 0.28f);
        tomographyField = new ResonanceTomographyField();

        dynamicRoot = new GameObject("Tomography Dynamic Volume").transform;
        dynamicRoot.SetParent(transform, false);
        sliceRoot = new GameObject("Tomography Slice Curtains").transform;
        sliceRoot.SetParent(dynamicRoot, false);
    }

    private void ConfigureVolume(Vector3 origin, Vector3 forward)
    {
        volumeForward = Vector3.ProjectOnPlane(forward, Vector3.up).normalized;
        if (volumeForward.sqrMagnitude < 0.01f)
            volumeForward = Vector3.forward;
        volumeRight = Vector3.Cross(Vector3.up, volumeForward).normalized;
        volumeOrigin = origin + volumeForward * (VolumeLength * 0.5f);

        transform.position = Vector3.zero;
        transform.rotation = Quaternion.identity;
    }

    private void DrawSurveyVolume(bool activeShot, ResonanceScanMode mode)
    {
        Color edge = mode == ResonanceScanMode.Depth
            ? new Color(0.34f, 0.95f, 1f, 0.62f)
            : mode == ResonanceScanMode.Assay
                ? new Color(1f, 0.82f, 0.36f, 0.55f)
                : new Color(0.52f, 0.92f, 1f, 0.48f);

        Vector3 center = VolumeCenter();
        GameObject fill = GameObject.CreatePrimitive(PrimitiveType.Cube);
        fill.name = "Transparent Survey Prism";
        fill.transform.SetParent(dynamicRoot, true);
        fill.transform.position = center;
        fill.transform.rotation = Quaternion.LookRotation(volumeForward, Vector3.up);
        fill.transform.localScale = new Vector3(VolumeWidth, VolumeHeight, VolumeLength);
        fill.GetComponent<Renderer>().material = volumeMaterial;
        Destroy(fill.GetComponent<Collider>());

        Vector3[] corners = VolumeCorners();
        int[,] edges =
        {
            {0, 1}, {1, 2}, {2, 3}, {3, 0},
            {4, 5}, {5, 6}, {6, 7}, {7, 4},
            {0, 4}, {1, 5}, {2, 6}, {3, 7}
        };

        for (int i = 0; i < edges.GetLength(0); i++)
            DrawWorldLine($"Volume Edge {i}", new Vector3[] { corners[edges[i, 0]], corners[edges[i, 1]] }, edge, activeShot ? 0.018f : 0.012f);

        DrawGroundGrid(edge);
        DrawDepthCurtains(edge, activeShot);
    }

    private void DrawTomographyField(Vector3 shotOrigin, ResonanceScanMode mode, ResonanceScanResult result, bool activeShot)
    {
        if (tomographyField == null)
            tomographyField = new ResonanceTomographyField();

        tomographyField.Rebuild(shotOrigin, volumeForward, VolumeWidth, VolumeLength, VolumeHeight, AboveGround, result);
        DrawProbabilityVoxels(tomographyField, mode, activeShot);
        DrawProbabilitySlices(tomographyField, mode, activeShot);
    }

    private void DrawProbabilityVoxels(ResonanceTomographyField field, ResonanceScanMode mode, bool activeShot)
    {
        Dictionary<ResonanceMaterialKind, MeshBuilder> builders = new();
        IReadOnlyList<ResonanceTomographyField.CellSample> samples = field.ActiveSamples;
        int drawn = 0;
        int maxSamples = activeShot ? 430 : 210;

        for (int i = 0; i < samples.Count && drawn < maxSamples; i++)
        {
            ResonanceTomographyField.CellSample sample = samples[i];
            if (sample.Strength < (activeShot ? 0.18f : 0.24f))
                continue;

            if (!builders.TryGetValue(sample.Kind, out MeshBuilder builder))
            {
                builder = new MeshBuilder();
                builders.Add(sample.Kind, builder);
            }

            Vector3 scale = new Vector3(sample.Size.x * 0.72f, sample.Size.y * 0.52f, sample.Size.z * 0.72f);
            AddOrientedBox(builder, sample.Position, scale, volumeRight, Vector3.up, volumeForward);
            drawn++;
        }

        foreach (KeyValuePair<ResonanceMaterialKind, MeshBuilder> pair in builders)
        {
            if (pair.Value.Vertices.Count == 0)
                continue;

            GameObject go = new GameObject($"{pair.Key} Probability Voxel Field");
            go.transform.SetParent(dynamicRoot, true);
            MeshFilter filter = go.AddComponent<MeshFilter>();
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            Mesh mesh = new Mesh();
            mesh.name = go.name;
            mesh.SetVertices(pair.Value.Vertices);
            mesh.SetTriangles(pair.Value.Triangles, 0);
            mesh.RecalculateBounds();
            filter.sharedMesh = mesh;

            Color color = ResonanceTomographyField.ColorFor(pair.Key);
            color.a *= mode == ResonanceScanMode.Assay ? 0.72f : 1f;
            renderer.material = CreateTransparentMaterial(color, pair.Key == ResonanceMaterialKind.UnstableRift ? 1.25f : 0.72f);
        }
    }

    private void DrawProbabilitySlices(ResonanceTomographyField field, ResonanceScanMode mode, bool activeShot)
    {
        int[] sliceIndices = activeShot ? new int[] { 4, 10, 16 } : new int[] { 7, 14 };
        Color frameColor = mode == ResonanceScanMode.Assay
            ? new Color(1f, 0.82f, 0.36f, 0.54f)
            : new Color(0.32f, 0.96f, 1f, 0.58f);

        for (int i = 0; i < sliceIndices.Length; i++)
        {
            List<ResonanceTomographyField.CellSample> slice = new();
            field.GetRangeSlice(sliceIndices[i], slice, activeShot ? 0.15f : 0.22f);
            if (slice.Count == 0)
                continue;

            MeshBuilder builder = new MeshBuilder();
            for (int s = 0; s < slice.Count; s++)
            {
                ResonanceTomographyField.CellSample sample = slice[s];
                Vector3 scale = new Vector3(sample.Size.x * 0.92f, sample.Size.y * 0.92f, 0.035f);
                AddOrientedBox(builder, sample.Position, scale, volumeRight, Vector3.up, volumeForward);
            }

            GameObject go = new GameObject($"Range Slice Probability Matrix {i + 1}");
            go.transform.SetParent(dynamicRoot, true);
            MeshFilter filter = go.AddComponent<MeshFilter>();
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            Mesh mesh = new Mesh();
            mesh.name = go.name;
            mesh.SetVertices(builder.Vertices);
            mesh.SetTriangles(builder.Triangles, 0);
            mesh.RecalculateBounds();
            filter.sharedMesh = mesh;

            Color fill = frameColor;
            fill.a = activeShot ? 0.24f : 0.16f;
            renderer.material = CreateTransparentMaterial(fill, activeShot ? 1.1f : 0.55f);
        }
    }

    private void DrawGroundGrid(Color color)
    {
        Color gridColor = color;
        gridColor.a *= 0.45f;

        for (int x = 0; x <= GridColumns; x++)
        {
            float lateral = Mathf.Lerp(-VolumeWidth * 0.5f, VolumeWidth * 0.5f, x / (float)GridColumns);
            DrawWorldLine($"Survey Grid Cross {x}", new Vector3[]
            {
                GroundPoint(lateral, 0f, 0.05f),
                GroundPoint(lateral, VolumeLength, 0.05f)
            }, gridColor, 0.007f);
        }

        for (int z = 0; z <= GridRows; z++)
        {
            float depth = Mathf.Lerp(0f, VolumeLength, z / (float)GridRows);
            DrawWorldLine($"Survey Grid Range {z}", new Vector3[]
            {
                GroundPoint(-VolumeWidth * 0.5f, depth, 0.05f),
                GroundPoint(VolumeWidth * 0.5f, depth, 0.05f)
            }, gridColor, 0.007f);
        }
    }

    private void DrawDepthCurtains(Color color, bool activeShot)
    {
        ClearSlicePlanes();

        int planeCount = activeShot ? 3 : 2;
        for (int i = 0; i < planeCount; i++)
        {
            GameObject plane = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plane.name = $"Moving Tomography Slice {i + 1}";
            plane.transform.SetParent(sliceRoot, true);
            plane.GetComponent<Renderer>().material = sliceMaterial;
            Destroy(plane.GetComponent<Collider>());

            float t = planeCount == 1 ? 0.5f : i / (float)(planeCount - 1);
            PositionSlicePlane(plane.transform, t, i);

            Color lineColor = color;
            lineColor.a *= 0.62f;
            DrawSliceFrame(i, t, lineColor);
        }
    }

    private void DrawSliceFrame(int index, float t, Color color)
    {
        float depth = Mathf.Lerp(1.2f, VolumeLength - 1.2f, t);
        Vector3 topLeft = GroundPoint(-VolumeWidth * 0.5f, depth, AboveGround);
        Vector3 topRight = GroundPoint(VolumeWidth * 0.5f, depth, AboveGround);
        Vector3 bottomLeft = GroundPoint(-VolumeWidth * 0.5f, depth, -VolumeHeight + AboveGround);
        Vector3 bottomRight = GroundPoint(VolumeWidth * 0.5f, depth, -VolumeHeight + AboveGround);

        DrawWorldLine($"Slice Frame {index}", new Vector3[] { topLeft, topRight, bottomRight, bottomLeft, topLeft }, color, 0.015f);
    }

    private void DrawSurfaceShot(Vector3 shotOrigin, ResonanceScanMode mode)
    {
        Color color = mode == ResonanceScanMode.Depth
            ? new Color(0.34f, 0.95f, 1f, 0.9f)
            : mode == ResonanceScanMode.Assay
                ? new Color(1f, 0.86f, 0.34f, 0.9f)
                : new Color(0.78f, 0.94f, 1f, 0.86f);

        DrawWorldLine("Shot Injection Stem", new Vector3[]
        {
            shotOrigin + Vector3.up * 1.25f,
            shotOrigin + Vector3.up * 0.03f
        }, color, 0.04f);

        for (int i = 0; i < 4; i++)
        {
            float radius = 0.72f + i * 0.58f;
            Color ringColor = color;
            ringColor.a *= Mathf.Lerp(0.72f, 0.22f, i / 3f);
            DrawGroundEllipse($"Shot Wavefront {i + 1}", shotOrigin, radius, radius * 0.72f, ringColor, 0.017f);
        }
    }

    private void DrawAllKnownAnomalies(ResonanceScanResult result)
    {
        ResonanceSource[] sources = FindObjectsByType<ResonanceSource>(FindObjectsSortMode.None);
        for (int i = 0; i < sources.Length; i++)
        {
            ResonanceSource source = sources[i];
            if (source == null || source.Recovered)
                continue;

            Vector3 delta = source.transform.position - (volumeOrigin - volumeForward * (VolumeLength * 0.5f));
            float forwardDistance = Vector3.Dot(delta, volumeForward);
            float lateralDistance = Vector3.Dot(delta, volumeRight);
            if (forwardDistance < -1.5f || forwardDistance > VolumeLength + 2f || Mathf.Abs(lateralDistance) > VolumeWidth * 0.72f)
                continue;

            bool current = result != null && result.HasHit && result.Source == source;
            float memoryConfidence = ResonanceSurveyMemory.ConfidenceFor(source);
            float confidence = Mathf.Clamp01(Mathf.Max(memoryConfidence, current ? result.Confidence : 0f));
            if (!current && confidence <= 0.02f)
                confidence = source.MaterialKind == ResonanceMaterialKind.WaterPocket ? 0.18f : 0.07f;

            DrawAnomalyVolume(source, confidence, current);
        }
    }

    private void DrawAnomalyVolume(ResonanceSource source, float confidence, bool current)
    {
        ResonanceMaterialProfile profile = source.Profile;
        Vector3 center = AnomalyCenter(source);
        Vector3 scale = AnomalyScale(source.MaterialKind, confidence);
        Color color = profile.SignalColor;
        color.a = Mathf.Lerp(0.11f, current ? 0.42f : 0.28f, confidence);

        int shellCount = current ? 4 : 3;
        for (int i = 0; i < shellCount; i++)
        {
            float shellT = i / Mathf.Max(1f, shellCount - 1f);
            Color shellColor = color;
            shellColor.a *= Mathf.Lerp(0.95f, 0.25f, shellT);
            Vector3 shellScale = scale * Mathf.Lerp(0.62f, 1.22f, shellT);

            GameObject shell = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            shell.name = $"{profile.DisplayName} Tomography Isosurface {i + 1}";
            shell.transform.SetParent(dynamicRoot, true);
            shell.transform.position = center + JitterFor(source, i) * (source.MaterialKind == ResonanceMaterialKind.UnstableRift ? 0.16f : 0.035f);
            shell.transform.rotation = Quaternion.LookRotation(volumeForward, Vector3.up) * AnomalyRotation(source.MaterialKind, i);
            shell.transform.localScale = shellScale;
            shell.GetComponent<Renderer>().material = CreateTransparentMaterial(shellColor, current ? 1.4f : 0.7f);
            Destroy(shell.GetComponent<Collider>());
            pulseTransforms.Add(shell.transform);
        }

        DrawAnomalyWire(source, center, scale, profile.SignalColor, confidence, current);
        DrawDepthStem(source, center, profile.SignalColor, confidence);
    }

    private void DrawAnomalyWire(ResonanceSource source, Vector3 center, Vector3 scale, Color color, float confidence, bool current)
    {
        color.a = Mathf.Lerp(0.22f, current ? 0.85f : 0.55f, confidence);
        int rings = source.MaterialKind == ResonanceMaterialKind.UnstableRift ? 5 : 3;

        for (int i = 0; i < rings; i++)
        {
            float yOffset = Mathf.Lerp(-0.35f, 0.35f, rings == 1 ? 0.5f : i / (float)(rings - 1)) * scale.y;
            float ringScale = Mathf.Sqrt(Mathf.Clamp01(1f - Mathf.Abs(yOffset) / Mathf.Max(0.01f, scale.y)));
            DrawWorldEllipse(
                $"{source.Profile.DisplayName} Wire Ring {i + 1}",
                center + Vector3.up * yOffset,
                volumeRight,
                volumeForward,
                scale.x * 0.5f * ringScale,
                scale.z * 0.5f * ringScale,
                color,
                current ? 0.028f : 0.018f,
                source.MaterialKind == ResonanceMaterialKind.UnstableRift);
        }

        if (source.MaterialKind == ResonanceMaterialKind.LivingRoot)
            DrawRootTendrils(center, color, confidence);
        else if (source.MaterialKind == ResonanceMaterialKind.UnstableRift)
            DrawFaultVolume(center, color, confidence);
        else if (source.MaterialKind == ResonanceMaterialKind.WaterPocket)
            DrawWaterStrata(center, color, confidence);
    }

    private void DrawDepthStem(ResonanceSource source, Vector3 center, Color color, float confidence)
    {
        color.a = Mathf.Lerp(0.2f, 0.6f, confidence);
        Vector3 surface = GroundAt(source.transform.position) + Vector3.up * 0.08f;
        DrawWorldLine($"{source.Profile.DisplayName} Depth Tie", new Vector3[] { surface, center }, color, 0.012f);
    }

    private void DrawRayBundle(Vector3 shotOrigin, ResonanceScanResult result)
    {
        if (result == null || !result.HasHit || result.Source == null)
            return;

        Color color = result.Profile.SignalColor;
        color.a = 0.72f;
        Vector3 target = AnomalyCenter(result.Source);
        Vector3 mid = (shotOrigin + target) * 0.5f + Vector3.up * 0.18f;
        DrawWorldLine("First Break Travel Path", new Vector3[] { shotOrigin + Vector3.up * 0.05f, mid, target }, color, 0.025f);

        for (int i = 0; i < 4; i++)
        {
            float lateral = Mathf.Lerp(-VolumeWidth * 0.42f, VolumeWidth * 0.42f, i / 3f);
            Vector3 sensor = GroundPoint(lateral, Mathf.Lerp(1.6f, VolumeLength - 1.4f, i / 3f), 0.08f);
            Color sensorColor = color;
            sensorColor.a = 0.38f;
            DrawWorldLine($"Receiver Ray {i + 1}", new Vector3[] { target, sensor }, sensorColor, 0.012f);
            DrawSmallCube($"Receiver Voxel {i + 1}", sensor + Vector3.up * 0.09f, Vector3.one * 0.13f, sensorColor, 0.7f);
        }
    }

    private void DrawRootTendrils(Vector3 center, Color color, float confidence)
    {
        color.a = Mathf.Lerp(0.28f, 0.78f, confidence);
        for (int i = 0; i < 7; i++)
        {
            float side = i % 2 == 0 ? 1f : -1f;
            Vector3 a = center;
            Vector3 b = center + volumeRight * side * Mathf.Lerp(0.5f, 1.9f, i / 6f) + volumeForward * Mathf.Lerp(-0.55f, 0.85f, Hash01(i + 5)) + Vector3.up * Mathf.Lerp(-0.32f, 0.18f, Hash01(i + 12));
            Vector3 c = b + volumeRight * side * Mathf.Lerp(0.32f, 0.85f, Hash01(i + 40)) + volumeForward * Mathf.Lerp(-0.45f, 0.45f, Hash01(i + 60));
            DrawWorldLine($"Root Reconstruction Tendril {i + 1}", new Vector3[] { a, b, c }, color, 0.022f);
        }
    }

    private void DrawFaultVolume(Vector3 center, Color color, float confidence)
    {
        color.a = Mathf.Lerp(0.42f, 0.86f, confidence);
        for (int i = 0; i < 6; i++)
        {
            float offset = Mathf.Lerp(-1.4f, 1.4f, i / 5f);
            Vector3 a = center + volumeRight * offset + Vector3.up * -1.1f + volumeForward * Mathf.Sin(i * 1.7f) * 0.28f;
            Vector3 b = center + volumeRight * (offset * 0.55f) + Vector3.up * 0.15f + volumeForward * Mathf.Cos(i * 2.1f) * 0.42f;
            Vector3 c = center + volumeRight * -offset + Vector3.up * 1.0f + volumeForward * Mathf.Sin(i * 0.9f) * 0.35f;
            DrawWorldLine($"Rift Fault Thread {i + 1}", new Vector3[] { a, b, c }, color, 0.028f);
        }
    }

    private void DrawWaterStrata(Vector3 center, Color color, float confidence)
    {
        color.a = Mathf.Lerp(0.26f, 0.64f, confidence);
        for (int i = 0; i < 4; i++)
        {
            Vector3 layerCenter = center + Vector3.up * Mathf.Lerp(-0.36f, 0.3f, i / 3f);
            DrawWorldEllipse($"Water Lens Layer {i + 1}", layerCenter, volumeRight, volumeForward, 1.9f - i * 0.22f, 0.72f - i * 0.08f, color, 0.016f, false);
        }
    }

    private void AnimateSlicePlanes()
    {
        if (sliceRoot == null || sliceRoot.childCount == 0)
            return;

        float pulse = Mathf.Repeat(Time.time * 0.18f, 1f);
        for (int i = 0; i < sliceRoot.childCount; i++)
        {
            float offset = Mathf.Repeat(pulse + i / Mathf.Max(1f, sliceRoot.childCount), 1f);
            PositionSlicePlane(sliceRoot.GetChild(i), offset, i);
        }
    }

    private void PositionSlicePlane(Transform plane, float t, int index)
    {
        float depth = Mathf.Lerp(0.7f, VolumeLength - 0.7f, Mathf.Clamp01(t));
        plane.position = GroundPoint(0f, depth, AboveGround - VolumeHeight * 0.5f);
        plane.rotation = Quaternion.LookRotation(volumeForward, Vector3.up);
        plane.localScale = new Vector3(VolumeWidth, VolumeHeight, 0.025f);
    }

    private void AnimatePulseObjects()
    {
        if (!hasShot)
            return;

        float t = Mathf.Clamp01((Time.time - lastShotTime) / 1.2f);
        float pulse = Mathf.Sin(t * Mathf.PI) * 0.08f;
        for (int i = 0; i < pulseTransforms.Count; i++)
        {
            Transform target = pulseTransforms[i];
            if (target == null)
                continue;
            target.localScale *= 1f + pulse * Time.deltaTime * 3f;
        }
    }

    private void DrawSmallCube(string name, Vector3 position, Vector3 scale, Color color, float emission)
    {
        GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube.name = name;
        cube.transform.SetParent(dynamicRoot, true);
        cube.transform.position = position;
        cube.transform.rotation = Quaternion.LookRotation(volumeForward, Vector3.up);
        cube.transform.localScale = scale;
        cube.GetComponent<Renderer>().material = CreateTransparentMaterial(color, emission);
        Destroy(cube.GetComponent<Collider>());
    }

    private sealed class MeshBuilder
    {
        public readonly List<Vector3> Vertices = new();
        public readonly List<int> Triangles = new();
    }

    private static void AddOrientedBox(MeshBuilder builder, Vector3 center, Vector3 scale, Vector3 axisX, Vector3 axisY, Vector3 axisZ)
    {
        int start = builder.Vertices.Count;
        Vector3 x = axisX.normalized * (scale.x * 0.5f);
        Vector3 y = axisY.normalized * (scale.y * 0.5f);
        Vector3 z = axisZ.normalized * (scale.z * 0.5f);

        builder.Vertices.Add(center - x - y - z);
        builder.Vertices.Add(center + x - y - z);
        builder.Vertices.Add(center + x + y - z);
        builder.Vertices.Add(center - x + y - z);
        builder.Vertices.Add(center - x - y + z);
        builder.Vertices.Add(center + x - y + z);
        builder.Vertices.Add(center + x + y + z);
        builder.Vertices.Add(center - x + y + z);

        AddQuad(builder, start, 0, 1, 2, 3);
        AddQuad(builder, start, 5, 4, 7, 6);
        AddQuad(builder, start, 4, 0, 3, 7);
        AddQuad(builder, start, 1, 5, 6, 2);
        AddQuad(builder, start, 3, 2, 6, 7);
        AddQuad(builder, start, 4, 5, 1, 0);
    }

    private static void AddQuad(MeshBuilder builder, int start, int a, int b, int c, int d)
    {
        builder.Triangles.Add(start + a);
        builder.Triangles.Add(start + b);
        builder.Triangles.Add(start + c);
        builder.Triangles.Add(start + a);
        builder.Triangles.Add(start + c);
        builder.Triangles.Add(start + d);
    }

    private void DrawWorldLine(string name, Vector3[] points, Color color, float width)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(dynamicRoot, true);

        LineRenderer line = go.AddComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.positionCount = points.Length;
        line.widthMultiplier = width;
        line.numCapVertices = 2;
        line.material = lineMaterial;
        line.startColor = color;
        line.endColor = color;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.SetPositions(points);
    }

    private void DrawGroundEllipse(string name, Vector3 center, float radiusX, float radiusZ, Color color, float width)
    {
        DrawWorldEllipse(name, center + Vector3.up * 0.045f, volumeRight, volumeForward, radiusX, radiusZ, color, width, false);
    }

    private void DrawWorldEllipse(string name, Vector3 center, Vector3 axisA, Vector3 axisB, float radiusA, float radiusB, Color color, float width, bool jagged)
    {
        const int segments = 80;
        Vector3[] points = new Vector3[segments + 1];
        for (int i = 0; i <= segments; i++)
        {
            float angle = i / (float)segments * Mathf.PI * 2f;
            float jitter = jagged ? 1f + Mathf.Sin(angle * 5f + center.x * 1.31f) * 0.12f + Mathf.Sin(angle * 13f) * 0.06f : 1f;
            points[i] = center + axisA * (Mathf.Cos(angle) * radiusA * jitter) + axisB * (Mathf.Sin(angle) * radiusB * jitter);
        }

        DrawWorldLine(name, points, color, width);
    }

    private Vector3 GroundPoint(float lateral, float depth, float heightOffset)
    {
        Vector3 basePoint = volumeOrigin - volumeForward * (VolumeLength * 0.5f) + volumeForward * depth + volumeRight * lateral;
        return GroundAt(basePoint) + Vector3.up * heightOffset;
    }

    private Vector3 GroundAt(Vector3 position)
    {
        Vector3 start = position + Vector3.up * 30f;
        if (Physics.Raycast(start, Vector3.down, out RaycastHit hit, 80f, ~0, QueryTriggerInteraction.Ignore))
            return hit.point;
        return position;
    }

    private Vector3 VolumeCenter()
    {
        return GroundAt(volumeOrigin) + Vector3.up * (AboveGround - VolumeHeight * 0.5f);
    }

    private Vector3[] VolumeCorners()
    {
        Vector3 start = volumeOrigin - volumeForward * (VolumeLength * 0.5f);
        Vector3 end = volumeOrigin + volumeForward * (VolumeLength * 0.5f);
        float halfWidth = VolumeWidth * 0.5f;
        float top = AboveGround;
        float bottom = AboveGround - VolumeHeight;

        return new Vector3[]
        {
            GroundAt(start - volumeRight * halfWidth) + Vector3.up * top,
            GroundAt(start + volumeRight * halfWidth) + Vector3.up * top,
            GroundAt(end + volumeRight * halfWidth) + Vector3.up * top,
            GroundAt(end - volumeRight * halfWidth) + Vector3.up * top,
            GroundAt(start - volumeRight * halfWidth) + Vector3.up * bottom,
            GroundAt(start + volumeRight * halfWidth) + Vector3.up * bottom,
            GroundAt(end + volumeRight * halfWidth) + Vector3.up * bottom,
            GroundAt(end - volumeRight * halfWidth) + Vector3.up * bottom
        };
    }

    private Vector3 AnomalyCenter(ResonanceSource source)
    {
        Vector3 ground = GroundAt(source.transform.position);
        float depth = DepthFor(source.MaterialKind);
        return ground + Vector3.up * -depth;
    }

    private static float DepthFor(ResonanceMaterialKind kind)
    {
        switch (kind)
        {
            case ResonanceMaterialKind.LivingRoot:
                return 0.72f;
            case ResonanceMaterialKind.WaterPocket:
                return 1.65f;
            case ResonanceMaterialKind.HollowRelic:
                return 1.22f;
            case ResonanceMaterialKind.UnstableRift:
                return 1.05f;
            case ResonanceMaterialKind.RichCrystal:
                return 0.82f;
            default:
                return 0.58f;
        }
    }

    private static Vector3 AnomalyScale(ResonanceMaterialKind kind, float confidence)
    {
        float blur = Mathf.Lerp(1.45f, 0.82f, confidence);
        switch (kind)
        {
            case ResonanceMaterialKind.LivingRoot:
                return new Vector3(2.8f, 0.55f, 1.6f) * blur;
            case ResonanceMaterialKind.WaterPocket:
                return new Vector3(3.4f, 0.5f, 1.7f) * blur;
            case ResonanceMaterialKind.HollowRelic:
                return new Vector3(1.35f, 0.9f, 1.25f) * blur;
            case ResonanceMaterialKind.RichCrystal:
                return new Vector3(1.1f, 1.45f, 1.1f) * blur;
            case ResonanceMaterialKind.UnstableRift:
                return new Vector3(2.8f, 1.3f, 0.55f) * blur;
            case ResonanceMaterialKind.CrackedStone:
                return new Vector3(1.9f, 0.9f, 1.2f) * blur;
            default:
                return new Vector3(1.5f, 0.85f, 1.15f) * blur;
        }
    }

    private static Quaternion AnomalyRotation(ResonanceMaterialKind kind, int shell)
    {
        switch (kind)
        {
            case ResonanceMaterialKind.UnstableRift:
                return Quaternion.Euler(0f, 28f + shell * 13f, 62f);
            case ResonanceMaterialKind.RichCrystal:
                return Quaternion.Euler(18f + shell * 8f, shell * 31f, -12f);
            case ResonanceMaterialKind.WaterPocket:
                return Quaternion.Euler(0f, shell * 11f, 0f);
            default:
                return Quaternion.Euler(shell * 5f, shell * 17f, shell * -7f);
        }
    }

    private static Vector3 JitterFor(ResonanceSource source, int shell)
    {
        int seed = source.GetInstanceID() + shell * 71;
        return new Vector3(Hash01(seed) - 0.5f, Hash01(seed + 17) - 0.5f, Hash01(seed + 43) - 0.5f);
    }

    private void ClearDynamic()
    {
        pulseTransforms.Clear();
        if (dynamicRoot == null)
            return;

        for (int i = dynamicRoot.childCount - 1; i >= 0; i--)
            Destroy(dynamicRoot.GetChild(i).gameObject);

        sliceRoot = new GameObject("Tomography Slice Curtains").transform;
        sliceRoot.SetParent(dynamicRoot, false);
    }

    private void ClearSlicePlanes()
    {
        if (sliceRoot == null)
            return;

        for (int i = sliceRoot.childCount - 1; i >= 0; i--)
            Destroy(sliceRoot.GetChild(i).gameObject);
    }

    private static float Hash01(int seed)
    {
        float value = Mathf.Sin(seed * 12.9898f + 78.233f) * 43758.5453f;
        return value - Mathf.Floor(value);
    }

    private static Material CreateLineMaterial()
    {
        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null)
            shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null)
            shader = Shader.Find("Standard");
        return new Material(shader);
    }

    private static Material CreateTransparentMaterial(Color color, float emission)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null)
            shader = Shader.Find("Standard");

        Material material = new Material(shader);
        material.color = color;
        material.SetColor("_BaseColor", color);
        material.SetColor("_Color", color);
        material.SetFloat("_Surface", 1f);
        material.SetFloat("_Blend", 0f);
        material.SetOverrideTag("RenderType", "Transparent");
        material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        material.SetInt("_ZWrite", 0);
        material.DisableKeyword("_ALPHATEST_ON");
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.EnableKeyword("_EMISSION");
        material.SetColor("_EmissionColor", color * emission);
        material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        return material;
    }
}
