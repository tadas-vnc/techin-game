using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Past the frozen lake the trail runs into a cave under the mountain. The floor is broken into rock
// platforms split by crooked gaps, and halfway in it drops away into a chasm crossed only by a string of
// stone ledges; fall into any gap and you're back at the mouth.
// Icicles hang from the roof: walk under one and it shakes loose and falls. If it hits you, you're
// back at the mouth too. Fallen icicles stay gone until you get sent back, then they all hang again.
// At the far end a star shard floats in front of a frozen icefall; taking it shatters the ice and opens
// the way down to the Muddle Maze (MuddleMazeStage).
// Geometry comes from ArtSource/IcicleCave.blend ("Icicle Cave" in the scene).
internal sealed class IcicleCaveStage : MonoBehaviour
{
    public static bool Busy { get; private set; } // true while you're falling or knocked out

    private static readonly Vector3 CaveStart = new(-138.2f, 0, -6f);
    private static readonly Vector3 FarLedge = new(-177.6f, 0, -6f);
    private static readonly Vector3 ShardSpot = new(-190.9f, 0, -6f);
    private static readonly Vector3 ShardSave = new(-190.0f, 0, -6f);
    private const float IcefallX = -192.4f;
    private const float Yaw = -90f;            // facing west, into the cave
    private const float MouthX = -136.4f;
    private const float GapsFromX = -136.7f, GapsToX = -193.5f; // the broken floor, mouth slab to icefall
    private const float EnteredX = -137.6f;
    private const float CrossedX = -176.8f;
    private const float FallY = -.55f;         // below every ledge top: you've missed
    private const float TriggerRange = 1.9f;   // how close you get before an icicle shakes loose
    private const float ShakeTime = .6f;
    private const float Gravity = 30f;
    private const float HitRadius = .45f;
    private static readonly Color Chasm = new(.03f, .04f, .08f, 1f);
    private static readonly Color Knocked = new(.09f, .13f, .22f, 1f);
    private static readonly Color CrystalLight = new(.5f, .78f, 1f);

    private enum State { Hanging, Shaking, Falling, Gone }

    private sealed class Icicle
    {
        public Transform body;
        public Renderer look;
        public AudioSource sound;
        public Vector3 home;
        public Quaternion rest;
        public float length;      // from the roof to the tip
        public float floorY;      // where it smashes
        public State state;
        public float timer, speed;
    }

    private WorkshopWalker walker;
    private Camera eyes;
    private Font font;
    private ScreenWipe wipe;
    private AudioSource voice;
    private AudioClip[] caveSteps, caveJumps, caveLandings, shakes, smashes;
    private AudioClip hurt, fall;
    private int lastShake = -1, lastSmash = -1;
    private readonly List<Icicle> icicles = new();
    private Material puff;
    private ParticleSystem shatterFx, frostFx;
    private bool inCave;
    private StarShard shard;
    private Renderer icefall;
    private Collider icefallSolid;
    private BoxCollider icefallBarrier;
    private AudioClip shardClip;

    public static IcicleCaveStage Begin(WorkshopWalker walker, Camera eyes, Font font)
    {
        var root = GameObject.Find("Icicle Cave");
        if (root == null) return null;
        var stage = new GameObject("Icicle Cave Logic").AddComponent<IcicleCaveStage>();
        stage.walker = walker;
        stage.eyes = eyes;
        stage.font = font;
        stage.Build(root.transform);
        return stage;
    }

    // ---------- setup ----------

