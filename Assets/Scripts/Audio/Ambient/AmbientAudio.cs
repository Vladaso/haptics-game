using System.Collections.Generic;
using FishNet.Object;
using UnityEngine;

public class AmbientAudio : NetworkBehaviour
{
    private WorldClock worldClock;

    [SerializeField] private float fadeSpeed = 0.5f; // zone enter/exit fade

    private class ZonePlayback
    {
        public AudioSource day;
        public AudioSource night;
        public float zoneEnvelope; // 0..1, fades when entering/leaving the zone
    }

    private readonly Dictionary<AudioZone, ZonePlayback> playback = new();
    private readonly HashSet<AudioZone> insideZones = new();

    public override void OnStartClient()
    {
        base.OnStartClient();
        if (!IsOwner) { enabled = false; return; }

        worldClock = WorldClock.Instance;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.TryGetComponent(out AudioZone zone))
        {
            insideZones.Add(zone);
            EnsureSources(zone);
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.TryGetComponent(out AudioZone zone))
            insideZones.Remove(zone);
    }

    private void EnsureSources(AudioZone zone)
    {
        if (playback.ContainsKey(zone)) return;

        var pb = new ZonePlayback
        {
            day = CreateSource(zone.dayClip),
            night = zone.HasNightClip ? CreateSource(zone.nightClip) : null,
            zoneEnvelope = 0f
        };
        playback[zone] = pb;
    }

    private AudioSource CreateSource(AudioClip clip)
    {
        var src = gameObject.AddComponent<AudioSource>();
        src.clip = clip;
        src.loop = true;
        src.playOnAwake = false;
        src.spatialBlend = 0f;
        src.volume = 0f;
        if (clip != null) src.Play();
        return src;
    }

    private void Update()
    {
        if (worldClock == null)
        {
            worldClock = WorldClock.Instance;
            if (worldClock == null) return;
        }

        float t = worldClock.TimeOfDay;

        foreach (var pair in playback)
        {
            AudioZone zone = pair.Key;
            ZonePlayback pb = pair.Value;

            // Zone enter/exit envelope (your existing fade behavior)
            float envTarget = insideZones.Contains(zone) ? 1f : 0f;
            pb.zoneEnvelope = Mathf.MoveTowards(pb.zoneEnvelope, envTarget, fadeSpeed * Time.deltaTime);

            // Day/night crossfade — equal-power for smoother transition
            float dayW = zone.GetDayWeight(t);
            float dayGain = Mathf.Sin(dayW * Mathf.PI * 0.5f);
            float nightGain = Mathf.Cos(dayW * Mathf.PI * 0.5f);

            float master = zone.volume * pb.zoneEnvelope;
            if (pb.day != null) pb.day.volume = master * dayGain;
            if (pb.night != null) pb.night.volume = master * nightGain;
        }
    }
}