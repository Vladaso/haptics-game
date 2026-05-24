using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

// Full-screen, north-up overview map of the whole world (press M to toggle).
//
// Unlike the corner minimap (which follows the player and shows a small section),
// this parks a dedicated orthographic camera high above the terrain center, zoomed
// out to frame the ENTIRE island, and renders it to a rectangular RenderTexture.
// NPC and player markers are projected by absolute world position onto that frame.
//
// Everything (camera, render texture, UI) is built at runtime — no scene setup.
public class WorldMap : MonoBehaviour
{
    public static bool IsOpen { get; private set; }

    [Header("Bounds")]
    [Tooltip("If off, the map auto-fits to the LandTerrain (or the largest Terrain).")]
    [SerializeField] private bool useManualBounds = false;
    [SerializeField] private Vector3 manualCenter = Vector3.zero;
    [SerializeField] private Vector2 manualSizeXZ = new Vector2(200f, 200f);

    [Header("Render")]
    [Tooltip("Vertical resolution of the map texture; width scales to the terrain aspect.")]
    [SerializeField] private int textureHeight = 1024;
    [SerializeField] private Color outsideColor = new Color(0.06f, 0.07f, 0.09f, 1f);
    [Tooltip("Layers the map camera draws. UI is always excluded.")]
    [SerializeField] private LayerMask renderLayers = ~0;

    [Header("UI")]
    [SerializeField] private float screenFill = 0.88f;           // fraction of screen the map fills
    [SerializeField] private Color backdropColor = new Color(0f, 0f, 0f, 0.75f);
    [SerializeField] private float markerSize = 18f;
    [SerializeField] private float labelFontSize = 16f;
    [SerializeField] private Color playerColor = new Color(0.35f, 0.8f, 1f, 1f);
    [Tooltip("Outline drawn around every marker for readability.")]
    [SerializeField] private Color strokeColor = new Color(0f, 0f, 0f, 0.9f);
    [SerializeField] private float strokeWidth = 3f;

    // World footprint (XZ).
    private float _minX, _minZ, _sizeX, _sizeZ;

    private Camera _cam;
    private RenderTexture _rt;

    private Canvas _canvas;
    private RectTransform _mapRect;       // RawImage showing the RT
    private RectTransform _markerLayer;   // same rect, holds marker dots/labels
    private GameObject _backdrop;

    private readonly List<GameObject> _markers = new List<GameObject>();
    private RectTransform _playerMarker;
    private RectTransform _playerShape; // rotated to show player facing

    // Shared marker shape textures (white, tinted per marker).
    private Texture2D _circleTex;
    private Texture2D _arrowTex;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => IsOpen = false;

    private void Start()
    {
        ComputeBounds();
        GenerateMarkerTextures();
        BuildCamera();
        BuildUI();
        SetOpen(false);
    }

    // ── Bounds ────────────────────────────────────────────────────────────────
    private void ComputeBounds()
    {
        if (useManualBounds)
        {
            _sizeX = manualSizeXZ.x; _sizeZ = manualSizeXZ.y;
            _minX = manualCenter.x - _sizeX * 0.5f;
            _minZ = manualCenter.z - _sizeZ * 0.5f;
            _camTopY = manualCenter.y + 200f;
            _camFar  = 600f;
            return;
        }

        Terrain land = PickTerrain();
        if (land != null)
        {
            Vector3 size = land.terrainData.size;
            Vector3 pos  = land.transform.position; // terrain origin = min corner
            _minX = pos.x; _minZ = pos.z;
            _sizeX = size.x; _sizeZ = size.z;
            _camTopY = pos.y + size.y + 50f;
            _camFar  = size.y + 150f;
            return;
        }

        // Fallback: encapsulate NPCs with padding.
        Bounds b = new Bounds(Vector3.zero, Vector3.one * 50f);
        bool any = false;
        foreach (var npc in Npc.All)
        {
            if (npc == null) continue;
            if (!any) { b = new Bounds(npc.transform.position, Vector3.zero); any = true; }
            else b.Encapsulate(npc.transform.position);
        }
        b.Expand(40f);
        _minX = b.min.x; _minZ = b.min.z;
        _sizeX = Mathf.Max(b.size.x, 20f); _sizeZ = Mathf.Max(b.size.z, 20f);
        _camTopY = b.max.y + 200f;
        _camFar  = 600f;
    }

    private float _camTopY;
    private float _camFar;