    private void Build(Transform root)
    {
        voice = gameObject.AddComponent<AudioSource>();
        voice.playOnAwake = false;
        voice.spatialBlend = 0;
        caveSteps = Resources.LoadAll<AudioClip>("Cave/Steps");
        caveJumps = Resources.LoadAll<AudioClip>("Cave/Jump");
        caveLandings = Resources.LoadAll<AudioClip>("Cave/Land");
        shakes = Resources.LoadAll<AudioClip>("Cave/Shake");
        smashes = Resources.LoadAll<AudioClip>("Cave/Smash");
        hurt = Resources.Load<AudioClip>("Cave/Hurt");
        fall = Resources.Load<AudioClip>("Cave/Fall");
        puff = Resources.Load<Material>("Materials/PowderPuff");

        Transform note = null;
        var icicleParts = new List<Transform>();
        foreach (Transform child in root)
        {
            string n = child.name;
            if (n == "Cave | Tunnel" || n == "Cave | Mountain" || n == "Cave | Pit floor" || n == "Cave | Icefall"
                || n.StartsWith("Cave | Floor") || n.StartsWith("Cave | Ledge"))
                child.gameObject.AddComponent<MeshCollider>();
            else if (n.StartsWith("Cave | Icicle")) icicleParts.Add(child);
            else if (n.StartsWith("Cave | Glow crystals")) AddCrystalLight(child);
            else if (n == "Cave | Grinch note") note = child;
            if (n == "Cave | Icefall") { icefall = child.GetComponent<Renderer>(); icefallSolid = child.GetComponent<Collider>(); }
            if (child.TryGetComponent<Renderer>(out var r) && !n.StartsWith("Cave | Mountain"))
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; // the mountain alone shades the cave
        }
        Physics.SyncTransforms();
        icicleParts.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
        foreach (var t in icicleParts) AddIcicle(t);

        if (note != null) AddNoteText(note);
        BuildShard();
        shatterFx = MakeShatter();
        frostFx = MakeFrostDust();
        wipe = ScreenWipe.Create(transform, font);
        Restore();
    }

    private void AddCrystalLight(Transform crystals)
    {
        var b = crystals.GetComponent<Renderer>().bounds;
        var light = new GameObject(crystals.name + " light").AddComponent<Light>();
        light.transform.SetParent(transform, false);
        // A little out from the wall, toward the middle of the tunnel.
        light.transform.position = b.center + new Vector3(0, .2f, Mathf.Sign(-6f - b.center.z) * .6f);
        light.type = LightType.Point;
        light.color = CrystalLight;
        light.range = 7.5f;
        light.intensity = 2.4f;
        light.shadows = LightShadows.None;
    }

    private void AddIcicle(Transform t)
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

    // The second star shard, in front of the icefall that seals the end of the cave.
    private void BuildShard()
    {
        shardClip = Resources.Load<AudioClip>("Gate/KeyRestored");
        var spot = ShardSpot;
        spot.y = Ground(ShardSpot) + 1.15f;
        shard = StarShard.Create(transform, "Star shard 2", spot, puff);
        icefallBarrier = new GameObject("Icefall barrier").AddComponent<BoxCollider>();
        icefallBarrier.transform.SetParent(transform, false);
        icefallBarrier.transform.position = new Vector3(IcefallX, 2.6f, -6f);
        icefallBarrier.size = new Vector3(.8f, 5.2f, 7f);
    }

    private IEnumerator TakeShard()
    {
        Play(shardClip, .9f);
        GameProgress.Reach(Milestone.SecondShard, Grounded(ShardSave), Yaw);
        StartCoroutine(shard.Take(eyes));
        yield return new WaitForSeconds(.9f);
        // The shard's light cracks G.'s icefall apart.
        SetIcefall(false);
        var ps = shatterFx;
        for (int i = 0; i < 7; i++)
        {
            ps.transform.position = new Vector3(IcefallX + .4f, Random.Range(.6f, 3.6f), Random.Range(-8.4f, -3.6f));
            ps.Emit(40);
        }
        for (int i = 0; i < 3; i++)
        {
            Play(Pick(smashes, ref lastSmash), 1f - i * .2f);
            yield return new WaitForSeconds(.14f);
        }
    }

    private void SetIcefall(bool standing)
    {
        if (icefall != null) icefall.enabled = standing;
        if (icefallSolid != null) icefallSolid.enabled = standing;
        if (icefallBarrier != null) icefallBarrier.enabled = standing;
    }

    // First solid surface straight down (ignoring the player).
    private float FloorUnder(Vector3 from)
    {
        float best = -8f, nearest = float.MaxValue;
        foreach (var hit in Physics.RaycastAll(from, Vector3.down, 20f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider is CharacterController) continue;
            if (hit.distance < nearest) { nearest = hit.distance; best = hit.point.y; }
        }
        return best;
    }

    private static float Ground(Vector3 p)
    {
        // RaycastAll comes back unordered: take the highest surface that isn't the player.
        float best = float.NegativeInfinity;
        foreach (var hit in Physics.RaycastAll(new Vector3(p.x, 3f, p.z), Vector3.down, 12f, ~0, QueryTriggerInteraction.Ignore))
            if (!(hit.collider is CharacterController) && hit.point.y > best) best = hit.point.y;
        return float.IsNegativeInfinity(best) ? p.y : best;
    }

