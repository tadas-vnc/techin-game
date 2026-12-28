using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Penguin Post: straight through G.'s open gate at the top of Twinkle Glade. Four penguins stand in the gap of the
// little clearing's north fence, the fifth star shard glowing in the pen behind them. G. flew them up from the South
// Pole and promised them presents for the job (Santa has never once brought the South Pole a present, they'll tell
// you, not in fifty years), then left the presents on a high bank across Tinsel Creek, out of the clearing's side
// gate to the east. Hop the creek (ice blocks, two logs, a stair of gift boxes, a ferrying floe and candy-cane
// posts), pick the presents up and bring them back. G. hexed them: the longer they're carried the heavier they get,
// so the walk slows and slows, and if it stops altogether it's back to the stash (a checkpoint) to try again. Fall in
// the creek and it's back to the side gate, or to the stash with the presents. Squeeze past the penguins without
// any and they mob you all the way back to the gate.
internal sealed class PenguinPost : MonoBehaviour
{
    // ---------- the layout ----------

    private const float GateZ = 89.55f;                                    // Twinkle Glade's gate (at x -99.5)
    private const float PostW = -110.9f, PostE = -88.1f, PostN = 97f;      // the clearing behind it
    private const float GapW = -101.5f, GapE = -97.5f;                     // the penguins' gap in its north fence
    private const float PenW = -104f, PenE = -95f, PenN = 103.5f;          // the pen behind them
    private const float DockS = 91.6f, DockN = 95f, DockTip = -84.6f;      // the side gate's jetty, out over the creek
    private static readonly Rect Creek = Rect.MinMaxRect(-85f, 87.5f, -37.6f, 100.5f);
    private const float CreekCorner = 3f, Falloff = 1.6f, Deep = 2.4f, Lip = .6f, LipFade = 1.6f;
    private const float LedgeW = -38.2f, LedgeE = -30.5f, LedgeS = 89f, LedgeN = 98.5f; // G.'s stash on its high bank
    private const float Water = .8f;
    private const float LedgeTop = Water + 2.2f;

    public static readonly Vector2 EntryXZ = new(-99.5f, 91.2f);
    private static readonly Vector2 GapXZ = new(-99.5f, 96.6f);
    private static readonly Vector2 ShardXZ = new(-99.5f, 100.6f);
    private static readonly Vector2 DockXZ = new(-86.8f, 93.3f);         // a fall on the way out comes back here
    private static readonly Vector2 PileXZ = new(-33.2f, 93.8f);
    private static readonly Vector2 StashXZ = new(-35.9f, 93.8f);        // the checkpoint, a few steps from the pile
    private static readonly Vector2 FlagXZ = new(-37.3f, 97.7f);

    private static readonly Vector2[] Home = { new(-101f, 96.55f), new(-100f, 96.45f), new(-99f, 96.45f), new(-98f, 96.55f) };
    private static readonly Vector2[] Aside = { new(-103.3f, 95.5f), new(-102.4f, 94.7f), new(-96.6f, 94.7f), new(-95.7f, 95.5f) };
    private static readonly Color[] Scarf = { new(.85f, .2f, .2f), new(.25f, .6f, .35f), new(.95f, .76f, .3f), new(.3f, .5f, .85f) };
    private static readonly Color[] Wrap = { new(.82f, .18f, .2f), new(.2f, .55f, .32f), new(.22f, .42f, .78f), new(.93f, .74f, .26f), new(.62f, .3f, .7f) };

    // ---------- the presents: heavier the longer they're held ----------

    // Walking (and sprinting) speed while carrying, t seconds after picking them up: heavy from the start, then
    // dropping away faster and faster. Stopping dead (below StopAt) sends you back to the stash. A quick trip back
    // takes ~17 s, an average one ~26 s (arriving at about 60% speed), a sloppy one runs out at ~42 s.
    private const float LoadStart = .9f, LoadTime = 45f, StopAt = .12f;
    public static float Load(float t) => Mathf.Max(0, LoadStart * (1 - (t / LoadTime) * (t / LoadTime)));

    // The ferry floe glides to and fro between the gift boxes and the last ice block, resting at each end.
    private static readonly Vector2 FerryFrom = new(-52.4f, 93.4f), FerryTo = new(-49f, 93.4f);
    private const float FerryPause = .9f, FerryTravel = 2.2f;

    public static PenguinPost Instance { get; private set; }
    public static bool Busy { get; private set; }
    public bool Carrying { get; private set; }

    public static bool InPost(Vector3 p) => p.x > PostW - .2f && p.x < PostE + .2f && p.z > GateZ - .15f && p.z < PostN + .2f && p.y > -3f && p.y < 25f;
    public static bool OnDock(Vector3 p) => p.x > PostE - .3f && p.x < DockTip + .3f && p.z > DockS - .2f && p.z < DockN + .2f && p.y > -3f && p.y < 25f;
    public static bool OverCreek(Vector3 p) => p.x > Creek.xMin - .3f && p.x < Creek.xMax + .3f && p.z > Creek.yMin - .3f && p.z < Creek.yMax + .3f && p.y > -3f && p.y < 25f;
    public static bool OnLedge(Vector3 p) => p.x > LedgeW - .3f && p.x < LedgeE + .3f && p.z > LedgeS - .3f && p.z < LedgeN + .3f && p.y > Water && p.y < 25f;
    public static bool InPen(Vector3 p) => p.x > PenW - .2f && p.x < PenE + .2f && p.z > PostN - .3f && p.z < PenN + .2f && p.y > -3f && p.y < 25f;

    // Anywhere round here that isn't one of those is off limits (a stale save, or a wild jump over a fence).
    private static bool Nearby(Vector3 p) => p.y > -3f && p.y < 25f &&
        (p.x > PostW - .2f && p.x < PostE && p.z > GateZ + .2f && p.z < PenN + 3f ||
         p.x > PostE && p.x < LedgeE + 3f && p.z > Creek.yMin - 3f && p.z < Creek.yMax + 3f);

    private sealed class Penguin
    {
        public Transform root, body, flipL, flipR;
        public Vector3 at;
        public float facing, phase, flap, hop;
    }

    private WorkshopWalker walker;
    private Camera eyes;
    private Font font;
    private WorkshopTutorial tutorial;
    private StageCaption caption;
    private ScreenWipe wipe;
    private Material puff;
    private DialogueBox talk;
    private StarShard shard;
    private readonly List<Penguin> flock = new();
    private Transform gifts;            // the presents set down in front of the penguins once delivered
    private Transform flagCloth;
    private Transform ferry;
    private Collider ferryCollider;
    private bool onFerry;
    private float clock;
    private Coroutine scene;
    private float carryTime;
    private Transform held;
    private CanvasGroup loadBar;
    private Image loadFill;
    private Text loadText;
    private readonly List<AudioSource> lapping = new();
    private AudioClip splashClip, landClip;

    public static PenguinPost Begin(WorkshopWalker walker, Camera eyes, Font font, WorkshopTutorial tutorial)
    {
        var post = new GameObject("Penguin Post Logic").AddComponent<PenguinPost>();
        post.walker = walker;
        post.eyes = eyes;
        post.font = font;
        post.tutorial = tutorial;
        Instance = post;
        post.Build();
        post.Restore();
        return post;
    }

    public void Restore()
    {
        if (scene != null) StopCoroutine(scene);
        scene = null;
        StopAllCoroutines();
        talk.Clear();
        caption.Hide();
        Busy = false;
        if (Carrying) walker.SpeedMultiplier = 1;
        Carrying = false;
        carryTime = 0;
        bool given = GameProgress.Has(Milestone.PresentsGiven);
        for (int i = 0; i < flock.Count; i++)
        {
            flock[i].hop = 0;
            if (given) Stand(flock[i], Aside[i], AsideFacing(i));
            else Stand(flock[i], Home[i], 180f);
        }
        gifts.gameObject.SetActive(given);
        RaiseFlag(GameProgress.Has(Milestone.PresentsFound) ? 1 : 0);
        shard.Restore(GameProgress.Has(Milestone.FifthShard));
    }

