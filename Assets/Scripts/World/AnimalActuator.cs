using UnityEngine;

/// <summary>
/// Applies a MotorIntent to the agent's transform and animator every frame.
/// Plain C# class — no MonoBehaviour. Created and owned by AnimalAgent.
/// </summary>
public sealed class AnimalActuator
{
    private static readonly int VertParam  = Animator.StringToHash("Vert");
    private static readonly int StateParam = Animator.StringToHash("State");

    private readonly Transform transform;
    private readonly Animator  animator;

    private const float WalkSpeed       = 1.9f;
    private const float RunSpeed        = 5.2f;
    private const float RotationSpeed   = 300f;  // degrees/sec
    private const float ArriveDistance  = 0.9f;
    private const float GroundSnapUp    = 8f;
    private const float GroundRayLength = 25f;

    public AnimalActuator(Transform transform, Animator animator)
    {
        this.transform = transform;
        this.animator  = animator;
    }

    /// Returns (vert, runState) written to the animator, so the agent can
    /// push those values into SyncVars without reading back from the animator.
    public (float vert, float runState) Apply(in MotorIntent intent, float dt)
    {
        if (intent.Stop || IsArrived(intent.TargetPosition))
        {
            RotateToward(intent.LookAt, dt);
            SetAnimator(0f, false);
            return (0f, 0f);
        }

        Vector3 toTarget = intent.TargetPosition - transform.position;
        toTarget.y = 0f;
        if (toTarget.sqrMagnitude < 0.001f)
        {
            SetAnimator(0f, false);
            return (0f, 0f);
        }

        toTarget.Normalize();
        float speed  = intent.Sprint ? RunSpeed : WalkSpeed;
        Vector3 next = transform.position + toTarget * speed * dt;
        transform.position = Grounded(next);

        RotateToward(transform.position + toTarget * 4f, dt);
        SetAnimator(1f, intent.Sprint);
        return (1f, intent.Sprint ? 1f : 0f);
    }

    private bool IsArrived(Vector3 target)
    {
        Vector3 delta = target - transform.position;
        delta.y = 0f;
        return delta.sqrMagnitude < ArriveDistance * ArriveDistance;
    }

    private void RotateToward(Vector3 target, float dt)
    {
        Vector3 dir = target - transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.05f) return;
        Quaternion desired = Quaternion.LookRotation(dir);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, desired,
                                                       RotationSpeed * dt);
    }

    private void SetAnimator(float vert, bool sprint)
    {
        if (animator == null) return;
        animator.SetFloat(VertParam,  vert);
        animator.SetFloat(StateParam, sprint ? 1f : 0f);
    }

    // Maximum height the grounding snap is allowed to teleport an animal upward.
    // Prevents snapping to cliff tops when the agent steps into a cliff face.
    private const float MaxSnapUp = 1.8f;

    private static Vector3 Grounded(Vector3 pos)
    {
        // Cast from slightly above the current position downward.
        Vector3 start = pos + Vector3.up * GroundSnapUp;
        if (Physics.Raycast(start, Vector3.down, out RaycastHit hit,
                            GroundRayLength, ~0, QueryTriggerInteraction.Ignore))
        {
            // Only accept the hit if the terrain is at or below pos + MaxSnapUp.
            // This stops the agent teleporting onto cliff tops.
            if (hit.normal.y >= 0.5f && hit.point.y <= pos.y + MaxSnapUp)
                return hit.point + Vector3.up * 0.06f;
        }
        return pos;
    }
}
