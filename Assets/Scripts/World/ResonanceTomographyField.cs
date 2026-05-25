using System.Collections.Generic;
using UnityEngine;

public sealed class ResonanceTomographyField
{
    public const int SizeX = 18;
    public const int SizeY = 10;
    public const int SizeZ = 22;

    private readonly Cell[,,] cells = new Cell[SizeX, SizeY, SizeZ];
    private readonly List<CellSample> activeSamples = new();

    private Vector3 origin;
    private Vector3 right;
    private Vector3 forward;
    private float width;
    private float length;
    private float height;
    private float aboveGround;

    public IReadOnlyList<CellSample> ActiveSamples => activeSamples;

    public struct CellSample
    {
        public Vector3 Position;
        public Vector3 Size;
        public Color Color;
        public float Strength;
        public ResonanceMaterialKind Kind;
    }

    private struct Cell
    {
        public float Density;
        public float Confidence;
        public float Rift;
        public float Water;
        public float Root;
        public float Crystal;
        public float Stone;
        public float Relic;
    }

    public void GetRangeSlice(int zIndex, List<CellSample> buffer, float minStrength)
    {
        buffer.Clear();
        int z = Mathf.Clamp(zIndex, 0, SizeZ - 1);
        Vector3 cellSize = new Vector3(width / SizeX, height / SizeY, length / SizeZ);

        for (int x = 0; x < SizeX; x++)
        {
            for (int y = 0; y < SizeY; y++)
            {
                Cell cell = cells[x, y, z];
                float strength = StrengthFor(cell);
                if (strength < minStrength && cell.Confidence < minStrength * 1.2f)
                    continue;

                ResonanceMaterialKind kind = DominantKind(cell);
                Color color = ColorFor(kind);
                color.a = Mathf.Clamp01(Mathf.Lerp(0.12f, 0.48f, Mathf.Max(strength, cell.Confidence)) * (0.55f + cell.Density));
                buffer.Add(new CellSample
                {
                    Position = CellPosition(x, y, z),
                    Size = cellSize,
                    Color = color,
                    Strength = strength,
                    Kind = kind
                });
            }
        }
    }

    public void Rebuild(
        Vector3 shotOrigin,
        Vector3 shotForward,
        float scanWidth,
        float scanLength,
        float scanHeight,
        float scanAboveGround,
        ResonanceScanResult result)
    {
        width = scanWidth;
        length = scanLength;
        height = scanHeight;
        aboveGround = scanAboveGround;

        forward = Vector3.ProjectOnPlane(shotForward, Vector3.up).normalized;
        if (forward.sqrMagnitude < 0.01f)
            forward = Vector3.forward;
        right = Vector3.Cross(Vector3.up, forward).normalized;
        origin = shotOrigin;

        Clear();
        InjectTerrainPrior();
        InjectShotInfluence(shotOrigin, result);
        InjectSourcePriors(shotOrigin, result);
        BuildActiveSamples();
    }

    private void Clear()
    {
        activeSamples.Clear();
        for (int x = 0; x < SizeX; x++)
        {
            for (int y = 0; y < SizeY; y++)
            {
                for (int z = 0; z < SizeZ; z++)
                    cells[x, y, z] = default;
            }
        }
    }

    private void InjectTerrainPrior()
    {
        for (int x = 0; x < SizeX; x++)
        {
            for (int y = 0; y < SizeY; y++)
            {
                for (int z = 0; z < SizeZ; z++)
                {
                    Vector3 p = CellPosition(x, y, z);
                    float depth = Mathf.Max(0f, GroundAt(p).y - p.y);
                    float nearSurface = Mathf.Exp(-depth * 0.85f);
                    float compaction = Mathf.Clamp01(depth / Mathf.Max(0.01f, height));
                    cells[x, y, z].Density = Mathf.Clamp01(nearSurface * 0.18f + compaction * 0.12f);
                    cells[x, y, z].Stone = Mathf.Clamp01(compaction * 0.08f);
                }
            }
        }

        activeSamples.Sort((a, b) => b.Strength.CompareTo(a.Strength));
    }

    private void InjectShotInfluence(Vector3 shotOrigin, ResonanceScanResult result)
    {
        Vector3 target = result != null && result.HasHit && result.Source != null
            ? result.Source.transform.position
            : shotOrigin + forward * (length * 0.55f);

        for (int x = 0; x < SizeX; x++)
        {
            for (int y = 0; y < SizeY; y++)
            {
                for (int z = 0; z < SizeZ; z++)
                {
                    Vector3 p = CellPosition(x, y, z);
                    float pathDistance = DistanceToSegment(p, shotOrigin, target);
                    float pathWeight = Mathf.Exp(-pathDistance * 1.35f);
                    float confidence = result != null ? result.Confidence : 0.2f;
                    cells[x, y, z].Confidence = Mathf.Max(cells[x, y, z].Confidence, pathWeight * confidence * 0.28f);
                    cells[x, y, z].Density = Mathf.Clamp01(cells[x, y, z].Density + pathWeight * 0.06f);
                }
            }
        }
    }

