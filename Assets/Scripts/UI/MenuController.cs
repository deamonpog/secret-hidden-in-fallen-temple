using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// The loading, title, how to play, credits, pause, settings, win and lose panels. Shows a
/// panel for each game state and calls the public methods of GameManager. It never changes
/// gameplay itself.
/// </summary>
[DefaultExecutionOrder(100)]
public class MenuController : MonoBehaviour
{
    [Header("Game")]
    [SerializeField] private GameManager gameManager;
    [SerializeField] private PersonalityController personalityController;

    [Header("Panels")]
    [SerializeField] private GameObject loadingPanel;
    [SerializeField] private GameObject titlePanel;
    [SerializeField] private GameObject howToPlayPanel;
    [SerializeField] private GameObject creditsPanel;
    [SerializeField] private GameObject pausePanel;
    [SerializeField] private GameObject settingsPanel;
    [SerializeField] private GameObject winPanel;
    [SerializeField] private GameObject losePanel;

    [Header("Title panel")]
    [SerializeField] private Button titlePlayButton;
    [SerializeField] private Button titleHowToPlayButton;
    [SerializeField] private Button titleSettingsButton;
    [SerializeField] private Button titleCreditsButton;
    [SerializeField] private Button titleQuitButton;

    [Header("Pause panel")]
    [SerializeField] private Button resumeButton;
    [SerializeField] private Button settingsButton;
    [SerializeField] private Button newRunButton;
    [SerializeField] private Button quitToTitleButton;
    [SerializeField] private Button quitButton;

    [Header("Settings panel")]
    [Tooltip("Left tab: the mouse turns the camera (Locked cursor).")]
    [SerializeField] private Button rotateLockedTab;
    [SerializeField] private TMP_Text rotateLockedLabel;
    [Tooltip("Right tab: hold the middle mouse button to turn (Hold to rotate).")]
    [SerializeField] private Button rotateHoldTab;
    [SerializeField] private TMP_Text rotateHoldLabel;
    [SerializeField] private Sprite leftTabSelected;
    [SerializeField] private Sprite leftTabNotSelected;
    [SerializeField] private Sprite rightTabSelected;
    [SerializeField] private Sprite rightTabNotSelected;
    [SerializeField] private Color tabTextSelected = new Color(0.1f, 0.1f, 0.1f, 1f);
    [SerializeField] private Color tabTextNotSelected = new Color(1f, 0.976f, 0.894f, 1f);
    [SerializeField] private Slider masterSlider;
    [SerializeField] private Slider musicSlider;
    [SerializeField] private Slider ambienceSlider;
    [SerializeField] private Slider sfxSlider;
    [SerializeField] private Button settingsBackButton;

    [Header("How to play panel")]
    [SerializeField] private Button howToPlayBackButton;

    [Header("Credits panel")]
    [Tooltip("Plain text with TextMeshPro rich text tags, shown in the credits scroll view.")]
    [SerializeField] private TextAsset creditsFile;
    [SerializeField] private TMP_Text creditsText;
    [SerializeField] private ScrollRect creditsScroll;
    [SerializeField] private Button creditsBackButton;

    [Header("Win panel")]
    [SerializeField] private TMP_Text winStarsText;

    // The centre star stands for the Secret and is always filled in the scene. The side stars
    // fill one per bonus star, counted as the stars beyond the first.
    [SerializeField] private Image winStarLeft;
    [SerializeField] private Image winStarRight;
    [SerializeField] private Sprite smallStarFilled;
    [SerializeField] private Sprite smallStarEmpty;
    [SerializeField] private TMP_Text winSeedText;
    [SerializeField] private Button playAgainButton;
    [SerializeField] private Button winTitleButton;

    [Header("Lose panel")]
    [SerializeField] private TMP_Text loseTitleText;
    [SerializeField] private TMP_Text loseSubtitleText;
    [SerializeField] private Image loseEmblemIcon;
    [SerializeField] private Image loseEmblemFrame;
    [SerializeField] private TMP_Text loseSeedText;
    [SerializeField] private Button tryAgainButton;
    [SerializeField] private Button loseTitleButton;

