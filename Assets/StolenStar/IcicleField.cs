using System.Collections.Generic;
using UnityEngine;

// Icicles hanging from a cave ceiling. Walk under one and it shakes loose, then falls; if it comes down
// on you, Update reports the hit (the owning stage sends you back). Fallen icicles stay gone until
// Reset() hangs them all again. Used by the Icicle Cave and the Ascent.
internal sealed class IcicleField
{
    private const float TriggerRange = 1.9f;   // how close you get before an icicle shakes loose
    private const float ShakeTime = .6f;
    private const float Gravity = 30f;
    private const float HitRadius = .45f;

    private enum State { Hanging, Shaking, Falling, Gone }

    private sealed class Icicle
    {
        public Transform body;
        public Renderer look;
        public AudioSource sound;
        public Vector3 home;
        public Quaternion rest;
        public float length;      // from the ceiling to the tip
        public float floorY;      // where it smashes
        public State state;
        public float timer, speed;
    }

    private readonly List<Icicle> icicles = new();
    private readonly AudioClip[] shakes, smashes;
    private int lastShake = -1, lastSmash = -1;

    public ParticleSystem Shatter { get; }
    // Raised whenever an icicle smashes, where (Snore Hollow listens: it wakes the yeti).
    public event System.Action<Vector3> Smashed;
    private readonly ParticleSystem frostFx;

    public IcicleField(Transform host, Material puff)
    {
        shakes = Resources.LoadAll<AudioClip>("Cave/Shake");
        smashes = Resources.LoadAll<AudioClip>("Cave/Smash");
        Shatter = MakeShatter(host, puff);
        frostFx = MakeFrostDust(host, puff);
    }

    // Colliders below the icicle must already exist (its smash height is found by a raycast).
    public void Add(Transform t)
    {
        var look = t.GetComponent<Renderer>();
        var ice = new Icicle
        {
            body = t,
            look = look,
            home = t.position,
            rest = t.rotation,
            length = Mathf.Max(.3f, t.position.y - look.bounds.min.y),
        };
        ice.floorY = FloorUnder(new Vector3(t.position.x, t.position.y - ice.length - .05f, t.position.z));
        look.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ice.sound = t.gameObject.AddComponent<AudioSource>();
        ice.sound.playOnAwake = false;
        ice.sound.spatialBlend = .75f;
        ice.sound.rolloffMode = AudioRolloffMode.Linear;
        ice.sound.minDistance = 4f;
        ice.sound.maxDistance = 30f;
        icicles.Add(ice);
    }

    public AudioClip NextSmash() => Pick(smashes, ref lastSmash);

    // Returns true if an icicle just came down on the player.
    public bool Update(Vector3 feet)
    {
        foreach (var ice in icicles)
        {
            switch (ice.state)
            {
                case State.Hanging:
                    if (feet.y < ice.home.y && Flat(feet - ice.home).magnitude < TriggerRange)
                    {
                        ice.state = State.Shaking;
                        ice.timer = 0;
                        var clip = Pick(shakes, ref lastShake);
                        ice.sound.pitch = Random.Range(.95f, 1.06f);
                        if (clip != null) ice.sound.PlayOneShot(clip, .8f * WorkshopTitleMenu.SfxVolume);
                    }
                    break;

                case State.Shaking:
                    ice.timer += Time.deltaTime;
                    float k = ice.timer / ShakeTime;
                    float amp = Mathf.Lerp(1.5f, 4.5f, k);
                    ice.body.SetPositionAndRotation(ice.home + new Vector3(Random.Range(-1f, 1f), 0, Random.Range(-1f, 1f)) * .015f,
                        ice.rest * Quaternion.Euler(Mathf.Sin(ice.timer * 57f) * amp, 0, Mathf.Cos(ice.timer * 49f) * amp));
                    if (Random.value < .5f)
                    {
                        frostFx.transform.position = ice.home + Vector3.down * .1f;
                        frostFx.Emit(1);
                    }
                    if (ice.timer >= ShakeTime)
                    {
                        ice.state = State.Falling;
                        ice.speed = 0;
                        ice.body.rotation = ice.rest;
                        frostFx.transform.position = ice.home;
                        frostFx.Emit(10);
                    }
                    break;

                case State.Falling:
                    ice.speed += Gravity * Time.deltaTime;
                    var p = ice.body.position + Vector3.down * ice.speed * Time.deltaTime;
                    float tip = p.y - ice.length;
                    if (tip <= ice.floorY)
                    {
                        p.y = ice.floorY + ice.length;
                        ice.body.position = p;
                        Smash(ice, new Vector3(p.x, ice.floorY, p.z));
                        break;
                    }
                    ice.body.position = p;
                    // Does it come down on you? (the player is a capsule about 1.5 m tall)
                    if (Flat(p - feet).magnitude < HitRadius && tip < feet.y + 1.55f && p.y > feet.y)
                    {
                        Smash(ice, new Vector3(p.x, Mathf.Max(tip, feet.y + 1.2f), p.z));
                        return true;
                    }
                    break;
            }
        }
        return false;
    }

