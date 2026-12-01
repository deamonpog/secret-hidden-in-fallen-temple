using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Test cheats on the function keys, for the editor and development builds only.
/// F1 shows or hides the key list. The key left of 1 (backquote) turns the fog and the vision
/// limit off and on again, works in every state and stays on across new runs until pressed
/// again. In a release build the component switches itself off, so players never get the
/// cheats. The other cheats work only while a run is being played.
/// </summary>
[RequireComponent(typeof(Player))]
[RequireComponent(typeof(Health))]
[RequireComponent(typeof(Abilities))]
public class Cheats : MonoBehaviour
{
    private const float HealthStep = 30f;
    private const int FlowerStep = 3;

    private const string HelpText =
        "CHEATS (development build)\n" +
        "F1   Show or hide this list\n" +
        "F2   Counted action\n" +
        "F3   Heal 30\n" +
        "F4   Damage 30\n" +
        "F5   Add clue point\n" +
        "F6   Add fruit\n" +
        "F7   Add 3 flowers\n" +
        "F8   Add cooked squirrel\n" +
        "F9   Sharpen blade\n" +
        "F10  Add star\n" +
        "F11  Complete run\n" +
        "F12  New run\n" +
        "`    See everything (fog and vision off)";

    // Kept across scene reloads, so a new run keeps the see-everything view.
    private static bool seeAll;

    [SerializeField] private GameManager gameManager;
    // The VisionController in the scene. Its object is switched off to see everything.
    [SerializeField] private VisionController vision;

    private Player player;
    private Health health;
    private Abilities abilities;
    private bool showHelp;
    private GUIStyle style;

    private void Awake()
    {
        // Debug.isDebugBuild is true in the editor and in development builds only.
        if (!Debug.isDebugBuild)
        {
            enabled = false;
            return;
        }

        player = GetComponent<Player>();
        health = GetComponent<Health>();
        abilities = GetComponent<Abilities>();
    }

    private void Start()
    {
        if (seeAll)
        {
            SetSeeAll(true);
        }
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
        {
            return;
        }

        if (keyboard.f1Key.wasPressedThisFrame)
        {
            showHelp = !showHelp;
        }

        if (keyboard.backquoteKey.wasPressedThisFrame)
        {
            SetSeeAll(!seeAll);
        }

        // The cheats change the run, so they only work while it is being played.
        if (gameManager == null || gameManager.State != GameState.Playing)
        {
            return;
        }

        if (keyboard.f2Key.wasPressedThisFrame)
        {
            player.RegisterCountedAction();
        }

        if (keyboard.f3Key.wasPressedThisFrame)
        {
            health.Heal(HealthStep);
        }

        if (keyboard.f4Key.wasPressedThisFrame)
        {
            health.Damage(HealthStep);
        }

        if (keyboard.f5Key.wasPressedThisFrame)
        {
            player.Add(ItemType.CluePoint);
        }

        if (keyboard.f6Key.wasPressedThisFrame)
        {
            player.Add(ItemType.Fruit);
        }

        if (keyboard.f7Key.wasPressedThisFrame)
        {
            player.Add(ItemType.Flower, FlowerStep);
        }

        if (keyboard.f8Key.wasPressedThisFrame)
        {
            player.Add(ItemType.CookedSquirrel);
        }

        if (keyboard.f9Key.wasPressedThisFrame)
        {
            abilities.Sharpen();
        }

        if (keyboard.f10Key.wasPressedThisFrame)
        {
            gameManager.AddStar();
        }

        if (keyboard.f11Key.wasPressedThisFrame)
        {
            gameManager.Complete();
        }

        if (keyboard.f12Key.wasPressedThisFrame)
        {
            gameManager.NewRun();
        }
    }

    // Turns the fog off and switches the vision object off, so every creature shows at any
    // distance, or brings both back. VisionController shows all targets when it is switched off.
    private void SetSeeAll(bool on)
    {
        seeAll = on;
        RenderSettings.fog = !on;
        if (vision != null)
        {
            vision.gameObject.SetActive(!on);
        }
    }

    private void OnGUI()
    {
        if (!showHelp)
        {
            return;
        }
        // Initialize only once, when needed.
        if (style == null)
        {
            style = new GUIStyle(GUI.skin.label)
            {
                fontSize = 42,
                fontStyle = FontStyle.Bold,
                wordWrap = true,
                alignment = TextAnchor.UpperLeft,
                richText = true,
                normal = { textColor = Color.white }
            };
        }

        // A plain box in the top left corner, drawn with the built-in GUI.
        GUILayout.BeginArea(new Rect(10f, 10f, 900f, 700f), GUI.skin.box);
        GUILayout.Label(HelpText, style);
        GUILayout.EndArea();
    }
}