    // ---------- building ----------

    private void Build()
    {
        puff = Resources.Load<Material>("Materials/PowderPuff");
        caption = StageCaption.Create(transform, font);
        wipe = ScreenWipe.Create(transform, font);
        splashClip = Resources.Load<AudioClip>("Shatterwater/Splash");
        landClip = Resources.Load<AudioClip>("Shatterwater/FloeLand");
        SnowBanks.ClearSpruces(Rect.MinMaxRect(-112.5f, 88.5f, -86.5f, 106f), "Penguin Post");
        SnowBanks.ClearSpruces(Rect.MinMaxRect(-89.5f, 80.5f, -27f, 107.5f), "Tinsel Creek"); // (wide: a spruce just off the bank hangs over the water)
        Carve();
        BuildWater();
        BuildPost();
        BuildCreek();
        BuildStash();
        BuildHud();
        for (int i = 0; i < Home.Length; i++) flock.Add(MakePenguin(i));
        shard = StarShard.Create(transform, "Star shard 5", new Vector3(ShardXZ.x, StageKit.Ground(ShardXZ.x, ShardXZ.y) + 1.15f, ShardXZ.y), puff);
        talk = DialogueBox.Create(transform, font, "PENGUINS", new Color(.08f, .12f, .2f), new Color(.6f, .8f, 1f), new Color(.2f, .35f, .55f),
            DialogueBox.MakeBlip("Penguin voice", 560, .35f), .9f, .07f, .35f);
    }

    private readonly Dictionary<(string, Color, float), Material> paints = new();

    private Material Paint(string name, Color c, float spec = -1)
    {
        if (paints.TryGetValue((name, c, spec), out var m)) return m;
        m = StageKit.Toon(name, c);
        if (spec >= 0 && m.HasProperty("_Spec")) m.SetFloat("_Spec", spec);
        return paints[(name, c, spec)] = m;
    }

    // A fence you can see, with an invisible wall just inside it (towards `inside`) so you can't walk into the rails.
    private void Side(Vector2 a, Vector2 b, Vector2 inside, Material wood)
    {
        StageKit.Fence(transform, a, b, wood);
        Wall(a, b, inside);
    }

    private void Wall(Vector2 a, Vector2 b, Vector2 inside, float offset = .35f)
    {
        var along = (b - a).normalized;
        var n = new Vector2(-along.y, along.x);
        if (Vector2.Dot(inside - a, n) < 0) n = -n;
        StageKit.Wall(transform, "Penguin Post wall", a + n * offset, b + n * offset);
    }

    private void BuildPost()
    {
        var wood = Paint("Post fence", new Color(.47f, .3f, .17f));
        var inPost = new Vector2(-99.5f, 93f);
        var inPen = new Vector2(-99.5f, 100f);
        // the clearing: the glade's back fence (with the gate) is its south side
        Side(new Vector2(PostW, GateZ), new Vector2(PostW, PostN), inPost, wood);
        Side(new Vector2(PostW, PostN), new Vector2(GapW, PostN), inPost, wood);
        Side(new Vector2(GapE, PostN), new Vector2(PostE, PostN), inPost, wood);
        StageKit.Fence(transform, new Vector2(PostE, PostN), new Vector2(PostE, DockN), wood);
        StageKit.Fence(transform, new Vector2(PostE, DockS), new Vector2(PostE, GateZ), wood);
        Wall(new Vector2(PostE, PostN), new Vector2(PostE, DockN - .35f), inPost);   // (overlapping the jetty's walls,
        Wall(new Vector2(PostE, DockS + .35f), new Vector2(PostE, GateZ), inPost);   //  so the corners are closed)
        // the pen behind the penguins
        Side(new Vector2(PenW, PostN), new Vector2(PenW, PenN), inPen, wood);
        Side(new Vector2(PenW, PenN), new Vector2(PenE, PenN), inPen, wood);
        Side(new Vector2(PenE, PenN), new Vector2(PenE, PostN), inPen, wood);
        // ... and the pen's side of the clearing fence, either side of the gap
        Wall(new Vector2(PenW, PostN), new Vector2(GapW, PostN), inPen);
        Wall(new Vector2(GapE, PostN), new Vector2(PenE, PostN), inPen);

        // a board over the gap
        float g = StageKit.Ground(GapXZ.x, PostN);
        var board = Paint("Post sign", new Color(.42f, .26f, .14f));
        foreach (float x in new[] { GapW, GapE }) StageKit.Box(transform, "Gap post", new Vector3(x, g + 1.3f, PostN), new Vector3(.2f, 2.8f, .2f), board);
        StageKit.Box(transform, "Gap board", new Vector3(GapXZ.x, g + 2.55f, PostN - .15f), new Vector3(4.6f, .5f, .1f), Paint("Post paint", new Color(.2f, .35f, .55f)));
        StageKit.Sign(transform, font, "PENGUIN POST  ·  NO PRESENTS, NO PASSAGE", new Vector3(GapXZ.x, g + 2.55f, PostN - .22f), Vector3.back, 4.3f, .45f, 30, StageKit.Cream);

        // the side gate out to the creek, with its own board
        float d = StageKit.Ground(PostE, (DockS + DockN) / 2);
        foreach (float z in new[] { DockS, DockN }) StageKit.Box(transform, "Side gate post", new Vector3(PostE, d + 1.3f, z), new Vector3(.2f, 2.8f, .2f), board);
        StageKit.Box(transform, "Side gate board", new Vector3(PostE - .15f, d + 2.55f, (DockS + DockN) / 2), new Vector3(.1f, .5f, 3.8f), Paint("Creek paint", new Color(.55f, .16f, .16f)));
        StageKit.Sign(transform, font, "TINSEL CREEK  ·  G.'S PRESENTS", new Vector3(PostE - .22f, d + 2.55f, (DockS + DockN) / 2), Vector3.left, 3.5f, .45f, 30, StageKit.Cream);

        // the penguins' igloo
        var snow = Paint("Igloo snow", new Color(.93f, .96f, 1f));
        float iy = StageKit.Ground(-106.6f, 93.4f);
        StageKit.Prim(PrimitiveType.Sphere, transform, "Igloo", new Vector3(-106.6f, iy - .2f, 93.4f), new Vector3(3.2f, 2.6f, 3.2f), snow, Quaternion.identity);
        StageKit.Prim(PrimitiveType.Cylinder, transform, "Igloo door", new Vector3(-105.1f, iy + .25f, 93.4f), new Vector3(.95f, .55f, .95f), snow, Quaternion.Euler(0, 0, 90));
        StageKit.Prim(PrimitiveType.Sphere, transform, "Igloo doorway", new Vector3(-104.62f, iy + .25f, 93.4f), new Vector3(.12f, .75f, .62f), Paint("Igloo dark", new Color(.08f, .1f, .16f)), Quaternion.identity);
        var block = new GameObject("Igloo (solid)").AddComponent<BoxCollider>();
        block.transform.SetParent(transform, false);
        block.transform.position = new Vector3(-106.4f, iy + .6f, 93.4f);
        block.size = new Vector3(3.4f, 1.6f, 2.6f);

        // the presents the penguins get, hidden until then
        gifts = new GameObject("Penguins' presents").transform;
        gifts.SetParent(transform, false);
        for (int i = 0; i < 5; i++)
        {
            var at = new Vector2(i < 3 ? -103.6f + i * .55f : -96.9f + (i - 3) * .7f, 94f - (i % 2) * .45f);
            float s = .32f + (i % 3) * .06f;
            Gift(gifts, new Vector3(at.x, StageKit.Ground(at.x, at.y) + s / 2, at.y), s, Wrap[i % Wrap.Length], i * 23f);
        }
    }

