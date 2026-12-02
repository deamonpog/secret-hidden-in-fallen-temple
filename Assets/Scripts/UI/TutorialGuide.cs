using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;

/// <summary>
/// Runs the tutorial in the tutorial run only. At the start it explains the personalities,
/// including Shade's fear, then shows one-time tips in a tip box at the moments they matter,
/// each for tipSeconds and queued when several come at once. The objectives panel shows the
/// current step and the next one and never times out. A step is ticked whenever it happens, in
/// any order. For the current step it picks a target (a fruit, a flower, a shrine, a pilgrim or
/// a monk), preferring targets away from restless lions, and TutorialPointer shows the way. It
/// only reads game state and events, so it changes no gameplay.
/// </summary>
[DefaultExecutionOrder(100)]
public class TutorialGuide : MonoBehaviour
{
    // The tutorial steps, in the order of stepTexts.
    private enum Step
    {
        PickFruit,
        PickFlowers,
        OfferFlowers,
        TradePilgrim,
        UseTrack,
        TradeMonk,
        PrayBonus,
        WakeSecret,
        OpenSecret
    }

    // The one-time tips. Each is shown at most once per tutorial.
    private enum Tip
    {
        Personalities,
        ShadeFear,
        Follow,
        Flower,
        Fruit,
        Action,
        Upcoming,
        Shift,
        ShadeNow,
        Shrine,
        Npc,
        Clues,
        NoClues,
        BonusClue,
        Secret,
        Lion,
        LowHealth
    }

    private const int StepCount = 9;
    private const int TipCount = 17;

    // A normal shrine needs this many flowers by default, for choosing between flowers and shrine.
    private const int FlowersPerShrine = 3;

    [Header("Game")]
    [SerializeField] private GameManager gameManager;
    [SerializeField] private Player player;
    // Shows the way to the target of the current step. Optional.
    [SerializeField] private TutorialPointer pointer;

    [Header("Tip box")]
    // The box with the tip text. Its alpha fades the tip in and out.
    [SerializeField] private CanvasGroup tipGroup;
    [SerializeField] private TMP_Text tipText;
    // Seconds each tip stays, fades included. The tip timer stops while the game is paused.
    [SerializeField] private float tipSeconds = 12f;
    [SerializeField] private float tipFade = 0.4f;

    [Header("Objectives")]
    // The panel under the emblem, switched on only in the tutorial run.
    [SerializeField] private GameObject objectivesRoot;
    [SerializeField] private TMP_Text objectivesText;
    [SerializeField] private string objectivesTitle = "Tutorial";
    [SerializeField] private string allDoneText = "Tutorial complete";
    // Strength of the row with the next step, below the current one.
    [SerializeField, Range(0f, 1f)] private float nextAlpha = 0.55f;
    // One text per step, in the order of the steps.
    [SerializeField] private string[] stepTexts =
    {
        "Pick up a fruit",
        "Pick 3 flowers",
        "Offer them at the glowing shrine",
        "Trade fruit with a pilgrim for clue points",
        "Press Left Shift to Track",
        "Trade fruit with a monk for a bonus clue",
        "Pray at the bonus shrine",
        "Wake the Secret",
        "Open the Secret"
    };

    [Header("Targets")]
    // Seconds between two choices of the target.
    [SerializeField] private float retargetSeconds = 0.5f;
    // Targets this close to a restless lion are only picked when no other target exists.
    [SerializeField] private float lionAvoidRadius = 18f;

    [Header("Distances")]
    // A tip shows when an active shrine or a living lion is this close to the player.
    [SerializeField] private float shrineTipRadius = 6f;
    [SerializeField] private float lionTipRadius = 12f;
    // The low health tip shows below this share of the player's health.
    [SerializeField, Range(0f, 1f)] private float lowHealthShare = 0.4f;

