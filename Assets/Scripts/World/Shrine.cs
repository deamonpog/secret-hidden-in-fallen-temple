using System;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// A shrine the player interacts with. A normal shrine takes flowers and, once satisfied,
/// activates the shrine it points to. The secret shrine gives a star and ends the run. A
/// bonus shrine is free: it gives a permanent speed or vision buff and a star. The shrine
/// shows its state by a glow on its material's emission (none when inactive, warm yellow
/// when active, green when satisfied) and by particles in the same colors: motes while active
/// (a rising beam on the Secret, a swirl on bonus shrines), a calm aura on a satisfied normal
/// shrine, and a burst on every change. The Secret stays hidden, model and collider, until a
/// final tier shrine activates it; then it bursts, fades in and raises Revealed. A normal or
/// bonus shrine the player satisfies raises Used, so the HUD and sound can react. Near a
/// normal shrine the player cannot use yet, it gives a hint line for the prompt box.
/// </summary>
public class Shrine : MonoBehaviour, IInteractable, IRefusal
{
    [SerializeField] private GameManager gameManager;
    [SerializeField] private ShrineKind kind = ShrineKind.Normal;

    // Hops to the Secret: 3 for a chain start, 2 for the middle, 1 for the top, 0 for the Secret.
    [SerializeField] private int tier = 3;
    [SerializeField] private int flowersRequired = 3;

    // The shrine this one activates when satisfied. A chain top points at the Secret.
    [SerializeField] private Shrine next;

    // True for the first shrine of each chain and for bonus shrines.
    [SerializeField] private bool startsActive;

    [Header("Hints")]
    // Shown near an active normal shrine while the player has too few flowers. {0} is the
    // number required, {1} the number carried.
    [SerializeField] private string needFlowersHint = "Offer {0} flowers (you have {1})";
    // Shown near a normal shrine that is not active yet.
    [SerializeField] private string asleepHint = "This shrine is still asleep";

    [Header("Bonus")]
    // The permanent multiplier a bonus shrine puts on the player's speed or vision.
    [SerializeField] private float bonusMultiplier = 1.2f;

    [Header("Look")]
    // The renderer that glows. Its material must be URP Lit with Emission ticked.
    [SerializeField] private Renderer shrineRenderer;

    // Glow color for each state. The picker is HDR, so a color can be brighter than white.
    [SerializeField, ColorUsage(false, true)] private Color inactiveEmission = Color.black;
    [SerializeField, ColorUsage(false, true)] private Color activeEmission = new Color(1f, 0.8f, 0.2f);
    [SerializeField, ColorUsage(false, true)] private Color satisfiedEmission = new Color(0.3f, 1f, 0.4f);

    // Multiplies every state color, so the overall glow strength is tuned in one place.
    [SerializeField] private float emissionIntensity = 2f;

    [Header("Effects")]
    // Material for the particles (URP Particles Unlit). Empty means no particles.
    [SerializeField] private Material particleMaterial;
    // Seconds the Secret takes to fade in. Every mesh of its model fades on transparent copies
    // of its own materials, made when it appears.
    [SerializeField] private float fadeSeconds = 1f;

    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    private MaterialPropertyBlock block;

    private ParticleSystem activeMotes;
    private ParticleSystem satisfiedAura;
    private ParticleSystem stateBurst;
    private bool shownActive;
    private bool shownSatisfied;

    private Renderer[] modelRenderers;
    private Collider[] colliders;
    private float fadeLeft;

    // While the Secret fades in: each model renderer's own materials, the transparent copies
    // it wears instead, and the base color of each copy.
    private Material[][] ownMaterials;
    private Material[][] fadeCopies;
    private Color[][] fadeColors;

    // Raised when the Secret appears, so sound can play without the shrine knowing about it.
    public static event Action<Shrine> Revealed;

    // Raised when the player satisfies a normal shrine or uses a bonus shrine. A normal shrine
    // raises it before it activates the next one, so a woken Secret follows it.
    public static event Action<Shrine> Used;

    public ShrineKind Kind => kind;
    public int Tier => tier;
    public int FlowersRequired => flowersRequired;
    public bool Active { get; private set; }
    public bool Satisfied { get; private set; }

