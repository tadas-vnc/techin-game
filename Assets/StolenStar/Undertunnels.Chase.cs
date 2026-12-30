using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// The chase. You reach for the eighth shard on the crates at the last stop, it floats up towards you - and a cloaked
// shadow leaps through and snatches it out of the air. (G., surely?) It bolts down a long tunnel that nobody mentioned,
// and you run after it: the running does itself, you keep out of the way of things.
//   A / D     - change lanes (there are three),
//   SPACE     - jump the pits, coal heaps and barrels (or run round, if there's a free lane),
//   S         - slide under the low beams,
// and nothing but another lane helps with crate stacks and falling icicles. The shadow picks its way through the same
// things a few steps ahead, so following it is a good idea. Every bump costs one of three hearts and lets it get further
// ahead; lose all three (or drop into a pit) and it's back to the start, or to half way once you've got that far.
// Catch it and the hood comes off: it's one of Santa's own elves. "Santa told me not to hand it over."
// The tunnel falls in behind the two of you, and the old lift up to daylight is just ahead.
internal sealed partial class Undertunnels
{
    public const float ChaseFrom = 546, ChaseTo = 914;
    private const float FrostFrom = 664, FrostTo = 802;          // the middle stretch runs through ice
    private const float RunStart = 539f, HalfWay = 725f;         // where a run starts from (from the platform / the checkpoint)
    private const float Lane = 1.3f;
    private const float ElfS = 921.2f, ElfU = -2.7f;             // where the thief ends up

    private enum Bar { Low, Tall, Beam, Pit, Barrel, Icicle }

    private sealed class Row
    {
        public Bar what;
        public float s, len;
        public int lanes;        // bits: 1 left, 2 middle, 4 right
        public bool done, sounded;
        public readonly List<(int lane, Transform t, Vector3 home, Quaternion turn)> things = new();
        public bool Blocks(int lane) => (lanes & 1 << lane) != 0;
    }
    // (a barrel sits further on until you're close, then rolls to meet you at Row.s)
    private const float BarrelRest = 7f, BarrelWakes = 14f, IcicleFalls = 19f;

    private static Row R(Bar what, float s, int lanes = 7, float len = 0) => new() { what = what, s = s, lanes = lanes, len = len };

    private static readonly Row[] Rows =
    {
        R(Bar.Low, 562, 2), R(Bar.Tall, 574, 3), R(Bar.Low, 587), R(Bar.Beam, 600), R(Bar.Tall, 612, 6), R(Bar.Pit, 624.5f, 7, 3f),
        R(Bar.Tall, 637, 5), R(Bar.Low, 649), R(Bar.Beam, 661),
        // the ice
        R(Bar.Icicle, 673, 2), R(Bar.Icicle, 684, 5), R(Bar.Pit, 696, 7, 3f), R(Bar.Tall, 708, 3), R(Bar.Low, 719),
        // (half way)
        R(Bar.Tall, 740, 6), R(Bar.Beam, 751), R(Bar.Icicle, 762, 3), R(Bar.Pit, 774, 7, 3.5f), R(Bar.Icicle, 786, 6), R(Bar.Low, 797),
        // timber and coal again
        R(Bar.Barrel, 809, 2), R(Bar.Beam, 823), R(Bar.Tall, 834, 5), R(Bar.Barrel, 846, 7), R(Bar.Pit, 860, 7, 3.5f),
        R(Bar.Tall, 871, 3), R(Bar.Beam, 881.5f), R(Bar.Tall, 892, 6),
    };

    private static bool InChasePit(float s)
    {
        if (s < ChaseFrom || s > ChaseTo) return false;
        foreach (var r in Rows) if (r.what == Bar.Pit && s > r.s - r.len / 2 && s < r.s + r.len / 2) return true;
        return false;
    }

    private static float LaneU(int lane) => (lane - 1) * Lane;
    private static bool InFrost(float s) => s > FrostFrom && s < FrostTo;

    private bool chasing;
    private float runS, runV, runU, runHop, runHopV, duck, duckLeft, jumpWish, slideWish, hurtFor, shake, stride, behind, farther, runRoll;
    private float halfWayMark = RunStart;
    private int lane, hearts;
    private float thiefS, thiefU;
    private int thiefLane;
    private float baseFov;
    private ThiefElf thief;
    private Light runLight, revealLight;
    private AudioSource chaseMusic;
    private float chaseMix;
    private CanvasGroup chaseHud;
    private RectTransform gapFill;
    private Text gapText;
    private readonly Image[] heartPips = new Image[3];
    private ParticleSystem chaseBurst;
    private GameObject rubble;
    private DialogueBox elfTalk;
    private AudioClip scrapeClip, caveInClip;

    // How much of the cave music the chase's own has taken over (0..1).
    public static float ChaseMusic => Instance != null ? Instance.chaseMix : 0;

    // ---------- building ----------

