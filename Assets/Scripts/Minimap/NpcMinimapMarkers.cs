using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Registers every NPC (Npc.All) as a persistent, labeled minimap waypoint once the
// minimap system and the local player have bound. Pulls position straight from each
// NPC's transform via the waypoint's target, so markers follow if an NPC ever moves.
public class NpcMinimapMarkers : MonoBehaviour
{
    private const string IdPrefix = "npc_";
    private readonly HashSet<Npc> _registered = new HashSet<Npc>();

    private IEnumerator Start()
    {
        // Wait until the minimap exists and the player has bound (network spawn is async).
        while (MinimapWaypointSystem.Instance == null || MinimapWaypointSystem.Instance.player == null)
            yield return null;

        RegisterAll();
    }

    private void Update()
    {
        // Pick up NPCs that enabled after the initial pass (rare, but cheap to handle).
        if (MinimapWaypointSystem.Instance == null || MinimapWaypointSystem.Instance.player == null)
            return;
        if (_registered.Count != Npc.All.Count)
            RegisterAll();
    }

    /// Called by the Field Survey quest when it resolves — reveals the islanders.
    public void ForceRefresh() => RegisterAll();

    private void RegisterAll()
    {
        var system = MinimapWaypointSystem.Instance;
        if (system == null) return;

        // NPCs stay hidden on the map until the player completes the Field Survey
        // (the survey is what "discovers" their positions). They remain present and
        // interactable in the world the whole time — only the map indicator is gated.
        if (!ResonanceSurveyQuest.NpcsRevealed) return;

        for (int i = 0; i < Npc.All.Count; i++)
        {
            Npc npc = Npc.All[i];
            if (npc == null || _registered.Contains(npc)) continue;
            if (!npc.showOnMinimap) { _registered.Add(npc); continue; }

            var wp = new Waypoint(
                id:         IdPrefix + npc.GetInstanceID(),
                target:     npc.transform,
                icon:       npc.minimapIcon,
                color:      npc.minimapColor,
                label:      npc.displayName,
                persistent: true);

            system.AddWaypoint(wp);
            _registered.Add(npc);
        }
    }

    private void OnDestroy()
    {
        var system = MinimapWaypointSystem.Instance;
        if (system == null) return;
        foreach (var npc in _registered)
            if (npc != null) system.RemoveWaypoint(IdPrefix + npc.GetInstanceID());
    }
}