    [Header("Tip texts")]
    [SerializeField] private string personalitiesTip =
        "You start as Thinker. Every 5th action shifts you into another personality: Reaver, Shade or Thinker. Each sees and acts differently.";
    [SerializeField] private string shadeFearTip =
        "Shade fears everything: lingering near trees hurts him, and squirrels turn on him. Pilgrims and monks calm him.";
    [SerializeField] private string followTip = "Follow the golden trail to your next step, listed on the left.";
    [SerializeField] private string flowerTip = "Press E to pick flowers. Glowing shrines need them.";
    [SerializeField] private string fruitTip =
        "Press E to pick up fruit. It heals you (key 1), and pilgrims and monks trade for it.";
    [SerializeField] private string actionTip =
        "That was an action. The marks at the top left count them; the 5th one shifts you.";
    [SerializeField] private string upcomingTip = "The small face shows who you become at the next shift.";
    [SerializeField] private string shiftTip =
        "You shifted! Your look, your skills (mouse buttons) and what you can do have changed.";
    [SerializeField] private string shadeNowTip =
        "You are Shade: keep moving past trees, which hurt you, and squirrels, which attack you. Stay near pilgrims and monks.";
    [SerializeField] private string shrineTip = "This shrine glows: offer 3 flowers to wake the next one in the chain.";
    [SerializeField] private string npcTip = "Give fruit to pilgrims for clue points, and to monks for bonus clues.";
    [SerializeField] private string cluesTip =
        "Press Left Shift to Track. It spends a clue point and points the way for a few seconds.";
    [SerializeField] private string noCluesTip =
        "Out of clue points. Trade fruit with pilgrims for more; they trade again after a while.";
    [SerializeField] private string bonusClueTip =
        "A bonus clue! Track now also points to its bonus shrine, and the clue is never spent.";
    [SerializeField] private string secretTip = "The Secret has appeared. Track points to it now.";
    [SerializeField] private string lionTip = "A lion! Lions hunt every personality. Hide in a bush, or let a monk calm it.";
    [SerializeField] private string lowHealthTip = "Your health is low. Eat fruit (key 1) or cooked squirrel (key 2) to heal.";

    private readonly bool[] done = new bool[StepCount];
    private readonly bool[] shown = new bool[TipCount];
    private readonly Queue<string> tipQueue = new Queue<string>();
    private readonly StringBuilder builder = new StringBuilder();

    private InteractionSensor sensor;
    private Tracker tracker;
    private int[] lastCounts;
    private float tipLeft;
    private float retargetLeft;
    // True while this is the tutorial run and play has started.
    private bool running;

    private void Awake()
    {
        if (gameManager == null || player == null)
        {
            Debug.LogError("TutorialGuide needs the GameManager and the Player assigned.", this);
            enabled = false;
            return;
        }

        sensor = player.GetComponent<InteractionSensor>();
        tracker = player.GetComponent<Tracker>();
        lastCounts = new int[System.Enum.GetValues(typeof(ItemType)).Length];
        ShowBoxes(false);
    }

    private void OnEnable()
    {
        gameManager.StateChanged += OnStateChanged;
        player.InventoryChanged += OnInventoryChanged;
        player.Health.Changed += OnHealthChanged;
        player.Personality.ActionCounted += OnActionCounted;
        player.Personality.UpcomingRevealed += OnUpcomingRevealed;
        player.Personality.Shifted += OnShifted;
        Shrine.Used += OnShrineUsed;
        Shrine.Revealed += OnSecretRevealed;

        if (sensor != null)
        {
            sensor.Interacted += OnInteracted;
        }

        if (tracker != null)
        {
            tracker.Failed += OnTrackFailed;
        }
    }

