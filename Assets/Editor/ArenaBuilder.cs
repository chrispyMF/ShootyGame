using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Lays out the TestArena: enlarges the floor and walls, builds varied terrain
/// (a central plateau, watchtowers, hills, a crate yard, ruins, trenches and rocks)
/// and scatters enemies of three classes (Sniper, Rifleman, Shotgunner) with EnemyAI across it.
///
/// Run from the menu: ShootyGame > Rebuild Arena. It replaces the "Terrain" and
/// "Enemies" groups under "Arena" each time, so it is safe to re-run after tweaking
/// the numbers below. Change <see cref="Seed"/> for a different random scatter.
/// </summary>
public static class ArenaBuilder
{
    private const string ScenePath = "Assets/Scenes/TestArena.unity";
    private const string MaterialFolder = "Assets/Materials/Terrain";

    private const int Seed = 1337;
    private const float HalfSize = 40f;      // arena is 80 x 80 m
    private const float WallHeight = 4f;
    private const int RandomEnemyCount = 16;
    private const int RandomRockCount = 22;

    private static readonly Vector3 PlayerSpawn = new Vector3(0f, 1f, -30f);
    private const float SpawnSafeRadius = 20f; // keep enemies and clutter away from the player (so you don't respawn under fire)

    private static Transform terrainRoot;
    private static Transform enemiesRoot;
    private static readonly List<Rect> occupied = new List<Rect>();
    private static readonly List<Vector3> enemyPositions = new List<Vector3>();
    private static System.Random rng;

    private static Material ground, wall, rock, grass, wood, concrete, metal;
    private static Material enemyRifleman, enemySniper, enemyShotgunner, tracer;

