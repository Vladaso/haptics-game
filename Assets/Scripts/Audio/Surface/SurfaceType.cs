using UnityEngine;

[CreateAssetMenu(fileName = "SurfaceType", menuName = "Audio/Surface Type")]
public class SurfaceType : ScriptableObject
{
    [Tooltip("Mark this surface as water — enables water haptics when the player stands on it.")]
    public bool isWater = false;

    public AudioClip[] walkClips;
    public AudioClip[] runClips;
    public AudioClip landClip;

    [Range(0f, 1f)] public float walkVolume = 0.5f;
    [Range(0f, 1f)] public float runVolume = 0.8f;
    [Range(0f, 1f)] public float landVolume = 0.7f;
}