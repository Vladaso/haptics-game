using System.Collections.Generic;
using System.Collections;
using FishNet;
using FishNet.Object;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

#if UNITY_EDITOR
using UnityEditor;
#endif

public enum AnimalEcosystemScenario
{
    Stable,
    Threat,
    Shelter,
    Recovery
}

public sealed class AnimalEcosystemDemoSpawner : MonoBehaviour
{
    [SerializeField] private bool spawnOnStart = true;
    [SerializeField] private bool showDebugOverlay = false;
    [SerializeField] private float homeRadius = 8f;
    [SerializeField] private GameObject[] animalPrefabs;

    /// When true, spawns AnimalAgent (drive-based system) instead of the
    /// legacy AnimalEcosystemDemoAgent. Flip to false to revert instantly.
    [SerializeField] private bool useDriveSystem = false;

    private readonly List<GameObject> spawned = new();
    private string lastStatus = "Animal ecology waiting for player...";

    // Default scenario is Threat so prey react to the patrolling predator from the
    // first frame — produces visible predator/prey dynamics and player reactions
    // without requiring the user to press the scenario keys.
    public static AnimalEcosystemScenario CurrentScenario { get; private set; } = AnimalEcosystemScenario.Threat;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (!IsGameplayScene())
            return;

        if (FindObjectsByType<AnimalEcosystemDemoSpawner>(FindObjectsSortMode.None).Length > 0)
            return;

