using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Turns any imported character (Asset Store, Mixamo, Asset Forge export...) into a ready-to-use "Evacuee":
///   * finds idle / walk / run / swim / panic / drown / cheer clips in the project and wires an Animator Controller
///   * builds a prefab with NavMeshAgent, collider, Evacuee script, help label
/// Menu: Tools > Flood > Characters
/// </summary>
public static class CharacterSetup
{
    static readonly string[] Idle  = { "idle", "stand", "breath" };
    static readonly string[] Walk  = { "walk" };
    static readonly string[] Run   = { "run", "jog", "sprint" };
    static readonly string[] Swim  = { "swim", "tread", "float", "paddle", "wade" };
    static readonly string[] Panic = { "panic", "scared", "fear", "cry", "help", "terror", "afraid", "wave", "hit", "react" };
    static readonly string[] Drown = { "drown", "death", "dying", "die", "knock", "fall", "sad", "defeat" };
    static readonly string[] Cheer = { "cheer", "victory", "celebrat", "happy", "clap", "dance", "agree", "jump", "win" };
    static readonly string[] Avoid = { "back", "left", "right", "strafe", "turn", "crouch", "injured", "start", "stop", "to_", "idle_to", "tpose", "t-pose", "t_pose",
                                       "gun", "attack", "sword", "shoot", "punch", "kick", "duck", "roll", "land" };

    /// <summary>True when the Drown clip is a real "Death" animation (the body then lies down by itself: no extra tilt in code).</summary>
    static bool drownIsDeathClip;

    /// <summary>Clips that must loop (Loop Time, course "Animation"); one-shot clips (death, jump, hit...) must not.</summary>
    static readonly string[] LoopingNames = { "idle", "walk", "run", "jog", "sprint", "swim", "wave", "dance", "sit" };

    struct ClipInfo { public AnimationClip clip; public string path; }

    const string GeneratedClipDir = "Assets/Characters/Generated";

    // ------------------------------------------------------------------ menu

    [MenuItem("Tools/Flood/Characters/Setup From Selection")]
    static void SetupFromSelection()
    {
        int n = 0;
        foreach (Object o in Selection.objects)
        {
            GameObject go = o as GameObject;
            if (go == null) continue;
            if (Setup(go) != null) n++;
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"[Flood] {n} character prefab(s) created in {FloodEditorUtil.CharacterDir}");
    }

    [MenuItem("Tools/Flood/Characters/Auto-Find And Setup All")]
    public static int AutoSetupAll()
    {
        int n = 0;
        foreach (GameObject model in FindCharacterModels())
            if (Setup(model) != null) n++;
        AssetDatabase.SaveAssets();
        Debug.Log($"[Flood] {n} character prefab(s) created in {FloodEditorUtil.CharacterDir}");
        return n;
    }

