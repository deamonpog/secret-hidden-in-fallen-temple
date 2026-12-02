using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Owns the state of the run: title, playing, paused, completed or failed. It also holds the
/// seed and the stars. Gameplay input is off whenever the run is not Playing, and time stops
/// while the game is paused or the title screen shows. A run is a block of levels: a tutorial
/// run plays level 1 only with the tutorial on, a beginner run plays levels 1 to 3 and an
/// expert run plays 3 to 5, both without the tutorial. Each Secret
/// found in a run blesses the rest of it: the next levels give the player more speed and
/// vision, stacking with every Secret found. A new run starts without blessings.
/// </summary>
[DefaultExecutionOrder(50)]
public class GameManager : MonoBehaviour
{
    public const int MaxStars = 3;

    [SerializeField] private Player player;

    // Optional. Builds the level at the start of each run. Empty in the hand-built test scene.
    [SerializeField] private WorldGenerator generator;

    [Tooltip("Open the title screen when the scene starts. Tick it only in a scene whose MenuController has a title panel.")]
    [SerializeField] private bool hasTitleScreen;

    [Header("Runs")]
    // Number of levels in one run. After the last one, Play again starts the run over.
    [SerializeField] private int levelsPerRun = 3;
    // The level an expert run starts at.
    [SerializeField] private int expertStartLevel = 3;
    // The tutorial run always builds this seed's map, so every player gets the same tutorial.
    // 0 gives the tutorial a random map like the other runs.
    [SerializeField] private int tutorialSeed = 567;

    [Header("Blessing of the Secret")]
    // Multipliers on the player's speed and vision for each Secret found earlier in the run.
    // Two blessings multiply twice, so 1.2 becomes 1.44.
    [SerializeField] private float blessingSpeedMultiplier = 1.2f;
    [SerializeField] private float blessingVisionMultiplier = 1.3f;

    // The seed chosen for the next run. It is static so it survives the scene reload that
    // starts a new run. Zero means no seed was chosen yet.
    private static int pendingSeed;

    // True when the next scene load goes straight into play (New run, Play again, Try again).
    // Static for the same reason as pendingSeed. A fresh start of the game leaves it false.
    private static bool skipTitle;


    // The level of the next run, from 1. Static for the same reason as pendingSeed. Zero
    // means the first level.
    private static int pendingLevel;

    // The first level of the current run: 1 for a normal run, expertStartLevel for an expert
    // run. Static for the same reason as pendingSeed. Zero means level 1.
    private static int pendingRunStart;

    // Number of levels in the current run (1 for the tutorial). Static for the same reason as
    // pendingSeed. Zero means levelsPerRun.
    private static int pendingRunLength;

    // True while the current run is the tutorial run. Static for the same reason as pendingSeed.
    private static bool pendingTutorial;

    // Secrets found earlier in the current run, carried into the next level. Static for the
    // same reason as pendingSeed.
    private static int pendingBlessings;

    // Key of the blessing modifiers on the player's stats, so they never mix with other buffs.
    private static readonly object BlessingKey = new object();

    private PlayerInputReader input;

    public GameState State { get; private set; } = GameState.Boot;
    public int Seed { get; private set; }
    public int Stars { get; private set; }

    // The level being played, from 1, and how many the generator has.
    public int Level { get; private set; } = 1;
    public int LevelCount => generator != null ? generator.LevelCount : 1;

    // The first and the last level of the current run. The last is never past LevelCount.
    public int RunStartLevel { get; private set; } = 1;
    public int RunLastLevel => Mathf.Min(RunStartLevel + RunLength - 1, LevelCount);

    // Number of levels in the current run: 1 for the tutorial, levelsPerRun otherwise.
    public int RunLength { get; private set; } = 1;

    // True in the tutorial run. The tutorial guide and the HUD read this.
    public bool IsTutorial { get; private set; }

    // True while the run being loaded is the tutorial run. PersonalityController reads it in its
    // Awake, which runs before this manager starts the run, to start as the tutorial personality.
    public static bool TutorialPending => pendingTutorial;

    // True while the run has a level after this one.
    public bool HasNextLevel => Level < RunLastLevel;

    // Secrets found earlier in this run. Each one blesses this level with more speed and vision.
    public int Blessings { get; private set; }

