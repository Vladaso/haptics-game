using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class MinimapWaypointSystem : MonoBehaviour
{
    [Header("Scene References")]
    public RectTransform minimapRect;       // RawImage's RectTransform
    public RectTransform waypointContainer; // sibling of RawImage
    public GameObject waypointPrefab;

    [Header("Runtime References (auto-set by player)")]
    public Camera minimapCamera;
    public Transform player;

    [Header("Behavior")]
    [Range(0f, 1f)] public float edgePadding = 0.92f;
    public bool useCameraRotation = true;
    public float fullMapOrthographicSize = 95f;
    public bool drawFullMapOverlay = true;
    public int fullMapTextureSize = 1536;

    [Header("Labels")]
    [Tooltip("Font size of waypoint name labels.")]
    public float labelFontSize = 11f;
    [Tooltip("Vertical offset (px) of the label relative to its icon.")]
    public float labelYOffset = 14f;

    public static MinimapWaypointSystem Instance { get; private set; }

    private readonly Dictionary<string, Waypoint> waypoints = new Dictionary<string, Waypoint>();
    private string activeWaypointId;
    private bool fullMapOpen;
    private bool savedLayout;
    private Vector2 savedAnchorMin;
    private Vector2 savedAnchorMax;
    private Vector2 savedPivot;
    private Vector2 savedAnchoredPosition;
    private Vector2 savedSizeDelta;
    private Vector2 savedContainerAnchorMin;
    private Vector2 savedContainerAnchorMax;
    private Vector2 savedContainerPivot;
    private Vector2 savedContainerAnchoredPosition;
    private Vector2 savedContainerSizeDelta;
    private float savedOrthographicSize;
    private RenderTexture savedMapTexture;
    private RenderTexture fullMapTexture;
    private RawImage minimapImage;
    private bool savedMinimapImageEnabled;
    private bool savedWaypointContainerActive;
    private CameraClearFlags savedCameraClearFlags;
    private Color savedCameraBackgroundColor;
    private bool savedCameraAllowHDR;
    private bool savedCameraAllowMSAA;
    private bool savedCameraForceIntoRenderTexture;
    private bool savedCameraState;

    void Awake()
    {
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        ReleaseFullMapTexture();
    }

    public void BindPlayer(Transform playerTransform, Camera mapCamera)
    {
        player = playerTransform;
        minimapCamera = mapCamera;
    }

    public void UnbindPlayer()
    {
        player = null;
        minimapCamera = null;
    }

    // ---------- Public API ----------

    public void AddWaypoint(Waypoint wp)
    {
        if (wp == null) { Debug.LogError("AddWaypoint: wp is null"); return; }
        if (string.IsNullOrEmpty(wp.id)) { Debug.LogError("AddWaypoint: wp.id is null/empty"); return; }
        if (waypointPrefab == null) { Debug.LogError("AddWaypoint: waypointPrefab not assigned"); return; }
        if (waypointContainer == null) { Debug.LogError("AddWaypoint: waypointContainer not assigned"); return; }

        if (waypoints.ContainsKey(wp.id)) RemoveWaypoint(wp.id);

        GameObject go = Instantiate(waypointPrefab, waypointContainer);

        wp.uiInstance = go.GetComponent<RectTransform>();
        if (wp.uiInstance == null) { Debug.LogError("AddWaypoint: prefab has no RectTransform"); return; }

        wp.uiImage = go.GetComponent<RawImage>();
        if (wp.uiImage == null) { Debug.LogError("AddWaypoint: prefab has no RawImage component"); return; }

        if (wp.icon != null) wp.uiImage.texture = wp.icon;
        wp.uiImage.color = wp.color;

        if (!string.IsNullOrEmpty(wp.label))
            wp.uiLabel = CreateLabel(wp);

        waypoints[wp.id] = wp;

        if (wp.persistent)
        {
            // Persistent waypoints are always shown and never become the single "active" objective.
            SetWaypointVisible(wp, true);
        }
        else if (string.IsNullOrEmpty(activeWaypointId))
        {
            SetActive(wp.id);
        }
        else
        {
            SetWaypointVisible(wp, false);
        }
    }

    public void RemoveWaypoint(string id)
    {
        if (!waypoints.TryGetValue(id, out var wp)) return;
        if (wp.uiLabel != null)    Destroy(wp.uiLabel.gameObject);
        if (wp.uiInstance != null) Destroy(wp.uiInstance.gameObject);
        waypoints.Remove(id);
        if (activeWaypointId == id) activeWaypointId = null;
    }

    // Shows only this (non-persistent) waypoint as the active objective. Persistent
    // waypoints (NPCs etc.) are unaffected and stay visible.
    public void SetActive(string id)
    {
        if (!waypoints.ContainsKey(id)) return;

        if (!string.IsNullOrEmpty(activeWaypointId) &&
            waypoints.TryGetValue(activeWaypointId, out var prev) &&
            !prev.persistent)
        {
            SetWaypointVisible(prev, false);
        }

        activeWaypointId = id;
        SetWaypointVisible(waypoints[id], true);
    }

    public void ClearActive()
    {
        if (string.IsNullOrEmpty(activeWaypointId)) return;
        if (waypoints.TryGetValue(activeWaypointId, out var wp) && !wp.persistent)
            SetWaypointVisible(wp, false);
        activeWaypointId = null;
    }

    // ---------- Helpers ----------

    private void SetWaypointVisible(Waypoint wp, bool visible)
    {
        if (wp.uiInstance != null) wp.uiInstance.gameObject.SetActive(visible);
        if (wp.uiLabel != null)    wp.uiLabel.gameObject.SetActive(visible);
    }

    private TextMeshProUGUI CreateLabel(Waypoint wp)
    {
        var go = new GameObject(wp.id + "_label", typeof(RectTransform));
        go.layer = waypointContainer.gameObject.layer; // UI
        var rt = go.GetComponent<RectTransform>();
        rt.SetParent(waypointContainer, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot     = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(140f, 22f);

        var tmp = go.AddComponent<TextMeshProUGUI>();
        tmp.text                = wp.label;
        tmp.fontSize            = labelFontSize;
        tmp.alignment           = TextAlignmentOptions.Center;
        tmp.color               = wp.color;
        tmp.raycastTarget       = false;
        tmp.enableWordWrapping   = false;
        tmp.overflowMode        = TextOverflowModes.Overflow;

        // Dark outline so the name stays legible over the gradient minimap.
        var mat = tmp.fontMaterial; // instances the material
        mat.EnableKeyword(ShaderUtilities.Keyword_Outline);
        mat.SetColor(ShaderUtilities.ID_OutlineColor, new Color(0f, 0f, 0f, 0.9f));
        mat.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.2f);

        return tmp;
    }

    // ---------- Update loop ----------

    void LateUpdate()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.mKey.wasPressedThisFrame)
            SetFullMapOpen(!fullMapOpen);

        if (player == null || minimapCamera == null) return;

        foreach (var kv in waypoints)
        {
            var wp = kv.Value;
            if (wp.uiInstance == null || !wp.uiInstance.gameObject.activeSelf) continue;
            if (wp.target == null) continue;
            UpdateWaypointPosition(wp);
        }
    }

    private void OnGUI()
    {
        if (!fullMapOpen || !drawFullMapOverlay || minimapCamera == null || minimapCamera.targetTexture == null)
            return;

        GUI.depth = -200;
        GUI.color = new Color(0f, 0f, 0f, 0.90f);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);

        float marginX = Screen.width * 0.08f;
        float marginY = Screen.height * 0.075f;
        Rect bounds = new Rect(marginX, marginY, Screen.width - marginX * 2f, Screen.height - marginY * 2f);
        Rect mapRect = FittedTextureRect(bounds, minimapCamera.targetTexture);
        Rect frameRect = new Rect(mapRect.xMin - 22f, mapRect.yMin - 42f, mapRect.width + 44f, mapRect.height + 76f);

        DrawSolid(frameRect, new Color(0.055f, 0.06f, 0.055f, 0.98f));
        DrawOutline(frameRect, new Color(0.58f, 0.62f, 0.58f, 0.58f), 2f);
        DrawOutline(new Rect(frameRect.xMin + 5f, frameRect.yMin + 5f, frameRect.width - 10f, frameRect.height - 10f), new Color(0.95f, 0.92f, 0.82f, 0.10f), 1f);
        DrawSolid(new Rect(frameRect.xMin, frameRect.yMin, frameRect.width, 34f), new Color(0.075f, 0.085f, 0.075f, 0.96f));
        DrawCornerFrame(frameRect, new Color(0.72f, 0.72f, 0.64f, 0.78f), 18f, 2f);

        GUI.color = Color.white;
        DrawSolid(new Rect(mapRect.xMin - 5f, mapRect.yMin - 5f, mapRect.width + 10f, mapRect.height + 10f), new Color(0.018f, 0.02f, 0.018f, 1f));
        GUI.color = Color.white;
        GUI.DrawTexture(mapRect, minimapCamera.targetTexture, ScaleMode.StretchToFill, false);
        DrawMapGrid(mapRect);
        DrawMapMarkers(mapRect);

        GUI.color = new Color(0.88f, 0.88f, 0.80f, 1f);
        GUI.Label(new Rect(frameRect.xMin + 14f, frameRect.yMin + 8f, 360f, 22f), "ISLAND MAP");
        GUI.color = new Color(0.72f, 0.74f, 0.68f, 0.95f);
        GUI.Label(new Rect(frameRect.xMax - 176f, frameRect.yMin + 8f, 160f, 22f), "M  CLOSE");
        DrawMapLegend(frameRect);
    }

    private void UpdateWaypointPosition(Waypoint wp)
    {
        Vector3 worldOffset = wp.target.position - player.position;
        worldOffset.y = 0f;

        if (useCameraRotation)
        {
            float yaw = minimapCamera.transform.eulerAngles.y * Mathf.Deg2Rad;
            float cs = Mathf.Cos(yaw);
            float sn = Mathf.Sin(yaw);
            float x = worldOffset.x * cs - worldOffset.z * sn;
            float z = worldOffset.x * sn + worldOffset.z * cs;
            worldOffset = new Vector3(x, 0f, z);
        }

        float orthoSize = minimapCamera.orthographicSize;
        float aspect = minimapCamera.aspect;

        float normX = worldOffset.x / (orthoSize * aspect);
        float normY = worldOffset.z / orthoSize;

        float halfWidth = minimapRect.rect.width * 0.5f;
        float halfHeight = minimapRect.rect.height * 0.5f;

        Vector2 uiOffset = new Vector2(normX * halfWidth, normY * halfHeight);

        float radius = Mathf.Min(halfWidth, halfHeight) * edgePadding;
        if (uiOffset.magnitude > radius)
            uiOffset = uiOffset.normalized * radius;

        wp.uiInstance.anchoredPosition = uiOffset;
        if (wp.uiLabel != null)
            wp.uiLabel.rectTransform.anchoredPosition = uiOffset + new Vector2(0f, labelYOffset);
    }

    private void SetFullMapOpen(bool open)
    {
        if (minimapCamera == null)
            return;

        fullMapOpen = open;

        if (open)
        {
            HideRuntimeMapUi();
            SaveMapCameraState();
            savedOrthographicSize = minimapCamera.orthographicSize;
            savedMapTexture = minimapCamera.targetTexture;
            if (fullMapTexture == null)
            {
                int size = Mathf.Clamp(fullMapTextureSize, 768, 4096);
                RenderTextureFormat format = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGB565)
                    ? RenderTextureFormat.RGB565
                    : RenderTextureFormat.Default;
                fullMapTexture = new RenderTexture(size, size, 24, format)
                {
                    name = "Runtime Full Map Render Texture",
                    antiAliasing = 1,
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp
                };
                fullMapTexture.Create();
            }

            minimapCamera.targetTexture = fullMapTexture;
            minimapCamera.orthographicSize = fullMapOrthographicSize;
            minimapCamera.clearFlags = CameraClearFlags.SolidColor;
            minimapCamera.backgroundColor = new Color(0.10f, 0.12f, 0.09f, 1f);
            minimapCamera.allowHDR = false;
            minimapCamera.allowMSAA = false;
            minimapCamera.forceIntoRenderTexture = true;
        }
        else
        {
            RestoreRuntimeMapUi();

            if (minimapCamera != null && savedOrthographicSize > 0f)
                minimapCamera.orthographicSize = savedOrthographicSize;
            if (minimapCamera != null && savedMapTexture != null)
                minimapCamera.targetTexture = savedMapTexture;
            RestoreMapCameraState();
            ReleaseFullMapTexture();
        }
    }

    private void SaveLayoutIfNeeded()
    {
        if (savedLayout || minimapRect == null)
            return;

        savedLayout = true;
        savedAnchorMin = minimapRect.anchorMin;
        savedAnchorMax = minimapRect.anchorMax;
        savedPivot = minimapRect.pivot;
        savedAnchoredPosition = minimapRect.anchoredPosition;
        savedSizeDelta = minimapRect.sizeDelta;
        savedOrthographicSize = minimapCamera != null ? minimapCamera.orthographicSize : 0f;

        if (waypointContainer != null)
        {
            savedContainerAnchorMin = waypointContainer.anchorMin;
            savedContainerAnchorMax = waypointContainer.anchorMax;
            savedContainerPivot = waypointContainer.pivot;
            savedContainerAnchoredPosition = waypointContainer.anchoredPosition;
            savedContainerSizeDelta = waypointContainer.sizeDelta;
        }
    }

    private void HideRuntimeMapUi()
    {
        minimapImage ??= minimapRect != null ? minimapRect.GetComponent<RawImage>() : null;
        if (minimapImage != null)
        {
            savedMinimapImageEnabled = minimapImage.enabled;
            minimapImage.enabled = false;
        }

        if (waypointContainer != null)
        {
            savedWaypointContainerActive = waypointContainer.gameObject.activeSelf;
            waypointContainer.gameObject.SetActive(false);
        }
    }

    private void RestoreRuntimeMapUi()
    {
        if (minimapImage != null)
            minimapImage.enabled = savedMinimapImageEnabled;

        if (waypointContainer != null)
            waypointContainer.gameObject.SetActive(savedWaypointContainerActive);
    }

    private void SaveMapCameraState()
    {
        if (minimapCamera == null || savedCameraState)
            return;

        savedCameraState = true;
        savedCameraClearFlags = minimapCamera.clearFlags;
        savedCameraBackgroundColor = minimapCamera.backgroundColor;
        savedCameraAllowHDR = minimapCamera.allowHDR;
        savedCameraAllowMSAA = minimapCamera.allowMSAA;
        savedCameraForceIntoRenderTexture = minimapCamera.forceIntoRenderTexture;
    }

    private void RestoreMapCameraState()
    {
        if (minimapCamera == null || !savedCameraState)
            return;

        minimapCamera.clearFlags = savedCameraClearFlags;
        minimapCamera.backgroundColor = savedCameraBackgroundColor;
        minimapCamera.allowHDR = savedCameraAllowHDR;
        minimapCamera.allowMSAA = savedCameraAllowMSAA;
        minimapCamera.forceIntoRenderTexture = savedCameraForceIntoRenderTexture;
        savedCameraState = false;
    }

    private void ReleaseFullMapTexture()
    {
        if (fullMapTexture == null)
            return;

        fullMapTexture.Release();
        Destroy(fullMapTexture);
        fullMapTexture = null;
    }

    private static Rect FittedTextureRect(Rect bounds, Texture texture)
    {
        if (texture == null || texture.width <= 0 || texture.height <= 0)
            return bounds;

        float textureAspect = (float)texture.width / texture.height;
        float boundsAspect = bounds.width / bounds.height;
        if (boundsAspect > textureAspect)
        {
            float width = bounds.height * textureAspect;
            return new Rect(bounds.center.x - width * 0.5f, bounds.yMin, width, bounds.height);
        }

        float height = bounds.width / textureAspect;
        return new Rect(bounds.xMin, bounds.center.y - height * 0.5f, bounds.width, height);
    }

    private void DrawMapMarkers(Rect mapRect)
    {
        if (minimapCamera == null)
            return;

        if (player != null)
            DrawWorldMarker(mapRect, player.position, new Color(0.25f, 0.65f, 1f, 1f), "P", 13f);

        AnimalEcosystemDemoAgent[] agents = FindObjectsByType<AnimalEcosystemDemoAgent>(FindObjectsSortMode.None);
        for (int i = 0; i < agents.Length; i++)
        {
            AnimalEcosystemDemoAgent agent = agents[i];
            if (agent == null)
                continue;

            Color color = agent.Role switch
            {
                AnimalEcosystemRole.Predator => new Color(0.86f, 0.22f, 0.14f, 1f),
                AnimalEcosystemRole.Companion => new Color(0.28f, 0.52f, 0.78f, 1f),
                AnimalEcosystemRole.Skittish => new Color(0.92f, 0.72f, 0.24f, 1f),
                AnimalEcosystemRole.Grazer => new Color(0.34f, 0.70f, 0.34f, 1f),
                _ => Color.white
            };
            string label = agent.Role switch
            {
                AnimalEcosystemRole.Predator => "T",
                AnimalEcosystemRole.Companion => "D",
                AnimalEcosystemRole.Skittish => "C",
                AnimalEcosystemRole.Grazer => "G",
                _ => "A"
            };
            DrawWorldMarker(mapRect, agent.transform.position, color, label, agent.Role == AnimalEcosystemRole.Predator ? 11f : 8f);
        }
    }

    private void DrawWorldMarker(Rect mapRect, Vector3 worldPosition, Color color, string label, float size)
    {
        Vector3 viewport = minimapCamera.WorldToViewportPoint(worldPosition);
        if (viewport.z < 0f || viewport.x < 0f || viewport.x > 1f || viewport.y < 0f || viewport.y > 1f)
            return;

        float x = mapRect.xMin + viewport.x * mapRect.width;
        float y = mapRect.yMax - viewport.y * mapRect.height;
        Rect dot = new Rect(x - size * 0.5f, y - size * 0.5f, size, size);
        DrawSolid(new Rect(dot.x - 3f, dot.y - 3f, dot.width + 6f, dot.height + 6f), new Color(0f, 0f, 0f, 0.82f));
        GUI.color = color;
        GUI.DrawTexture(dot, Texture2D.whiteTexture);
        DrawOutline(new Rect(dot.x - 1f, dot.y - 1f, dot.width + 2f, dot.height + 2f), new Color(1f, 1f, 1f, 0.7f), 1f);
        GUI.color = Color.black;
        GUI.Label(new Rect(dot.x - 3f, dot.y - 5f, 28f, 20f), label);
    }

    private static void DrawMapGrid(Rect mapRect)
    {
        Color grid = new Color(0.92f, 0.90f, 0.78f, 0.10f);
        for (int i = 1; i < 6; i++)
        {
            float x = Mathf.Lerp(mapRect.xMin, mapRect.xMax, i / 6f);
            DrawSolid(new Rect(x, mapRect.yMin, 1f, mapRect.height), grid);
            float y = Mathf.Lerp(mapRect.yMin, mapRect.yMax, i / 6f);
            DrawSolid(new Rect(mapRect.xMin, y, mapRect.width, 1f), grid);
        }

        DrawOutline(mapRect, new Color(0.03f, 0.035f, 0.03f, 0.95f), 4f);
        DrawOutline(mapRect, new Color(0.74f, 0.72f, 0.58f, 0.62f), 1f);
    }

    private void DrawMapLegend(Rect frameRect)
    {
        Rect legend = new Rect(frameRect.xMax - 224f, frameRect.yMax - 116f, 204f, 96f);
        DrawSolid(legend, new Color(0.045f, 0.05f, 0.045f, 0.86f));
        DrawOutline(legend, new Color(0.74f, 0.72f, 0.58f, 0.28f), 1f);
        GUI.color = new Color(0.86f, 0.84f, 0.74f, 0.95f);
        GUI.Label(new Rect(legend.x + 10f, legend.y + 7f, 180f, 18f), "LIVE AGENTS");
        DrawLegendItem(legend.x + 12f, legend.y + 31f, new Color(0.28f, 0.52f, 0.78f, 1f), "P", "player");
        DrawLegendItem(legend.x + 108f, legend.y + 31f, new Color(0.86f, 0.22f, 0.14f, 1f), "T", "predator");
        DrawLegendItem(legend.x + 12f, legend.y + 58f, new Color(0.34f, 0.70f, 0.34f, 1f), "G", "grazer");
        DrawLegendItem(legend.x + 108f, legend.y + 58f, new Color(0.92f, 0.72f, 0.24f, 1f), "C", "skittish");
    }

    private static void DrawLegendItem(float x, float y, Color color, string key, string text)
    {
        Rect swatch = new Rect(x, y + 3f, 12f, 12f);
        DrawSolid(new Rect(swatch.x - 2f, swatch.y - 2f, swatch.width + 4f, swatch.height + 4f), Color.black);
        DrawSolid(swatch, color);
        GUI.color = Color.black;
        GUI.Label(new Rect(swatch.x - 2f, swatch.y - 5f, 22f, 20f), key);
        GUI.color = new Color(0.82f, 0.83f, 0.76f, 0.92f);
        GUI.Label(new Rect(x + 19f, y, 72f, 20f), text);
    }

    private static void DrawCornerFrame(Rect rect, Color color, float length, float thickness)
    {
        DrawSolid(new Rect(rect.xMin, rect.yMin, length, thickness), color);
        DrawSolid(new Rect(rect.xMin, rect.yMin, thickness, length), color);
        DrawSolid(new Rect(rect.xMax - length, rect.yMin, length, thickness), color);
        DrawSolid(new Rect(rect.xMax - thickness, rect.yMin, thickness, length), color);
        DrawSolid(new Rect(rect.xMin, rect.yMax - thickness, length, thickness), color);
        DrawSolid(new Rect(rect.xMin, rect.yMax - length, thickness, length), color);
        DrawSolid(new Rect(rect.xMax - length, rect.yMax - thickness, length, thickness), color);
        DrawSolid(new Rect(rect.xMax - thickness, rect.yMax - length, thickness, length), color);
    }

    private static void DrawOutline(Rect rect, Color color, float thickness)
    {
        DrawSolid(new Rect(rect.xMin, rect.yMin, rect.width, thickness), color);
        DrawSolid(new Rect(rect.xMin, rect.yMax - thickness, rect.width, thickness), color);
        DrawSolid(new Rect(rect.xMin, rect.yMin, thickness, rect.height), color);
        DrawSolid(new Rect(rect.xMax - thickness, rect.yMin, thickness, rect.height), color);
    }

    private static void DrawSolid(Rect rect, Color color)
    {
        GUI.color = color;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
    }
}