    [Header("Timing")]
    [Tooltip("Real seconds between the end of the run and the win or lose panel, so the death animation is seen.")]
    [SerializeField] private float resultDelaySeconds = 1.5f;

    private GameObject[] panels;
    private GameObject currentPanel;

    // The panel that opened Settings, How to play or Credits. Back returns to it.
    private GameObject returnPanel;

    private Coroutine resultWait;

    private void Awake()
    {
        if (gameManager == null)
        {
            Debug.LogError("MenuController needs a GameManager.", this);
            enabled = false;
            return;
        }

        if (personalityController == null)
        {
            Debug.LogWarning("MenuController has no PersonalityController, so the lose panel keeps its scene text.", this);
        }

        if (titlePanel == null)
        {
            Debug.LogWarning("MenuController has no title panel, so the Title state shows nothing.", this);
        }

        if (creditsText != null && creditsFile != null)
        {
            creditsText.text = creditsFile.text;
        }

        panels = new[]
        {
            loadingPanel, titlePanel, howToPlayPanel, creditsPanel,
            pausePanel, settingsPanel, winPanel, losePanel
        };
        HideAll();
    }

    private void OnEnable()
    {
        gameManager.StateChanged += OnStateChanged;
        GameSettings.RotateModeChanged += RefreshRotateTabs;

        Bind(titlePlayButton, OnPlay);
        Bind(titleHowToPlayButton, OnHowToPlay);
        Bind(titleSettingsButton, OnSettings);
        Bind(titleCreditsButton, OnCredits);
        Bind(titleQuitButton, OnQuit);

        Bind(resumeButton, OnResume);
        Bind(settingsButton, OnSettings);
        Bind(newRunButton, OnNewRun);
        Bind(quitToTitleButton, OnQuitToTitle);
        Bind(quitButton, OnQuit);

        Bind(rotateLockedTab, OnRotateLocked);
        Bind(rotateHoldTab, OnRotateHold);
        Bind(settingsBackButton, OnBack);
        Bind(howToPlayBackButton, OnBack);
        Bind(creditsBackButton, OnBack);
        Bind(playAgainButton, OnNewRun);
        Bind(tryAgainButton, OnNewRun);
        Bind(winTitleButton, OnQuitToTitle);
        Bind(loseTitleButton, OnQuitToTitle);

        BindSlider(masterSlider, OnMasterVolume);
        BindSlider(musicSlider, OnMusicVolume);
        BindSlider(ambienceSlider, OnAmbienceVolume);
        BindSlider(sfxSlider, OnSfxVolume);
    }

    private void OnDisable()
    {
        gameManager.StateChanged -= OnStateChanged;
        GameSettings.RotateModeChanged -= RefreshRotateTabs;

        Unbind(titlePlayButton, OnPlay);
        Unbind(titleHowToPlayButton, OnHowToPlay);
        Unbind(titleSettingsButton, OnSettings);
        Unbind(titleCreditsButton, OnCredits);
        Unbind(titleQuitButton, OnQuit);

        Unbind(resumeButton, OnResume);
        Unbind(settingsButton, OnSettings);
        Unbind(newRunButton, OnNewRun);
        Unbind(quitToTitleButton, OnQuitToTitle);
        Unbind(quitButton, OnQuit);

        Unbind(rotateLockedTab, OnRotateLocked);
        Unbind(rotateHoldTab, OnRotateHold);
        Unbind(settingsBackButton, OnBack);
        Unbind(howToPlayBackButton, OnBack);
        Unbind(creditsBackButton, OnBack);
        Unbind(playAgainButton, OnNewRun);
        Unbind(tryAgainButton, OnNewRun);
        Unbind(winTitleButton, OnQuitToTitle);
        Unbind(loseTitleButton, OnQuitToTitle);

        UnbindSlider(masterSlider, OnMasterVolume);
        UnbindSlider(musicSlider, OnMusicVolume);
        UnbindSlider(ambienceSlider, OnAmbienceVolume);
        UnbindSlider(sfxSlider, OnSfxVolume);

        CancelResultWait();
    }

