using System;
using UnityEngine;
using UnityEngine.Audio;
using Random = UnityEngine.Random;

/// <summary>
/// Plays the sound cues of the game from events that already exist. It never changes
/// gameplay. Footsteps come from the distance the player walks, and the saved volumes
/// from GameSettings are applied to the audio mixer. Short cues share a pool of sources and
/// never cut off a sound that is still playing while a free source exists. Cues marked as
/// music play on their own source on the Music group, so nothing interrupts them.
/// </summary>
[DefaultExecutionOrder(100)]
public class AudioDirector : MonoBehaviour
{
    // Names of the exposed mixer parameters. The mixer must expose them with these names.
    private const string MasterParameter = "MasterVolume";
    private const string MusicParameter = "MusicVolume";
    private const string AmbienceParameter = "AmbienceVolume";
    private const string SfxParameter = "SfxVolume";

    [Serializable]
    private class CueEntry
    {
        // Shown as the element name in the inspector. It is set from the cue.
        public string label;
        [HideInInspector] public SfxCue cue;

        // Variants of the sound. One is picked at random each time, never the same twice in a row.
        public AudioClip[] clips;
        [Range(0f, 1f)] public float volume = 1f;

        // Pitch the cue plays at before the random change. Below 1 is lower and heavier.
        [Range(0.5f, 2f)] public float pitch = 1f;

        // Largest random change of the pitch in either direction. 0.05 is 5 percent.
        [Range(0f, 0.3f)] public float pitchVariation = 0.05f;

        // Plays on the music source on the Music group, which no other cue interrupts. For
        // long pieces such as the Secret's theme. A new music cue replaces the one playing.
        public bool music;

        [NonSerialized] public int lastIndex = -1;
    }

    [SerializeField] private Player player;
    [SerializeField] private GameManager gameManager;

    [Header("Mixer")]
    [SerializeField] private AudioMixer mixer;
    [SerializeField] private AudioMixerGroup sfxGroup;
    // Output of the cues marked as music. When empty they play on the SFX group.
    [SerializeField] private AudioMixerGroup musicGroup;

    [Header("Playback")]
    // Number of sounds that can play at the same moment. A new sound takes the next source in turn.
    [SerializeField] private int voices = 8;

    [Header("Footsteps")]
    // Distance in world units between two steps.
    [SerializeField] private float stepLength = 1.6f;

    // Ground speed from which the run step is used instead of the walk step.
    [SerializeField] private float runSpeed = 3.75f;

    // Ground speed below which no steps are counted.
    [SerializeField] private float minStepSpeed = 0.5f;

    [Header("Timing")]
    // Seconds the lose sting waits, so the death sound is heard first and the sting meets the lose panel.
    [SerializeField] private float loseDelay = 1.5f;

    [Header("Cues")]
    [SerializeField] private CueEntry[] entries;

    private AudioSource[] sources;
    private int nextSource;
    // Real time at which each pool source last started, so the oldest can be reused.
    private float[] startedAt;
    private AudioSource musicSource;
    private CueEntry[] lookup;
    private InteractionSensor sensor;

    private float stepDistance;
    private float lastHealth;
    private int[] lastCounts;

    private void Awake()
    {
        if (player == null || gameManager == null || mixer == null || sfxGroup == null)
        {
            Debug.LogError("AudioDirector needs the player, the game manager, the mixer and the SFX group.", this);
            enabled = false;
            return;
        }

        sensor = player.GetComponent<InteractionSensor>();
        lastHealth = player.Health.Current;
        lastCounts = new int[Enum.GetValues(typeof(ItemType)).Length];
        for (int i = 0; i < lastCounts.Length; i++)
        {
            lastCounts[i] = player.Count((ItemType)i);
        }

        BuildLookup();
        BuildVoices();
    }

    private void OnValidate()
    {
        voices = Mathf.Max(1, voices);
        stepLength = Mathf.Max(0.1f, stepLength);
        runSpeed = Mathf.Max(0f, runSpeed);
        minStepSpeed = Mathf.Max(0f, minStepSpeed);
        loseDelay = Mathf.Max(0f, loseDelay);
        SyncEntries();
    }

    private void OnEnable()
    {
        player.Health.Changed += OnHealthChanged;
        player.Health.Died += OnDied;
        player.InventoryChanged += OnInventoryChanged;
        player.Consumed += OnConsumed;

        if (player.Abilities != null)
        {
            player.Abilities.AbilityStarted += OnAbilityStarted;
            player.Abilities.AttackPerformed += OnAttackPerformed;
        }

        if (sensor != null)
        {
            sensor.Interacted += OnInteracted;
        }

        player.Personality.UpcomingRevealed += OnUpcomingRevealed;
        player.Personality.ActionCounted += OnActionCounted;
        player.Personality.Shifted += OnShifted;

        gameManager.StateChanged += OnStateChanged;
        GameSettings.VolumeChanged += ApplyVolumes;
        Shrine.Revealed += OnSecretRevealed;
        Shrine.Used += OnShrineUsed;
    }