    private void OnDisable()
    {
        Shrine.Used -= OnShrineUsed;
        Shrine.Revealed -= OnSecretRevealed;

        if (gameManager != null)
        {
            gameManager.StateChanged -= OnStateChanged;
        }

        if (player != null)
        {
            player.InventoryChanged -= OnInventoryChanged;

            if (player.Health != null)
            {
                player.Health.Changed -= OnHealthChanged;
            }

            if (player.Personality != null)
            {
                player.Personality.ActionCounted -= OnActionCounted;
                player.Personality.UpcomingRevealed -= OnUpcomingRevealed;
                player.Personality.Shifted -= OnShifted;
            }
        }

        if (sensor != null)
        {
            sensor.Interacted -= OnInteracted;
        }

        if (tracker != null)
        {
            tracker.Failed -= OnTrackFailed;
        }
    }

    private void OnValidate()
    {
        tipSeconds = Mathf.Max(0.5f, tipSeconds);
        tipFade = Mathf.Clamp(tipFade, 0f, tipSeconds * 0.5f);
        retargetSeconds = Mathf.Max(0.1f, retargetSeconds);
        lionAvoidRadius = Mathf.Max(0f, lionAvoidRadius);
        shrineTipRadius = Mathf.Max(0f, shrineTipRadius);
        lionTipRadius = Mathf.Max(0f, lionTipRadius);
    }

    // While the tutorial runs and play goes on: ticks Track, shows the tips that come from being
    // near something and points at the target of the current step. Then fades the tip box.
    private void Update()
    {
        if (!running)
        {
            return;
        }

        if (gameManager.State == GameState.Playing)
        {
            if (tracker != null && tracker.Active)
            {
                Complete(Step.UseTrack);
            }

            CheckNearby();
            UpdatePointer(Time.deltaTime);
        }
        else if (pointer != null)
        {
            pointer.Hide();
        }

        UpdateTip(Time.deltaTime);
    }

    // The tutorial starts the first time the tutorial run is played: the boxes appear, the
    // carried items are noted, and the personality tips show. A finished run ticks the last step.
    private void OnStateChanged(GameState state)
    {
        if (state == GameState.Playing && !running && gameManager.IsTutorial)
        {
            running = true;
            for (int i = 0; i < lastCounts.Length; i++)
            {
                lastCounts[i] = player.Count((ItemType)i);
            }

            ShowBoxes(true);
            ShowTip(Tip.Personalities, personalitiesTip);
            ShowTip(Tip.ShadeFear, shadeFearTip);
            ShowTip(Tip.Follow, followTip);
            RefreshObjectives();
        }
        else if (state == GameState.Completed && running)
        {
            Complete(Step.OpenSecret);
        }
    }

    private void ShowBoxes(bool show)
    {
        if (objectivesRoot != null)
        {
            objectivesRoot.SetActive(show);
        }

        if (tipGroup != null)
        {
            tipGroup.alpha = 0f;
        }
    }

    // Item gains tick the fruit and flower steps and bring the clue tips.
    private void OnInventoryChanged(ItemType item, int count)
    {
        int index = (int)item;
        bool gained = count > lastCounts[index];
        lastCounts[index] = count;

        if (!running || !gained)
        {
            return;
        }

        switch (item)
        {
            case ItemType.Fruit:
                Complete(Step.PickFruit);
                break;
            case ItemType.Flower:
                if (count >= FlowersPerShrine)
                {
                    Complete(Step.PickFlowers);
                }
                break;
            case ItemType.CluePoint:
                ShowTip(Tip.Clues, cluesTip);
                break;
            case ItemType.BonusClue1:
            case ItemType.BonusClue2:
                ShowTip(Tip.BonusClue, bonusClueTip);
                break;
        }
    }

    private void OnHealthChanged(float current)
    {
        Health health = player.Health;
        if (running && !health.IsDead && health.Max > 0f && current / health.Max < lowHealthShare)
        {
            ShowTip(Tip.LowHealth, lowHealthTip);
        }
    }

    private void OnActionCounted()
    {
        if (running)
        {
            ShowTip(Tip.Action, actionTip);
        }
    }

