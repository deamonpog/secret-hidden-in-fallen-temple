using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Test cheats on the function keys, for the editor and development builds only.
/// F1 shows or hides the key list. In a release build the component switches itself off,
/// so players never get the cheats. Cheats work only while a run is being played.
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
        "F12  New run";

    [SerializeField] private GameManager gameManager;

    private Player player;
    private Health health;
    private Abilities abilities;
    private bool showHelp;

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

    private void OnGUI()
    {
        if (!showHelp)
        {
            return;
        }

        // A plain box in the top left corner, drawn with the built-in GUI.
        GUILayout.BeginArea(new Rect(10f, 10f, 260f, 280f), GUI.skin.box);
        GUILayout.Label(HelpText);
        GUILayout.EndArea();
    }
}