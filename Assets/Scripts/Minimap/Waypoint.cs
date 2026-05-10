using UnityEngine;
using UnityEngine.UI;

[System.Serializable]
public class Waypoint
{
    public string id;
    public Transform target;
    public Texture icon;
    public Color color = Color.white;

    [System.NonSerialized] public RectTransform uiInstance;
    [System.NonSerialized] public RawImage uiImage;

    public Waypoint(string id, Transform target, Texture icon = null, Color? color = null)
    {
        this.id = id;
        this.target = target;
        this.icon = icon;
        this.color = color ?? Color.white;
    }
}