    private void Start()
    {
        RefreshRotateTabs();
        RefreshVolumeSliders();
    }

    private void OnStateChanged(GameState state)
    {
        switch (state)
        {
            case GameState.Generating:
                CancelResultWait();
                Show(loadingPanel);
                break;
            case GameState.Title:
                CancelResultWait();
                Show(titlePanel);
                break;
            case GameState.Paused:
                CancelResultWait();
                Show(pausePanel);
                break;
            case GameState.Playing:
                CancelResultWait();
                HideAll();
                break;
            case GameState.Completed:
                StartResultWait(ShowWin);
                break;
            case GameState.Failed:
                StartResultWait(ShowLose);
                break;
        }
    }

    private void StartResultWait(UnityAction show)
    {
        CancelResultWait();
        resultWait = StartCoroutine(ShowAfterDelay(show));
    }

    private void CancelResultWait()
    {
        if (resultWait != null)
        {
            StopCoroutine(resultWait);
            resultWait = null;
        }
    }

    private IEnumerator ShowAfterDelay(UnityAction show)
    {
        yield return new WaitForSecondsRealtime(resultDelaySeconds);
        resultWait = null;
        show();
    }

    private void ShowWin()
    {
        // The first star is the Secret's. Every star beyond it came from a bonus shrine.
        int bonusStars = Mathf.Clamp(gameManager.Stars - 1, 0, GameManager.MaxStars - 1);
        SetSprite(winStarLeft, bonusStars >= 1 ? smallStarFilled : smallStarEmpty);
        SetSprite(winStarRight, bonusStars >= 2 ? smallStarFilled : smallStarEmpty);

        if (winStarsText != null)
        {
            winStarsText.text = StarSentence(bonusStars);
        }
        if (winSeedText != null)
        {
            winSeedText.text = $"Seed {gameManager.Seed}";
        }
        Show(winPanel);
    }

    private void ShowLose()
    {
        // The personality cannot change after death, so the current profile is the one the player died as.
        PersonalityProfile profile = personalityController != null ? personalityController.CurrentProfile : null;
        if (profile != null)
        {
            SetRandomLine(loseTitleText, profile.LoseHeadlines);
            SetRandomLine(loseSubtitleText, profile.LoseLines);
            SetSprite(loseEmblemIcon, profile.Emblem);
            SetSprite(loseEmblemFrame, profile.EmblemFrame);
        }

        if (loseSeedText != null)
        {
            loseSeedText.text = $"Seed {gameManager.Seed}";
        }
        Show(losePanel);
    }

    /// <summary>Puts one random entry of the list into the label. An empty list leaves the label as it is.</summary>
    private static void SetRandomLine(TMP_Text label, IReadOnlyList<string> lines)
    {
        if (label == null || lines.Count == 0)
        {
            return;
        }

        label.text = lines[Random.Range(0, lines.Count)];
    }

    /// <summary>The sentence under the win stars, written to match the stars on screen.</summary>
    private static string StarSentence(int bonusStars)
    {
        int stars = 1 + bonusStars;
        switch (bonusStars)
        {
            case 0:
                return $"{stars} of {GameManager.MaxStars} stars. One for the Secret. Bonus shrines give the other two.";
            case 1:
                return $"{stars} of {GameManager.MaxStars} stars. One for the Secret, one for a bonus shrine.";
            default:
                return $"{stars} of {GameManager.MaxStars} stars. One for the Secret, one for each bonus shrine.";
        }
    }

    /// <summary>Puts the sprite into the image. A missing image or sprite leaves the scene's sprite as it is.</summary>
    private static void SetSprite(Image image, Sprite sprite)
    {
        if (image == null || sprite == null)
        {
            return;
        }

        image.sprite = sprite;
    }

    /// <summary>Shows one panel and hides the others. A null panel hides all of them.</summary>
    private void Show(GameObject panel)
    {
        for (int i = 0; i < panels.Length; i++)
        {
            if (panels[i] != null)
            {
                panels[i].SetActive(panels[i] == panel);
            }
        }
        currentPanel = panel;
    }

