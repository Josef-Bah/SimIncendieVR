using Unity.Properties;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// In-game HUD (UI Toolkit). Elements are fetched with Q<>() in OnEnable, callbacks are removed in OnDisable.
/// The bars and labels use Unity 6 data binding (HudData); the end screen shows a ListView with the mission log.
/// </summary>
[RequireComponent(typeof(UIDocument))]
public class HUDController : MonoBehaviour
{
    public static HUDController Instance;

    public StyleSheet styleSheet;          // HUD.uss (also linked from the UXML)

    /// <summary>The data the HUD is bound to. [CreateProperty] marks what the UI can read.</summary>
    public class HudData
    {
        [CreateProperty] public float Health = 100f;
        [CreateProperty] public float Oxygen = 100f;
        [CreateProperty] public string Water = "";
        [CreateProperty] public string Safe = "";
    }

    HudData data = new HudData();

    Label timerLabel, evacLabel, objectiveLabel, promptLabel, messageLabel, toolLabel, fpsLabel,
          waterLabel, gearLabel, endTitle, endReason;
    ProgressBar healthBar, oxygenBar;
    VisualElement endPanel, underwaterOverlay, helpPanel;
    ListView logList;
    Button restartButton, menuButton;
    float fps = 60f;
    float helpHideAt;
    PlayerController player;

    void OnEnable()
    {
        Instance = this;
        VisualElement root = GetComponent<UIDocument>().rootVisualElement;
        if (styleSheet != null) root.styleSheets.Add(styleSheet);

        timerLabel        = root.Q<Label>("timer-label");
        evacLabel         = root.Q<Label>("evac-label");
        objectiveLabel    = root.Q<Label>("objective-label");
        promptLabel       = root.Q<Label>("prompt-label");
        messageLabel      = root.Q<Label>("message-label");
        toolLabel         = root.Q<Label>("tool-label");
        fpsLabel          = root.Q<Label>("fps-label");
        waterLabel        = root.Q<Label>("water-label");
        gearLabel         = root.Q<Label>("gear-label");
        endTitle          = root.Q<Label>("end-title");
        endReason         = root.Q<Label>("end-reason");
        healthBar         = root.Q<ProgressBar>("health-bar");
        oxygenBar         = root.Q<ProgressBar>("oxygen-bar");
        endPanel          = root.Q<VisualElement>("end-panel");
        underwaterOverlay = root.Q<VisualElement>("underwater-overlay");
        helpPanel         = root.Q<VisualElement>("help-panel");
        logList           = root.Q<ListView>("log-list");
        restartButton     = root.Q<Button>("restart-btn");
        menuButton        = root.Q<Button>("menu-btn");

        restartButton.clicked += OnRestartClicked;
        menuButton.clicked += OnMenuClicked;

        // ---- data binding: the UI follows HudData automatically ----
        root.dataSource = data;
        Bind(healthBar, "value", nameof(HudData.Health));
        Bind(oxygenBar, "value", nameof(HudData.Oxygen));
        Bind(waterLabel, "text", nameof(HudData.Water));
        Bind(evacLabel, "text", nameof(HudData.Safe));

        // ---- ListView: only the visible rows are created ----
        logList.makeItem = () =>
        {
            var l = new Label();
            l.AddToClassList("log-line");
            return l;
        };
        logList.bindItem = (element, index) =>
        {
            var list = GameManager.Instance != null ? GameManager.Instance.eventLog : null;
            ((Label)element).text = list != null && index < list.Count ? list[index] : "";
        };
        logList.itemsSource = GameManager.Instance != null ? GameManager.Instance.eventLog : new System.Collections.Generic.List<string>();

        helpHideAt = Time.time + 14f;                          // the controls show up for the first seconds
    }

    void OnDisable()
    {
        if (restartButton != null) restartButton.clicked -= OnRestartClicked;
        if (menuButton != null) menuButton.clicked -= OnMenuClicked;
        if (Instance == this) Instance = null;
    }