    private void InjectSourcePriors(Vector3 shotOrigin, ResonanceScanResult result)
    {
        ResonanceSource[] sources = Object.FindObjectsByType<ResonanceSource>(FindObjectsSortMode.None);
        for (int i = 0; i < sources.Length; i++)
        {
            ResonanceSource source = sources[i];
            if (source == null || source.Recovered)
                continue;

            Vector3 local = WorldToField(source.transform.position);
            if (local.x < -0.68f || local.x > 0.68f || local.z < -0.15f || local.z > 1.15f)
                continue;

            bool current = result != null && result.HasHit && result.Source == source;
            float memory = ResonanceSurveyMemory.ConfidenceFor(source);
            float confidence = Mathf.Clamp01(Mathf.Max(memory, current ? result.Confidence : 0.08f));
            float noise = source.Profile.Noise;
            Vector3 sourceCenter = SourceCenter(source);
            Vector3 sigma = SourceSigma(source.MaterialKind) * Mathf.Lerp(1.4f, 0.78f, confidence);

            for (int x = 0; x < SizeX; x++)
            {
                for (int y = 0; y < SizeY; y++)
                {
                    for (int z = 0; z < SizeZ; z++)
                    {
                        Vector3 p = CellPosition(x, y, z);
                        Vector3 d = p - sourceCenter;
                        float gx = Vector3.Dot(d, right) / Mathf.Max(0.01f, sigma.x);
                        float gy = d.y / Mathf.Max(0.01f, sigma.y);
                        float gz = Vector3.Dot(d, forward) / Mathf.Max(0.01f, sigma.z);
                        float influence = Mathf.Exp(-(gx * gx + gy * gy + gz * gz));

                        if (source.MaterialKind == ResonanceMaterialKind.UnstableRift)
                            influence *= Mathf.Lerp(0.72f, 1.25f, Mathf.PerlinNoise(x * 0.37f + i, z * 0.31f));

                        float weighted = influence * Mathf.Lerp(0.24f, 1f, confidence);
                        Cell cell = cells[x, y, z];
                        cell.Density = Mathf.Clamp01(cell.Density + weighted * 0.24f);
                        cell.Confidence = Mathf.Max(cell.Confidence, weighted * (1f - noise * 0.45f));

                        switch (source.MaterialKind)
                        {
                            case ResonanceMaterialKind.StableStone:
                            case ResonanceMaterialKind.CrackedStone:
                                cell.Stone = Mathf.Max(cell.Stone, weighted);
                                break;
                            case ResonanceMaterialKind.LivingRoot:
                                cell.Root = Mathf.Max(cell.Root, weighted);
                                break;
                            case ResonanceMaterialKind.RichCrystal:
                                cell.Crystal = Mathf.Max(cell.Crystal, weighted);
                                break;
                            case ResonanceMaterialKind.WaterPocket:
                                cell.Water = Mathf.Max(cell.Water, weighted);
                                break;
                            case ResonanceMaterialKind.UnstableRift:
                                cell.Rift = Mathf.Max(cell.Rift, weighted);
                                break;
                            case ResonanceMaterialKind.HollowRelic:
                                cell.Relic = Mathf.Max(cell.Relic, weighted);
                                break;
                        }

                        cells[x, y, z] = cell;
                    }
                }
            }
        }
    }

    private void BuildActiveSamples()
    {
        activeSamples.Clear();
        Vector3 cellSize = new Vector3(width / SizeX, height / SizeY, length / SizeZ);

        for (int x = 0; x < SizeX; x++)
        {
            for (int y = 0; y < SizeY; y++)
            {
                for (int z = 0; z < SizeZ; z++)
                {
                    Cell cell = cells[x, y, z];
                    float strength = StrengthFor(cell);
                    if (strength < 0.18f && cell.Confidence < 0.28f)
                        continue;

                    ResonanceMaterialKind kind = DominantKind(cell);
                    Color color = ColorFor(kind);
                    color.a = Mathf.Clamp01(Mathf.Lerp(0.08f, 0.42f, Mathf.Max(strength, cell.Confidence)) * (0.55f + cell.Density));
                    activeSamples.Add(new CellSample
                    {
                        Position = CellPosition(x, y, z),
                        Size = cellSize * Mathf.Lerp(0.56f, 1.12f, strength),
                        Color = color,
                        Strength = strength,
                        Kind = kind
                    });
                }
            }
        }
    }