    public void Reset()
    {
        foreach (var ice in icicles)
        {
            ice.state = State.Hanging;
            ice.timer = ice.speed = 0;
            ice.body.SetPositionAndRotation(ice.home, ice.rest);
            ice.look.enabled = true;
        }
    }

    private void Smash(Icicle ice, Vector3 at)
    {
        ice.state = State.Gone;
        ice.look.enabled = false;
        ice.body.position = at;
        var clip = Pick(smashes, ref lastSmash);
        ice.sound.pitch = Random.Range(.94f, 1.06f);
        if (clip != null) ice.sound.PlayOneShot(clip, .95f * WorkshopTitleMenu.SfxVolume);
        Shatter.transform.position = at + Vector3.up * .05f;
        Shatter.Emit(38);
        Smashed?.Invoke(at);
    }

    // First solid surface straight down (ignoring the player).
    private static float FloorUnder(Vector3 from)
    {
        float best = -12f, nearest = float.MaxValue;
        foreach (var hit in Physics.RaycastAll(from, Vector3.down, 20f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider is CharacterController) continue;
            if (hit.distance < nearest) { nearest = hit.distance; best = hit.point.y; }
        }
        return best;
    }

    private static Vector3 Flat(Vector3 v) => new(v.x, 0, v.z);

    private static AudioClip Pick(AudioClip[] clips, ref int last)
    {
        if (clips == null || clips.Length == 0) return null;
        int pick = Random.Range(0, clips.Length);
        if (clips.Length > 1 && pick == last) pick = (pick + 1 + Random.Range(0, clips.Length - 1)) % clips.Length;
        last = pick;
        return clips[pick];
    }

    // ---------- effects ----------

    private static ParticleSystem MakeShatter(Transform host, Material puff)
    {
        var ps = NewParticles("Icicle shatter", host, puff);
        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(.45f, .9f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.6f, 4f);
        main.startSize = new ParticleSystem.MinMaxCurve(.04f, .14f);
        main.startColor = new Color(.82f, .94f, 1f, 1f);
        main.gravityModifier = 1.3f;
        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Hemisphere;
        shape.radius = .2f;
        shape.rotation = new Vector3(-90, 0, 0);
        return ps;
    }

    // Frost trickling off the ceiling while an icicle works loose.
    private static ParticleSystem MakeFrostDust(Transform host, Material puff)
    {
        var ps = NewParticles("Icicle frost dust", host, puff);
        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(.8f, 1.4f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0f, .2f);
        main.startSize = new ParticleSystem.MinMaxCurve(.02f, .05f);
        main.startColor = new Color(.9f, .97f, 1f, .9f);
        main.gravityModifier = .35f;
        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = .25f;
        return ps;
    }

    private static ParticleSystem NewParticles(string name, Transform host, Material puff)
    {
        var ps = new GameObject(name).AddComponent<ParticleSystem>();
        ps.transform.SetParent(host, false);
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 200;
        var emission = ps.emission;
        emission.rateOverTime = 0;
        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
            new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .1f), new GradientAlphaKey(1, .6f), new GradientAlphaKey(0, 1) });
        fade.color = g;
        var pr = ps.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = puff;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return ps;
    }
}
