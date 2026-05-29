using UnityEngine;

public static class ResonanceDemoField
{
    private static readonly string DemoRootName = "Runtime Resonance Survey Meadow";

    // Fixed world-space anchor — both clients independently create the same demo field
    // at the same world coordinates. No networking required because the placement is
    // deterministic and the sources are static (revealed/recovered state is per-player
    // in this demo, which is acceptable).
    private static readonly Vector3 DemoCenter = new Vector3(0f, 0f, 10f);
    private static readonly Vector3 DemoForward = Vector3.forward;
    private static readonly Vector3 DemoRight = Vector3.right;

    public static void EnsureDemoSources(Transform player)
    {
        // Skip if already created on this client.
        if (GameObject.Find(DemoRootName) != null)
            return;

        // Seed Random so cosmetic rotations are identical across all clients.
        Random.State previousState = Random.state;
        Random.InitState(0x5e15);

        try
        {
            Vector3 forward = DemoForward;
            Vector3 right = DemoRight;
            Vector3 center = DemoCenter;

            // If the player is far from the world origin, anchor the field to be near them
            // (still using their position as a fallback for projects without a fixed spawn).
            if (player != null && Vector3.Distance(player.position, Vector3.zero) > 30f)
            {
                Vector3 pf = Vector3.ProjectOnPlane(player.forward, Vector3.up).normalized;
                Vector3 pr = Vector3.ProjectOnPlane(player.right, Vector3.up).normalized;
                if (pf.sqrMagnitude < 0.01f) pf = Vector3.forward;
                if (pr.sqrMagnitude < 0.01f) pr = Vector3.right;
                forward = pf;
                right = pr;
                center = player.position + forward * 10f;
            }

            GameObject root = new GameObject(DemoRootName);
            CreateFieldStation(root.transform, GroundAt(center - forward * 2.15f + right * 0.25f), forward);
            CreateRock(root.transform, GroundAt(center - right * 4.2f), ResonanceMaterialKind.StableStone, "Survey Sample - Stable Keystone", new Vector3(1.5f, 0.75f, 1.15f), true, 1);
            CreateRock(root.transform, GroundAt(center - right * 1.35f + forward * 1.6f), ResonanceMaterialKind.CrackedStone, "Faulted Stone - False Candidate", new Vector3(1.25f, 0.9f, 1.5f), false, 1);
            CreateCrystalCluster(root.transform, GroundAt(center + right * 1.7f), "Survey Sample - Harmonic Crystal");
            CreateRootNetwork(root.transform, GroundAt(center + right * 4.3f + forward * 0.8f), right, "Survey Sample - Living Root Node");
            CreateWaterPocket(root.transform, GroundAt(center + right * 0.35f + forward * 3.15f), "Subsurface Water Lens");
            CreateBuriedRelic(root.transform, GroundAt(center - right * 2.15f + forward * 4.3f), "Optional Cache - Hollow Relic");
            CreateRift(root.transform, GroundAt(center + right * 2.9f + forward * 4.5f), "Unstable Rift Crack");
            CreateSocket(root.transform, GroundAt(center + forward * 7.1f), "Ancient Resonance Socket");
        }
        finally
        {
            Random.state = previousState;
        }

        EnsureLakeFish();
    }

    private static readonly string LakeFishRootName = "Runtime Lake Fish Markers";

    public static void EnsureLakeFish()
    {
        if (GameObject.Find(LakeFishRootName) != null)
            return;

        // Use the EXISTING fish placed in the scene (under FishQuest etc.) rather than
        // spawning synthetic capsules. Attach a ResonanceSource + visual beacon to each
        // so the scanner can detect them without disturbing their authored placement.
        var existingFish = FindExistingFishObjects();
        if (existingFish.Count == 0)
            return;

        GameObject root = new GameObject(LakeFishRootName);
        for (int i = 0; i < existingFish.Count; i++)
        {
            AttachFishScanner(existingFish[i], root.transform, i + 1);
        }
        if (root.transform.childCount == 0 && existingFish.Count == 0)
            Object.Destroy(root);
    }

