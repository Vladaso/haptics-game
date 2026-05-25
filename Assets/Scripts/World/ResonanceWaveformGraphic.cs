using UnityEngine;
using UnityEngine.UI;

public class ResonanceWaveformGraphic : MaskableGraphic
{
    [SerializeField] private float lineThickness = 3f;

    private float[] samples;

    public void SetSamples(float[] nextSamples, Color signalColor)
    {
        samples = nextSamples;
        color = signalColor;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();

        if (samples == null || samples.Length < 2)
            return;

        Rect rect = rectTransform.rect;
        float width = rect.width;
        float height = rect.height;
        float left = rect.xMin;
        float bottom = rect.yMin;
        float midY = bottom + height * 0.5f;
        float amplitude = height * 0.42f;

        Vector2 previous = new Vector2(left, midY + (samples[0] - 0.5f) * amplitude * 2f);
        for (int i = 1; i < samples.Length; i++)
        {
            float t = i / (samples.Length - 1f);
            Vector2 current = new Vector2(left + t * width, midY + (samples[i] - 0.5f) * amplitude * 2f);
            AddLineSegment(vh, previous, current, lineThickness, color);
            previous = current;
        }
    }

    private static void AddLineSegment(VertexHelper vh, Vector2 a, Vector2 b, float thickness, Color lineColor)
    {
        Vector2 direction = b - a;
        if (direction.sqrMagnitude < 0.001f)
            return;

        direction.Normalize();
        Vector2 normal = new Vector2(-direction.y, direction.x) * thickness * 0.5f;
        int index = vh.currentVertCount;

        vh.AddVert(a - normal, lineColor, Vector2.zero);
        vh.AddVert(a + normal, lineColor, Vector2.zero);
        vh.AddVert(b + normal, lineColor, Vector2.zero);
        vh.AddVert(b - normal, lineColor, Vector2.zero);

        vh.AddTriangle(index, index + 1, index + 2);
        vh.AddTriangle(index, index + 2, index + 3);
    }
}
