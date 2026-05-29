using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Lightweight publish/subscribe bus for discrete agent events.
///
/// Currently carries alarm events: when any prey agent enters a flee
/// behaviour it publishes an alarm, allowing nearby prey to elevate to
/// a watching state on their next perception tick without directly
/// observing the threat.
///
/// Future: BraindanceRecorder subscribes to all events for replay.
/// </summary>
public static class AgentTelemetryBus
{
    public struct AlarmEvent
    {
        public Vector3 Position;
        public float   Time;       // Time.time when alarm was published
        public int     OriginId;   // GetInstanceID of the publishing agent
    }

    private static readonly List<AlarmEvent> Alarms    = new();
    private static readonly List<AlarmEvent> _toRemove = new();
    private const float AlarmLifetime = 3f;

    public static void PublishAlarm(Vector3 position, int originId)
    {
        Alarms.Add(new AlarmEvent
        {
            Position = position,
            Time     = UnityEngine.Time.time,
            OriginId = originId
        });
    }

    /// Returns the most recent alarm within <paramref name="radius"/> metres of
    /// <paramref name="queryPosition"/>, if it is younger than AlarmLifetime.
    public static bool TryGetRecentAlarm(Vector3 queryPosition, float radius,
                                         out AlarmEvent result)
    {
        float now       = UnityEngine.Time.time;
        float bestAge   = float.PositiveInfinity;
        result          = default;
        bool  found     = false;

        _toRemove.Clear();
        for (int i = 0; i < Alarms.Count; i++)
        {
            AlarmEvent a   = Alarms[i];
            float      age = now - a.Time;
            if (age > AlarmLifetime) { _toRemove.Add(a); continue; }
            if (Vector3.Distance(queryPosition, a.Position) <= radius && age < bestAge)
            {
                bestAge = age;
                result  = a;
                found   = true;
            }
        }
        foreach (var a in _toRemove) Alarms.Remove(a);
        return found;
    }

    public static void Clear() => Alarms.Clear();
}