    private static Vector3 Grounded(Vector3 p) => new(p.x, Ground(p) + .05f, p.z);

    // G.'s note on a stake by the cave mouth.
    private void AddNoteText(Transform paper)
    {
        // Fallback pose: where the paper hangs in IcicleCave.blend.
        var rect = GrinchHandwriting.NoteCanvas(paper, new Vector3(-134.6f, 1.40f, -4.25f), new Vector3(.849f, 0, -.529f).normalized, .95f, .72f);
        var hand = GrinchHandwriting.Font(font);
        var rng = new System.Random(1225);
        GrinchHandwriting.Line(rect, hand, "Made it over my lake? Hmph. Lucky.", 0, 50, 0, rng);
        GrinchHandwriting.Line(rect, hand, "Welcome to my cave, slowpoke! Mind", 80, 44, -8, rng);
        GrinchHandwriting.Line(rect, hand, "the ledges - it's a LOOONG way down.", 142, 44, 6, rng);
        GrinchHandwriting.Line(rect, hand, "I hung lovely icicles on the ceiling too.", 204, 42, -4, rng);
        GrinchHandwriting.Line(rect, hand, "They get a bit... wobbly when someone", 266, 44, 4, rng);
        GrinchHandwriting.Line(rect, hand, "walks under them. Don't look up!", 328, 44, -6, rng);
        GrinchHandwriting.Line(rect, hand, "CRUNCH! Heh heh heh.", 400, 52, 10, rng);
        GrinchHandwriting.Line(rect, hand, "- G.", 475, 62, 270, rng);
    }

    // ---------- effects ----------

    private ParticleSystem MakeShatter()
    {
        var ps = new GameObject("Icicle shatter").AddComponent<ParticleSystem>();
        ps.transform.SetParent(transform, false);
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(.45f, .9f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.6f, 4f);
        main.startSize = new ParticleSystem.MinMaxCurve(.04f, .14f);
        main.startColor = new Color(.82f, .94f, 1f, 1f);
        main.gravityModifier = 1.3f;
        main.maxParticles = 200;
        var emission = ps.emission;
        emission.rateOverTime = 0;
        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Hemisphere;
        shape.radius = .2f;
        shape.rotation = new Vector3(-90, 0, 0);
        Fade(ps);
        var pr = ps.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = puff;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return ps;
    }

    // Frost trickling off the roof while an icicle works loose.
    private ParticleSystem MakeFrostDust()
    {
        var ps = new GameObject("Icicle frost dust").AddComponent<ParticleSystem>();
        ps.transform.SetParent(transform, false);
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(.8f, 1.4f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0f, .2f);
        main.startSize = new ParticleSystem.MinMaxCurve(.02f, .05f);
        main.startColor = new Color(.9f, .97f, 1f, .9f);
        main.gravityModifier = .35f;
        main.maxParticles = 200;
        var emission = ps.emission;
        emission.rateOverTime = 0;
        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = .25f;
        Fade(ps);
        var pr = ps.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = puff;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return ps;
    }