    private void BuildChase()
    {
        baseFov = eyes.fieldOfView;
        var crate = Paint("Chase crate", new Color(.62f, .41f, .21f), .1f, -1, true, .2f);
        var plank = Paint("Chase plank", new Color(.42f, .27f, .14f), .1f, -1, true, .16f);
        var coal = Paint("Chase coal", new Color(.13f, .13f, .16f), .1f, .6f, true, .2f);
        var black = Paint("Chase beam", new Color(.12f, .1f, .09f), .1f, -1, true, .14f);
        var yellow = Paint("Chase stripe", new Color(.98f, .8f, .2f), .15f, -1, false, .4f);
        var iron = Paint("Chase iron", new Color(.3f, .29f, .32f), .1f, .4f, true, .14f);
        var ice = Glowing("Chase ice", new Color(.6f, .8f, 1f), new Color(.14f, .24f, .4f), .2f);
        var frost = Glowing("Chase frost", new Color(.8f, .92f, 1f), new Color(.2f, .28f, .38f), .2f);
        var rng = new System.Random(808);
        float Rand(float a, float b) => Mathf.Lerp(a, b, (float)rng.NextDouble());

        foreach (var r in Rows)
        {
            r.things.Clear(); // (Rows outlives the scene: drop what the last game built, it's gone)
            float yaw = YawAt(r.s);
            void Add(int l, Transform t) => r.things.Add((l, t, t.position, t.rotation));
            switch (r.what)
            {
                case Bar.Beam:
                {
                    // too low to run under, and boarded up above so there's no jumping it either
                    float w = HalfWidth(r.s) * 2 + 1f;
                    var root = new GameObject("Chase beam").transform;
                    root.SetParent(transform, false);
                    root.SetPositionAndRotation(At(r.s, 0), Quaternion.Euler(0, yaw, 0));
                    StageKit.Part(PrimitiveType.Cube, root, "Beam", new Vector3(0, 1.22f, 0), new Vector3(w, .34f, .34f), black);
                    for (int i = -4; i <= 4; i += 2)
                        StageKit.Part(PrimitiveType.Cube, root, "Stripe", new Vector3(i * .36f, 1.22f, -.175f), new Vector3(.36f, .345f, .01f), yellow);
                    for (int i = -3; i <= 3; i++)
                        StageKit.Part(PrimitiveType.Cube, root, "Board", new Vector3(i * .82f, 2.35f, .05f), new Vector3(.7f, 1.95f, .07f), plank, new Vector3(0, 0, Rand(-4f, 4f)));
                    Add(-1, root);
                    break;
                }
                case Bar.Pit:
                    foreach (float u in new[] { -1.4f, 0, 1.4f })
                        StageKit.Box(transform, "Pit edge", At(r.s - r.len / 2 - .25f, u, .0f), new Vector3(.9f, .05f, .3f), yellow, yaw);
                    break;
                default:
                    for (int l = 0; l < 3; l++)
                    {
                        if (!r.Blocks(l)) continue;
                        var root = new GameObject("Chase " + r.what).transform;
                        root.SetParent(transform, false);
                        root.SetPositionAndRotation(At(r.s, LaneU(l)), Quaternion.Euler(0, yaw, 0));
                        if (r.what == Bar.Tall && !InFrost(r.s))
                        {
                            StageKit.Part(PrimitiveType.Cube, root, "Crate", new Vector3(0, .52f, 0), new Vector3(1.04f, 1.04f, 1f), crate, new Vector3(0, Rand(-7, 7), 0));
                            StageKit.Part(PrimitiveType.Cube, root, "Crate", new Vector3(Rand(-.06f, .06f), 1.5f, 0), new Vector3(.92f, .92f, .9f), crate, new Vector3(0, Rand(-12, 12), 0));
                            foreach (float y in new[] { .12f, .92f }) StageKit.Part(PrimitiveType.Cube, root, "Slat", new Vector3(0, y, -.5f), new Vector3(1.08f, .12f, .08f), plank);
                        }
                        else if (r.what == Bar.Tall)
                            for (int i = 0; i < 4; i++)
                            {
                                var c = Crystal(Vector3.zero, new Vector3(.75f, 2.5f - i * .4f, .75f), Quaternion.identity, ice);
                                c.SetParent(root, false);
                                c.localPosition = new Vector3(new[] { 0, -.32f, .34f, .05f }[i], -.1f, new[] { 0, -.12f, .05f, -.3f }[i]);
                                c.localRotation = Quaternion.Euler(Rand(-8, 8), i * 40, new[] { 0, 11f, -11f, 2f }[i]);
                            }
                        else if (r.what == Bar.Low && !InFrost(r.s))
                            for (int i = 0; i < 9; i++)
                            {
                                float z = Rand(.26f, .5f);
                                StageKit.Part(PrimitiveType.Sphere, root, "Coal", new Vector3(Rand(-.48f, .48f), Rand(.06f, .3f), Rand(-.3f, .3f)), new Vector3(z, z * .85f, z), coal, new Vector3(Rand(0, 90), Rand(0, 90), 0));
                            }
                        else if (r.what == Bar.Low)
                            for (int i = -1; i <= 1; i++)
                                StageKit.Part(PrimitiveType.Cube, root, "Ice ridge", new Vector3(i * .43f, .12f, 0), new Vector3(.5f, .5f + i * i * .06f, .45f), frost, new Vector3(45, 0, i * 6));
                        else if (r.what == Bar.Barrel)
                        {
                            StageKit.Part(PrimitiveType.Cylinder, root, "Barrel", new Vector3(0, .42f, 0), new Vector3(.84f, .5f, .84f), crate, new Vector3(0, 0, 90));
                            foreach (float x in new[] { -.36f, 0, .36f }) StageKit.Part(PrimitiveType.Cylinder, root, "Hoop", new Vector3(x, .42f, 0), new Vector3(.88f, .035f, .88f), iron, new Vector3(0, 0, 90));
                            // (a stripe along it, so you can see it turning)
                            StageKit.Part(PrimitiveType.Cube, root, "Bung", new Vector3(0, .84f, 0), new Vector3(.8f, .05f, .14f), yellow);
                        }
                        else if (r.what == Bar.Icicle)
                        {
                            var c = Crystal(Vector3.zero, new Vector3(1.05f, 2.4f, 1.05f), Quaternion.identity, ice);
                            c.SetParent(root, false);
                            c.localPosition = new Vector3(0, 2.3f, 0);
                            c.localRotation = Quaternion.Euler(180, 0, 0);
                            var ring = StageKit.Part(PrimitiveType.Cylinder, root, "Landing spot", new Vector3(0, .015f, 0), new Vector3(1.1f, .01f, 1.1f), frost);
                            ring.SetParent(transform, true);
                        }
                        Add(l, root);
                    }
                    break;
            }
        }

        // timber frames along the way (they make the speed felt), out of the way of the beams
        for (float s = ChaseFrom + 5; s < ChaseTo - 3; s += 9.3f)
        {
            bool clash = false;
            foreach (var r in Rows) if (Mathf.Abs(r.s - s) < (r.what == Bar.Pit ? r.len / 2 + .5f : r.what == Bar.Beam ? 1.6f : .1f)) clash = true;
            if (clash) continue;
            float half = HalfWidth(s) - .28f, top = Height(s) - .75f, yaw = YawAt(s);
            var m = InFrost(s) ? frost : plank;
            foreach (int side in new[] { -1, 1 }) StageKit.Box(transform, "Prop", At(s, side * half, top / 2), new Vector3(.24f, top, .24f), m, yaw);
            StageKit.Box(transform, "Prop top", At(s, 0, top), new Vector3(half * 2 + .4f, .26f, .28f), m, yaw);
        }

        var shadow = Paint("Thief shadow", new Color(.035f, .032f, .05f), .05f, -1, false, .05f);
        thief = ThiefElf.Create(transform, m =>
        {
            var c = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.color;
            return m.name.StartsWith("Thief glint") ? Glowing(m.name, c, new Color(1.1f, 1.2f, .8f)) : Paint(m.name, c, .15f, -1, !m.name.Contains("eye") && !m.name.Contains("iris") && !m.name.Contains("pupil"), .2f);
        }, shadow);

        runLight = ChaseLight("Runner's light", new Color(1f, .86f, .62f), 13f);
        revealLight = ChaseLight("Reveal light", new Color(1f, .85f, .6f), 7f);

        // the cave-in that shuts the tunnel behind you
        rubble = new GameObject("Tunnel cave-in");
        rubble.transform.SetParent(transform, false);
        var rock = Paint("Cave-in rock", new Color(.45f, .4f, .38f), .12f);
        // (broken blocks right up to the roof, big ones at the bottom, sloping back as they pile up, and loose bits in front)
        float wide = HalfWidth(ChaseTo - 3) + .4f, high = Height(ChaseTo - 3) + .3f;
        void Block(float s, float u, float v, float z) => StageKit.Prim(PrimitiveType.Cube, rubble.transform, "Cave-in", At(s, u, v), new Vector3(z, z * Rand(.7f, .95f), z * Rand(.8f, 1.1f)), rock, Quaternion.Euler(Rand(-25, 25), Rand(0, 90), Rand(-25, 25)));
        for (float v = .3f; v < high; v += .75f)
            for (float u = -wide; u <= wide; u += .85f)
                Block(ChaseTo - 1.8f - v * .45f + Rand(-.3f, .3f), u + Rand(-.2f, .2f), v + Rand(-.15f, .15f), Mathf.Lerp(1.6f, 1.15f, v / high) * Rand(.85f, 1.15f));
        for (int i = 0; i < 12; i++) Block(ChaseTo - Rand(.1f, 1.1f), Rand(-wide, wide), .1f, Rand(.2f, .55f));
        var stop = new GameObject("Cave-in (solid)").AddComponent<BoxCollider>();
        stop.transform.SetParent(rubble.transform, false);
        stop.transform.SetPositionAndRotation(At(ChaseTo - 1.8f, 0, 2.5f), Quaternion.Euler(0, YawAt(ChaseTo - 1.8f), 0));
        stop.size = new Vector3(14, 8, 1.6f);

        scrapeClip = Louder("Undertunnels/SlideScrape", .7f);
        caveInClip = Louder("Undertunnels/CaveIn", .95f);
        chaseBurst = MakeBurst("Chase burst", new Color(.8f, .72f, .6f));
        chaseMusic = gameObject.AddComponent<AudioSource>();
        chaseMusic.clip = Seamless("Undertunnels/ChaseMusic");
        chaseMusic.loop = true;
        chaseMusic.spatialBlend = 0;
        chaseMusic.playOnAwake = false;
        elfTalk = DialogueBox.Create(transform, font, "ELF", new Color(.16f, .06f, .07f), new Color(.93f, .77f, .47f), new Color(.6f, .17f, .15f),
            DialogueBox.MakeBlip("Elf voice", 520, .05f), .8f, .06f, .3f);
        BuildChaseHud();
    }

