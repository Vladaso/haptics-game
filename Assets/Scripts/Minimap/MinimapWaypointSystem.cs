using System.Collections.Generic;
using TMPro;
using UnityEngine;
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

    [Header("Labels")]
    [Tooltip("Font size of waypoint name labels.")]
    public float labelFontSize = 11f;
    [Tooltip("Vertical offset (px) of the label relative to its icon.")]
    public float labelYOffset = 14f;

    public static MinimapWaypointSystem Instance { get; private set; }

    private readonly Dictionary<string, Waypoint> waypoints = new Dictionary<string, Waypoint>();
    private string activeWaypointId;

    void Awake()
    {
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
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
        if (player == null || minimapCamera == null) return;

        foreach (var kv in waypoints)
        {
            var wp = kv.Value;
            if (wp.uiInstance == null || !wp.uiInstance.gameObject.activeSelf) continue;
            if (wp.target == null) continue;
            UpdateWaypointPosition(wp);
        }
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
}
