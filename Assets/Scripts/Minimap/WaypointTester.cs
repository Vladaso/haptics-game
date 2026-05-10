using UnityEngine;

public class WaypointTester : MonoBehaviour
{
    [Header("Visuals")]
    public Texture waypointIcon;
    public Color waypointColor = Color.white;

    private Transform currentTarget;

    void Start()
    {
        StartCoroutine(SpawnWhenReady());
    }

    System.Collections.IEnumerator SpawnWhenReady()
    {
        while (MinimapWaypointSystem.Instance == null ||
               MinimapWaypointSystem.Instance.player == null)
        {
            yield return null;
        }
        SpawnWaypoint();
    }

    void SpawnWaypoint()
    {
        Vector3 worldPos = new Vector3(145.24f, 15.15f, 201.56f);

        GameObject targetGO = new GameObject("WaypointTarget");
        targetGO.transform.position = worldPos;
        currentTarget = targetGO.transform;

        var wp = new Waypoint("test_waypoint", currentTarget, waypointIcon, waypointColor);
        MinimapWaypointSystem.Instance.AddWaypoint(wp);

        Debug.Log($"Spawned waypoint at {worldPos}");
    }

    void OnDestroy()
    {
        if (MinimapWaypointSystem.Instance != null)
            MinimapWaypointSystem.Instance.RemoveWaypoint("test_waypoint");
        if (currentTarget != null) Destroy(currentTarget.gameObject);
    }
}