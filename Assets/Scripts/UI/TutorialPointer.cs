using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Shows the player the way to one target for the tutorial: a marker hovering over the target
/// (an optional arrow prefab, plus a rising column of motes) and a trail of motes that runs
/// along the NavMesh path from the player toward it, again and again. TutorialGuide picks the
/// target; this class only draws, so it changes no gameplay.
/// </summary>
public class TutorialPointer : MonoBehaviour
{
    [SerializeField] private Player player;
    // Material for the motes (URP Particles Unlit, transparent), such as M_Particle.
    [SerializeField] private Material particleMaterial;
    [SerializeField] private Color color = new Color(1f, 0.85f, 0.35f, 1f);

    [Header("Marker")]
    // Optional arrow that hovers over the target, pointing down. Without it only the column shows.
    [SerializeField] private GameObject markerPrefab;
    // Gap between the top of the target and the marker.
    [SerializeField] private float markerHeight = 1f;
    [SerializeField] private float bobAmount = 0.25f;
    [SerializeField] private float bobSpeed = 2f;
    // Degrees per second the marker turns about the vertical axis.
    [SerializeField] private float spinSpeed = 90f;

    [Header("Trail")]
    // Speed of the head of the trail along the path, in meters per second.
    [SerializeField] private float trailSpeed = 8f;
    // The trail starts again at the player after this many meters, or at the target.
    [SerializeField] private float trailLength = 30f;
    // Meters between two motes of the trail.
    [SerializeField] private float moteSpacing = 0.5f;
    // Height of the trail above the ground.
    [SerializeField] private float trailHeight = 0.4f;
    // Seconds between two path searches.
    [SerializeField] private float pathSeconds = 0.5f;

    // How far around the player and the target the NavMesh is searched.
    private const float SampleDistance = 3f;

    private Transform target;
    private float targetTop;
    private GameObject marker;
    private ParticleSystem column;
    private ParticleSystem trail;
    private NavMeshPath path;
    private Vector3[] corners = new Vector3[0];
    private float pathLeft;
    private float travelled;
    private float sinceMote;

    private void Awake()
    {
        path = new NavMeshPath();

        if (particleMaterial != null)
        {
            column = EffectParticles.Create("FX Tutorial Column", transform, Vector3.zero, particleMaterial, color,
                                            0.18f, 1.6f, 0.2f, true);
            EffectParticles.SetSphere(column, 0.35f);
            EffectParticles.SetRate(column, 12f, 0f);
            ParticleSystem.MainModule columnMain = column.main;
            columnMain.gravityModifier = -0.25f;

            trail = EffectParticles.Create("FX Tutorial Trail", transform, Vector3.zero, particleMaterial, color,
                                           0.16f, 1.2f, 0.1f, true);
            EffectParticles.SetSphere(trail, 0.05f);
        }
        else
        {
            Debug.LogWarning("TutorialPointer has no Particle Material, so only the marker prefab shows.", this);
        }

        if (markerPrefab != null)
        {
            marker = Instantiate(markerPrefab, transform);
            marker.SetActive(false);
        }
    }

    private void OnValidate()
    {
        trailSpeed = Mathf.Max(0.1f, trailSpeed);
        trailLength = Mathf.Max(1f, trailLength);
        moteSpacing = Mathf.Max(0.05f, moteSpacing);
        pathSeconds = Mathf.Max(0.1f, pathSeconds);
    }

    /// <summary>Points at the target from now on. The same target keeps its trail going.</summary>
    public void Show(Transform newTarget)
    {
        if (newTarget == null)
        {
            Hide();
            return;
        }

        if (newTarget == target)
        {
            return;
        }

        target = newTarget;
        targetTop = TopOffset(newTarget);
        pathLeft = 0f;
        travelled = 0f;
        sinceMote = 0f;
    }

    /// <summary>Stops pointing. Motes already shown fade out.</summary>
    public void Hide()
    {
        target = null;
        corners = new Vector3[0];
        EffectParticles.Keep(column, false);
        if (marker != null)
        {
            marker.SetActive(false);
        }
    }

    private void Update()
    {
        if (target == null || player == null)
        {
            return;
        }

        float dt = Time.deltaTime;
        Vector3 top = target.position + Vector3.up * targetTop;

        if (column != null)
        {
            column.transform.position = top;
            EffectParticles.Keep(column, true);
        }

        if (marker != null)
        {
            marker.SetActive(true);
            float bob = Mathf.Sin(Time.time * bobSpeed) * bobAmount;
            marker.transform.position = top + Vector3.up * (markerHeight + bob);
            marker.transform.Rotate(0f, spinSpeed * dt, 0f, Space.World);
        }

        pathLeft -= dt;
        if (pathLeft <= 0f)
        {
            pathLeft = pathSeconds;
            FindPath();
        }

        MoveTrail(dt);
    }

    // The NavMesh path from the player to the target, or a straight line when there is none.
    private void FindPath()
    {
        Vector3 from = player.transform.position;
        Vector3 to = target.position;
        if (NavMesh.SamplePosition(from, out NavMeshHit start, SampleDistance, NavMesh.AllAreas)
            && NavMesh.SamplePosition(to, out NavMeshHit end, SampleDistance, NavMesh.AllAreas)
            && NavMesh.CalculatePath(start.position, end.position, NavMesh.AllAreas, path)
            && path.corners.Length >= 2)
        {
            corners = path.corners;
            return;
        }

        corners = new[] { from, to };
    }

    // Moves the head of the trail along the path and drops a mote every moteSpacing meters.
    // At the end, or after trailLength meters, it starts again at the player without motes in
    // between, so the trail reads as a line flowing toward the target.
    private void MoveTrail(float dt)
    {
        if (trail == null || corners.Length < 2)
        {
            return;
        }

        float total = PathLength();
        float end = Mathf.Min(total, trailLength);
        float step = trailSpeed * dt;
        travelled += step;
        sinceMote += step;

        if (travelled > end)
        {
            travelled = 0f;
            sinceMote = 0f;
        }

        trail.transform.position = PointAt(travelled) + Vector3.up * trailHeight;
        while (sinceMote >= moteSpacing)
        {
            sinceMote -= moteSpacing;
            EffectParticles.Burst(trail, 1);
        }
    }

    private float PathLength()
    {
        float length = 0f;
        for (int i = 1; i < corners.Length; i++)
        {
            length += Vector3.Distance(corners[i - 1], corners[i]);
        }

        return length;
    }

    // The point at a distance along the path, or its end when the distance is longer.
    private Vector3 PointAt(float distance)
    {
        for (int i = 1; i < corners.Length; i++)
        {
            float segment = Vector3.Distance(corners[i - 1], corners[i]);
            if (distance <= segment && segment > 0.0001f)
            {
                return Vector3.Lerp(corners[i - 1], corners[i], distance / segment);
            }

            distance -= segment;
        }

        return corners[corners.Length - 1];
    }

    // Height of the top of the target's renderers above its position, so the marker sits above
    // it. Particle renderers are skipped. Without renderers it is 1.5 meters.
    private static float TopOffset(Transform target)
    {
        Renderer[] renderers = target.GetComponentsInChildren<Renderer>();
        float top = float.MinValue;
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] is MeshRenderer || renderers[i] is SkinnedMeshRenderer)
            {
                top = Mathf.Max(top, renderers[i].bounds.max.y);
            }
        }

        return top > float.MinValue ? top - target.position.y : 1.5f;
    }
}
