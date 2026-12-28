using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Frost Run: the tunnel on from the grotto, icicles hanging all along it (walk under one and it shakes loose), powder
// drifts to wade through underneath them, and two pits. An icicle on the head and it's back to the grotto door.
//
// Snore Hollow: a great frozen cavern where Mumbles, G.'s yeti, sits fast asleep with the seventh shard in his lap.
// Every sound you make fills the noise meter: walking a little, sprinting a lot, jumping and landing more, creaky ice
// patches worst of all, and an icicle smashing nearby most of all. Powder snow is quiet. While he snores (a long
// rumbling snore every few seconds) he hears hardly anything: move then, keep still when he's breathing quietly.
// Fill the meter and he wakes with a roar and throws you back out.
internal sealed partial class Undertunnels
{
    // ---------- Frost Run ----------

    private static readonly Vector2[] FrostIcicles =
    {
        new(105.5f, -.5f), new(108.6f, .6f), new(111.8f, -.2f), new(114.6f, .7f), new(117.3f, -.6f), new(120.4f, .3f),
        new(123.2f, -.4f), new(126f, .5f), new(128.9f, -.1f), new(146f, .4f), new(148.6f, -.5f),
    };
    private static readonly Vector2[] FrostDrifts = { new(112.5f, -.3f), new(119.2f, .4f), new(125.6f, -.2f), new(138f, 0f) };

    private IcicleField frostIcicles, hollowIcicles;

