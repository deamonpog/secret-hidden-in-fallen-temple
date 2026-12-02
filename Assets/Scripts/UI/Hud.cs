using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Draws the HUD from game state. It only reads state and never changes gameplay.
/// A shift swaps the whole sprite set, because the art is colored per personality.
/// The health fill is the one part drawn in code, tinted with the profile color.
/// Keyboard and mouse only for now, so the key label is static text.
/// A centred banner names each shrine the player satisfies, each bonus shrine and the Secret
/// when it appears.
/// </summary>
[DefaultExecutionOrder(100)]
public class Hud : MonoBehaviour
{
    // The sprites that differ per personality. One entry per personality, like PlayerAnimator.
    [Serializable]
    private class Skin
    {
        public PersonalityType personality;
        //public Sprite emblem;
        //public Sprite personalityFrame;
        public Sprite actionBackground;
        public Sprite actionFilled;
        public Sprite healthIcon;
        public Sprite itemFrame;
        public Sprite consumableFrame;
        public Sprite skillFrame;
        public Sprite trackRing;
        public Sprite promptFrame;
        public Sprite promptKeyFrame;
    }

    // One row of the item column. The count is the sum of the listed items.
    [Serializable]
    private class ItemRow
    {
        public Image frame;
        public TMP_Text count;
        public ItemType[] items;
    }

    // A consume slot. The item must match the slot of the same number in Player.
    [Serializable]
    private class ConsumableSlot
    {
        public Image frame;
        public Image icon;
        public ItemType item;
    }

    // A skill button. The cooldown Image must be Filled, Radial 360.
    [Serializable]
    private class SkillSlot
    {
        public Image frame;
        public Image icon;
        public Image cooldown;
    }

    [Header("Game")]
    [SerializeField] private Player player;
    [SerializeField] private GameManager gameManager;

    // Optional. When empty, the component on the player is used.
    [SerializeField] private Tracker tracker;
    [SerializeField] private InteractionSensor sensor;

    // Optional. When empty, the main camera is used.
    [SerializeField] private Camera viewCamera;

    [Header("Sprites")]
    [SerializeField] private Skin[] skins;

    // Ability icons in AbilityType order: Attack, Heal, Invisible, Dash, Sense, ImproveVision.
    [SerializeField] private Sprite[] abilityIcons;
    [SerializeField] private Sprite pipEmpty;
    [SerializeField] private Sprite starFilled;
    [SerializeField] private Sprite starEmpty;

    [Header("Personality and actions")]
    [SerializeField] private Image emblemFrame;
    [SerializeField] private Image emblemIcon;
    [SerializeField] private Image actionBackground;
    [SerializeField] private Image[] pips;

    // Shown over the question mark from the third action of a cycle on.
    [SerializeField] private Image nextEmblem;

    [Header("Health and stars")]
    [SerializeField] private Image healthIcon;

    // Type Filled, Horizontal, origin Left.
    [SerializeField] private Image healthFill;
    [SerializeField] private Image[] stars;

    [Header("Tracking")]
    [SerializeField] private GameObject trackRoot;
    [SerializeField] private Image trackRing;
    [SerializeField] private RectTransform trackArrow;

    // Small arrows beside the main one: element 0 for BonusClue1 (speed shrine),
    // element 1 for BonusClue2 (vision shrine).
    [SerializeField] private GameObject[] bonusTrackRoots = new GameObject[Tracker.BonusSlots];
    [SerializeField] private Image[] bonusTrackRings = new Image[Tracker.BonusSlots];
    [SerializeField] private RectTransform[] bonusTrackArrows = new RectTransform[Tracker.BonusSlots];

    [Header("Interact prompt")]
    [SerializeField] private GameObject promptRoot;
    [SerializeField] private Image promptFrame;
    [SerializeField] private Image promptKeyFrame;
    [SerializeField] private TMP_Text promptText;
    // The key frame and its key letter, hidden while the prompt box shows a hint line.
    // When empty, the Prompt Key Frame object is hidden instead.
    [SerializeField] private GameObject promptKeyRoot;

    [Header("Items and slots")]
    [SerializeField] private ItemRow[] itemRows;
    [SerializeField] private ConsumableSlot[] consumables;
    [SerializeField] private SkillSlot[] skillSlots;

    // Color of a consume icon when the player carries none of it.
    [SerializeField] private Color emptySlotColor = new Color(1f, 1f, 1f, 0.35f);

    [Header("Status line")]
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private CanvasGroup statusGroup;
    [SerializeField] private float statusSeconds = 2f;
    [SerializeField] private float statusFade = 0.5f;

