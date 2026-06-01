using System.Collections.Generic;

/// <summary>
/// Single source of truth for every keyboard / mouse binding in the game.
///
/// This is documentation-as-data: the ControlsOverlay renders directly from
/// this table, and the project report can cite it as the authoritative key map.
/// When you add or change a binding in a gameplay script, update the matching
/// entry here so the in-game help and the report stay in sync.
///
/// Grouping reflects intent, not implementation:
///   Movement  — core locomotion (PlayerMovement / input actions)
///   Scanner   — the resonance survey tool (ResonanceProbeController)
///   World     — map, vision, quest log, animal stats
///   Haptics   — device-test console + directional sense (HapticDemoConsole)
///   Weather   — environment control (EcosystemWeatherController)
///   Debug     — spawner / development helpers
/// </summary>
public static class GameKeybinds
{
    public enum Group { Movement, Scanner, World, Haptics, Weather, Debug }

    public readonly struct Binding
    {
        public readonly Group  Group;
        public readonly string Keys;   // human label, e.g. "LMB", "Q", "Scroll / [ ]"
        public readonly string Action;

        public Binding(Group group, string keys, string action)
        {
            Group  = group;
            Keys   = keys;
            Action = action;
        }
    }

    // Order here is the display order within each group.
    public static readonly Binding[] All =
    {
        // ── Movement ────────────────────────────────────────────────────────
        new Binding(Group.Movement, "W A S D",  "Move"),
        new Binding(Group.Movement, "Mouse",    "Look"),
        new Binding(Group.Movement, "Shift",    "Sprint"),
        new Binding(Group.Movement, "Space",    "Jump"),

        // ── Scanner ─────────────────────────────────────────────────────────
        new Binding(Group.Scanner,  "Q",        "Raise / lower probe"),
        new Binding(Group.Scanner,  "LMB",      "Fire scan pulse"),
        new Binding(Group.Scanner,  "R",        "Cycle scan mode (Pulse / Assay / Depth)"),
        new Binding(Group.Scanner,  "E",        "Interact / recover sample"),
        new Binding(Group.Scanner,  "T",        "Toggle animal motion-trail tracing"),

        // ── World / UI ──────────────────────────────────────────────────────
        new Binding(Group.World,    "M",            "Open / close world map"),
        new Binding(Group.World,    "Scroll / [ ]", "Zoom minimap in / out"),
        new Binding(Group.World,    "TAB",          "Quest log"),
        new Binding(Group.World,    "F",            "Animal stats overlay (toggle)"),
        new Binding(Group.World,    "F1",           "This controls panel"),

        // ── Haptics ─────────────────────────────────────────────────────────
        new Binding(Group.Haptics,  "F2",       "Haptic telemetry HUD (show / hide)"),
        new Binding(Group.Haptics,  "F3",       "Haptic demo console (show / hide)"),
        new Binding(Group.Haptics,  "F5",       "Telemetry: collapse physical channels"),

        // ── Weather (real, affects world + haptics) ─────────────────────────
        new Binding(Group.Weather,  "7",        "Weather: clear"),
        new Binding(Group.Weather,  "8",        "Weather: mist + rain"),
        new Binding(Group.Weather,  "9",        "Weather: rain"),
        new Binding(Group.Weather,  "0",        "Weather: storm"),

        // ── Debug ───────────────────────────────────────────────────────────
        new Binding(Group.Debug,    "P",        "Rebuild animal ecology"),
        new Binding(Group.Debug,    "1 / 2 / 3","Hotbar slots"),
    };

    public static string GroupTitle(Group g) => g switch
    {
        Group.Movement => "MOVEMENT",
        Group.Scanner  => "RESONANCE SCANNER",
        Group.World    => "WORLD / UI",
        Group.Haptics  => "HAPTICS",
        Group.Weather  => "WEATHER",
        Group.Debug    => "DEBUG",
        _              => "OTHER",
    };

    public static IEnumerable<Binding> InGroup(Group g)
    {
        foreach (var b in All)
            if (b.Group == g) yield return b;
    }
}
