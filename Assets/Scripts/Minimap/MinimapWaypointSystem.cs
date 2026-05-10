using System.Collections.Generic;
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

        waypoints[wp.id] = wp;

        if (string.IsNullOrEmpty(activeWaypointId)) SetActive(wp.id);
        else go.SetActive(false);
    }

    public void RemoveWaypoint(string id)
    {
        if (!waypoints.TryGetValue(id, out var wp)) return;
        if (wp.uiInstance != null) Destroy(wp.uiInstance.gameObject);
        waypoints.Remove(id);
        if (activeWaypointId == id) activeWaypointId = null;
    }

    public void SetActive(string id)
    {
        if (!waypoints.ContainsKey(id)) return;

        if (!string.IsNullOrEmpty(activeWaypointId) &&
            waypoints.TryGetValue(activeWaypointId, out var prev) &&
            prev.uiInstance != null)
        {
            prev.uiInstance.gameObject.SetActive(false);
        }

        activeWaypointId = id;
        waypoints[id].uiInstance.gameObject.SetActive(true);
    }

    public void ClearActive()
    {
        if (string.IsNullOrEmpty(activeWaypointId)) return;
        if (waypoints.TryGetValue(activeWaypointId, out var wp) && wp.uiInstance != null)
            wp.uiInstance.gameObject.SetActive(false);
        activeWaypointId = null;
    }

    // ---------- Update loop ----------

    void LateUpdate()
    {
        if (player == null) return;
        if (minimapCamera == null) return;
        if (string.IsNullOrEmpty(activeWaypointId)) return;
        if (!waypoints.TryGetValue(activeWaypointId, out var wp)) return;
        if (wp.target == null) return;

        UpdateWaypointPosition(wp);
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
    }
}