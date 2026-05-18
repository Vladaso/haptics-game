using UnityEngine;

public static class GameSettings
{
    // ── Current values ────────────────────────────────────────────────────────
    public static bool MuteSound { get; private set; }
    public static bool ShowFps   { get; private set; }

    // ── Change events ─────────────────────────────────────────────────────────
    // Subscribe from any system that needs to react:
    //   GameSettings.OnMuteSoundChanged += muted => AudioListener.volume = muted ? 0f : 1f;
    //   GameSettings.OnShowFpsChanged   += show  => fpsCounter.SetActive(show);
    public static event System.Action<bool> OnMuteSoundChanged;
    public static event System.Action<bool> OnShowFpsChanged;

    // ── Setters (called by menu controllers) ──────────────────────────────────
    public static void SetMuteSound(bool value)
    {
        if (MuteSound == value) return;
        MuteSound = value;
        if (!Application.isBatchMode)
            AudioListener.volume = MuteSound ? 0f : 1f;
        OnMuteSoundChanged?.Invoke(MuteSound);
    }

    public static void SetShowFps(bool value)
    {
        if (ShowFps == value) return;
        ShowFps = value;
        OnShowFpsChanged?.Invoke(ShowFps);
    }
}