    /// <summary>Models / prefabs in the project that contain a skinned mesh (= real characters, not furniture).</summary>
    public static List<GameObject> FindCharacterModels()
    {
        var result = new List<GameObject>();
        var seen = new HashSet<string>();
        // t:GameObject = prefabs, FBX models and glTF/glb characters (imported by glTFast)
        foreach (string guid in AssetDatabase.FindAssets("t:GameObject", new[] { "Assets" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (path.StartsWith(FloodEditorUtil.PrefabDir) || path.Contains("/nappin/") || path.Contains("TextMesh Pro")) continue;
            GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (go == null || go.GetComponentInChildren<SkinnedMeshRenderer>(true) == null) continue;
            // prefab variants of one FBX would give the same character twice: keep the first per name
            if (!seen.Add(go.name.ToLowerInvariant())) continue;
            result.Add(go);
        }
        return result;
    }

    // ------------------------------------------------------------------ main

    public static GameObject Setup(GameObject modelAsset)
    {
        FloodEditorUtil.EnsureFolder(FloodEditorUtil.CharacterDir);
        string safeName = modelAsset.name.Replace(' ', '_');
        string modelPath = AssetDatabase.GetAssetPath(modelAsset);

        ConfigureModelClips(modelPath);          // Loop Time on idle / walk / run..., off on death / jump
        modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);      // the re-import replaced the asset objects
        AnimatorController controller = BuildController(safeName, modelAsset, modelPath);

        GameObject root = new GameObject("Evacuee_" + safeName);
        GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, root.transform);
        model.name = "Model";
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.identity;

        // animator
        Animator anim = model.GetComponentInChildren<Animator>();
        if (anim == null) anim = model.AddComponent<Animator>();
        if (anim.avatar == null)
            anim.avatar = AssetDatabase.LoadAllAssetsAtPath(modelPath).OfType<Avatar>().FirstOrDefault();
        anim.runtimeAnimatorController = controller;
        anim.applyRootMotion = false;

        // normalise the height to ~1.8 m (assets come in all sizes)
        Bounds b = FloodEditorUtil.GetBounds(model);
        if (b.size.y > 0.05f && (b.size.y < 1.5f || b.size.y > 2.1f))
        {
            float k = 1.8f / b.size.y;
            model.transform.localScale = Vector3.one * k;
        }
        // feet on the ground
        b = FloodEditorUtil.GetBounds(model);
        model.transform.position += Vector3.up * (root.transform.position.y - b.min.y);

        AddEvacuee(root);
        // a real "Death" clip already lies the body down: no extra face-down tilt from CharacterAnim
        if (drownIsDeathClip) root.GetComponent<CharacterAnim>().drownPitch = 0f;
        string prefabPath = $"{FloodEditorUtil.CharacterDir}/Evacuee_{safeName}.prefab";
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        Object.DestroyImmediate(root);
        return prefab;
    }

    /// <summary>A capsule person, used only when no character asset has been imported yet.</summary>
    public static GameObject CreatePlaceholder()
    {
        FloodEditorUtil.EnsureFolder(FloodEditorUtil.CharacterDir);
        string prefabPath = $"{FloodEditorUtil.CharacterDir}/Evacuee_PLACEHOLDER_capsule.prefab";
        GameObject root = new GameObject("Evacuee_PLACEHOLDER");
        GameObject cap = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        cap.name = "Model";
        Object.DestroyImmediate(cap.GetComponent<Collider>());
        cap.transform.SetParent(root.transform, false);
        cap.transform.localPosition = Vector3.up * 0.9f;
        cap.transform.localScale = new Vector3(0.6f, 0.9f, 0.6f);
        cap.GetComponent<Renderer>().sharedMaterial = FloodEditorUtil.MakeMaterial("Mat_Placeholder_Person", new Color(0.95f, 0.75f, 0.2f));
        AddEvacuee(root);
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        Object.DestroyImmediate(root);
        return prefab;
    }

    static void AddEvacuee(GameObject root)
    {
        root.tag = "Evacuee";

        var agent = root.AddComponent<NavMeshAgent>();
        agent.radius = 0.35f;
        agent.height = 1.8f;
        agent.baseOffset = 0f;
        agent.speed = 2.2f;
        agent.acceleration = 8f;
        agent.angularSpeed = 240f;
        agent.stoppingDistance = 0.3f;
        agent.avoidancePriority = 50;

        var col = root.AddComponent<CapsuleCollider>();
        col.radius = 0.35f;
        col.height = 1.8f;
        col.center = new Vector3(0f, 0.9f, 0f);

        var rb = root.AddComponent<Rigidbody>();
        rb.isKinematic = true;          // moved by the NavMeshAgent, still sends trigger / collision events
        rb.useGravity = false;

        var ev = root.AddComponent<Evacuee>();
        root.AddComponent<CharacterAnim>();
        root.AddComponent<VisionSensor>();            // perception: sees burst drains

        // "HELP! 12" above the head
        var labelGo = new GameObject("HelpLabel");
        labelGo.transform.SetParent(root.transform, false);
        labelGo.transform.localPosition = new Vector3(0f, 2.3f, 0f);
        var tmp = labelGo.AddComponent<TextMeshPro>();
        tmp.text = "HELP!";
        tmp.fontSize = 3.5f;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = new Color(1f, 0.25f, 0.2f);
        tmp.fontStyle = FontStyles.Bold;
        tmp.rectTransform.sizeDelta = new Vector2(4f, 1f);
        labelGo.AddComponent<Billboard>();
        ev.helpLabel = tmp;
    }

