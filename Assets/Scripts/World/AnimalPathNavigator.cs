using UnityEngine;
using UnityEngine.AI;

public sealed class AnimalPathNavigator : MonoBehaviour
{
    private const float DestinationTolerance = 0.85f;
    private const float RepathInterval = 0.22f;

    private NavMeshAgent agent;
    private NavMeshPath path;
    private Vector3 lastRequestedDestination;
    private float nextRepathTime;
    private bool lastRun;

    public bool CanUseNavigation { get; private set; }
    public bool HasActivePath => CanUseNavigation && agent != null && agent.enabled && agent.hasPath && !agent.isStopped;
    public Vector3 Velocity => agent != null && agent.enabled ? agent.velocity : Vector3.zero;

    private void Awake()
    {
        path = new NavMeshPath();
        RefreshNavigationState();
    }

    private void OnEnable()
    {
        RefreshNavigationState();
    }

    public void RefreshNavigationState()
    {
        CanUseNavigation = TrySamplePosition(transform.position, 3.5f, out Vector3 sampled);
        if (!CanUseNavigation)
            return;

        agent = GetComponent<NavMeshAgent>();
        if (agent == null)
            agent = gameObject.AddComponent<NavMeshAgent>();

        agent.enabled = true;
        agent.updatePosition = true;
        agent.updateRotation = true;
        agent.updateUpAxis = true;
        agent.autoBraking = true;
        agent.acceleration = 9f;
        agent.angularSpeed = 420f;
        agent.obstacleAvoidanceType = ObstacleAvoidanceType.HighQualityObstacleAvoidance;
        agent.radius = Mathf.Clamp(EstimateRadius(), 0.18f, 0.62f);
        agent.height = Mathf.Clamp(EstimateHeight(), 0.55f, 2.2f);
        agent.stoppingDistance = DestinationTolerance;

        if (Vector3.Distance(transform.position, sampled) > 0.05f)
            agent.Warp(sampled);
    }

    public bool TryWarpToNearest(Vector3 desired, float radius, out Vector3 projected)
    {
        if (!TrySamplePosition(desired, radius, out projected))
            return false;

        RefreshNavigationState();
        if (agent != null && agent.enabled)
            agent.Warp(projected);
        else
            transform.position = projected;

        return true;
    }

    public bool TrySetDestination(Vector3 desired, bool run, float walkSpeed, float runSpeed)
    {
        if (!CanUseNavigation || agent == null || !agent.enabled)
        {
            RefreshNavigationState();
            if (!CanUseNavigation || agent == null || !agent.enabled)
                return false;
        }

        if (!TrySamplePosition(desired, 5f, out Vector3 projected))
            return false;

        bool destinationChanged = Vector3.Distance(projected, lastRequestedDestination) > 0.65f;
        bool speedChanged = run != lastRun;
        if (!destinationChanged && !speedChanged && Time.time < nextRepathTime)
            return true;

        if (!NavMesh.CalculatePath(transform.position, projected, NavMesh.AllAreas, path))
            return false;

        if (path.status != NavMeshPathStatus.PathComplete)
            return false;

        agent.speed = Mathf.Max(0.1f, run ? runSpeed : walkSpeed);
        agent.isStopped = false;
        agent.SetPath(path);
        lastRequestedDestination = projected;
        lastRun = run;
        nextRepathTime = Time.time + RepathInterval;
        return true;
    }

    public void Stop()
    {
        if (agent == null || !agent.enabled)
            return;

        agent.isStopped = true;
        agent.ResetPath();
    }

    public void UpdateAnimator(Animator animator, bool run)
    {
        if (animator == null)
            return;

        float motion = agent != null && agent.enabled ? Mathf.InverseLerp(0.03f, Mathf.Max(agent.speed, 0.1f), agent.velocity.magnitude) : 0f;
        animator.SetFloat("Vert", motion);
        animator.SetFloat("State", run && motion > 0.05f ? 1f : 0f);
    }

    public static bool TrySamplePosition(Vector3 desired, float radius, out Vector3 projected)
    {
        if (NavMesh.SamplePosition(desired, out NavMeshHit hit, Mathf.Max(0.4f, radius), NavMesh.AllAreas))
        {
            projected = hit.position;
            return true;
        }

        projected = desired;
        return false;
    }

    private float EstimateRadius()
    {
        Collider collider = GetComponentInChildren<Collider>();
        if (collider == null)
            return 0.32f;

        Vector3 extents = collider.bounds.extents;
        return Mathf.Min(extents.x, extents.z) * 0.75f;
    }

    private float EstimateHeight()
    {
        Collider collider = GetComponentInChildren<Collider>();
        return collider != null ? collider.bounds.size.y : 1.2f;
    }
}