    private readonly List<Shrine> shrines = new List<Shrine>();

    // Every shrine in the level, active or not. Tracker reads this.
    public IReadOnlyList<Shrine> Shrines => shrines;

    // Raised after the state changed, with the new state.
    public event Action<GameState> StateChanged;

    // Raised after the star count changed, with the new count.
    public event Action<int> StarsChanged;

    private void Awake()
    {
        if (player == null)
        {
            Debug.LogError("GameManager needs the Player assigned.", this);
            enabled = false;
            return;
        }

        // Player requires PlayerInputReader on its own object, so it is always there.
        input = player.GetComponent<PlayerInputReader>();
        Time.timeScale = 1f;
    }

    // Player has run its Awake before this (execution order 50), so Health exists.
    private void OnEnable()
    {
        input.PausePressed += OnPausePressed;
        player.Health.Died += OnPlayerDied;
    }

    private void OnDisable()
    {
        if (input != null)
        {
            input.PausePressed -= OnPausePressed;
        }

        if (player != null && player.Health != null)
        {
            player.Health.Died -= OnPlayerDied;
        }

        Time.timeScale = 1f;
    }

    private void Start()
    {
        StartCoroutine(StartRun());
    }

    private void OnValidate()
    {
        levelsPerRun = Mathf.Max(1, levelsPerRun);
        expertStartLevel = Mathf.Max(1, expertStartLevel);
        blessingSpeedMultiplier = Mathf.Max(1f, blessingSpeedMultiplier);
        blessingVisionMultiplier = Mathf.Max(1f, blessingVisionMultiplier);
    }

    /// <summary>
    /// Begins a run with the chosen seed, or a new random one. The loading panel is on screen
    /// for one frame before the level is built, then the title screen opens or play starts.
    /// </summary>
    private IEnumerator StartRun()
    {
        // The tutorial run always uses the tutorial seed, also after Try again.
        Seed = pendingTutorial && tutorialSeed != 0 ? tutorialSeed
             : pendingSeed != 0 ? pendingSeed : NewSeed();
        pendingSeed = 0;
        Stars = 0;

        // A reload without a new choice (New run, Try again) keeps this run and level.
        RunStartLevel = Mathf.Clamp(pendingRunStart, 1, LevelCount);
        pendingRunStart = RunStartLevel;
        RunLength = pendingRunLength > 0 ? pendingRunLength : levelsPerRun;
        pendingRunLength = RunLength;
        IsTutorial = pendingTutorial;
        Level = Mathf.Clamp(pendingLevel, RunStartLevel, RunLastLevel);
        pendingLevel = Level;
        Blessings = Mathf.Max(0, pendingBlessings);

        bool showTitle = hasTitleScreen && !skipTitle;
        skipTitle = false;

        SetState(GameState.Generating);

        // Generate blocks its frame, so wait one frame to let the loading panel reach the screen first.
        yield return null;

        if (generator != null)
        {
            generator.ApplyLevel(Level);
            generator.Generate(Seed);
        }

        ApplyBlessings();
        SetState(showTitle ? GameState.Title : GameState.Playing);
    }

    /// <summary>
    /// Starts a beginner run from the title screen: levels 1 to 3 without the tutorial, on the
    /// level 1 map already built behind the title. Does nothing in any other state.
    /// </summary>
    public void Play()
    {
        StartFromTitle(levelsPerRun, false);
    }

    /// <summary>
    /// Starts the tutorial run from the title screen: it builds level 1 from the tutorial seed and
    /// goes straight into play with the tutorial on. A reload is needed, because the map behind
    /// the title has a random seed and the player must start as the tutorial personality. Does
    /// nothing in any other state.
    /// </summary>
    public void PlayTutorial()
    {
        if (State != GameState.Title)
        {
            return;
        }

        pendingRunStart = 1;
        pendingLevel = 1;
        pendingRunLength = 1;
        pendingTutorial = true;
        pendingBlessings = 0;
        Reload(false);
    }

    // Sets the run length and the tutorial flag, also for the reloads of this run (Try again,
    // Next level), then starts playing. The title always shows level 1, where this run starts.
    private void StartFromTitle(int length, bool tutorial)
    {
        if (State != GameState.Title)
        {
            return;
        }

        RunLength = Mathf.Max(1, length);
        pendingRunLength = RunLength;
        IsTutorial = tutorial;
        pendingTutorial = tutorial;
        SetState(GameState.Playing);
    }

