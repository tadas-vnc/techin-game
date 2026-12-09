using System.Collections;
using UnityEngine;

// A floating, glowing star shard waiting to be picked up. Take() flies it to your eyes, holds it there
// for a moment, then tucks it away (the first shard, at the frozen lake, has its own copy of this).
internal sealed class StarShard : MonoBehaviour
{
    private static readonly Color Gold = new(1f, .8f, .45f);

    private Transform model;
    private Light glow;
    private ParticleSystem sparkle;
    private Vector3 home;

    public bool Taken { get; private set; }
    public Vector3 Home => home;
    public Transform Model => model;
    public Light Glow => glow;

    // Stops it bobbing and sparkling so a stage can animate it itself (the Gauntlet's fake shard).
    public void Hold()
    {
        Taken = true;
        sparkle.Stop(true, ParticleSystemStopBehavior.StopEmitting);
    }

    public static StarShard Create(Transform parent, string name, Vector3 home, Material puff)
    {
        var prefab = Resources.Load<GameObject>("Props/StarShard");
        if (prefab == null) return null;
        var shard = new GameObject(name).AddComponent<StarShard>();
        shard.transform.SetParent(parent, false);
        shard.home = home;
        shard.model = Instantiate(prefab, home, Quaternion.identity, shard.transform).transform;
        foreach (var r in shard.model.GetComponentsInChildren<Renderer>())
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        shard.glow = new GameObject("Shard light").AddComponent<Light>();
        shard.glow.transform.SetParent(shard.model, false);
        shard.glow.type = LightType.Point;
        shard.glow.color = Gold;
        shard.glow.range = 3.5f;
        shard.glow.intensity = 2.2f;
        shard.glow.shadows = LightShadows.None;

        var ps = shard.sparkle = new GameObject("Shard sparkle").AddComponent<ParticleSystem>();
        ps.transform.SetParent(shard.transform, false);
        ps.transform.position = home;
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(.8f, 1.6f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(.05f, .25f);
        main.startSize = new ParticleSystem.MinMaxCurve(.03f, .07f);
        main.startColor = new Color(1f, .88f, .55f, 1f);
        main.gravityModifier = -.03f;
        var emission = ps.emission;
        emission.rateOverTime = 14;
        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = .35f;
        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
            new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .15f), new GradientAlphaKey(1, .6f), new GradientAlphaKey(0, 1) });
        fade.color = g;
        var pr = ps.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = puff;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return shard;
    }

    public bool InReach(Vector3 feet, float range)
    {
        if (Taken) return false;
        var d = model.position - feet;
        d.y = 0;
        return d.magnitude < range;
    }

    public IEnumerator Take(Camera eyes)
    {
        Taken = true;
        sparkle.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        Vector3 from = model.position;
        Vector3 Hold(float drop) => eyes.transform.position + eyes.transform.forward * .75f - eyes.transform.up * drop;
        for (float t = 0; t < 1; t += Time.deltaTime / .5f)
        {
            float k = Mathf.SmoothStep(0, 1, t);
            model.position = Vector3.Lerp(from, Hold(.04f), k);
            model.Rotate(0, 300 * Time.deltaTime, 0, Space.World);
            model.localScale = Vector3.one * Mathf.Lerp(1f, .8f, k);
            glow.intensity = Mathf.Lerp(2.2f, 1.2f, k);
            yield return null;
        }
        for (float t = 0; t < 1.4f; t += Time.deltaTime)
        {
            model.position = Hold(.04f);
            model.Rotate(0, 120 * Time.deltaTime, 0, Space.World);
            yield return null;
        }
        for (float t = 0; t < 1; t += Time.deltaTime / .35f)
        {
            model.position = Hold(.04f + t * .25f);
            model.localScale = Vector3.one * .8f * (1 - t);
            yield return null;
        }
        model.gameObject.SetActive(false);
    }

    public void Restore(bool taken)
    {
        StopAllCoroutines();
        Taken = taken;
        model.gameObject.SetActive(!taken);
        model.position = home;
        model.localScale = Vector3.one;
        model.rotation = Quaternion.identity;
        glow.enabled = true;
        glow.color = Gold;
        glow.intensity = 2.2f;
        if (taken) sparkle.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        else sparkle.Play();
    }

    private void Update()
    {
        if (Taken) return;
        model.position = home + Vector3.up * Mathf.Sin(Time.time * 1.8f) * .08f;
        model.Rotate(0, 70 * Time.deltaTime, 0, Space.World);
    }
}