    // A wrapped present: a box with a ribbon round it both ways and a bow on top.
    private void Gift(Transform parent, Vector3 at, float size, Color color, float yaw, float tall = -1)
    {
        if (tall < 0) tall = size;
        var box = StageKit.Box(parent, "Present", at, new Vector3(size, tall, size), Paint("Present " + color, color), yaw);
        var ribbon = Paint("Ribbon", new Color(.97f, .86f, .45f));
        StageKit.Part(PrimitiveType.Cube, box, "Ribbon", Vector3.zero, new Vector3(.18f, 1.02f, 1.02f), ribbon);
        StageKit.Part(PrimitiveType.Cube, box, "Ribbon", Vector3.zero, new Vector3(1.02f, 1.02f, .18f), ribbon);
        foreach (float side in new[] { -1f, 1f })
            StageKit.Part(PrimitiveType.Sphere, box, "Bow", new Vector3(side * .13f, .5f + .08f * size / tall, 0), new Vector3(.26f, .16f * size / tall, .2f), ribbon, new Vector3(0, 0, side * 25f));
    }

    // ---------- Tinsel Creek ----------

    private void BuildCreek()
    {
        var wood = Paint("Creek fence", new Color(.47f, .3f, .17f));
        var plank = Paint("Jetty planks", new Color(.55f, .37f, .21f));
        var inDock = new Vector2(-86f, 93.3f);
        // the jetty: from the side gate out over the water
        float dockTop = Mathf.Max(StageKit.Ground(DockXZ.x, DockXZ.y), Water + .7f) + .12f;
        var jetty = StageKit.Box(transform, "Jetty", new Vector3((PostE + DockTip) / 2, (dockTop + Water - 3f) / 2, (DockS + DockN) / 2),
            new Vector3(DockTip - PostE, dockTop - (Water - 3f), DockN - DockS - .1f), plank, 0, true);
        for (float x = PostE + .25f; x < DockTip; x += .5f)
            StageKit.Box(jetty.parent, "Plank seam", new Vector3(x, dockTop + .004f, (DockS + DockN) / 2), new Vector3(.03f, .01f, DockN - DockS - .2f), Paint("Plank seam", new Color(.36f, .23f, .12f)));
        StageKit.Fence(transform, new Vector2(PostE, DockS), new Vector2(DockTip, DockS), wood);
        StageKit.Fence(transform, new Vector2(PostE, DockN), new Vector2(DockTip, DockN), wood);
        Wall(new Vector2(PostE - .35f, DockS), new Vector2(DockTip, DockS), inDock);
        Wall(new Vector2(PostE - .35f, DockN), new Vector2(DockTip, DockN), inDock);

        // fenced all round on the banks, with walls on the waterline so a leap can only land in the water
        StageKit.Fence(transform, new Vector2(Creek.xMin, DockS), new Vector2(Creek.xMin, Creek.yMin - .4f), wood);
        StageKit.Fence(transform, new Vector2(Creek.xMin, Creek.yMin - .4f), new Vector2(LedgeE + .4f, Creek.yMin - .4f), wood);
        StageKit.Fence(transform, new Vector2(Creek.xMin, DockN), new Vector2(Creek.xMin, Creek.yMax + .4f), wood);
        StageKit.Fence(transform, new Vector2(Creek.xMin, Creek.yMax + .4f), new Vector2(LedgeE + .4f, Creek.yMax + .4f), wood);
        StageKit.Fence(transform, new Vector2(LedgeE + .4f, Creek.yMin - .4f), new Vector2(LedgeE + .4f, Creek.yMax + .4f), wood);
        var mid = Creek.center;
        Wall(new Vector2(Creek.xMin, Creek.yMin), new Vector2(LedgeE, Creek.yMin), mid, .1f);
        Wall(new Vector2(Creek.xMin, Creek.yMax), new Vector2(LedgeE, Creek.yMax), mid, .1f);
        Wall(new Vector2(Creek.xMin + .2f, Creek.yMin), new Vector2(Creek.xMin + .2f, DockS + .35f), mid, 0);
        Wall(new Vector2(Creek.xMin + .2f, DockN - .35f), new Vector2(Creek.xMin + .2f, Creek.yMax), mid, 0);

        var ice = Paint("Creek ice", new Color(.56f, .79f, .9f), .5f);
        var cap = Paint("Snow cap", new Color(.96f, .98f, 1f));
        var bark = Paint("Log bark", new Color(.4f, .25f, .14f));
        var heart = Paint("Log end", new Color(.78f, .6f, .38f));
        var red = Paint("Candy red", new Color(.86f, .14f, .16f));
        var white = Paint("Candy white", new Color(.97f, .96f, .93f));

        // ice blocks
        Block(new Vector2(-83f, 93.4f), .95f, .75f, ice, cap);
        Block(new Vector2(-80.7f, 94.4f), .9f, .75f, ice, cap);
        Block(new Vector2(-78.4f, 93.2f), .85f, .8f, ice, cap);
        Block(new Vector2(-76f, 94.2f), .85f, .85f, ice, cap);
        // two logs
        Log(new Vector2(-74.4f, 94.2f), new Vector2(-69.4f, 95.2f), .55f, .95f, bark, heart);
        Log(new Vector2(-68.2f, 95.4f), new Vector2(-63.8f, 93.2f), .5f, 1.05f, bark, heart);
        // a stair of gift boxes, up and down again
        Tower(new Vector2(-62.5f, 93f), 1.3f, 1.35f, 0);
        Tower(new Vector2(-60.6f, 92.4f), 1.2f, 1.75f, 1);
        Tower(new Vector2(-58.6f, 93.1f), 1.1f, 2.15f, 2);
        Tower(new Vector2(-56.5f, 93.9f), 1.1f, 1.75f, 3);
        Tower(new Vector2(-54.5f, 93.3f), 1.2f, 1.35f, 4);
        // the ferry, then a last ice block
        ferry = Block(FerryFrom, 1f, .95f, ice, cap, "Ferry floe").transform;
        ferryCollider = ferry.GetComponent<MeshCollider>(); // (not the capsule the primitive came with: that one is on its way out)
        StageKit.Part(PrimitiveType.Cylinder, ferry, "Ferry stripe", new Vector3(0, .25f, 0), new Vector3(1.03f, .06f, 1.03f), red);
        Block(new Vector2(-46.5f, 93.6f), .95f, .95f, ice, cap);
        // candy-cane posts up to the stash
        Cane(new Vector2(-44.6f, 94.1f), .8f, 1.2f, red, white);
        Cane(new Vector2(-42.9f, 93.1f), .8f, 1.5f, red, white);
        Cane(new Vector2(-41.2f, 94.1f), .8f, 1.8f, red, white);
        Cane(new Vector2(-39.5f, 93.1f), .8f, 2.05f, red, white);

        // a few loose chunks of ice for company
        var rng = new System.Random(1225);
        for (int i = 0; i < 9; i++)
        {
            var at = new Vector2(Mathf.Lerp(Creek.xMin + 2, Creek.xMax - 2, (float)rng.NextDouble()), rng.NextDouble() < .5 ? Creek.yMin + 1.3f + (float)rng.NextDouble() * 1.5f : Creek.yMax - 1.3f - (float)rng.NextDouble() * 1.5f);
            float r = .3f + (float)rng.NextDouble() * .35f;
            StageKit.Prim(PrimitiveType.Cylinder, transform, "Ice chunk", new Vector3(at.x, Water + .02f, at.y), new Vector3(r * 2, .08f, r * 1.6f), ice, Quaternion.Euler(0, rng.Next(0, 180), 0));
        }

        // the creek's burble, only heard close by
        foreach (float x in new[] { -74f, -50f })
        {
            var s = new GameObject("Creek water").AddComponent<AudioSource>();
            s.transform.SetParent(transform, false);
            s.transform.position = new Vector3(x, Water + .3f, Creek.center.y);
            s.clip = Resources.Load<AudioClip>("Shatterwater/WaterLoop");
            s.loop = true;
            s.spatialBlend = 1;
            s.rolloffMode = AudioRolloffMode.Linear;
            s.minDistance = 4;
            s.maxDistance = 20;
            s.dopplerLevel = 0;
            lapping.Add(s);
        }
    }

    // Something standing up out of the water, top at Water + top.
    private static float Bottom => Water - Deep - .4f;

