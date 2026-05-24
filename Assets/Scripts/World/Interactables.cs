using System.Collections.Generic;
using UnityEngine;

// Static registry. Components implementing IInteractable register themselves in OnEnable
// and unregister in OnDisable, so PlayerInteractor only iterates currently-active ones.
public static class Interactables
{
    private static readonly List<IInteractable> _all = new();
    public static IReadOnlyList<IInteractable> All => _all;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => _all.Clear();

    public static void Register(IInteractable i)
    {
        if (i == null) return;
        if (!_all.Contains(i)) _all.Add(i);
    }

    public static void Unregister(IInteractable i)
    {
        if (i == null) return;
        _all.Remove(i);
    }
}
