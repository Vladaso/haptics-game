using UnityEngine;
using UnityEngine.UI;

[System.Serializable]
public class Waypoint
{
    public string id;
    public Transform target;
    public Texture icon;
    public Color color = Color.white;

    // Optional text drawn next to the icon (e.g. an NPC's name). Empty = no label.
    public string label;

    // If true, the waypoint is always shown — it is not gated by the single-objective
    // activeWaypointId system. Use for things that should persist on the map (NPCs, POIs).
    public bool persistent;

    [System.NonSerialized] public RectTransform uiInstance;
    [System.NonSerialized] public RawImage uiImage;
    [System.NonSerialized] public TMPro.TextMeshProUGUI uiLabel;

    public Waypoint(string id, Transform target, Texture icon = null, Color? color = null,
                    string label = null, bool persistent = false)
    {
        this.id = id;
        this.target = target;
        this.icon = icon;
        this.color = color ?? Color.white;
        this.label = label;
        this.persistent = persistent;
    }
}