    private Light ChaseLight(string name, Color c, float range)
    {
        var l = new GameObject(name).AddComponent<Light>();
        l.transform.SetParent(transform, false);
        l.type = LightType.Point;
        l.color = c;
        l.range = range;
        l.intensity = 0;
        l.shadows = LightShadows.None;
        return l;
    }

    private void BuildChaseHud()
    {
        var canvas = StageKit.Overlay(transform, "Chase HUD", 24);
        canvas.GetComponent<GraphicRaycaster>().enabled = false;
        var rt = StageKit.Rect(canvas.transform, "Chase", new Vector2(.5f, 0), new Vector2(0, 36), new Vector2(900, 118));
        chaseHud = rt.gameObject.AddComponent<CanvasGroup>();
        chaseHud.alpha = 0;
        chaseHud.blocksRaycasts = false;
        StageKit.Fill(rt, "Back", new Vector2(.5f, .5f), Vector2.zero, new Vector2(820, 118), StageKit.Ink);
        for (int i = 0; i < 3; i++)
            heartPips[i] = StageKit.Fill(rt, "Heart", new Vector2(.5f, 1), new Vector2((i - 1) * 74, -14), new Vector2(62, 12), StageKit.Good);
        gapText = StageKit.Label(rt, font, "", 24, StageKit.Cream, TextAnchor.MiddleCenter, new Vector2(.5f, .5f), new Vector2(0, 12), new Vector2(780, 34));
        StageKit.Fill(rt, "Track", new Vector2(.5f, .5f), new Vector2(0, -13), new Vector2(600, 10), new Color(1, 1, 1, .16f));
        var fill = StageKit.Fill(rt, "Gap", new Vector2(.5f, .5f), new Vector2(-300, -13), new Vector2(0, 10), StageKit.Gold);
        gapFill = fill.rectTransform;
        gapFill.pivot = new Vector2(0, .5f);
        gapFill.anchoredPosition = new Vector2(-300, -13);
        StageKit.Label(rt, font, "A / D  change lane   ·   SPACE  jump   ·   S  slide", 19, StageKit.Muted, TextAnchor.MiddleCenter, new Vector2(.5f, 0), new Vector2(0, 8), new Vector2(780, 28));
    }

