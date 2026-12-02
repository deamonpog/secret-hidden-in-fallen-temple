using UnityEngine;

/// <summary>
/// Shows a monk's blessing. On a monk it throws a golden burst, keeps golden motes rising
/// around him while the blessing plays, and plays the blessing sound from a 3D AudioSource on
/// the monk. On a lion it throws a burst when the blessing takes hold and keeps softer motes
/// around it while the blessing calms it. It only listens to the Blessed events of Npc and
/// Lion, so neither of them knows it exists.
/// </summary>
[DisallowMultipleComponent]
public class BlessEffects : MonoBehaviour
{
    // Motes per second around a blessing monk and around a calm lion.
    private const float MonkMoteRate = 20f;
    private const float LionMoteRate = 8f;

    // Material for the particles (URP Particles Unlit, transparent), such as M_Particle.
    [SerializeField] private Material particleMaterial;
    [SerializeField] private Color glowColor = new Color(1f, 0.85f, 0.45f, 1f);
    // Height of the burst above the pivot.
    [SerializeField] private float effectHeight = 1f;
    // Size of the effects. A lion uses more than 1.
    [SerializeField] private float effectScale = 1f;

    [Header("Sound (monk only)")]
    // A 3D AudioSource on the monk, with its output on the SFX mixer group.
    [SerializeField] private AudioSource audioSource;
    // One of these plays at random on each blessing.
    [SerializeField] private AudioClip[] magicClips;
    // Optional wind whoosh played together with the magic clip.
    [SerializeField] private AudioClip windClip;
    [SerializeField] private float magicVolume = 1f;
    [SerializeField] private float windVolume = 0.8f;

    private Npc npc;
    private Lion lion;
    private ParticleSystem burst;
    private ParticleSystem motes;
    private float motesLeft;

    private void Awake()
    {
        npc = GetComponent<Npc>();
        lion = GetComponent<Lion>();

        if (npc == null && lion == null)
        {
            Debug.LogWarning("BlessEffects needs an Npc or a Lion on the same object.", this);
            enabled = false;
            return;
        }

        if (particleMaterial == null)
        {
            Debug.LogWarning("BlessEffects has no Particle Material, so it only plays sound.", this);
            return;
        }

        burst = EffectParticles.Create("FX Bless Burst", transform, Vector3.up * effectHeight, particleMaterial,
                                       glowColor, 0.15f * effectScale, 0.8f, 2.5f * effectScale, true);
        EffectParticles.SetSphere(burst, 0.3f * effectScale);

        motes = EffectParticles.Create("FX Bless Motes", transform, Vector3.up * 0.1f, particleMaterial,
                                       glowColor, 0.1f * effectScale, 1.5f, 0.4f * effectScale, false);
        EffectParticles.SetFlatCircle(motes, 0.8f * effectScale, 360f, 0.3f);
        EffectParticles.SetRate(motes, npc != null ? MonkMoteRate : LionMoteRate, 0f);
        ParticleSystem.MainModule motesMain = motes.main;
        motesMain.gravityModifier = -0.15f;
    }

    private void OnEnable()
    {
        if (npc != null)
        {
            npc.Blessed += OnBlessed;
        }

        if (lion != null)
        {
            lion.Blessed += OnBlessed;
        }
    }

    private void OnDisable()
    {
        if (npc != null)
        {
            npc.Blessed -= OnBlessed;
        }

        if (lion != null)
        {
            lion.Blessed -= OnBlessed;
        }
    }

    private void OnValidate()
    {
        effectHeight = Mathf.Max(0f, effectHeight);
        effectScale = Mathf.Max(0.01f, effectScale);
        magicVolume = Mathf.Clamp01(magicVolume);
        windVolume = Mathf.Clamp01(windVolume);
    }

    // A monk keeps his motes for the length of the blessing, a lion for as long as it is calm.
    private void Update()
    {
        if (motesLeft > 0f)
        {
            motesLeft -= Time.deltaTime;
        }

        bool on = lion != null ? lion.BlessCalm : motesLeft > 0f;
        EffectParticles.Keep(motes, on);
    }

    private void OnBlessed()
    {
        EffectParticles.Burst(burst, lion != null ? 40 : 30);

        if (npc != null)
        {
            motesLeft = npc.BlessSeconds;
            PlaySound();
        }
    }

    // Plays one random magic clip and the wind whoosh together on the monk's AudioSource.
    private void PlaySound()
    {
        if (audioSource == null)
        {
            return;
        }

        if (magicClips != null && magicClips.Length > 0)
        {
            AudioClip clip = magicClips[Random.Range(0, magicClips.Length)];
            if (clip != null)
            {
                audioSource.PlayOneShot(clip, magicVolume);
            }
        }

        if (windClip != null)
        {
            audioSource.PlayOneShot(windClip, windVolume);
        }
    }
}