    // ------------------------------------------------------------------ animator controller

    static AnimatorController BuildController(string name, GameObject modelAsset, string modelPath)
    {
        string path = $"{FloodEditorUtil.CharacterDir}/{name}.controller";
        AssetDatabase.DeleteAsset(path);
        var ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);

        ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
        ctrl.AddParameter("Swimming", AnimatorControllerParameterType.Bool);
        ctrl.AddParameter("Panic", AnimatorControllerParameterType.Bool);
        ctrl.AddParameter("Drowning", AnimatorControllerParameterType.Bool);
        ctrl.AddParameter("Rescued", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("Cheer", AnimatorControllerParameterType.Trigger);

        // only clips that fit this skeleton (same bone names / paths) can be used
        HashSet<string> bonePaths = TransformPaths(modelAsset);
        // (generated clips are never searched: they are rebuilt for every character, arm bone axes differ from one rig to another)
        List<ClipInfo> all = LoadAllClips().Where(ci => !ci.path.StartsWith(GeneratedClipDir) && Compatible(ci.clip, bonePaths)).ToList();
        AnimationClip idle  = Find(all, modelPath, Idle);
        AnimationClip walk  = Find(all, modelPath, Walk) ?? idle;
        AnimationClip run   = Find(all, modelPath, Run) ?? walk;
        AnimationClip swim  = Find(all, modelPath, Swim) ?? walk;

        // no "scared / call for help" clip in the pack? make one from the idle clip (arms up, waving)
        AnimationClip panic = Find(all, modelPath, Panic);
        if (panic == null && idle != null) panic = MakeHelpWave(name, modelAsset, idle);
        panic = panic ?? idle;

        AnimationClip drown = Find(all, modelPath, Drown) ?? swim;
        drownIsDeathClip = drown != null && drown.name.ToLowerInvariant().Contains("death");
        AnimationClip cheer = Find(all, modelPath, Cheer) ?? idle;
        if (idle == null)
            Debug.LogWarning($"[Flood] No animation clips found for '{name}'. Import an animation pack (idle/walk/run) and run the menu again.");
        else
            Debug.Log($"[Flood] '{name}' clips -> idle:{idle.name} walk:{walk.name} run:{run.name} swim:{swim.name} panic:{panic.name} drown:{drown.name} cheer:{cheer.name}");

        AnimatorStateMachine sm = ctrl.layers[0].stateMachine;

        AnimatorState loco = ctrl.CreateBlendTreeInController("Locomotion", out BlendTree tree);
        tree.blendType = BlendTreeType.Simple1D;
        tree.blendParameter = "Speed";
        tree.useAutomaticThresholds = false;
        if (idle != null) tree.AddChild(idle, 0f);
        if (walk != null) tree.AddChild(walk, 1.2f);
        if (run != null && run != walk) tree.AddChild(run, 3.4f);
        sm.defaultState = loco;

        AnimatorState sSwim = AddState(sm, "Swim", swim);
        AnimatorState sPanic = AddState(sm, "Panic", panic);
        AnimatorState sDrown = AddState(sm, "Drown", drown);
        AnimatorState sCheer = AddState(sm, "Cheer", cheer);
        AnimatorState sRescued = AddState(sm, "Rescued", cheer);

        Transition(loco, sSwim, "Swimming", true);
        Transition(sSwim, loco, "Swimming", false);
        Transition(loco, sPanic, "Panic", true);
        Transition(sSwim, sPanic, "Panic", true);
        Transition(sPanic, loco, "Panic", false);

        AnimatorStateTransition any = sm.AddAnyStateTransition(sDrown);
        any.AddCondition(AnimatorConditionMode.If, 0, "Drowning");
        any.hasExitTime = false; any.duration = 0.25f; any.canTransitionToSelf = false;

        any = sm.AddAnyStateTransition(sCheer);
        any.AddCondition(AnimatorConditionMode.If, 0, "Cheer");
        any.hasExitTime = false; any.duration = 0.25f; any.canTransitionToSelf = false;

        any = sm.AddAnyStateTransition(sRescued);
        any.AddCondition(AnimatorConditionMode.If, 0, "Rescued");
        any.hasExitTime = false; any.duration = 0.2f; any.canTransitionToSelf = false;

        AnimatorStateTransition back = sRescued.AddTransition(loco);
        back.hasExitTime = true; back.exitTime = 0.9f; back.duration = 0.25f;

        EditorUtility.SetDirty(ctrl);
        return ctrl;
    }