    // ---------- state ----------

    private void RestoreChase()
    {
        if (chasing) walker.Roll = 0;
        chasing = false;
        halfWayMark = RunStart;
        eyes.fieldOfView = baseFov;
        chaseHud.alpha = 0;
        elfTalk.Clear();
        runLight.intensity = revealLight.intensity = 0;
        ResetRows(0);
        bool caught = GameProgress.Has(Milestone.EighthShard);
        rubble.SetActive(caught);
        thief.Still();
        thief.Mask(!caught);
        thief.gameObject.SetActive(caught);
        if (caught) StandAside();
    }

    private void StandAside()
    {
        var at = At(ElfS, ElfU);
        thief.transform.SetPositionAndRotation(at, Quaternion.LookRotation(Flat(At(ElfS - 3f, 0) - at)));
        thief.Sorry = 1;
    }

    private static Vector3 Flat(Vector3 d) { d.y = 0; return d; }

    private void ResetRows(float from)
    {
        foreach (var r in Rows)
        {
            r.done = r.s < from;
            r.sounded = false;
            foreach (var (_, t, home, turn) in r.things)
            {
                t.gameObject.SetActive(true);
                t.SetPositionAndRotation(home, turn);
            }
            PoseRow(r, 1000);
        }
    }

    // Things that move, for a runner `ahead` metres short of them.
    private void PoseRow(Row r, float ahead)
    {
        if (r.what == Bar.Barrel)
        {
            float off = Mathf.Clamp(ahead / BarrelWakes, -1.2f, 1) * BarrelRest;
            foreach (var (l, t, _, _) in r.things)
            {
                // turns about its own middle, not its foot
                float s = r.s + off, turn = off / .42f * Mathf.Rad2Deg;
                var q = Quaternion.Euler(0, YawAt(s), 0) * Quaternion.Euler(turn, 0, 0);
                t.SetPositionAndRotation(At(s, LaneU(l), .42f) - q * new Vector3(0, .42f, 0), q);
            }
        }
        else if (r.what == Bar.Icicle)
        {
            float k = Mathf.Clamp01((IcicleFalls - ahead) / 4.5f);
            foreach (var (l, t, _, _) in r.things)
                t.position = At(r.s, LaneU(l), Mathf.Lerp(Height(r.s) - 1.3f, -.1f, k * k)) + (k > 0 || ahead > IcicleFalls + 6 ? Vector3.zero : Random.insideUnitSphere * .03f);
        }
    }

    // ---------- the snatch ----------

    // The last stop until the shard's yours: reach for it and it's gone; after that, the chase (also when loading a save).
    private void ThiefUpdate(Vector3 p, float s)
    {
        if (GameProgress.Has(Milestone.ShardStolen)) { scene = StartCoroutine(StartRun(RunStart)); return; }
        tutorial?.OfferMarker(shardMine.Home + Vector3.up * .5f, "Star shard");
        if (Flat(shardMine.Home - p).magnitude < 2.4f || s > 534.6f) scene = StartCoroutine(Snatch());
    }