    private void HideAll()
    {
        Show(null);
    }

    /// <summary>Opens a panel that has a Back button and remembers the panel to return to.</summary>
    private void OpenSubPanel(GameObject panel)
    {
        returnPanel = currentPanel;
        Show(panel);
    }

    private void OnPlay()
    {
        gameManager.Play();
    }

    private void OnHowToPlay()
    {
        OpenSubPanel(howToPlayPanel);
    }

    private void OnCredits()
    {
        OpenSubPanel(creditsPanel);
        if (creditsScroll != null)
        {
            // The panel was just switched on, so its layout is built first, then the view goes to the top.
            Canvas.ForceUpdateCanvases();
            creditsScroll.verticalNormalizedPosition = 1f;
        }
    }

    private void OnResume()
    {
        gameManager.SetPaused(false);
    }

    private void OnSettings()
    {
        RefreshVolumeSliders();
        OpenSubPanel(settingsPanel);
    }

    private void OnBack()
    {
        Show(returnPanel);
    }

    private void OnNewRun()
    {
        gameManager.NewRun();
    }

    private void OnQuitToTitle()
    {
        gameManager.QuitToTitle();
    }

    private void OnRotateLocked()
    {
        GameSettings.RotateMode = CameraRotateMode.LockedCursor;
    }

    private void OnRotateHold()
    {
        GameSettings.RotateMode = CameraRotateMode.HoldToRotate;
    }

    private void OnMasterVolume(float value)
    {
        GameSettings.MasterVolume = value;
    }

    private void OnMusicVolume(float value)
    {
        GameSettings.MusicVolume = value;
    }

    private void OnAmbienceVolume(float value)
    {
        GameSettings.AmbienceVolume = value;
    }

    private void OnSfxVolume(float value)
    {
        GameSettings.SfxVolume = value;
    }

    private void OnQuit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    /// <summary>Shows the tab of the saved rotate mode as selected and the other as not selected.</summary>
    private void RefreshRotateTabs()
    {
        bool locked = GameSettings.RotateMode == CameraRotateMode.LockedCursor;
        SetTab(rotateLockedTab, rotateLockedLabel, locked, leftTabSelected, leftTabNotSelected);
        SetTab(rotateHoldTab, rotateHoldLabel, !locked, rightTabSelected, rightTabNotSelected);
    }

    /// <summary>Swaps a tab's own image and its label color for its selected or not selected look.</summary>
    private void SetTab(Button tab, TMP_Text label, bool selected, Sprite selectedSprite, Sprite notSelectedSprite)
    {
        if (tab != null)
        {
            SetSprite(tab.image, selected ? selectedSprite : notSelectedSprite);
        }
        if (label != null)
        {
            label.color = selected ? tabTextSelected : tabTextNotSelected;
        }
    }

    /// <summary>Moves the four sliders to the saved volumes without raising their change events.</summary>
    private void RefreshVolumeSliders()
    {
        SetSlider(masterSlider, GameSettings.MasterVolume);
        SetSlider(musicSlider, GameSettings.MusicVolume);
        SetSlider(ambienceSlider, GameSettings.AmbienceVolume);
        SetSlider(sfxSlider, GameSettings.SfxVolume);
    }

    private static void SetSlider(Slider slider, float value)
    {
        if (slider != null)
        {
            slider.SetValueWithoutNotify(value);
        }
    }

    private static void Bind(Button button, UnityAction action)
    {
        if (button != null)
        {
            button.onClick.AddListener(action);
        }
    }

    private static void Unbind(Button button, UnityAction action)
    {
        if (button != null)
        {
            button.onClick.RemoveListener(action);
        }
    }

    private static void BindSlider(Slider slider, UnityAction<float> action)
    {
        if (slider != null)
        {
            slider.onValueChanged.AddListener(action);
        }
    }

    private static void UnbindSlider(Slider slider, UnityAction<float> action)
    {
        if (slider != null)
        {
            slider.onValueChanged.RemoveListener(action);
        }
    }
}