    private Transform Icicle(float s, float u, float length, Material ice)
    {
        // hang it from the rock straight above
        var from = At(s, u, 1.2f);
        float top = Height(s) * .9f;
        Physics.SyncTransforms();
        foreach (var hit in Physics.RaycastAll(from, Vector3.up, Height(s) + 3f, ~0, QueryTriggerInteraction.Ignore))
            if (hit.collider.name.StartsWith("Tunnel rock")) { top = hit.point.y - FloorY(s) - .05f; break; }
        var go = new GameObject("Icicle", typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(transform, false);
        go.transform.SetPositionAndRotation(At(s, u, top + .15f), Quaternion.Euler(180, s * 53f, 0));
        go.transform.localScale = new Vector3(.32f, length, .32f);
        go.GetComponent<MeshFilter>().sharedMesh = CrystalMesh();
        go.GetComponent<MeshRenderer>().sharedMaterial = ice;
        return go.transform;
    }

    private void Drift(float s, float u, float rx, float rz)
    {
        var snow = Paint("Powder snow", new Color(.95f, .97f, 1f), .2f);
        var d = StageKit.Prim(PrimitiveType.Sphere, transform, "Powder drift", At(s, u, -.05f), new Vector3(rx * 2, .55f, rz * 2), snow, Quaternion.Euler(0, YawAt(s) + s * 17, 0));
        PowderDrifts.Add(d, puff);
    }

    private void BuildFrost()
    {
        var ice = Paint("Icicle ice", new Color(.7f, .9f, 1f), .3f, .6f);
        frostIcicles = new IcicleField(transform, puff);
        foreach (var at in FrostIcicles) frostIcicles.Add(Icicle(at.x, at.y, 1.3f + Mathf.Abs(at.y) * .4f, ice));
        // and plenty more out of reach along the walls, for show
        var rng = new System.Random(707);
        for (float s = GrottoTo + 2; s < HollowTo; s += .9f)
        {
            if (s > HollowFrom + 4 && s < HollowTo - 4 && rng.NextDouble() < .55) continue;
            float side = rng.NextDouble() < .5 ? -1 : 1;
            float u = side * (HalfWidth(s) - .35f - (float)rng.NextDouble() * .5f);
            if (s > HollowFrom + 4 && s < HollowTo - 4) u = side * (float)rng.NextDouble() * HalfWidth(s) * .9f;
            Icicle(s, u, .3f + (float)rng.NextDouble() * .7f, ice).GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        foreach (var d in FrostDrifts) Drift(d.x, d.y, 1.3f, 1.1f);
        // a scatter of snow under the cracks the cold comes in by
        var cold = new GameObject("Frost light").AddComponent<Light>();
        cold.transform.SetParent(transform, false);
        cold.transform.position = At(120, 0, 2.6f);
        cold.type = LightType.Point;
        cold.color = new Color(.6f, .8f, 1f);
        cold.range = 10;
        cold.intensity = 3f;
        cold.shadows = LightShadows.None;
    }

    private void RestoreFrost() => frostIcicles.Reset();

    private void FrostUpdate(Vector3 p, float s, float u)
    {
        if (frostIcicles.Update(p)) { scene = StartCoroutine(Bonked()); return; }
        tutorial?.OfferMarker(At(HollowFrom + 4, 0, 1.6f), "Onwards");
    }

    private IEnumerator Bonked()
    {
        Busy = true;
        walker.enabled = false;
        PlayClip("Cave/Hurt", .8f);
        yield return new WaitForSeconds(.25f);
        yield return wipe.Run("OUCH!", "An icicle, right on the head. Back you go.", default, null, () => SendBack(Latest()));
        walker.enabled = true;
        Busy = false;
        scene = null;
    }

    // ---------- Snore Hollow ----------

    public const float ShardHollowS = 180.6f, ShardHollowU = 1.5f;
    private const float YetiS = 182.1f;

    // Ice holes in the floor: (s, u, radius).
    private static readonly Vector3[] HollowHoles = { new(167.5f, -5f, 1.5f), new(172f, 4.5f, 1.7f), new(187.5f, -6.5f, 1.4f), new(191f, 6f, 1.6f), new(176f, -8.6f, 1.2f) };
    // Creaky ice: (s, u, radius).
    private static readonly Vector3[] Creaky = { new(164.5f, .2f, 1.9f), new(175.2f, -3.6f, 1.9f), new(185.8f, -3.2f, 1.7f), new(188.6f, 3f, 1.6f), new(177.6f, 6.6f, 1.6f), new(195f, -1f, 1.8f), new(170.5f, -1.3f, 1.3f) };
    private static readonly Vector2[] HollowDrifts = { new(161.5f, -6f), new(169.5f, 8f), new(183.5f, -8.3f), new(194.2f, 7.2f), new(179.5f, -5.6f) };
    private static readonly Vector2[] HollowIcicles = { new(176.5f, 1f), new(184.5f, 6f), new(188.2f, -1.2f), new(192f, -4.6f), new(173.5f, -3f) };
    private static readonly Vector3[] Columns = { new(170f, -1.2f, 1.1f), new(178.6f, -7.2f, .9f), new(186.4f, 3.9f, 1f), new(193.2f, -.6f, .8f), new(165f, 6.4f, 1f) };

    // the snore: breathe in quietly, snore, breathe out quietly
    private const float SnorePeriod = 6.2f, SnoreFrom = 2.4f, SnoreTo = 4.8f;
    private float snoreClock;
    private bool Snoring => snoreClock > SnoreFrom && snoreClock < SnoreTo;

    private float noise;
    private bool grumbled;
    private Transform yeti, yetiBody, yetiHead, yetiMouth, armL, armR;
    private GameObject eyesShut, eyesOpen;
    private StarShard shardHollow;
    private readonly List<Text> zees = new();
    private AudioSource snoreSource;
    private AudioClip snoreClip, grumbleClip, roarClip;
    private CanvasGroup meter;
    private Image meterFill;
    private Text meterText;
    private bool wasGrounded = true;
    private float airborne;
    private CharacterController body;
    private bool waking;

    private void BuildHollow()
    {
        var ice = Paint("Icicle ice", new Color(.7f, .9f, 1f), .3f, .6f);
        hollowIcicles = new IcicleField(transform, puff);
        foreach (var at in HollowIcicles) hollowIcicles.Add(Icicle(at.x, at.y, 1.8f, ice));
        hollowIcicles.Smashed += at =>
        {
            if (walker == null) return;
            float d = Vector3.Distance(at, walker.transform.position);
            if (Along(at, out _, out _) is float s && s > HollowFrom && s < HollowTo) MakeNoise(Mathf.Lerp(.55f, .3f, d / 15f), true);
        };
        foreach (var d in HollowDrifts) Drift(d.x, d.y, 1.5f, 1.3f);

        // creaky ice patches: glassy, cracked
        var glass = Paint("Creaky ice", new Color(.55f, .78f, .92f), .35f, .8f);
        var crack = Paint("Ice crack", new Color(.95f, .98f, 1f), .4f);
        foreach (var c in Creaky)
        {
            var at = At(c.x, c.y, .015f);
            StageKit.Prim(PrimitiveType.Cylinder, transform, "Creaky ice", at, new Vector3(c.z * 2, .012f, c.z * 2), glass, Quaternion.identity);
            for (int i = 0; i < 6; i++)
            {
                float a = i * 60f + c.x * 13f;
                var line = StageKit.Box(transform, "Crack", at + Quaternion.Euler(0, a, 0) * Vector3.forward * c.z * .42f + Vector3.up * .012f, new Vector3(.03f, .006f, c.z * .8f), crack, a);
                line.name = "Crack";
            }
        }

        // columns of ice and rock, floor to ceiling, to hide behind
        var rock = Paint("Hollow column", new Color(.6f, .68f, .8f), .2f);
        foreach (var c in Columns)
        {
            float h = Height(c.x) * .98f;
            var up = Crystal(At(c.x, c.y, -.1f), new Vector3(c.z * 1.6f, h * .62f, c.z * 1.6f), Quaternion.Euler(0, c.x * 31, 0), rock, true);
            var down = Crystal(At(c.x, c.y, h + .2f), new Vector3(c.z * 1.3f, h * .5f, c.z * 1.3f), Quaternion.Euler(180, c.x * 17, 0), rock);
            up.name = down.name = "Ice column";
        }

        // G.'s board by the way in
        var board = Paint("Hollow board", new Color(.16f, .3f, .14f), .3f);
        var post = Paint("Board post", new Color(.38f, .24f, .13f));
        var bAt = At(HollowFrom + 4.5f, -2.6f, 0);
        StageKit.Box(transform, "Board post", bAt + Vector3.up * .8f + Forward(HollowFrom + 4.5f) * .1f, new Vector3(.12f, 1.6f, .12f), post, YawAt(HollowFrom + 4.5f));
        StageKit.Box(transform, "Board", bAt + Vector3.up * 1.5f, new Vector3(2.2f, .75f, .06f), board, YawAt(HollowFrom + 4.5f));
        StageKit.Sign(transform, font, "DO NOT WAKE MUMBLES.\nHe's sitting on shard no. 7.   - G.", bAt + Vector3.up * 1.5f - Forward(HollowFrom + 4.5f) * .04f, -Forward(HollowFrom + 4.5f), 2.1f, .7f, 22, new Color(.75f, .95f, .55f));

        // a cold blue light high up, and a warm one by the yeti so you can see him
        foreach (var (s, u, v, c, r, i) in new[] { (165f, 0f, 7f, new Color(.55f, .7f, 1f), 18f, 4f), (190f, 0f, 7f, new Color(.55f, .7f, 1f), 18f, 4f), (YetiS - 2.5f, 2.5f, 4.5f, new Color(.9f, .85f, 1f), 9f, 3.5f) })
        {
            var l = new GameObject("Hollow light").AddComponent<Light>();
            l.transform.SetParent(transform, false);
            l.transform.position = At(s, u, v);
            l.type = LightType.Point;
            l.color = c;
            l.range = r;
            l.intensity = i;
            l.shadows = LightShadows.None;
        }

        BuildYeti();
        shardHollow = StarShard.Create(transform, "Star shard 7", At(ShardHollowS, ShardHollowU, 1.15f), puff);
        snoreClip = Resources.Load<AudioClip>("Undertunnels/YetiSnore");
        grumbleClip = Resources.Load<AudioClip>("Undertunnels/YetiGrumble");
        roarClip = Resources.Load<AudioClip>("Undertunnels/YetiRoar");
        snoreSource = yeti.gameObject.AddComponent<AudioSource>();
        snoreSource.spatialBlend = .8f;
        snoreSource.minDistance = 6;
        snoreSource.maxDistance = 45;
        snoreSource.rolloffMode = AudioRolloffMode.Linear;
        snoreSource.playOnAwake = false;
        BuildMeter();
    }

    private void BuildYeti()
    {
        var fur = Paint("Yeti fur", new Color(.9f, .93f, .98f), .2f);
        var shade = Paint("Yeti fur shade", new Color(.74f, .8f, .9f), .2f);
        var face = Paint("Yeti face", new Color(.45f, .6f, .86f), .2f);
        var dark = Paint("Yeti dark", new Color(.1f, .13f, .25f), .2f);
        var horn = Paint("Yeti horn", new Color(.92f, .86f, .7f), .2f);
        var white = Paint("Yeti eye", new Color(.98f, .98f, 1f), .3f);
        var sole = Paint("Yeti sole", new Color(.4f, .45f, .58f), .2f);
        yeti = new GameObject("Mumbles the yeti").transform;
        yeti.SetParent(transform, false);
        yeti.SetPositionAndRotation(At(YetiS, ShardHollowU, 0), Quaternion.LookRotation(-Forward(YetiS)));
        var s = PrimitiveType.Sphere;
        yetiBody = new GameObject("Body").transform;
        yetiBody.SetParent(yeti, false);
        StageKit.Part(s, yetiBody, "Body", new Vector3(0, 1.35f, 0), new Vector3(2.5f, 2.6f, 2.1f), fur);
        StageKit.Part(s, yetiBody, "Belly", new Vector3(0, 1.15f, .45f), new Vector3(1.8f, 1.9f, 1.4f), shade);
        for (int i = 0; i < 9; i++)
        {
            float a = i * 40f * Mathf.Deg2Rad;
            StageKit.Part(s, yetiBody, "Tuft", new Vector3(Mathf.Cos(a) * 1.15f, .35f + (i % 3) * .1f, Mathf.Sin(a) * .95f), new Vector3(.6f, .5f, .6f), fur);
        }
        // legs out in front, big flat feet
        foreach (float x in new[] { -.7f, .7f })
        {
            StageKit.Part(s, yetiBody, "Leg", new Vector3(x, .45f, .95f), new Vector3(.95f, .8f, 1.5f), fur);
            StageKit.Part(s, yetiBody, "Foot", new Vector3(x * 1.1f, .4f, 1.75f), new Vector3(.75f, .9f, .45f), fur);
            StageKit.Part(s, yetiBody, "Sole", new Vector3(x * 1.1f, .4f, 1.95f), new Vector3(.55f, .7f, .1f), sole);
        }
        // the head, nodding on its chest
        yetiHead = new GameObject("Head").transform;
        yetiHead.SetParent(yetiBody, false);
        yetiHead.localPosition = new Vector3(0, 2.6f, .25f);
        StageKit.Part(s, yetiHead, "Head", new Vector3(0, .35f, 0), new Vector3(1.55f, 1.4f, 1.4f), fur);
        StageKit.Part(s, yetiHead, "Face", new Vector3(0, .28f, .48f), new Vector3(1.05f, .9f, .6f), face);
        StageKit.Part(s, yetiHead, "Nose", new Vector3(0, .35f, .8f), new Vector3(.26f, .18f, .16f), dark);
        yetiMouth = StageKit.Part(s, yetiHead, "Mouth", new Vector3(0, .06f, .74f), new Vector3(.36f, .08f, .1f), dark);
        eyesShut = new GameObject("Eyes shut");
        eyesShut.transform.SetParent(yetiHead, false);
        foreach (float x in new[] { -.24f, .24f })
            StageKit.Part(PrimitiveType.Cube, eyesShut.transform, "Shut eye", new Vector3(x, .48f, .77f), new Vector3(.22f, .035f, .04f), dark, new Vector3(0, 0, x > 0 ? -8 : 8));
        eyesOpen = new GameObject("Eyes open");
        eyesOpen.transform.SetParent(yetiHead, false);
        foreach (float x in new[] { -.24f, .24f })
        {
            StageKit.Part(s, eyesOpen.transform, "Eye", new Vector3(x, .5f, .74f), new Vector3(.24f, .24f, .12f), white);
            StageKit.Part(s, eyesOpen.transform, "Pupil", new Vector3(x, .48f, .8f), new Vector3(.1f, .12f, .05f), dark);
        }
        eyesOpen.SetActive(false);
        foreach (float x in new[] { -.55f, .55f })
        {
            StageKit.Part(PrimitiveType.Capsule, yetiHead, "Horn", new Vector3(x, .95f, -.1f), new Vector3(.18f, .32f, .18f), horn, new Vector3(-15, 0, x > 0 ? -35 : 35));
            StageKit.Part(s, yetiHead, "Ear", new Vector3(x * 1.35f, .4f, 0), new Vector3(.25f, .35f, .2f), face);
        }
        // arms round the shard in his lap
        armL = Arm(-1, fur, shade);
        armR = Arm(1, fur, shade);
        // solid: you can't walk through him
        var block = new GameObject("Yeti (solid)").AddComponent<BoxCollider>();
        block.transform.SetParent(yeti, false);
        block.transform.localPosition = new Vector3(0, 1.8f, -.1f);
        block.size = new Vector3(2.5f, 3.6f, 2.0f);
        var legs = new GameObject("Yeti legs (solid)").AddComponent<BoxCollider>();
        legs.transform.SetParent(yeti, false);
        legs.transform.localPosition = new Vector3(0, .5f, 1.35f);
        legs.size = new Vector3(2.4f, 1f, 1.4f);

        // the Z's
        for (int i = 0; i < 3; i++)
        {
            var z = StageKit.Sign(transform, font, "Z", yeti.position + Vector3.up * 4, Vector3.forward, .8f, .8f, 90, new Color(.85f, .92f, 1f, 0));
            zees.Add(z);
        }
    }

    private Transform Arm(float side, Material fur, Material shade)
    {
        var pivot = new GameObject("Arm").transform;
        pivot.SetParent(yetiBody, false);
        pivot.localPosition = new Vector3(side * 1.05f, 2.05f, .25f);
        // reaching forward and in, to the lap
        pivot.localRotation = Quaternion.Euler(40f, side * -32f, 0);
        StageKit.Part(PrimitiveType.Capsule, pivot, "Arm", new Vector3(0, 0, .65f), new Vector3(.55f, .7f, .55f), fur, new Vector3(90, 0, 0));
        StageKit.Part(PrimitiveType.Sphere, pivot, "Hand", new Vector3(0, -.05f, 1.35f), new Vector3(.55f, .45f, .6f), shade);
        return pivot;
    }

    private void BuildMeter()
    {
        var canvas = StageKit.Overlay(transform, "Noise meter", 24);
        canvas.GetComponent<GraphicRaycaster>().enabled = false;
        var rt = StageKit.Rect(canvas.transform, "Meter", new Vector2(.5f, 1), new Vector2(0, -182), new Vector2(640, 64));
        meter = rt.gameObject.AddComponent<CanvasGroup>();
        meter.alpha = 0;
        meter.blocksRaycasts = false;
        StageKit.Fill(rt, "Back", new Vector2(.5f, .5f), Vector2.zero, new Vector2(640, 64), StageKit.Ink);
        meterText = StageKit.Label(rt, font, "", 20, StageKit.Cream, TextAnchor.MiddleCenter, new Vector2(.5f, 1), new Vector2(0, -4), new Vector2(620, 28));
        StageKit.Fill(rt, "Track", new Vector2(.5f, 0), new Vector2(0, 10), new Vector2(600, 16), new Color(1, 1, 1, .12f));
        meterFill = StageKit.Fill(rt, "Fill", new Vector2(.5f, 0), new Vector2(0, 10), new Vector2(0, 16), StageKit.Good);
    }

    private void RestoreHollow()
    {
        noise = 0;
        grumbled = false;
        waking = false;
        hollowIcicles.Reset();
        eyesShut.SetActive(true);
        eyesOpen.SetActive(false);
        yetiHead.localRotation = Quaternion.identity;
        shardHollow.Restore(GameProgress.Has(Milestone.SeventhShard));
        meter.alpha = 0;
    }

    private void MakeNoise(float amount, bool loudAnyway = false)
    {
        if (waking || GameProgress.Has(Milestone.SeventhShard) && walker != null && Along(walker.transform.position, out _, out _) > HollowTo - 3) return;
        noise += amount * (Snoring && !loudAnyway ? .12f : 1f);
    }

    private void AnimateHollow()
    {
        if (yeti == null) return;
        snoreClock = (snoreClock + Time.deltaTime) % SnorePeriod;
        float k = snoreClock < SnoreFrom ? Mathf.SmoothStep(0, 1, snoreClock / SnoreFrom)
            : snoreClock < SnoreTo ? 1 - .15f * Mathf.Sin((snoreClock - SnoreFrom) * 9f) * .3f
            : 1 - Mathf.SmoothStep(0, 1, (snoreClock - SnoreTo) / (SnorePeriod - SnoreTo));
        if (!waking)
        {
            yetiBody.localScale = new Vector3(1 + .03f * k, 1 + .045f * k, 1 + .03f * k);
            float nod = Snoring ? -6f + Mathf.Sin(snoreClock * 14f) * 1.5f : 8f * (1 - k) + 2f;
            yetiHead.localRotation = Quaternion.Slerp(yetiHead.localRotation, Quaternion.Euler(nod, 0, Mathf.Sin(Time.time * .4f) * 4f), Time.deltaTime * 4f);
            yetiMouth.localScale = new Vector3(.36f, Snoring ? .2f + .06f * Mathf.Sin(snoreClock * 30f) : .08f, .1f);
        }
        bool near = walker != null && PlayerInside && Along(walker.transform.position, out _, out _) is float s && s > HollowFrom - 10 && s < HollowTo + 6;
        // a snore starts
        if (Snoring && !snoreSource.isPlaying && snoreClock < SnoreFrom + .15f && near)
        {
            snoreSource.clip = snoreClip;
            snoreSource.pitch = Random.Range(.94f, 1.05f) * Time.timeScale; // (so it lasts exactly as long as he's snoring, cursed or not)
            snoreSource.volume = .9f * WorkshopTitleMenu.SfxVolume;
            snoreSource.Play();
        }
        // the Z's float up off him while he snores
        for (int i = 0; i < zees.Count; i++)
        {
            float t = (snoreClock - SnoreFrom - i * .5f) / 2.2f;
            var z = zees[i];
            float a = Snoring || t < 1 ? Mathf.Clamp01(Mathf.Sin(Mathf.Clamp01(t) * Mathf.PI)) : 0;
            if (waking || !near) a = 0;
            z.color = new Color(.85f, .92f, 1f, a * .9f);
            var canvasT = z.canvas.transform;
            canvasT.position = yeti.position + Vector3.up * (4.1f + Mathf.Clamp01(t) * 2f) + yeti.right * (.4f + Mathf.Sin(t * 5f + i) * .3f) + yeti.forward * .3f;
            if (eyes != null) canvasT.rotation = Quaternion.LookRotation(canvasT.position - eyes.transform.position);
            canvasT.localScale = Vector3.one / 200f * (.6f + i * .25f);
        }
    }

    private void HollowUpdate(Vector3 p, float s, float u)
    {
        if (hollowIcicles.Update(p)) { scene = StartCoroutine(Caught("An icicle came down on you... and the crash woke Mumbles.")); return; }
        if (!GameProgress.Has(Milestone.HollowEntered) && s > HollowFrom + 4)
        {
            GameProgress.Reach(Milestone.HollowEntered, SpawnAt(156f), YawAt(156f));
            caption.Show("SNORE HOLLOW", "A yeti sleeps on shard seven, and G.'s cursed clock runs it all TWICE AS FAST. Move while he snores!", 6.5f);
        }
        bool done = GameProgress.Has(Milestone.SeventhShard);
        bool listening = !done || Cursed && s < YetiS + 12f; // (once the clock's fixed he sleeps like a log)
        meter.alpha = Mathf.MoveTowards(meter.alpha, listening && s > HollowFrom + 3 ? 1 : 0, Time.deltaTime * 3f);
        if (listening && s > HollowFrom + 3)
        {
            if (body == null) body = walker.GetComponent<CharacterController>();
            float d = Vector3.Distance(p, yeti.position);
            float near = Mathf.Lerp(1.5f, .55f, Mathf.InverseLerp(3f, 20f, d));
            bool quiet = PowderDrifts.Contains(p);
            if (walker.IsMoving && body.isGrounded && !quiet)
            {
                MakeNoise((walker.IsSprinting ? .95f : .32f) * near * Time.deltaTime);
                foreach (var c in Creaky)
                    if (new Vector2(s - c.x, u - c.y).magnitude < c.z) { MakeNoise(1.1f * near * Time.deltaTime * (Snoring ? 2.5f : 1f)); break; }
            }
            // jumping and landing
            bool grounded = body.isGrounded;
            if (!grounded) airborne += Time.deltaTime;
            if (grounded && !wasGrounded && airborne > .25f && !quiet) MakeNoise(.22f * near);
            if (!grounded && wasGrounded) { airborne = 0; MakeNoise(.1f * near); }
            wasGrounded = grounded;
            noise = Mathf.Max(0, noise - .17f * Time.deltaTime);
            float share = Mathf.Clamp01(noise);
            meterFill.rectTransform.sizeDelta = new Vector2(600 * share, 16);
            meterFill.color = Color.Lerp(StageKit.Good, StageKit.Bad, share);
            meterText.text = Loc.T(Snoring ? "ZZZ...  MUMBLES IS SNORING  ·  move now!" : share > .6f ? "SHHH!  HE'S STIRRING  ·  keep still!" : "SHHH...  he's breathing quietly  ·  keep still");
            if (share > .62f && !grumbled)
            {
                grumbled = true;
                PlayClip(grumbleClip, .9f, 1f, yeti.position + Vector3.up * 3);
            }
            if (share < .4f) grumbled = false;
            if (noise >= 1f) { scene = StartCoroutine(Caught("Mumbles woke up, roared, and threw you right back out.")); return; }
        }
        if (!done)
        {
            ClockTooSoon(p);
            tutorial?.OfferMarker(shardHollow.Home + Vector3.up * .6f, "Star shard");
            if (shardHollow.InReach(p, 1.35f))
            {
                MakeNoise(.25f);
                scene = StartCoroutine(TakeShard(shardHollow, Milestone.SeventhShard, "THE SEVENTH SHARD!", "Lifted right out of his lap. Its light can break the clock's curse: sneak on to it, quietly..."));
            }
            return;
        }
        ClockUpdate(p);
    }

    private IEnumerator Caught(string why)
    {
        Busy = true;
        walker.enabled = false;
        waking = true;
        meter.alpha = 1;
        meterFill.rectTransform.sizeDelta = new Vector2(600, 16);
        meterFill.color = StageKit.Bad;
        eyesShut.SetActive(false);
        eyesOpen.SetActive(true);
        snoreSource.Stop();
        // he looks straight at you, and roars
        var me = walker.transform.position;
        var look = Quaternion.Inverse(yetiBody.rotation) * Quaternion.LookRotation(me + Vector3.up * 1.2f - yetiHead.position);
        for (float t = 0; t < .5f; t += Time.deltaTime) { yetiHead.localRotation = Quaternion.Slerp(yetiHead.localRotation, look, t * 2f); yield return null; }
        PlayClip(roarClip, 1f, 1f);
        float pitch = walker.Pitch;
        var face = Quaternion.LookRotation(new Vector3(yeti.position.x - me.x, 0, yeti.position.z - me.z));
        for (float t = 0; t < 1.6f; t += Time.deltaTime)
        {
            yetiMouth.localScale = new Vector3(.5f, .4f + .05f * Mathf.Sin(t * 40f), .12f);
            armL.localRotation = Quaternion.Euler(-70f, 32f, 0);
            armR.localRotation = Quaternion.Euler(-70f, -32f, 0);
            walker.Roll = Mathf.Sin(t * 50f) * 4f * (1 - t / 1.6f);
            walker.Place(me + Random.insideUnitSphere * .03f, Quaternion.Slerp(walker.transform.rotation, face, Time.deltaTime * 6f), Mathf.Lerp(pitch, -14f, t));
            yield return null;
        }
        walker.Roll = 0;
        yield return wipe.Run("ROOAARRR!", why, default, null, () =>
        {
            waking = false;
            eyesShut.SetActive(true);
            eyesOpen.SetActive(false);
            armL.localRotation = Quaternion.Euler(40f, 32f, 0);
            armR.localRotation = Quaternion.Euler(40f, -32f, 0);
            hollowIcicles.Reset();
            snoreClock = 0;
            SendBack(Latest());
            noise = 0;
            grumbled = false;
        });
        walker.enabled = true;
        Busy = false;
        scene = null;
    }
}