    private static Terrain PickTerrain()
    {
        Terrain[] terrains = Terrain.activeTerrains;
        if (terrains == null || terrains.Length == 0) return null;

        Terrain best = null;
        float bestArea = -1f;
        foreach (var t in terrains)
        {
            if (t == null || t.terrainData == null) continue;
            if (t.name == "LandTerrain") return t; // explicit land terrain wins
            Vector3 s = t.terrainData.size;
            float area = s.x * s.z;
            if (area > bestArea) { bestArea = area; best = t; }
        }
        return best;
    }

    // ── Camera ────────────────────────────────────────────────────────────────
    private void BuildCamera()
    {
        float aspect = _sizeZ > 0f ? _sizeX / _sizeZ : 1f;
        int texW = Mathf.Max(64, Mathf.RoundToInt(textureHeight * aspect));

        _rt = new RenderTexture(texW, textureHeight, 16, RenderTextureFormat.ARGB32)
        {
            name = "WorldMapRT",
            antiAliasing = 1,
        };
        _rt.Create();

        var camGO = new GameObject("WorldMapCamera");
        camGO.transform.SetParent(transform, false);
        camGO.transform.position = new Vector3(_minX + _sizeX * 0.5f, _camTopY, _minZ + _sizeZ * 0.5f);
        camGO.transform.rotation = Quaternion.Euler(90f, 0f, 0f); // straight down, +Z = up in image

        _cam = camGO.AddComponent<Camera>();
        _cam.orthographic     = true;
        _cam.orthographicSize = _sizeZ * 0.5f;
        _cam.aspect           = aspect;
        _cam.clearFlags       = CameraClearFlags.SolidColor;
        _cam.backgroundColor  = outsideColor;
        _cam.cullingMask      = renderLayers & ~(1 << 5); // never draw UI layer
        _cam.nearClipPlane    = 0.3f;
        _cam.farClipPlane     = _camFar;
        _cam.targetTexture    = _rt;
        _cam.enabled          = false; // only renders while the map is open
    }

    // ── UI ────────────────────────────────────────────────────────────────────
    private void BuildUI()
    {
        var canvasGO = new GameObject("WorldMapCanvas");
        canvasGO.transform.SetParent(transform, false);
        _canvas = canvasGO.AddComponent<Canvas>();
        _canvas.renderMode  = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = 30; // above HUD, below nothing important

        var scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode        = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        canvasGO.AddComponent<GraphicRaycaster>();

        // Backdrop
        _backdrop = NewUIChild("Backdrop", canvasGO.transform);
        var brt = _backdrop.GetComponent<RectTransform>();
        brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
        brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;
        var bImg = _backdrop.AddComponent<RawImage>();
        bImg.color = backdropColor;
        bImg.raycastTarget = true;

        // Map image, letterboxed to terrain aspect.
        float aspect = _sizeZ > 0f ? _sizeX / _sizeZ : 1f;
        float maxW = 1920f * screenFill, maxH = 1080f * screenFill;
        float w = maxW, h = w / aspect;
        if (h > maxH) { h = maxH; w = h * aspect; }

        var mapGO = NewUIChild("MapImage", canvasGO.transform);
        _mapRect = mapGO.GetComponent<RectTransform>();
        _mapRect.anchorMin = _mapRect.anchorMax = new Vector2(0.5f, 0.5f);
        _mapRect.pivot = new Vector2(0.5f, 0.5f);
        _mapRect.sizeDelta = new Vector2(w, h);
        var mapImg = mapGO.AddComponent<RawImage>();
        mapImg.texture = _rt;
        mapImg.raycastTarget = false;

        // Marker layer overlays the map exactly.
        var layerGO = NewUIChild("MarkerLayer", mapGO.transform);
        _markerLayer = layerGO.GetComponent<RectTransform>();
        _markerLayer.anchorMin = Vector2.zero; _markerLayer.anchorMax = Vector2.one;
        _markerLayer.offsetMin = Vector2.zero; _markerLayer.offsetMax = Vector2.zero;

        // Title + hint
        var title = MakeLabel("Title", mapGO.transform, "MAP", 30f, Color.white);
        title.rectTransform.anchorMin = new Vector2(0.5f, 1f);
        title.rectTransform.anchorMax = new Vector2(0.5f, 1f);
        title.rectTransform.pivot     = new Vector2(0.5f, 0f);
        title.rectTransform.anchoredPosition = new Vector2(0f, 8f);

        var hint = MakeLabel("Hint", mapGO.transform, "Press M to close", 16f, new Color(1f, 1f, 1f, 0.7f));
        hint.rectTransform.anchorMin = new Vector2(0.5f, 0f);
        hint.rectTransform.anchorMax = new Vector2(0.5f, 0f);
        hint.rectTransform.pivot     = new Vector2(0.5f, 1f);
        hint.rectTransform.anchoredPosition = new Vector2(0f, -8f);
    }

