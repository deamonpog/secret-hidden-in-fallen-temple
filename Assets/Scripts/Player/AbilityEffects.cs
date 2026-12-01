using UnityEngine;

/// <summary>
/// Shows what the abilities do: a slash arc on every swing, rising sparkles on Heal, a see-through
/// ghost with a shimmer while Invisible, a trail during Dash, pulse rings while Sensing, a glow ring
/// while vision is improved, sparks and a blade glow on Sharpen, and a burst in the new personality's
/// colour on every shift. It builds its particle systems in code and only reads events and state,
/// so it never changes gameplay.
/// </summary>
[DefaultExecutionOrder(100)]
[RequireComponent(typeof(Player))]
[RequireComponent(typeof(Abilities))]
public class AbilityEffects : MonoBehaviour
{
    // The rotating child that holds the three models. The slash follows its facing.
    [SerializeField] private Transform body;
    // Material for every particle (URP Particles Unlit, transparent).
    [SerializeField] private Material particleMaterial;
    // See-through material the models wear while Invisible. Empty keeps the models as they are.
    [SerializeField] private Material ghostMaterial;
    // Green see-through material the models wear while crawling in a bush. It wins over the
    // Invisible ghost.
    [SerializeField] private Material bushGhostMaterial;
    // An empty child on the Reaver's blade, where the sharpen sparks and glow appear. Optional.
    [SerializeField] private Transform bladePoint;

    [Header("Colours")]
    [SerializeField] private Color slashColor = new Color(1f, 1f, 1f, 0.9f);
    [SerializeField] private Color healColor = new Color(0.45f, 1f, 0.5f, 1f);
    [SerializeField] private Color shimmerColor = new Color(0.6f, 0.8f, 1f, 0.6f);
    [SerializeField] private Color dashColor = new Color(0.45f, 0.65f, 1f, 0.7f);
    [SerializeField] private Color senseColor = new Color(0.3f, 1f, 0.9f, 0.9f);
    [SerializeField] private Color visionColor = new Color(1f, 0.95f, 0.6f, 0.9f);
    [SerializeField] private Color sharpenColor = new Color(1f, 0.6f, 0.2f, 1f);
    [SerializeField] private Color leafColor = new Color(0.45f, 0.85f, 0.35f, 0.7f);

    private Player player;
    private Abilities abilities;

    private ParticleSystem slash;
    private ParticleSystem heal;
    private ParticleSystem shimmer;
    private ParticleSystem leafShimmer;
    private ParticleSystem dashTrail;
    private ParticleSystem senseRing;
    private ParticleSystem visionRing;
    private ParticleSystem shiftBurst;
    private ParticleSystem sharpenSparks;
    private ParticleSystem sharpenGlow;

    // Every mesh and skinned renderer of the models, their own materials and both ghost versions.
    private Renderer[] modelRenderers;
    private Material[][] originalMaterials;
    private Material[][] ghostMaterials;
    private Material[][] bushGhostMaterials;
    // The ghost material the models wear now, null when they wear their own.
    private Material shownGhost;

    private bool wasSharpened;
    private float dashLeft;
    private float visionLeft;

    private void Awake()
    {
        player = GetComponent<Player>();
        abilities = GetComponent<Abilities>();

        if (body == null)
        {
            body = transform;
        }

        if (particleMaterial == null)
        {
            Debug.LogError("AbilityEffects has no Particle Material, so it is switched off.", this);
            enabled = false;
            return;
        }

        CollectModelRenderers();
        BuildSystems();
    }

    // Runs after the gameplay components (execution order 100), so their events exist.
    private void OnEnable()
    {
        abilities.AbilityStarted += OnAbilityStarted;
        player.Personality.Shifted += OnShifted;
    }

    private void OnDisable()
    {
        abilities.AbilityStarted -= OnAbilityStarted;
        player.Personality.Shifted -= OnShifted;
        SetGhost(null);
    }