    // True for the speed and vision bonus shrines.
    public bool IsBonus => kind == ShrineKind.BonusSpeed || kind == ShrineKind.BonusVision;

    // True for a final tier shrine, whose next shrine is the Secret.
    public bool WakesSecret => next != null && next.kind == ShrineKind.Secret;

    // The bonus clue that tracks this shrine: BonusClue1 for speed, BonusClue2 for vision.
    public ItemType BonusClue => kind == ShrineKind.BonusVision ? ItemType.BonusClue2 : ItemType.BonusClue1;

    public string PromptText
    {
        get
        {
            switch (kind)
            {
                case ShrineKind.Secret:
                    return "Open the secret shrine";
                case ShrineKind.BonusSpeed:
                    return "Pray for swiftness";
                case ShrineKind.BonusVision:
                    return "Pray for clear sight";
                default:
                    return $"Offer {flowersRequired} flowers";
            }
        }
    }

    // Sets what the world generator decides. Call it before the shrine is first enabled,
    // because Awake reads startsActive and OnEnable registers with the GameManager.
    public void Configure(GameManager manager, int newTier, Shrine nextShrine, bool active)
    {
        gameManager = manager;
        tier = Mathf.Max(0, newTier);
        next = nextShrine;
        startsActive = active;
    }

    private void Awake()
    {
        if (gameManager == null)
        {
            Debug.LogError("Shrine needs the GameManager assigned.", this);
            enabled = false;
            return;
        }

        if (GetComponentInChildren<Collider>() == null)
        {
            Debug.LogWarning("Shrine has no collider on it or its children, " +
                             "so it cannot be interacted with.", this);
        }

        block = new MaterialPropertyBlock();
        if (shrineRenderer != null && shrineRenderer.sharedMaterial != null
            && !shrineRenderer.sharedMaterial.IsKeywordEnabled("_EMISSION"))
        {
            Debug.LogWarning("Shrine material has Emission off, so the state glow will not show. " +
                             "Tick Emission on the material.", this);
        }

        CollectModelParts();
        BuildEffects();

        Active = startsActive;
        shownActive = Active;
        shownSatisfied = Satisfied;
        SetModelVisible(kind != ShrineKind.Secret || Active);
        UpdateLook();
    }

    private void OnEnable()
    {
        gameManager.RegisterShrine(this);
    }

    private void OnDisable()
    {
        if (gameManager != null)
        {
            gameManager.UnregisterShrine(this);
        }
    }

    private void OnValidate()
    {
        tier = Mathf.Max(0, tier);
        flowersRequired = Mathf.Max(1, flowersRequired);
        bonusMultiplier = Mathf.Max(1f, bonusMultiplier);
        emissionIntensity = Mathf.Max(0f, emissionIntensity);
        fadeSeconds = Mathf.Max(0.05f, fadeSeconds);

        // Shows inspector changes at once while playing.
        if (block != null)
        {
            UpdateLook();
        }
    }


    // Advances the Secret's fade-in, then gives it back its own material.
    private void Update()
    {
        if (fadeLeft <= 0f)
        {
            return;
        }

        fadeLeft -= Time.deltaTime;
        if (fadeLeft > 0f)
        {
            SetFadeAlpha(1f - fadeLeft / fadeSeconds);
            return;
        }

        EndFade();
    }

    // Makes the shrine active. Does nothing when it already is. The Secret appears now.
    public void Activate()
    {
        if (Active)
        {
            return;
        }

        Active = true;
        if (kind == ShrineKind.Secret)
        {
            Reveal();
        }

        UpdateLook();
    }

    public bool CanInteract(Player player)
    {
        if (!Active || Satisfied)
        {
            return false;
        }

        // Only normal shrines ask for flowers.
        if (kind == ShrineKind.Normal)
        {
            return player.Count(ItemType.Flower) >= flowersRequired;
        }

        return true;
    }

    /// <summary>
    /// Why the player cannot use this shrine now: the asleep hint while a normal shrine is not
    /// active, the flower hint while the player has too few flowers, otherwise an empty string.
    /// The Secret and bonus shrines never ask for flowers, so they give no hint.
    /// </summary>
    public string RefusalText(Player player)
    {
        if (kind != ShrineKind.Normal || Satisfied)
        {
            return string.Empty;
        }

        if (!Active)
        {
            return asleepHint;
        }

        int carried = player.Count(ItemType.Flower);
        return carried < flowersRequired ? string.Format(needFlowersHint, flowersRequired, carried) : string.Empty;
    }

