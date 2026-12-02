using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// An object that gives the player an item once: loose fruit, a flower plant, or the fruit
/// on a tree. Which personalities may use it, and what happens to it afterwards, are set in
/// the inspector. A collider must exist on this object or on a child so the interaction
/// sensor can find it. With HideVisual and a regrow time, such as a fruit tree, the visual
/// comes back after that time and it can be used again.
/// </summary>
public class ItemSource : MonoBehaviour, IInteractable
{
    [SerializeField] private ItemType item = ItemType.Fruit;
    [SerializeField] private int amount = 1;

    // The personalities that may use this. An empty list means nobody can.
    [SerializeField]
    private PersonalityType[] allowedPersonalities =
        { PersonalityType.A, PersonalityType.B, PersonalityType.C };

    [SerializeField] private UseMode onUse = UseMode.Destroy;

    // Hidden after use when onUse is HideVisual, such as the fruit on the branches.
    [SerializeField] private GameObject visual;

    [SerializeField] private string prompt = "Pick up";

    // Seconds after use until the hidden visual grows back and it can be used again. Only
    // with HideVisual. 0 means never.
    [SerializeField] private float regrowSeconds;

    private static readonly List<ItemSource> all = new List<ItemSource>();

    private bool used;
    private float regrowLeft;

    // Every item source in the level, usable or not. The tutorial guide picks targets from it.
    // Kept from Awake to OnDestroy, because the component is switched off while idle.
    public static IReadOnlyList<ItemSource> All => all;

    public string PromptText => prompt;

    // The item this gives. The tutorial guide reads it to tell flowers from fruit.
    public ItemType Item => item;

    // Empties the list when play starts, also when the editor skips the domain reload.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetList()
    {
        all.Clear();
    }

    private void Awake()
    {
        all.Add(this);

        if (GetComponentInChildren<Collider>() == null)
            Debug.LogWarning("ItemSource has no collider on it or its children, " +
                             "so it cannot be interacted with.", this);

        // Update only runs while something regrows, so hundreds of items cost nothing per frame.
        enabled = false;
    }

    private void OnDestroy()
    {
        all.Remove(this);
    }

    // Counts the regrow time down on game time, then shows the visual and allows use again.
    private void Update()
    {
        regrowLeft -= Time.deltaTime;
        if (regrowLeft > 0f)
        {
            return;
        }

        used = false;
        if (visual != null)
        {
            visual.SetActive(true);
        }

        enabled = false;
    }

    private void OnValidate()
    {
        amount = Mathf.Max(1, amount);
        regrowSeconds = Mathf.Max(0f, regrowSeconds);
    }

    public bool CanInteract(Player player)
    {
        return !used && Array.IndexOf(allowedPersonalities, player.Personality.Current) >= 0;
    }

    public void Interact(Player player)
    {
        used = true;
        player.Add(item, amount);
        player.RegisterCountedAction();

        switch (onUse)
        {
            case UseMode.Destroy:
                Destroy(gameObject);
                break;
            case UseMode.HideVisual:
                if (visual != null)
                    visual.SetActive(false);

                if (regrowSeconds > 0f)
                {
                    regrowLeft = regrowSeconds;
                    enabled = true;
                }
                break;
        }
    }
}