    private void OnUpcomingRevealed(PersonalityType next)
    {
        if (running)
        {
            ShowTip(Tip.Upcoming, upcomingTip);
        }
    }

    // The first shift explains what changed. Becoming Shade repeats the warning about his fear.
    private void OnShifted(PersonalityType previous, PersonalityType current)
    {
        if (!running)
        {
            return;
        }

        ShowTip(Tip.Shift, shiftTip);
        if (current == PersonalityType.B)
        {
            ShowTip(Tip.ShadeNow, shadeNowTip);
        }
    }

    // A trade with a pilgrim or a monk ticks its step. A monk is an Npc whose reward is a
    // bonus clue, even when it hands out clue points instead.
    private void OnInteracted(IInteractable target)
    {
        Npc npc = target as Npc;
        if (!running || npc == null)
        {
            return;
        }

        Complete(IsMonk(npc) ? Step.TradeMonk : Step.TradePilgrim);
    }

    // A satisfied normal shrine means its flowers were picked and offered; a used bonus shrine
    // ticks the prayer step.
    private void OnShrineUsed(Shrine shrine)
    {
        if (!running)
        {
            return;
        }

        if (shrine.IsBonus)
        {
            Complete(Step.PrayBonus);
        }
        else if (shrine.Kind == ShrineKind.Normal)
        {
            Complete(Step.PickFlowers);
            Complete(Step.OfferFlowers);
        }
    }

    private void OnSecretRevealed(Shrine shrine)
    {
        if (running)
        {
            Complete(Step.WakeSecret);
            ShowTip(Tip.Secret, secretTip);
        }
    }

    private void OnTrackFailed(Tracker.Failure failure)
    {
        if (running && failure == Tracker.Failure.NoCluePoint)
        {
            ShowTip(Tip.NoClues, noCluesTip);
        }
    }

    private static bool IsMonk(Npc npc)
    {
        return npc.RewardItem == ItemType.BonusClue1 || npc.RewardItem == ItemType.BonusClue2;
    }

    // Tips for what the player stands next to: the interaction target (a flower, a fruit, a
    // pilgrim or monk), an active shrine nearby, or a living lion nearby.
    private void CheckNearby()
    {
        IInteractable target = sensor != null ? sensor.Current : null;
        ItemSource source = target as ItemSource;
        if (source != null)
        {
            if (source.Item == ItemType.Flower)
            {
                ShowTip(Tip.Flower, flowerTip);
            }
            else if (source.Item == ItemType.Fruit)
            {
                ShowTip(Tip.Fruit, fruitTip);
            }
        }
        else if (target is Npc)
        {
            ShowTip(Tip.Npc, npcTip);
        }

        Vector3 position = player.transform.position;

        if (!shown[(int)Tip.Shrine])
        {
            IReadOnlyList<Shrine> shrines = gameManager.Shrines;
            for (int i = 0; i < shrines.Count; i++)
            {
                Shrine shrine = shrines[i];
                if (shrine.Kind == ShrineKind.Normal && shrine.Active && !shrine.Satisfied
                    && (shrine.transform.position - position).sqrMagnitude <= shrineTipRadius * shrineTipRadius)
                {
                    ShowTip(Tip.Shrine, shrineTip);
                    break;
                }
            }
        }

        if (!shown[(int)Tip.Lion])
        {
            IReadOnlyList<Lion> lions = Lion.Active;
            for (int i = 0; i < lions.Count; i++)
            {
                if (!lions[i].Health.IsDead
                    && (lions[i].transform.position - position).sqrMagnitude <= lionTipRadius * lionTipRadius)
                {
                    ShowTip(Tip.Lion, lionTip);
                    break;
                }
            }
        }
    }

