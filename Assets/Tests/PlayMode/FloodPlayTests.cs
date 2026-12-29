using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

/// <summary>
/// Automated play-mode checks of the flood game: they load the real scene and play it
/// (water, leaks, sandbags, swimming, lifebuoys, NavMesh evacuation, win / lose).
/// Run: Window > General > Test Runner > PlayMode.
/// </summary>
public class FloodPlayTests
{
    PlayerController player;

    [UnitySetUp]
    public IEnumerator Load()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene("Flood_Demo");
        yield return null;
        yield return null;
        yield return null;
        player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
        Time.timeScale = 4f;           // play faster than real time
    }

    [TearDown]
    public void Reset() { Time.timeScale = 1f; }

    static IEnumerator WaitUntil(Func<bool> cond, float gameSeconds)
    {
        float end = Time.time + gameSeconds;
        while (!cond() && Time.time < end) yield return null;
    }

    static Evacuee[] People() { return UnityEngine.Object.FindObjectsByType<Evacuee>(); }

    /// <summary>A free spot around <paramref name="target"/> from which a projectile of the given radius flies straight to it
    /// without touching furniture (the scene layout, the leaks and the people are different every run).</summary>
    static Vector3 ClearShotOrigin(Vector3 target, float distance, float radius, Component owner)
    {
        for (float d = distance; d >= 1.5f; d -= 0.5f)
            for (int i = 0; i < 8; i++)
            {
                Vector3 from = target + Quaternion.Euler(0f, i * 45f, 0f) * Vector3.right * d;
                if (Physics.CheckSphere(from, radius, ~0, QueryTriggerInteraction.Ignore)) continue;
                Vector3 to = target - from;
                if (Physics.SphereCast(from, radius, to.normalized, out RaycastHit hit, to.magnitude, ~0, QueryTriggerInteraction.Ignore)
                    && hit.collider.GetComponentInParent(owner.GetType()) != owner) continue;
                return from;
            }
        return target + Vector3.right * distance;
    }

    // ------------------------------------------------------------------------------------------------

    [UnityTest]
    public IEnumerator A_Scene_Is_Set_Up_Correctly()
    {
        Assert.NotNull(FloodManager.Instance, "FloodManager");
        Assert.NotNull(GameManager.Instance, "GameManager");
        Assert.NotNull(HUDController.Instance, "HUD");
        Assert.NotNull(AudioManager.Instance, "Audio");
        Assert.NotNull(player, "player");
        Assert.AreEqual(6, People().Length, "evacuees spawned");
        Assert.AreEqual(2, UnityEngine.Object.FindObjectsByType<RefugeZone>().Length, "refuge zones");
        Assert.AreEqual(2, FloodLeak.All.Count, "initial leaks");
        Assert.NotNull(UnityEngine.Object.FindAnyObjectByType<NavMeshSurface>().navMeshData, "baked NavMesh");
        foreach (Evacuee e in People())
            Assert.IsTrue(e.GetComponent<UnityEngine.AI.NavMeshAgent>().isOnNavMesh, e.name + " is on the NavMesh");
        Assert.AreEqual(0f, FloodManager.Instance.waterY, 0.001f);
        yield return null;
    }

    [UnityTest]
    public IEnumerator B_Water_Rises_And_Leaks_Make_It_Faster()
    {
        yield return WaitUntil(() => false, 15f);
        FloodManager fm = FloodManager.Instance;
        Assert.Greater(fm.waterY, 0.1f, "water level after 15 s");
        Assert.Greater(fm.currentRise, fm.baseRise + 0.001f, "leaks add to the rise speed");
        Assert.IsTrue(fm.waterVolume.localScale.y > 0.1f, "the visible water volume follows the level");

        foreach (FloodLeak l in FloodLeak.All.ToArray()) UnityEngine.Object.Destroy(l.gameObject);
        yield return null; yield return null;
        yield return null;
        Assert.AreEqual(fm.baseRise, fm.currentRise, 0.0005f, "without leaks only the river feeds the flood");
    }

    [UnityTest]
    public IEnumerator C_Sandbags_Seal_A_Leak()
    {
        foreach (Evacuee e in People()) e.gameObject.SetActive(false);        // wandering people would walk into the line of fire
        SandbagLauncher launcher = UnityEngine.Object.FindAnyObjectByType<SandbagLauncher>();
        FloodLeak leak = FloodLeak.All[0];
        Vector3 target = leak.transform.position + Vector3.up * 0.5f;
        Vector3 from = ClearShotOrigin(target, 3f, 0.15f, leak);
        launcher.GetComponent<Rigidbody>().isKinematic = true;
        launcher.transform.position = from;
        launcher.transform.rotation = Quaternion.LookRotation(target - from);

        string firstHit = "nothing";
        if (Physics.Raycast(launcher.nozzle.position, launcher.nozzle.forward, out RaycastHit probe, 10f, ~0, QueryTriggerInteraction.Ignore))
            firstHit = probe.collider.name + " at " + probe.distance.ToString("F2") + " m";
        Debug.Log("[C] leak at " + leak.transform.position + ", the sandbag line of fire first hits: " + firstHit);

        int shots = 0;
        var tally = new System.Collections.Generic.Dictionary<string, int>();
        while (leak != null && shots < 80)
        {
            Sandbag.lastHit = null;
            Vector3 aim = leak.GetComponent<Collider>().bounds.center;            // the player keeps aiming at the leak
            launcher.transform.rotation = Quaternion.LookRotation(aim - launcher.transform.position);
            launcher.Shoot();
            shots++;
            yield return new WaitForSeconds(launcher.fireRate + 0.02f);
            string h = Sandbag.lastHit ?? "(nothing yet)";
            tally[h] = tally.TryGetValue(h, out int c0) ? c0 + 1 : 1;
        }
        Debug.Log("[C] what the sandbags hit: " + string.Join(", ", tally.Select(kv => kv.Key + " x" + kv.Value)) + " | leak health left: " + (leak != null ? leak.health.ToString("F0") : "sealed"));
        Assert.IsTrue(leak == null, "the leak was sealed and destroyed after " + shots + " sandbags");
        Assert.Less(launcher.charge, 100f, "ammo was used");
    }

    [UnityTest]
    public IEnumerator D_Player_Swims_Runs_Out_Of_Air_And_Lifebuoy_Saves_Them()
    {
        FloodManager.Instance.waterY = 2.2f;      // deep flood
        yield return WaitUntil(() => false, 3f);
        Assert.IsTrue(player.swimming, "deep water => swimming");
        Assert.Less(player.oxygen, 85f, "oxygen drains with the head under water");
        Assert.IsTrue(FloodManager.Instance.cameraUnderwater, "underwater look is on");

        player.wearingLifebuoy = true;            // what [F] does
        yield return WaitUntil(() => false, 5f);
        Assert.IsFalse(FloodManager.Instance.cameraUnderwater, "the lifebuoy brings the head above the surface");
        Assert.Greater(player.oxygen, 85f, "oxygen recovers while floating");
        Assert.Greater(GameManager.Instance.playerHealth, 99f, "no drowning damage");
    }

    [UnityTest]
    public IEnumerator E_Full_Rescue_Everyone_Reaches_High_Ground_And_The_Game_Is_Won()
    {
        GameManager gm = GameManager.Instance;
        gm.TriggerAlarm();                                       // [E] on the alarm box
        yield return WaitUntil(() => gm.surgeActive, 5f);
        Assert.IsTrue(gm.surgeActive, "surge happened");
        Assert.IsTrue(gm.surgeBlock.activeSelf, "debris blocks the west stairs");
        yield return WaitUntil(() => false, 1f);

        Evacuee[] frightened = People().Where(e => e.frightened).ToArray();
        Assert.IsNotEmpty(frightened, "some people can not swim");
        foreach (Evacuee f in frightened) Assert.AreEqual(Evacuee.State.Panicked, f.state, f.name + " froze");

        // the others climb to the high ground by themselves (NavMesh)
        Evacuee[] able = People().Where(e => !e.frightened).ToArray();
        yield return WaitUntil(() => able.All(e => e == null || e.state == Evacuee.State.Safe), 60f);
        foreach (Evacuee e in able)
        {
            if (e == null || e.state == Evacuee.State.Safe) continue;
            var ag = e.GetComponent<UnityEngine.AI.NavMeshAgent>();
            Debug.Log("[E] " + e.name + " state=" + e.state + " pos=" + e.transform.position + " onMesh=" + ag.isOnNavMesh + " pathStatus=" + ag.pathStatus
                + " hasPath=" + ag.hasPath + " remaining=" + ag.remainingDistance + " speed=" + ag.speed + " vel=" + ag.velocity.magnitude
                + " dest=" + ag.destination + " depth=" + FloodManager.Instance.GetDepth(e.transform.position.y) + " water=" + FloodManager.Instance.waterY);
        }
        foreach (Evacuee e in able) Assert.AreEqual(Evacuee.State.Safe, e.state, e.name + " reached the refuge");

        // physical lifebuoy throw at each frozen person
        GameObject buoyPrefab = player.lifebuoyPrefab;
        foreach (Evacuee f in frightened)
        {
            Vector3 chest = f.transform.position + Vector3.up * 0.9f;
            Vector3 start = ClearShotOrigin(chest, 2.5f, 0.35f, f);
            GameObject b = UnityEngine.Object.Instantiate(buoyPrefab, start, Quaternion.identity);
            b.GetComponent<Rigidbody>().AddForce((chest - start).normalized * 12f, ForceMode.VelocityChange);
            yield return WaitUntil(() => f.rescued, 3f);
            Assert.IsTrue(f.rescued, f.name + " was rescued by the lifebuoy");
        }
        Assert.AreEqual(frightened.Length, gm.rescues, "rescue counter");

        yield return WaitUntil(() => People().All(e => e.state == Evacuee.State.Safe), 90f);
        foreach (Evacuee e in People()) Assert.AreEqual(Evacuee.State.Safe, e.state, e.name + " is safe");
        Assert.AreEqual(6, gm.evacuated, "evacuated count");
        Assert.IsFalse(gm.gameOver, "game continues until the player is safe too");

        // now the player saves themselves: walk up to the east deck
        Rigidbody rb = player.GetComponent<Rigidbody>();
        rb.position = new Vector3(11.25f, 3.7f, 0f);
        player.transform.position = rb.position;
        yield return WaitUntil(() => gm.gameOver, 5f);
        Assert.IsTrue(gm.playerSafe, "player on the high ground");
        Assert.IsTrue(gm.gameOver && gm.won, "victory");
        Assert.AreEqual(0, gm.lost);
    }

    [UnityTest]
    public IEnumerator F_Nobody_Helps_Someone_Drowns_And_The_Game_Is_Lost()
    {
        GameManager gm = GameManager.Instance;
        gm.TriggerAlarm();
        yield return WaitUntil(() => gm.gameOver, 200f);
        Assert.IsTrue(gm.gameOver && !gm.won, "defeat");
        Assert.IsTrue(gm.lost > 0 || gm.timeLeft <= 0f, "someone drowned or time ran out");
    }

    [UnityTest]
    public IEnumerator H_Input_System_Actions_Move_And_Jump_The_Player()
    {
        InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;      // batch mode: the editor window has no focus
        Keyboard kb = InputSystem.AddDevice<Keyboard>();
        try
        {
            Vector3 start = player.transform.position;
            InputSystem.QueueStateEvent(kb, new KeyboardState(Key.W));          // "Move" action, forward
            InputSystem.Update();
            yield return null;
            Assert.IsTrue(kb.wKey.isPressed, "the simulated W key is down (focused=" + Application.isFocused + ")");
            yield return WaitUntil(() => false, 1.0f);
            float moved = Vector3.Dot(player.transform.position - start, player.transform.forward);
            Assert.Greater(moved, 2f, "holding W moves the player forward (action Move); velocity=" + player.GetComponent<Rigidbody>().linearVelocity
                + " kinematic=" + player.GetComponent<Rigidbody>().isKinematic + " timeScale=" + Time.timeScale);

            float y0 = player.transform.position.y, maxY = y0;
            InputSystem.QueueStateEvent(kb, new KeyboardState(Key.W, Key.Space));   // "Jump" action performed
            InputSystem.Update();
            float end = Time.time + 0.6f;
            while (Time.time < end) { maxY = Mathf.Max(maxY, player.transform.position.y); yield return null; }
            Assert.Greater(maxY, y0 + 0.3f, "Space makes the player jump (AddForce Impulse)");
        }
        finally
        {
            InputSystem.QueueStateEvent(kb, new KeyboardState());
            InputSystem.Update();
            InputSystem.RemoveDevice(kb);
        }
    }

    [UnityTest]
    public IEnumerator I_Hud_Is_Data_Bound_And_Logs_Events_In_A_ListView()
    {
        var doc = HUDController.Instance.GetComponent<UIDocument>();
        var bar = doc.rootVisualElement.Q<ProgressBar>("health-bar");
        var log = doc.rootVisualElement.Q<ListView>("log-list");
        Assert.NotNull(bar, "health bar"); Assert.NotNull(log, "log list");

        GameManager.Instance.playerHealth = 40f;
        GameManager.Instance.Log("test line");
        yield return WaitUntil(() => false, 0.5f);
        Assert.AreEqual(40f, bar.value, 0.5f, "the bar follows HudData through the data binding");
        Assert.GreaterOrEqual(log.itemsSource.Count, 1, "the ListView shows the mission log");
        Assert.IsTrue(doc.rootVisualElement.Q<Label>("timer-label").text.Contains(":"), "timer label");
    }

    [UnityTest]
    public IEnumerator J_Main_Menu_Buttons_Work()
    {
        SceneManager.LoadScene("MainMenu");
        yield return null; yield return null; yield return null;
        var doc = UnityEngine.Object.FindAnyObjectByType<UIDocument>();
        var root = doc.rootVisualElement;
        var play = root.Q<Button>("play-button");
        var options = root.Q<Button>("options-button");
        Assert.NotNull(play); Assert.NotNull(options); Assert.NotNull(root.Q<Button>("quit-button"));
        Assert.NotNull(root.Q<Slider>("volume-slider")); Assert.NotNull(root.Q<Toggle>("mute-toggle"));

        Click(options);
        yield return null;
        Assert.IsFalse(root.Q<VisualElement>("options-panel").ClassListContains("hidden"), "Options opens the options panel");
        Click(root.Q<Button>("back-button"));
        yield return null;
        Assert.IsTrue(root.Q<VisualElement>("options-panel").ClassListContains("hidden"));

        Click(play);
        yield return WaitUntil(() => SceneManager.GetActiveScene().name == "Flood_Demo", 5f);
        yield return null;
        Assert.AreEqual("Flood_Demo", SceneManager.GetActiveScene().name, "Play loads the game scene");
    }

    static void Click(Button b)
    {
        using (var e = NavigationSubmitEvent.GetPooled()) { e.target = b; b.SendEvent(e); }
    }

    // ------------------------------------------------------------------------------------------------

    [UnityTest]
    public IEnumerator G_Screenshots()
    {
        string dir = Environment.GetEnvironmentVariable("FLOOD_SHOT_DIR");
        if (string.IsNullOrEmpty(dir)) Assert.Ignore("FLOOD_SHOT_DIR not set");
        Directory.CreateDirectory(dir);
        Time.timeScale = 1f;
        GameManager.Instance.timeLimit = 9999f; GameManager.Instance.timeLeft = 9999f;

        Camera main = Camera.main;
        var camGo = new GameObject("ShotCam");
        camGo.tag = "MainCamera";
        Camera cam = camGo.AddComponent<Camera>();
        cam.fieldOfView = 70f; cam.farClipPlane = 400f;
        camGo.AddComponent<AudioListener>().enabled = false;
        main.enabled = false;

        GameObject roof = GameObject.Find("Roof");

        yield return Shot(cam, dir, "01_player_start", main.transform.position, main.transform.rotation);

        roof.SetActive(false);
        yield return Shot(cam, dir, "02_topdown", new Vector3(0f, 34f, -3f), Quaternion.Euler(86f, 0f, 0f));
        roof.SetActive(true);

        yield return Shot(cam, dir, "03_hall_west", new Vector3(-6f, 1.7f, -6.5f), Quaternion.LookRotation(new Vector3(0.7f, 0.05f, 0.7f)));
        yield return Shot(cam, dir, "04_hall_east", new Vector3(6f, 1.7f, -6.5f), Quaternion.LookRotation(new Vector3(-0.5f, 0.1f, 0.8f)));
        yield return Shot(cam, dir, "05_stairs_east", new Vector3(-1f, 1.7f, 3.5f), Quaternion.LookRotation(new Vector3(1f, 0.25f, 0.45f)));
        yield return Shot(cam, dir, "06_lounge", new Vector3(9f, 1.7f, 4f), Quaternion.LookRotation(new Vector3(0.7f, -0.05f, -0.7f)));
        yield return Shot(cam, dir, "07_kitchen", new Vector3(-9f, 1.7f, 5f), Quaternion.LookRotation(new Vector3(-0.6f, -0.05f, -0.8f)));
        yield return Shot(cam, dir, "08_deck", new Vector3(9f, 4.9f, 5.5f), Quaternion.LookRotation(new Vector3(0.6f, -0.35f, -0.7f)));

        foreach (Evacuee p in People()) Debug.Log("[G] " + Describe(p));

        // people, close up: standing around before the flood
        int shown = 0;
        foreach (Evacuee who in People().OrderBy(e => e.name))
        {
            if (shown++ >= 4) break;
            yield return CloseUp(cam, dir, "08b_person_dry_" + shown, who);
        }

        FloodManager.Instance.waterY = 1.1f;
        GameManager.Instance.TriggerAlarm();
        yield return new WaitForSeconds(4f);
        yield return Shot(cam, dir, "09_flood_hall", new Vector3(-6f, 1.7f, -6.5f), Quaternion.LookRotation(new Vector3(0.7f, -0.1f, 0.7f)));
        yield return Shot(cam, dir, "10_flood_people", new Vector3(0f, 2.6f, 0.5f), Quaternion.LookRotation(new Vector3(0f, -0.35f, -1f)));
        GameManager.Instance.SendMessage("TriggerSurge");         // the people who can not swim freeze and call for help
        yield return new WaitForSeconds(1.5f);
        foreach (Evacuee p in People()) Debug.Log("[G-after-surge] " + Describe(p));
        Evacuee frozen = People().FirstOrDefault(e => e.state == Evacuee.State.Panicked);
        if (frozen != null) yield return CloseUp(cam, dir, "10b_person_panic_help", frozen);
        FloodManager.Instance.waterY = 2.0f;
        yield return new WaitForSeconds(1.5f);
        Evacuee swimmer = People().FirstOrDefault(e => e.state == Evacuee.State.Evacuating);
        if (swimmer != null) yield return CloseUp(cam, dir, "10c_person_swimming", swimmer);
        yield return Shot(cam, dir, "11_underwater", new Vector3(-6f, 1.2f, -6.5f), Quaternion.LookRotation(new Vector3(0.7f, 0.0f, 0.7f)));
        yield return Shot(cam, dir, "12_flood_topdown", new Vector3(0f, 6.6f, 0f), Quaternion.Euler(75f, 0f, 0f));
    }

    static string Describe(Evacuee e)
    {
        Animator a = e.GetComponentInChildren<Animator>();
        var smrs = e.GetComponentsInChildren<SkinnedMeshRenderer>();
        string clip = "-";
        if (a != null && a.runtimeAnimatorController != null && a.GetCurrentAnimatorClipInfo(0).Length > 0) clip = a.GetCurrentAnimatorClipInfo(0)[0].clip.name;
        string meshes = string.Join(",", smrs.Select(s => s.name + (s.enabled ? "" : "(off)") + (s.isVisible ? "+" : "-")));
        return e.name + " model=" + (a != null ? a.gameObject.name : "none") + " state=" + e.state + " clip=" + clip + " pos=" + e.transform.position
            + " modelScale=" + (e.transform.Find("Model") != null ? e.transform.Find("Model").localScale.ToString() : "?") + " smr=[" + meshes + "]";
    }

    IEnumerator CloseUp(Camera cam, string dir, string name, Evacuee e)
    {
        Vector3 chest = e.transform.position + Vector3.up * 1.0f;
        Vector3 from = ClearShotOrigin(chest, 3.2f, 0.3f, e);              // a spot with a free view of the person
        from.y = Mathf.Max(chest.y + 0.4f, FloodManager.Instance.waterY + 0.5f);      // above the surface
        yield return Shot(cam, dir, name, from, Quaternion.LookRotation(chest - from));
    }

    IEnumerator Shot(Camera cam, string dir, string name, Vector3 pos, Quaternion rot)
    {
        cam.transform.SetPositionAndRotation(pos, rot);
        FloodManager.Instance.waterVolume.GetComponent<Renderer>();      // keep the underwater fog logic in sync with the shot camera
        for (int i = 0; i < 6; i++) yield return null;
        // render the camera into a texture (works in batch mode, where there is no game window to capture)
        const int W = 1600, H = 900;
        var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
        tex.Apply();
        RenderTexture.active = null;
        cam.targetTexture = null;
        File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
        UnityEngine.Object.Destroy(tex);
        UnityEngine.Object.Destroy(rt);
    }
}
