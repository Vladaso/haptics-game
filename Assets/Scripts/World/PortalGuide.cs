using System.Collections;
using System.Collections.Generic;
using FishNet;
using UnityEngine;
using UnityEngine.SceneManagement;

// Once every quest is completed (quests are shared across the session), this:
//   1. fires a "Portal Open!" banner and spawns a 3D arrow that floats in front of the
//      local player and points toward the portal (the arrow retires when reached);
//   2. lets the local player walk into the portal to finish THE GAME FOR THEMSELVES —
//      it fades out, disconnects this client, and loads the EndingScene. Other players
//      keep playing (the dedicated server and their sessions are untouched).
// Until all quests are done the portal is "sealed": walking in just shows a hint.
//
// Auto-created by PortalGuideBootstrap — no manual scene setup. The set of "all quests"
// is gathered from the NPCs in the scene; assign `requiredQuests` to override.
public class PortalGuide : MonoBehaviour
{
    [Header("Portal")]
    [Tooltip("Optional explicit portal transform. If null, the scene is searched for an object named like `portalName`.")]
    public Transform portalTarget;
    [Tooltip("Name of the portal GameObject to guide toward (used when portalTarget is empty).")]
    public string portalName = "Portal";

    [Header("Quests")]
    [Tooltip("Leave empty to auto-gather every quest assigned to NPCs in the scene.")]
    public Quest[] requiredQuests;

    [Header("Arrow")]
    [Tooltip("How far in front of the player the arrow floats.")]
    public float pointerDistance = 3f;
    [Tooltip("Vertical offset of the arrow relative to the camera (negative = lower).")]
    public float pointerHeight = -0.6f;
    [Tooltip("Overall size of the arrow.")]
    public float pointerScale = 0.6f;
    [Tooltip("Bobbing amount, in meters.")]
    public float bobAmplitude = 0.12f;
    public float bobSpeed = 2.2f;
    public Color arrowColor = new Color(1f, 0.82f, 0.25f, 1f);

    [Header("Arrival / Ending")]
    [Tooltip("When the player gets this close to the portal, the arrow vanishes forever.")]
    public float arriveRadius = 6f;
    [Tooltip("When the player gets this close AND all quests are done, the ending begins.")]
    public float enterRadius = 3.5f;
    [Tooltip("Scene loaded for this player when they step through the open portal.")]
    public string endingScene = "EndingScene";
    [Tooltip("Seconds to fade to black before loading the ending.")]
    public float fadeSeconds = 1.2f;

    [Header("Alert")]
    public string alertTitle = "Portal Open!";
    public string alertSubtitle = "All quests complete — head to the portal.";
    [Tooltip("Delay before the portal banner shows, so the final 'Quest Completed!' toast plays first.")]
    public float alertDelay = 1.5f;

    [Header("Sealed (quests unfinished)")]
    public string sealedTitle = "The portal is sealed";
    public string sealedSubtitle = "Complete all quests to open it.";
    [Tooltip("Minimum seconds between repeated 'sealed' hints.")]
    public float sealedCooldown = 4f;

    private bool _triggered;     // all-quests-complete handled (arrow + alert)
    private bool _retired;       // player reached portal; never show arrow again
    private bool _ending;        // ending sequence started; ignore everything else
    private float _nextSealedHint;
    private Transform _target;   // resolved portal transform
    private GameObject _arrow;
    private Transform _arrowTr;
    private Material _arrowMat;

