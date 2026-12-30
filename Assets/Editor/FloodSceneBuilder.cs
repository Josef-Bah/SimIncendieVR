using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

/// <summary>
/// Tools > Flood > 1 - Build Flood Scene
/// Builds the whole flooded-office level (architecture, furniture from the Office pack, characters, gameplay
/// objects, UI, lighting, NavMesh) and saves it as Assets/Scenes/Flood_Demo.unity.
/// It can be run again at any time (for example after importing new character packs).
/// </summary>
public static class FloodSceneBuilder
{
    const string OfficeDir = "Assets/nappin/OfficeEssentialsPack/Prefabs/";
    public const string ScenePath = "Assets/Scenes/Flood_Demo.unity";

    // level dimensions (metres)
    const float HalfX = 15f, HalfZ = 8f, WallH = 7.2f, DeckY = 3.5f, DeckX0 = 7.5f;
    const float StairZ = 6.65f, StairW = 2.3f;

    static Transform levelRoot, propsRoot, lightsRoot;
    static Material matFloor, matWall, matDeck, matStair, matRail, matRoof, matDebris, matStreet, matWater, matAccent, matBurstPipe, matBurstPipeDark;
    static readonly List<Light> interiorLights = new List<Light>();

    // =================================================================== entry points

    [MenuItem("Tools/Flood/1 - Build Flood Scene")]
    public static void Build()
    {
        interiorLights.Clear();

        FloodEditorUtil.EnsureFolder(FloodEditorUtil.PrefabDir);
        FloodEditorUtil.EnsureFolder(FloodEditorUtil.GeneratedDir);
        FloodEditorUtil.EnsureFolder("Assets/Scenes");

        // 0) asset-store materials made for the built-in pipeline would render magenta in URP: upgrade them
        int upgraded = FloodEditorUtil.UpgradeMaterialsToUrp("Assets/nappin");
        if (upgraded > 0) Debug.Log($"[FloodSceneBuilder] converted {upgraded} Office-pack materials to URP/Lit.");

        // 1) characters: use whatever animated characters were imported, otherwise a capsule placeholder
        GameObject[] evacuees = PrepareCharacters();

        // 2) reusable prefabs
        MakeMaterials();
        GameObject leakPrefab = MakeLeakPrefab();
        GameObject sandbagPrefab = MakeSandbagPrefab();
        Mesh torus = MakeTorusMesh();
        GameObject lifebuoyPrefab = MakeLifebuoyPrefab(torus);
        GameObject pickupPrefab = MakeLifebuoyPickupPrefab(torus);

        // 3) scene
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        levelRoot = new GameObject("Level").transform;
        propsRoot = new GameObject("Props").transform;
        lightsRoot = new GameObject("InteriorLights").transform;

        BuildArchitecture();
        BuildOutside();
        FurnishOffice();
        GameObject water = BuildWaterVolume();
        Light sun = BuildLighting();
        Transform refugeEast, refugeWest;
        GameObject surgeBlock = BuildRefuges(out refugeEast, out refugeWest);
        BuildSigns();

        Transform spawnPoints = BuildSpawnPoints();
        PlayerRig player = BuildPlayer(lifebuoyPrefab, torus);
        BuildEmergencySandbagCase(sandbagPrefab);
        BuildAlarm();
        BuildLifebuoyPickups(pickupPrefab);
        GameObject wallBurst = (GameObject)PrefabUtility.InstantiatePrefab(leakPrefab);
        wallBurst.name = "Burst Pipe - West Wall";
        wallBurst.transform.position = new Vector3(-14.96f, 1.45f, -1f);
        ConfigureBurstPipeSource(wallBurst, true);

        GameObject floorBurst = (GameObject)PrefabUtility.InstantiatePrefab(leakPrefab);
        floorBurst.name = "Burst Pipe - Floor";
        floorBurst.transform.position = new Vector3(9f, 0f, -3f);
        ConfigureBurstPipeSource(floorBurst, false);

        BuildManagers(water, surgeBlock, sun, evacuees);
        BuildUI();

        // 4) NavMesh
        BuildNavMesh();

        // 5) save
        EditorSceneManager.SaveScene(scene, ScenePath);
        BuildMenuScene();
        EditorBuildSettings.scenes = new[]
        {
            new EditorBuildSettingsScene(MenuScenePath, true),
            new EditorBuildSettingsScene(ScenePath, true)
        };
        EditorSceneManager.OpenScene(MenuScenePath);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[Flood] Scene built and saved: {ScenePath}  ({evacuees.Length} character prefab(s))");
    }

    /// <summary>For command line use: Unity -batchmode -executeMethod FloodSceneBuilder.BuildBatch</summary>
    public static void BuildBatch()
    {
        try { Build(); }
        catch (System.Exception e) { Debug.LogError("[Flood] Build failed: " + e); EditorApplication.Exit(1); return; }
        EditorApplication.Exit(0);
    }

    // =================================================================== characters