    // Skill not ready is only shown when at least this many seconds of cooldown are left,
    // so a fast double click on a short cooldown stays quiet.
    [SerializeField] private float notReadyMinSeconds = 1f;

    [Header("Banner")]
    // A centred message with a large title and a smaller line. It fades in, holds and fades
    // out on unscaled time. Its CanvasGroup should not block raycasts.
    [SerializeField] private CanvasGroup bannerGroup;
    [SerializeField] private TMP_Text bannerTitle;
    [SerializeField] private TMP_Text bannerLine;
    [SerializeField] private float bannerFadeIn = 0.4f;
    [SerializeField] private float bannerHold = 3f;
    [SerializeField] private float bannerFadeOut = 0.8f;
    // Scale of the banner for a normal shrine, which is smaller than for a bonus shrine or the
    // Secret.
    [SerializeField] private float minorBannerScale = 0.7f;
    [SerializeField] private string shrineTitle = "Shrine awakened";
    [SerializeField] private string shrineLine = "The next shrine is glowing.";
    [SerializeField] private string speedTitle = "Shrine of Swiftness";
    [SerializeField] private string speedLine = "You move faster for the rest of this level.";
    [SerializeField] private string visionTitle = "Shrine of Clear Sight";
    [SerializeField] private string visionLine = "You see farther for the rest of this level.";
    [SerializeField] private string secretTitle = "The Secret awakens";
    [SerializeField] private string secretLine = "Find it before the forest changes you again.";
    // Shown at the start of a level blessed by Secrets found earlier in the run. With more than
    // one blessing the count is added, such as "x2".
    [SerializeField] private string blessingTitle = "Blessing of the Secret";
    [SerializeField] private string blessingLine = "You move faster and see farther";

    private PersonalityController personality;
    private Abilities abilities;
    private Skin[] skinByType;
    private Skin skin;
    private string shownPrompt;
    // True while the prompt box shows a hint line instead of a prompt.
    private bool shownHint;
    private float statusLeft;
    // True once the level number was shown at the start of play.
    private bool levelShown;
    // Seconds since the banner was shown, or below zero while it is hidden.
    private float bannerTime = -1f;

    private void Awake()
    {
        if (player == null || gameManager == null)
        {
            Debug.LogError("Hud needs the Player and the GameManager assigned.", this);
            enabled = false;
            return;
        }

        // Player runs before this (execution order 100), so its references are ready.
        personality = player.Personality;
        if (personality == null)
        {
            Debug.LogError("Hud found no PersonalityController on the player.", this);
            enabled = false;
            return;
        }

        abilities = player.Abilities;

        if (tracker == null)
            tracker = player.GetComponent<Tracker>();

        if (sensor == null)
            sensor = player.GetComponent<InteractionSensor>();

        BuildSkinLookup();

        int abilityCount = Enum.GetValues(typeof(AbilityType)).Length;
        if (abilityIcons == null || abilityIcons.Length < abilityCount)
            Debug.LogError("Hud needs one ability icon per AbilityType, in enum order.", this);
    }

    // Sorts the skins by personality and reports any that are missing or duplicated.
    private void BuildSkinLookup()
    {
        int count = Enum.GetValues(typeof(PersonalityType)).Length;
        skinByType = new Skin[count];

        if (skins != null)
        {
            foreach (Skin entry in skins)
            {
                if (entry == null)
                    continue;

                int index = (int)entry.personality;
                if (skinByType[index] != null)
                    Debug.LogError($"Two skins are assigned to personality {entry.personality}.", this);

                skinByType[index] = entry;
            }
        }

        for (int i = 0; i < count; i++)
        {
            if (skinByType[i] == null)
                Debug.LogError($"No skin is assigned to personality {(PersonalityType)i}.", this);
        }
    }

    private void OnEnable()
    {
        personality.Shifted += OnShifted;
        personality.ActionCounted += OnActionCounted;
        player.Health.Changed += OnHealthChanged;
        player.InventoryChanged += OnInventoryChanged;
        player.StatusRequested += ShowStatus;
        gameManager.StarsChanged += OnStarsChanged;
        gameManager.StateChanged += OnGameStateChanged;
        Shrine.Used += OnShrineUsed;
        Shrine.Revealed += OnSecretRevealed;

        if (tracker != null)
            tracker.Failed += OnTrackFailed;

        if (abilities != null)
            abilities.NotReady += OnSkillNotReady;
    }

