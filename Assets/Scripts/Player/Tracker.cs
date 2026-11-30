using System;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Handles the Track button. A press spends one clue point and, for a few seconds, gives the
/// direction to the nearest active shrine of the lowest tier. The same press also points, for
/// the same time, to each unused bonus shrine whose bonus clue the player holds; bonus clues
/// are kept, not spent. Directions follow the NavMesh path, so they bend around obstacles.
/// A press with no main target costs nothing.
/// </summary>
[RequireComponent(typeof(Player))]
[RequireComponent(typeof(PlayerInputReader))]
public class Tracker : MonoBehaviour
{
    // Why a press of the Track button did nothing on the main tracker.
    public enum Failure { NoTarget, NoCluePoint }

    // Bonus tracker slots: 0 follows BonusClue1 (speed shrine), 1 follows BonusClue2 (vision shrine).
    public const int BonusSlots = 2;

    // Raised when a press does nothing on the main tracker, so the HUD can say why.
    public event Action<Failure> Failed;

    [SerializeField] private GameManager gameManager;
    [SerializeField] private float showSeconds = 5f;

    // How far from the player or the shrine a NavMesh point may be found.
    [SerializeField] private float sampleDistance = 3f;

    private Player player;
    private PlayerInputReader input;
    private NavMeshPath path;
    private float secondsLeft;

    private readonly Shrine[] bonusTargets = new Shrine[BonusSlots];
    private readonly Vector3[] bonusDirections = new Vector3[BonusSlots];
    private readonly float[] bonusSecondsLeft = new float[BonusSlots];

    // True while the main direction is being shown.
    public bool Active => secondsLeft > 0f;

    // Flat unit vector toward the main target, or zero when there is none.
    public Vector3 Direction { get; private set; }

    // The shrine the main tracker points at, or null when nothing is shown.
    public Shrine Target { get; private set; }

    public float SecondsLeft => secondsLeft;

    // True while the bonus tracker in this slot is being shown.
    public bool BonusActive(int slot)
    {
        return bonusSecondsLeft[slot] > 0f;
    }

    // Flat unit vector toward the bonus shrine of this slot, or zero when there is none.
    public Vector3 BonusDirection(int slot)
    {
        return bonusDirections[slot];
    }

    // The bonus clue a slot follows.
    public static ItemType BonusClueFor(int slot)
    {
        return slot == 0 ? ItemType.BonusClue1 : ItemType.BonusClue2;
    }

    private void Awake()
    {
        if (gameManager == null)
        {
            Debug.LogError("Tracker needs the GameManager assigned.", this);
            enabled = false;
            return;
        }

        player = GetComponent<Player>();
        input = GetComponent<PlayerInputReader>();
        path = new NavMeshPath();
    }

    private void OnEnable()
    {
        input.TrackPressed += OnTrackPressed;
    }

    private void OnDisable()
    {
        input.TrackPressed -= OnTrackPressed;
    }

    private void OnValidate()
    {
        showSeconds = Mathf.Max(0.1f, showSeconds);
        sampleDistance = Mathf.Max(0.1f, sampleDistance);
    }

    // Counts down the display times and keeps the shown directions up to date.
    private void Update()
    {
        UpdateMain();

        for (int slot = 0; slot < BonusSlots; slot++)
        {
            UpdateBonus(slot);
        }
    }

    private void UpdateMain()
    {
        if (!Active)
        {
            return;
        }

        secondsLeft -= Time.deltaTime;
        if (secondsLeft <= 0f)
        {
            secondsLeft = 0f;
            Target = null;
            Direction = Vector3.zero;
            return;
        }

        Direction = DirectionTo(Target);
    }

    // Counts down one bonus tracker and stops it early once its shrine has been used.
    private void UpdateBonus(int slot)
    {
        if (!BonusActive(slot))
        {
            return;
        }

        bonusSecondsLeft[slot] -= Time.deltaTime;
        Shrine target = bonusTargets[slot];
        if (bonusSecondsLeft[slot] <= 0f || target == null || target.Satisfied)
        {
            bonusSecondsLeft[slot] = 0f;
            bonusTargets[slot] = null;
            bonusDirections[slot] = Vector3.zero;
            return;
        }

        bonusDirections[slot] = DirectionTo(target);
    }

    private void OnTrackPressed()
    {
        // Bonus trackers cost nothing, so they start even when the main tracker cannot.
        StartBonusTrackers();

        Shrine target = FindTarget();
        if (target == null)
        {
            Failed?.Invoke(Failure.NoTarget);
            return;
        }

        if (!player.TryRemove(ItemType.CluePoint))
        {
            Failed?.Invoke(Failure.NoCluePoint);
            return;
        }

        Target = target;
        secondsLeft = showSeconds;
        Direction = DirectionTo(Target);
        player.RegisterCountedAction();
    }

    // Starts each bonus tracker whose bonus clue the player holds and whose shrine is
    // still unused. The clue stays with the player.
    private void StartBonusTrackers()
    {
        for (int slot = 0; slot < BonusSlots; slot++)
        {
            ItemType clue = BonusClueFor(slot);
            if (player.Count(clue) <= 0)
            {
                continue;
            }

            Shrine shrine = FindBonusShrine(clue);
            if (shrine == null)
            {
                continue;
            }

            bonusTargets[slot] = shrine;
            bonusSecondsLeft[slot] = showSeconds;
            bonusDirections[slot] = DirectionTo(shrine);
        }
    }

    // Returns the active, unused bonus shrine tracked by this clue, or null.
    private Shrine FindBonusShrine(ItemType clue)
    {
        foreach (Shrine shrine in gameManager.Shrines)
        {
            if (shrine.IsBonus && shrine.BonusClue == clue && shrine.Active && !shrine.Satisfied)
            {
                return shrine;
            }
        }

        return null;
    }

    // Returns the active, unsatisfied normal or secret shrine with the lowest tier, nearest
    // first on a tie. Bonus shrines are left to the bonus trackers.
    private Shrine FindTarget()
    {
        Shrine best = null;
        float bestDistance = float.MaxValue;

        foreach (Shrine shrine in gameManager.Shrines)
        {
            if (shrine.IsBonus || !shrine.Active || shrine.Satisfied)
            {
                continue;
            }

            float distance = (shrine.transform.position - transform.position).sqrMagnitude;
            bool better = best == null
                || shrine.Tier < best.Tier
                || (shrine.Tier == best.Tier && distance < bestDistance);

            if (better)
            {
                best = shrine;
                bestDistance = distance;
            }
        }

        return best;
    }

    // Aims at the first corner of the NavMesh path to the shrine, or straight at the shrine
    // when there is no path. Returns a flat unit vector, or zero.
    private Vector3 DirectionTo(Shrine target)
    {
        Vector3 from = transform.position;
        Vector3 to = target.transform.position;
        Vector3 aim = to;

        if (NavMesh.SamplePosition(from, out NavMeshHit start, sampleDistance, NavMesh.AllAreas)
            && NavMesh.SamplePosition(to, out NavMeshHit end, sampleDistance, NavMesh.AllAreas)
            && NavMesh.CalculatePath(start.position, end.position, NavMesh.AllAreas, path)
            && path.corners.Length > 1)
        {
            aim = path.corners[1];
        }

        Vector3 flat = aim - from;
        flat.y = 0f;
        return flat.sqrMagnitude > 0.0001f ? flat.normalized : Vector3.zero;
    }
}