    static GameObject[] PrepareCharacters()
    {
        CharacterSetup.AutoSetupAll();     // wires any imported skinned character that is not set up yet

        string[] guids = AssetDatabase.FindAssets("Evacuee_ t:Prefab", new[] { FloodEditorUtil.CharacterDir });
        List<GameObject> real = guids.Select(g => AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g)))
                                     .Where(g => g != null && !g.name.Contains("PLACEHOLDER")).ToList();
        if (real.Count == 0)
        {
            Debug.LogWarning("[Flood] No animated character found: using the capsule placeholder. Import a character pack from the " +
                             "Asset Store, then run Tools > Flood > 1 - Build Flood Scene again.");
            real.Add(CharacterSetup.CreatePlaceholder());
        }
        return real.ToArray();
    }

    // =================================================================== materials & prefabs

    static void MakeMaterials()
    {
        matFloor  = FloodEditorUtil.MakeMaterial("Mat_FloodFloor", new Color(0.36f, 0.38f, 0.41f), 0.45f);
        matWall   = FloodEditorUtil.MakeMaterial("Mat_FloodWall", new Color(0.86f, 0.84f, 0.78f), 0.15f);
        matAccent = FloodEditorUtil.MakeMaterial("Mat_FloodAccent", new Color(0.16f, 0.36f, 0.55f), 0.2f);
        matDeck   = FloodEditorUtil.MakeMaterial("Mat_FloodDeck", new Color(0.30f, 0.32f, 0.36f), 0.3f);
        matStair  = FloodEditorUtil.MakeMaterial("Mat_FloodStair", new Color(0.62f, 0.56f, 0.48f), 0.2f);
        matRail   = FloodEditorUtil.MakeMaterial("Mat_FloodRail", new Color(0.82f, 0.62f, 0.12f), 0.6f, 0.6f);
        matRoof   = FloodEditorUtil.MakeMaterial("Mat_FloodRoof", new Color(0.88f, 0.88f, 0.9f), 0.1f);
        matDebris = FloodEditorUtil.MakeMaterial("Mat_FloodDebris", new Color(0.30f, 0.22f, 0.14f), 0.1f);
        matStreet = FloodEditorUtil.MakeMaterial("Mat_FloodStreet", new Color(0.16f, 0.17f, 0.18f), 0.1f);
        matWater  = FloodEditorUtil.MakeTransparentMaterial("Mat_FloodWater", new Color(0.10f, 0.45f, 0.62f, 0.62f), MakeWaterTexture());
        matBurstPipe = FloodEditorUtil.MakeMaterial("Mat_BurstPipe", new Color(0.50f, 0.55f, 0.58f), 0.72f, 0.72f);
        matBurstPipeDark = FloodEditorUtil.MakeMaterial("Mat_BurstPipeDark", new Color(0.07f, 0.09f, 0.10f), 0.2f, 0.15f);
    }

    static Texture2D MakeWaterTexture()
    {
        string path = FloodEditorUtil.GeneratedDir + "/WaterRipples.png";
        const int n = 128;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = x / (float)n * Mathf.PI * 2f, v = y / (float)n * Mathf.PI * 2f;     // periodic => tiles perfectly
                float w = Mathf.Sin(u * 2f + Mathf.Sin(v * 3f)) * 0.5f + Mathf.Sin(v * 2f + Mathf.Sin(u * 2f) * 1.5f) * 0.5f;
                float k = Mathf.Clamp01(0.5f + 0.5f * w);
                float c = 0.82f + 0.18f * k;
                tex.SetPixel(x, y, new Color(c, c, 1f, 1f));
            }
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.wrapMode = TextureWrapMode.Repeat;
        imp.mipmapEnabled = true;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static GameObject SavePrefab(GameObject go, string name)
    {
        string path = $"{FloodEditorUtil.PrefabDir}/{name}.prefab";
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
        Object.DestroyImmediate(go);
        return prefab;
    }

    static GameObject MakeLeakPrefab()
    {
        var root = new GameObject("FloodLeak");
        root.transform.localScale = Vector3.one;

        // drain grate + puddle
        var grate = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        grate.name = "Grate";
        Object.DestroyImmediate(grate.GetComponent<Collider>());
        grate.transform.SetParent(root.transform, false);
        grate.transform.localPosition = new Vector3(0f, 0.04f, 0f);
        grate.transform.localScale = new Vector3(0.9f, 0.04f, 0.9f);
        grate.GetComponent<Renderer>().sharedMaterial = FloodEditorUtil.MakeMaterial("Mat_LeakGrate", new Color(0.12f, 0.12f, 0.13f), 0.5f, 0.8f);

        var puddle = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        puddle.name = "Puddle";
        Object.DestroyImmediate(puddle.GetComponent<Collider>());
        puddle.transform.SetParent(root.transform, false);
        puddle.transform.localPosition = new Vector3(0f, 0.015f, 0f);
        puddle.transform.localScale = new Vector3(2.4f, 0.01f, 2.4f);
        var pr = puddle.GetComponent<Renderer>();
        pr.sharedMaterial = matWater;
        pr.shadowCastingMode = ShadowCastingMode.Off;

        // physical body: sandbags hit this
        var sc = root.AddComponent<SphereCollider>();
        sc.radius = 0.5f;
        sc.center = new Vector3(0f, 0.5f, 0f);

        // the water jet
        var jetGo = new GameObject("Jet");
        jetGo.transform.SetParent(root.transform, false);
        jetGo.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);       // emit upwards
        var ps = jetGo.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.startLifetime = 0.9f;
        main.startSpeed = 5.5f;
        main.startSize = 0.28f;
        main.gravityModifier = 1.1f;
        main.startColor = new Color(0.75f, 0.9f, 1f, 0.75f);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        var em = ps.emission; em.rateOverTime = 60f;
        var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 14f; sh.radius = 0.12f;
        var colOverLife = ps.colorOverLifetime; colOverLife.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.7f, 0.85f, 1f), 1f) },
                     new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
        colOverLife.color = grad;
        var psr = jetGo.GetComponent<ParticleSystemRenderer>();
        psr.sharedMaterial = FloodEditorUtil.MakeUnlitParticleMaterial("Mat_LeakSpray", Color.white);

        // pushing zone
        var zone = new GameObject("JetZone");
        zone.transform.SetParent(root.transform, false);
        var zc = zone.AddComponent<SphereCollider>();
        zc.isTrigger = true; zc.radius = 1.5f; zc.center = new Vector3(0f, 0.8f, 0f);
        zone.AddComponent<JetZone>();

        var rb = root.AddComponent<Rigidbody>();   // trigger events + static body
        rb.isKinematic = true;

        var leak = root.AddComponent<FloodLeak>();
        leak.jet = ps;

        GameObject prefab = SavePrefab(root, "FloodLeak");
        var so = new SerializedObject(prefab.GetComponent<FloodLeak>());
        so.FindProperty("maxLeaks").intValue = 2;
        so.FindProperty("leakPrefab").objectReferenceValue = null;              // this level has two fixed plumbing bursts
        so.ApplyModifiedPropertiesWithoutUndo();
        return prefab;
    }

    static void ConfigureBurstPipeSource(GameObject source, bool wallMounted)
    {
        FloodLeak leak = source.GetComponent<FloodLeak>();
        leak.maxLeaks = 2;
        leak.leakPrefab = null;
        leak.growPerSecond = 0f;
        leak.maxScale = 1f;

        Transform grate = source.transform.Find("Grate");
        if (grate != null) grate.gameObject.SetActive(false);
        Transform puddle = source.transform.Find("Puddle");
        if (puddle != null) puddle.gameObject.SetActive(false);

        if (leak.jet != null)
        {
            leak.jet.transform.localPosition = wallMounted ? new Vector3(0.14f, 0f, 0f) : new Vector3(0f, 0.48f, 0f);
            leak.jet.transform.localRotation = Quaternion.LookRotation(wallMounted ? Vector3.right : Vector3.up);
        }

        System.Action<string, Vector3, Vector3, Vector3, Material> addPipePart = (name, position, scale, euler, material) =>
        {
            GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            part.name = name;
            Object.DestroyImmediate(part.GetComponent<Collider>());
            part.transform.SetParent(source.transform, false);
            part.transform.localPosition = position;
            part.transform.localScale = scale;
            part.transform.localRotation = Quaternion.Euler(euler);
            part.GetComponent<Renderer>().sharedMaterial = material;
        };

        if (wallMounted)
        {
            // The pipe enters the west wall; its open end and spray face into the room (+X).
            addPipePart("Wall Pipe - Broken Section", new Vector3(-0.30f, 0f, 0f), new Vector3(0.14f, 0.34f, 0.14f), new Vector3(0f, 0f, 90f), matBurstPipe);
            addPipePart("Wall Pipe - Coupling", new Vector3(-0.41f, 0f, 0f), new Vector3(0.19f, 0.055f, 0.19f), new Vector3(0f, 0f, 90f), matBurstPipeDark);
            addPipePart("Wall Pipe - Broken Rim", new Vector3(0.025f, 0f, 0f), new Vector3(0.20f, 0.055f, 0.20f), new Vector3(0f, 0f, 90f), matBurstPipe);
            addPipePart("Wall Pipe - Dark Opening", new Vector3(0.065f, 0f, 0f), new Vector3(0.14f, 0.012f, 0.14f), new Vector3(0f, 0f, 90f), matBurstPipeDark);
        }
        else
        {
            // A short broken standpipe rises from the floor with the jet pointing upward.
            addPipePart("Floor Pipe - Broken Section", new Vector3(0f, 0.18f, 0f), new Vector3(0.16f, 0.18f, 0.16f), Vector3.zero, matBurstPipe);
            addPipePart("Floor Pipe - Coupling", new Vector3(0f, 0.32f, 0f), new Vector3(0.20f, 0.055f, 0.20f), Vector3.zero, matBurstPipeDark);
            addPipePart("Floor Pipe - Broken Rim", new Vector3(0f, 0.38f, 0f), new Vector3(0.20f, 0.05f, 0.20f), Vector3.zero, matBurstPipe);
            addPipePart("Floor Pipe - Dark Opening", new Vector3(0f, 0.425f, 0f), new Vector3(0.14f, 0.012f, 0.14f), Vector3.zero, matBurstPipeDark);
        }
    }

    static GameObject MakeSandbagPrefab()
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = "Sandbag";
        go.transform.localScale = new Vector3(0.28f, 0.14f, 0.18f);
        go.GetComponent<Renderer>().sharedMaterial = FloodEditorUtil.MakeMaterial("Mat_Sandbag", new Color(0.72f, 0.6f, 0.38f), 0.05f);
        var rb = go.AddComponent<Rigidbody>();
        rb.mass = 1f;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        go.AddComponent<Sandbag>();
        return SavePrefab(go, "Sandbag");
    }

    static Mesh MakeTorusMesh()
    {
        string path = FloodEditorUtil.GeneratedDir + "/Torus.asset";
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing != null) return existing;

        const int seg = 28, side = 14;
        const float R = 0.30f, r = 0.085f;
        var verts = new List<Vector3>(); var norms = new List<Vector3>(); var uvs = new List<Vector2>(); var tris = new List<int>();
        for (int i = 0; i <= seg; i++)
        {
            float a = i / (float)seg * Mathf.PI * 2f;
            Vector3 center = new Vector3(Mathf.Cos(a) * R, 0f, Mathf.Sin(a) * R);
            Vector3 radial = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            for (int j = 0; j <= side; j++)
            {
                float b = j / (float)side * Mathf.PI * 2f;
                Vector3 n = radial * Mathf.Cos(b) + Vector3.up * Mathf.Sin(b);
                verts.Add(center + n * r); norms.Add(n); uvs.Add(new Vector2(i / (float)seg, j / (float)side));
            }
        }
        for (int i = 0; i < seg; i++)
            for (int j = 0; j < side; j++)
            {
                int a = i * (side + 1) + j, b = (i + 1) * (side + 1) + j;
                tris.AddRange(new[] { a, a + 1, b, b, a + 1, b + 1 });
            }
        var m = new Mesh { name = "Torus" };
        m.SetVertices(verts); m.SetNormals(norms); m.SetUVs(0, uvs); m.SetTriangles(tris, 0);
        m.RecalculateBounds();
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    static GameObject BuildRing(Mesh torus, string name)
    {
        var go = new GameObject(name);
        go.AddComponent<MeshFilter>().sharedMesh = torus;
        go.AddComponent<MeshRenderer>().sharedMaterial = FloodEditorUtil.MakeMaterial("Mat_LifebuoyRed", new Color(0.9f, 0.16f, 0.12f), 0.4f);
        Material white = FloodEditorUtil.MakeMaterial("Mat_LifebuoyWhite", new Color(0.95f, 0.95f, 0.95f), 0.4f);
        for (int i = 0; i < 4; i++)
        {
            var band = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(band.GetComponent<Collider>());
            band.name = "Band" + i;
            band.transform.SetParent(go.transform, false);
            float a = i * Mathf.PI * 0.5f + Mathf.PI * 0.25f;
            band.transform.localPosition = new Vector3(Mathf.Cos(a) * 0.30f, 0f, Mathf.Sin(a) * 0.30f);
            band.transform.localRotation = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f);
            band.transform.localScale = new Vector3(0.1f, 0.19f, 0.2f);
            band.GetComponent<Renderer>().sharedMaterial = white;
        }
        return go;
    }

    static GameObject MakeLifebuoyPrefab(Mesh torus)
    {
        GameObject go = BuildRing(torus, "Lifebuoy");
        var sc = go.AddComponent<SphereCollider>(); sc.radius = 0.38f;
        var rb = go.AddComponent<Rigidbody>(); rb.mass = 1.5f; rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        var b = go.AddComponent<Buoyant>(); b.floatFactor = 2f;
        go.AddComponent<Lifebuoy>();
        return SavePrefab(go, "Lifebuoy");
    }

    static GameObject MakeLifebuoyPickupPrefab(Mesh torus)
    {
        GameObject go = BuildRing(torus, "LifebuoyPickup");
        go.transform.localScale = Vector3.one * 1.3f;
        var sc = go.AddComponent<SphereCollider>(); sc.radius = 0.4f;
        go.AddComponent<LifebuoyPickup>();
        return SavePrefab(go, "LifebuoyPickup");
    }

    // =================================================================== architecture

    static GameObject Box(string name, Transform parent, Vector3 center, Vector3 size, Material mat, bool collider = true, bool shadows = true)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.position = center;
        go.transform.localScale = size;
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = mat;
        if (!shadows) r.shadowCastingMode = ShadowCastingMode.Off;
        if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
        go.isStatic = true;
        return go;
    }

    static void BuildArchitecture()
    {
        // floor, roof
        Box("Floor", levelRoot, new Vector3(0f, -0.25f, 0f), new Vector3(30f, 0.5f, 16f), matFloor);
        Box("Roof", levelRoot, new Vector3(0f, WallH + 0.25f, 0f), new Vector3(31f, 0.5f, 17f), matRoof, true, false);

        // north / east / west walls
        Box("Wall_N", levelRoot, new Vector3(0f, WallH / 2f, HalfZ + 0.25f), new Vector3(31f, WallH, 0.5f), matWall);
        Box("Wall_E", levelRoot, new Vector3(HalfX + 0.25f, WallH / 2f, 0f), new Vector3(0.5f, WallH, 17f), matWall);
        Box("Wall_W", levelRoot, new Vector3(-HalfX - 0.25f, WallH / 2f, 0f), new Vector3(0.5f, WallH, 17f), matWall);

        // south wall with five window openings (glass prefab is placed in each opening)
        float[] windowX = { -12f, -6f, 0f, 6f, 12f };
        const float winW = 2.3f, sill = 1.0f, top = 4.0f, zc = -HalfZ - 0.25f;
        Box("Wall_S_Below", levelRoot, new Vector3(0f, sill / 2f, zc), new Vector3(31f, sill, 0.5f), matWall);
        Box("Wall_S_Above", levelRoot, new Vector3(0f, (top + WallH) / 2f, zc), new Vector3(31f, WallH - top, 0.5f), matWall);
        float left = -15.5f;
        for (int i = 0; i <= windowX.Length; i++)
        {
            float right = i < windowX.Length ? windowX[i] - winW / 2f : 15.5f;
            if (right - left > 0.01f)
                Box("Wall_S_Pillar" + i, levelRoot, new Vector3((left + right) / 2f, (sill + top) / 2f, zc), new Vector3(right - left, top - sill, 0.5f), matWall);
            if (i < windowX.Length) left = windowX[i] + winW / 2f;
        }
        foreach (float x in windowX)
        {
            GameObject w = Prop("Window", new Vector3(x, sill, zc), 90f, levelRoot, false, 0, 0, false);
            if (w != null) foreach (var c in w.GetComponentsInChildren<Collider>()) c.enabled = true;   // keep glass solid
        }

        // blue accent band on the inner side of the north wall
        Box("Accent_N", levelRoot, new Vector3(0f, 1.9f, HalfZ - 0.03f), new Vector3(30f, 0.35f, 0.06f), matAccent, false);

        // mezzanines (the "high ground") and their stairs
        BuildMezzanine(+1);
        BuildMezzanine(-1);
    }

    static void BuildMezzanine(int dir)
    {
        string side = dir > 0 ? "East" : "West";
        float cx = dir * (DeckX0 + HalfX) / 2f, w = HalfX - DeckX0;
        Box($"Deck_{side}", levelRoot, new Vector3(cx, DeckY - 0.15f, 0f), new Vector3(w, 0.3f, 16f), matDeck);

        // railing along the deck edge that looks into the hall (gap where the stairs arrive)
        float railX = dir * (DeckX0 + 0.08f);
        float z0 = -HalfZ, z1 = StairZ - StairW / 2f;
        Box($"Rail_{side}_Top", levelRoot, new Vector3(railX, DeckY + 1.0f, (z0 + z1) / 2f), new Vector3(0.08f, 0.08f, z1 - z0), matRail);
        Box($"Rail_{side}_Mid", levelRoot, new Vector3(railX, DeckY + 0.5f, (z0 + z1) / 2f), new Vector3(0.05f, 0.05f, z1 - z0), matRail);
        for (float z = z0 + 0.1f; z <= z1; z += 1.5f)
            Box($"Rail_{side}_Post", levelRoot, new Vector3(railX, DeckY + 0.5f, z), new Vector3(0.08f, 1.0f, 0.08f), matRail);
        Box($"Rail_{side}_Stair", levelRoot, new Vector3(railX, DeckY + 1.0f, StairZ + StairW / 2f + 0.04f), new Vector3(0.08f, 0.08f, 0.1f), matRail);

        // stairs: 13 visual treads + one invisible ramp that carries the player and the NavMesh
        for (int i = 0; i < 13; i++)
        {
            float topY = (i + 1) * 0.25f;
            float xFront = 1f + 0.5f * i;
            Box($"Step_{side}_{i}", levelRoot, new Vector3(dir * (xFront + 0.25f), topY / 2f, StairZ), new Vector3(0.5f, topY, StairW), matStair, false);
        }
        GameObject ramp = Box($"Ramp_{side}", levelRoot, new Vector3(dir * 4.045f, 1.661f, StairZ), new Vector3(7.826f, 0.2f, StairW), matStair);
        ramp.transform.rotation = Quaternion.Euler(0f, 0f, dir * 26.565f);
        ramp.GetComponent<Renderer>().enabled = false;
    }

    static void BuildOutside()
    {
        GameObject street = Box("Street", levelRoot, new Vector3(0f, -1.05f, 0f), new Vector3(300f, 2f, 300f), matStreet);
        street.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
        // the flood outside, seen through the south windows
        GameObject outer = Box("OutsideWater", levelRoot, new Vector3(0f, 0.4f, -46f), new Vector3(300f, 0.9f, 75f), matWater, false, false);
        outer.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
        // city silhouette so the outside is not empty
        var rnd = new System.Random(7);
        Material blocks = FloodEditorUtil.MakeMaterial("Mat_CityBlock", new Color(0.30f, 0.33f, 0.38f), 0.1f);
        for (int i = 0; i < 18; i++)
        {
            float x = -70f + i * 8.5f, h = 12f + (float)rnd.NextDouble() * 22f;
            GameObject b = Box("Building" + i, levelRoot, new Vector3(x, h / 2f, -62f - (float)rnd.NextDouble() * 12f), new Vector3(7f, h, 7f), blocks, false);
        }
    }

    // =================================================================== props

    /// <summary>
    /// Instantiates an Office-pack prefab, aligns its bounds to pos (centre in XZ, bottom at pos.y),
    /// replaces the many mesh colliders with one box and optionally makes it a floating rigidbody.
    /// </summary>
    static GameObject Prop(string name, Vector3 pos, float yRot, Transform parent = null, bool dynamic = false,
                           float mass = 10f, float floatFactor = 1.5f, bool collider = true, bool hanging = false)
    {
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(OfficeDir + "(Prb)" + name + ".prefab");
        if (asset == null) { Debug.LogWarning("[Flood] Missing prop prefab: " + name); return null; }

        var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent != null ? parent : propsRoot);
        go.name = name;
        go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.Euler(0f, yRot, 0f));

        Bounds b = FloodEditorUtil.GetBounds(go);
        float dy = hanging ? pos.y - b.max.y : pos.y - b.min.y;
        go.transform.position += new Vector3(pos.x - b.center.x, dy, pos.z - b.center.z);
        b = FloodEditorUtil.GetBounds(go);

        foreach (var c in go.GetComponentsInChildren<Collider>()) c.enabled = false;
        if (collider)
        {
            var cgo = new GameObject("Collider");
            cgo.transform.SetParent(go.transform, true);
            cgo.transform.position = b.center;
            cgo.transform.rotation = Quaternion.identity;
            cgo.AddComponent<BoxCollider>().size = b.size;
        }

        if (dynamic)
        {
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = mass;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            go.AddComponent<Buoyant>().floatFactor = floatFactor;
            go.AddComponent<NavMeshModifier>().ignoreFromBuild = true;    // furniture floats away: keep it out of the NavMesh
        }
        else foreach (Transform t in go.GetComponentsInChildren<Transform>()) t.gameObject.isStatic = true;
        return go;
    }

    static void FurnishOffice()
    {
        // ---- open office (central hall): three rows of four desks, each with a chair and a computer
        float[] rowsZ = { 2.6f, -1.4f, -5.4f };
        float[] colsX = { -5.25f, -1.75f, 1.75f, 5.25f };
        foreach (float z in rowsZ)
            foreach (float x in colsX)
            {
                Prop(Mathf.Abs(x) > 3f ? "Desk2" : "Desk1", new Vector3(x, 0f, z), 90f);
                Prop("PC", new Vector3(x, 0.94f, z + 0.05f), 0f, null, false, 0, 0, false);
                Prop("OfficeChair", new Vector3(x, 0f, z - 0.95f), 0f, null, true, 8f, 1.4f);
            }
        foreach (float x in new[] { -3.5f, 3.5f })
        {
            Prop("Printer", new Vector3(x, 0f, -7.3f), 180f);
            Prop("TrashCan", new Vector3(x + 1.2f, 0f, -7.4f), 0f, null, true, 2f, 1.8f);
        }
        Prop("PlantBox", new Vector3(-7.2f, 0f, 3.8f), 0f);
        Prop("PlantBox", new Vector3(7.2f, 0f, 3.8f), 0f);
        Prop("DeskPlant", new Vector3(-5.25f, 0.94f, 2.9f), 0f, null, false, 0, 0, false);
        Prop("Clock", new Vector3(0f, 2.6f, HalfZ - 0.06f), 0f, null, false, 0, 0, false);

        // hanging lights and fans in the double-height hall
        foreach (float x in new[] { -4.5f, 0f, 4.5f })
        {
            Prop("CeilingLight1", new Vector3(x, WallH, -2.5f), 0f, null, false, 0, 0, false, true);
            Prop("CeilingLight1", new Vector3(x, WallH, 1.5f), 0f, null, false, 0, 0, false, true);
        }
        Prop("CeilingFan", new Vector3(-2.2f, WallH, -5f), 0f, null, false, 0, 0, false, true);
        Prop("CeilingFan", new Vector3(2.2f, WallH, -5f), 0f, null, false, 0, 0, false, true);

        // ---- west, under the mezzanine: kitchenette + meeting table
        Prop("KitchenModule", new Vector3(-14.55f, 0f, -4.4f), 90f);
        Prop("WaterDispenser", new Vector3(-14.6f, 0f, -0.4f), 90f);
        Prop("Microwave", new Vector3(-14.6f, 1.05f, -3f), 90f, null, false, 0, 0, false);
        Prop("CoffePot", new Vector3(-14.6f, 1.05f, -5.2f), 0f, null, false, 0, 0, false);
        Prop("VendingMachine", new Vector3(-14.1f, 0f, 2.3f), 90f);
        Prop("ConferenceTable", new Vector3(-10.8f, 0f, -3.2f), 90f);
        foreach (float x in new[] { -11.7f, -10.8f, -9.9f })
        {
            Prop("OfficeChair", new Vector3(x, 0f, -2.15f), 180f, null, true, 8f, 1.4f);
            Prop("OfficeChair", new Vector3(x, 0f, -4.25f), 0f, null, true, 8f, 1.4f);
        }
        Prop("Projector", new Vector3(-10.8f, 0.94f, -3.2f), 0f, null, false, 0, 0, false);
        Prop("Shelves3", new Vector3(-14.6f, 0f, 5.2f), 90f);
        Prop("Fatboy", new Vector3(-10.8f, 0f, 3.9f), 20f, null, true, 6f, 2.2f);
        Prop("Fatboy", new Vector3(-8.7f, 0f, 6.3f), -30f, null, true, 6f, 2.2f);
        Prop("Plant1", new Vector3(-8.2f, 0f, -7.2f), 0f, null, true, 1.5f, 1.8f);
        Prop("TrashCan", new Vector3(-13.5f, 0f, 0.6f), 0f, null, true, 2f, 1.8f);

        // ---- east, under the mezzanine: lounge
        Prop("Sofa3", new Vector3(14.3f, 0f, -2.6f), 90f);
        Prop("CoffeTable", new Vector3(12.3f, 0f, -2.6f), 90f);
        Prop("LoungeChair", new Vector3(11.8f, 0f, -0.2f), 180f, null, true, 6f, 1.8f);
        Prop("LoungeChair", new Vector3(11.8f, 0f, -5.0f), 0f, null, true, 6f, 1.8f);
        Prop("Mug", new Vector3(12.3f, 0.59f, -2.3f), 0f, null, false, 0, 0, false);
        Prop("VendingMachine", new Vector3(14.1f, 0f, 3.2f), -90f);
        Prop("Printer", new Vector3(9f, 0f, -7.2f), 180f);
        Prop("Shelves1", new Vector3(14.7f, 0f, 6.3f), -90f);
        Prop("Shelves2", new Vector3(14.7f, 0f, 1.2f), -90f);
        Prop("Plant2", new Vector3(8.2f, 0f, 5.2f), 0f, null, true, 1.5f, 1.8f);
        Prop("TrashCan", new Vector3(13.4f, 0f, 5.2f), 0f, null, true, 2f, 1.8f);
        foreach (Vector3 p in new[] { new Vector3(10f, 0f, 3f), new Vector3(11.8f, 0f, 5f), new Vector3(8.8f, 0f, 1.6f) })
            Prop("YogaBall", p, 0f, null, true, 1.5f, 2.6f);
    }

    // =================================================================== water, light, refuges, signs

    static GameObject BuildWaterVolume()
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = "FloodWater";
        Object.DestroyImmediate(go.GetComponent<Collider>());     // water must not block raycasts or physics
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = matWater;
        r.shadowCastingMode = ShadowCastingMode.Off;
        go.transform.localScale = new Vector3(30f, 0.02f, 16f);
        go.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
        return go;
    }

    static Light BuildLighting()
    {
        var sunGo = new GameObject("Directional Light");
        var sun = sunGo.AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.color = new Color(0.85f, 0.9f, 1f);
        sun.intensity = 1.1f;
        sun.shadows = LightShadows.Soft;
        sunGo.transform.rotation = Quaternion.Euler(52f, -35f, 0f);

        RenderSettings.skybox = AssetDatabase.LoadAssetAtPath<Material>("Assets/nappin/OfficeEssentialsPack/Materials/(Mat)Skybox.mat");
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.52f, 0.56f, 0.62f);
        RenderSettings.ambientIntensity = 1f;
        RenderSettings.fog = false;

        // warm lamps under both mezzanines and in the hall (they dim when the power is cut)
        Vector3[] spots =
        {
            new Vector3(-11f, 2.9f, -4f), new Vector3(-11f, 2.9f, 4f), new Vector3(11f, 2.9f, -4f), new Vector3(11f, 2.9f, 4f),
            new Vector3(-4.5f, 5.2f, -1f), new Vector3(0f, 5.2f, -1f), new Vector3(4.5f, 5.2f, -1f), new Vector3(0f, 4.5f, 3.5f)
        };
        int i = 0;
        foreach (Vector3 p in spots)
        {
            var lg = new GameObject("Lamp" + i++);
            lg.transform.SetParent(lightsRoot, false);
            lg.transform.position = p;
            var l = lg.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(1f, 0.93f, 0.8f);
            l.intensity = 6f;
            l.range = 9f;
            l.shadows = LightShadows.None;
            interiorLights.Add(l);
        }

        // post-processing volume from the project's URP sample profile
        var vol = new GameObject("Global Volume").AddComponent<Volume>();
        vol.isGlobal = true;
        vol.sharedProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/Settings/SampleSceneProfile.asset");
        return sun;
    }

    static GameObject BuildRefuges(out Transform east, out Transform west)
    {
        var root = new GameObject("Refuges").transform;
        east = MakeRefuge(root, "Refuge_East", +1, false);
        west = MakeRefuge(root, "Refuge_West", -1, true);

        // surge debris that falls on the west stairs after the alarm
        GameObject debris = Box("SurgeDebris", root, new Vector3(-1.6f, 1.1f, StairZ), new Vector3(1.6f, 2.2f, 2.4f), matDebris);
        debris.isStatic = false;
        var rnd = new System.Random(3);
        for (int i = 0; i < 6; i++)
        {
            var chunk = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(chunk.GetComponent<Collider>());
            chunk.name = "Chunk" + i;
            chunk.transform.SetParent(debris.transform, false);
            chunk.transform.localPosition = new Vector3((float)rnd.NextDouble() - 0.5f, (float)rnd.NextDouble() - 0.5f, (float)rnd.NextDouble() - 0.5f) * 0.9f;
            chunk.transform.localRotation = Quaternion.Euler((float)rnd.NextDouble() * 60f, (float)rnd.NextDouble() * 90f, (float)rnd.NextDouble() * 60f);
            chunk.transform.localScale = new Vector3(0.5f, 0.4f, 0.5f);
            chunk.GetComponent<Renderer>().sharedMaterial = matDebris;
        }
        var obs = debris.AddComponent<NavMeshObstacle>();
        obs.shape = NavMeshObstacleShape.Box;
        obs.size = Vector3.one;
        obs.carving = true;
        debris.AddComponent<SurgeBlock>();
        debris.SetActive(false);
        return debris;
    }

    static Transform MakeRefuge(Transform parent, string name, int dir, bool blockedBySurge)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(dir * (DeckX0 + HalfX) / 2f, DeckY + 1.1f, 0f);
        var box = go.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = new Vector3(HalfX - DeckX0 - 0.4f, 2.2f, 15.6f);
        var zone = go.AddComponent<RefugeZone>();
        zone.blockedBySurge = blockedBySurge;

        // a green "safe" floor marking on the deck
        Material green = FloodEditorUtil.MakeEmissiveMaterial("Mat_SafeGreen", new Color(0.1f, 0.6f, 0.25f), new Color(0.05f, 0.5f, 0.15f));
        Box(name + "_Marking", parent, new Vector3(go.transform.position.x, DeckY + 0.01f, 0f), new Vector3(HalfX - DeckX0 - 1f, 0.02f, 14.6f), green, false, false);
        return go.transform;
    }

    static TextMeshPro MakeText(string name, string text, Vector3 pos, Color color, float size, bool sign)
    {
        var go = new GameObject(name);
        go.transform.position = pos;
        var t = go.AddComponent<TextMeshPro>();
        t.text = text;
        t.fontSize = size;
        t.fontStyle = FontStyles.Bold;
        t.alignment = TextAlignmentOptions.Center;
        t.color = color;
        t.rectTransform.sizeDelta = new Vector2(8f, 2f);
        go.AddComponent<Billboard>();
        return t;
    }

    static void BuildSigns()
    {
        var east = MakeText("Sign_HighGroundEast", "HIGH GROUND >>", new Vector3(3.5f, 4.6f, StairZ - 0.4f), new Color(0.3f, 1f, 0.45f), 6f, true);
        var s1 = east.gameObject.AddComponent<RefugeSign>(); s1.label = east;

        var west = MakeText("Sign_HighGroundWest", "<< HIGH GROUND", new Vector3(-3.5f, 4.6f, StairZ - 0.4f), new Color(0.3f, 1f, 0.45f), 6f, true);
        var s2 = west.gameObject.AddComponent<RefugeSign>(); s2.label = west; s2.blockedBySurge = true;

        MakeText("Sign_Alarm", "FLOOD ALARM", new Vector3(3f, 2.55f, -HalfZ + 0.6f), new Color(1f, 0.85f, 0.2f), 4f, true)
            .gameObject.AddComponent<RefugeSign>().label = null;
        // the alarm sign only bobs: label null is fine because blockedBySurge is false
    }

    // =================================================================== gameplay objects

    static Transform BuildSpawnPoints()
    {
        var root = new GameObject("SpawnPoints").transform;
        Vector3[] pts =
        {
            new Vector3(-12.5f, 0f, -0.2f), new Vector3(-10.5f, 0f, 5.2f), new Vector3(-3.5f, 0f, -3.4f),
            new Vector3(5f, 0f, -3.4f), new Vector3(11f, 0f, 1.6f), new Vector3(12.5f, 0f, 5.6f)
        };
        for (int i = 0; i < pts.Length; i++)
        {
            var sp = new GameObject("SP" + (i + 1)).transform;
            sp.SetParent(root, false);
            sp.position = pts[i];
            sp.rotation = Quaternion.Euler(0f, 90f * i, 0f);
        }
        return root;
    }

    struct PlayerRig { public GameObject player; public Transform cam; public Transform hand; }

    static PlayerRig BuildPlayer(GameObject lifebuoyPrefab, Mesh torus)
    {
        var p = new GameObject("Player");
        p.tag = "Player";
        p.transform.position = new Vector3(0f, 0.05f, 0.4f);
        var cap = p.AddComponent<CapsuleCollider>();
        cap.radius = 0.35f; cap.height = 1.8f; cap.center = new Vector3(0f, 0.9f, 0f);
        var pm = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>("Assets/Materials/PM_NoFriction.physicMaterial");
        if (pm != null) cap.sharedMaterial = pm;
        var rb = p.AddComponent<Rigidbody>();
        rb.mass = 70f;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        p.AddComponent<NavMeshModifier>().ignoreFromBuild = true;

        var camGo = new GameObject("Main Camera");
        camGo.tag = "MainCamera";
        camGo.transform.SetParent(p.transform, false);
        camGo.transform.localPosition = new Vector3(0f, 1.6f, 0f);
        var cam = camGo.AddComponent<Camera>();
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 250f;
        cam.fieldOfView = 70f;
        camGo.AddComponent<AudioListener>();
        var data = camGo.AddComponent<UniversalAdditionalCameraData>();
        data.renderPostProcessing = true;

        var hand = new GameObject("HandPoint").transform;
        hand.SetParent(camGo.transform, false);
        hand.localPosition = new Vector3(0.35f, -0.35f, 0.7f);

        // visible lifebuoy when worn
        GameObject ring = BuildRing(torus, "WornLifebuoy");
        ring.transform.SetParent(p.transform, false);
        ring.transform.localPosition = new Vector3(0f, 1.0f, 0f);
        ring.transform.localScale = Vector3.one * 1.5f;

        var pc = p.AddComponent<PlayerController>();
        pc.actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>("Assets/FloodControls.inputactions");
        if (pc.actions == null) Debug.LogError("[Flood] Assets/FloodControls.inputactions is missing.");
        pc.cameraTransform = camGo.transform;
        pc.handPoint = hand;
        pc.lifebuoyPrefab = lifebuoyPrefab;
        pc.wornRing = ring;
        return new PlayerRig { player = p, cam = camGo.transform, hand = hand };
    }

    static void BuildEmergencySandbagCase(GameObject sandbagPrefab)
    {
        var root = new GameObject("Emergency Sandbag Case");
        root.transform.position = new Vector3(13.0f, 0f, -6.65f);
        var yellow = FloodEditorUtil.MakeMaterial("Mat_EmergencyCase", new Color(0.92f, 0.55f, 0.08f), 0.25f);

        System.Action<string, Vector3, Vector3, Material> panel = (name, position, scale, material) =>
        {
            GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = name;
            part.transform.SetParent(root.transform, false);
            part.transform.localPosition = position;
            part.transform.localScale = scale;
            part.GetComponent<Renderer>().sharedMaterial = material;
            part.isStatic = true;
        };

        // Open-top case with low sides so its contents stay visible and easy to reach.
        panel("Case Base", new Vector3(0f, 0.16f, 0f), new Vector3(1.35f, 0.22f, 0.95f), yellow);
        panel("Case Back", new Vector3(0f, 0.48f, -0.42f), new Vector3(1.35f, 0.48f, 0.11f), yellow);
        panel("Case Left Side", new Vector3(-0.62f, 0.37f, 0f), new Vector3(0.11f, 0.36f, 0.95f), yellow);
        panel("Case Right Side", new Vector3(0.62f, 0.37f, 0f), new Vector3(0.11f, 0.36f, 0.95f), yellow);
        panel("Case Front Lip", new Vector3(0f, 0.30f, 0.42f), new Vector3(1.35f, 0.20f, 0.11f), yellow);

        var label = new GameObject("SANDBAGS Label");
        label.transform.SetParent(root.transform, false);
        label.transform.localPosition = new Vector3(0f, 0.53f, 0.478f);
        label.transform.localRotation = Quaternion.identity;
        var text = label.AddComponent<TextMeshPro>();
        text.text = "EMERGENCY\nSANDBAGS";
        text.fontSize = 2.7f;
        text.alignment = TextAlignmentOptions.Center;
        text.color = new Color(0.08f, 0.09f, 0.1f);
        text.rectTransform.sizeDelta = new Vector2(1.15f, 0.42f);

        Vector3[] bagPositions =
        {
            new Vector3(-0.37f, 0.39f, -0.18f), new Vector3(0f, 0.39f, -0.18f),
            new Vector3(0.37f, 0.39f, -0.18f), new Vector3(-0.18f, 0.39f, 0.16f),
            new Vector3(0.18f, 0.39f, 0.16f)
        };
        for (int i = 0; i < bagPositions.Length; i++)
        {
            GameObject bag = (GameObject)PrefabUtility.InstantiatePrefab(sandbagPrefab);
            bag.name = $"Emergency Sandbag {i + 1}";
            bag.transform.SetParent(root.transform, false);
            bag.transform.localPosition = bagPositions[i];
            bag.transform.localRotation = Quaternion.Euler(0f, i * 37f, 0f);
            System.Type grabType = System.Type.GetType("UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable, Unity.XR.Interaction.Toolkit", true);
            bag.AddComponent(grabType);
        }
    }

    static void BuildAlarm()
    {
        Material red = FloodEditorUtil.MakeMaterial("Mat_AlarmRed", new Color(0.85f, 0.1f, 0.1f), 0.5f);
        var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = "AlarmBox";
        box.transform.position = new Vector3(3f, 1.4f, -HalfZ + 0.08f);
        box.transform.localScale = new Vector3(0.3f, 0.4f, 0.12f);
        box.GetComponent<Renderer>().sharedMaterial = red;
        box.AddComponent<AlarmButton>();
        box.isStatic = true;

        var beacon = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        beacon.name = "Beacon";
        beacon.transform.position = new Vector3(3f, 2.9f, -HalfZ + 0.3f);
        beacon.transform.localScale = Vector3.one * 0.4f;
        beacon.GetComponent<Renderer>().sharedMaterial = FloodEditorUtil.MakeMaterial("Mat_Beacon", Color.yellow, 0.3f);
        Object.DestroyImmediate(beacon.GetComponent<Collider>());
        beacon.AddComponent<AlarmBeacon>();
    }

    static void BuildLifebuoyPickups(GameObject pickupPrefab)
    {
        Vector3[] pts =
        {
            new Vector3(-6.2f, 1.05f, 4.4f), new Vector3(6.2f, 1.05f, -7.0f), new Vector3(-12.4f, 1.05f, 6.4f), new Vector3(12.6f, 1.05f, -6.6f)
        };
        for (int i = 0; i < pts.Length; i++)
        {
            var g = (GameObject)PrefabUtility.InstantiatePrefab(pickupPrefab);
            g.transform.position = pts[i];
            g.name = "LifebuoyPickup_" + (i + 1);
            g.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
        }
    }

    static void BuildManagers(GameObject water, GameObject surgeBlock, Light sun, GameObject[] evacuees)
    {
        var fm = new GameObject("FloodManager").AddComponent<FloodManager>();
        fm.waterVolume = water.transform;

        var gm = new GameObject("GameManager").AddComponent<GameManager>();
        gm.surgeBlock = surgeBlock;
        gm.mainLight = sun;
        gm.interiorLights = interiorLights.ToArray();

        new GameObject("AudioManager").AddComponent<AudioManager>();

        var sp = new GameObject("Spawner").AddComponent<EvacueeSpawner>();
        sp.evacueePrefabs = evacuees;

        var es = new GameObject("EventSystem");
        es.AddComponent<UnityEngine.EventSystems.EventSystem>();
        es.AddComponent<InputSystemUIInputModule>().AssignDefaultActions();
    }

    /// <summary>Panel Settings as taught in class: Scale With Screen Size + a 1920x1080 reference resolution.</summary>
    static PanelSettings ConfigurePanelSettings()
    {
        var ps = AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/UI Toolkit/PanelSettings.asset");
        ps.scaleMode = PanelScaleMode.ScaleWithScreenSize;
        ps.referenceResolution = new Vector2Int(1920, 1080);
        ps.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
        ps.match = 0.5f;
        EditorUtility.SetDirty(ps);
        return ps;
    }

    static void BuildUI()
    {
        var hud = new GameObject("HUD");
        var controller = hud.AddComponent<HUDController>();      // pulls in the UIDocument
        controller.styleSheet = AssetDatabase.LoadAssetAtPath<StyleSheet>("Assets/UI/HUD.uss");
        var doc = hud.GetComponent<UIDocument>();
        doc.panelSettings = ConfigurePanelSettings();
        doc.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/HUD.uxml");
    }

    // =================================================================== main menu scene

    public const string MenuScenePath = "Assets/Scenes/MainMenu.unity";

    static void BuildMenuScene()
    {
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var camGo = new GameObject("Main Camera");
        camGo.tag = "MainCamera";
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.03f, 0.13f, 0.24f);
        camGo.AddComponent<AudioListener>();
        camGo.AddComponent<UniversalAdditionalCameraData>();

        var menu = new GameObject("MainMenu");
        var mc = menu.AddComponent<MenuController>();
        mc.styleSheet = AssetDatabase.LoadAssetAtPath<StyleSheet>("Assets/UI/MainMenu.uss");
        var doc = menu.GetComponent<UIDocument>();
        doc.panelSettings = ConfigurePanelSettings();
        doc.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/MainMenu.uxml");

        var es = new GameObject("EventSystem");
        es.AddComponent<UnityEngine.EventSystems.EventSystem>();
        es.AddComponent<InputSystemUIInputModule>().AssignDefaultActions();

        EditorSceneManager.SaveScene(scene, MenuScenePath);
    }

    static void BuildNavMesh()
    {
        var go = new GameObject("NavMesh");
        var surface = go.AddComponent<NavMeshSurface>();
        surface.collectObjects = CollectObjects.All;
        surface.useGeometry = UnityEngine.AI.NavMeshCollectGeometry.PhysicsColliders;
        surface.BuildNavMesh();
        if (surface.navMeshData != null)
        {
            string path = "Assets/Scenes/Flood_Demo_NavMesh.asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(surface.navMeshData, path);
        }
        else Debug.LogWarning("[Flood] NavMesh bake produced no data. It will be baked when the game starts.");
    }
}