    private void OnDisable()
    {
        Shrine.Used -= OnShrineUsed;
        Shrine.Revealed -= OnSecretRevealed;

        if (personality != null)
        {
            personality.Shifted -= OnShifted;
            personality.ActionCounted -= OnActionCounted;
        }

        if (player != null && player.Health != null)
            player.Health.Changed -= OnHealthChanged;

        if (player != null)
        {
            player.InventoryChanged -= OnInventoryChanged;
            player.StatusRequested -= ShowStatus;
        }

        if (gameManager != null)
        {
            gameManager.StarsChanged -= OnStarsChanged;
            gameManager.StateChanged -= OnGameStateChanged;
        }

        if (tracker != null)
            tracker.Failed -= OnTrackFailed;

        if (abilities != null)
            abilities.NotReady -= OnSkillNotReady;
    }

    private void Start()
    {
        ApplySkin(personality.Current);
        RefreshHealth();
        RefreshItems();
        RefreshStars();

        if (statusGroup != null)
            statusGroup.alpha = 0f;

        if (bannerGroup != null)
        {
            bannerGroup.alpha = 0f;
        }
    }

    private void Update()
    {
        UpdateCooldowns();
        UpdateTrack();
        UpdatePrompt();
        UpdateStatus();
        UpdateBanner();
    }

    private void OnValidate()
    {
        statusSeconds = Mathf.Max(0f, statusSeconds);
        statusFade = Mathf.Clamp(statusFade, 0f, statusSeconds);
        notReadyMinSeconds = Mathf.Max(0f, notReadyMinSeconds);
        bannerFadeIn = Mathf.Max(0f, bannerFadeIn);
        bannerHold = Mathf.Max(0f, bannerHold);
        bannerFadeOut = Mathf.Max(0f, bannerFadeOut);
        minorBannerScale = Mathf.Clamp(minorBannerScale, 0.1f, 1f);
    }

    // A bonus shrine shows its own banner. A normal shrine shows the smaller one, unless it
    // wakes the Secret, whose banner follows at once.
    private void OnShrineUsed(Shrine shrine)
    {
        switch (shrine.Kind)
        {
            case ShrineKind.BonusSpeed:
                ShowBanner(speedTitle, speedLine, false);
                break;
            case ShrineKind.BonusVision:
                ShowBanner(visionTitle, visionLine, false);
                break;
            case ShrineKind.Normal:
                if (!shrine.WakesSecret)
                {
                    ShowBanner(shrineTitle, shrineLine, true);
                }
                break;
        }
    }

    private void OnSecretRevealed(Shrine shrine)
    {
        ShowBanner(secretTitle, secretLine, false);
    }

    // Writes the banner texts, sets its size and starts it from the beginning.
    private void ShowBanner(string title, string line, bool minor)
    {
        if (bannerGroup == null)
        {
            return;
        }

        if (bannerTitle != null)
        {
            bannerTitle.text = title;
        }

        if (bannerLine != null)
        {
            bannerLine.text = line;
        }

        bannerGroup.transform.localScale = Vector3.one * (minor ? minorBannerScale : 1f);
        bannerTime = 0f;
    }

    // Fades the banner in, holds it and fades it out, on unscaled time like the status line.
    private void UpdateBanner()
    {
        if (bannerGroup == null || bannerTime < 0f)
        {
            return;
        }

        bannerTime += Time.unscaledDeltaTime;
        float fadeOutStart = bannerFadeIn + bannerHold;

        if (bannerTime >= fadeOutStart + bannerFadeOut)
        {
            bannerGroup.alpha = 0f;
            bannerTime = -1f;
        }
        else if (bannerTime < bannerFadeIn)
        {
            bannerGroup.alpha = bannerTime / bannerFadeIn;
        }
        else if (bannerTime < fadeOutStart)
        {
            bannerGroup.alpha = 1f;
        }
        else
        {
            bannerGroup.alpha = 1f - (bannerTime - fadeOutStart) / bannerFadeOut;
        }
    }

    // Shows the level number and the last level of the run on the status line when play
    // first starts, such as "Level 4 of 5" in an expert run ("Tutorial" in the tutorial run),
    // and the blessing banner when
    // Secrets found earlier in the run bless this level.
    private void OnGameStateChanged(GameState state)
    {
        if (state != GameState.Playing || levelShown)
        {
            return;
        }

        levelShown = true;
        ShowStatus(gameManager.IsTutorial
            ? "Tutorial"
            : "Level " + gameManager.Level + " of " + gameManager.RunLastLevel);

        int blessings = gameManager.Blessings;
        if (blessings > 0)
        {
            string line = blessings > 1 ? blessingLine + " x" + blessings : blessingLine;
            ShowBanner(blessingTitle, line, false);
        }
    }

