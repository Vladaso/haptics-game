using UnityEngine;

/// <summary>
/// A nearby entity the agent has sensed this tick.
/// </summary>
public readonly struct NearbyEntity
{
    public readonly Transform Transform;
    public readonly Vector3   WorldPosition;
    public readonly float     Distance;

    public NearbyEntity(Transform t, Vector3 selfPos)
    {
        Transform     = t;
        WorldPosition = t.position;
        Distance      = Vector3.Distance(selfPos, t.position);
    }
}

/// <summary>
/// Snapshot of world state built fresh each decision tick. Immutable value.
/// All brains receive this as their sensory input.
/// </summary>
public readonly struct AnimalPerception
{
    public readonly Vector3 SelfPosition;
    public readonly Vector3 SelfForward;
    public readonly float   Now;

    // Nearest player across all connected clients.
    public readonly bool         HasNearestPlayer;
    public readonly NearbyEntity NearestPlayer;

    // Nearest predator-role agent (prey brains only).
    public readonly bool         HasNearestPredator;
    public readonly NearbyEntity NearestPredator;

    // Nearest prey-role agent (tiger brain only).
    public readonly bool         HasNearestPrey;
    public readonly NearbyEntity NearestPrey;

    // Nearest agent of the same role (chicken cluster / deer herd).
    public readonly bool         HasNearestSameRole;
    public readonly NearbyEntity NearestSameRole;

    // Most recent nearby alarm event.
    public readonly bool    HasRecentAlarm;
    public readonly Vector3 AlarmPosition;
    public readonly float   AlarmAge; // seconds since alarm was published

    // Convenience: distance to nearest perceived threat (predator or player).
    public float NearestThreatDistance
    {
        get
        {
            float d = float.PositiveInfinity;
            if (HasNearestPredator) d = Mathf.Min(d, NearestPredator.Distance);
            if (HasNearestPlayer)   d = Mathf.Min(d, NearestPlayer.Distance);
            return d;
        }
    }

    public Vector3 NearestThreatPosition
    {
        get
        {
            bool hasPred   = HasNearestPredator;
            bool hasPlayer = HasNearestPlayer;
            if (hasPred && hasPlayer)
                return NearestPredator.Distance < NearestPlayer.Distance
                    ? NearestPredator.WorldPosition
                    : NearestPlayer.WorldPosition;
            if (hasPred)   return NearestPredator.WorldPosition;
            if (hasPlayer) return NearestPlayer.WorldPosition;
            return SelfPosition;
        }
    }

    // ── Static builder ──────────────────────────────────────────────────────

    private static PlayerMovement[] _playerCache;
    private static float            _playerCacheTime;
    private const  float            PlayerCacheInterval = 1f;

    public static AnimalPerception Build(AnimalAgent agent)
    {
        Vector3 pos     = agent.transform.position;
        Vector3 forward = agent.transform.forward;
        float   now     = Time.time;

        // ---- Players ----
        if (_playerCache == null || now > _playerCacheTime + PlayerCacheInterval)
        {
            _playerCache     = Object.FindObjectsByType<PlayerMovement>(FindObjectsSortMode.None);
            _playerCacheTime = now;
        }

        bool         hasPlayer  = false;
        NearbyEntity nearPlayer = default;
        float        bestDist   = float.PositiveInfinity;
        foreach (PlayerMovement pm in _playerCache)
        {
            if (pm == null) continue;
            float d = Vector3.Distance(pos, pm.transform.position);
            if (d < bestDist)
            {
                bestDist  = d;
                nearPlayer = new NearbyEntity(pm.transform, pos);
                hasPlayer  = true;
            }
        }

        // ---- Other agents ----
        bool         hasPredator  = false;
        NearbyEntity nearPredator = default;
        bool         hasPrey      = false;
        NearbyEntity nearPrey     = default;
        bool         hasSameRole  = false;
        NearbyEntity nearSameRole = default;

        float bestPredDist  = float.PositiveInfinity;
        float bestPreyDist  = float.PositiveInfinity;
        float bestSameDist  = float.PositiveInfinity;

        foreach (AnimalAgent other in AnimalAgent.All)
        {
            if (other == null || other == agent) continue;
            float d = Vector3.Distance(pos, other.transform.position);

            bool isPredator = other.Role == AnimalEcosystemRole.Predator;
            bool isSameRole = other.Role == agent.Role;

            if (isPredator && d < bestPredDist)
            {
                bestPredDist  = d;
                nearPredator  = new NearbyEntity(other.transform, pos);
                hasPredator   = true;
            }
            if (!isPredator && agent.Role == AnimalEcosystemRole.Predator && d < bestPreyDist)
            {
                bestPreyDist = d;
                nearPrey     = new NearbyEntity(other.transform, pos);
                hasPrey      = true;
            }
            if (isSameRole && d < bestSameDist)
            {
                bestSameDist = d;
                nearSameRole = new NearbyEntity(other.transform, pos);
                hasSameRole  = true;
            }
        }

        // ---- Alarm ----
        bool    hasAlarm   = false;
        Vector3 alarmPos   = default;
        float   alarmAge   = 0f;
        if (AgentTelemetryBus.TryGetRecentAlarm(pos, 20f, out var alarm))
        {
            hasAlarm = true;
            alarmPos = alarm.Position;
            alarmAge = now - alarm.Time;
        }

        return new AnimalPerception(
            pos, forward, now,
            hasPlayer,   nearPlayer,
            hasPredator, nearPredator,
            hasPrey,     nearPrey,
            hasSameRole, nearSameRole,
            hasAlarm, alarmPos, alarmAge);
    }

    // ── Constructor (used by Build only) ─────────────────────────────────────

    private AnimalPerception(
        Vector3 selfPos, Vector3 selfFwd, float now,
        bool hasPlayer, NearbyEntity player,
        bool hasPred,   NearbyEntity pred,
        bool hasPrey,   NearbyEntity prey,
        bool hasSame,   NearbyEntity same,
        bool hasAlarm,  Vector3 alarmPos, float alarmAge)
    {
        SelfPosition       = selfPos;
        SelfForward        = selfFwd;
        Now                = now;
        HasNearestPlayer   = hasPlayer;  NearestPlayer   = player;
        HasNearestPredator = hasPred;    NearestPredator = pred;
        HasNearestPrey     = hasPrey;    NearestPrey     = prey;
        HasNearestSameRole = hasSame;    NearestSameRole = same;
        HasRecentAlarm     = hasAlarm;   AlarmPosition   = alarmPos; AlarmAge = alarmAge;
    }
}
