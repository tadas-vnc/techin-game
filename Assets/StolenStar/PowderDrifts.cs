using System.Collections.Generic;
using UnityEngine;

// Every powder drift in the world, whichever stage owns it. Wading through one halves your speed:
// FirwoodTrailCourse does the slowing (and the kicked-up powder) for all of them each frame, so a
// stage only has to register its drifts here.
internal static class PowderDrifts
{
    private struct Drift
    {
        public Vector3 center;
        public float rx, rz, top;
    }

    private static readonly List<Drift> drifts = new();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Clear() => drifts.Clear();

    // Registers a drift mesh (its bounds make the ellipse you wade through) and sets loose powder
    // glittering off it.
    public static void Add(Transform drift, Material puff)
    {
        var r = drift.GetComponent<Renderer>().bounds;
        var d = new Drift
        {
            center = new Vector3(r.center.x, r.min.y, r.center.z),
            rx = r.extents.x * .92f, rz = r.extents.z * .92f, top = r.max.y
        };
        drifts.Add(d);

        var go = new GameObject("Powder sparkle");
        go.transform.SetParent(drift, false);
        var sparkle = go.AddComponent<ParticleSystem>();
        sparkle.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        sparkle.transform.position = new Vector3(d.center.x, d.top - .18f, d.center.z);
        var main = sparkle.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.playOnAwake = false;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(2f, 3.2f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(.04f, .18f);
        main.startSize = new ParticleSystem.MinMaxCurve(.03f, .075f);
        main.startColor = new Color(1, 1, 1, .9f);
        main.gravityModifier = -.015f;
        main.maxParticles = 80;
        var emission = sparkle.emission;
        emission.rateOverTime = Mathf.Clamp(d.rx * d.rz * 4f, 4f, 22f);
        var shape = sparkle.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(d.rx * 1.6f, .25f, d.rz * 1.6f);
        var noise = sparkle.noise;
        noise.enabled = true;
        noise.strength = .18f;
        noise.frequency = .6f;
        var fade = sparkle.colorOverLifetime;
        fade.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
            new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .2f), new GradientAlphaKey(1, .6f), new GradientAlphaKey(0, 1) });
        fade.color = g;
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = puff;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        sparkle.Play();
    }

    public static bool Contains(Vector3 feet)
    {
        foreach (var d in drifts)
        {
            float x = (feet.x - d.center.x) / d.rx, z = (feet.z - d.center.z) / d.rz;
            if (x * x + z * z < 1 && feet.y < d.top + .05f && feet.y > d.center.y - .5f) return true;
        }
        return false;
    }
}