        GameObject go = new GameObject("Animal Ecosystem Demo Spawner");
        go.AddComponent<AnimalEcosystemDemoSpawner>();
    }

    private void Start()
    {
        if (InstanceFinder.NetworkManager != null && !InstanceFinder.IsServerStarted) return;
        if (spawnOnStart)
            StartCoroutine(SpawnWhenReady());
    }

    private void Update()
    {
        if (InstanceFinder.NetworkManager != null && !InstanceFinder.IsServerStarted) return;
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.pKey.wasPressedThisFrame)
        {
            ClearDemoAnimals();
            SpawnDemoAnimals();
        }

        if (keyboard != null)
        {
            if (keyboard.digit1Key.wasPressedThisFrame)
                SetScenario(AnimalEcosystemScenario.Stable);
            else if (keyboard.digit2Key.wasPressedThisFrame)
                SetScenario(AnimalEcosystemScenario.Threat);
            else if (keyboard.digit3Key.wasPressedThisFrame)
                SetScenario(AnimalEcosystemScenario.Shelter);
            else if (keyboard.digit4Key.wasPressedThisFrame)
                SetScenario(AnimalEcosystemScenario.Recovery);
        }
    }

    public static AnimalEcosystemDemoSpawner EnsureRuntimeSpawner()
    {
        AnimalEcosystemDemoSpawner existing = FindFirstObjectByType<AnimalEcosystemDemoSpawner>();
        if (existing != null)
            return existing;

        GameObject go = new GameObject("Animal Ecosystem Demo Spawner");
        return go.AddComponent<AnimalEcosystemDemoSpawner>();
    }

    private void OnGUI()
    {
        if (!showDebugOverlay)
            return;

        GUI.depth = 500;
        GUI.color = new Color(0f, 0f, 0f, 0.48f);
        GUI.DrawTexture(new Rect(12f, 178f, 560f, 96f), Texture2D.whiteTexture);
        GUI.color = new Color(0.78f, 1f, 0.72f, 0.95f);
        GUI.Label(new Rect(22f, 184f, 540f, 22f), $"Animal ecology: {spawned.Count} active  |  scenario {CurrentScenario}");
        GUI.color = new Color(0.9f, 0.95f, 1f, 0.92f);
        GUI.Label(new Rect(22f, 206f, 540f, 22f), $"{lastStatus}  Press P to rebuild ecology.");
        GUI.Label(new Rect(22f, 228f, 540f, 22f), BuildEcologySummary());
        GUI.Label(new Rect(22f, 250f, 540f, 22f), "1 stable  2 threat  3 shelter  4 recovery");
    }

    private IEnumerator SpawnWhenReady()
    {
        float deadline = Time.time + 8f;
        while (Time.time < deadline && FindPlayerTransform() == null)
            yield return null;

        SpawnDemoAnimals();
    }

    [ContextMenu("Spawn Demo Animals")]
    public void SpawnDemoAnimals()
    {
        if (spawned.Count > 0)
            return;

        Transform player = FindPlayerTransform();
        Vector3 anchor = player != null ? player.position : transform.position;

        animalPrefabs = ResolvePrefabs(animalPrefabs);
        if (animalPrefabs == null || animalPrefabs.Length == 0)
        {
            lastStatus = "could not find Animals_FREE prefabs";
            Debug.LogWarning("AnimalEcosystemDemoSpawner could not find Animals_FREE prefabs.");
            return;
        }

        Vector3 mapAnchor = FindSceneAnchor("SpawnPoint1", anchor);
        Vector3 dogSite = mapAnchor + new Vector3(4f, 0f, 6f);
        Vector3 berryWest = mapAnchor + new Vector3(18f, 0f, 42f);
        Vector3 berryCenter = mapAnchor + new Vector3(38f, 0f, 52f);
        Vector3 berryEast = mapAnchor + new Vector3(58f, 0f, 60f);
        Vector3 lowerRidgeWest = mapAnchor + new Vector3(-34f, 0f, 58f);
        Vector3 lowerRidgeEast = mapAnchor + new Vector3(-8f, 0f, 64f);
        Vector3 meadowCenter = mapAnchor + new Vector3(22f, 0f, 82f);
        Vector3 meadowEast = mapAnchor + new Vector3(56f, 0f, 86f);
        Vector3 meadowNorth = mapAnchor + new Vector3(8f, 0f, 112f);
        Vector3 groveWest = mapAnchor + new Vector3(-22f, 0f, 92f);
        Vector3 shelterWest = mapAnchor + new Vector3(-30f, 0f, 86f);
        Vector3 shelterCenter = mapAnchor + new Vector3(8f, 0f, 98f);
        Vector3 shelterEast = mapAnchor + new Vector3(38f, 0f, 98f);
        Vector3 shelterNorth = mapAnchor + new Vector3(8f, 0f, 120f);
        Vector3 predatorPath = mapAnchor + new Vector3(30f, 0f, 84f);
        Vector3 predatorPatrol = mapAnchor + new Vector3(46f, 0f, 75f);

        // Close-to-player encounters so the user always sees lively animals at spawn time.
        Vector3 nearbyChicken = mapAnchor + new Vector3(-3f, 0f, 4f);
        Vector3 nearbyDeer = mapAnchor + new Vector3(7f, 0f, 9f);

        SpawnIfAvailable("Dog_001", AnimalEcosystemRole.Companion, player, dogSite, 5.5f, 0.9f, "Start Beach", shelterCenter, predatorPath);
        SpawnIfAvailable("Chicken_001", AnimalEcosystemRole.Skittish, player, nearbyChicken, 6f, 0.66f, "Path Edge", shelterCenter, predatorPath);
        SpawnIfAvailable("Deer_001", AnimalEcosystemRole.Grazer, player, nearbyDeer, 8f, 1.0f, "Near Meadow", shelterCenter, predatorPath);
        SpawnIfAvailable("Deer_001", AnimalEcosystemRole.Grazer, player, lowerRidgeWest, 12f, 1.08f, "Lower Ridge West", shelterWest, predatorPath);
        SpawnIfAvailable("Deer_001", AnimalEcosystemRole.Grazer, player, lowerRidgeEast, 12f, 1.0f, "Lower Ridge East", shelterCenter, predatorPath);
        SpawnIfAvailable("Deer_001", AnimalEcosystemRole.Grazer, player, meadowCenter, 14f, 0.92f, "Open Meadow", shelterCenter, predatorPath);
        SpawnIfAvailable("Deer_001", AnimalEcosystemRole.Grazer, player, meadowEast, 14f, 0.96f, "East Meadow", shelterEast, predatorPath);
        SpawnIfAvailable("Deer_001", AnimalEcosystemRole.Grazer, player, meadowNorth, 12f, 0.9f, "North Meadow", shelterNorth, predatorPath);
        SpawnIfAvailable("Horse_001", AnimalEcosystemRole.Grazer, player, groveWest, 12f, 0.8f, "West Grove", shelterWest, predatorPath);
        SpawnIfAvailable("Horse_001", AnimalEcosystemRole.Grazer, player, meadowEast + new Vector3(-10f, 0f, 16f), 12f, 0.76f, "High Meadow", shelterEast, predatorPath);
        SpawnIfAvailable("Chicken_001", AnimalEcosystemRole.Skittish, player, berryWest, 8f, 0.70f, "Berry West", shelterWest, predatorPath);
        SpawnIfAvailable("Chicken_001", AnimalEcosystemRole.Skittish, player, berryCenter, 8f, 0.72f, "Berry Center", shelterCenter, predatorPath);
        SpawnIfAvailable("Chicken_001", AnimalEcosystemRole.Skittish, player, berryEast, 8f, 0.68f, "Berry East", shelterEast, predatorPath);
        SpawnIfAvailable("Chicken_001", AnimalEcosystemRole.Skittish, player, groveWest + new Vector3(-8f, 0f, -8f), 8f, 0.66f, "Grove Edge", shelterWest, predatorPath);
        // Tiger near the player spawn — visible but not directly on top of them.
        Vector3 nearbyTiger = mapAnchor + new Vector3(-18f, 0f, 26f);
        SpawnIfAvailable("Tiger_001", AnimalEcosystemRole.Predator, player, nearbyTiger, 14f, 1.0f, "Forest Edge", shelterCenter, predatorPath);
        SpawnIfAvailable("Tiger_001", AnimalEcosystemRole.Predator, player, predatorPath, 11f, 1.05f, "Predator Path", shelterCenter, berryCenter);

        // Lake-side wildlife — push spawn points outward so animals land on shore, not in water.
        // We sample the actual water bounds and step away from them by a margin.
        EcologyZone lakeZone = FindWaterZone(mapAnchor, Vector3.forward, Vector3.right);
        Vector3 lakeCenter   = lakeZone.Center;
        Vector3 lakeSouth = PushToShore(lakeCenter, new Vector3( 0f, 0f, -1f), 18f);
        Vector3 lakeEast  = PushToShore(lakeCenter, new Vector3( 1f, 0f,  0f), 18f);
        Vector3 lakeNorth = PushToShore(lakeCenter, new Vector3( 0f, 0f,  1f), 18f);
        Vector3 lakeWest  = PushToShore(lakeCenter, new Vector3(-1f, 0f,  0f), 18f);

        SpawnIfAvailable("Deer_001", AnimalEcosystemRole.Grazer, player, lakeSouth, 6f, 1.0f, "Lake South Shore", shelterCenter, predatorPath);
        SpawnIfAvailable("Deer_001", AnimalEcosystemRole.Grazer, player, lakeNorth, 6f, 0.96f, "Lake North Shore", shelterCenter, predatorPath);
        SpawnIfAvailable("Chicken_001", AnimalEcosystemRole.Skittish, player, lakeEast, 4f, 0.66f, "Lake East Bank", shelterCenter, predatorPath);
        SpawnIfAvailable("Chicken_001", AnimalEcosystemRole.Skittish, player, lakeWest, 4f, 0.66f, "Lake West Bank", shelterCenter, predatorPath);

        lastStatus = spawned.Count > 0
            ? "fixed sites: dog, grazer herd, skittish berry prey, path tiger"
            : "no animals spawned; prefab names did not resolve";
        Debug.Log($"AnimalEcosystemDemoSpawner spawned {spawned.Count} demo animals. {lastStatus}");
    }

    private void SetScenario(AnimalEcosystemScenario scenario)
    {
        CurrentScenario = scenario;
        lastStatus = scenario switch
        {
            AnimalEcosystemScenario.Stable => "stable: grazers forage, dog follows, predator patrols",
            AnimalEcosystemScenario.Threat => "threat: predator hunts, skittish prey flee first",
            AnimalEcosystemScenario.Shelter => "shelter: prey converge toward known shelter",
            AnimalEcosystemScenario.Recovery => "recovery: agents return to home/food nodes",
            _ => lastStatus
        };
    }

    [ContextMenu("Clear Demo Animals")]
    public void ClearDemoAnimals()
    {
        for (int i = spawned.Count - 1; i >= 0; i--)
        {
            if (spawned[i] == null)
                continue;

            if (Application.isPlaying)
            {
                if (InstanceFinder.IsServerStarted)
                    InstanceFinder.ServerManager.Despawn(spawned[i]);
                else
                    Destroy(spawned[i]);
            }
            else
                DestroyImmediate(spawned[i]);
        }

        spawned.Clear();
    }

    private void SpawnIfAvailable(string prefabName, AnimalEcosystemRole role, Transform player, Vector3 position, float radius, float scale, string label, Vector3 shelter, Vector3 threat)
    {
        GameObject prefab = FindPrefab(prefabName);
        if (prefab == null)
        {
            Debug.LogWarning($"AnimalEcosystemDemoSpawner missing prefab {prefabName}.");
            return;
        }

        Vector3 grounded = SafeAnimalPoint(position, radius);
        GameObject instance = Instantiate(prefab, grounded, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f), transform);
        instance.name = $"Eco {prefabName}";
        instance.transform.localScale *= scale;
        RemoveImportedPlayerInput(instance);

        if (useDriveSystem)
        {
            AnimalAgent driveAgent = instance.GetComponent<AnimalAgent>();
            if (driveAgent == null)
                driveAgent = instance.AddComponent<AnimalAgent>();
            driveAgent.Configure(role, player, grounded, radius, label,
                                 SafeAnimalPoint(shelter, 12f), SafeAnimalPoint(threat, 12f));
        }
        else
        {
            AnimalEcosystemDemoAgent agent = instance.GetComponent<AnimalEcosystemDemoAgent>();
            if (agent == null)
                agent = instance.AddComponent<AnimalEcosystemDemoAgent>();
            agent.Configure(role, player, grounded, radius, label,
                            SafeAnimalPoint(shelter, 12f), SafeAnimalPoint(threat, 12f));
        }
        NetworkObject nob = instance.GetComponent<NetworkObject>();
        if (nob != null)
            InstanceFinder.ServerManager.Spawn(nob);
        spawned.Add(instance);
    }

    private static string BuildEcologySummary()
    {
        AnimalEcosystemDemoAgent[] agents = FindObjectsByType<AnimalEcosystemDemoAgent>(FindObjectsSortMode.None);
        int prey = 0;
        int fleeing = 0;
        int sheltering = 0;
        int hunting = 0;
        float fear = 0f;
        for (int i = 0; i < agents.Length; i++)
        {
            AnimalEcosystemDemoAgent agent = agents[i];
            if (agent == null)
                continue;

            if (agent.Role == AnimalEcosystemRole.Predator)
            {
                if (agent.IsHunting)
                    hunting++;
                continue;
            }

            if (agent.IsPrey)
            {
                prey++;
                fear += agent.Fear;
                if (agent.IsFleeing)
                    fleeing++;
                if (agent.IsSheltering)
                    sheltering++;
            }
        }

        float averageFear = prey > 0 ? fear / prey : 0f;
        return $"predators hunting {hunting} | prey fleeing {fleeing}/{prey} | sheltering {sheltering} | avg fear {averageFear:0.00}";
    }

    private GameObject FindPrefab(string prefabName)
    {
        animalPrefabs = ResolvePrefabs(animalPrefabs);
        for (int i = 0; i < animalPrefabs.Length; i++)
        {
            GameObject prefab = animalPrefabs[i];
            if (prefab != null && prefab.name == prefabName)
                return prefab;
        }

        return null;
    }

    private static Transform FindPlayerTransform()
    {
        Camera main = Camera.main;
        if (main != null)
        {
            Transform current = main.transform;
            while (current.parent != null)
                current = current.parent;
            return current;
        }

        PlayerMovement player = FindFirstObjectByType<PlayerMovement>();
        return player != null ? player.transform : null;
    }

    private static Vector3 FindSceneAnchor(string objectName, Vector3 fallback)
    {
        GameObject found = GameObject.Find(objectName);
        return found != null ? found.transform.position : fallback;
    }

    private static bool IsGameplayScene()
    {
        string sceneName = SceneManager.GetActiveScene().name;
        return string.IsNullOrEmpty(sceneName) || sceneName.ToLowerInvariant().Contains("main");
    }

    private static EcologyZone FindWaterZone(Vector3 anchor, Vector3 forward, Vector3 right)
    {
        Renderer[] renderers = FindObjectsByType<Renderer>(FindObjectsSortMode.None);
        Renderer best = null;
        float bestDistance = float.PositiveInfinity;
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];
            if (renderer == null)
                continue;

            string text = renderer.name.ToLowerInvariant();
            if (renderer.sharedMaterial != null)
                text += " " + renderer.sharedMaterial.name.ToLowerInvariant();
            if (!text.Contains("water") && !text.Contains("pond") && !text.Contains("river"))
                continue;

            float distance = Vector3.Distance(anchor, renderer.bounds.center);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = renderer;
            }
        }

        Vector3 center = best != null ? best.bounds.center : anchor + forward * 20f - right * 16f;
        center = Grounded(center + right * 3.5f);
        return new EcologyZone(best != null ? "Water Edge" : "Estimated Water Edge", center, 7f, forward, right);
    }

    private static EcologyZone FindRiftZone(Vector3 anchor, Vector3 forward, Vector3 right)
    {
        ResonanceSource[] sources = FindObjectsByType<ResonanceSource>(FindObjectsSortMode.None);
        ResonanceSource best = null;
        float bestDistance = float.PositiveInfinity;
        for (int i = 0; i < sources.Length; i++)
        {
            ResonanceSource source = sources[i];
            if (source == null || source.Recovered || source.MaterialKind != ResonanceMaterialKind.UnstableRift)
                continue;

            float distance = Vector3.Distance(anchor, source.transform.position);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = source;
            }
        }

        Vector3 center = best != null ? best.transform.position : anchor + forward * 30f + right * 13f;
        return new EcologyZone(best != null ? "Rift Avoidance Edge" : "Estimated Rift Edge", Grounded(center), 13f, forward, right);
    }

    private readonly struct EcologyZone
    {
        public readonly string Name;
        public readonly Vector3 Center;
        public readonly float Radius;
        public readonly Vector3 Forward;
        public readonly Vector3 Right;

        public EcologyZone(string name, Vector3 center, float radius)
            : this(name, center, radius, Vector3.forward, Vector3.right)
        {
        }

        public EcologyZone(string name, Vector3 center, float radius, Vector3 forward, Vector3 right)
        {
            Name = name;
            Center = Grounded(center);
            Radius = Mathf.Max(2f, radius);
            Forward = Vector3.ProjectOnPlane(forward, Vector3.up).normalized;
            Right = Vector3.ProjectOnPlane(right, Vector3.up).normalized;
        }

        public Vector3 Point(float lateral, float depth)
        {
            return Grounded(Center + Right * lateral * Radius + Forward * depth * Radius);
        }
    }

    private static void RemoveImportedPlayerInput(GameObject instance)
    {
        MonoBehaviour[] behaviours = instance.GetComponentsInChildren<MonoBehaviour>(true);
        for (int i = 0; i < behaviours.Length; i++)
        {
            MonoBehaviour behaviour = behaviours[i];
            if (behaviour == null)
                continue;

            string typeName = behaviour.GetType().Name;
            if (typeName == "MovePlayerInput" || typeName == "PlayerCamera" || typeName == "ThirdPersonCamera")
            {
                if (Application.isPlaying)
                    Destroy(behaviour);
                else
                    DestroyImmediate(behaviour);
            }
        }
    }

    // Walks outward from the lake center along `dir` until the candidate point is
    // outside any water mesh's bounds, then returns that point. Falls back to the
    // full step if no water mesh is found.
    private static Vector3 PushToShore(Vector3 lakeCenter, Vector3 dir, float maxStep)
    {
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.01f) dir = Vector3.forward;
        dir.Normalize();

        // Collect water bounds in the scene.
        Renderer[] renderers = FindObjectsByType<Renderer>(FindObjectsSortMode.None);
        var waters = new List<Bounds>();
        foreach (Renderer r in renderers)
        {
            if (r == null) continue;
            string text = r.name.ToLowerInvariant();
            if (r.sharedMaterial != null) text += " " + r.sharedMaterial.name.ToLowerInvariant();
            if (!text.Contains("water") && !text.Contains("pond") && !text.Contains("lake") && !text.Contains("river"))
                continue;
            Bounds b = r.bounds;
            if (b.size.x < 3f || b.size.z < 3f) continue;
            waters.Add(b);
        }

        // Step outward in increments; return the first step that lands clear of all water bounds.
        for (float step = 4f; step <= maxStep; step += 2f)
        {
            Vector3 candidate = lakeCenter + dir * step;
            bool inWater = false;
            foreach (Bounds b in waters)
            {
                // Use a 2D containment check (ignore Y to handle terraced lakes).
                if (candidate.x >= b.min.x && candidate.x <= b.max.x &&
                    candidate.z >= b.min.z && candidate.z <= b.max.z)
                {
                    inWater = true;
                    break;
                }
            }
            if (!inWater) return candidate;
        }
        return lakeCenter + dir * maxStep;
    }

    private static Vector3 Grounded(Vector3 position)
    {
        if (TryFindGroundedPoint(position, 6f, out Vector3 grounded))
            return grounded;

        return position;
    }

    private static Vector3 SafeAnimalPoint(Vector3 position, float radius)
    {
        if (TryFindGroundedPoint(position, Mathf.Max(radius, 6f), out Vector3 grounded))
            return grounded;

        if (AnimalPathNavigator.TrySamplePosition(position, Mathf.Max(radius, 6f), out Vector3 navPosition) && HasStableFootprint(navPosition, 1.4f))
            return navPosition;

        return Grounded(position);
    }

    private static bool TryFindGroundedPoint(Vector3 center, float radius, out Vector3 grounded)
    {
        bool found = false;
        float bestScore = float.NegativeInfinity;
        Vector3 best = center;
        for (int i = 0; i < 28; i++)
        {
            Vector2 offset = i == 0 ? Vector2.zero : Random.insideUnitCircle * radius;
            Vector3 start = center + new Vector3(offset.x, 30f, offset.y);
            if (!Physics.Raycast(start, Vector3.down, out RaycastHit hit, 90f, ~0, QueryTriggerInteraction.Ignore))
                continue;

            if (hit.normal.y < 0.70f || IsAnimalBlocked(hit.collider))
                continue;

            Vector3 candidate = hit.point + Vector3.up * 0.08f;
            if (!HasStableFootprint(candidate, 1.45f))
                continue;

            float distancePenalty = Vector3.Distance(candidate, center) / Mathf.Max(radius, 0.1f);
            float heightPenalty = Mathf.Abs(candidate.y - center.y) * 0.08f;
            float score = hit.normal.y * 1.4f - distancePenalty - heightPenalty;
            if (score > bestScore)
            {
                bestScore = score;
                best = candidate;
                found = true;
            }
        }

        grounded = best;
        return found;
    }

    private static bool HasStableFootprint(Vector3 center, float radius)
    {
        if (!TryGroundAt(center, out Vector3 basePoint, out Vector3 baseNormal, out Collider baseCollider))
            return false;

        if (baseNormal.y < 0.68f || IsAnimalBlocked(baseCollider))
            return false;

        Vector3[] offsets =
        {
            Vector3.forward * radius,
            Vector3.back * radius,
            Vector3.left * radius,
            Vector3.right * radius
        };

        for (int i = 0; i < offsets.Length; i++)
        {
            if (!TryGroundAt(center + offsets[i], out Vector3 point, out Vector3 normal, out Collider collider))
                return false;

            if (normal.y < 0.66f || IsAnimalBlocked(collider))
                return false;

            if (Mathf.Abs(point.y - basePoint.y) > 0.95f)
                return false;
        }

        return true;
    }

    private static bool TryGroundAt(Vector3 position, out Vector3 point, out Vector3 normal, out Collider collider)
    {
        Vector3 start = position + Vector3.up * 18f;
        if (Physics.Raycast(start, Vector3.down, out RaycastHit hit, 44f, ~0, QueryTriggerInteraction.Ignore))
        {
            point = hit.point;
            normal = hit.normal;
            collider = hit.collider;
            return true;
        }

        point = position;
        normal = Vector3.up;
        collider = null;
        return false;
    }

    private static bool IsWaterLike(Collider collider)
    {
        if (collider == null)
            return false;

        Renderer renderer = collider.GetComponentInParent<Renderer>();
        string text = collider.name.ToLowerInvariant();
        if (renderer != null)
        {
            text += " " + renderer.name.ToLowerInvariant();
            if (renderer.sharedMaterial != null)
                text += " " + renderer.sharedMaterial.name.ToLowerInvariant();
        }

        return text.Contains("water") || text.Contains("pond") || text.Contains("river");
    }

    private static bool IsAnimalBlocked(Collider collider)
    {
        if (collider == null)
            return false;

        if (IsWaterLike(collider))
            return true;

        string text = collider.name.ToLowerInvariant();
        Renderer renderer = collider.GetComponentInParent<Renderer>();
        if (renderer != null)
            text += " " + renderer.name.ToLowerInvariant();

        Transform current = collider.transform.parent;
        int depth = 0;
        while (current != null && depth < 4)
        {
            text += " " + current.name.ToLowerInvariant();
            current = current.parent;
            depth++;
        }

        return text.Contains("cliff")
            || text.Contains("boulder")
            || text.Contains("rock_big")
            || text.Contains("rock_medium")
            || text.Contains("stone_big")
            || text.Contains("stone_medium");
    }

    private static GameObject[] ResolvePrefabs(GameObject[] configured)
    {
        if (configured != null && configured.Length > 0)
            return configured;

#if UNITY_EDITOR
        string[] paths =
        {
            "Assets/External/ithappy/Animals_FREE/Prefabs/Chicken_001.prefab",
            "Assets/External/ithappy/Animals_FREE/Prefabs/Deer_001.prefab",
            "Assets/External/ithappy/Animals_FREE/Prefabs/Dog_001.prefab",
            "Assets/External/ithappy/Animals_FREE/Prefabs/Horse_001.prefab",
            "Assets/External/ithappy/Animals_FREE/Prefabs/Kitty_001.prefab",
            "Assets/External/ithappy/Animals_FREE/Prefabs/Pinguin_001.prefab",
            "Assets/External/ithappy/Animals_FREE/Prefabs/Tiger_001.prefab"
        };

        List<GameObject> loaded = new(paths.Length);
        for (int i = 0; i < paths.Length; i++)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(paths[i]);
            if (prefab != null)
                loaded.Add(prefab);
        }

        return loaded.ToArray();
#else
        return configured;
#endif
    }
}