    private void Update()
    {
        bool alive = !player.Health.IsDead;
        dashLeft = Mathf.Max(0f, dashLeft - Time.deltaTime);
        visionLeft = Mathf.Max(0f, visionLeft - Time.deltaTime);

        bool inBush = alive && player.Crawling;
        bool invisible = alive && abilities.IsInvisible;
        if (inBush && bushGhostMaterial != null)
        {
            SetGhost(bushGhostMaterial);
        }
        else if (invisible && ghostMaterial != null)
        {
            SetGhost(ghostMaterial);
        }
        else
        {
            SetGhost(null);
        }

        EffectParticles.Keep(leafShimmer, inBush);
        EffectParticles.Keep(shimmer, invisible && !inBush); 

        EffectParticles.Keep(dashTrail, alive && dashLeft > 0f);
        EffectParticles.Keep(senseRing, alive && abilities.IsSensing);
        EffectParticles.Keep(visionRing, alive && visionLeft > 0f);

        bool sharpened = abilities.IsSharpened;
        if (sharpened && !wasSharpened)
        {
            EffectParticles.Burst(sharpenSparks, 30);
        }

        wasSharpened = sharpened;
        EffectParticles.Keep(sharpenGlow, alive && sharpened);
    }

    // Finds the mesh and skinned renderers under Body (the models and their weapons) and
    // prepares both ghost material arrays for each.
    private void CollectModelRenderers()
    {
        Renderer[] all = body.GetComponentsInChildren<Renderer>(true);
        int count = 0;
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] is MeshRenderer || all[i] is SkinnedMeshRenderer)
            {
                all[count++] = all[i];
            }
        }

        modelRenderers = new Renderer[count];
        originalMaterials = new Material[count][];
        ghostMaterials = new Material[count][];
        bushGhostMaterials = new Material[count][];
        for (int i = 0; i < count; i++)
        {
            modelRenderers[i] = all[i];
            originalMaterials[i] = all[i].sharedMaterials;
            ghostMaterials[i] = Filled(originalMaterials[i].Length, ghostMaterial);
            bushGhostMaterials[i] = Filled(originalMaterials[i].Length, bushGhostMaterial);
        }
    }

    private static Material[] Filled(int length, Material material)
    {
        Material[] result = new Material[length];
        for (int k = 0; k < length; k++)
        {
            result[k] = material;
        }

        return result;
    }

    private void BuildSystems()
    {
        Abilities a = abilities;

        slash = EffectParticles.Create("FX Slash", body, Vector3.up, particleMaterial, slashColor,
                                       0.3f, 0.25f, 0f, true);
        EffectParticles.SetFlatCircle(slash, a.AttackRange * 0.8f, a.AttackArc, 0.3f);

        heal = EffectParticles.Create("FX Heal", body, Vector3.up, particleMaterial, healColor,
                                      0.15f, 1.2f, 0.5f, false);
        EffectParticles.SetSphere(heal, 0.5f);
        ParticleSystem.MainModule healMain = heal.main;
        healMain.gravityModifier = -0.4f;

        shimmer = EffectParticles.Create("FX Shimmer", body, Vector3.up, particleMaterial, shimmerColor,
                                         0.12f, 0.8f, 0.2f, false);
        EffectParticles.SetSphere(shimmer, 0.5f);
        EffectParticles.SetRate(shimmer, 15f, 0f);

        leafShimmer = EffectParticles.Create("FX Leaves", body, Vector3.up * 0.6f, particleMaterial, leafColor,
                                             0.15f, 1f, 0.3f, false);
        EffectParticles.SetSphere(leafShimmer, 0.6f);
        EffectParticles.SetRate(leafShimmer, 12f, 0f);

        dashTrail = EffectParticles.Create("FX Dash", body, Vector3.up * 0.8f, particleMaterial, dashColor,
                                           0.35f, 0.4f, 0f, true);
        EffectParticles.SetSphere(dashTrail, 0.3f);
        EffectParticles.SetRate(dashTrail, 0f, 8f);

        senseRing = EffectParticles.Create("FX Sense", transform, Vector3.up * 0.2f, particleMaterial, senseColor,
                                           0.25f, 1f, 10f, true);
        EffectParticles.SetFlatCircle(senseRing, 0.2f, 360f, 0f);
        EffectParticles.SetRepeatingBurst(senseRing, 72, 1f);

        visionRing = EffectParticles.Create("FX Vision", transform, Vector3.up * 0.1f, particleMaterial,
                                            visionColor, 0.2f, 0.6f, 0f, false);
        EffectParticles.SetFlatCircle(visionRing, 1.2f, 360f, 0f);
        EffectParticles.SetRate(visionRing, 40f, 0f);

        shiftBurst = EffectParticles.Create("FX Shift", body, Vector3.up, particleMaterial, Color.white,
                                            0.25f, 0.7f, 3f, false);
        EffectParticles.SetSphere(shiftBurst, 0.6f);
        ParticleSystem.VelocityOverLifetimeModule swirl = shiftBurst.velocityOverLifetime;
        swirl.enabled = true;
        swirl.x = new ParticleSystem.MinMaxCurve(0f);
        swirl.y = new ParticleSystem.MinMaxCurve(0f);
        swirl.z = new ParticleSystem.MinMaxCurve(0f);
        swirl.orbitalY = new ParticleSystem.MinMaxCurve(5f);

        if (bladePoint != null)
        {
            sharpenSparks = EffectParticles.Create("FX Sharpen Sparks", bladePoint, Vector3.zero, particleMaterial,
                                                   sharpenColor, 0.08f, 0.4f, 3f, true);
            EffectParticles.SetSphere(sharpenSparks, 0.1f);
            ParticleSystem.MainModule sparksMain = sharpenSparks.main;
            sparksMain.gravityModifier = 1f;

            sharpenGlow = EffectParticles.Create("FX Sharpen Glow", bladePoint, Vector3.zero, particleMaterial,
                                                 sharpenColor, 0.12f, 0.5f, 0.1f, false);
            EffectParticles.SetSphere(sharpenGlow, 0.15f);
            EffectParticles.SetRate(sharpenGlow, 20f, 0f);
        }
    }

    // Puts a ghost material (ghostMaterial or bushGhostMaterial) on every model renderer, or
    // gives them their own materials back when ghost is null.
    private void SetGhost(Material ghost)
    {
        if (ghost == shownGhost || modelRenderers == null)
        {
            return;
        }

        shownGhost = ghost;
        for (int i = 0; i < modelRenderers.Length; i++)
        {
            if (modelRenderers[i] == null)
            {
                continue;
            }

            if (ghost == null)
            {
                modelRenderers[i].sharedMaterials = originalMaterials[i];
            }
            else if (ghost == bushGhostMaterial)
            {
                modelRenderers[i].sharedMaterials = bushGhostMaterials[i];
            }
            else
            {
                modelRenderers[i].sharedMaterials = ghostMaterials[i];
            }
        }
    }

    private void OnAbilityStarted(AbilityType ability)
    {
        switch (ability)
        {
            case AbilityType.Attack:
                EffectParticles.Burst(slash, 50);
                break;
            case AbilityType.Heal:
                EffectParticles.Burst(heal, 30);
                break;
            case AbilityType.Dash:
                dashLeft = abilities.EffectDuration(AbilityType.Dash);
                break;
            case AbilityType.ImproveVision:
                visionLeft = abilities.EffectDuration(AbilityType.ImproveVision);
                break;
        }
    }

    // A burst in the new personality's colour, timed to hide the model swap.
    private void OnShifted(PersonalityType previous, PersonalityType current)
    {
        ParticleSystem.MainModule main = shiftBurst.main;
        main.startColor = player.Personality.ProfileFor(current).Color;
        EffectParticles.Burst(shiftBurst, 60);
    }
}