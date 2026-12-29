using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

/// <summary>
/// Main menu (UI Toolkit): Play / Options / Quit.
/// Elements are found with Q<>() in OnEnable and every callback is removed in OnDisable.
/// Settings are stored with PlayerPrefs and read back by the game.
/// </summary>
[RequireComponent(typeof(UIDocument))]
public class MenuController : MonoBehaviour
{
    public string gameScene = "Flood_Demo";
    public StyleSheet styleSheet;

    VisualElement mainPanel, optionsPanel;
    Button playButton, optionsButton, quitButton, backButton;
    Slider volumeSlider, sensitivitySlider;
    Toggle muteToggle;
    DropdownField qualityDropdown;

    void OnEnable()
    {
        UnityEngine.Cursor.lockState = CursorLockMode.None;
        Time.timeScale = 1f;

        VisualElement root = GetComponent<UIDocument>().rootVisualElement;
        if (styleSheet != null) root.styleSheets.Add(styleSheet);

        mainPanel = root.Q<VisualElement>("main-panel");
        optionsPanel = root.Q<VisualElement>("options-panel");
        playButton = root.Q<Button>("play-button");
        optionsButton = root.Q<Button>("options-button");
        quitButton = root.Q<Button>("quit-button");
        backButton = root.Q<Button>("back-button");
        volumeSlider = root.Q<Slider>("volume-slider");
        sensitivitySlider = root.Q<Slider>("sensitivity-slider");
        muteToggle = root.Q<Toggle>("mute-toggle");
        qualityDropdown = root.Q<DropdownField>("quality-dropdown");

        playButton.clicked += OnPlay;
        optionsButton.clicked += OnOptions;
        quitButton.clicked += OnQuit;
        backButton.clicked += OnBack;

        // load the saved settings into the controls
        volumeSlider.SetValueWithoutNotify(PlayerPrefs.GetFloat("volume", 1f));
        sensitivitySlider.SetValueWithoutNotify(PlayerPrefs.GetFloat("mouseSensitivity", 1.5f));
        muteToggle.SetValueWithoutNotify(PlayerPrefs.GetInt("muted", 0) == 1);
        volumeSlider.SetEnabled(!muteToggle.value);
        qualityDropdown.choices = new List<string>(QualitySettings.names);
        qualityDropdown.index = QualitySettings.GetQualityLevel();

        volumeSlider.RegisterValueChangedCallback(OnVolumeChanged);
        sensitivitySlider.RegisterValueChangedCallback(OnSensitivityChanged);
        muteToggle.RegisterValueChangedCallback(OnMuteChanged);
        qualityDropdown.RegisterValueChangedCallback(OnQualityChanged);

        ShowOptions(false);
    }

    void OnDisable()
    {
        playButton.clicked -= OnPlay;
        optionsButton.clicked -= OnOptions;
        quitButton.clicked -= OnQuit;
        backButton.clicked -= OnBack;
        volumeSlider.UnregisterValueChangedCallback(OnVolumeChanged);
        sensitivitySlider.UnregisterValueChangedCallback(OnSensitivityChanged);
        muteToggle.UnregisterValueChangedCallback(OnMuteChanged);
        qualityDropdown.UnregisterValueChangedCallback(OnQualityChanged);
    }

    void ShowOptions(bool show)
    {
        mainPanel.EnableInClassList("hidden", show);
        optionsPanel.EnableInClassList("hidden", !show);
    }

    void OnPlay() { SceneManager.LoadScene(gameScene); }
    void OnOptions() { ShowOptions(true); }
    void OnBack() { PlayerPrefs.Save(); ShowOptions(false); }

    void OnQuit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    void OnVolumeChanged(ChangeEvent<float> e)
    {
        PlayerPrefs.SetFloat("volume", e.newValue);
        if (!muteToggle.value) AudioListener.volume = e.newValue;
    }

    void OnSensitivityChanged(ChangeEvent<float> e) { PlayerPrefs.SetFloat("mouseSensitivity", e.newValue); }

    void OnMuteChanged(ChangeEvent<bool> e)
    {
        PlayerPrefs.SetInt("muted", e.newValue ? 1 : 0);
        AudioListener.volume = e.newValue ? 0f : PlayerPrefs.GetFloat("volume", 1f);
        volumeSlider.SetEnabled(!e.newValue);                 // a muted game has no volume to change
    }

    void OnQualityChanged(ChangeEvent<string> e) { QualitySettings.SetQualityLevel(qualityDropdown.index); }
}
