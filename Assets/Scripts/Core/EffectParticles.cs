using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Builds simple particle systems in code for the visual effects, so no effect needs hand-made
/// prefabs. Every system loops, starts with no emission and is switched on by the caller: one-shot
/// effects call Burst, lasting effects call Keep every frame.
/// </summary>
public static class EffectParticles
{
    // Makes a particle system under parent. Its particles use the material and colour, start at
    // size, live for lifetime seconds, move at speed and fade out over their life. worldSpace
    // keeps emitted particles where they were born, otherwise they follow the parent.
    public static ParticleSystem Create(string name, Transform parent, Vector3 localPosition, Material material,
                                        Color color, float size, float lifetime, float speed, bool worldSpace)
    {
        GameObject holder = new GameObject(name);
        holder.SetActive(false);
        holder.transform.SetParent(parent, false);
        holder.transform.localPosition = localPosition;
        ParticleSystem system = holder.AddComponent<ParticleSystem>();

        ParticleSystem.MainModule main = system.main;
        main.playOnAwake = false;
        main.loop = true;
        main.duration = 1f;
        main.startLifetime = lifetime;
        main.startSpeed = speed;
        main.startSize = size;
        main.startColor = color;
        main.maxParticles = 300;
        main.simulationSpace = worldSpace ? ParticleSystemSimulationSpace.World : ParticleSystemSimulationSpace.Local;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;

        ParticleSystem.EmissionModule emission = system.emission;
        emission.rateOverTime = 0f;

        ParticleSystem.ShapeModule shape = system.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.2f;

        ParticleSystem.ColorOverLifetimeModule fade = system.colorOverLifetime;
        fade.enabled = true;
        Gradient gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
        fade.color = gradient;

        ParticleSystemRenderer particleRenderer = holder.GetComponent<ParticleSystemRenderer>();
        particleRenderer.sharedMaterial = material;
        particleRenderer.shadowCastingMode = ShadowCastingMode.Off;
        particleRenderer.receiveShadows = false;

        holder.SetActive(true);
        return system;
    }

    // Emits from a sphere of this radius, outward.
    public static void SetSphere(ParticleSystem system, float radius)
    {
        ParticleSystem.ShapeModule shape = system.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = radius;
    }

    // Emits from a flat circle on the ground plane. arc is in degrees and centred on the
    // parent's forward direction. edgeShare 0 emits from the rim only, 1 from the whole disc.
    // Particles move outward from the centre.
    public static void SetFlatCircle(ParticleSystem system, float radius, float arc, float edgeShare)
    {
        ParticleSystem.ShapeModule shape = system.shape;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = radius;
        shape.radiusThickness = edgeShare;
        shape.arc = arc;
        shape.arcMode = ParticleSystemShapeMultiModeValue.Random;
        // The circle lies in its own XY plane with the arc starting at +X. Turning it about Z
        // centres the arc on +Y, and turning it about X lays it flat with +Y pointing forward.
        shape.rotation = new Vector3(90f, 0f, 90f - arc * 0.5f);
    }

    // Emits continuously: perSecond while time runs and perMeter while the system moves.
    public static void SetRate(ParticleSystem system, float perSecond, float perMeter)
    {
        ParticleSystem.EmissionModule emission = system.emission;
        emission.rateOverTime = perSecond;
        emission.rateOverDistance = perMeter;
    }

    // Emits count particles at once every interval seconds while the system plays.
    public static void SetRepeatingBurst(ParticleSystem system, int count, float interval)
    {
        ParticleSystem.MainModule main = system.main;
        main.duration = interval;
        ParticleSystem.EmissionModule emission = system.emission;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
    }

    // Emits count particles now. Does nothing while the system's object is switched off.
    public static void Burst(ParticleSystem system, int count)
    {
        if (system == null || !system.gameObject.activeInHierarchy)
        {
            return;
        }

        if (!system.isPlaying)
        {
            system.Play();
        }

        system.Emit(count);
    }

    // Starts emission when on and stops it when off, letting live particles fade. Call it
    // every frame. Does nothing while the system's object is switched off.
    public static void Keep(ParticleSystem system, bool on)
    {
        if (system == null || !system.gameObject.activeInHierarchy)
        {
            return;
        }

        if (on && !system.isEmitting)
        {
            system.Play();
        }
        else if (!on && system.isEmitting)
        {
            system.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }
    }
}