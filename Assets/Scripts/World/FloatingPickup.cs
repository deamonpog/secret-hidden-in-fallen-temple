using UnityEngine;

public class FloatingPickup : MonoBehaviour
{
    [Header("Floating")]
    [SerializeField, Min(0f)] private float hoverHeight = 0.3f;
    [SerializeField, Min(0f)] private float amplitude = 0.1f;
    [SerializeField, Min(0f)] private float frequency = 0.8f;

    [Header("Rotation")]
    [SerializeField] private float rotationSpeed = 60f;

    [Header("Variation")]
    [SerializeField] private bool randomizePhase = true;

    private Vector3 initialPosition;
    private Quaternion initialRotation;
    private float phase;
    private float elapsedTime;

    private void Awake()
    {
        initialPosition = transform.localPosition;
        initialRotation = transform.localRotation;

        phase = randomizePhase
            ? Random.Range(0f, 2f * Mathf.PI)
            : 0f;
    }

    private void Update()
    {
        elapsedTime += Time.deltaTime;

        float verticalOffset = hoverHeight +
            amplitude * Mathf.Sin(
                2f * Mathf.PI * frequency * elapsedTime + phase
            );

        transform.localPosition =
            initialPosition + Vector3.up * verticalOffset;

        transform.localRotation =
            Quaternion.AngleAxis(
                elapsedTime * rotationSpeed,
                Vector3.up
            ) * initialRotation;
    }
}