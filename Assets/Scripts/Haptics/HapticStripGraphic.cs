using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(CanvasRenderer))]
public class HapticStripGraphic : MaskableGraphic
{
    [SerializeField] private Color waveColor = new Color(0.4f, 1f, 0.6f, 1f);

    [Range(0f, 1f)]
    [SerializeField] private float verticalScale = 0.9f;

    [Range(0.5f, 8f)]
    [SerializeField] private float lineThickness = 1.5f;

    private float[] _samples;
    private int _writeHead;
    private int _count;

    public Color WaveColor
    {
        get => waveColor;
        set { waveColor = value; SetVerticesDirty(); }
    }

    public void SetSamples(float[] ring, int writeHead, int count)
    {
        _samples = ring;
        _writeHead = writeHead;
        _count = count;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        if (_samples == null || _samples.Length == 0 || _count < 2) return;

        Rect r = GetPixelAdjustedRect();
        float midY = r.center.y;
        float halfH = r.height * 0.5f * verticalScale;
        float xStep = r.width / (_count - 1);
        float halfThickness = lineThickness * 0.5f;
        int ringLen = _samples.Length;
        int oldest = ((_writeHead - _count) % ringLen + ringLen) % ringLen;

        UIVertex v = UIVertex.simpleVert;
        v.color = waveColor;

        for (int i = 0; i < _count; i++)
        {
            int idx = oldest + i;
            if (idx >= ringLen) idx -= ringLen;
            float sample = _samples[idx];
            if (sample < -1f) sample = -1f;
            else if (sample > 1f) sample = 1f;
            float x = r.xMin + i * xStep;
            float y = midY + sample * halfH;

            v.position = new Vector3(x, y - halfThickness, 0f);
            vh.AddVert(v);
            v.position = new Vector3(x, y + halfThickness, 0f);
            vh.AddVert(v);
        }

        for (int i = 0; i < _count - 1; i++)
        {
            int a = i * 2;
            int b = a + 1;
            int c = a + 2;
            int d = a + 3;
            vh.AddTriangle(a, b, c);
            vh.AddTriangle(b, d, c);
        }
    }
}