    static void Bind(VisualElement element, string property, string path)
    {
        element.SetBinding(property, new DataBinding
        {
            dataSourcePath = new PropertyPath(path),
            bindingMode = BindingMode.ToTarget,
            updateTrigger = BindingUpdateTrigger.EveryUpdate
        });
    }

    void OnRestartClicked() { GameManager.Instance.Restart(); }
    void OnMenuClicked() { GameManager.Instance.GoToMenu(); }

    void Update()
    {
        GameManager gm = GameManager.Instance;
        if (gm == null) return;
        if (player == null) player = FindAnyObjectByType<PlayerController>();
        if (logList.itemsSource != (System.Collections.IList)gm.eventLog) logList.itemsSource = gm.eventLog;

        int t = Mathf.CeilToInt(Mathf.Max(0f, gm.timeLeft));
        timerLabel.text = $"{t / 60:00}:{t % 60:00}";
        timerLabel.EnableInClassList("timer-critical", t <= 30);       // a USS class instead of a code colour

        // values the bound elements read
        data.Health = gm.playerHealth;
        data.Safe = $"Safe: {gm.evacuated}/{gm.totalEvacuees}" + (gm.lost > 0 ? $"   Lost: {gm.lost}" : "");

        if (!gm.alarmOn) objectiveLabel.text = "Sound the alarm, plug the leaks, get to the high ground";
        else if (gm.evacuated + gm.lost < gm.totalEvacuees) objectiveLabel.text = "Help everyone reach the high ground (stairs up)";
        else objectiveLabel.text = "Everyone is out of the water. Climb to the high ground yourself!";

        if (FloodManager.Instance != null)
        {
            float rate = FloodManager.Instance.currentRise * 60f;
            string trend = rate < 0f ? $"(-{Mathf.Abs(rate):0.0} m/min)" : $"(+{rate:0.0} m/min)";
            data.Water = $"Water: {FloodManager.Instance.waterY:0.00} m  {trend}";
            underwaterOverlay.EnableInClassList("hidden", !FloodManager.Instance.cameraUnderwater);
        }

        if (player != null)
        {
            data.Oxygen = player.oxygen;
            oxygenBar.EnableInClassList("hidden", player.oxygen >= player.maxOxygen - 0.5f);
        }

        helpPanel.EnableInClassList("hidden", Time.time >= helpHideAt);

        fps = Mathf.Lerp(fps, 1f / Time.unscaledDeltaTime, 0.05f);
        fpsLabel.text = $"{fps:0} FPS";
    }

    public void ToggleHelp() { helpHideAt = Time.time < helpHideAt ? 0f : Time.time + 9999f; }

    public void SetPrompt(string text) { promptLabel.text = text; }
    public void SetTool(string text) { toolLabel.text = text; }

    public void SetRescueGear(int spareLifeJackets, bool wearingLifeJacket, bool flashlightOn)
    {
        gearLabel.text = $"Life jacket: {(wearingLifeJacket ? "ON" : "off")}  spare: {spareLifeJackets}   Flashlight: {(flashlightOn ? "ON" : "off")}";
    }

    public void ShowMessage(string msg, float seconds)
    {
        messageLabel.text = msg;
        messageLabel.RemoveFromClassList("hidden");
        CancelInvoke(nameof(HideMessage));
        Invoke(nameof(HideMessage), seconds);
    }

    void HideMessage() { messageLabel.AddToClassList("hidden"); }

    public void RefreshLog()
    {
        if (logList == null) return;
        logList.RefreshItems();
        logList.ScrollToItem(-1);                              // stay on the newest line
    }

    public void ShowEnd(bool win, string reason)
    {
        endPanel.RemoveFromClassList("hidden");
        endTitle.text = win ? "SURVIVED" : "FAILED";
        endTitle.EnableInClassList("end-title-win", win);
        endTitle.EnableInClassList("end-title-lose", !win);
        endReason.text = reason;
        RefreshLog();
    }
}