    private void Start()
    {
        _target = portalTarget != null ? portalTarget : ResolvePortal();

        if (requiredQuests == null || requiredQuests.Length == 0)
            requiredQuests = GatherQuestsFromNpcs();

        // If a runtime scanner-survey quest exists, append it so completing the
        // scanner objective contributes to opening the portal.
        if (ResonanceSurveyQuest.CurrentQuest != null)
        {
            var list = new List<Quest>(requiredQuests ?? System.Array.Empty<Quest>());
            if (!list.Contains(ResonanceSurveyQuest.CurrentQuest))
                list.Add(ResonanceSurveyQuest.CurrentQuest);
            requiredQuests = list.ToArray();
        }

        Debug.Log($"[PortalGuide] Ready. Portal: {(_target != null ? _target.name : "NOT FOUND")}, " +
                  $"required quests: {(requiredQuests != null ? requiredQuests.Length : 0)}.");

        if (_target == null)
            Debug.LogWarning($"[PortalGuide] No portal found (looked for an object named '{portalName}'). " +
                             "Set portalName or portalTarget.");
        if (requiredQuests == null || requiredQuests.Length == 0)
            Debug.LogWarning("[PortalGuide] No required quests resolved (no NPCs with quests found). " +
                             "Completion can never trigger.");
    }