    private static void Fade(ParticleSystem ps)
    {
        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
            new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .1f), new GradientAlphaKey(1, .6f), new GradientAlphaKey(0, 1) });
        fade.color = g;
    }

    private AudioClip Pick(AudioClip[] clips, ref int last)
    {
        if (clips == null || clips.Length == 0) return null;
        int pick = Random.Range(0, clips.Length);
        if (clips.Length > 1 && pick == last) pick = (pick + 1 + Random.Range(0, clips.Length - 1)) % clips.Length;
        last = pick;
        return clips[pick];
    }

    private void Play(AudioClip clip, float volume)
    {
        if (clip != null) voice.PlayOneShot(clip, volume * WorkshopTitleMenu.SfxVolume);
    }

    // ---------- icicles ----------

    private void UpdateIcicles(Vector3 feet)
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
                        StartCoroutine(SendBack(false));
                        return;
                    }
                    break;
            }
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
        shatterFx.transform.position = at + Vector3.up * .05f;
        shatterFx.Emit(38);
    }

    private void ResetIcicles()
    {
        foreach (var ice in icicles)
        {
            ice.state = State.Hanging;
            ice.timer = ice.speed = 0;
            ice.body.SetPositionAndRotation(ice.home, ice.rest);
            ice.look.enabled = true;
        }
    }

    // ---------- falling / getting hit ----------

    private IEnumerator SendBack(bool fellIn)
    {
        Busy = true;
        walker.enabled = false;
        walker.SpeedMultiplier = 1;
        Vector3 p = walker.transform.position;
        var facing = walker.transform.rotation;
        float pitch = walker.Pitch;

        if (fellIn)
        {
            Play(fall, .9f);
            // Keep dropping for a moment before the wipe catches up.
            float v = 3f;
            for (float t = 0; t < .3f; t += Time.deltaTime)
            {
                v += 17f * Time.deltaTime;
                p.y -= v * Time.deltaTime;
                pitch = Mathf.Lerp(pitch, -40f, Time.deltaTime * 5f);
                walker.Place(p, facing, pitch);
                yield return null;
            }
        }
        else
        {
            Play(hurt, 1f);
            for (float t = 0; t < .22f; t += Time.deltaTime)
            {
                var shake = new Vector3(Random.Range(-1f, 1f), 0, Random.Range(-1f, 1f)) * .04f;
                walker.Place(p + shake, facing, pitch + 10f * (t / .22f) + Random.Range(-2f, 2f));
                yield return null;
            }
        }

        float startY = p.y, startPitch = walker.Pitch;
        yield return wipe.Run(fellIn ? "WHOOPS! Down into the dark." : "OUCH! An icicle got you.",
            "Back to the mouth of the Icicle Cave", fellIn ? Chasm : Knocked,
            t =>
            {
                if (fellIn) walker.Place(new Vector3(p.x, startY - 7f * t * t, p.z), facing, Mathf.Lerp(startPitch, -55f, t));
                else walker.Place(new Vector3(p.x, Mathf.Lerp(startY, startY - .9f, t * t), p.z), facing, Mathf.Lerp(startPitch, 35f, t));
            },
            () =>
            {
                ResetIcicles();
                walker.Place(Grounded(CaveStart), Quaternion.Euler(0, Yaw, 0), 2f);
            },
            coverTime: .26f, hold: .3f, revealTime: .22f);
        walker.enabled = true;
        Busy = false;
    }

    // ---------- state ----------

    public void Restore()
    {
        StopAllCoroutines();
        Busy = false;
        ResetIcicles();
        bool taken = GameProgress.Has(Milestone.SecondShard);
        if (shard != null) shard.Restore(taken);
        SetIcefall(!taken);
    }

    private static Vector3 Flat(Vector3 v) => new(v.x, 0, v.z);

    private void Update()
    {
        if (walker == null) return;
        Vector3 p = walker.transform.position;
        bool nowInCave = p.x < MouthX + .3f && ((p.z > -10.5f && p.z < -1.5f) || p.x < -193f); // the maze below is rock too
        if (nowInCave != inCave)
        {
            inCave = nowInCave;
            walker.StepOverride = inCave ? caveSteps : null;
            walker.StepOverrideVolume = .8f;
            walker.JumpOverride = inCave ? caveJumps : null;
            walker.JumpOverrideVolume = .5f;
            walker.LandOverride = inCave ? caveLandings : null;
            walker.LandOverrideVolume = .6f;
        }
        if (Busy || Time.timeScale == 0 || !walker.enabled) return;

        if (GameProgress.Has(Milestone.LakeCrossed) && p.x < EnteredX)
            GameProgress.Reach(Milestone.CaveEntered, Grounded(CaveStart), Yaw);
        if (GameProgress.Has(Milestone.CaveEntered) && p.x < CrossedX && p.y > FallY)
            GameProgress.Reach(Milestone.CaveCrossed, Grounded(FarLedge), Yaw);

        if (shard != null && shard.InReach(p, 1.05f))
        {
            StartCoroutine(TakeShard());
            return;
        }
        if (p.x < GapsFromX && p.x > GapsToX && p.y < FallY)
        {
            StartCoroutine(SendBack(true));
            return;
        }
        UpdateIcicles(p);
    }

    private void OnDestroy()
    {
        Busy = false;
        if (walker != null) walker.StepOverride = walker.JumpOverride = walker.LandOverride = null;
    }
}