    // Every retargetSeconds, picks the target of the current step and hands it to the pointer.
    private void UpdatePointer(float dt)
    {
        if (pointer == null)
        {
            return;
        }

        retargetLeft -= dt;
        if (retargetLeft > 0f)
        {
            return;
        }

        retargetLeft = retargetSeconds;
        Transform target = FindTarget(CurrentStep());
        if (target != null)
        {
            pointer.Show(target);
        }
        else
        {
            pointer.Hide();
        }
    }

    // The thing the player should go to for a step. A step that needs an item the player lacks
    // points at that item first: flowers before a shrine, fruit before a trade. Track has no
    // target, because it is a key press.
    private Transform FindTarget(int step)
    {
        switch ((Step)step)
        {
            case Step.PickFruit:
                return BestItem(ItemType.Fruit);
            case Step.PickFlowers:
                return BestItem(ItemType.Flower);
            case Step.OfferFlowers:
            case Step.WakeSecret:
                return player.Count(ItemType.Flower) < FlowersPerShrine
                    ? BestItem(ItemType.Flower)
                    : BestShrine(ShrineKind.Normal);
            case Step.TradePilgrim:
                return player.Count(ItemType.Fruit) > 0 ? BestNpc(false) : BestItem(ItemType.Fruit);
            case Step.TradeMonk:
                return player.Count(ItemType.Fruit) > 0 ? BestNpc(true) : BestItem(ItemType.Fruit);
            case Step.PrayBonus:
                return BestBonusShrine();
            case Step.OpenSecret:
                return BestShrine(ShrineKind.Secret);
            default:
                return null;
        }
    }

    // The nearest item source of this item that the current personality can use now.
    private Transform BestItem(ItemType item)
    {
        Transform best = null;
        float bestScore = float.MaxValue;
        IReadOnlyList<ItemSource> sources = ItemSource.All;
        for (int i = 0; i < sources.Count; i++)
        {
            ItemSource source = sources[i];
            if (source != null && source.Item == item && source.CanInteract(player))
            {
                Consider(source.transform, ref best, ref bestScore);
            }
        }

        return best;
    }

    // The nearest pilgrim or monk that has not traded yet.
    private Transform BestNpc(bool monk)
    {
        Transform best = null;
        float bestScore = float.MaxValue;
        IReadOnlyList<Npc> npcs = Npc.Active;
        for (int i = 0; i < npcs.Count; i++)
        {
            Npc npc = npcs[i];
            if (!npc.Given && IsMonk(npc) == monk)
            {
                Consider(npc.transform, ref best, ref bestScore);
            }
        }

        return best;
    }

    // The nearest active, unused shrine of a kind.
    private Transform BestShrine(ShrineKind kind)
    {
        Transform best = null;
        float bestScore = float.MaxValue;
        IReadOnlyList<Shrine> shrines = gameManager.Shrines;
        for (int i = 0; i < shrines.Count; i++)
        {
            Shrine shrine = shrines[i];
            if (shrine.Kind == kind && shrine.Active && !shrine.Satisfied)
            {
                Consider(shrine.transform, ref best, ref bestScore);
            }
        }

        return best;
    }

    // The nearest unused bonus shrine, preferring one whose bonus clue the player carries.
    private Transform BestBonusShrine()
    {
        Transform best = null;
        float bestScore = float.MaxValue;
        IReadOnlyList<Shrine> shrines = gameManager.Shrines;
        for (int pass = 0; pass < 2 && best == null; pass++)
        {
            for (int i = 0; i < shrines.Count; i++)
            {
                Shrine shrine = shrines[i];
                bool carried = player.Count(shrine.BonusClue) > 0;
                if (shrine.IsBonus && shrine.Active && !shrine.Satisfied && (carried || pass == 1))
                {
                    Consider(shrine.transform, ref best, ref bestScore);
                }
            }
        }

        return best;
    }

