using UnityEngine;

public class AudioZone : MonoBehaviour
{
    public AudioClip dayClip;
    [Tooltip("Optional. If empty, the day clip plays continuously regardless of time.")]
    public AudioClip nightClip;
    [Range(0f, 1f)] public float volume = 0.5f;

    [Tooltip("How wide the dawn/dusk crossfade is.")]
    [Range(0f, 0.5f)] public float twilightWindow = 0.08f;

    [Tooltip("Shifts when night audio takes over. Positive = night starts sooner (while sun is still up).")]
    [Range(-0.5f, 1.0f)] public float nightBias = 0.90f;

    public bool HasNightClip => nightClip != null;

    /// <summary>0 = full night, 1 = full day. Always 1 if no night clip is set.</summary>
    public float GetDayWeight(float timeOfDay)
    {
        if (!HasNightClip) return 1f;

        float sunHeight = Mathf.Sin(timeOfDay * Mathf.PI * 2f - Mathf.PI * 0.5f);
        float w = Mathf.Max(twilightWindow, 0.001f);
        // nightBias raises the threshold the sun must clear to count as "day"
        return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-w + nightBias, w + nightBias, sunHeight));
    }
}