    private GameObject Block(Vector2 xz, float r, float top, Material ice, Material cap, string name = "Ice block")
    {
        float y0 = Bottom, y1 = Water + top;
        var t = StageKit.Prim(PrimitiveType.Cylinder, transform, name, new Vector3(xz.x, (y0 + y1) / 2, xz.y), new Vector3(r * 2, (y1 - y0) / 2, r * 2), ice, Quaternion.identity);
        Solid(t);
        float h = y1 - y0; // a cap .065 thick, its top just above the block's
        StageKit.Part(PrimitiveType.Cylinder, t, "Snow cap", new Vector3(0, 1f - .055f / h, 0), new Vector3(1.04f, .065f / h, 1.04f), cap);
        return t.gameObject;
    }

    private void Log(Vector2 a, Vector2 b, float dia, float top, Material bark, Material heart)
    {
        var from = new Vector3(a.x, Water + top - dia / 2, a.y);
        var to = new Vector3(b.x, Water + top - dia / 2, b.y);
        var mid = (from + to) / 2;
        var along = to - from;
        var turn = Quaternion.LookRotation(along) * Quaternion.Euler(90, 0, 0);
        var log = StageKit.Prim(PrimitiveType.Cylinder, transform, "Log", mid, new Vector3(dia, along.magnitude / 2, dia), bark, turn);
        foreach (float end in new[] { -1f, 1f })
            StageKit.Part(PrimitiveType.Cylinder, log, "Log end", new Vector3(0, end * 1.001f, 0), new Vector3(.86f, .004f, .86f), heart);
        // stumps holding it up out of the water
        foreach (float k in new[] { .12f, .88f })
        {
            var p = Vector3.Lerp(from, to, k);
            StageKit.Box(transform, "Log prop", new Vector3(p.x, (Bottom + p.y) / 2, p.z), new Vector3(.3f, p.y - Bottom, .3f), bark, Random.Range(0f, 90f));
        }
        // a flat top to walk on (a round one would roll you off)
        var walk = new GameObject("Log (walkable)").AddComponent<BoxCollider>();
        walk.transform.SetParent(transform, false);
        walk.transform.SetPositionAndRotation(mid, Quaternion.LookRotation(along));
        walk.size = new Vector3(dia * .85f, dia, along.magnitude + .1f);
    }

    // A stack of gift boxes standing in the water, its top box `w` across.
    private void Tower(Vector2 xz, float w, float top, int seed)
    {
        float y0 = Bottom, y1 = Water + top;
        var hit = new GameObject("Gift tower (solid)").AddComponent<BoxCollider>();
        hit.transform.SetParent(transform, false);
        hit.transform.position = new Vector3(xz.x, (y0 + y1) / 2, xz.y);
        hit.size = new Vector3(w, y1 - y0, w);
        // below the waterline it's just a box; above it, boxes stacked a little askew
        StageKit.Box(transform, "Gift tower base", new Vector3(xz.x, (y0 + Water + .05f) / 2, xz.y), new Vector3(w * .96f, Water + .05f - y0, w * .96f), Paint("Present " + Wrap[seed % Wrap.Length], Wrap[seed % Wrap.Length]));
        float y = Water, left = y1 - Water;
        int n = Mathf.Max(1, Mathf.RoundToInt(left / .6f));
        for (int i = 0; i < n; i++)
        {
            float h = left / n;
            Gift(transform, new Vector3(xz.x, y + h / 2, xz.y), w * (i == n - 1 ? 1f : .97f), Wrap[(seed + i + 1) % Wrap.Length], (seed * 17 + i * 11) % 9 - 4, h);
            y += h;
        }
    }

    private void Cane(Vector2 xz, float dia, float top, Material red, Material white)
    {
        float y0 = Bottom, y1 = Water + top;
        var t = StageKit.Prim(PrimitiveType.Cylinder, transform, "Candy-cane post", new Vector3(xz.x, (y0 + y1) / 2, xz.y), new Vector3(dia, (y1 - y0) / 2, dia), white, Quaternion.identity);
        Solid(t);
        for (float y = Water - .2f; y < y1 - .2f; y += .36f)
            StageKit.Prim(PrimitiveType.Cylinder, transform, "Stripe", new Vector3(xz.x, y, xz.y), new Vector3(dia * 1.02f, .035f, dia * 1.02f), red, Quaternion.Euler(14, 0, 0));
    }

    // Collision the shape of the cylinder (a primitive cylinder only comes with a capsule).
    private static void Solid(Transform t)
    {
        var col = t.gameObject.AddComponent<MeshCollider>();
        col.sharedMesh = t.GetComponent<MeshFilter>().sharedMesh;
        col.convex = true;
    }

    // ---------- the stash ----------

    private void BuildStash()
    {
        // a high bank of stacked logs, solid right down to the creek bed
        var crib = Paint("Stash crib", new Color(.4f, .26f, .15f));
        float y0 = Bottom;
        StageKit.Box(transform, "Stash bank", new Vector3((LedgeW + LedgeE) / 2, (y0 + LedgeTop) / 2, (LedgeS + LedgeN) / 2),
            new Vector3(LedgeE - LedgeW, LedgeTop - y0, LedgeN - LedgeS), crib, 0, true);
        StageKit.Box(transform, "Stash snow", new Vector3((LedgeW + LedgeE) / 2, LedgeTop + .03f, (LedgeS + LedgeN) / 2), new Vector3(LedgeE - LedgeW + .1f, .06f, LedgeN - LedgeS + .1f), Paint("Stash snow", new Color(.95f, .97f, 1f)));
        var dark = Paint("Crib seam", new Color(.28f, .17f, .1f));
        for (float y = Water + .3f; y < LedgeTop - .1f; y += .4f)
            StageKit.Box(transform, "Log seam", new Vector3(LedgeW - .01f, y, (LedgeS + LedgeN) / 2), new Vector3(.02f, .05f, LedgeN - LedgeS), dark);
        var inLedge = new Vector2(-34f, 93.8f);
        Wall(new Vector2(LedgeW, LedgeS), new Vector2(LedgeE, LedgeS), inLedge, 0);
        Wall(new Vector2(LedgeW, LedgeN), new Vector2(LedgeE, LedgeN), inLedge, 0);
        Wall(new Vector2(LedgeE, LedgeS), new Vector2(LedgeE, LedgeN), inLedge, 0);

        // G.'s pile of presents
        var rng = new System.Random(2412);
        for (int i = 0; i < 11; i++)
        {
            float a = i * 2.4f, d = i < 5 ? .5f : 1.05f;
            float s = .32f + (float)rng.NextDouble() * .3f;
            var at = PileXZ + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * d * (i == 0 ? 0 : 1);
            Gift(transform, new Vector3(at.x, LedgeTop + s / 2, at.y), s, Wrap[i % Wrap.Length], rng.Next(0, 90));
        }
        Gift(transform, new Vector3(PileXZ.x + .1f, LedgeTop + .62f + .17f, PileXZ.y - .05f), .34f, Wrap[3], 30);
        Gift(transform, new Vector3(PileXZ.x - .1f, LedgeTop + .44f, PileXZ.y + .1f), .5f, Wrap[0], 8, .44f);
        var pile = new GameObject("Present pile (solid)").AddComponent<BoxCollider>(); // bump into it, don't wade through
        pile.transform.SetParent(transform, false);
        pile.transform.position = new Vector3(PileXZ.x, LedgeTop + .4f, PileXZ.y);
        pile.size = new Vector3(2f, .8f, 2f);

        // G.'s sign behind it
        var board = Paint("Stash sign", new Color(.16f, .3f, .14f));
        foreach (float z in new[] { 92.2f, 95.4f }) StageKit.Box(transform, "Stash sign post", new Vector3(-30.98f, LedgeTop + .9f, z), new Vector3(.14f, 1.8f, .14f), crib);
        StageKit.Box(transform, "Stash sign board", new Vector3(-31.1f, LedgeTop + 1.45f, 93.8f), new Vector3(.08f, .7f, 3.4f), board);
        StageKit.Sign(transform, font, "G.'S PRESENTS.\nHEAVY, AREN'T THEY?   - G.", new Vector3(-31.15f - .03f, LedgeTop + 1.45f, 93.8f), Vector3.left, 3.3f, .7f, 26, new Color(.75f, .95f, .55f));

        // the checkpoint flag (raised the first time you get here)
        var pole = Paint("Flag pole", new Color(.75f, .75f, .78f));
        StageKit.Box(transform, "Flag pole", new Vector3(FlagXZ.x, LedgeTop + 1.3f, FlagXZ.y), new Vector3(.08f, 2.6f, .08f), pole);
        flagCloth = StageKit.Box(transform, "Flag", new Vector3(FlagXZ.x, LedgeTop + .5f, FlagXZ.y + .45f), new Vector3(.03f, .5f, .8f), Paint("Flag cloth", new Color(.93f, .74f, .26f)));
    }