    // Shows a message in the status line for statusSeconds, fading out at the end.
    public void ShowStatus(string message)
    {
        if (statusText == null)
            return;

        statusText.text = message;
        statusLeft = statusSeconds;
    }

    // Events

    // Shifted is raised before ActionCounted, and the cycle is already reset by then.
    private void OnShifted(PersonalityType previous, PersonalityType current)
    {
        ApplySkin(current);

        PersonalityProfile profile = personality.CurrentProfile;
        if (profile != null)
            ShowStatus("You are now " + profile.DisplayName);
    }

    // Covers the reveal of the next personality too, because the reveal is raised first.
    private void OnActionCounted()
    {
        RefreshPips();
    }

    private void OnHealthChanged(float current)
    {
        RefreshHealth();
    }

    private void OnInventoryChanged(ItemType item, int count)
    {
        RefreshItems();
    }

    private void OnStarsChanged(int count)
    {
        RefreshStars();
    }

    private void OnTrackFailed(Tracker.Failure failure)
    {
        ShowStatus(failure == Tracker.Failure.NoTarget ? "No shrine to track" : "No clue points");
    }

    private void OnSkillNotReady(int slot)
    {
        if (abilities != null && abilities.CooldownLeft(slot) >= notReadyMinSeconds)
            ShowStatus("Skill not ready");
    }

    // Refreshing

    private static void SetSprite(Image image, Sprite sprite)
    {
        if (image != null && sprite != null)
            image.sprite = sprite;
    }

    // Swaps every personality-specific sprite to the set of the personality.
    private void ApplySkin(PersonalityType type)
    {
        // The emblem and its frame come from the profile, which the lose panel shares.
        PersonalityProfile profile = personality.ProfileFor(type);
        if (profile != null)
        {
            SetSprite(emblemFrame, profile.EmblemFrame);
            SetSprite(emblemIcon, profile.Emblem);
        }

        skin = skinByType[(int)type];
        if (skin == null)
        {
            return;
        }

        SetSprite(actionBackground, skin.actionBackground);
        SetSprite(healthIcon, skin.healthIcon);
        SetSprite(trackRing, skin.trackRing);
        foreach (Image ring in bonusTrackRings)
        {
            SetSprite(ring, skin.trackRing);
        }
        SetSprite(promptFrame, skin.promptFrame);
        SetSprite(promptKeyFrame, skin.promptKeyFrame);

        foreach (ItemRow row in itemRows)
            SetSprite(row.frame, skin.itemFrame);

        foreach (ConsumableSlot slot in consumables)
            SetSprite(slot.frame, skin.consumableFrame);

        foreach (SkillSlot slot in skillSlots)
            SetSprite(slot.frame, skin.skillFrame);

        if (profile != null && healthFill != null)
        {
            healthFill.color = profile.Color;
        }

        RefreshSkillIcons();
        RefreshPips();
    }

    private void RefreshSkillIcons()
    {
        PersonalityProfile profile = personality.CurrentProfile;
        if (profile == null)
            return;

        for (int i = 0; i < skillSlots.Length; i++)
        {
            AbilityType ability = i == 0 ? profile.Ability1 : profile.Ability2;
            SetSprite(skillSlots[i].icon, AbilityIcon(ability));
        }
    }

    private Sprite AbilityIcon(AbilityType ability)
    {
        int index = (int)ability;
        return abilityIcons != null && index >= 0 && index < abilityIcons.Length
            ? abilityIcons[index]
            : null;
    }

    // One filled pip per counted action in the cycle. The fifth action shifts, so it has no pip.
    private void RefreshPips()
    {
        int filled = personality.ActionsInCycle;
        Sprite filledSprite = skin != null ? skin.actionFilled : null;

        for (int i = 0; i < pips.Length; i++)
        {
            if (pips[i] != null)
                pips[i].sprite = i < filled ? filledSprite : pipEmpty;
        }

        RefreshNext();
    }

    // The next personality shows over the question mark once it is revealed.
    private void RefreshNext()
    {
        if (nextEmblem == null)
            return;

        PersonalityType? upcoming = personality.Upcoming;
        PersonalityProfile next = upcoming.HasValue ? personality.ProfileFor(upcoming.Value) : null;

        bool show = next != null && next.Emblem != null;
        nextEmblem.enabled = show;
        if (show)
        {
            nextEmblem.sprite = next.Emblem;
        }
    }

    private void RefreshHealth()
    {
        if (healthFill == null)
            return;

        Health health = player.Health;
        healthFill.fillAmount = health.Max > 0f ? Mathf.Clamp01(health.Current / health.Max) : 0f;
    }

