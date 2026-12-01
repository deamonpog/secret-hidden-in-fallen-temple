using UnityEngine;

// Moves the player along the ground relative to the direction the camera is facing.
// Reads movement from PlayerInputReader and the speed from Player, and moves with a
// CharacterController. The body object turns toward the direction of travel.
// Movement input is ignored while the player is dead, climbing or hopping into a bush.
[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(PlayerInputReader))]
public class PlayerMovement : MonoBehaviour
{
    [SerializeField] private Transform cameraTransform;

    // The object that turns toward the movement direction. It must not be the object the
    // camera hangs from. Leave it empty for no turning.
    [SerializeField] private Transform body;

    // Degrees per second.
    [SerializeField] private float turnSpeed = 720f;

    [Header("Hop")]
    // Seconds a hop into a bush takes.
    [SerializeField] private float hopSeconds = 0.4f;
    // Highest point of the hop above the straight line.
    [SerializeField] private float hopHeight = 0.8f;

    private CharacterController controller;
    private PlayerInputReader input;
    private Player player;

    private Vector3 hopFrom;
    private Vector3 hopTo;
    private float hopTime;

    // True while the player is hopping into a bush.
    public bool Hopping { get; private set; }

    // Ground speed in units per second, measured from the last move.
    public float HorizontalSpeed
    {
        get
        {
            if (Hopping)
            {
                return 0f;
            }

            Vector3 velocity = controller.velocity;
            velocity.y = 0f;
            return velocity.magnitude;
        }
    }

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
        input = GetComponent<PlayerInputReader>();
        player = GetComponent<Player>();

        if (cameraTransform == null)
            cameraTransform = Camera.main.transform;
    }

    private void OnValidate()
    {
        turnSpeed = Mathf.Max(0f, turnSpeed);
        hopSeconds = Mathf.Max(0.05f, hopSeconds);
        hopHeight = Mathf.Max(0f, hopHeight);
    }

    private void OnDisable()
    {
        if (Hopping)
        {
            Hopping = false;
            controller.enabled = true;
        }
    }

    private void Update()
    {
        if (Hopping)
        {
            UpdateHop();
            return;
        }

        Vector2 move = player.Health.IsDead || player.Climbing ? Vector2.zero : input.Move;

        // Flatten the camera axes so looking down at the ground does not slow movement.
        Vector3 forward = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up).normalized;
        Vector3 right = Vector3.ProjectOnPlane(cameraTransform.right, Vector3.up).normalized;

        Vector3 direction = Vector3.ClampMagnitude(forward * move.y + right * move.x, 1f);

        // SimpleMove applies gravity and delta time itself, so it takes a speed in units per second.
        controller.SimpleMove(direction * player.Speed.Value);

        if (body != null && direction.sqrMagnitude > 0.0001f)
        {
            Quaternion target = Quaternion.LookRotation(direction, Vector3.up);
            body.rotation = Quaternion.RotateTowards(body.rotation, target, turnSpeed * Time.deltaTime);
        }
    }

    // Moves the player to a position at once. The controller is switched off for the move,
    // because it would otherwise overwrite a changed position.
    public void TeleportTo(Vector3 position)
    {
        controller.enabled = false;
        transform.position = position;
        controller.enabled = true;
    }

    // Jumps the player to a position in a short arc over hopSeconds, facing it. The controller
    // stays off during the hop and movement input is ignored.
    public void HopTo(Vector3 position)
    {
        hopFrom = transform.position;
        hopTo = position;
        hopTime = 0f;
        Hopping = true;
        controller.enabled = false;

        Vector3 flat = Vector3.ProjectOnPlane(hopTo - hopFrom, Vector3.up);
        if (body != null && flat.sqrMagnitude > 0.0001f)
        {
            body.rotation = Quaternion.LookRotation(flat, Vector3.up);
        }
    }

    // Moves along a parabola from hopFrom to hopTo and gives control back at the end.
    private void UpdateHop()
    {
        hopTime += Time.deltaTime;
        float t = Mathf.Clamp01(hopTime / hopSeconds);
        Vector3 position = Vector3.Lerp(hopFrom, hopTo, t);
        position.y += hopHeight * 4f * t * (1f - t);
        transform.position = position;

        if (t >= 1f)
        {
            Hopping = false;
            controller.enabled = true;
        }
    }
}