    static AnimatorState AddState(AnimatorStateMachine sm, string name, AnimationClip clip)
    {
        AnimatorState s = sm.AddState(name);
        s.motion = clip;
        return s;
    }

    static void Transition(AnimatorState from, AnimatorState to, string param, bool value)
    {
        AnimatorStateTransition t = from.AddTransition(to);
        t.AddCondition(value ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, 0, param);
        t.hasExitTime = false;
        t.duration = 0.2f;
    }

    // ------------------------------------------------------------------ FBX import settings

    /// <summary>
    /// FBX animation takes come in with "Loop Time" off. Walking in a loop needs it on, a death animation needs it off
    /// (this is the Inspector > Animation tab > Loop Time checkbox of the course).
    /// </summary>
    static void ConfigureModelClips(string modelPath)
    {
        var importer = AssetImporter.GetAtPath(modelPath) as ModelImporter;
        if (importer == null) return;          // not an FBX (prefab...)

        ModelImporterClipAnimation[] clips = importer.clipAnimations;
        if (clips == null || clips.Length == 0) clips = importer.defaultClipAnimations;
        bool changed = false;
        foreach (ModelImporterClipAnimation c in clips)
        {
            string n = c.name.ToLowerInvariant();
            int bar = n.LastIndexOf('|');
            if (bar >= 0) n = n.Substring(bar + 1);
            bool loop = LoopingNames.Any(k => n.Contains(k));
            if (c.loopTime != loop) { c.loopTime = loop; changed = true; }
            c.loopPose = loop;
            c.lockRootPositionXZ = true;       // animations stay in place: the NavMeshAgent moves the character
            c.lockRootHeightY = true;
            c.keepOriginalPositionXZ = false;
        }
        if (changed || importer.clipAnimations == null || importer.clipAnimations.Length == 0)
        {
            importer.clipAnimations = clips;
            importer.SaveAndReimport();
        }
    }

    // ------------------------------------------------------------------ skeleton compatibility

    /// <summary>Every transform path below the model root (what a clip's curves are bound to).</summary>
    static HashSet<string> TransformPaths(GameObject asset)
    {
        var set = new HashSet<string>();
        void Walk(Transform t, string prefix)
        {
            foreach (Transform c in t)
            {
                string p = prefix.Length == 0 ? c.name : prefix + "/" + c.name;
                set.Add(p);
                Walk(c, p);
            }
        }
        Walk(asset.transform, "");
        return set;
    }

    /// <summary>A clip can drive a model when (at least half of) its curves point at bones the model has.
    /// Humanoid (muscle) clips have no transform curves: they work on any humanoid avatar.</summary>
    static bool Compatible(AnimationClip clip, HashSet<string> paths)
    {
        if (clip.humanMotion) return true;
        EditorCurveBinding[] bindings = AnimationUtility.GetCurveBindings(clip);
        if (bindings.Length == 0) return false;
        int ok = 0;
        foreach (EditorCurveBinding b in bindings)
            if (b.path.Length == 0 || paths.Contains(b.path)) ok++;
        return ok >= bindings.Length * 0.5f;
    }

    // ------------------------------------------------------------------ generated "help" clip