    [MenuItem("ShootyGame/Rebuild Arena")]
    public static void RebuildFromMenu()
    {
        if (EditorSceneManager.GetActiveScene().path != ScenePath)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(ScenePath);
        }
        Build();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
    }

    /// <summary>Batch-mode entry point: opens the scene, builds it and saves.</summary>
    public static void BuildAndSave()
    {
        var scene = EditorSceneManager.OpenScene(ScenePath);
        Build();
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
    }

    private static void Build()
    {
        rng = new System.Random(Seed);
        occupied.Clear();
        enemyPositions.Clear();
        LoadMaterials();

        var arena = GameObject.Find("Arena");
        if (arena == null) { Debug.LogError("ArenaBuilder: no 'Arena' object in scene."); return; }

        // Clear previous output (and the original hand-placed enemy).
        foreach (string name in new[] { "Terrain", "Enemies" })
        {
            var old = arena.transform.Find(name);
            if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
        }
        foreach (var e in GameObject.FindGameObjectsWithTag("Enemy")) Undo.DestroyObjectImmediate(e);

        ResizeFloorAndWalls(arena.transform);
        var player = GameObject.FindGameObjectWithTag("Player");
        if (player != null)
        {
            Undo.RecordObject(player.transform, "Move player");
            player.transform.SetPositionAndRotation(PlayerSpawn, Quaternion.identity);
            if (player.GetComponent<PlayerHealth>() == null) Undo.AddComponent<PlayerHealth>(player);
        }

        terrainRoot = NewGroup("Terrain", arena.transform);
        enemiesRoot = NewGroup("Enemies", arena.transform);

        BuildCentralPlateau();
        BuildStairTower(new Vector3(28f, 0f, 28f));
        BuildRampTower(new Vector3(-29f, 0f, -26f));
        BuildHills();
        BuildCrateYard(new Vector3(24f, 0f, -22f));
        BuildRuins(new Vector3(-26f, 0f, -2f));
        BuildTrenches();
        BuildBridge();
        ScatterRocks();

        Physics.SyncTransforms();
        PlaceAuthoredEnemies();
        ScatterEnemies();

        Debug.Log($"ArenaBuilder: built {terrainRoot.childCount} terrain features and {enemiesRoot.childCount} enemies.");
    }

    // ---------------------------------------------------------------- floor & walls

    private static void ResizeFloorAndWalls(Transform arena)
    {
        var floor = arena.Find("Ground");
        if (floor != null)
        {
            Undo.RecordObject(floor, "Resize ground");
            floor.localScale = new Vector3(HalfSize / 5f, 1f, HalfSize / 5f); // Plane is 10 m
            floor.GetComponent<Renderer>().sharedMaterial = ground;
        }

        float len = HalfSize * 2f + 2f;
        SetWall(arena.Find("Wall_North"), new Vector3(0, WallHeight / 2, HalfSize + 0.5f), new Vector3(len, WallHeight, 1));
        SetWall(arena.Find("Wall_South"), new Vector3(0, WallHeight / 2, -HalfSize - 0.5f), new Vector3(len, WallHeight, 1));
        SetWall(arena.Find("Wall_East"), new Vector3(HalfSize + 0.5f, WallHeight / 2, 0), new Vector3(1, WallHeight, HalfSize * 2));
        SetWall(arena.Find("Wall_West"), new Vector3(-HalfSize - 0.5f, WallHeight / 2, 0), new Vector3(1, WallHeight, HalfSize * 2));
    }

    private static void SetWall(Transform w, Vector3 pos, Vector3 scale)
    {
        if (w == null) return;
        Undo.RecordObject(w, "Resize wall");
        w.localPosition = pos;
        w.localScale = scale;
    }

    // ---------------------------------------------------------------- terrain features

    private static void BuildCentralPlateau()
    {
        var g = NewGroup("CentralPlateau", terrainRoot);
        const float h = 2.5f;
        Box(g, "Top", new Vector3(0, h / 2, 6), new Vector3(12, h, 12), concrete);
        Ramp(g, "Ramp_South", new Vector3(0, 0, -8), new Vector3(0, h, 0), 5f, concrete);
        Ramp(g, "Ramp_North", new Vector3(0, 0, 20), new Vector3(0, h, 12), 5f, concrete);
        // Waist-high cover on top.
        Box(g, "Cover_W", new Vector3(-3.5f, h + 0.6f, 6), new Vector3(1.2f, 1.2f, 4), metal);
        Box(g, "Cover_E", new Vector3(3.5f, h + 0.6f, 6), new Vector3(1.2f, 1.2f, 4), metal);
        Reserve(new Vector3(0, 0, 6), 13f, 30f);
    }

    private static void BuildStairTower(Vector3 c)
    {
        var g = NewGroup("StairTower", terrainRoot);
        const float h = 5f, size = 6f;
        Platform(g, c, h, size, new Vector2(-1, 0)); // parapet on the west edge

        // Stairs running south off the platform, steps low enough for the CharacterController.
        const float stepH = 0.25f, stepD = 0.45f;
        int steps = Mathf.RoundToInt(h / stepH);
        float startZ = c.z - size / 2;
        for (int i = 0; i < steps; i++)
        {
            float top = h - i * stepH;
            float z = startZ - stepD * (i + 0.5f);
            Box(g, $"Step_{i:00}", new Vector3(c.x, top / 2, z), new Vector3(3f, top, stepD), concrete);
        }
        Reserve(c, size + 2, size + 2);
        Reserve(new Vector3(c.x, 0, startZ - steps * stepD / 2), 4f, steps * stepD);
    }

    private static void BuildRampTower(Vector3 c)
    {
        var g = NewGroup("RampTower", terrainRoot);
        const float h = 4f, size = 6f;
        Platform(g, c, h, size, new Vector2(0, 1)); // parapet on the north edge
        // Long ramp heading east off the platform.
        var top = new Vector3(c.x + size / 2, h, c.z);
        Ramp(g, "Ramp", top + new Vector3(10f, -h, 0), top, 3.5f, wood);
        Reserve(c, size + 2, size + 2);
        Reserve(new Vector3(c.x + size / 2 + 5f, 0, c.z), 11f, 5f);
    }

    /// <summary>A raised square deck on four legs, with low parapets on the given sides.</summary>
    private static void Platform(Transform g, Vector3 c, float h, float size, params Vector2[] parapetSides)
    {
        Box(g, "Deck", new Vector3(c.x, h - 0.25f, c.z), new Vector3(size, 0.5f, size), metal);
        float o = size / 2 - 0.4f;
        foreach (var (x, z) in new[] { (-o, -o), (o, -o), (-o, o), (o, o) })
            Box(g, "Leg", new Vector3(c.x + x, (h - 0.5f) / 2, c.z + z), new Vector3(0.6f, h - 0.5f, 0.6f), metal);
        foreach (var side in parapetSides)
        {
            var offset = new Vector3(side.x, 0, side.y) * (size / 2 - 0.15f);
            var scale = side.x != 0 ? new Vector3(0.3f, 0.8f, size) : new Vector3(size, 0.8f, 0.3f);
            Box(g, "Parapet", new Vector3(c.x, h + 0.4f, c.z) + offset, scale, metal);
        }
    }

    private static void BuildHills()
    {
        var g = NewGroup("Hills", terrainRoot);
        // Ellipsoids sunk into the floor. Keep peak <= smallest radius / 5 so the
        // edge slope stays around 35 degrees (CharacterController limit is 45).
        Hill(g, new Vector3(-26f, 0, 26f), 10f, 9f, 1.8f);
        Hill(g, new Vector3(-16f, 0, 31f), 7f, 6f, 1.2f);
        Hill(g, new Vector3(-32f, 0, 17f), 6f, 6f, 1.2f);
        Hill(g, new Vector3(12f, 0, 30f), 7f, 6f, 1.2f);
    }

    private static void BuildCrateYard(Vector3 c)
    {
        var g = NewGroup("CrateYard", terrainRoot);
        for (int i = 0; i < 9; i++)
        {
            var pos = c + new Vector3(Range(-8f, 8f), 0, Range(-7f, 7f));
            int stack = rng.Next(1, 4);
            float y = 0f;
            for (int s = 0; s < stack; s++)
            {
                float size = Range(1.0f, 1.6f) * (s == 0 ? 1f : 0.8f);
                var p = pos + new Vector3(Range(-0.2f, 0.2f), y + size / 2, Range(-0.2f, 0.2f));
                Box(g, "Crate", p, Vector3.one * size, wood, Range(0f, 30f));
                y += size;
            }
        }
        // A shipping container to break line of sight.
        Box(g, "Container", c + new Vector3(0, 1.3f, 9.5f), new Vector3(10f, 2.6f, 2.6f), metal, 8f);
        Reserve(c, 18f, 22f);
    }

    private static void BuildRuins(Vector3 c)
    {
        var g = NewGroup("Ruins", terrainRoot);
        // Broken L-shaped walls with gaps.
        Box(g, "Wall", c + new Vector3(-4, 1.25f, 4), new Vector3(6, 2.5f, 0.6f), rock);
        Box(g, "Wall", c + new Vector3(3, 0.75f, 4), new Vector3(4, 1.5f, 0.6f), rock);
        Box(g, "Wall", c + new Vector3(5, 1.0f, -1), new Vector3(0.6f, 2f, 7), rock);
        Box(g, "Wall", c + new Vector3(-6.5f, 0.6f, -3), new Vector3(0.6f, 1.2f, 5), rock);
        Box(g, "Wall", c + new Vector3(-1, 0.5f, -5), new Vector3(5, 1f, 0.6f), rock);
        // Pillars of uneven height, one toppled.
        for (int i = 0; i < 5; i++)
        {
            float h = Range(1.5f, 4.5f);
            var p = c + new Vector3(-4 + i * 2.2f, h / 2, Range(-0.5f, 1.5f));
            Cylinder(g, "Pillar", p, new Vector3(0.9f, h / 2, 0.9f), concrete);
        }
        var fallen = Cylinder(g, "FallenPillar", c + new Vector3(1, 0.45f, -2.5f), new Vector3(0.9f, 2f, 0.9f), concrete);
        fallen.transform.rotation = Quaternion.Euler(0, 35, 90);
        Reserve(c, 16f, 13f);
    }

    private static void BuildTrenches()
    {
        var g = NewGroup("Trenches", terrainRoot);
        // Two parallel berms forming a covered lane on the east side.
        Box(g, "Berm", new Vector3(16f, 0.7f, 6f), new Vector3(1.5f, 1.4f, 16f), grass);
        Box(g, "Berm", new Vector3(21f, 0.7f, 6f), new Vector3(1.5f, 1.4f, 16f), grass);
        Reserve(new Vector3(18.5f, 0, 6f), 8f, 17f);
        // Low sandbag lines in the southern approach.
        Box(g, "Sandbags", new Vector3(-10f, 0.5f, -16f), new Vector3(6f, 1f, 1f), wood, 10f);
        Box(g, "Sandbags", new Vector3(10f, 0.5f, -14f), new Vector3(6f, 1f, 1f), wood, -12f);
        Box(g, "Sandbags", new Vector3(0f, 0.5f, -20f), new Vector3(5f, 1f, 1f), wood);
        Reserve(new Vector3(-10f, 0, -16f), 7f, 3f);
        Reserve(new Vector3(10f, 0, -14f), 7f, 3f);
        Reserve(new Vector3(0f, 0, -20f), 6f, 2f);
    }

    private static void BuildBridge()
    {
        // Catwalk from the plateau's west edge out to a pillar perch.
        var g = NewGroup("Catwalk", terrainRoot);
        const float h = 2.5f;
        Box(g, "Walkway", new Vector3(-12f, h - 0.15f, 6f), new Vector3(12f, 0.3f, 2f), metal);
        Box(g, "Support", new Vector3(-12f, (h - 0.3f) / 2, 6f), new Vector3(0.6f, h - 0.3f, 0.6f), metal);
        Box(g, "Perch", new Vector3(-19f, h / 2, 6f), new Vector3(3f, h, 3f), concrete);
        Reserve(new Vector3(-13f, 0, 6f), 16f, 4f);
    }

    private static void ScatterRocks()
    {
        var g = NewGroup("Rocks", terrainRoot);
        int placed = 0, tries = 0;
        while (placed < RandomRockCount && tries++ < 500)
        {
            var p = new Vector3(Range(-HalfSize + 3, HalfSize - 3), 0, Range(-HalfSize + 3, HalfSize - 3));
            var size = new Vector3(Range(0.8f, 2.6f), Range(0.6f, 1.8f), Range(0.8f, 2.6f));
            if (IsBlocked(p, Mathf.Max(size.x, size.z) + 1.5f)) continue;
            if (Flat(p - PlayerSpawn).magnitude < 6f) continue;
            var r = Box(g, "Rock", p + Vector3.up * (size.y / 2 - 0.15f), size, rock, Range(0f, 360f));
            r.transform.rotation *= Quaternion.Euler(Range(-8f, 8f), 0, Range(-8f, 8f));
            Reserve(p, size.x + 1, size.z + 1);
            placed++;
        }
    }

    // ---------------------------------------------------------------- enemies

    private static void PlaceAuthoredEnemies()
    {
        // Vantage points that reward clearing the terrain.
        SpawnOnSurface(new Vector3(-2f, 0, 8f), EnemyClass.Shotgunner);   // plateau top
        SpawnOnSurface(new Vector3(2f, 0, 3f), EnemyClass.Rifleman);
        SpawnOnSurface(new Vector3(28f, 0, 29f), EnemyClass.Sniper);  // stair tower
        SpawnOnSurface(new Vector3(26.5f, 0, 26.5f), EnemyClass.Rifleman);
        SpawnOnSurface(new Vector3(-29f, 0, -25f), EnemyClass.Sniper); // ramp tower
        SpawnOnSurface(new Vector3(-19f, 0, 6f), EnemyClass.Rifleman);  // catwalk perch
        SpawnOnSurface(new Vector3(-26f, 0, 26f), EnemyClass.Shotgunner); // big hill
        SpawnOnSurface(new Vector3(18.5f, 0, 9f), EnemyClass.Rifleman); // trench lane
        SpawnOnSurface(new Vector3(18.5f, 0, 1f), EnemyClass.Sniper);
        SpawnOnSurface(new Vector3(24f, 0, -9f), EnemyClass.Shotgunner);   // behind container
        SpawnOnSurface(new Vector3(-28.5f, 0, -4.5f), EnemyClass.Rifleman); // inside ruins
    }

    private static void ScatterEnemies()
    {
        int placed = 0, tries = 0;
        while (placed < RandomEnemyCount && tries++ < 1000)
        {
            var p = new Vector3(Range(-HalfSize + 2, HalfSize - 2), 0, Range(-HalfSize + 2, HalfSize - 2));
            double roll = rng.NextDouble();
            var type = roll < 0.6 ? EnemyClass.Rifleman : roll < 0.85 ? EnemyClass.Sniper : EnemyClass.Shotgunner;
            if (SpawnOnSurface(p, type)) placed++;
        }
    }

    private static bool SpawnOnSurface(Vector3 xz, EnemyClass type)
    {
        if (Flat(xz - PlayerSpawn).magnitude < SpawnSafeRadius) return false;
        foreach (var other in enemyPositions)
            if (Flat(xz - other).magnitude < 3.5f) return false;

        var origin = new Vector3(xz.x, 50f, xz.z);
        if (!Physics.Raycast(origin, Vector3.down, out var hit, 100f, ~0, QueryTriggerInteraction.Ignore)) return false;
        if (hit.normal.y < 0.85f || hit.collider.GetComponentInParent<EnemyHealth>() != null) return false;

        float scale; float hp; Material mat;
        switch (type)
        {
            case EnemyClass.Sniper: scale = 0.85f; hp = 60f; mat = enemySniper; break;
            case EnemyClass.Shotgunner: scale = 1.3f; hp = 200f; mat = enemyShotgunner; break;
            default: scale = 1f; hp = 100f; mat = enemyRifleman; break;
        }

        // Make sure the capsule fits (nothing overhead, e.g. under the catwalk).
        float height = 2f * scale, radius = 0.5f * scale;
        var bottom = hit.point + Vector3.up * (radius + 0.05f);
        var top = hit.point + Vector3.up * (height - radius);
        if (Physics.CheckCapsule(bottom, top, radius * 0.95f, ~0, QueryTriggerInteraction.Ignore)) return false;

        var go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        go.name = $"Enemy_{type}_{enemiesRoot.childCount + 1:00}";
        go.tag = "Enemy";
        go.transform.SetParent(enemiesRoot, false);
        go.transform.position = hit.point + Vector3.up * scale;
        go.transform.localScale = Vector3.one * scale;
        // Face roughly toward the arena centre so they read as "on guard".
        var look = Flat(-hit.point);
        if (look.sqrMagnitude > 0.01f) go.transform.rotation = Quaternion.LookRotation(look);
        go.GetComponent<Renderer>().sharedMaterial = mat;

        var health = go.AddComponent<EnemyHealth>();
        var so = new SerializedObject(health);
        so.FindProperty("maxHealth").floatValue = hp;
        so.ApplyModifiedPropertiesWithoutUndo();

        var ai = go.AddComponent<EnemyAI>();
        var aiSo = new SerializedObject(ai);
        aiSo.FindProperty("enemyClass").enumValueIndex = (int)type;
        aiSo.FindProperty("tracerMaterial").objectReferenceValue = tracer;
        aiSo.ApplyModifiedPropertiesWithoutUndo();

        Undo.RegisterCreatedObjectUndo(go, "Spawn enemy");
        enemyPositions.Add(hit.point);
        Physics.SyncTransforms();
        return true;
    }

    // ---------------------------------------------------------------- primitives

    private static GameObject Box(Transform parent, string name, Vector3 pos, Vector3 size, Material mat, float yaw = 0f)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Setup(go, parent, name, mat);
        go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0));
        go.transform.localScale = size;
        return go;
    }

    private static GameObject Cylinder(Transform parent, string name, Vector3 pos, Vector3 scale, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Setup(go, parent, name, mat);
        go.transform.position = pos;
        go.transform.localScale = scale;
        return go;
    }

    /// <summary>A slab sloping from <paramref name="low"/> (on the floor) up to <paramref name="high"/>.</summary>
    private static GameObject Ramp(Transform parent, string name, Vector3 low, Vector3 high, float width, Material mat)
    {
        const float thickness = 0.4f;
        var dir = high - low;
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Setup(go, parent, name, mat);
        var rot = Quaternion.LookRotation(dir.normalized, Vector3.up);
        // Sink the slab by half its thickness so the top surface runs exactly low -> high.
        var up = rot * Vector3.up;
        go.transform.SetPositionAndRotation((low + high) / 2 - up * (thickness / 2), rot);
        go.transform.localScale = new Vector3(width, thickness, dir.magnitude + 0.6f);
        return go;
    }

    private static void Hill(Transform parent, Vector3 c, float radiusX, float radiusZ, float peak)
    {
        // An ellipsoid whose centre is buried. Edge slope ~= 3.3 * peak / radius,
        // minimised when the vertical radius is about 2.5x the peak height.
        float ry = peak * 2.5f;
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Object.DestroyImmediate(go.GetComponent<SphereCollider>()); // can't scale non-uniformly
        Setup(go, parent, "Hill", grass);
        go.AddComponent<MeshCollider>().sharedMesh = go.GetComponent<MeshFilter>().sharedMesh;
        go.transform.position = new Vector3(c.x, peak - ry, c.z);
        go.transform.localScale = new Vector3(radiusX * 2, ry * 2, radiusZ * 2);
        Reserve(c, radiusX * 2, radiusZ * 2);
    }

    private static void Setup(GameObject go, Transform parent, string name, Material mat)
    {
        go.name = name;
        go.transform.SetParent(parent, false);
        go.GetComponent<Renderer>().sharedMaterial = mat;
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic |
            StaticEditorFlags.ContributeGI | StaticEditorFlags.OccluderStatic);
    }

    private static Transform NewGroup(string name, Transform parent)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        Undo.RegisterCreatedObjectUndo(go, "Create " + name);
        return go.transform;
    }

    // ---------------------------------------------------------------- helpers

    private static void Reserve(Vector3 c, float w, float d) =>
        occupied.Add(new Rect(c.x - w / 2, c.z - d / 2, w, d));

    private static bool IsBlocked(Vector3 p, float size)
    {
        var r = new Rect(p.x - size / 2, p.z - size / 2, size, size);
        foreach (var o in occupied) if (o.Overlaps(r)) return true;
        return false;
    }

    private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

    private static float Range(float min, float max) => min + (float)rng.NextDouble() * (max - min);

    private static void LoadMaterials()
    {
        ground = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Arena_Ground.mat");
        wall = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Arena_Wall.mat");
        tracer = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Tracer.mat");

        if (!AssetDatabase.IsValidFolder(MaterialFolder))
            AssetDatabase.CreateFolder("Assets/Materials", "Terrain");

        rock = GetOrCreate($"{MaterialFolder}/Rock.mat", new Color(0.45f, 0.41f, 0.37f), 0.15f);
        grass = GetOrCreate($"{MaterialFolder}/Grass.mat", new Color(0.33f, 0.52f, 0.28f), 0.1f);
        wood = GetOrCreate($"{MaterialFolder}/Wood.mat", new Color(0.55f, 0.38f, 0.22f), 0.2f);
        concrete = GetOrCreate($"{MaterialFolder}/Concrete.mat", new Color(0.68f, 0.67f, 0.63f), 0.25f);
        metal = GetOrCreate($"{MaterialFolder}/Metal.mat", new Color(0.3f, 0.34f, 0.38f), 0.6f, 0.7f);
        // Color-coded by class (EnemyAI also applies these colors at runtime).
        enemySniper = ClassMaterial(EnemyClass.Sniper);
        enemyRifleman = ClassMaterial(EnemyClass.Rifleman);
        enemyShotgunner = ClassMaterial(EnemyClass.Shotgunner);
    }

    private static Material ClassMaterial(EnemyClass cls)
    {
        var m = GetOrCreate($"Assets/Materials/Enemy_{cls}.mat", EnemyClassStats.For(cls).Color, 0.4f);
        m.SetColor("_BaseColor", EnemyClassStats.For(cls).Color);
        if (m.HasProperty("_Color")) m.SetColor("_Color", EnemyClassStats.For(cls).Color);
        EditorUtility.SetDirty(m);
        return m;
    }

    private static Material GetOrCreate(string path, Color color, float smoothness, float metallic = 0f)
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null) return m;
        m = new Material(wall); // copy the project's URP Lit setup
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Smoothness", smoothness);
        m.SetFloat("_Metallic", metallic);
        AssetDatabase.CreateAsset(m, path);
        return m;
    }
}
