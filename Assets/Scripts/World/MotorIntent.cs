using UnityEngine;

/// <summary>
/// Output of IAnimalBrain.ComputeMotor. Tells the actuator where to move
/// and where to look. Computed once per decision tick; applied every frame.
/// </summary>
public readonly struct MotorIntent
{
    public readonly Vector3 TargetPosition;
    public readonly Vector3 LookAt;
    public readonly bool Sprint;
    /// When true the agent holds its position and only rotates toward LookAt.
    public readonly bool Stop;

    private MotorIntent(Vector3 target, Vector3 lookAt, bool sprint, bool stop)
    {
        TargetPosition = target;
        LookAt         = lookAt;
        Sprint         = sprint;
        Stop           = stop;
    }

    /// Stand still and face a point.
    public static MotorIntent Hold(Vector3 lookAt, Vector3 selfPos) =>
        new MotorIntent(selfPos, lookAt, false, true);

    /// Walk or run toward a world position.
    public static MotorIntent MoveTo(Vector3 target, bool sprint = false) =>
        new MotorIntent(target, target, sprint, false);

    /// Run away from a threat. Adds lateral randomness for natural-looking paths.
    public static MotorIntent Bolt(Vector3 selfPos, Vector3 awayFrom, float distance = 12f)
    {
        Vector3 dir = selfPos - awayFrom;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.01f) dir = Vector3.forward;
        dir.Normalize();
        Vector3 lateral = Vector3.Cross(Vector3.up, dir) * Random.Range(-0.45f, 0.45f);
        Vector3 fleeDir = (dir + lateral).normalized;
        return new MotorIntent(selfPos + fleeDir * distance, selfPos + fleeDir * 4f, true, false);
    }
}
