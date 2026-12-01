using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A bush the player can hide in. Every personality can use it, unless a living lion is
/// close enough to see. The player hops into the middle of the bush and may then crawl
/// slowly; crawling too far from the middle ends the hiding (see Player).
/// </summary>
public class Bush : MonoBehaviour, IInteractable
{
    [SerializeField] private string prompt = "Hide in the bush";
    // A living lion within this distance of the player sees the player, so hiding is refused.
    [SerializeField] private float lionSafeDistance = 3f;
    [SerializeField] private string lionWatchingMessage = "The lion's eyes are on you. The leaves won't hide you now.";

    public string PromptText => prompt;

    private void Awake()
    {
        if (GetComponentInChildren<Collider>() == null)
            Debug.LogWarning("Bush has no collider on it or its children, " +
                             "so it cannot be interacted with.", this);
    }

    private void OnValidate()
    {
        lionSafeDistance = Mathf.Max(0f, lionSafeDistance);
    }

    public bool CanInteract(Player player)
    {
        return !player.Hidden && !player.Climbing && !player.Movement.Hopping;
    }

    // Refuses with a status message while a lion watches. Otherwise hops into the middle of
    // the bush, starts hiding with crawling and counts the action.
    public void Interact(Player player)
    {
        if (LionWatching(player.transform.position))
        {
            player.ShowStatus(lionWatchingMessage);
            return;
        }

        Vector3 middle = transform.position + Vector3.up * 0.05f;
        player.Movement.HopTo(middle);
        player.HideCrawling(transform, middle);
        player.RegisterCountedAction();
    }

    // True when a living lion stands within lionSafeDistance of the position on the ground plane.
    private bool LionWatching(Vector3 position)
    {
        IReadOnlyList<Lion> lions = Lion.Active;
        for (int i = 0; i < lions.Count; i++)
        {
            Lion lion = lions[i];
            if (lion == null || lion.Health == null || lion.Health.IsDead)
            {
                continue;
            }

            Vector3 offset = lion.transform.position - position;
            offset.y = 0f;
            if (offset.sqrMagnitude < lionSafeDistance * lionSafeDistance)
            {
                return true;
            }
        }

        return false;
    }
}