    private void OnDisable()
    {
        GameSettings.VolumeChanged -= ApplyVolumes;
        Shrine.Revealed -= OnSecretRevealed;
        Shrine.Used -= OnShrineUsed;

        if (gameManager != null)
        {
            gameManager.StateChanged -= OnStateChanged;
        }

        if (player == null)
        {
            return;
        }

        if (player.Health != null)
        {
            player.Health.Changed -= OnHealthChanged;
            player.Health.Died -= OnDied;
        }

        player.InventoryChanged -= OnInventoryChanged;
        player.Consumed -= OnConsumed;

        if (player.Abilities != null)
        {
            player.Abilities.AbilityStarted -= OnAbilityStarted;
            player.Abilities.AttackPerformed -= OnAttackPerformed;
        }

        if (sensor != null)
        {
            sensor.Interacted -= OnInteracted;
        }

        if (player.Personality != null)
        {
            player.Personality.UpcomingRevealed -= OnUpcomingRevealed;
            player.Personality.ActionCounted -= OnActionCounted;
            player.Personality.Shifted -= OnShifted;
        }
    }

    private void OnSecretRevealed(Shrine shrine)
    {
        Play(SfxCue.SecretRevealed);
    }

    // Each bonus shrine plays its own sting. A normal shrine plays its sting too, unless it
    // wakes the Secret, whose bell plays at the same moment instead.
    private void OnShrineUsed(Shrine shrine)
    {
        switch (shrine.Kind)
        {
            case ShrineKind.BonusSpeed:
                Play(SfxCue.BonusSpeed);
                break;
            case ShrineKind.BonusVision:
                Play(SfxCue.BonusVision);
                break;
            case ShrineKind.Normal:
                if (!shrine.WakesSecret)
                {
                    Play(SfxCue.ShrineSatisfied);
                }
                break;
        }
    }

    // The mixer ignores some changes made during Awake, so the saved volumes are applied here.
    private void Start()
    {
        ApplyVolumes();
    }

    // Adds up the distance walked and plays a step each time it reaches the step length.
    private void Update()
    {
        float speed = player.Movement.HorizontalSpeed;
        if (player.Health.IsDead || speed < minStepSpeed)
        {
            return;
        }

        stepDistance += speed * Time.deltaTime;
        if (stepDistance < stepLength)
        {
            return;
        }

        stepDistance -= stepLength;
        Play(speed >= runSpeed ? SfxCue.FootstepRun : SfxCue.FootstepWalk);
    }

    /// <summary>Plays one variant of the cue after the delay in seconds. A cue without clips stays silent.</summary>
    public void Play(SfxCue cue, float delay = 0f)
    {
        int index = (int)cue;
        if (lookup == null || index < 0 || index >= lookup.Length)
        {
            return;
        }

        CueEntry entry = lookup[index];
        if (entry == null || entry.clips == null || entry.clips.Length == 0)
        {
            return;
        }

        AudioClip clip = PickClip(entry);
        if (clip == null)
        {
            return;
        }

        AudioSource source = entry.music ? musicSource : TakeSource();

        source.clip = clip;
        source.volume = entry.volume;
        source.pitch = entry.pitch * (1f + Random.Range(-entry.pitchVariation, entry.pitchVariation));

        if (delay > 0f)
        {
            source.PlayDelayed(delay);
        }
        else
        {
            source.Play();
        }
    }

    // The next pool source that is not playing, starting from the one after the last used.
    // When every source is busy, the one that started longest ago is reused.
    private AudioSource TakeSource()
    {
        int chosen = -1;
        for (int i = 0; i < sources.Length; i++)
        {
            int index = (nextSource + i) % sources.Length;
            if (!sources[index].isPlaying)
            {
                chosen = index;
                break;
            }
        }

        if (chosen < 0)
        {
            chosen = 0;
            for (int i = 1; i < sources.Length; i++)
            {
                if (startedAt[i] < startedAt[chosen])
                {
                    chosen = i;
                }
            }
        }

        nextSource = (chosen + 1) % sources.Length;
        startedAt[chosen] = Time.unscaledTime;
        return sources[chosen];
    }

    // Picks a random clip of the cue that is not the one played last, when there is a choice.
    private static AudioClip PickClip(CueEntry entry)
    {
        int count = entry.clips.Length;
        int index = 0;

        if (count > 1)
        {
            index = Random.Range(0, count - 1);
            if (index >= entry.lastIndex)
            {
                index++;
            }
        }

        entry.lastIndex = index;
        return entry.clips[index];
    }

    // Makes one entry per cue, in the order of the enum, and keeps what was already filled in.
    private void SyncEntries()
    {
        int count = Enum.GetValues(typeof(SfxCue)).Length;
        CueEntry[] synced = new CueEntry[count];

        if (entries != null)
        {
            foreach (CueEntry entry in entries)
            {
                if (entry == null)
                {
                    continue;
                }

                int index = (int)entry.cue;
                if (index >= 0 && index < count && synced[index] == null)
                {
                    synced[index] = entry;
                }
            }
        }

        for (int i = 0; i < count; i++)
        {
            if (synced[i] == null)
            {
                synced[i] = new CueEntry { cue = (SfxCue)i };
            }

            synced[i].label = ((SfxCue)i).ToString();
        }

        entries = synced;
    }