    /// <summary>
    /// Builds a "frozen with fear, waving both arms for help" clip from an idle clip of the same skeleton:
    /// it copies the idle curves and replaces the two upper-arm rotations by a raised, waving arm.
    /// The raising axis is found numerically (the axis that puts the hand highest), so it works for any Mixamo-style rig.
    /// </summary>
    static AnimationClip MakeHelpWave(string name, GameObject modelAsset, AnimationClip idle)
    {
        FloodEditorUtil.EnsureFolder(GeneratedClipDir);
        string path = $"{GeneratedClipDir}/HelpWave_{name}.anim";
        AssetDatabase.DeleteAsset(path);

        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset);
        try
        {
            Transform leftArm = FindBone(inst.transform, "LeftArm");
            Transform rightArm = FindBone(inst.transform, "RightArm");
            Transform leftHand = FindBone(inst.transform, "LeftHand");
            Transform rightHand = FindBone(inst.transform, "RightHand");
            if (leftArm == null || rightArm == null || leftHand == null || rightHand == null)
            {
                Debug.LogWarning($"[Flood] '{name}': no LeftArm/RightArm/LeftHand/RightHand bones, cannot generate a help clip.");
                return null;
            }

            idle.SampleAnimation(inst, 0f);
            Quaternion restL = leftArm.localRotation, restR = rightArm.localRotation;

            // find, for each arm, the local axis + sign that lifts the hand the most
            Quaternion bestL = BestRaise(leftArm, leftHand, restL, out Vector3 axisL);
            Quaternion bestR = BestRaise(rightArm, rightHand, restR, out Vector3 axisR);

            var clip = new AnimationClip { name = "HelpWave_" + name, frameRate = 30f };

            // 1) everything from the idle clip...
            string leftPath = AnimationUtility.CalculateTransformPath(leftArm, inst.transform);
            string rightPath = AnimationUtility.CalculateTransformPath(rightArm, inst.transform);
            foreach (EditorCurveBinding b in AnimationUtility.GetCurveBindings(idle))
            {
                if ((b.path == leftPath || b.path == rightPath)
                    && (b.propertyName.StartsWith("m_LocalRotation") || b.propertyName.StartsWith("localEuler"))) continue;   // ...except the upper arms
                AnimationUtility.SetEditorCurve(clip, b, AnimationUtility.GetEditorCurve(idle, b));
            }

            // 2) raised, waving arms: raise angle 150 degrees +/- 22 degrees, the two arms in opposite phase
            const float duration = 0.9f;
            const int steps = 9;
            var lx = new AnimationCurve(); var ly = new AnimationCurve(); var lz = new AnimationCurve(); var lw = new AnimationCurve();
            var rx = new AnimationCurve(); var ry = new AnimationCurve(); var rz = new AnimationCurve(); var rw = new AnimationCurve();
            for (int i = 0; i <= steps; i++)
            {
                float t = duration * i / steps;
                float wave = Mathf.Sin(2f * Mathf.PI * i / steps);
                Quaternion ql = restL * Quaternion.AngleAxis(150f + 22f * wave, axisL);
                Quaternion qr = restR * Quaternion.AngleAxis(150f - 22f * wave, axisR);
                lx.AddKey(t, ql.x); ly.AddKey(t, ql.y); lz.AddKey(t, ql.z); lw.AddKey(t, ql.w);
                rx.AddKey(t, qr.x); ry.AddKey(t, qr.y); rz.AddKey(t, qr.z); rw.AddKey(t, qr.w);
            }
            SetQuat(clip, leftPath, lx, ly, lz, lw);
            SetQuat(clip, rightPath, rx, ry, rz, rw);

            AnimationClipSettings s = AnimationUtility.GetAnimationClipSettings(clip);
            s.loopTime = true;
            AnimationUtility.SetAnimationClipSettings(clip, s);
            clip.wrapMode = WrapMode.Loop;

            AssetDatabase.CreateAsset(clip, path);
            Debug.Log($"[Flood] generated '{clip.name}' (arms raise on axes {axisL} / {axisR})");
            return clip;
        }
        finally { Object.DestroyImmediate(inst); }
    }

    /// <summary>Finds a bone by its Mixamo-style short name or by the Blender-style alias ("LeftArm" or "UpperArm.L").</summary>
    static Transform FindBone(Transform root, string shortName)
    {
        string alias = shortName switch
        {
            "LeftArm" => "UpperArm.L", "RightArm" => "UpperArm.R",
            "LeftHand" => "Palm.L", "RightHand" => "Palm.R",
            _ => shortName
        };
        string wantA = Norm(shortName), wantB = Norm(alias);
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            string n = t.name;
            int colon = n.LastIndexOf(':');
            if (colon >= 0) n = n.Substring(colon + 1);                  // "mixamorig:LeftArm" -> "LeftArm"
            string nn = Norm(n);                                         // "UpperArm.L" / "UpperArm_L" -> "upperarml"
            if (nn == wantA || nn == wantB) return t;
        }
        return null;
    }

    static string Norm(string s) { return new string(s.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant(); }

    static Quaternion BestRaise(Transform arm, Transform hand, Quaternion rest, out Vector3 bestAxis)
    {
        Vector3[] axes = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        float bestY = float.MinValue;
        bestAxis = Vector3.forward;
        Quaternion best = rest;
        foreach (Vector3 axis in axes)
        {
            arm.localRotation = rest * Quaternion.AngleAxis(150f, axis);
            float y = hand.position.y;
            if (y > bestY) { bestY = y; bestAxis = axis; best = arm.localRotation; }
        }
        arm.localRotation = rest;
        return best;
    }

    static void SetQuat(AnimationClip clip, string path, AnimationCurve x, AnimationCurve y, AnimationCurve z, AnimationCurve w)
    {
        clip.SetCurve(path, typeof(Transform), "localRotation.x", x);
        clip.SetCurve(path, typeof(Transform), "localRotation.y", y);
        clip.SetCurve(path, typeof(Transform), "localRotation.z", z);
        clip.SetCurve(path, typeof(Transform), "localRotation.w", w);
    }

    // ------------------------------------------------------------------ clip search

    static List<ClipInfo> LoadAllClips()
    {
        var list = new List<ClipInfo>();
        foreach (string guid in AssetDatabase.FindAssets("t:AnimationClip", new[] { "Assets" }))
        {
            string p = AssetDatabase.GUIDToAssetPath(guid);
            if (p.StartsWith(FloodEditorUtil.PrefabDir)) continue;
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(p))
            {
                AnimationClip c = o as AnimationClip;
                if (c != null && !c.name.StartsWith("__preview__")) list.Add(new ClipInfo { clip = c, path = p });
            }
        }
        return list;
    }

    static AnimationClip Find(List<ClipInfo> clips, string modelPath, string[] keywords)
    {
        string modelDir = System.IO.Path.GetDirectoryName(modelPath)?.Replace('\\', '/') ?? "";
        AnimationClip best = null;
        int bestScore = int.MinValue;
        foreach (ClipInfo ci in clips)
        {
            string n = ci.clip.name.ToLowerInvariant();
            int bar = n.LastIndexOf('|');
            if (bar >= 0) n = n.Substring(bar + 1);                 // FBX takes are named "CharacterArmature|Walk"
            int score = int.MinValue;
            foreach (string k in keywords)
                if (n.Contains(k)) { score = 100 - n.IndexOf(k); break; }
            if (score == int.MinValue) continue;

            foreach (string a in Avoid) if (n.Contains(a) && !keywords.Contains(a)) score -= 40;
            if (ci.path == modelPath) score += 30;
            else if (ci.path.StartsWith(modelDir)) score += 15;
            score -= Mathf.RoundToInt(n.Length * 0.5f);              // simpler name wins ("Walk" over "Walk_Injured_Left")

            if (score > bestScore) { bestScore = score; best = ci.clip; }
        }
        return best;
    }
}