    private static float StrengthFor(Cell cell)
    {
        return Mathf.Max(cell.Rift, Mathf.Max(cell.Water, Mathf.Max(cell.Root, Mathf.Max(cell.Crystal, Mathf.Max(cell.Stone, cell.Relic)))));
    }

    private ResonanceMaterialKind DominantKind(Cell cell)
    {
        float best = cell.Stone;
        ResonanceMaterialKind kind = ResonanceMaterialKind.StableStone;

        if (cell.Root > best) { best = cell.Root; kind = ResonanceMaterialKind.LivingRoot; }
        if (cell.Crystal > best) { best = cell.Crystal; kind = ResonanceMaterialKind.RichCrystal; }
        if (cell.Water > best) { best = cell.Water; kind = ResonanceMaterialKind.WaterPocket; }
        if (cell.Rift > best) { best = cell.Rift; kind = ResonanceMaterialKind.UnstableRift; }
        if (cell.Relic > best) { kind = ResonanceMaterialKind.HollowRelic; }
        return kind;
    }

    private Vector3 CellPosition(int x, int y, int z)
    {
        float lateral = Mathf.Lerp(-width * 0.5f, width * 0.5f, (x + 0.5f) / SizeX);
        float depth = Mathf.Lerp(0f, length, (z + 0.5f) / SizeZ);
        float vertical = Mathf.Lerp(aboveGround, aboveGround - height, (y + 0.5f) / SizeY);
        Vector3 basePoint = origin + forward * depth + right * lateral;
        return GroundAt(basePoint) + Vector3.up * vertical;
    }

    private Vector3 WorldToField(Vector3 p)
    {
        Vector3 d = p - origin;
        return new Vector3(Vector3.Dot(d, right) / Mathf.Max(0.01f, width), d.y / Mathf.Max(0.01f, height), Vector3.Dot(d, forward) / Mathf.Max(0.01f, length));
    }

    private Vector3 SourceCenter(ResonanceSource source)
    {
        float depth = source.MaterialKind == ResonanceMaterialKind.WaterPocket ? 1.55f
            : source.MaterialKind == ResonanceMaterialKind.HollowRelic ? 1.18f
            : source.MaterialKind == ResonanceMaterialKind.UnstableRift ? 1.02f
            : source.MaterialKind == ResonanceMaterialKind.LivingRoot ? 0.7f
            : 0.62f;
        return GroundAt(source.transform.position) + Vector3.down * depth;
    }

    private static Vector3 SourceSigma(ResonanceMaterialKind kind)
    {
        switch (kind)
        {
            case ResonanceMaterialKind.LivingRoot:
                return new Vector3(2.2f, 0.55f, 1.2f);
            case ResonanceMaterialKind.WaterPocket:
                return new Vector3(2.8f, 0.42f, 1.4f);
            case ResonanceMaterialKind.UnstableRift:
                return new Vector3(2.4f, 1.2f, 0.52f);
            case ResonanceMaterialKind.RichCrystal:
                return new Vector3(0.82f, 1.1f, 0.82f);
            case ResonanceMaterialKind.HollowRelic:
                return new Vector3(1f, 0.75f, 1f);
            default:
                return new Vector3(1.15f, 0.65f, 1f);
        }
    }

    private static float DistanceToSegment(Vector3 p, Vector3 a, Vector3 b)
    {
        Vector3 ab = b - a;
        float t = Vector3.Dot(p - a, ab) / Mathf.Max(0.001f, ab.sqrMagnitude);
        t = Mathf.Clamp01(t);
        return Vector3.Distance(p, a + ab * t);
    }

    private Vector3 GroundAt(Vector3 position)
    {
        Vector3 start = position + Vector3.up * 30f;
        if (Physics.Raycast(start, Vector3.down, out RaycastHit hit, 80f, ~0, QueryTriggerInteraction.Ignore))
            return hit.point;
        return position;
    }

    public static Color ColorFor(ResonanceMaterialKind kind)
    {
        switch (kind)
        {
            case ResonanceMaterialKind.LivingRoot:
                return new Color(0.38f, 1f, 0.56f, 0.36f);
            case ResonanceMaterialKind.RichCrystal:
                return new Color(0.24f, 1f, 0.96f, 0.4f);
            case ResonanceMaterialKind.WaterPocket:
                return new Color(0.08f, 0.5f, 1f, 0.32f);
            case ResonanceMaterialKind.UnstableRift:
                return new Color(1f, 0.28f, 0.08f, 0.42f);
            case ResonanceMaterialKind.HollowRelic:
                return new Color(0.72f, 0.62f, 1f, 0.34f);
            default:
                return new Color(0.56f, 0.86f, 1f, 0.3f);
        }
    }
}