    // Keeps the candidate when it scores better. The score is the distance to the player, plus
    // a large penalty when a restless lion is within lionAvoidRadius, so a target near a lion is
    // picked only when nothing safer exists.
    private void Consider(Transform candidate, ref Transform best, ref float bestScore)
    {
        float score = Vector3.Distance(candidate.position, player.transform.position);
        if (NearRestlessLion(candidate.position))
        {
            score += 100000f;
        }

        if (score < bestScore)
        {
            bestScore = score;
            best = candidate;
        }
    }

    // True when a living lion that is not calm stands within lionAvoidRadius of the point.
    private bool NearRestlessLion(Vector3 point)
    {
        IReadOnlyList<Lion> lions = Lion.Active;
        float radiusSqr = lionAvoidRadius * lionAvoidRadius;
        for (int i = 0; i < lions.Count; i++)
        {
            Lion lion = lions[i];
            if (!lion.Health.IsDead && !lion.Distracted
                && (lion.transform.position - point).sqrMagnitude <= radiusSqr)
            {
                return true;
            }
        }

        return false;
    }

    // Queues a tip the first time it is asked for. Later calls do nothing.
    private void ShowTip(Tip tip, string text)
    {
        int index = (int)tip;
        if (shown[index])
        {
            return;
        }

        shown[index] = true;
        if (!string.IsNullOrEmpty(text))
        {
            tipQueue.Enqueue(text);
        }
    }

    // Shows the next queued tip when the box is free, and fades the box in at the start and
    // out at the end of each tip.
    private void UpdateTip(float dt)
    {
        if (tipGroup == null || tipText == null)
        {
            return;
        }

        if (tipLeft <= 0f)
        {
            if (tipQueue.Count == 0)
            {
                tipGroup.alpha = 0f;
                return;
            }

            tipText.text = tipQueue.Dequeue();
            tipLeft = tipSeconds;
        }

        tipLeft -= dt;
        float age = tipSeconds - tipLeft;
        float alpha = 1f;
        if (tipFade > 0f)
        {
            alpha = Mathf.Min(Mathf.Clamp01(age / tipFade), Mathf.Clamp01(tipLeft / tipFade));
        }

        tipGroup.alpha = alpha;
    }

    // The first step not done yet, or StepCount when all are done.
    private int CurrentStep()
    {
        for (int i = 0; i < StepCount; i++)
        {
            if (!done[i])
            {
                return i;
            }
        }

        return StepCount;
    }

    // The first step after the given one that is not done yet, or StepCount.
    private int NextStep(int after)
    {
        for (int i = after + 1; i < StepCount; i++)
        {
            if (!done[i])
            {
                return i;
            }
        }

        return StepCount;
    }

    // Ticks a step and redraws the objectives. Ticking a done step does nothing.
    private void Complete(Step step)
    {
        int index = (int)step;
        if (done[index])
        {
            return;
        }

        done[index] = true;
        retargetLeft = 0f;
        RefreshObjectives();
    }

    // Writes the objectives: a title, the current step in bold with "> ", and the next step
    // below it, dimmed. When every step is done, the done text shows instead.
    private void RefreshObjectives()
    {
        if (objectivesText == null)
        {
            return;
        }

        int current = CurrentStep();
        builder.Length = 0;
        builder.Append("<b>").Append(objectivesTitle).Append("</b>");

        if (current >= StepCount)
        {
            builder.Append('\n').Append(allDoneText);
        }
        else
        {
            builder.Append('\n').Append("<b>> ").Append(StepText(current)).Append("</b>");

            int next = NextStep(current);
            if (next < StepCount)
            {
                builder.Append('\n').Append("<alpha=#").Append(Mathf.RoundToInt(nextAlpha * 255f).ToString("X2"))
                       .Append(">Then: ").Append(StepText(next));
            }
        }

        objectivesText.text = builder.ToString();
    }

    private string StepText(int step)
    {
        return stepTexts != null && step < stepTexts.Length ? stepTexts[step] : ((Step)step).ToString();
    }
}