    private void RefreshItems()
    {
        foreach (ItemRow row in itemRows)
        {
            if (row.count == null)
                continue;

            int total = 0;
            foreach (ItemType item in row.items)
                total += player.Count(item);

            row.count.text = total.ToString();
        }

        foreach (ConsumableSlot slot in consumables)
        {
            if (slot.icon != null)
                slot.icon.color = player.Count(slot.item) > 0 ? Color.white : emptySlotColor;
        }
    }

    private void RefreshStars()
    {
        for (int i = 0; i < stars.Length; i++)
        {
            if (stars[i] != null)
                stars[i].sprite = i < gameManager.Stars ? starFilled : starEmpty;
        }
    }

    // Per frame

    // The dark wedge covers the part of the cooldown that is still left.
    private void UpdateCooldowns()
    {
        for (int i = 0; i < skillSlots.Length; i++)
        {
            Image wedge = skillSlots[i].cooldown;
            if (wedge == null)
                continue;

            float fill = 0f;
            if (abilities != null)
            {
                float duration = abilities.CooldownDuration(i);
                if (duration > 0f)
                    fill = Mathf.Clamp01(abilities.CooldownLeft(i) / duration);
            }

            wedge.fillAmount = fill;
        }
    }

    // Turns the main arrow and the bonus arrows toward their shrines, relative to what the
    // camera sees as up. Each arrow shows only while its tracker is active.
    private void UpdateTrack()
    {
        if (viewCamera == null)
        {
            viewCamera = Camera.main;
        }

        bool show = tracker != null && tracker.Active;
        PointArrow(trackRoot, trackArrow, show, show ? tracker.Direction : Vector3.zero);

        for (int slot = 0; slot < Tracker.BonusSlots; slot++)
        {
            bool bonusShow = tracker != null && tracker.BonusActive(slot);
            GameObject root = slot < bonusTrackRoots.Length ? bonusTrackRoots[slot] : null;
            RectTransform arrow = slot < bonusTrackArrows.Length ? bonusTrackArrows[slot] : null;
            PointArrow(root, arrow, bonusShow, bonusShow ? tracker.BonusDirection(slot) : Vector3.zero);
        }
    }

    // Shows or hides one arrow and turns it toward the direction.
    private void PointArrow(GameObject root, RectTransform arrow, bool show, Vector3 direction)
    {
        show = show && direction.sqrMagnitude > 0.0001f;
        if (root != null && root.activeSelf != show)
        {
            root.SetActive(show);
        }

        if (!show || arrow == null || viewCamera == null)
        {
            return;
        }

        // Flat forward of the camera. A camera looking straight down falls back to its up.
        Vector3 forward = viewCamera.transform.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.0001f)
        {
            forward = viewCamera.transform.up;
            forward.y = 0f;
        }

        float angle = Vector3.SignedAngle(forward, direction, Vector3.up);

        // Positive is to the right, and a clockwise turn on the screen is negative in z.
        arrow.localEulerAngles = new Vector3(0f, 0f, -angle);
    }

    // Shows the prompt of the current target. With no target it shows the sensor's hint line,
    // such as "You already have my clue", with the key hidden. The text is written only when
    // it changes, so no garbage is made each frame.
    private void UpdatePrompt()
    {
        string text = string.Empty;
        bool hint = false;

        if (sensor != null)
        {
            text = sensor.CurrentPrompt;
            if (string.IsNullOrEmpty(text))
            {
                text = sensor.CurrentRefusal;
                hint = !string.IsNullOrEmpty(text);
            }
        }

        if (text == shownPrompt && hint == shownHint)
        {
            return;
        }

        shownPrompt = text;
        shownHint = hint;
        bool has = !string.IsNullOrEmpty(text);

        if (promptRoot != null)
        {
            promptRoot.SetActive(has);
        }

        GameObject keyRoot = promptKeyRoot;
        if (keyRoot == null && promptKeyFrame != null)
        {
            keyRoot = promptKeyFrame.gameObject;
        }

        if (keyRoot != null)
        {
            keyRoot.SetActive(!hint);
        }

        if (promptText != null && has)
        {
            promptText.text = text;
        }
    }

    // Unscaled time, so a message still fades while the game is paused.
    private void UpdateStatus()
    {
        if (statusGroup == null)
            return;

        if (statusLeft > 0f)
            statusLeft = Mathf.Max(0f, statusLeft - Time.unscaledDeltaTime);

        if (statusFade > 0f)
            statusGroup.alpha = Mathf.Clamp01(statusLeft / statusFade);
        else
            statusGroup.alpha = statusLeft > 0f ? 1f : 0f;
    }
}