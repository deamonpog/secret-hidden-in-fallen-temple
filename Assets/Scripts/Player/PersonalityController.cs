using System;
using UnityEngine;

/// <summary>
/// Owns the player's current personality and shifts it as counted actions accumulate.
/// Gameplay code calls RegisterCountedAction once for every counted action performed.
/// A shift happens on every ActionsPerShift-th action. The next personality is chosen at the
/// start of each cycle and is revealed once RevealAtAction actions have happened.
/// </summary>
[DefaultExecutionOrder(-100)]
public class PersonalityController : MonoBehaviour
{
    // The number of counted actions that must happen before the player shifts to a new personality.
    public const int ActionsPerShift = 5;

    // The number of counted actions that must happen before the next personality is revealed to the player.
    public const int RevealAtAction = 3;

    [Tooltip("Start each run as a random personality. Untick it to always start as Starting Personality.")]
    [SerializeField] private bool randomStart = true;

    [SerializeField] private PersonalityType startingPersonality = PersonalityType.C;

    // The tutorial run always starts as this personality, whatever Random Start says.
    [SerializeField] private PersonalityType tutorialPersonality = PersonalityType.C;

    // One profile per personality, in any order. Each profile names the personality it belongs to.
    [SerializeField] private PersonalityProfile[] profiles;

    private System.Random random;

    // The assigned profiles sorted by personality, so a profile is found by its enum value.
    private PersonalityProfile[] profileByType;

    // The next personality.
    private PersonalityType upcoming;

    public PersonalityType Current { get; private set; }

    // The number of counted actions that have happened in the current cycle.
    public int ActionsInCycle { get; private set; }

    // The profile of the current personality. Null when none was assigned for it.
    public PersonalityProfile CurrentProfile => profileByType[(int)Current];

    /// <summary>The profile of any personality, for example the upcoming one. Null when none was assigned.</summary>
    public PersonalityProfile ProfileFor(PersonalityType type) => profileByType[(int)type];

    // The next personality, or null while it is still hidden from the player.
    public PersonalityType? Upcoming => ActionsInCycle >= RevealAtAction ? upcoming : (PersonalityType?)null;

    // Raised once per cycle, with the personality the player will shift into.
    public event Action<PersonalityType> UpcomingRevealed;

    // Raised after every counted action has been registered.
    public event Action ActionCounted;

    // Raised after a shift, with the previous and the new personality.
    public event Action<PersonalityType, PersonalityType> Shifted;

    // Every other component reads Current in its own Awake or Start, which run after this one.
    private void Awake()
    {
        BuildProfileLookup();
        random = new System.Random();
        if (GameManager.TutorialPending)
        {
            Current = tutorialPersonality;
        }
        else
        {
            Current = randomStart ? (PersonalityType)random.Next(PersonalityCount()) : startingPersonality;
        }

        upcoming = RollUpcoming();
    }

    // Sorts the assigned profiles by personality and reports any that are missing or duplicated.
    private void BuildProfileLookup()
    {
        int count = PersonalityCount();
        profileByType = new PersonalityProfile[count];

        if (profiles != null)
        {
            foreach (PersonalityProfile profile in profiles)
            {
                if (profile == null)
                {
                    continue;
                }

                int index = (int)profile.Personality;
                if (profileByType[index] != null)
                {
                    Debug.LogError($"Two profiles are assigned to personality {profile.Personality}.", this);
                }

                profileByType[index] = profile;
            }
        }

        for (int i = 0; i < count; i++)
        {
            if (profileByType[i] == null)
            {
                Debug.LogError($"No profile is assigned to personality {(PersonalityType)i}.", this);
            }
        }
    }

    // Records one counted action and shifts personality when the cycle is complete.
    public void RegisterCountedAction()
    {
        ActionsInCycle++;

        if (ActionsInCycle == RevealAtAction)
        {
            UpcomingRevealed?.Invoke(upcoming);
        }

        if (ActionsInCycle >= ActionsPerShift)
        {
            Shift();
        }

        ActionCounted?.Invoke();
    }

    private void Shift()
    {
        PersonalityType previous = Current;
        Current = upcoming;
        ActionsInCycle = 0;
        upcoming = RollUpcoming();
        Shifted?.Invoke(previous, Current);
    }

    // Picks any personality other than the current one, each with equal chance.
    private PersonalityType RollUpcoming()
    {
        int count = PersonalityCount();
        int offset = random.Next(1, count);
        return (PersonalityType)(((int)Current + offset) % count);
    }

    private static int PersonalityCount()
    {
        return Enum.GetValues(typeof(PersonalityType)).Length;
    }
}