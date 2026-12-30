using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.SceneManagement;

public class GameManager : MonoBehaviour
{
    public static GameManager Instance;

    [Header("Settings")]
    public float timeLimit = 150f;
    public float surgeDelayAfterAlarm = 2.5f;
    public float autoSurgeTime = 50f;       // the surge happens anyway if nobody sounds the alarm
    public int allowedLosses = 0;
    public GameObject surgeBlock;
    public Light mainLight;
    public Light[] interiorLights;
    public GameObject[] emergencyGuides;

    [Header("State (read-only)")]
    public float timeLeft;
    public float playerHealth = 100f;
    public bool alarmOn;
    public bool surgeActive;
    public bool gameOver;
    public bool won;
    public bool playerSafe;
    public int totalEvacuees;
    public int evacuated;
    public int lost;

    /// <summary>Mission log shown in the end screen (a ListView in the HUD).</summary>
    public readonly System.Collections.Generic.List<string> eventLog = new System.Collections.Generic.List<string>();

    string drownReason = "You drowned.";
    bool evacuationSirenScheduled;

    void Awake()
    {
        Instance = this;
        Time.timeScale = 1f;
        // If the NavMesh was not baked in the editor, bake it now
        NavMeshSurface surface = FindAnyObjectByType<NavMeshSurface>();
        if (surface != null && surface.navMeshData == null) surface.BuildNavMesh();
    }

    void Start()
    {
        timeLeft = timeLimit;
        if (surgeBlock != null) surgeBlock.SetActive(false);

        // Evacuees exist from the very start and wait for the alarm
        totalEvacuees = FindAnyObjectByType<EvacueeSpawner>().SpawnAll();

        Say("FLASH FLOOD! Pull the alarm, plug the leaks and reach the high ground.", 6f);
    }

    void Update()
    {
        if (gameOver) return;

        timeLeft -= Time.deltaTime;
        if (!surgeActive && timeLimit - timeLeft >= autoSurgeTime) TriggerSurge();
        if (!evacuationSirenScheduled && timeLeft <= 0f) End(false, "The building was flooded before help arrived.");
    }

    public void Say(string msg, float seconds)
    {
        if (HUDController.Instance != null) HUDController.Instance.ShowMessage(msg, seconds);
    }

    /// <summary>Adds a time-stamped line to the mission log.</summary>
    public void Log(string line)
    {
        int t = Mathf.FloorToInt(timeLimit - timeLeft);
        eventLog.Add($"[{t / 60:00}:{t % 60:00}]  {line}");
        if (HUDController.Instance != null) HUDController.Instance.RefreshLog();
    }

    public void TriggerAlarm()
    {
        if (alarmOn) return;
        alarmOn = true;
        Log("Flood alarm sounded.");
        if (AudioManager.Instance != null) AudioManager.Instance.StartAlarm();

        // Wake up every evacuee that is already in the scene
        Evacuee[] all = FindObjectsByType<Evacuee>();
        foreach (Evacuee ev in all) ev.StartEvacuation();

        Say("ALARM! Everybody to the high ground!", 4f);
        Invoke(nameof(TriggerSurge), surgeDelayAfterAlarm);
    }

    void TriggerSurge()
    {
        if (gameOver || surgeActive) return;
        surgeActive = true;
        Log("Surge! Debris blocks the west stairs.");
        if (surgeBlock != null) surgeBlock.SetActive(true);
        if (AudioManager.Instance != null) AudioManager.Instance.PlaySurge();
        Say("A surge brought debris down on the west stairs.", 5f);

        // People who cannot swim pause briefly to recover from the shock.
        foreach (Evacuee ev in FindObjectsByType<Evacuee>()) ev.ForcePanic();
    }

    public void OnFloodStarted()
    {
        if (interiorLights != null)
            foreach (Light light in interiorLights)
                if (light != null) light.enabled = false;

        RenderSettings.ambientIntensity = 0.12f;
        RenderSettings.ambientLight = new Color(0.12f, 0.14f, 0.17f);

        if (emergencyGuides != null)
            foreach (GameObject guide in emergencyGuides)
                if (guide != null) guide.SetActive(true);

        Log("Flood entered the building. Interior power failed; emergency stair guides activated.");
    }

    public void OnEvacuated()
    {
        evacuated++;
        Log($"Person reached the high ground ({evacuated}/{totalEvacuees}).");
        CheckWin();
    }

    public void OnEvacueeLost()
    {
        lost++;
        Log("Someone drowned.");
        if (AudioManager.Instance != null) AudioManager.Instance.PlayLose();
        if (lost > allowedLosses) End(false, "Someone drowned before reaching the high ground.");
        else CheckWin();
    }

    public void SetPlayerSafe(bool safe)
    {
        if (playerSafe == safe) return;
        playerSafe = safe;
        Log(safe ? "You reached the high ground." : "You left the high ground.");
        if (safe && !gameOver && evacuated + lost < totalEvacuees)
            Say("You're on high ground. Help the others, then come back up!", 4f);
        CheckWin();
    }

    void CheckWin()
    {
        if (gameOver || totalEvacuees <= 0) return;
        if (evacuated + lost < totalEvacuees) return;

        if (playerSafe)
        {
            if (!evacuationSirenScheduled)
            {
                evacuationSirenScheduled = true;
                Say("Everyone is safe on high ground! Fire truck arriving...", 7f);
                StartCoroutine(PlayEvacuationSirenAfterDelay());
            }
        }
        else Say("Everyone else is safe. Now save yourself: climb to the high ground!", 5f);
    }

    System.Collections.IEnumerator PlayEvacuationSirenAfterDelay()
    {
        yield return new WaitForSecondsRealtime(7f);
        if (gameOver) yield break;
        if (AudioManager.Instance != null) AudioManager.Instance.PlayEvacuationSiren();
        yield return new WaitForSecondsRealtime(1.5f);
        if (!gameOver && playerSafe)
            End(true, $"Everyone is safe on the high ground ({evacuated}/{totalEvacuees} evacuees).");
    }

    public void DamagePlayer(float amount, string reason = "You drowned.")
    {
        if (gameOver) return;
        playerHealth -= amount;
        drownReason = reason;
        if (playerHealth <= 0f) { playerHealth = 0f; End(false, drownReason); }
    }

    void End(bool win, string reason)
    {
        gameOver = true;
        won = win;
        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.StopAlarm();
            if (win) AudioManager.Instance.PlayWin(); else AudioManager.Instance.PlayLose();
        }
        if (HUDController.Instance != null) HUDController.Instance.ShowEnd(win, reason);
        Cursor.lockState = CursorLockMode.None;
    }

    public void Restart()
    {
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }

    public void GoToMenu()
    {
        Cursor.lockState = CursorLockMode.None;
        SceneManager.LoadScene("MainMenu");
    }
}
