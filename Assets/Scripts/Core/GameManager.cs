using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Owns the state of the run: title, playing, paused, completed or failed. It also holds the
/// seed and the stars. Gameplay input is off whenever the run is not Playing, and time stops
/// while the game is paused or the title screen shows.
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

    // The seed chosen for the next run. It is static so it survives the scene reload that
    // starts a new run. Zero means no seed was chosen yet.
    private static int pendingSeed;

    // True when the next scene load goes straight into play (New run, Play again, Try again).
    // Static for the same reason as pendingSeed. A fresh start of the game leaves it false.
    private static bool skipTitle;


    // The level of the next run, from 1. Static for the same reason as pendingSeed. Zero
    // means the first level.
    private static int pendingLevel;

    private PlayerInputReader input;

    public GameState State { get; private set; } = GameState.Boot;
    public int Seed { get; private set; }
    public int Stars { get; private set; }

    // The level being played, from 1, and how many the generator has.
    public int Level { get; private set; } = 1;
    public int LevelCount => generator != null ? generator.LevelCount : 1;
    public bool HasNextLevel => Level < LevelCount;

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

    /// <summary>
    /// Begins a run with the chosen seed, or a new random one. The loading panel is on screen
    /// for one frame before the level is built, then the title screen opens or play starts.
    /// </summary>
    private IEnumerator StartRun()
    {
        Seed = pendingSeed != 0 ? pendingSeed : NewSeed();
        pendingSeed = 0;
        Stars = 0;

        // A reload without a new choice (New run, Try again) keeps this level.
        Level = Mathf.Clamp(pendingLevel, 1, LevelCount);
        pendingLevel = Level;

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

        SetState(showTitle ? GameState.Title : GameState.Playing);
    }

    /// <summary>Leaves the title screen and starts playing. Does nothing in any other state.</summary>
    public void Play()
    {
        if (State == GameState.Title)
        {
            SetState(GameState.Playing);
        }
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
    /// Starts the next level with a new seed, straight into play. After the last level it
    /// starts over at level 1.
    /// </summary>
    public void NextLevel()
    {
        pendingLevel = HasNextLevel ? Level + 1 : 1;
        Reload(false);
    }

    /// <summary>Builds level 1 with a new seed and opens the title screen.</summary>
    public void QuitToTitle()
    {
        pendingLevel = 1;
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