    private static GameObject NewUIChild(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = 5; // UI
        go.GetComponent<RectTransform>().SetParent(parent, false);
        return go;
    }

    private TextMeshProUGUI MakeLabel(string name, Transform parent, string text, float size, Color color)
    {
        var go = NewUIChild(name, parent);
        var rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(220f, 30f);
        var tmp = go.AddComponent<TextMeshProUGUI>();
        tmp.text          = text;
        tmp.fontSize      = size;
        tmp.alignment     = TextAlignmentOptions.Center;
        tmp.color         = color;
        tmp.raycastTarget = false;
        tmp.enableWordWrapping = false;
        tmp.overflowMode  = TextOverflowModes.Overflow;

        var mat = tmp.fontMaterial;
        mat.EnableKeyword(ShaderUtilities.Keyword_Outline);
        mat.SetColor(ShaderUtilities.ID_OutlineColor, new Color(0f, 0f, 0f, 0.9f));
        mat.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.2f);
        return tmp;
    }

    // ── Toggle ──────────────────────────────────────────────────────────────
    private void Update()
    {
        if (MPressed())
        {
            if (!IsOpen && (InGameMenuController.IsMenuOpen || DialogController.IsOpen || QuestMenuController.IsOpen))
                return;
            SetOpen(!IsOpen);
        }

        if (IsOpen) UpdateMarkers();
    }

    private static bool MPressed()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current.mKey.wasPressedThisFrame;
#else
        return Input.GetKeyDown(KeyCode.M);
