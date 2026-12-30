using System;
using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using TMPro;

public static class FloodRescueSceneEnhancer
{
    const string SandbagPrefabPath = "Assets/Prefabs/Flood/Sandbag.prefab";
    const string SandbagModelPath = "Assets/Art/Imported/RescueEquipment/JuteSandbags.fbx";
    const string LifeJacketModelPath = "Assets/Art/Imported/RescueEquipment/LifeJacket.fbx";
    const string FlashlightModelPath = "Assets/Art/Imported/RescueEquipment/VintageFlashlight/VintageFlashlight.fbx";
    const string FlashlightDiffPath = "Assets/Art/Imported/RescueEquipment/VintageFlashlight/textures/vintage_flashlight_diff_1k.jpg";
    const string FlashlightNormalPath = "Assets/Art/Imported/RescueEquipment/VintageFlashlight/textures/vintage_flashlight_nor_gl_1k.exr";
    const string FlashlightMetalPath = "Assets/Art/Imported/RescueEquipment/VintageFlashlight/textures/vintage_flashlight_metal_1k.exr";
    const string SirenPath = "Assets/Audio/Firetruck_Siren.ogg";
    const string OfficePrefabDirectory = "Assets/nappin/OfficeEssentialsPack/Prefabs/";

    [MenuItem("Tools/Flood/Upgrade All Flood Scenes")]
    static void UpgradeAllFloodScenes()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogError("[Flood] Exit Play mode before upgrading scenes.");
            return;
        }

        string originalScene = SceneManager.GetActiveScene().path;
        string[] scenes =
        {
            "Assets/Scenes/Flood_VR_Suivi_Sim.unity",
            "Assets/Scenes/Flood_VR_Suivi.unity",
            "Assets/Scenes/Flood_Demo.unity"
        };

        foreach (string path in scenes)
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) == null) continue;
            Scene s = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            ApplyToScene();
            EditorSceneManager.MarkSceneDirty(s);
            EditorSceneManager.SaveScene(s);
        }

        AssetDatabase.SaveAssets();
        if (!string.IsNullOrEmpty(originalScene))
            EditorSceneManager.OpenScene(originalScene, OpenSceneMode.Single);
        Debug.Log("[Flood] Upgraded all Flood scenes.");
    }

    [MenuItem("Tools/Flood/Apply Rescue Scene Upgrade")]
    static void ApplyActiveSceneUpgrade()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogError("[Flood] Exit Play mode before applying scene upgrades.");
            return;
        }

        Scene scene = SceneManager.GetActiveScene();
        ApplyToScene();
        EditorSceneManager.MarkSceneDirty(scene);
        AssetDatabase.SaveAssets();
        if (!EditorSceneManager.SaveScene(scene))
            throw new InvalidOperationException($"Could not save the upgraded scene '{scene.path}'.");
        Debug.Log($"[Flood] Rescue equipment, stair guidance, lighting and refuge decor applied to {scene.path}.");
    }

    public static void ApplyToCurrentScene()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Exit Play mode before applying the Flood scene upgrades.");

        ApplyToScene();
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
    }

    static void ApplyToScene()
    {
        GameManager manager = UnityEngine.Object.FindAnyObjectByType<GameManager>();
        PlayerController player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
        if (manager == null || player == null || GameObject.Find("Deck_East") == null || GameObject.Find("Deck_West") == null)
            throw new InvalidOperationException("The active scene must contain GameManager, Player, Deck_East and Deck_West.");

        UpgradeSandbagPrefab();
        RemoveLifebuoys();
        RebuildEmergencyLocker(player);
        DecorateUpperFloors();
        FixExistingFurnitureOrientations();
        FixWaterMaterial();
        manager.emergencyGuides = BuildEmergencyGuides();
        AssignEquipmentAndSiren(player);
    }

    static void UpgradeSandbagPrefab()
    {
        GameObject modelAsset = RequireAsset<GameObject>(SandbagModelPath);
        GameObject prefab = PrefabUtility.LoadPrefabContents(SandbagPrefabPath);
        if (prefab == null) throw new InvalidOperationException($"Could not load {SandbagPrefabPath}.");

        prefab.transform.localScale = Vector3.one;
        BoxCollider box = prefab.GetComponent<BoxCollider>();
        if (box == null) box = prefab.AddComponent<BoxCollider>();
        box.size = new Vector3(0.44f, 0.16f, 0.28f);
        box.center = Vector3.zero;

        foreach (Transform child in prefab.transform)
            if (child.name == "Imported Jute Sandbag") UnityEngine.Object.DestroyImmediate(child.gameObject);
        foreach (MeshRenderer renderer in prefab.GetComponents<MeshRenderer>())
            UnityEngine.Object.DestroyImmediate(renderer);
        foreach (MeshFilter filter in prefab.GetComponents<MeshFilter>())
            UnityEngine.Object.DestroyImmediate(filter);

        GameObject visual = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, prefab.transform);
        visual.name = "Imported Jute Sandbag";
        visual.transform.localPosition = Vector3.zero;
        visual.transform.localRotation = Quaternion.identity;
        FitModelToSize(visual, prefab.transform, new Vector3(0.44f, 0.16f, 0.28f));

        Material burlapMat = FloodEditorUtil.MakeMaterial("Mat_JuteSandbag", new Color(0.67f, 0.55f, 0.37f), 0.12f, 0.05f);
        foreach (Renderer r in visual.GetComponentsInChildren<Renderer>(true))
            r.sharedMaterial = burlapMat;

        PrefabUtility.SaveAsPrefabAsset(prefab, SandbagPrefabPath);
        PrefabUtility.UnloadPrefabContents(prefab);
    }

    static void RemoveLifebuoys()
    {
        HashSet<GameObject> legacyObjects = new HashSet<GameObject>();
        foreach (LifebuoyPickup pickup in UnityEngine.Object.FindObjectsByType<LifebuoyPickup>(FindObjectsInactive.Include))
            if (pickup != null) legacyObjects.Add(pickup.gameObject);
        foreach (Lifebuoy buoy in UnityEngine.Object.FindObjectsByType<Lifebuoy>(FindObjectsInactive.Include))
            if (buoy != null) legacyObjects.Add(buoy.gameObject);
        foreach (Transform item in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
            if (item != null && item.name == "WornLifebuoy") legacyObjects.Add(item.gameObject);
        foreach (GameObject legacyObject in legacyObjects)
            if (legacyObject != null) UnityEngine.Object.DestroyImmediate(legacyObject);
    }

    static void RebuildEmergencyLocker(PlayerController player)
    {
        GameObject existing = GameObject.Find("Emergency Locker");
        if (existing != null) UnityEngine.Object.DestroyImmediate(existing);
        existing = GameObject.Find("Emergency Sandbag Case");
        if (existing != null) UnityEngine.Object.DestroyImmediate(existing);

        GameObject root = new GameObject("Emergency Locker");
        // Flush against Wall_S_Below (inner face at z = -8.0): depth = 0.68 -> back at z = -8.0
        root.transform.position = new Vector3(13f, 0f, -7.66f);
        Material red = FloodEditorUtil.MakeMaterial("Mat_EmergencyLockerRed", new Color(0.62f, 0.08f, 0.045f), 0.42f, 0.35f);
        Material darkMetal = FloodEditorUtil.MakeMaterial("Mat_EmergencyLockerMetal", new Color(0.18f, 0.21f, 0.23f), 0.62f, 0.68f);
        Material shelfMaterial = FloodEditorUtil.MakeMaterial("Mat_EmergencyLockerShelf", new Color(0.36f, 0.39f, 0.42f), 0.55f, 0.55f);

        // Clean rectangular cabinet shell touching the wall
        CreatePart("Locker Back", root.transform, new Vector3(0f, 0.92f, -0.32f), new Vector3(1.28f, 1.84f, 0.04f), darkMetal);
        CreatePart("Locker Left Wall", root.transform, new Vector3(-0.62f, 0.92f, 0f), new Vector3(0.04f, 1.84f, 0.68f), red);
        CreatePart("Locker Right Wall", root.transform, new Vector3(0.62f, 0.92f, 0f), new Vector3(0.04f, 1.84f, 0.68f), red);
        CreatePart("Locker Top", root.transform, new Vector3(0f, 1.82f, 0f), new Vector3(1.28f, 0.04f, 0.68f), red);
        CreatePart("Locker Bottom", root.transform, new Vector3(0f, 0.02f, 0f), new Vector3(1.28f, 0.04f, 0.68f), darkMetal);

        Transform leftDoor = CreateDoor(root.transform, "Left locker door", -0.60f, red, darkMetal);
        Transform rightDoor = CreateDoor(root.transform, "Right locker door", 0.60f, red, darkMetal);
        AddXrSimpleInteractable(leftDoor.GetChild(0).gameObject);
        AddXrSimpleInteractable(rightDoor.GetChild(0).gameObject);
        var locker = root.AddComponent<EmergencyLocker>();
        locker.leftDoor = leftDoor;
        locker.rightDoor = rightDoor;

        GameObject contents = new GameObject("Locker Contents");
        contents.transform.SetParent(root.transform, false);
        locker.contents = contents;
        CreatePart("Lower shelf", contents.transform, new Vector3(0f, 0.56f, -0.02f), new Vector3(1.18f, 0.04f, 0.56f), shelfMaterial);
        CreatePart("Upper shelf", contents.transform, new Vector3(0f, 1.18f, -0.02f), new Vector3(1.18f, 0.04f, 0.56f), shelfMaterial);

        GameObject sandbagPrefab = RequireAsset<GameObject>(SandbagPrefabPath);
        Vector3[] bagPositions =
        {
            new Vector3(-0.36f, 0.13f, -0.04f),
            new Vector3(0f, 0.13f, -0.04f),
            new Vector3(0.36f, 0.13f, -0.04f),
            new Vector3(-0.18f, 0.29f, 0.06f),
            new Vector3(0.18f, 0.29f, 0.06f)
        };
        for (int i = 0; i < bagPositions.Length; i++)
        {
            GameObject bag = (GameObject)PrefabUtility.InstantiatePrefab(sandbagPrefab, contents.transform);
            bag.name = $"Locker Sandbag {i + 1}";
            bag.transform.localPosition = bagPositions[i];
            bag.transform.localRotation = Quaternion.Euler(0f, i * 18f - 18f, 0f);
            AddXrGrabInteractable(bag);
        }

        GameObject flashlightAsset = RequireAsset<GameObject>(FlashlightModelPath);
        GameObject flashlight = CreatePickup(contents.transform, "Emergency Flashlight", flashlightAsset,
            new Vector3(-0.30f, 1.27f, 0.02f), new Vector3(0.30f, 0.12f, 0.12f));
        Material flashlightMat = BuildFlashlightMaterial();
        foreach (Renderer r in flashlight.GetComponentsInChildren<Renderer>(true))
            r.sharedMaterial = flashlightMat;

        var pickup = flashlight.AddComponent<FlashlightPickup>();
        var flashlightCollider = flashlight.AddComponent<BoxCollider>();
        flashlightCollider.size = new Vector3(0.36f, 0.16f, 0.20f);
        AddXrSimpleInteractable(flashlight);
        GameObject beamObject = new GameObject("Flashlight Beam");
        beamObject.transform.SetParent(flashlight.transform, false);
        beamObject.transform.localPosition = new Vector3(0f, 0f, 0.15f);
        Light beam = beamObject.AddComponent<Light>();
        beam.type = LightType.Spot;
        beam.color = new Color(1f, 0.90f, 0.65f);
        beam.intensity = 6f;
        beam.range = 22f;
        beam.spotAngle = 42f;
        beam.shadows = LightShadows.Soft;
        beam.enabled = false;
        pickup.beam = beam;

        GameObject jacketAsset = RequireAsset<GameObject>(LifeJacketModelPath);
        Material jacketMat = FloodEditorUtil.MakeMaterial("Mat_LifeJacketOrange", new Color(0.95f, 0.38f, 0.05f), 0.25f, 0.05f);
        for (int i = 0; i < 2; i++)
        {
            Vector3 position = new Vector3(0.20f + i * 0.24f, 1.44f, 0.0f);
            GameObject jacket = CreatePickup(contents.transform, $"Life Jacket {i + 1}", jacketAsset,
                position, new Vector3(0.36f, 0.46f, 0.26f));
            foreach (Renderer r in jacket.GetComponentsInChildren<Renderer>(true))
                r.sharedMaterial = jacketMat;
            jacket.AddComponent<LifeJacketPickup>();
            jacket.AddComponent<BoxCollider>().size = new Vector3(0.40f, 0.50f, 0.30f);
            AddXrSimpleInteractable(jacket);
        }

        contents.SetActive(false);
        player.lifeJacketModel = SaveOrangeLifeJacketPrefab(jacketAsset, jacketMat);
        player.lifeJacketScale = 0.85f;
    }

    static GameObject SaveOrangeLifeJacketPrefab(GameObject jacketAsset, Material jacketMat)
    {
        string path = "Assets/Prefabs/Flood/LifeJacketEquipped.prefab";
        GameObject temp = (GameObject)PrefabUtility.InstantiatePrefab(jacketAsset);
        foreach (Renderer r in temp.GetComponentsInChildren<Renderer>(true))
            r.sharedMaterial = jacketMat;
        GameObject saved = PrefabUtility.SaveAsPrefabAsset(temp, path);
        UnityEngine.Object.DestroyImmediate(temp);
        return saved;
    }

    static Material BuildFlashlightMaterial()
    {
        Material mat = FloodEditorUtil.MakeMaterial("Mat_VintageFlashlight", Color.white, 0.45f, 0.35f);
        Texture2D diff = AssetDatabase.LoadAssetAtPath<Texture2D>(FlashlightDiffPath);
        if (diff != null) mat.SetTexture("_BaseMap", diff);
        Texture2D norm = AssetDatabase.LoadAssetAtPath<Texture2D>(FlashlightNormalPath);
        if (norm != null) mat.SetTexture("_BumpMap", norm);
        Texture2D metal = AssetDatabase.LoadAssetAtPath<Texture2D>(FlashlightMetalPath);
        if (metal != null) mat.SetTexture("_MetallicGlossMap", metal);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static Transform CreateDoor(Transform parent, string name, float hingeX, Material red, Material darkMetal)
    {
        GameObject hinge = new GameObject(name + " Hinge");
        hinge.transform.SetParent(parent, false);
        hinge.transform.localPosition = new Vector3(hingeX, 0f, 0.32f);

        CreatePart(name, hinge.transform, new Vector3(-hingeX * 0.5f, 0.92f, 0f),
            new Vector3(0.59f, 1.76f, 0.04f), red);
        CreatePart(name + " handle", hinge.transform, new Vector3(-hingeX * 0.1f, 0.91f, 0.04f),
            new Vector3(0.045f, 0.28f, 0.06f), darkMetal);
        return hinge.transform;
    }

    static GameObject CreatePickup(Transform parent, string name, GameObject modelAsset, Vector3 localPosition, Vector3 targetSize)
    {
        GameObject pickup = new GameObject(name);
        pickup.transform.SetParent(parent, false);
        pickup.transform.localPosition = localPosition;
        GameObject visual = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, pickup.transform);
        visual.name = "Imported Model";
        visual.transform.localPosition = Vector3.zero;
        visual.transform.localRotation = Quaternion.identity;
        FitModel(visual, pickup.transform, targetSize);
        return pickup;
    }

    static void AddXrGrabInteractable(GameObject item)
    {
        Type type = Type.GetType("UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable, Unity.XR.Interaction.Toolkit");
        if (type == null)
        {
            Debug.LogError("[Flood] XRGrabInteractable is missing. Check the XR Interaction Toolkit installation.");
            return;
        }
        if (item.GetComponent(type) == null) item.AddComponent(type);
    }

    static void AddXrSimpleInteractable(GameObject item)
    {
        Type type = Type.GetType("UnityEngine.XR.Interaction.Toolkit.Interactables.XRSimpleInteractable, Unity.XR.Interaction.Toolkit");
        if (type == null)
        {
            Debug.LogError("[Flood] XRSimpleInteractable is missing. Check the XR Interaction Toolkit installation.");
            return;
        }
        if (item.GetComponent(type) == null) item.AddComponent(type);
    }

    static void DecorateUpperFloors()
    {
        GameObject oldDecor = GameObject.Find("Upper Floor Refuge Decor");
        if (oldDecor != null) UnityEngine.Object.DestroyImmediate(oldDecor);
        GameObject root = new GameObject("Upper Floor Refuge Decor");

        PlaceOfficeProp("Sofa2", new Vector3(13.1f, 3.5f, -2.5f), 180f, root.transform);
        PlaceOfficeProp("LoungeChair", new Vector3(10.2f, 3.5f, -3.9f), 0f, root.transform);
        PlaceOfficeProp("CoffeTable", new Vector3(11.5f, 3.5f, -4.0f), 0f, root.transform);
        PlaceOfficeProp("WaterDispenser", new Vector3(14.1f, 3.5f, 5.2f), 180f, root.transform);
        PlaceOfficeProp("Plant1", new Vector3(14.15f, 3.5f, -6.0f), 0f, root.transform);
        PlaceOfficeProp("BookPile2", new Vector3(11.5f, 4.25f, -4.0f), 0f, root.transform, false);

        PlaceOfficeProp("KitchenModule", new Vector3(-13.1f, 3.5f, -4.7f), 0f, root.transform);
        PlaceOfficeProp("Sofa1", new Vector3(-9.8f, 3.5f, 0f), 180f, root.transform);
        PlaceOfficeProp("LoungeChair", new Vector3(-13.1f, 3.5f, 1.2f), 90f, root.transform);
        PlaceOfficeProp("CoffeTable", new Vector3(-11.5f, 3.5f, -1.3f), 0f, root.transform);
        PlaceOfficeProp("WaterDispenser", new Vector3(-14.1f, 3.5f, 5.1f), 0f, root.transform);
        PlaceOfficeProp("Plant2", new Vector3(-14.15f, 3.5f, -6.0f), 0f, root.transform);
    }

    static void FixExistingFurnitureOrientations()
    {
        foreach (Transform t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
        {
            if (t == null || t.parent != null) continue;
            Vector3 p = t.position;
            switch (t.name)
            {
                case "PC":
                    t.rotation = Quaternion.Euler(0f, 90f, 0f);
                    break;
                case "Clock":
                    t.rotation = Quaternion.Euler(0f, 90f, 0f);
                    break;
                case "OfficeChair":
                    if (p.x < -8f && Mathf.Abs(p.z + 2.15f) < 0.4f) t.rotation = Quaternion.Euler(0f, 90f, 0f);
                    else t.rotation = Quaternion.Euler(0f, -90f, 0f);
                    break;
                case "Printer":
                    t.rotation = Quaternion.Euler(0f, -90f, 0f);
                    break;
                case "KitchenModule":
                case "WaterDispenser":
                case "Microwave":
                case "Shelves3":
                    if (p.x < 0f && p.y < 2f) t.rotation = Quaternion.Euler(0f, 0f, 0f);
                    break;
                case "VendingMachine":
                    if (p.y < 2f) t.rotation = Quaternion.Euler(0f, p.x < 0f ? 0f : 180f, 0f);
                    break;
                case "Sofa3":
                case "Shelves1":
                case "Shelves2":
                    if (p.y < 2f) t.rotation = Quaternion.Euler(0f, 180f, 0f);
                    break;
                case "LoungeChair":
                    if (p.y < 2f) t.rotation = Quaternion.Euler(0f, p.z > -2.5f ? 90f : -90f, 0f);
                    break;
            }
        }
    }

    static void PlaceOfficeProp(string name, Vector3 position, float yaw, Transform parent, bool floorObject = true)
    {
        string path = OfficePrefabDirectory + "(Prb)" + name + ".prefab";
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (asset == null)
        {
            Debug.LogWarning($"[Flood] Refuge decoration asset not found: {path}");
            return;
        }

        GameObject prop = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
        prop.name = name;
        prop.transform.SetPositionAndRotation(Vector3.zero, Quaternion.Euler(0f, yaw, 0f));
        Bounds bounds = FloodEditorUtil.GetBounds(prop);
        prop.transform.position += new Vector3(position.x - bounds.center.x,
            floorObject ? position.y - bounds.min.y : position.y - bounds.center.y,
            position.z - bounds.center.z);
        foreach (Collider collider in prop.GetComponentsInChildren<Collider>()) collider.enabled = false;
        foreach (Transform child in prop.GetComponentsInChildren<Transform>()) child.gameObject.isStatic = true;
        NavMeshModifier modifier = prop.GetComponent<NavMeshModifier>();
        if (modifier == null) modifier = prop.AddComponent<NavMeshModifier>();
        modifier.ignoreFromBuild = true;
    }

    static void FixWaterMaterial()
    {
        Material waterMat = AssetDatabase.LoadAssetAtPath<Material>(FloodEditorUtil.GeneratedDir + "/Mat_FloodWater.mat");
        if (waterMat == null) return;
        waterMat.SetFloat("_Cull", 2f);
        waterMat.SetFloat("_ReceiveShadows", 0f);
        waterMat.EnableKeyword("_RECEIVE_SHADOWS_OFF");
        EditorUtility.SetDirty(waterMat);
    }

    static GameObject[] BuildEmergencyGuides()
    {
        GameObject existing = GameObject.Find("Emergency Stair Guides");
        if (existing != null) UnityEngine.Object.DestroyImmediate(existing);
        GameObject root = new GameObject("Emergency Stair Guides");
        GameObject[] guides =
        {
            CreateEmergencyGuide(root.transform, "East Stair Guide", new Vector3(7.85f, 4.25f, 5.45f)),
            CreateEmergencyGuide(root.transform, "West Stair Guide", new Vector3(-7.85f, 4.25f, 5.45f))
        };
        return guides;
    }

    static GameObject CreateEmergencyGuide(Transform parent, string name, Vector3 position)
    {
        GameObject guide = new GameObject(name);
        guide.transform.SetParent(parent, false);
        guide.transform.position = position;
        guide.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
        Light light = guide.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(1f, 0.52f, 0.16f);
        light.intensity = 0.65f;
        light.range = 5.5f;
        light.shadows = LightShadows.None;

        GameObject labelObject = new GameObject("Wayfinding Sign");
        labelObject.transform.SetParent(guide.transform, false);
        labelObject.transform.localPosition = new Vector3(0f, 0.16f, 0f);
        TextMeshPro label = labelObject.AddComponent<TextMeshPro>();
        label.text = "↑  HIGH GROUND";
        label.fontSize = 3.8f;
        label.fontStyle = FontStyles.Bold;
        label.alignment = TextAlignmentOptions.Center;
        label.color = new Color(1f, 0.66f, 0.22f);
        label.rectTransform.sizeDelta = new Vector2(3f, 0.55f);
        guide.SetActive(false);
        return guide;
    }

    static void AssignEquipmentAndSiren(PlayerController player)
    {
        AudioClip siren = RequireAsset<AudioClip>(SirenPath);
        AudioManager audio = UnityEngine.Object.FindAnyObjectByType<AudioManager>();
        if (audio == null) throw new InvalidOperationException("The active scene must contain an AudioManager.");
        audio.evacuationSirenClip = siren;
        if (player.lifeJacketModel == null)
            player.lifeJacketModel = RequireAsset<GameObject>(LifeJacketModelPath);
        EditorUtility.SetDirty(audio);
        EditorUtility.SetDirty(player);
    }

    static GameObject CreatePart(string name, Transform parent, Vector3 localPosition, Vector3 size, Material material)
    {
        GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
        part.name = name;
        part.transform.SetParent(parent, false);
        part.transform.localPosition = localPosition;
        part.transform.localScale = size;
        Renderer renderer = part.GetComponent<Renderer>();
        renderer.sharedMaterial = material;
        return part;
    }

    static void FitModelToSize(GameObject model, Transform parent, Vector3 targetSize)
    {
        Bounds bounds = FloodEditorUtil.GetBounds(model);
        if (bounds.size.x <= 0f || bounds.size.y <= 0f || bounds.size.z <= 0f)
            throw new InvalidOperationException($"The imported model '{model.name}' has no usable mesh bounds.");

        Vector3 s = model.transform.localScale;
        model.transform.localScale = new Vector3(
            s.x * (targetSize.x / bounds.size.x),
            s.y * (targetSize.y / bounds.size.y),
            s.z * (targetSize.z / bounds.size.z));
        bounds = FloodEditorUtil.GetBounds(model);
        model.transform.localPosition -= parent.InverseTransformPoint(bounds.center);
    }

    static void FitModel(GameObject model, Transform parent, Vector3 targetSize)
    {
        Bounds bounds = FloodEditorUtil.GetBounds(model);
        if (bounds.size.x <= 0f || bounds.size.y <= 0f || bounds.size.z <= 0f)
            throw new InvalidOperationException($"The imported model '{model.name}' has no usable mesh bounds.");

        float scale = Mathf.Min(targetSize.x / bounds.size.x, targetSize.y / bounds.size.y, targetSize.z / bounds.size.z);
        model.transform.localScale = Vector3.Scale(model.transform.localScale, Vector3.one * scale);
        bounds = FloodEditorUtil.GetBounds(model);
        model.transform.localPosition -= parent.InverseTransformPoint(bounds.center);
    }

    static T RequireAsset<T>(string path) where T : UnityEngine.Object
    {
        T asset = AssetDatabase.LoadAssetAtPath<T>(path);
        if (asset == null) throw new InvalidOperationException($"Required rescue asset is missing: {path}");
        return asset;
    }
}