    private static System.Collections.Generic.List<GameObject> FindExistingFishObjects()
    {
        var results = new System.Collections.Generic.List<GameObject>();
        var seenRoots = new System.Collections.Generic.HashSet<Transform>();

        // Common case: a "FishQuest" container holds the authored fish meshes.
        GameObject fishQuest = GameObject.Find("FishQuest");
        if (fishQuest != null)
        {
            foreach (Transform child in fishQuest.transform)
            {
                if (child == null) continue;
                string nm = child.name.ToLowerInvariant();
                if (!nm.Contains("fish")) continue;
                if (nm.Contains("shade")) continue; // skip secondary/shadow meshes
                if (child.GetComponentInChildren<Renderer>(true) == null) continue;
                if (seenRoots.Add(child)) results.Add(child.gameObject);
            }
        }

        // Fallback: scan the scene for any renderer whose name starts with "fish".
        if (results.Count == 0)
        {
            Renderer[] renderers = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null) continue;
                string nm = r.name.ToLowerInvariant();
                if (!nm.StartsWith("fish")) continue;
                if (nm.Contains("shade")) continue;

                // Walk up to the meaningful root (e.g. fish01 with mesh children).
                Transform candidate = r.transform;
                while (candidate.parent != null && candidate.parent.name.ToLowerInvariant().Contains("fish"))
                    candidate = candidate.parent;
                if (seenRoots.Add(candidate)) results.Add(candidate.gameObject);
            }
        }

        return results;
    }

    private static void AttachFishScanner(GameObject fish, Transform markerRoot, int index)
    {
        if (fish == null) return;
        if (fish.GetComponent<ResonanceSource>() != null) return; // already attached

        // Beacon pillar + surface cap parented to the fish so they move/follow with it.
        Material beaconGlow = CreateMaterial(new Color(0.55f, 1f, 0.78f), 2.6f);

        // Short, subtle beacon — sits just above the water surface.
        // The scanner / LakeFishBeacon pulses it; no need for a tall pillar.
        GameObject beacon = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        beacon.name = "Bio-Resonance Beacon";
        beacon.transform.SetParent(fish.transform, false);
        beacon.transform.localPosition = new Vector3(0f, 0.35f, 0f);
        beacon.transform.localScale    = new Vector3(0.04f, 0.30f, 0.04f);
        beacon.GetComponent<Renderer>().material = beaconGlow;
        Object.Destroy(beacon.GetComponent<Collider>());

        GameObject surfaceCap = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        surfaceCap.name = "Surface Marker";
        surfaceCap.transform.SetParent(fish.transform, false);
        surfaceCap.transform.localPosition = new Vector3(0f, 0.12f, 0f);
        surfaceCap.transform.localScale    = new Vector3(0.16f, 0.05f, 0.16f);
        surfaceCap.GetComponent<Renderer>().material = beaconGlow;
        Object.Destroy(surfaceCap.GetComponent<Collider>());

        fish.AddComponent<LakeFishBeacon>().Configure(beacon, surfaceCap);

        // ResonanceSource hooks the scanner into the existing fish — no movement override,
        // no replacement geometry; the authored Collectable + quest logic still runs.
        string displayName = $"Fish School {index}";
        fish.AddComponent<ResonanceSource>().Configure(
            ResonanceMaterialKind.FishSchool,
            displayName,
            0.85f,
            false,
            false,
            true,
            1);
    }


    private static void CreateFieldStation(Transform parent, Vector3 position, Vector3 forward)
    {
        Material dark = CreateMaterial(new Color(0.045f, 0.052f, 0.055f), 0f);
        Material metal = CreateMaterial(new Color(0.55f, 0.58f, 0.56f), 0.05f);
        Material cable = CreateMaterial(new Color(0.02f, 0.025f, 0.026f), 0f);
        Material display = CreateMaterial(new Color(0.28f, 0.95f, 1f), 1.1f);
        Material plate = CreateMaterial(new Color(0.74f, 0.68f, 0.54f), 0.15f);
        Material trace = CreateMaterial(new Color(0.36f, 0.95f, 1f), 1.4f);

        GameObject station = new GameObject("Portable Seismic Acquisition Kit");
        station.transform.SetParent(parent, true);
        station.transform.position = position;
        station.transform.rotation = Quaternion.LookRotation(forward, Vector3.up);

        CreateStationPart(station.transform, PrimitiveType.Cube, "Acquisition Case", new Vector3(0f, 0.32f, 0f), new Vector3(1.05f, 0.34f, 0.72f), Vector3.zero, dark);
        GameObject displayObject = CreateStationPart(station.transform, PrimitiveType.Cube, "Instrument Display", new Vector3(0f, 0.54f, -0.37f), new Vector3(0.72f, 0.16f, 0.025f), Vector3.zero, display);
        CreateStationPart(station.transform, PrimitiveType.Cube, "Battery Module", new Vector3(-0.67f, 0.22f, 0.06f), new Vector3(0.25f, 0.26f, 0.48f), Vector3.zero, metal);
        GameObject impactPlate = CreateStationPart(station.transform, PrimitiveType.Cylinder, "Impulse Plate", new Vector3(0f, 0.065f, -1.15f), new Vector3(0.46f, 0.035f, 0.46f), Vector3.zero, plate);
        CreateStationPart(station.transform, PrimitiveType.Cylinder, "Reference Geophone", new Vector3(0.72f, 0.18f, -0.68f), new Vector3(0.08f, 0.18f, 0.08f), Vector3.zero, display);
        LineRenderer[] traceLines = CreateShotGather(station.transform, trace);

        GameObject telemetryBeacon = CreateTripod(station.transform, metal, display);

        Vector3[] geophoneLocalPositions =
        {
            new Vector3(-1.4f, 0.16f, -1.25f),
            new Vector3(1.35f, 0.16f, -1.05f),
            new Vector3(-1.25f, 0.16f, 0.98f),
            new Vector3(1.25f, 0.16f, 0.95f)
        };

        Renderer[] geophoneRenderers = new Renderer[geophoneLocalPositions.Length];
        LineRenderer[] cableLines = new LineRenderer[geophoneLocalPositions.Length];
        Vector3 socketLocal = new Vector3(0f, 0.36f, 0.1f);
        for (int i = 0; i < geophoneLocalPositions.Length; i++)
        {
            geophoneRenderers[i] = CreateGeophone(station.transform, metal, display, geophoneLocalPositions[i], i + 1).GetComponent<Renderer>();
            cableLines[i] = CreateCable(station.transform, cable, socketLocal, geophoneLocalPositions[i] + Vector3.down * 0.04f);
        }

        ResonanceFieldStation fieldStation = station.AddComponent<ResonanceFieldStation>();
        fieldStation.Configure(
            displayObject.GetComponent<Renderer>(),
            impactPlate.GetComponent<Renderer>(),
            telemetryBeacon.GetComponent<Renderer>(),
            geophoneRenderers,
            cableLines,
            traceLines);
    }

    private static GameObject CreateTripod(Transform parent, Material metal, Material display)
    {
        CreateStationPart(parent, PrimitiveType.Cylinder, "Telemetry Mast", new Vector3(0.62f, 0.95f, 0.38f), new Vector3(0.035f, 0.72f, 0.035f), Vector3.zero, metal);
        GameObject beacon = CreateStationPart(parent, PrimitiveType.Sphere, "Telemetry Beacon", new Vector3(0.62f, 1.72f, 0.38f), new Vector3(0.14f, 0.14f, 0.14f), Vector3.zero, display);
        CreateStationPart(parent, PrimitiveType.Cylinder, "Tripod Leg A", new Vector3(0.34f, 0.52f, 0.16f), new Vector3(0.025f, 0.58f, 0.025f), new Vector3(0f, 0f, 27f), metal);
        CreateStationPart(parent, PrimitiveType.Cylinder, "Tripod Leg B", new Vector3(0.9f, 0.52f, 0.16f), new Vector3(0.025f, 0.58f, 0.025f), new Vector3(0f, 0f, -27f), metal);
        CreateStationPart(parent, PrimitiveType.Cylinder, "Tripod Leg C", new Vector3(0.62f, 0.52f, 0.68f), new Vector3(0.025f, 0.58f, 0.025f), new Vector3(27f, 0f, 0f), metal);
        return beacon;
    }

    private static GameObject CreateGeophone(Transform parent, Material metal, Material display, Vector3 localPosition, int index)
    {
        CreateStationPart(parent, PrimitiveType.Cylinder, $"Geophone Spike {index}", localPosition, new Vector3(0.055f, 0.22f, 0.055f), Vector3.zero, metal);
        return CreateStationPart(parent, PrimitiveType.Sphere, $"Geophone Head {index}", localPosition + Vector3.up * 0.25f, new Vector3(0.16f, 0.1f, 0.16f), Vector3.zero, display);
    }

    private static GameObject CreateStationPart(Transform parent, PrimitiveType type, string name, Vector3 localPosition, Vector3 localScale, Vector3 localRotation, Material material)
    {
        GameObject part = GameObject.CreatePrimitive(type);
        part.name = name;
        part.transform.SetParent(parent, false);
        part.transform.localPosition = localPosition;
        part.transform.localRotation = Quaternion.Euler(localRotation);
        part.transform.localScale = localScale;
        part.GetComponent<Renderer>().material = material;
        Object.Destroy(part.GetComponent<Collider>());
        return part;
    }

    private static LineRenderer CreateCable(Transform parent, Material material, Vector3 localStart, Vector3 localEnd)
    {
        GameObject go = new GameObject("Sensor Cable");
        go.transform.SetParent(parent, false);

        LineRenderer line = go.AddComponent<LineRenderer>();
        line.useWorldSpace = false;
        line.positionCount = 3;
        line.widthMultiplier = 0.035f;
        line.numCapVertices = 2;
        line.material = material;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;

        Vector3 midpoint = (localStart + localEnd) * 0.5f + Vector3.up * 0.035f;
        line.SetPosition(0, localStart);
        line.SetPosition(1, midpoint);
        line.SetPosition(2, localEnd);
        return line;
    }

    private static LineRenderer[] CreateShotGather(Transform parent, Material material)
    {
        LineRenderer[] traces = new LineRenderer[4];
        for (int i = 0; i < traces.Length; i++)
        {
            GameObject go = new GameObject($"Display Trace Channel {i + 1}");
            go.transform.SetParent(parent, false);

            LineRenderer line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.positionCount = 2;
            line.widthMultiplier = 0.006f;
            line.numCapVertices = 1;
            line.material = material;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;

            float rowY = 0.615f - i * 0.052f;
            line.SetPosition(0, new Vector3(-0.31f, rowY, -0.392f));
            line.SetPosition(1, new Vector3(0.31f, rowY, -0.392f));
            traces[i] = line;
        }

        return traces;
    }

    private static void CreateRock(
        Transform parent,
        Vector3 position,
        ResonanceMaterialKind kind,
        string name,
        Vector3 scale,
        bool recoverable,
        int requiredScans)
    {
        ResonanceMaterialProfile profile = ResonanceMaterialProfile.Get(kind);
        Material stoneMaterial = CreateMaterial(profile.SignalColor * 0.32f + Color.gray * 0.68f, 0f);
        Material traceMaterial = CreateMaterial(profile.SignalColor, kind == ResonanceMaterialKind.CrackedStone ? 1.2f : 0.75f);

        GameObject rock = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        rock.name = name;
        rock.transform.SetParent(parent, true);
        rock.transform.position = position + Vector3.up * (scale.y * 0.48f);
        rock.transform.localScale = scale;
        rock.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), Random.Range(-8f, 8f));
        rock.GetComponent<Renderer>().material = stoneMaterial;

        GameObject cap = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        cap.name = "Resonance Contact Plate";
        cap.transform.SetParent(rock.transform, false);
        cap.transform.localPosition = new Vector3(0f, 0.46f, 0f);
        cap.transform.localScale = new Vector3(0.32f, 0.025f, 0.32f);
        cap.GetComponent<Renderer>().material = traceMaterial;
        Object.Destroy(cap.GetComponent<Collider>());

        if (kind == ResonanceMaterialKind.CrackedStone)
        {
            CreateCrackTrace(rock.transform, traceMaterial, new Vector3(0.16f, 0.54f, 0.02f), 18f);
            CreateCrackTrace(rock.transform, traceMaterial, new Vector3(-0.18f, 0.49f, 0.08f), -32f);
        }

        rock.AddComponent<ResonanceSource>().Configure(kind, name, 1f, false, false, recoverable, requiredScans);
    }

    private static void CreateCrackTrace(Transform parent, Material material, Vector3 localPosition, float yaw)
    {
        GameObject trace = GameObject.CreatePrimitive(PrimitiveType.Cube);
        trace.name = "Glowing Fracture Trace";
        trace.transform.SetParent(parent, false);
        trace.transform.localPosition = localPosition;
        trace.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        trace.transform.localScale = new Vector3(0.04f, 0.018f, 0.42f);
        trace.GetComponent<Renderer>().material = material;
        Object.Destroy(trace.GetComponent<Collider>());
    }

    private static void CreateCrystalCluster(Transform parent, Vector3 position, string name)
    {
        Material crystal = CreateMaterial(new Color(0.35f, 1f, 0.94f), 1.9f);
        Material baseMaterial = CreateMaterial(new Color(0.2f, 0.28f, 0.31f), 0.1f);

        GameObject cluster = new GameObject(name);
        cluster.transform.SetParent(parent, true);
        cluster.transform.position = position;

        GameObject basePlate = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        basePlate.name = "Crystal Growth Plate";
        basePlate.transform.SetParent(cluster.transform, false);
        basePlate.transform.localPosition = Vector3.up * 0.08f;
        basePlate.transform.localScale = new Vector3(0.92f, 0.08f, 0.92f);
        basePlate.GetComponent<Renderer>().material = baseMaterial;
        Object.Destroy(basePlate.GetComponent<Collider>());

        CreateCrystalShard(cluster.transform, crystal, new Vector3(0f, 0.72f, 0f), new Vector3(0.22f, 1.35f, 0.22f), new Vector3(-8f, 18f, 4f));
        CreateCrystalShard(cluster.transform, crystal, new Vector3(0.34f, 0.52f, 0.12f), new Vector3(0.16f, 0.95f, 0.16f), new Vector3(12f, -24f, -7f));
        CreateCrystalShard(cluster.transform, crystal, new Vector3(-0.3f, 0.46f, -0.16f), new Vector3(0.14f, 0.82f, 0.14f), new Vector3(-5f, 42f, 10f));
        CreateCrystalShard(cluster.transform, crystal, new Vector3(0.02f, 0.34f, -0.38f), new Vector3(0.13f, 0.62f, 0.13f), new Vector3(18f, 70f, -12f));

        cluster.AddComponent<ResonanceSource>().Configure(ResonanceMaterialKind.RichCrystal, name, 1.18f, false, false, true, 2);
    }

    private static void CreateCrystalShard(Transform parent, Material material, Vector3 localPosition, Vector3 localScale, Vector3 rotation)
    {
        GameObject shard = GameObject.CreatePrimitive(PrimitiveType.Cube);
        shard.name = "Harmonic Crystal Shard";
        shard.transform.SetParent(parent, false);
        shard.transform.localPosition = localPosition;
        shard.transform.localRotation = Quaternion.Euler(rotation);
        shard.transform.localScale = localScale;
        shard.GetComponent<Renderer>().material = material;
        Object.Destroy(shard.GetComponent<Collider>());
    }

    private static void CreateRootNetwork(Transform parent, Vector3 position, Vector3 direction, string name)
    {
        Material bark = CreateMaterial(new Color(0.16f, 0.28f, 0.13f), 0.05f);
        Material node = CreateMaterial(new Color(0.38f, 1f, 0.58f), 1.15f);

        GameObject network = new GameObject(name);
        network.transform.SetParent(parent, true);
        network.transform.position = position;

        Vector3 dir = direction.normalized;
        Vector3 branchA = Quaternion.Euler(0f, 34f, 0f) * dir;
        Vector3 branchB = Quaternion.Euler(0f, -42f, 0f) * dir;

        CreateRootSegment(network.transform, bark, Vector3.zero, dir, 2.7f, 0.18f);
        CreateRootSegment(network.transform, bark, dir * 0.45f + branchA * 0.28f, branchA, 1.25f, 0.12f);
        CreateRootSegment(network.transform, bark, -dir * 0.34f + branchB * 0.24f, branchB, 1.05f, 0.1f);
        CreateRootNode(network.transform, node, dir * 1.45f + Vector3.up * 0.2f, 0.28f);
        CreateRootNode(network.transform, node, branchA * 0.95f + Vector3.up * 0.18f, 0.2f);
        CreateRootNode(network.transform, node, branchB * 0.78f + Vector3.up * 0.16f, 0.18f);

        network.AddComponent<ResonanceSource>().Configure(ResonanceMaterialKind.LivingRoot, name, 0.95f, false, false, true, 2);
    }

    private static void CreateRootSegment(Transform parent, Material material, Vector3 localCenter, Vector3 direction, float length, float radius)
    {
        GameObject segment = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        segment.name = "Root Conduit";
        segment.transform.SetParent(parent, false);
        segment.transform.localPosition = localCenter + Vector3.up * radius;
        segment.transform.localScale = new Vector3(radius, length * 0.5f, radius);
        segment.transform.localRotation = Quaternion.LookRotation(direction, Vector3.up) * Quaternion.Euler(0f, 0f, 90f);
        segment.GetComponent<Renderer>().material = material;
        Object.Destroy(segment.GetComponent<Collider>());
    }

    private static void CreateRootNode(Transform parent, Material material, Vector3 localPosition, float size)
    {
        GameObject node = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        node.name = "Bio-Seismic Node";
        node.transform.SetParent(parent, false);
        node.transform.localPosition = localPosition;
        node.transform.localScale = new Vector3(size, size, size);
        node.GetComponent<Renderer>().material = material;
        Object.Destroy(node.GetComponent<Collider>());
    }

    private static void CreateBuriedRelic(Transform parent, Vector3 position, string name)
    {
        Material relicMaterial = CreateMaterial(new Color(0.5f, 0.35f, 0.85f), 0.85f);
        Material moundMaterial = CreateMaterial(new Color(0.31f, 0.28f, 0.2f), 0f);

        GameObject mound = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        mound.name = "Subtle Soil Mound";
        mound.transform.SetParent(parent, true);
        mound.transform.position = position + Vector3.up * 0.06f;
        mound.transform.localScale = new Vector3(1.45f, 0.12f, 1.15f);
        mound.GetComponent<Renderer>().material = moundMaterial;
        Object.Destroy(mound.GetComponent<Collider>());

        GameObject relic = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        relic.name = name;
        relic.transform.SetParent(parent, true);
        relic.transform.position = position + Vector3.up * 0.42f;
        relic.transform.localScale = new Vector3(0.75f, 0.58f, 0.75f);
        relic.GetComponent<Renderer>().material = relicMaterial;

        GameObject handle = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        handle.name = "Relic Echo Lens";
        handle.transform.SetParent(relic.transform, false);
        handle.transform.localPosition = new Vector3(0f, 0.55f, 0f);
        handle.transform.localScale = new Vector3(0.28f, 0.035f, 0.28f);
        handle.GetComponent<Renderer>().material = relicMaterial;
        Object.Destroy(handle.GetComponent<Collider>());

        relic.AddComponent<ResonanceSource>().Configure(ResonanceMaterialKind.HollowRelic, name, 1.08f, true, true, true, 1);
    }

    private static void CreateWaterPocket(Transform parent, Vector3 position, string name)
    {
        Material wetSoil = CreateMaterial(new Color(0.07f, 0.16f, 0.19f), 0.05f);
        Material waterSignal = CreateMaterial(new Color(0.12f, 0.54f, 1f), 1.1f);

        GameObject pocket = new GameObject(name);
        pocket.transform.SetParent(parent, true);
        pocket.transform.position = position + Vector3.up * 0.02f;

        GameObject wetPatch = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        wetPatch.name = "Hydrated Soil Signature";
        wetPatch.transform.SetParent(pocket.transform, false);
        wetPatch.transform.localPosition = Vector3.up * 0.022f;
        wetPatch.transform.localScale = new Vector3(1.9f, 0.014f, 1.28f);
        wetPatch.GetComponent<Renderer>().material = wetSoil;
        Object.Destroy(wetPatch.GetComponent<Collider>());

        GameObject lens = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        lens.name = "Subsurface Saturation Lens";
        lens.transform.SetParent(pocket.transform, false);
        lens.transform.localPosition = Vector3.down * 0.58f;
        lens.transform.localScale = new Vector3(1.9f, 0.38f, 1.25f);
        lens.GetComponent<Renderer>().material = waterSignal;
        Object.Destroy(lens.GetComponent<Collider>());

        GameObject probeLine = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        probeLine.name = "Moisture Refraction Marker";
        probeLine.transform.SetParent(pocket.transform, false);
        probeLine.transform.localPosition = new Vector3(0.42f, 0.12f, -0.2f);
        probeLine.transform.localScale = new Vector3(0.035f, 0.34f, 0.035f);
        probeLine.GetComponent<Renderer>().material = waterSignal;
        Object.Destroy(probeLine.GetComponent<Collider>());

        pocket.AddComponent<ResonanceSource>().Configure(ResonanceMaterialKind.WaterPocket, name, 0.86f, true, true, false, 1);
    }

    private static void CreateRift(Transform parent, Vector3 position, string name)
    {
        Material riftMaterial = CreateMaterial(new Color(1f, 0.18f, 0.78f), 1.6f);
        Material darkMaterial = CreateMaterial(new Color(0.05f, 0.02f, 0.07f), 0.4f);

        GameObject rift = new GameObject(name);
        rift.transform.SetParent(parent, true);
        rift.transform.position = position;
        rift.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);

        CreateRiftTrace(rift.transform, darkMaterial, Vector3.up * 0.018f, new Vector3(2.7f, 0.028f, 0.18f), 0f);
        CreateRiftTrace(rift.transform, riftMaterial, new Vector3(0.18f, 0.04f, 0.03f), new Vector3(2.1f, 0.035f, 0.06f), 2f);
        CreateRiftTrace(rift.transform, riftMaterial, new Vector3(-0.44f, 0.045f, -0.14f), new Vector3(0.9f, 0.035f, 0.05f), -24f);
        CreateRiftTrace(rift.transform, riftMaterial, new Vector3(0.6f, 0.045f, 0.17f), new Vector3(0.8f, 0.035f, 0.05f), 28f);

        rift.AddComponent<ResonanceSource>().Configure(ResonanceMaterialKind.UnstableRift, name, 1.2f);
    }

    private static void CreateRiftTrace(Transform parent, Material material, Vector3 localPosition, Vector3 localScale, float yaw)
    {
        GameObject trace = GameObject.CreatePrimitive(PrimitiveType.Cube);
        trace.name = "Rift Trace";
        trace.transform.SetParent(parent, false);
        trace.transform.localPosition = localPosition;
        trace.transform.localScale = localScale;
        trace.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        trace.GetComponent<Renderer>().material = material;
        Object.Destroy(trace.GetComponent<Collider>());
    }

    private static void CreateSocket(Transform parent, Vector3 position, string name)
    {
        Material stone = CreateMaterial(new Color(0.32f, 0.31f, 0.29f), 0.05f);
        Material conductor = CreateMaterial(new Color(0.58f, 0.48f, 0.32f), 0.15f);
        Material glow = CreateMaterial(new Color(0.3f, 0.85f, 1f), 1.25f);

        GameObject socket = new GameObject(name);
        socket.transform.SetParent(parent, true);
        socket.transform.position = position;

        GameObject basePlate = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        basePlate.name = "Socket Base";
        basePlate.transform.SetParent(socket.transform, false);
        basePlate.transform.localPosition = Vector3.up * 0.18f;
        basePlate.transform.localScale = new Vector3(1.2f, 0.18f, 1.2f);
        basePlate.GetComponent<Renderer>().material = stone;

        GameObject inner = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        inner.name = "Receiver Well";
        inner.transform.SetParent(socket.transform, false);
        inner.transform.localPosition = Vector3.up * 0.42f;
        inner.transform.localScale = new Vector3(0.58f, 0.055f, 0.58f);
        inner.GetComponent<Renderer>().material = conductor;
        Object.Destroy(inner.GetComponent<Collider>());

        GameObject core = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        core.name = "Socket Resonance Core";
        core.transform.SetParent(socket.transform, false);
        core.transform.localPosition = Vector3.up * 0.62f;
        core.transform.localScale = new Vector3(0.3f, 0.3f, 0.3f);
        core.GetComponent<Renderer>().material = glow;
        Object.Destroy(core.GetComponent<Collider>());

        CreateSocketPylon(socket.transform, conductor, glow, new Vector3(0.8f, 0.42f, 0f), 90f);
        CreateSocketPylon(socket.transform, conductor, glow, new Vector3(-0.8f, 0.42f, 0f), -90f);
        CreateSocketPylon(socket.transform, conductor, glow, new Vector3(0f, 0.42f, 0.8f), 0f);
        CreateSocketPylon(socket.transform, conductor, glow, new Vector3(0f, 0.42f, -0.8f), 180f);

        socket.AddComponent<ResonanceSocket>();
    }

    private static void CreateSocketPylon(Transform parent, Material conductor, Material glow, Vector3 localPosition, float yaw)
    {
        GameObject pylon = GameObject.CreatePrimitive(PrimitiveType.Cube);
        pylon.name = "Tuned Receiver Pylon";
        pylon.transform.SetParent(parent, false);
        pylon.transform.localPosition = localPosition;
        pylon.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        pylon.transform.localScale = new Vector3(0.12f, 0.5f, 0.22f);
        pylon.GetComponent<Renderer>().material = conductor;
        Object.Destroy(pylon.GetComponent<Collider>());

        GameObject diode = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        diode.name = "Receiver Diode";
        diode.transform.SetParent(pylon.transform, false);
        diode.transform.localPosition = new Vector3(0f, 0.58f, 0f);
        diode.transform.localScale = new Vector3(0.48f, 0.16f, 0.48f);
        diode.GetComponent<Renderer>().material = glow;
        Object.Destroy(diode.GetComponent<Collider>());
    }

    private static Vector3 GroundAt(Vector3 position)
    {
        Vector3 start = position + Vector3.up * 40f;
        if (Physics.Raycast(start, Vector3.down, out RaycastHit hit, 100f, ~0, QueryTriggerInteraction.Ignore))
            return hit.point;

        return position;
    }

    private static Material CreateMaterial(Color color, float emission)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null)
            shader = Shader.Find("Standard");

        Material material = new Material(shader);
        material.color = color;
        material.SetColor("_BaseColor", color);

        if (emission > 0f)
        {
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", color * emission);
        }

        return material;
    }
}
