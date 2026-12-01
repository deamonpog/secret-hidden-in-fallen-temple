using UnityEngine;

/// <summary>
/// Shows damage on anything with Health: the model flashes a colour and a few sparks fly when
/// health drops, and a dust puff rises when it dies. It tints the renderers through a
/// MaterialPropertyBlock, so no material asset changes, and only reads Health.
/// </summary>
[RequireComponent(typeof(Health))]
public class DamageEffects : MonoBehaviour
{
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    // Material for the particles (URP Particles Unlit, transparent).
    [SerializeField] private Material particleMaterial;
    [SerializeField] private Color flashColor = new Color(1f, 0.35f, 0.35f, 1f);
    [SerializeField] private float flashSeconds = 0.12f;
    [SerializeField] private Color sparkColor = new Color(1f, 0.9f, 0.7f, 1f);
    [SerializeField] private Color dustColor = new Color(0.75f, 0.72f, 0.68f, 0.8f);
    // Height of the hit sparks above the pivot.
    [SerializeField] private float hitHeight = 0.6f;
    // Size of both effects. Small creatures use less than 1.
    [SerializeField] private float effectScale = 1f;

    private Health health;
    private Renderer[] renderers;
    private MaterialPropertyBlock block;
    private ParticleSystem hitSparks;
    private ParticleSystem deathDust;
    private float lastHealth;
    private float flashLeft;

    private void Awake()
    {
        health = GetComponent<Health>();
        block = new MaterialPropertyBlock();
        block.SetColor(BaseColorId, flashColor);
        CollectRenderers();

        if (particleMaterial == null)
        {
            Debug.LogWarning("DamageEffects has no Particle Material, so it only flashes.", this);
            return;
        }

        hitSparks = EffectParticles.Create("FX Hit", transform, Vector3.up * hitHeight, particleMaterial, sparkColor,
                                           0.12f * effectScale, 0.3f, 2f * effectScale, true);
        EffectParticles.SetSphere(hitSparks, 0.2f * effectScale);

        deathDust = EffectParticles.Create("FX Death", transform, Vector3.up * 0.2f, particleMaterial, dustColor,
                                           0.4f * effectScale, 1f, 1f * effectScale, true);
        EffectParticles.SetSphere(deathDust, 0.4f * effectScale);
        ParticleSystem.MainModule dustMain = deathDust.main;
        dustMain.gravityModifier = -0.05f;
    }

    private void OnEnable()
    {
        health.Changed += OnHealthChanged;
        health.Died += OnDied;
    }

    private void OnDisable()
    {
        health.Changed -= OnHealthChanged;
        health.Died -= OnDied;
        SetFlash(false);
    }

    private void Start()
    {
        lastHealth = health.Current;
    }

    private void Update()
    {
        if (flashLeft > 0f)
        {
            flashLeft -= Time.deltaTime;
            if (flashLeft <= 0f)
            {
                SetFlash(false);
            }
        }
    }

    // Keeps the mesh and skinned renderers, so particle renderers are never tinted.
    private void CollectRenderers()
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

        renderers = new Renderer[count];
        System.Array.Copy(all, renderers, count);
    }

    private void OnHealthChanged(float current)
    {
        if (current < lastHealth)
        {
            EffectParticles.Burst(hitSparks, 12);
            SetFlash(true);
            flashLeft = flashSeconds;
        }

        lastHealth = current;
    }

    private void OnDied()
    {
        EffectParticles.Burst(deathDust, 25);
    }

    private void SetFlash(bool on)
    {
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] != null)
            {
                renderers[i].SetPropertyBlock(on ? block : null);
            }
        }
    }
}