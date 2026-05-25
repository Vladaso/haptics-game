using UnityEngine;

public class PlayerFootsteps : MonoBehaviour
{
    public event System.Action<Vector3> Stepped;

    [Header("References")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private Animator animator;

    [Header("Surface Detection")]
    [SerializeField] private Transform feetOrigin;
    [SerializeField] private float groundCheckDistance = 1.5f;
    [SerializeField] private LayerMask groundMask = ~0;
    [SerializeField] private SurfaceType defaultSurface;

    [Header("Jump")]
    [SerializeField] private AudioClip jumpClip;
    [Range(0f, 1f)][SerializeField] private float jumpVolume = 0.7f;
    [SerializeField] private FootSurfaceTrigger footTrigger;

    private static readonly int MoveXHash = Animator.StringToHash("MoveX");
    private static readonly int MoveYHash = Animator.StringToHash("MoveY");
    private const float RunThreshold = 6f;

    private float nextWaterHapticTime;
    private bool lastInWater;

    private void Update()
    {
        SurfaceType surface = DetectSurface();
        bool inWater = surface != null && surface.isWater;

        if (inWater != lastInWater)
        {
            lastInWater = inWater;
            Debug.Log($"[PlayerFootsteps] water={inWater}  surface={surface?.name ?? "null"}  " +
                $"triggerCurrent={footTrigger?.CurrentTrigger?.name ?? "null"}");
        }

        if (!inWater || Time.time < nextWaterHapticTime)
            return;

        nextWaterHapticTime = Time.time + 0.25f;
        ResonanceHapticBridge.Emit(new ResonanceHapticEvent(
            ResonanceHapticSemantic.Water,
            ResonanceHapticPattern.Noise,
            0.55f,
            22f,
            0.22f,
            30));
    }

    // Called by Animation Event on walk/run clips
    public void OnFootstep()
    {
        SurfaceType surface = DetectSurface();
        if (surface == null) return;

        float moveX = animator.GetFloat(MoveXHash);
        float moveY = animator.GetFloat(MoveYHash);
        float speed = Mathf.Sqrt(moveX * moveX + moveY * moveY);

        bool isRunning = speed >= RunThreshold;

        AudioClip[] clips = isRunning ? surface.runClips : surface.walkClips;
        if (clips == null || clips.Length == 0)
            clips = surface.walkClips;
        if (clips == null || clips.Length == 0) return;

        AudioClip clip = clips[Random.Range(0, clips.Length)];
        float volume = isRunning ? surface.runVolume : surface.walkVolume;

        audioSource.pitch = Random.Range(0.95f, 1.05f);
        audioSource.PlayOneShot(clip, volume);

        Stepped?.Invoke(transform.position);

        if (surface.isWater)
        {
            ResonanceHapticBridge.Emit(new ResonanceHapticEvent(
                ResonanceHapticSemantic.Water,
                ResonanceHapticPattern.Pulse,
                isRunning ? 0.75f : 0.55f,
                isRunning ? 28f : 22f,
                0.18f,
                30));
        }
    }

    public void PlayJump()
    {
        if (jumpClip != null)
            audioSource.PlayOneShot(jumpClip, jumpVolume);
    }

    public void PlayLand()
    {
        SurfaceType surface = DetectSurface();
        if (surface != null && surface.landClip != null)
            audioSource.PlayOneShot(surface.landClip, surface.landVolume);
    }

    private SurfaceType DetectSurface()
    {
        // Trigger volumes (water, mud, etc.) take priority over the ground below
        if (footTrigger != null && footTrigger.CurrentTrigger != null)
            return footTrigger.CurrentTrigger;

        Vector3 origin = feetOrigin != null ? feetOrigin.position : transform.position;

        if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, groundCheckDistance, groundMask))
        {
            SurfaceTag tag = hit.collider.GetComponent<SurfaceTag>();
            if (tag != null && tag.surfaceType != null)
                return tag.surfaceType;
        }

        return defaultSurface;
    }
}