    private Transform ResolvePortal()
    {
        var go = GameObject.Find(portalName);
        if (go != null) return go.transform;

        // Fallback: any object whose name contains "portal".
        foreach (var t in FindObjectsByType<Transform>(FindObjectsSortMode.None))
            if (t.name.IndexOf("portal", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return t;
        return null;
    }

    private void OnEnable()  => QuestManager.QuestCompleted += OnQuestCompleted;
    private void OnDisable() => QuestManager.QuestCompleted -= OnQuestCompleted;

    private static Quest[] GatherQuestsFromNpcs()
    {
        var set = new HashSet<Quest>();
        foreach (var npc in FindObjectsByType<Npc>(FindObjectsSortMode.None))
            if (npc != null && npc.quest != null) set.Add(npc.quest);
        var arr = new Quest[set.Count];
        set.CopyTo(arr);
        return arr;
    }

    private void OnQuestCompleted(Quest _)
    {
        if (_triggered || !AllComplete()) return;
        _triggered = true;
        OnAllQuestsComplete();
    }

    private bool AllComplete()
    {
        if (requiredQuests == null || requiredQuests.Length == 0) return false;
        var qm = QuestManager.Instance;
        if (qm == null) return false;
        foreach (var q in requiredQuests)
            if (q == null || qm.GetStatus(q) != QuestStatus.Completed) return false;
        return true;
    }

    private void OnAllQuestsComplete()
    {
        Debug.Log("[PortalGuide] All quests complete — portal is open.");

        // Delay the banner so the final "Quest Completed!" toast (same toast instance)
        // plays first and isn't overwritten.
        if (alertDelay > 0f) Invoke(nameof(FireAlert), alertDelay);
        else FireAlert();

        if (!_retired) BuildArrow();
    }

    private void FireAlert() => QuestToast.Instance?.ShowMessage(alertTitle, alertSubtitle);

    private void Update()
    {
        if (_ending) return;

        // The scanner-survey quest may be created after PortalGuide.Start() ran.
        // Re-check membership once per frame (cheap, one quest).
        if (ResonanceSurveyQuest.CurrentQuest != null
            && (requiredQuests == null || System.Array.IndexOf(requiredQuests, ResonanceSurveyQuest.CurrentQuest) < 0))
        {
            var list = new List<Quest>(requiredQuests ?? System.Array.Empty<Quest>());
            list.Add(ResonanceSurveyQuest.CurrentQuest);
            requiredQuests = list.ToArray();
        }

        // Late joiners (or a missed event) still need the arrow/alert: detect completion here too.
        if (!_triggered && AllComplete())
        {
            _triggered = true;
            OnAllQuestsComplete();
        }

        if (_target == null) return;
        Camera cam = Camera.main; // local player proxy (enabled only for the owner)
        if (cam == null) return;

        Vector3 toPortal = _target.position - cam.transform.position;
        toPortal.y = 0f;
        float dist = toPortal.magnitude;

        // ── Portal interaction ──
        if (dist <= enterRadius)
        {
            if (AllComplete()) { BeginEnding(); return; }
            ShowSealedHint();
        }

        // ── Arrow ──
        if (_arrow == null) return;

        if (dist <= arriveRadius) { RetireArrow(); return; }

        Vector3 fwd = cam.transform.forward; fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward; else fwd.Normalize();
        float bob = Mathf.Sin(Time.time * bobSpeed) * bobAmplitude;
        _arrowTr.position = cam.transform.position + fwd * pointerDistance + Vector3.up * (pointerHeight + bob);
        _arrowTr.localScale = Vector3.one * pointerScale;

        Vector3 dir = _target.position - _arrowTr.position; dir.y = 0f;
        if (dir.sqrMagnitude > 0.0001f)
            _arrowTr.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
    }

    private void ShowSealedHint()
    {
        if (Time.time < _nextSealedHint) return;
        _nextSealedHint = Time.time + sealedCooldown;
        QuestToast.Instance?.ShowMessage(sealedTitle, sealedSubtitle);
    }

    // ── Ending (per player) ──────────────────────────────────────────────────
    private void BeginEnding()
    {
        if (_ending) return;
        _ending = true;
        RetireArrow();
        Debug.Log("[PortalGuide] Player entered the open portal — ending the game for this player.");
        StartCoroutine(EndingRoutine());
    }

    private IEnumerator EndingRoutine()
    {
        var fader = new GameObject("PortalFade").AddComponent<ScreenFader>();

        float t = 0f;
        float dur = Mathf.Max(0.01f, fadeSeconds);
        while (t < dur)
        {
            t += Time.deltaTime;
            fader.Alpha = Mathf.Clamp01(t / dur);
            yield return null;
        }
        fader.Alpha = 1f;

        // Leave the session. In production each player is a pure client, so this only
        // disconnects this player; the dedicated server and others are unaffected. On a
        // dev host the server is also stopped (only relevant to local two-editor testing).
        if (InstanceFinder.ClientManager != null && InstanceFinder.IsClientStarted)
            InstanceFinder.ClientManager.StopConnection();
        if (InstanceFinder.ServerManager != null && InstanceFinder.IsServerStarted)
            InstanceFinder.ServerManager.StopConnection(true);

        yield return null;
        SceneManager.LoadScene(endingScene);
    }

    // ── Arrow build / teardown ─────────────────────────────────────────────────
    private void BuildArrow()
    {
        if (_arrow != null) return;

        _arrow = new GameObject("PortalArrow");
        _arrowTr = _arrow.transform;

        var mf = _arrow.AddComponent<MeshFilter>();
        var mr = _arrow.AddComponent<MeshRenderer>();
        mf.sharedMesh = BuildArrowMesh();

        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Unlit/Color");
        _arrowMat = new Material(shader);
        if (_arrowMat.HasProperty("_BaseColor")) _arrowMat.SetColor("_BaseColor", arrowColor);
        if (_arrowMat.HasProperty("_Color"))     _arrowMat.SetColor("_Color", arrowColor);
        if (_arrowMat.HasProperty("_Cull"))      _arrowMat.SetFloat("_Cull", 0f); // double-sided
        mr.sharedMaterial = _arrowMat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
    }

    // Flat arrow in the XZ plane, pointing along local +Z.
    private static Mesh BuildArrowMesh()
    {
        var m = new Mesh { name = "PortalArrowMesh" };
        Vector3[] v =
        {
            new Vector3(-0.22f, 0f, -1.0f), // 0 shaft back-left
            new Vector3( 0.22f, 0f, -1.0f), // 1 shaft back-right
            new Vector3( 0.22f, 0f,  0.15f),// 2 shaft front-right
            new Vector3(-0.22f, 0f,  0.15f),// 3 shaft front-left
            new Vector3(-0.55f, 0f,  0.15f),// 4 head left
            new Vector3( 0.55f, 0f,  0.15f),// 5 head right
            new Vector3( 0.0f,  0f,  1.0f), // 6 tip
        };
        int[] t =
        {
            0, 3, 2,  0, 2, 1, // shaft
            4, 6, 5,           // head
        };
        m.vertices  = v;
        m.triangles = t;
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    private void RetireArrow()
    {
        _retired = true;
        if (_arrow != null) Destroy(_arrow);
        _arrow = null;
        if (_arrowMat != null) Destroy(_arrowMat);
    }

    private void OnDestroy()
    {
        if (_arrowMat != null) Destroy(_arrowMat);
    }
}