    // Finds an entry by cue number, so a play call does not search the list.
    private void BuildLookup()
    {
        lookup = new CueEntry[Enum.GetValues(typeof(SfxCue)).Length];

        if (entries == null)
        {
            return;
        }

        foreach (CueEntry entry in entries)
        {
            int index = entry != null ? (int)entry.cue : -1;
            if (index >= 0 && index < lookup.Length)
            {
                lookup[index] = entry;
            }
        }
    }

    // Adds the pool of sources for the short cues, routed to the SFX group, and one source
    // for the music cues, routed to the Music group.
    private void BuildVoices()
    {
        sources = new AudioSource[voices];
        startedAt = new float[voices];

        for (int i = 0; i < sources.Length; i++)
        {
            sources[i] = AddSource(sfxGroup);
        }

        if (musicGroup == null)
        {
            Debug.LogWarning("AudioDirector has no Music group, so music cues play on the SFX group.", this);
        }

        musicSource = AddSource(musicGroup != null ? musicGroup : sfxGroup);
    }

    private AudioSource AddSource(AudioMixerGroup group)
    {
        AudioSource source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = false;
        source.spatialBlend = 0f;
        source.outputAudioMixerGroup = group;
        return source;
    }

    // Sets the four mixer volumes from the saved settings.
    private void ApplyVolumes()
    {
        mixer.SetFloat(MasterParameter, ToDecibels(GameSettings.MasterVolume));
        mixer.SetFloat(MusicParameter, ToDecibels(GameSettings.MusicVolume));
        mixer.SetFloat(AmbienceParameter, ToDecibels(GameSettings.AmbienceVolume));
        mixer.SetFloat(SfxParameter, ToDecibels(GameSettings.SfxVolume));
    }

    // Converts a volume from 0 to 1 to decibels. Zero becomes the mixer's silent value.
    private static float ToDecibels(float volume)
    {
        return volume <= 0.0001f ? -80f : Mathf.Log10(volume) * 20f;
    }

    // Returns the cue for the personality, so one event can choose between three sounds.
    private static SfxCue ByPersonality(PersonalityType type, SfxCue a, SfxCue b, SfxCue c)
    {
        switch (type)
        {
            case PersonalityType.A:
                return a;
            case PersonalityType.B:
                return b;
            default:
                return c;
        }
    }

    // Only a drop in health is a hit. The killing blow plays the death sound instead.
    private void OnHealthChanged(float current)
    {
        bool dropped = current < lastHealth;
        lastHealth = current;

        if (dropped && !player.Health.IsDead)
        {
            Play(SfxCue.Hurt);
        }
    }

    private void OnDied()
    {
        Play(SfxCue.Death);
    }

    private void OnAbilityStarted(AbilityType ability)
    {
        switch (ability)
        {
            case AbilityType.Attack:
                Play(ByPersonality(player.Personality.Current,
                    SfxCue.AttackSwingA, SfxCue.AttackSwingB, SfxCue.AttackSwingC));
                break;
            case AbilityType.Heal:
                Play(SfxCue.Heal);
                break;
            case AbilityType.Invisible:
                Play(SfxCue.Invisible);
                break;
            case AbilityType.Dash:
                Play(SfxCue.Dash);
                break;
            case AbilityType.Sense:
                Play(SfxCue.Sense);
                break;
            case AbilityType.ImproveVision:
                Play(SfxCue.ImproveVision);
                break;
        }
    }

    // Raised only when the attack hit something.
    private void OnAttackPerformed(Vector3 origin, float damage)
    {
        Play(SfxCue.AttackHit);
    }

    // An item count that went up is a pickup. Clue points and bonus clues have their own sounds.
    private void OnInventoryChanged(ItemType item, int count)
    {
        bool gained = count > lastCounts[(int)item];
        lastCounts[(int)item] = count;

        if (!gained)
        {
            return;
        }

        switch (item)
        {
            case ItemType.CluePoint:
                Play(SfxCue.ClueGained);
                break;
            case ItemType.BonusClue1:
            case ItemType.BonusClue2:
                Play(SfxCue.BonusClueGained);
                break;
            default:
                Play(SfxCue.Pickup);
                break;
        }
    }

    private void OnConsumed(ItemType item)
    {
        Play(SfxCue.Eat);
    }

    private void OnInteracted(IInteractable target)
    {
        Play(SfxCue.Interact);
    }

    private void OnActionCounted()
    {
        Play(SfxCue.ActionTick);
    }

    private void OnUpcomingRevealed(PersonalityType next)
    {
        Play(SfxCue.UpcomingRevealed);
    }

    private void OnShifted(PersonalityType previous, PersonalityType current)
    {
        Play(ByPersonality(current, SfxCue.ShiftToA, SfxCue.ShiftToB, SfxCue.ShiftToC));
    }

    private void OnStateChanged(GameState state)
    {
        if (state == GameState.Completed)
        {
            Play(SfxCue.Win);
        }
        else if (state == GameState.Failed)
        {
            Play(SfxCue.Lose, loseDelay);
        }
    }
}