    public void Interact(Player player)
    {
        if (kind == ShrineKind.Secret)
        {
            Satisfied = true;
            UpdateLook();
            gameManager.AddStar();
            gameManager.Complete();
            return;
        }

        if (IsBonus)
        {
            Satisfied = true;
            UpdateLook();

            // Keyed by this shrine, so the buff lasts the whole run and never stacks.
            Stat stat = kind == ShrineKind.BonusSpeed ? player.Speed : player.Vision;
            stat.SetModifier(this, bonusMultiplier);
            gameManager.AddStar();
            Used?.Invoke(this);
            player.RegisterCountedAction();
            return;
        }

        if (!player.TryRemove(ItemType.Flower, flowersRequired))
        {
            return;
        }

        Satisfied = true;
        UpdateLook();
        Used?.Invoke(this);

        if (next != null)
        {
            next.Activate();
        }

        player.RegisterCountedAction();
    }

    // Shows the Secret, starts its fade-in and tells the listeners.
    private void Reveal()
    {
        SetModelVisible(true);
        StartFade();
        Revealed?.Invoke(this);
    }

    // Puts transparent copies of its own materials on every model renderer, starting fully
    // clear. A copy is a URP Lit material switched to Transparent in code. If a build lacks
    // that shader variant the copy draws opaque, so the Secret only pops in.
    private void StartFade()
    {
        int count = modelRenderers.Length;
        ownMaterials = new Material[count][];
        fadeCopies = new Material[count][];
        fadeColors = new Color[count][];
        for (int i = 0; i < count; i++)
        {
            Material[] own = modelRenderers[i].sharedMaterials;
            ownMaterials[i] = own;
            fadeCopies[i] = new Material[own.Length];
            fadeColors[i] = new Color[own.Length];
            for (int k = 0; k < own.Length; k++)
            {
                if (own[k] == null)
                {
                    continue;
                }

                Material copy = new Material(own[k]);
                MakeTransparent(copy);
                fadeCopies[i][k] = copy;
                fadeColors[i][k] = copy.HasProperty(BaseColorId) ? copy.GetColor(BaseColorId) : Color.white;
            }

            modelRenderers[i].sharedMaterials = fadeCopies[i];
        }

        fadeLeft = fadeSeconds;
        SetFadeAlpha(0f);
    }

    private static void MakeTransparent(Material material)
    {
        material.SetFloat("_Surface", 1f);
        material.SetFloat("_Blend", 0f);
        material.SetOverrideTag("RenderType", "Transparent");
        material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        material.SetFloat("_ZWrite", 0f);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.renderQueue = (int)RenderQueue.Transparent;
    }

    private void SetFadeAlpha(float alpha)
    {
        for (int i = 0; i < fadeCopies.Length; i++)
        {
            for (int k = 0; k < fadeCopies[i].Length; k++)
            {
                Material copy = fadeCopies[i][k];
                if (copy != null && copy.HasProperty(BaseColorId))
                {
                    Color color = fadeColors[i][k];
                    color.a *= alpha;
                    copy.SetColor(BaseColorId, color);
                }
            }
        }
    }

    // Gives every model renderer its own materials back and frees the copies.
    private void EndFade()
    {
        for (int i = 0; i < modelRenderers.Length; i++)
        {
            modelRenderers[i].sharedMaterials = ownMaterials[i];
            for (int k = 0; k < fadeCopies[i].Length; k++)
            {
                if (fadeCopies[i][k] != null)
                {
                    Destroy(fadeCopies[i][k]);
                }
            }
        }

        fadeCopies = null;
        UpdateLook();
    }