    private void RaiseFlag(float k) => flagCloth.position = new Vector3(FlagXZ.x, LedgeTop + Mathf.Lerp(.5f, 2.3f, k), FlagXZ.y + .45f);

    // ---------- the ground and the water ----------

    // How far inside the creek's rounded outline (negative outside).
    private static float Inside(float x, float z)
    {
        var c = Creek.center;
        var q = new Vector2(Mathf.Abs(x - c.x), Mathf.Abs(z - c.y)) - (Creek.size / 2 - Vector2.one * CreekCorner);
        return -(Vector2.Max(q, Vector2.zero).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0) - CreekCorner);
    }

    private static float Sink(float x, float z) => Mathf.SmoothStep(0, 1, Inside(x, z) / Falloff);
    private static float LipAt(float x, float z)
    {
        float out_ = -Inside(x, z);
        return out_ <= Lip ? 1 : 1 - Mathf.SmoothStep(0, 1, (out_ - Lip) / LipFade);
    }

    private static bool NearCreek(float x0, float x1, float z0, float z1)
    {
        const float M = Lip + LipFade + .5f;
        return x1 > Creek.xMin - M && x0 < Creek.xMax + M && z1 > Creek.yMin - M && z0 < Creek.yMax + M;
    }

    // Swaps the snowfield's triangles round the creek for a finer copy: sunk into the creek bed inside, raised into
    // a lip just outside wherever the ground is lower than the bank should be, untouched further out (as Shatterwater
    // does for its lake).
    private void Carve()
    {
        var ground = GameObject.Find("Surroundings | Snowfield");
        if (ground == null) return;
        if (!ground.TryGetComponent(out MeshCollider collider)) collider = ground.AddComponent<MeshCollider>();
        var filter = ground.GetComponent<MeshFilter>();
        var src = filter != null ? filter.sharedMesh : null;
        if (src == null || !src.isReadable) return;
        var world = ground.transform.localToWorldMatrix;
        var verts = src.vertices;
        var normals = src.normals;
        var uvs = src.uv;
        bool hasNormals = normals != null && normals.Length == verts.Length, hasUv = uvs != null && uvs.Length == verts.Length;
        float bottom = Water - Deep, lipY = Water + .3f;

        var keep = new List<int>[src.subMeshCount];
        var taken = new List<int>[src.subMeshCount];
        int count = 0;
        for (int s = 0; s < src.subMeshCount; s++)
        {
            var tris = src.GetTriangles(s);
            keep[s] = new List<int>(tris.Length);
            taken[s] = new List<int>();
            for (int k = 0; k < tris.Length; k += 3)
            {
                Vector3 a = world.MultiplyPoint3x4(verts[tris[k]]), b = world.MultiplyPoint3x4(verts[tris[k + 1]]), c = world.MultiplyPoint3x4(verts[tris[k + 2]]);
                bool over = NearCreek(Mathf.Min(a.x, b.x, c.x), Mathf.Max(a.x, b.x, c.x), Mathf.Min(a.z, b.z, c.z), Mathf.Max(a.z, b.z, c.z));
                var into = over ? taken[s] : keep[s];
                into.Add(tris[k]); into.Add(tris[k + 1]); into.Add(tris[k + 2]);
                if (over) count++;
            }
        }
        if (count == 0) return;
        var cut = Instantiate(src);
        cut.name = src.name.Split(new[] { " (" }, System.StringSplitOptions.None)[0] + " (cut for Tinsel Creek)";
        for (int s = 0; s < keep.Length; s++) cut.SetTriangles(keep[s], s);
        filter.sharedMesh = cut;
        collider.sharedMesh = null;
        collider.sharedMesh = cut;

        const int N = 8;
        var bv = new List<Vector3>();
        var bn = new List<Vector3>();
        var bu = new List<Vector2>();
        var moved = new List<float>();
        var weld = new Dictionary<(int, Vector3Int), int>();
        var normalToWorld = world.inverse.transpose;
        int sub = 0;
        int Vertex(int ia, int ib, int ic, int i, int j)
        {
            float fb = i / (float)N, fc = j / (float)N, fa = 1 - fb - fc;
            var p = world.MultiplyPoint3x4(verts[ia] * fa + verts[ib] * fb + verts[ic] * fc);
            var key = (sub, Vector3Int.RoundToInt(new Vector3(p.x, 0, p.z) * 500f));
            if (weld.TryGetValue(key, out int at)) return at;
            float y0 = p.y;
            p.y += Mathf.Max(0, lipY - p.y) * LipAt(p.x, p.z);
            float raised = p.y - y0;
            float sink = Sink(p.x, p.z);
            p.y = Mathf.Lerp(p.y, bottom, sink);
            bv.Add(p);
            bn.Add(hasNormals ? normalToWorld.MultiplyVector(normals[ia] * fa + normals[ib] * fb + normals[ic] * fc).normalized : Vector3.up);
            bu.Add(hasUv ? uvs[ia] * fa + uvs[ib] * fb + uvs[ic] * fc : new Vector2(p.x, p.z) * .1f);
            moved.Add(Mathf.Clamp01(sink * 4f + raised * 3f));
            weld[key] = bv.Count - 1;
            return bv.Count - 1;
        }
        var bt = new List<int>[src.subMeshCount];
        for (sub = 0; sub < src.subMeshCount; sub++)
        {
            bt[sub] = new List<int>();
            var list = taken[sub];
            for (int k = 0; k < list.Count; k += 3)
            {
                int ia = list[k], ib = list[k + 1], ic = list[k + 2];
                for (int i = 0; i < N; i++)
                for (int j = 0; j < N - i; j++)
                {
                    int v0 = Vertex(ia, ib, ic, i, j), v1 = Vertex(ia, ib, ic, i + 1, j), v2 = Vertex(ia, ib, ic, i, j + 1);
                    bt[sub].Add(v0); bt[sub].Add(v1); bt[sub].Add(v2);
                    if (i + j < N - 1)
                    {
                        int v3 = Vertex(ia, ib, ic, i + 1, j + 1);
                        bt[sub].Add(v1); bt[sub].Add(v3); bt[sub].Add(v2);
                    }
                }
            }
        }
        var basin = new Mesh { name = "Tinsel Creek | Basin" };
        basin.indexFormat = bv.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        basin.SetVertices(bv);
        basin.SetUVs(0, bu);
        basin.subMeshCount = src.subMeshCount;
        for (int s = 0; s < bt.Length; s++) basin.SetTriangles(bt[s], s);
        basin.RecalculateNormals();
        var made = basin.normals;
        for (int i = 0; i < made.Length; i++) made[i] = Vector3.Slerp(bn[i], made[i], moved[i]);
        basin.normals = made;
        basin.RecalculateBounds();
        var go = new GameObject("Tinsel Creek | Basin", typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(transform, false);
        go.GetComponent<MeshFilter>().sharedMesh = basin;
        go.GetComponent<MeshRenderer>().sharedMaterials = ground.GetComponent<MeshRenderer>().sharedMaterials;
        var col = go.AddComponent<MeshCollider>();
        col.sharedMesh = basin;
        StageKit.MoreGround.Add(col);
    }

    private void BuildWater()
    {
        float x0 = Creek.xMin - 1.5f, z0 = Creek.yMin - 1.5f;
        int nx = Mathf.CeilToInt(Creek.width + 3f), nz = Mathf.CeilToInt(Creek.height + 3f);
        var v = new List<Vector3>();
        var tris = new List<int>();
        for (int j = 0; j <= nz; j++)
        for (int i = 0; i <= nx; i++)
            v.Add(new Vector3(x0 + i, Water, z0 + j));
        for (int j = 0; j < nz; j++)
        for (int i = 0; i < nx; i++)
        {
            int a = j * (nx + 1) + i, b = a + 1, c = a + nx + 1, d = c + 1;
            tris.Add(a); tris.Add(c); tris.Add(b);
            tris.Add(b); tris.Add(c); tris.Add(d);
        }
        var mesh = new Mesh { name = "Tinsel Creek water" };
        mesh.SetVertices(v);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        var go = new GameObject("Tinsel Creek | Water", typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(transform, false);
        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = Paint("Tinsel Creek water", new Color(.1f, .29f, .4f), .55f);
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    // ---------- the penguins ----------

    private Penguin MakePenguin(int i)
    {
        var dark = Paint("Penguin black", new Color(.1f, .12f, .18f));
        var white = Paint("Penguin white", new Color(.96f, .97f, 1f));
        var orange = Paint("Penguin orange", new Color(1f, .58f, .15f));
        var ink = Paint("Penguin eye", new Color(.03f, .03f, .05f));
        var scarf = Paint("Penguin scarf", Scarf[i]);
        var root = new GameObject("Penguin " + (i + 1)).transform;
        root.SetParent(transform, false);
        var body = new GameObject("Body").transform;
        body.SetParent(root, false);
        var s = PrimitiveType.Sphere;
        StageKit.Part(s, body, "Body", new Vector3(0, .5f, 0), new Vector3(.62f, .82f, .55f), dark);
        StageKit.Part(s, body, "Belly", new Vector3(0, .46f, .15f), new Vector3(.48f, .66f, .32f), white);
        StageKit.Part(s, body, "Head", new Vector3(0, 1.0f, .02f), new Vector3(.42f, .4f, .4f), dark);
        StageKit.Part(s, body, "Face", new Vector3(0, .99f, .14f), new Vector3(.3f, .26f, .16f), white);
        foreach (float x in new[] { -.08f, .08f }) StageKit.Part(s, body, "Eye", new Vector3(x, 1.04f, .21f), new Vector3(.065f, .075f, .04f), ink);
        StageKit.Part(s, body, "Beak", new Vector3(0, .96f, .25f), new Vector3(.1f, .07f, .19f), orange);
        StageKit.Part(PrimitiveType.Cylinder, body, "Scarf", new Vector3(0, .8f, 0), new Vector3(.46f, .045f, .44f), scarf);
        StageKit.Part(PrimitiveType.Cube, body, "Scarf end", new Vector3(.12f, .66f, .2f), new Vector3(.1f, .24f, .04f), scarf, new Vector3(0, 0, 12));
        foreach (float x in new[] { -.1f, .1f }) StageKit.Part(s, root, "Foot", new Vector3(x, .03f, .1f), new Vector3(.16f, .05f, .24f), orange);
        Transform Flipper(float side)
        {
            var pivot = new GameObject("Flipper").transform;
            pivot.SetParent(body, false);
            pivot.localPosition = new Vector3(side * .29f, .74f, 0);
            StageKit.Part(s, pivot, "Flipper", new Vector3(side * .04f, -.2f, 0), new Vector3(.09f, .42f, .22f), dark);
            return pivot;
        }
        var p = new Penguin { root = root, body = body, flipL = Flipper(-1), flipR = Flipper(1), phase = i * 1.7f };
        Stand(p, Home[i], 180f);
        return p;
    }

    private static void Stand(Penguin p, Vector2 xz, float facing)
    {
        p.at = new Vector3(xz.x, StageKit.Ground(xz.x, xz.y), xz.y);
        p.facing = facing;
        p.root.SetPositionAndRotation(p.at, Quaternion.Euler(0, facing, 0));
    }

    private static float AsideFacing(int i) => i < 2 ? 150f : 210f;

    private void AnimatePenguins()
    {
        foreach (var p in flock)
        {
            p.phase += Time.deltaTime;
            float sway = Mathf.Sin(p.phase * 2.1f) * 4f;
            float lift = p.hop > 0 ? Mathf.Sin(p.hop * Mathf.PI) * .35f : 0;
            p.body.localRotation = Quaternion.Euler(0, 0, sway);
            p.body.localPosition = Vector3.up * lift;
            float flap = Mathf.Max(p.flap, talk.Talk * .6f);
            p.flap = Mathf.MoveTowards(p.flap, 0, Time.deltaTime * .8f);
            float a = 8f + flap * (35f + 25f * Mathf.Sin(p.phase * 22f));
            p.flipL.localRotation = Quaternion.Euler(0, 0, -a);
            p.flipR.localRotation = Quaternion.Euler(0, 0, a);
        }
    }

    // ---------- the load bar and the presents in your arms ----------

    private void BuildHud()
    {
        var canvas = StageKit.Overlay(transform, "Present load", 24);
        canvas.GetComponent<GraphicRaycaster>().enabled = false;
        var rt = StageKit.Rect(canvas.transform, "Load", new Vector2(.5f, 1), new Vector2(0, -182), new Vector2(600, 64));
        loadBar = rt.gameObject.AddComponent<CanvasGroup>();
        loadBar.alpha = 0;
        loadBar.blocksRaycasts = false;
        StageKit.Fill(rt, "Back", new Vector2(.5f, .5f), Vector2.zero, new Vector2(600, 64), StageKit.Ink);
        loadText = StageKit.Label(rt, font, "", 20, StageKit.Cream, TextAnchor.MiddleCenter, new Vector2(.5f, 1), new Vector2(0, -4), new Vector2(580, 28));
        StageKit.Fill(rt, "Track", new Vector2(.5f, 0), new Vector2(0, 10), new Vector2(560, 16), new Color(1, 1, 1, .12f));
        loadFill = StageKit.Fill(rt, "Fill", new Vector2(.5f, 0), new Vector2(0, 10), new Vector2(560, 16), StageKit.Gold);
    }

    private void ShowHeld(bool on)
    {
        if (held == null)
        {
            held = new GameObject("Held presents").transform;
            held.SetParent(eyes.transform, false);
            held.localScale = Vector3.one * .7f;
            float y = 0;
            float[] sizes = { .36f, .3f, .24f };
            for (int i = 0; i < sizes.Length; i++)
            {
                Gift(held, Vector3.zero, sizes[i], Wrap[i], (i - 1) * 14f);
                var box = held.GetChild(held.childCount - 1);
                box.localPosition = new Vector3((i - 1) * .02f, y + sizes[i] / 2, 0);
                y += sizes[i];
            }
            foreach (var r in held.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        held.gameObject.SetActive(on);
        loadBar.alpha = on ? 1 : 0;
    }

    private void UpdateLoad(float load)
    {
        float share = Mathf.Clamp01((load - StopAt) / (LoadStart - StopAt));
        loadFill.rectTransform.sizeDelta = new Vector2(560 * share, 16);
        loadFill.color = Color.Lerp(StageKit.Bad, StageKit.Gold, share);
        loadText.text = Loc.T(share > .6f ? "G.'S PRESENTS  ·  heavy..." : share > .3f ? "G.'S PRESENTS  ·  getting HEAVIER" : "G.'S PRESENTS  ·  SO HEAVY! HURRY!");
        if (held == null) return;
        float bob = walker.IsMoving ? Mathf.Sin(Time.time * 9f * Mathf.Max(load, .3f)) * .012f : 0;
        held.localPosition = new Vector3(0, -.86f - (1 - share) * .08f + bob, .78f);
        held.localRotation = Quaternion.Euler(-8f + (1 - share) * 10f, 0, Mathf.Sin(Time.time * 2.3f) * (1 - share) * 4f);
    }

    // ---------- every frame ----------

    private void Update()
    {
        if (walker == null || Time.timeScale == 0) return;
        AnimatePenguins();
        float near = walker.transform.position.x > -95f ? 1 : 0;
        foreach (var s in lapping)
        {
            s.volume = .3f * WorkshopTitleMenu.SfxVolume * near;
            if (near > 0 && !s.isPlaying) s.Play();
            else if (near == 0 && s.isPlaying) s.Stop();
        }
        if (!GameProgress.Has(Milestone.TreesLit) || Busy || !walker.enabled) return;
        var p = walker.transform.position;
        bool given = GameProgress.Has(Milestone.PresentsGiven);

        // somewhere you can't be: back to the gate
        if (Nearby(p) && !InPost(p) && !OnDock(p) && !OverCreek(p) && !OnLedge(p) && !(given && InPen(p)))
        {
            walker.Place(Entry(), Quaternion.identity, 0);
            return;
        }

        if (!GameProgress.Has(Milestone.PostEntered))
        {
            if (InPost(p) && p.z > GateZ + 1.3f)
            {
                GameProgress.Reach(Milestone.PostEntered, Entry(), 0f);
                scene = StartCoroutine(Talk(true));
            }
            return;
        }

        if (OverCreek(p) && p.y < Water - .25f)
        {
            scene = StartCoroutine(Splash());
            return;
        }

        if (Carrying)
        {
            carryTime += Time.deltaTime;
            float load = Load(carryTime);
            walker.SpeedMultiplier = load;
            UpdateLoad(load);
            if (load < StopAt)
            {
                scene = StartCoroutine(TooHeavy());
                return;
            }
            if (InPost(p) && (new Vector2(p.x, p.z) - GapXZ).magnitude < 3.4f)
            {
                scene = StartCoroutine(Deliver());
                return;
            }
            tutorial?.OfferMarker(new Vector3(GapXZ.x, StageKit.Ground(GapXZ.x, GapXZ.y) + 1.6f, GapXZ.y), "Penguins");
            return;
        }

        if (!given)
        {
            // squeezing past
            if (p.x > GapW - .1f && p.x < GapE + .1f && p.z > PostN - .45f && p.z < PostN + 2f && p.y > -2f)
            {
                scene = StartCoroutine(Fight());
                return;
            }
            if (OnLedge(p) && (new Vector2(p.x, p.z) - PileXZ).magnitude < 2f)
            {
                PickUp();
                return;
            }
            if (InPost(p) && (new Vector2(p.x, p.z) - GapXZ).magnitude < 3f)
            {
                tutorial?.OfferPrompt("Talk to the penguins");
                if (Keyboard.current?.eKey.wasPressedThisFrame == true) scene = StartCoroutine(Talk(false));
                return;
            }
            var target = InPost(p) ? new Vector3(PostE, StageKit.Ground(PostE, DockXZ.y) + 1.4f, DockXZ.y) : new Vector3(PileXZ.x, LedgeTop + 1.1f, PileXZ.y);
            tutorial?.OfferMarker(target, InPost(p) ? "Side gate" : "G.'s presents");
            return;
        }

        if (!GameProgress.Has(Milestone.FifthShard))
        {
            tutorial?.OfferMarker(shard.Home + Vector3.up * .5f, "Star shard");
            if (shard.InReach(p, 1.4f)) scene = StartCoroutine(TakeShard());
        }
    }

    // The ferry glides after everyone has moved, and carries whoever is standing on it.
    private void LateUpdate()
    {
        if (walker == null || ferry == null || Time.timeScale == 0) return;
        var p = walker.transform.position;
        bool on = false;
        if (walker.enabled && !Busy && OverCreek(p)
            && Physics.SphereCast(p + Vector3.up * .35f, .22f, Vector3.down, out var hit, .3f, ~0, QueryTriggerInteraction.Ignore))
            on = hit.collider == ferryCollider;
        if (on && !onFerry && landClip != null) AudioSource.PlayClipAtPoint(landClip, p, .6f * WorkshopTitleMenu.SfxVolume);
        onFerry = on;
        var before = ferry.position;
        clock += Time.deltaTime;
        float cycle = FerryPause * 2 + FerryTravel * 2, t = clock % cycle, k;
        if (t < FerryPause) k = 0;
        else if (t < FerryPause + FerryTravel) k = Mathf.SmoothStep(0, 1, (t - FerryPause) / FerryTravel);
        else if (t < FerryPause * 2 + FerryTravel) k = 1;
        else k = 1 - Mathf.SmoothStep(0, 1, (t - FerryPause * 2 - FerryTravel) / FerryTravel);
        var xz = Vector2.Lerp(FerryFrom, FerryTo, k);
        ferry.position = new Vector3(xz.x, before.y, xz.y);
        if (!on) return;
        Physics.SyncTransforms();
        walker.Carry(ferry.position - before);
    }

    private Vector3 Entry() => new(EntryXZ.x, StageKit.Ground(EntryXZ.x, EntryXZ.y) + .05f, EntryXZ.y);
    private Vector3 Stash() => new(StashXZ.x, LedgeTop + .05f, StashXZ.y);
    private Vector3 Dock() => new(DockXZ.x, StageKit.Ground(DockXZ.x, DockXZ.y) + .3f, DockXZ.y);

    // ---------- the presents ----------

    private void PickUp()
    {
        bool first = !GameProgress.Has(Milestone.PresentsFound);
        Carrying = true;
        carryTime = 0;
        ShowHeld(true);
        UpdateLoad(LoadStart);
        StageKit.Sound(this, "PresentPickup", .8f);
        if (first)
        {
            GameProgress.Reach(Milestone.PresentsFound, Stash(), 90f);
            StartCoroutine(Raise());
            StageKit.Sound(this, "Flag", .6f);
            caption.Show("G.'S PRESENTS", "Heavy already... and they get heavier the longer you hold them. Get them to the penguins, quick!", 4f);
        }
        tutorial?.RefreshObjective();
    }

    private IEnumerator Raise()
    {
        for (float t = 0; t < 1; t += Time.deltaTime / 1.2f) { RaiseFlag(Mathf.SmoothStep(0, 1, t)); yield return null; }
        RaiseFlag(1);
    }

    private void Drop()
    {
        Carrying = false;
        carryTime = 0;
        walker.SpeedMultiplier = 1;
        ShowHeld(false);
        tutorial?.RefreshObjective();
    }

    private IEnumerator TooHeavy()
    {
        Busy = true;
        walker.enabled = false;
        StageKit.Sound(this, "SnowFall", .8f);
        var me = walker.transform.position;
        float pitch = walker.Pitch;
        for (float t = 0; t < 1; t += Time.deltaTime / .7f)
        {
            walker.Roll = Mathf.Sin(t * Mathf.PI) * 9f;
            walker.Place(me + Vector3.down * Mathf.SmoothStep(0, .35f, t), walker.transform.rotation, Mathf.Lerp(pitch, 35f, t));
            yield return null;
        }
        walker.Roll = 0;
        yield return wipe.Run("TOO HEAVY!", "G.'s presents pinned you to the snow. Back to the stash to try again.", default, null, () =>
        {
            Drop();
            walker.Place(Stash(), Quaternion.Euler(0, 90f, 0), 0);
        });
        walker.enabled = true;
        Busy = false;
        scene = null;
    }

    private IEnumerator Splash()
    {
        Busy = true;
        walker.enabled = false;
        bool had = Carrying;
        var p = walker.transform.position;
        if (splashClip != null) AudioSource.PlayClipAtPoint(splashClip, p, .9f * WorkshopTitleMenu.SfxVolume);
        yield return wipe.Run("SPLASH!", had ? "Into the freezing creek! The presents bob back to G.'s stash... and so do you." : "Into the freezing creek! Back to the jetty.", default, null, () =>
        {
            if (had) Drop();
            if (had) walker.Place(Stash(), Quaternion.Euler(0, 90f, 0), 0);
            else walker.Place(Dock(), Quaternion.Euler(0, 90f, 0), 0);
        });
        walker.enabled = true;
        Busy = false;
        scene = null;
    }

    // ---------- talking ----------

    private IEnumerator Face()
    {
        Vector3 at = walker.transform.position;
        var from = walker.transform.rotation;
        float pitch = walker.Pitch;
        var to = Quaternion.LookRotation(new Vector3(GapXZ.x - at.x, 0, GapXZ.y + .3f - at.z));
        for (float k = 0; k < 1; k += Time.deltaTime / .4f)
        {
            float e = Mathf.SmoothStep(0, 1, k);
            walker.Place(at, Quaternion.Slerp(from, to, e), Mathf.Lerp(pitch, 8f, e));
            yield return null;
        }
    }

    private IEnumerator Talk(bool first)
    {
        Busy = true;
        walker.enabled = false;
        caption.Hide();
        yield return Face();
        StageKit.Sound(this, "Penguins", .6f);
        foreach (var p in flock) p.flap = 1;
        if (first)
        {
            yield return talk.Say("HALT! Nobody waddles past Penguin Post!");
            yield return talk.Say("G. flew us all the way up from the South Pole to guard his shiny rock. Know how many presents Santa ever brought the South Pole?");
            yield return talk.Say("NONE. Not one. G. says Santa's lists get mixed up... some folks get nothing at all, and some folks get COAL.");
            yield return talk.Say("He promised us presents for this job. Real ones, with bows! Then he dumped them across Tinsel Creek and said only a fool would go and fetch them.");
            yield return talk.Say("We're not fools. We're penguins. YOU fetch them: out the side gate, over the creek.");
            yield return talk.Say("And hurry back. G. wrapped them funny: the longer you carry them, the heavier they get. Dawdle and you'll never make it.");
            yield return talk.Say("Bring us presents and the rock's yours. Try squeezing past without any... and we slap.");
        }
        else
            yield return talk.Say(GameProgress.Has(Milestone.PresentsFound)
                ? "Back already? Empty flippers... The presents are still on G.'s bank across the creek. Grab them and RUN, before they get too heavy."
                : "Presents first, then the rock. They're across Tinsel Creek: out the side gate there and hop your way over.");
        yield return talk.Close();
        walker.enabled = true;
        Busy = false;
        scene = null;
    }

    private IEnumerator Deliver()
    {
        Busy = true;
        walker.enabled = false;
        caption.Hide();
        walker.SpeedMultiplier = 1;
        yield return Face();
        Drop();
        gifts.gameObject.SetActive(true);
        StageKit.Sound(this, "PenguinHappy", .8f);
        StageKit.Sound(this, "PresentPickup", .6f, .8f);
        foreach (var p in flock) p.flap = 1.5f;
        yield return talk.Say("PRESENTS! Real, actual presents! With BOWS!");
        yield return talk.Say("Our whole lives we've waited for one of these... Right, lads, let 'em through! The rock's all yours.");
        yield return talk.Close();
        GameProgress.Reach(Milestone.PresentsGiven, walker.transform.position, walker.transform.eulerAngles.y);
        yield return StepAside();
        caption.Show("PENGUIN POST IS OPEN", "The penguins waddle off to their presents. The shard is glowing in the pen.", 4f);
        walker.enabled = true;
        Busy = false;
        scene = null;
    }

    private IEnumerator StepAside()
    {
        var from = new Vector3[flock.Count];
        for (int i = 0; i < flock.Count; i++) from[i] = flock[i].at;
        for (float t = 0; t < 1; t += Time.deltaTime / 1.6f)
        {
            for (int i = 0; i < flock.Count; i++)
            {
                var p = flock[i];
                var to = new Vector3(Aside[i].x, StageKit.Ground(Aside[i].x, Aside[i].y), Aside[i].y);
                var at = Vector3.Lerp(from[i], to, Mathf.SmoothStep(0, 1, t));
                p.hop = (t * 5f) % 1f;
                var dir = to - from[i];
                p.root.SetPositionAndRotation(at, Quaternion.Slerp(p.root.rotation, Quaternion.LookRotation(new Vector3(dir.x, 0, dir.z)), Time.deltaTime * 8f));
            }
            yield return null;
        }
        for (int i = 0; i < flock.Count; i++) { flock[i].hop = 0; Stand(flock[i], Aside[i], AsideFacing(i)); }
    }

    // ---------- squeezing past ----------

    private IEnumerator Fight()
    {
        Busy = true;
        walker.enabled = false;
        caption.Hide();
        StageKit.Sound(this, "Penguins", .8f, 1.1f);
        StageKit.Sound(this, "PenguinFight", .9f);
        Vector3 me = walker.transform.position;
        var from = new Vector3[flock.Count];
        for (int i = 0; i < flock.Count; i++) from[i] = flock[i].root.position;
        for (float t = 0; t < 1.8f; t += Time.deltaTime)
        {
            for (int i = 0; i < flock.Count; i++)
            {
                var p = flock[i];
                float a = i / (float)flock.Count * Mathf.PI * 2 + t * 3f;
                var ring = me + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * .75f;
                ring.y = StageKit.Ground(ring.x, ring.z);
                var at = Vector3.Lerp(from[i], ring, Mathf.Clamp01(t / .35f));
                p.hop = (t * 4f + i * .25f) % 1f;
                p.flap = 2f;
                var look = me - at;
                p.root.SetPositionAndRotation(at, Quaternion.LookRotation(new Vector3(look.x, 0, look.z)));
            }
            walker.Roll = Mathf.Sin(t * 47f) * 6f * (1 - t / 1.8f);
            walker.Place(me, walker.transform.rotation * Quaternion.Euler(0, Mathf.Sin(t * 31f) * 2f, 0), Mathf.Sin(t * 37f) * 5f);
            yield return null;
        }
        walker.Roll = 0;
        yield return wipe.Run("SLAPPED!", "The penguins chased you all the way back to the gate.", default, null, () =>
        {
            walker.Place(Entry(), Quaternion.identity, 0);
            for (int i = 0; i < flock.Count; i++) { flock[i].hop = 0; Stand(flock[i], Home[i], 180f); }
        }, .28f, 1.1f, .3f);
        caption.Show("NO PRESENTS, NO PASSAGE", "Fetch G.'s presents from across Tinsel Creek first.", 3.5f);
        walker.enabled = true;
        Busy = false;
        scene = null;
    }

    // ---------- the shard ----------

    private IEnumerator TakeShard()
    {
        Busy = true;
        walker.enabled = false;
        StageKit.Sound(this, "Golden", .5f);
        var clip = Resources.Load<AudioClip>("Gate/KeyRestored");
        if (clip != null) AudioSource.PlayClipAtPoint(clip, walker.transform.position, .8f * WorkshopTitleMenu.SfxVolume);
        GameProgress.Reach(Milestone.FifthShard, walker.transform.position, walker.transform.eulerAngles.y);
        yield return shard.Take(eyes);
        foreach (var p in flock) p.flap = 1.5f;
        StageKit.Sound(this, "PenguinHappy", .6f);
        caption.Show("THE FIFTH SHARD!", "Five of twelve. Behind you, the penguins are already tearing the paper off.", 4.5f);
        // the way on: G.'s hatch, which the shard was sitting on all along
        if (Undertunnels.Instance != null)
        {
            yield return Undertunnels.Instance.LookAtHatch();
            yield return Undertunnels.Instance.OpenHatch();
        }
        yield return new WaitForSeconds(1.2f);
        yield return Face();
        StageKit.Sound(this, "Penguins", .5f);
        yield return talk.Say("Well, flap me! That's G.'s old hatch! So THAT'S how he keeps popping up round here. We've been standing guard over his front door!");
        yield return talk.Say("Tunnels, he says. All the way under the snow to his mountain. Dark as a fish's tummy down there. Mind how you go!");
        yield return talk.Close();
        if (Undertunnels.Instance != null) yield return Undertunnels.Instance.LookAtHatch();
        walker.enabled = true;
        Busy = false;
        scene = null;
    }

    private void OnDestroy()
    {
        Busy = false;
        if (Instance == this) Instance = null;
    }
}