    /// <summary>
    /// Starts an expert run from the title screen: it builds expertStartLevel with a new seed
    /// and goes straight into play. Does nothing in any other state.
    /// </summary>
    public void PlayExpert()
    {
        if (State != GameState.Title)
        {
            return;
        }

        pendingRunStart = expertStartLevel;
        pendingLevel = expertStartLevel;
        pendingRunLength = levelsPerRun;
        pendingTutorial = false;
        pendingBlessings = 0;
        Reload(false);
    }

    // Pauses or resumes. Only a running or paused game can change this way.
    public void SetPaused(bool paused)
    {
        if (paused && State == GameState.Playing)
        {
            SetState(GameState.Paused);
        }
        else if (!paused && State == GameState.Paused)
        {
            SetState(GameState.Playing);
        }
    }

    // Ends the run as won. Does nothing unless the run is being played.
    public void Complete()
    {
        if (State == GameState.Playing)
        {
            SetState(GameState.Completed);
        }
    }

    // Ends the run as lost. Does nothing unless the run is being played.
    public void Fail()
    {
        if (State == GameState.Playing)
        {
            SetState(GameState.Failed);
        }
    }

    // Adds a star, up to MaxStars. Does nothing unless the run is being played.
    public void AddStar()
    {
        if (State != GameState.Playing || Stars >= MaxStars)
        {
            return;
        }

        Stars++;
        StarsChanged?.Invoke(Stars);
    }

    /// <summary>Starts the next run with a new seed, straight into play.</summary>
    public void NewRun()
    {
        Reload(false);
    }

    /// <summary>
    /// Starts the next level with a new seed, straight into play. After the last level of the
    /// run it starts the run over at its first level.
    /// </summary>
    public void NextLevel()
    {
        // The Secret of this level blesses the next one. Starting the run over clears them.
        pendingBlessings = HasNextLevel ? Blessings + 1 : 0;
        pendingLevel = HasNextLevel ? Level + 1 : RunStartLevel;
        Reload(false);
    }

    /// <summary>Builds level 1 with a new seed and opens the title screen, where a run is chosen.</summary>
    public void QuitToTitle()
    {
        pendingLevel = 1;
        pendingRunStart = 1;
        pendingRunLength = 0;
        pendingTutorial = false;
        pendingBlessings = 0;
        Reload(true);
    }

    // Adds a shrine to the list. Shrines call this when they are enabled.
    public void RegisterShrine(Shrine shrine)
    {
        if (!shrines.Contains(shrine))
        {
            shrines.Add(shrine);
        }
    }

    // Removes a shrine from the list. Shrines call this when they are disabled.
    public void UnregisterShrine(Shrine shrine)
    {
        shrines.Remove(shrine);
    }

    // Puts the blessings on the player's speed and vision for this level, one multiplier per
    // Secret found earlier in the run, under one key so they stack with other buffs.
    private void ApplyBlessings()
    {
        if (Blessings <= 0)
        {
            return;
        }

        player.Speed.SetModifier(BlessingKey, Mathf.Pow(blessingSpeedMultiplier, Blessings));
        player.Vision.SetModifier(BlessingKey, Mathf.Pow(blessingVisionMultiplier, Blessings));
    }

    private void OnPausePressed()
    {
        SetPaused(State == GameState.Playing);
    }

    private void OnPlayerDied()
    {
        Fail();
    }

    // Switches input and time to match the state. Paused and Title freeze time. Failed and
    // Completed keep it running so the death and cheer animations play.
    private void SetState(GameState state)
    {
        if (State == state)
        {
            return;
        }

        State = state;
        input.GameplayEnabled = state == GameState.Playing;
        Time.timeScale = state == GameState.Paused || state == GameState.Title ? 0f : 1f;
        StateChanged?.Invoke(state);
    }

    /// <summary>Reloads the scene with a new seed. The static fields carry the choice across the reload.</summary>
    private static void Reload(bool showTitle)
    {
        pendingSeed = NewSeed();
        skipTitle = !showTitle;
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    private static int NewSeed()
    {
        return UnityEngine.Random.Range(1, int.MaxValue);
    }
}