    private IEnumerator Snatch()
    {
        Busy = true;
        walker.enabled = false;
        caption.Hide();
        var me = walker.transform.position;
        var home = shardMine.Home;
        shardMine.Hold();
        PlayClip("PenguinPost/Golden", .5f);
        // it floats down towards you, just as they all have...
        var near = Vector3.Lerp(home, eyes.transform.position + Vector3.down * .1f, .42f);
        for (float t = 0; t < 1; t += Time.deltaTime / .8f)
        {
            float e = Mathf.SmoothStep(0, 1, t);
            shardMine.Model.position = Vector3.Lerp(home, near, e);
            shardMine.Model.Rotate(0, 260 * Time.deltaTime, 0, Space.World);
            LookAt(me, shardMine.Model.position, 7f);
            yield return null;
        }
        // ...and a shadow comes over the crates and takes it out of the air
        thief.Still();
        thief.Mask(true);
        thief.gameObject.SetActive(true);
        var a = At(540f, 2.3f, 0);
        var b = At(538.6f, -1.5f, 0);
        var grab = near - Vector3.up * 1.25f;
        var mid = grab * 2 - (a + b) / 2; // (the curve goes through `grab` half way)
        bool got = false;
        for (float t = 0; t < 1; t += Time.deltaTime / .75f)
        {
            var pos = (1 - t) * (1 - t) * a + 2 * t * (1 - t) * mid + t * t * b;
            var way = Flat(2 * (1 - t) * (mid - a) + 2 * t * (b - mid));
            thief.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(way));
            thief.Air = Mathf.Sin(t * Mathf.PI);
            thief.HoldUp = 1;
            thief.Run = .4f;
            if (t >= .47f && !got)
            {
                got = true;
                PlayClip("Undertunnels/ThiefSnatch", 1f);
            }
            if (got) CarryShard();
            LookAt(me, got ? pos + Vector3.up * 1.1f : shardMine.Model.position, 9f);
            yield return null;
        }
        // it lands, looks you dead in the eye...
        thief.Air = thief.Run = 0;
        thief.transform.position = b;
        Dust(b, 26, new Color(.8f, .72f, .6f));
        PlayClip("Undertunnels/ThiefLaugh", .9f);
        var toMe = Quaternion.LookRotation(Flat(me - b));
        var was = thief.transform.rotation;
        for (float t = 0; t < 1.5f; t += Time.deltaTime)
        {
            thief.transform.rotation = Quaternion.Slerp(was, toMe, t * 5f);
            thief.LookYaw = Mathf.Sin(t * 4f) * 9f;
            CarryShard();
            LookAt(me, b + Vector3.up * 1.15f, 8f);
            eyes.fieldOfView = Mathf.Lerp(baseFov, baseFov * .78f, Mathf.SmoothStep(0, 1, t * 1.4f));
            yield return null;
        }
        thief.LookYaw = 0;
        // ...and runs for it
        GameProgress.Reach(Milestone.ShardStolen, SpawnAt(536.2f, -1f), YawAt(536.2f));
        caption.Show("STOP, THIEF!", "A shadow just snatched the shard from under your nose! It has to be G... After him!", 3.6f);
        StartChaseMusic();
        var b0 = thief.transform.rotation;
        for (float t = 0; t < 1; t += Time.deltaTime / 1.1f)
        {
            thief.Run = Mathf.Clamp01(t * 3);
            thiefS = Mathf.Lerp(538.6f, 549f, t * t * .6f + t * .4f);
            thiefU = Mathf.Lerp(-1.5f, 0, Mathf.SmoothStep(0, 1, t));
            thief.transform.SetPositionAndRotation(At(thiefS, thiefU), Quaternion.Slerp(b0, Quaternion.LookRotation(Forward(thiefS)), t * 4f));
            CarryShard();
            LookAt(me, thief.transform.position + Vector3.up, 8f);
            eyes.fieldOfView = Mathf.Lerp(baseFov * .78f, baseFov, t);
            yield return null;
        }
        yield return StartRun(RunStart, true);
    }

    // Turns the player's eyes towards a point (eased), from where they stand.
    private void LookAt(Vector3 me, Vector3 at, float ease)
    {
        var d = at - (me + Vector3.up * 1.24f);
        float k = 1 - Mathf.Exp(-ease * Time.deltaTime);
        walker.Place(me, Quaternion.Slerp(walker.transform.rotation, Quaternion.LookRotation(Flat(d)), k),
            Mathf.Lerp(walker.Pitch, -Mathf.Atan2(d.y, Flat(d).magnitude) * Mathf.Rad2Deg, k));
    }

    private void CarryShard()
    {
        shardMine.Model.gameObject.SetActive(true);
        shardMine.Model.position = thief.Hand;
        shardMine.Model.localScale = Vector3.one * .75f;
        shardMine.Model.Rotate(0, 200 * Time.deltaTime, 0, Space.World);
        shardMine.Glow.intensity = 3.2f;
    }

    private void Dust(Vector3 at, int count, Color c)
    {
        chaseBurst.transform.position = at + Vector3.up * .4f;
        var main = chaseBurst.main;
        main.startColor = c;
        chaseBurst.Emit(count);
    }

    // ---------- the run ----------

    private IEnumerator StartRun(float from, bool running = false)
    {
        Busy = true;
        walker.enabled = false;
        ResetRows(from);
        hearts = 3;
        farther = behind = 0;
        shardMine.Hold();
        thief.Still();
        thief.Mask(true);
        thief.gameObject.SetActive(true);
        thief.HoldUp = 1;
        thief.Run = 1;
        runS = from; // (the barrels go by where you are)
        if (!running) { thiefS = from + 7f; thiefU = 0; }
        thiefLane = 1;
        StartChaseMusic();
        // step on to the middle of the tunnel, facing along it
        var a = walker.transform.position;
        var rot = walker.transform.rotation;
        float pitch = walker.Pitch, speed = 9f;
        var b = At(from, 0);
        var face = Quaternion.Euler(0, YawAt(from), 0);
        for (float t = 0; t < 1; t += Time.deltaTime / .5f)
        {
            float e = Mathf.SmoothStep(0, 1, t);
            walker.Place(Vector3.Lerp(a, b, e), Quaternion.Slerp(rot, face, e), Mathf.Lerp(pitch, 6f, e));
            thiefS += speed * Time.deltaTime;
            PlaceThief(Time.deltaTime);
            chaseHud.alpha = t;
            yield return null;
        }
        runV = 6f;
        runU = runHop = runHopV = duck = duckLeft = jumpWish = slideWish = hurtFor = shake = stride = runRoll = 0;
        lane = 1;
        behind = thiefS - runS;
        chasing = true;
        Busy = false;
        scene = null;
    }

    private void ChaseUpdate()
    {
        if (walker.enabled) walker.enabled = false; // (coming back from the pause menu switches it on)
        if (Busy) return;
        float dt = Time.deltaTime;
        var keys = Keyboard.current;
        float share = Mathf.InverseLerp(RunStart, ChaseTo, runS);

        // steering
        if (keys != null)
        {
            if (keys.aKey.wasPressedThisFrame || keys.leftArrowKey.wasPressedThisFrame) ChangeLane(-1);
            if (keys.dKey.wasPressedThisFrame || keys.rightArrowKey.wasPressedThisFrame) ChangeLane(1);
            if (keys.spaceKey.wasPressedThisFrame || keys.wKey.wasPressedThisFrame || keys.upArrowKey.wasPressedThisFrame) { jumpWish = .16f; slideWish = 0; }
            if (keys.sKey.wasPressedThisFrame || keys.downArrowKey.wasPressedThisFrame || keys.leftCtrlKey.wasPressedThisFrame) { slideWish = .3f; jumpWish = 0; }
        }
        jumpWish -= dt;
        slideWish -= dt;
        bool grounded = runHop <= 0 && runHopV <= 0;
        if (jumpWish > 0 && grounded)
        {
            jumpWish = duckLeft = 0;
            runHopV = 5.9f;
            grounded = false;
            if (caveJumps.Length > 0) PlayClip(caveJumps[Random.Range(0, caveJumps.Length)], .5f);
        }
        if (slideWish > 0)
        {
            if (!grounded) runHopV = Mathf.Min(runHopV, -9f); // (S in the air: straight back down)
            else
            {
                slideWish = 0;
                duckLeft = .72f;
                PlayClip(scrapeClip, .7f, Random.Range(.92f, 1.08f));
            }
        }
        if (!grounded)
        {
            runHopV -= 16f * dt;
            runHop += runHopV * dt;
            if (runHop <= 0)
            {
                runHop = runHopV = 0;
                shake = Mathf.Max(shake, .25f);
                if (caveLandings.Length > 0) PlayClip(caveLandings[Random.Range(0, caveLandings.Length)], .55f);
            }
        }
        duckLeft -= dt;
        duck = Mathf.MoveTowards(duck, duckLeft > 0 ? 1 : 0, dt * 7f);

        // forwards
        hurtFor -= dt;
        float pace = Mathf.Lerp(8.4f, 10.6f, share);
        runV = Mathf.MoveTowards(runV, pace, dt * 6f);
        runS += runV * dt;
        float wantU = LaneU(lane), lastU = runU;
        runU = Mathf.Lerp(runU, wantU, 1 - Mathf.Exp(-13f * dt));
        runRoll = Mathf.Lerp(runRoll, -(runU - lastU) / Mathf.Max(dt, .001f) * 1.1f - Mathf.DeltaAngle(YawAt(runS - 1), YawAt(runS + 1)) * .8f, 1 - Mathf.Exp(-9f * dt));
        if (runS > HalfWay && halfWayMark < HalfWay)
        {
            halfWayMark = HalfWay;
            caption.Show("HALF WAY!", "He's slowing down. Keep at it!", 1.6f);
        }

        // the thief: the better you're doing the closer he is
        farther = Mathf.MoveTowards(farther, 0, dt * .55f);
        float want = Mathf.Lerp(10f, 5.5f, share) + farther;
        if (runS > ChaseTo - 24) want = Mathf.Min(want, Mathf.Lerp(want, 2.6f, Mathf.InverseLerp(ChaseTo - 24, ChaseTo - 6, runS)));
        behind = Mathf.MoveTowards(behind, want, dt * (behind < want ? 7f : runS > ChaseTo - 24 ? 8f : 3.2f));
        thiefS = runS + behind;
        PlaceThief(dt);

        // footsteps and the view
        if (runHop <= 0 && duck < .5f)
        {
            stride += runV * dt;
            if (stride > 2.1f) { stride = 0; if (caveSteps.Length > 0) PlayClip(caveSteps[Random.Range(0, caveSteps.Length)], .5f, Random.Range(.95f, 1.1f)); }
        }
        shake = Mathf.MoveTowards(shake, 0, dt * 1.8f);
        float bob = runHop > 0 || duck > .5f ? 0 : Mathf.Abs(Mathf.Sin(runS * 1.5f)) * .055f;
        float slope = Mathf.Atan2(FloorY(runS - 1) - FloorY(runS + 3), 4f) * Mathf.Rad2Deg;
        walker.Roll = runRoll + Mathf.Sin(Time.time * 47f) * 5f * shake;
        walker.Place(At(runS, runU, runHop + bob - duck * .66f), Quaternion.Euler(0, YawAt(runS + 4f), 0), 7f + slope - duck * 5f + Mathf.Sin(Time.time * 39f) * 3f * shake);
        eyes.fieldOfView = Mathf.Lerp(eyes.fieldOfView, baseFov + 11f + duck * 5f, dt * 3f);
        runLight.transform.position = At(runS + 2.5f, 0, 2.2f);
        runLight.intensity = Mathf.MoveTowards(runLight.intensity, InFrost(runS + 4f) ? 1.1f : 3.6f, dt * 8f); // (the ice is bright enough)

        // the HUD
        chaseHud.alpha = Mathf.MoveTowards(chaseHud.alpha, 1, dt * 4f);
        for (int i = 0; i < 3; i++) heartPips[i].color = i < hearts ? StageKit.Good : new Color(1, 1, 1, .18f);
        gapText.text = Loc.F("The thief is {0} m ahead", Mathf.Max(1, Mathf.RoundToInt(behind)));
        gapFill.sizeDelta = new Vector2(600 * Mathf.Clamp01(1 - (behind - 2f) / 20f), 10);

        foreach (var r in Rows)
        {
            float ahead = r.s - runS;
            if (ahead > 40 || ahead < -8) continue;
            PoseRow(r, ahead);
            if (r.what == Bar.Barrel && ahead < BarrelWakes && !r.sounded) { r.sounded = true; PlayClip("Undertunnels/BarrelRoll", .9f); }
            if (r.what == Bar.Icicle && ahead < IcicleFalls - 4.2f && !r.sounded)
            {
                r.sounded = true;
                PlayClip("Cave/Smash/Smash" + Random.Range(1, 5), .6f);
                foreach (var (_, t, _, _) in r.things) Dust(t.position, 14, new Color(.8f, .92f, 1f));
            }
            if (r.done) continue;
            if (r.what == Bar.Pit)
            {
                if (Mathf.Abs(ahead) < r.len / 2 - .3f && runHop <= 0) { scene = StartCoroutine(LostHim("WHOOPS!", "Straight down a pit... and the shadow got away.", true)); return; }
                if (ahead < -r.len / 2) r.done = true;
                continue;
            }
            if (Mathf.Abs(ahead) > .55f) { if (ahead < 0) r.done = true; continue; }
            int hit = -2;
            if (r.what == Bar.Beam) { if (duck < .55f) hit = -1; }
            else
                for (int l = 0; l < 3; l++)
                    if (r.Blocks(l) && Mathf.Abs(runU - LaneU(l)) < .72f && !(r.what is Bar.Low or Bar.Barrel && runHop > .42f)) hit = l;
            if (hit == -2 || hurtFor > 0) continue;
            r.done = true;
            Bump(r, hit);
            if (hearts <= 0) { scene = StartCoroutine(LostHim("HE GOT AWAY!", "One bump too many. The shadow melted into the dark.", false)); return; }
        }
        if (runS >= ChaseTo - 5f) scene = StartCoroutine(Catch());
    }

    private void ChangeLane(int way)
    {
        int to = Mathf.Clamp(lane + way, 0, 2);
        if (to == lane) { shake = Mathf.Max(shake, .15f); return; }
        lane = to;
        if (caveSteps.Length > 0) PlayClip(caveSteps[Random.Range(0, caveSteps.Length)], .35f, 1.25f);
    }

    private void Bump(Row r, int hitLane)
    {
        hearts--;
        hurtFor = .9f;
        shake = 1;
        runV *= .45f;
        farther = Mathf.Min(farther + 5.5f, 11f);
        PlayClip("Undertunnels/Stumble", 1f, Random.Range(.93f, 1.07f));
        // whatever it was goes flying, so you're not looking at the inside of it
        foreach (var (l, t, _, _) in r.things)
            if (l == hitLane && l >= 0)
            {
                Dust(t.position + Vector3.up * .5f, 34, r.what == Bar.Icicle || InFrost(r.s) ? new Color(.8f, .92f, 1f) : r.what == Bar.Low ? new Color(.2f, .2f, .22f) : new Color(.7f, .5f, .3f));
                t.gameObject.SetActive(false);
            }
    }

    // Puts the thief where he should be, taking the free lane past whatever's next, jumping what he must and ducking
    // under the beams.
    private void PlaceThief(float dt)
    {
        float hop = 0, down = 0;
        foreach (var r in Rows)
        {
            float d = r.s + (r.what == Bar.Barrel ? Mathf.Clamp((r.s - runS) / BarrelWakes, -1.2f, 1) * BarrelRest : 0) - thiefS;
            if (d < -4 || d > 9) continue;
            if (r.what == Bar.Pit || r.lanes == 7 && r.what is Bar.Low or Bar.Barrel) { float k = d / 3.4f; if (Mathf.Abs(k) < 1) hop = 1.15f * (1 - k * k); }
            else if (r.what == Bar.Beam) down = Mathf.Max(down, Mathf.Clamp01(2.8f - Mathf.Abs(d)));
            else if (d > -1 && r.Blocks(thiefLane))
                thiefLane = !r.Blocks(1) ? 1 : !r.Blocks(0) ? 0 : 2;
        }
        thiefU = Mathf.Lerp(thiefU, LaneU(thiefLane), 1 - Mathf.Exp(-8f * dt));
        thief.Run = 1;
        thief.Air = Mathf.Clamp01(hop * 1.4f);
        thief.Crouch = down;
        thief.transform.SetPositionAndRotation(At(thiefS, thiefU, hop), Quaternion.Euler(0, YawAt(thiefS + 1f), 0));
        CarryShard();
    }

    private IEnumerator LostHim(string heading, string why, bool fell)
    {
        chasing = false;
        Busy = true;
        var p = walker.transform.position;
        var rot = walker.transform.rotation;
        float pitch = walker.Pitch;
        if (fell) PlayClip("Cave/Fall", .8f);
        for (float t = 0; t < .7f; t += Time.deltaTime)
        {
            thiefS += 9f * Time.deltaTime;
            PlaceThief(Time.deltaTime);
            if (fell) p += Forward(runS) * (4f * Time.deltaTime);
            walker.Roll = Mathf.Sin(t * 50f) * 6f * (1 - t / .7f);
            walker.Place(fell ? p + Vector3.down * (9f * t * t) : p + Vector3.down * Mathf.Min(.5f, t * 1.5f), rot, Mathf.Lerp(pitch, fell ? 45f : 14f, t / .7f));
            yield return null;
        }
        walker.Roll = 0;
        float from = halfWayMark;
        yield return wipe.Run(heading, why, default, null, () =>
        {
            chaseHud.alpha = 0;
            eyes.fieldOfView = baseFov;
            ResetRows(from);
            walker.Place(At(from, 0), Quaternion.Euler(0, YawAt(from), 0), 6f);
            thiefS = from + 7;
            thiefU = 0;
            runS = from;
            PlaceThief(0);
        });
        yield return StartRun(from);
    }

    // ---------- caught ----------

    private IEnumerator Catch()
    {
        chasing = false;
        Busy = true;
        caption.Hide();
        float yaw = YawAt(ChaseTo + 4);
        // a flying leap...
        float s0 = runS, t0 = thiefS, u0 = runU, tu = thiefU, pitch = walker.Pitch, hop0 = runHop, fov = eyes.fieldOfView;
        thief.Air = thief.Crouch = 0;
        for (float t = 0; t < 1; t += Time.deltaTime / .5f)
        {
            thiefS = Mathf.Lerp(t0, ChaseTo + 1.6f, t);
            thiefU = Mathf.Lerp(tu, 0, t);
            thief.transform.SetPositionAndRotation(At(thiefS, thiefU), Quaternion.Euler(0, YawAt(thiefS), 0));
            CarryShard();
            walker.Roll = Mathf.Lerp(walker.Roll, -9f, t);
            walker.Place(At(Mathf.Lerp(s0, ChaseTo + .4f, t), Mathf.Lerp(u0, 0, t), Mathf.Lerp(hop0, 0, t) + Mathf.Sin(t * Mathf.PI) * .55f), Quaternion.Euler(0, yaw, 0), Mathf.Lerp(pitch, 12f, t));
            chaseHud.alpha = 1 - t;
            yield return null;
        }
        chaseHud.alpha = 0;
        chaseMixTo = 0;
        PlayClip("Undertunnels/Stumble", 1f, .85f);
        PlayClip("Cave/Hurt", .4f, 1.3f);
        Dust(At(ChaseTo + 1.6f, 0), 60, new Color(.8f, .72f, .6f));
        rubble.SetActive(true);
        PlayClip(caveInClip, .9f);
        // ...and over and over you both go; the shard skitters off across the floor
        var hand = thief.Hand;
        var shardRest = At(ChaseTo + 5.6f, 1.15f, .32f);
        var lie = At(ChaseTo + 6.2f, -.5f);
        var me = At(ChaseTo + 1.6f, 0);
        thief.HoldUp = 0;
        thief.Run = 0;
        for (float t = 0; t < 1; t += Time.deltaTime / .95f)
        {
            float e = 1 - (1 - t) * (1 - t);
            thief.transform.SetPositionAndRotation(Vector3.Lerp(At(ChaseTo + 1.6f, 0), lie, e) + Vector3.up * (Mathf.Abs(Mathf.Sin(t * Mathf.PI * 2)) * .35f * (1 - t)), Quaternion.Euler(0, yaw, 0));
            thief.Tumble(e * 2);
            shardMine.Model.position = Vector3.Lerp(hand, shardRest, e) + Vector3.up * (Mathf.Abs(Mathf.Sin(t * Mathf.PI * 2.5f)) * .5f * (1 - t));
            shardMine.Model.Rotate(0, 500 * (1 - t) * Time.deltaTime, 0, Space.World);
            walker.Roll = Mathf.Lerp(-9f, 0, e) + Mathf.Sin(t * 40f) * 6f * (1 - t);
            walker.Place(Vector3.Lerp(At(ChaseTo + .4f, 0), me, e) + Vector3.down * (.85f * Mathf.Sin(Mathf.Min(1, t * 3) * Mathf.PI / 2)), Quaternion.Euler(0, yaw, 0), Mathf.Lerp(12f, -4f, e));
            eyes.fieldOfView = Mathf.Lerp(fov, baseFov, e);
            yield return null;
        }
        thief.Tumble(0);
        thief.Crouch = 0;
        thief.Sorry = 1;
        eyes.fieldOfView = baseFov;
        walker.Roll = 0;
        runLight.transform.position = At(ChaseTo + 3.5f, 1.2f, 2.6f);
        // back on your feet, with the shadow standing there, its back to you
        for (float t = 0; t < 1; t += Time.deltaTime / 1.1f)
        {
            LookAt(me + Vector3.down * (.85f * (1 - Mathf.SmoothStep(0, 1, t))), lie + Vector3.up * 1.05f, 5f);
            runLight.intensity = Mathf.Lerp(5f, 2.2f, t);
            yield return null;
        }
        yield return new WaitForSeconds(.7f);
        // it turns round, slowly: still nothing to see in there but the eyes
        var r0 = Quaternion.Euler(0, yaw, 0);
        var r1 = Quaternion.LookRotation(Flat(me - lie));
        for (float t = 0; t < 1; t += Time.deltaTime / 1.7f)
        {
            float e = Mathf.SmoothStep(0, 1, t);
            thief.transform.rotation = Quaternion.Slerp(r0, r1, e);
            thief.Sorry = 1 - e;
            LookAt(me, lie + Vector3.up * 1.2f, 4f);
            eyes.fieldOfView = Mathf.Lerp(baseFov, baseFov * .62f, e);
            yield return null;
        }
        yield return new WaitForSeconds(.35f);
        // up go its hands, and back goes the hood
        for (float t = 0; t < 1; t += Time.deltaTime / .7f) { thief.Unhood = Mathf.SmoothStep(0, 1, t); yield return null; }
        PlayClip("Undertunnels/HoodReveal", 1f);
        thief.Mask(false);
        revealLight.transform.position = lie + r1 * new Vector3(.7f, 1.75f, 1.5f);
        for (float t = 0; t < 1; t += Time.deltaTime / .8f)
        {
            thief.Unhood = 1 - Mathf.SmoothStep(0, 1, t);
            revealLight.intensity = 2.6f * Mathf.SmoothStep(0, 1, t);
            LookAt(me, lie + Vector3.up * 1.2f, 4f);
            yield return null;
        }
        thief.Unhood = 0;
        yield return new WaitForSeconds(1.3f);
        yield return elfTalk.Say("Santa told me not to hand it over.");
        yield return elfTalk.Close();
        // he can't look at you; he steps aside, and the shard's yours after all
        var side = At(ElfS, ElfU);
        for (float t = 0; t < 1; t += Time.deltaTime / 1.5f)
        {
            float e = Mathf.SmoothStep(0, 1, t);
            thief.Run = .3f * Mathf.Sin(t * Mathf.PI);
            thief.Speed = 4f;
            thief.Sorry = e;
            thief.transform.position = Vector3.Lerp(lie, side, e);
            thief.transform.rotation = Quaternion.Slerp(r1, Quaternion.LookRotation(Flat(side - lie)), Mathf.Sin(t * Mathf.PI));
            eyes.fieldOfView = Mathf.Lerp(baseFov * .62f, baseFov, e);
            revealLight.intensity = 2.6f * (1 - e);
            runLight.intensity = 2.2f * (1 - e);
            LookAt(me, Vector3.Lerp(lie + Vector3.up * 1.2f, shardRest, e), 5f);
            yield return null;
        }
        thief.Run = 0;
        thief.Speed = 9f;
        StandAside();
        runLight.intensity = revealLight.intensity = 0;
        eyes.fieldOfView = baseFov;
        PlayClip("PenguinPost/Golden", .5f);
        PlayClip("Gate/KeyRestored", .8f);
        GameProgress.Reach(Milestone.EighthShard, Spawn(Milestone.EighthShard), SpawnYaw(Milestone.EighthShard));
        yield return shardMine.Take(eyes);
        caption.Show("THE EIGHTH SHARD!", "Not G. at all: one of Santa's own elves. What is Santa hiding? The old lift is just ahead.", 6f);
        walker.enabled = true;
        Busy = false;
        scene = null;
    }

    // ---------- music ----------

    private float chaseMixTo;

    private void StartChaseMusic()
    {
        chaseMixTo = 1;
        if (chaseMusic.clip != null && !chaseMusic.isPlaying) { chaseMusic.time = 0; chaseMusic.Play(); }
    }

    private void AnimateChase()
    {
        if (chaseMusic == null) return;
        if (!chasing && !Busy) chaseMixTo = 0; // (loaded away from it)
        chaseMix = Mathf.MoveTowards(chaseMix, chaseMixTo, Time.unscaledDeltaTime / (chaseMixTo > 0 ? .5f : 1.4f));
        chaseMusic.volume = chaseMix * .55f * WorkshopTitleMenu.MusicVolume * (Time.timeScale == 0 ? .3f : 1f);
        if (chaseMix <= 0 && chaseMusic.isPlaying) chaseMusic.Stop();
    }
}