    // Keeps the mesh renderers and colliders of the model, so the Secret can be hidden whole.
    private void CollectModelParts()
    {
        Renderer[] all = GetComponentsInChildren<Renderer>(true);
        int count = 0;
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] is MeshRenderer || all[i] is SkinnedMeshRenderer)
            {
                all[count++] = all[i];
            }
        }

        modelRenderers = new Renderer[count];
        Array.Copy(all, modelRenderers, count);
        colliders = GetComponentsInChildren<Collider>(true);
    }

    private void SetModelVisible(bool visible)
    {
        for (int i = 0; i < modelRenderers.Length; i++)
        {
            modelRenderers[i].enabled = visible;
        }

        for (int i = 0; i < colliders.Length; i++)
        {
            colliders[i].enabled = visible;
        }
    }

    // Motes while active: a tall rising beam on the Secret, a swirl on bonus shrines, a
    // gentle glow on normal ones. A slow aura while a normal shrine is satisfied, and a
    // burst on every change.
    private void BuildEffects()
    {
        if (particleMaterial == null)
        {
            return;
        }

        Color active = Visible(activeEmission);
        Color satisfied = Visible(satisfiedEmission);

        if (kind == ShrineKind.Secret)
        {
            activeMotes = EffectParticles.Create("FX Shrine Beam", transform, Vector3.up, particleMaterial, active,
                                                 0.35f, 3f, 0f, true);
            EffectParticles.SetSphere(activeMotes, 0.4f);
            EffectParticles.SetRate(activeMotes, 25f, 0f);
            ParticleSystem.MainModule beam = activeMotes.main;
            beam.gravityModifier = -0.3f;
        }
        else
        {
            activeMotes = EffectParticles.Create("FX Shrine Active", transform, Vector3.up, particleMaterial, active,
                                                 0.2f, 2f, 0.4f, false);
            EffectParticles.SetSphere(activeMotes, 1.2f);
            EffectParticles.SetRate(activeMotes, 8f, 0f);
            ParticleSystem.MainModule motes = activeMotes.main;
            motes.gravityModifier = -0.1f;

            if (IsBonus)
            {
                ParticleSystem.VelocityOverLifetimeModule swirl = activeMotes.velocityOverLifetime;
                swirl.enabled = true;
                swirl.x = new ParticleSystem.MinMaxCurve(0f);
                swirl.y = new ParticleSystem.MinMaxCurve(0f);
                swirl.z = new ParticleSystem.MinMaxCurve(0f);
                swirl.orbitalY = new ParticleSystem.MinMaxCurve(1.5f);
            }
        }

        if (kind == ShrineKind.Normal)
        {
            satisfiedAura = EffectParticles.Create("FX Shrine Aura", transform, Vector3.up * 0.5f, particleMaterial,
                                                   satisfied, 0.25f, 3f, 0.2f, false);
            EffectParticles.SetSphere(satisfiedAura, 1f);
            EffectParticles.SetRate(satisfiedAura, 4f, 0f);
        }

        stateBurst = EffectParticles.Create("FX Shrine Burst", transform, Vector3.up, particleMaterial, active,
                                            0.3f, 1f, 3f, true);
        EffectParticles.SetSphere(stateBurst, 0.6f);
    }

    // The glow colors can be black or brighter than white, so particles get the color with
    // full alpha and at least a dim value.
    private static Color Visible(Color color)
    {
        color.a = 1f;
        return color.maxColorComponent < 0.2f ? new Color(1f, 1f, 1f, 1f) : color;
    }

    // Plays the burst on a change of state and keeps the lasting particles in step with it.
    private void UpdateEffects()
    {
        if (stateBurst != null && (Active != shownActive || Satisfied != shownSatisfied))
        {
            ParticleSystem.MainModule main = stateBurst.main;
            main.startColor = Visible(Satisfied ? satisfiedEmission : activeEmission);
            EffectParticles.Burst(stateBurst, kind == ShrineKind.Secret ? 80 : 40);
        }

        shownActive = Active;
        shownSatisfied = Satisfied;
        EffectParticles.Keep(activeMotes, Active && !Satisfied);
        EffectParticles.Keep(satisfiedAura, Satisfied);
    }

    // Sets the glow to match the state, without creating a material copy, and updates the
    // particles. The material's base color is left alone.
    private void UpdateLook()
    {
        UpdateEffects();

        if (shrineRenderer == null)
        {
            return;
        }

        Color color = Satisfied ? satisfiedEmission : Active ? activeEmission : inactiveEmission;
        shrineRenderer.GetPropertyBlock(block);
        block.SetColor(EmissionColorId, color * emissionIntensity);
        shrineRenderer.SetPropertyBlock(block);
    }
}