#endif
    }

    private void SetOpen(bool open)
    {
        IsOpen = open;
        if (_cam != null)    _cam.enabled = open;
        if (_canvas != null) _canvas.gameObject.SetActive(open);

        if (open) RebuildMarkers();
    }

    // ── Markers ────────────────────────────────────────────────────────────
    private void RebuildMarkers()
    {
        foreach (var m in _markers) if (m != null) Destroy(m);
        _markers.Clear();
        _playerMarker = null;

        // NPCs (outlined circles)
        foreach (var npc in Npc.All)
        {
            if (npc == null || !npc.showOnMinimap) continue;
            CreateMarker(npc.displayName, npc.minimapColor, _circleTex, isPlayer: false);
        }

        // Player ("You") — outlined arrow that rotates to show facing.
        var player = MinimapWaypointSystem.Instance != null ? MinimapWaypointSystem.Instance.player : null;
        if (player != null)
        {
            var go = CreateMarker("You", playerColor, _arrowTex, isPlayer: true);
            _playerMarker = go.GetComponent<RectTransform>();
            _playerShape  = go.transform.Find("Shape") as RectTransform;
        }

        UpdateMarkers();
    }

    private GameObject CreateMarker(string label, Color fillColor, Texture2D shapeTex, bool isPlayer)
    {
        // Root (moved by PlaceMarker).
        var root = NewUIChild("Marker", _markerLayer);
        var rt = root.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = Vector2.zero;

        // Shape group (rotated for the player; label stays upright outside it).
        var shape = NewUIChild("Shape", root.transform).GetComponent<RectTransform>();
        shape.anchorMin = shape.anchorMax = new Vector2(0.5f, 0.5f);
        shape.pivot = new Vector2(0.5f, 0.5f);
        shape.sizeDelta = Vector2.zero;

        float fill = isPlayer ? markerSize * 1.35f : markerSize; // arrow reads better a bit larger
        AddShapeImage(shape, shapeTex, strokeColor, fill + strokeWidth * 2f); // outline (behind)
        AddShapeImage(shape, shapeTex, fillColor,   fill);                     // fill (front)

        var lbl = MakeLabel("Label", root.transform, label, labelFontSize, fillColor);
        lbl.rectTransform.anchorMin = lbl.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        lbl.rectTransform.pivot = new Vector2(0.5f, 0f);
        lbl.rectTransform.anchoredPosition = new Vector2(0f, fill * 0.65f + 2f);

        _markers.Add(root);
        return root;
    }

    private static void AddShapeImage(Transform parent, Texture2D tex, Color color, float size)
    {
        var go = NewUIChild("Img", parent);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(size, size);
        var img = go.AddComponent<RawImage>();
        img.texture = tex;
        img.color = color;
        img.raycastTarget = false;
    }

    // ── Procedural marker textures (white, antialiased; tinted per marker) ──
    private void GenerateMarkerTextures()
    {
        _circleTex = MakeCircleTex(64);
        _arrowTex  = MakeArrowTex(64);
    }

    private static Texture2D MakeCircleTex(int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        float r = size * 0.5f;
        var px = new Color[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float dx = x + 0.5f - r, dy = y + 0.5f - r;
            float d = Mathf.Sqrt(dx * dx + dy * dy);
            float a = Mathf.Clamp01(r - d); // ~1px antialiased edge
            px[y * size + x] = new Color(1f, 1f, 1f, a);
        }
        tex.SetPixels(px);
        Finish(tex);
        return tex;
    }

    private static Texture2D MakeArrowTex(int size)
    {
        // Upward-pointing triangle; world +Z (north) maps to image up at 0° rotation.
        Vector2 a = new Vector2(size * 0.5f,  size * 0.94f); // apex (top)
        Vector2 b = new Vector2(size * 0.10f, size * 0.10f); // bottom-left
        Vector2 c = new Vector2(size * 0.90f, size * 0.10f); // bottom-right

        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        var px = new Color[size * size];
        const int S = 4; // supersample for antialiasing
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            int hits = 0;
            for (int sy = 0; sy < S; sy++)
            for (int sx = 0; sx < S; sx++)
            {
                var p = new Vector2(x + (sx + 0.5f) / S, y + (sy + 0.5f) / S);
                if (PointInTriangle(p, a, b, c)) hits++;
            }
            float alpha = hits / (float)(S * S);
            px[y * size + x] = new Color(1f, 1f, 1f, alpha);
        }
        tex.SetPixels(px);
        Finish(tex);
        return tex;
    }

    private static void Finish(Texture2D tex)
    {
        tex.filterMode = FilterMode.Bilinear;
        tex.wrapMode   = TextureWrapMode.Clamp;
        tex.Apply();
    }

    private static bool PointInTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        float d1 = Sign(p, a, b);
        float d2 = Sign(p, b, c);
        float d3 = Sign(p, c, a);
        bool neg = (d1 < 0) || (d2 < 0) || (d3 < 0);
        bool pos = (d1 > 0) || (d2 > 0) || (d3 > 0);
        return !(neg && pos);
    }

    private static float Sign(Vector2 p1, Vector2 p2, Vector2 p3)
        => (p1.x - p3.x) * (p2.y - p3.y) - (p2.x - p3.x) * (p1.y - p3.y);

    private void UpdateMarkers()
    {
        if (_markerLayer == null) return;
        float w = _mapRect.rect.width;
        float h = _mapRect.rect.height;

        int idx = 0;
        foreach (var npc in Npc.All)
        {
            if (npc == null || !npc.showOnMinimap) continue;
            if (idx >= _markers.Count) break;
            PlaceMarker(_markers[idx].GetComponent<RectTransform>(), npc.transform.position, w, h);
            idx++;
        }

        if (_playerMarker != null)
        {
            var player = MinimapWaypointSystem.Instance != null ? MinimapWaypointSystem.Instance.player : null;
            if (player != null)
            {
                PlaceMarker(_playerMarker, player.position, w, h);
                // Rotate the arrow so its apex points where the player faces.
                // Map up = world +Z; UI rotation is CCW, so negate the yaw.
                if (_playerShape != null)
                    _playerShape.localEulerAngles = new Vector3(0f, 0f, -player.eulerAngles.y);
            }
        }
    }

    private void PlaceMarker(RectTransform rt, Vector3 worldPos, float w, float h)
    {
        float u = _sizeX > 0f ? (worldPos.x - _minX) / _sizeX : 0.5f; // 0..1 left→right (world +X)
        float v = _sizeZ > 0f ? (worldPos.z - _minZ) / _sizeZ : 0.5f; // 0..1 bottom→top (world +Z)
        u = Mathf.Clamp01(u);
        v = Mathf.Clamp01(v);
        rt.anchoredPosition = new Vector2((u - 0.5f) * w, (v - 0.5f) * h);
    }

    private void OnDestroy()
    {
        if (IsOpen) IsOpen = false;
        if (_cam != null) _cam.targetTexture = null;
        if (_rt != null) { _rt.Release(); Destroy(_rt); }
        if (_circleTex != null) Destroy(_circleTex);
        if (_arrowTex != null)  Destroy(_arrowTex);
    }
}
