using System;
using UnityEngine;

// Finds the nearest interactable in range and triggers it when the interact button is pressed.
// When nothing usable is in range, it keeps the hint line of the nearest thing that can say
// why it cannot be used (IRefusal), for the HUD prompt box.
[RequireComponent(typeof(Player))]
[RequireComponent(typeof(PlayerInputReader))]
public class InteractionSensor : MonoBehaviour
{
    [SerializeField] private float range = 2f;
    [SerializeField] private LayerMask layers = ~0;

    private readonly Collider[] hits = new Collider[32];

    private Player player;
    private PlayerInputReader input;

    // The interactable that would be triggered now, or null when none is in range.
    public IInteractable Current { get; private set; }

    public string CurrentPrompt => Current != null ? Current.PromptText : string.Empty;

    /// <summary>
    /// The hint line of the nearest interactable in range that cannot be used now, or an empty
    /// string. Always empty while Current is set, so a hint never hides a usable target.
    /// </summary>
    public string CurrentRefusal { get; private set; } = string.Empty;

    // Raised after the player interacted with something.
    public event Action<IInteractable> Interacted;

    private void Awake()
    {
        player = GetComponent<Player>();
        input = GetComponent<PlayerInputReader>();
    }

    private void OnEnable()
    {
        input.InteractPressed += HandleInteractPressed;
    }

    private void OnDisable()
    {
        input.InteractPressed -= HandleInteractPressed;
    }

    private void Update()
    {
        Current = FindNearest();
    }

    private void HandleInteractPressed()
    {
        Current = FindNearest();
        if (Current == null)
            return;

        IInteractable target = Current;
        target.Interact(player);
        Interacted?.Invoke(target);
    }

    // Returns the closest interactable that currently accepts this player, or null. Also sets
    // CurrentRefusal to the closest hint line when no interactable accepts the player.
    private IInteractable FindNearest()
    {
        Vector3 origin = transform.position;
        int count = Physics.OverlapSphereNonAlloc(
            origin, range, hits, layers, QueryTriggerInteraction.Collide);

        IInteractable best = null;
        float bestDistance = float.MaxValue;
        string refusalText = string.Empty;
        float refusalDistance = float.MaxValue;

        for (int i = 0; i < count; i++)
        {
            IInteractable candidate = hits[i].GetComponentInParent<IInteractable>();
            if (candidate == null)
            {
                continue;
            }

            bool usable = candidate.CanInteract(player);
            float distance = (ClosestPoint(hits[i], origin) - origin).sqrMagnitude;

            if (!usable)
            {
                IRefusal refusal = candidate as IRefusal;
                if (refusal != null && distance < refusalDistance)
                {
                    string text = refusal.RefusalText(player);
                    if (!string.IsNullOrEmpty(text))
                    {
                        refusalDistance = distance;
                        refusalText = text;
                    }
                }

                continue;
            }

            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = candidate;
            }
        }

        CurrentRefusal = best == null ? refusalText : string.Empty;
        return best;
    }

    // Returns the point on the collider closest to the position. A mesh collider that is
    // not convex cannot answer this, so its bounding box is used instead.
    private static Vector3 ClosestPoint(Collider collider, Vector3 position)
    {
        MeshCollider mesh = collider as MeshCollider;
        if (mesh != null && !mesh.convex)
            return collider.bounds.ClosestPoint(position);

        return collider.ClosestPoint(position);
    }
}