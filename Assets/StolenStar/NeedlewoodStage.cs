using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Needlewood: the spruce wood past the end of Smog Hollow, between the snowfield and the north face of the
// cave mountain. G. has cursed every spruce in it. Come too close and a tree freezes solid, bristles with
// ice and fires its needles out in a ring, low over the snow: jump them, keep your distance, or put another
// trunk between you and the tree. One prick and you're frozen and sent back to the edge of the wood, and
// so is touching a tree while it's frozen.
// Snow banks hem the wood in, and the trees grow right up to them; there is one winding way through that never
// comes close enough to wake a tree, but nothing marks it except the gaps between the trunks.
// The first time you walk in, G. himself leaps up onto the south bank, gloats a while, then pulls out a sack
// of coal and runs along the crest after you, lobbing lumps. Where one lands it bursts into thick black smoke: close
// by, it blacks out your view for a few seconds, like a flashbang. The fourth star shard floats at the far end
// of the wood; take it and G. has a few last words before he leaps off the back of the bank, promising to be back.
// Models: Resources/Props/Needlewood.fbx (Cursed spruce, Ice needle, Coal lump) and Props/Grinch.fbx, both
// from ArtSource/Needlewood.blend. The ground is the surrounding snowfield.
internal sealed class NeedlewoodStage : MonoBehaviour
{
    public static bool Busy { get; private set; } // a cutscene, or frozen by a needle or a tree

    // ---------- the lie of the wood (Unity world space; the wood runs along +x) ----------
    private const float XMin = -172.3f, XMax = -119.5f, ZMin = 5.6f, ZMax = 26.4f; // the snow banks' crests
    private const float BankHalfWidth = 1.7f, BankHeight = 3f;
    // the floor of the wood, between the feet of the banks
    private const float FloorX0 = XMin + BankHalfWidth, FloorX1 = XMax - BankHalfWidth, FloorZ0 = ZMin + BankHalfWidth, FloorZ1 = ZMax - BankHalfWidth;
    private const float MouthZ0 = 8.6f, MouthZ1 = 17.6f; // where the gully opens into the wood (no bank there)
    private const float GullyX = -178.5f, GullyCrestZ0 = 7.5f, GullyCrestZ1 = 18.1f; // the gully's banks' crests, near its mouth
    private const float GateZ0 = 8.2f, GateZ1 = 13.4f;  // the ice gate in the east bank, out to Shatterwater
    private const float Yaw = 90f;
    private static readonly Vector2 StartXZ = new(-168.6f, 12.9f);
    private const float IntroX = -169.8f;        // walking out of the gully mouth starts G.'s entrance
    private static readonly Vector2 ShardXZ = new(-123.3f, 9.9f);

    // The one way through that never comes close enough to wake a tree: it doubles back on itself, and
    // nothing marks it but the gaps between the trunks.
    // (along the south bank, up and BACK to the north bank, along it, then down and back again to the south bank)
    private static readonly Vector2[] Way =
    {
        new(-171.5f, 12.9f), new(-166.5f, 9.6f), new(-158f, 9.6f), new(-152f, 15.6f), new(-158.5f, 22f),
        new(-140f, 22f), new(-134f, 15.8f), new(-140.5f, 9.6f), new(-123.2f, 9.6f),
    };
    private const float SafeDist = 3f;           // no trunk nearer the way than this (a gap no wider than many others)
    // Gaps that look like ways through but are just too narrow: walk down one and the trees wake.
    private static readonly Vector2[] Decoys =
    {
        new(-158f, 9.6f), new(-145.5f, 9.6f),    // straight on along the south bank
        new(-140f, 22f), new(-123.5f, 22.4f),    // straight on along the north bank
        new(-158.5f, 22f), new(-167.5f, 20.5f),  // back along the north bank
        new(-166.5f, 9.6f), new(-160f, 15.5f),   // straight up from the start
    };
    private const float DecoyDist = 2f;
    private const float Spacing = 3.3f;          // trunks at least this far apart; most gaps between them are too narrow to slip through

    // G. runs along the crest of the south bank, keeping level with you; perches every few metres.
    private const float PerchX0 = -166f, PerchStep = 6f;
    private const int PerchCount = 8;
    private Vector3[] Perches;

    // ---------- the trees ----------
    private const float Trigger = 2.4f;          // come within this of a trunk (at scale 1) and the tree freezes
    private const float WindUp = .7f;            // bristling, before the needles fly
    private const float FrozenFor = 4f;
    private const float ThawFor = 1f;
    private const float RestFor = 1.6f;          // thawed, but not ready to fire again yet
    private const int RingCount = 14;            // needles in a ring
    private const float NeedleHeight = .45f;     // above the snow: low enough to jump
    private const float NeedleSpeed = 9f;
    private const float NeedleRange = 11f;
    private const float TreeRadius = .95f;       // trunk-and-branches collider, at scale 1
    private const float SkirtRadius = 1.55f;     // how far the lowest branches reach, at scale 1
    private const float NeedleSize = 1.6f;       // (the model is a small icicle)

    // ---------- the coal ----------
    private const float CloudLife = 5f;
    private static readonly Vector3 Gravity = new(0, -9.8f, 0);

    private static readonly Color IceTint = new(.66f, .88f, 1f);
    private static readonly Color Frozen = new(.1f, .27f, .42f, 1f);
    private static readonly Color Soot = new(.02f, .02f, .025f, 1f);

    private enum TreeState { Idle, Winding, Frozen, Thawing, Resting }

    private sealed class Tree
    {
        public Transform t;
        public Vector3 foot;
        public float scale, radius, clock, ringTurn, tint, yaw;
        public TreeState state;
        public bool shaken;
        public Renderer[] renderers;
        public Color[] baseColors;
        public readonly List<Needle> ring = new();
    }

    private sealed class Needle
    {
        public Transform t;
        public Vector3 pos, dir, vel;
        public float travelled, life;
        public Tree owner;
        public int mode; // 0 free, 1 growing on its tree, 2 flying low (dangerous), 3 flying up (just for show)
    }

    private sealed class Lump
    {
        public Transform t;
        public Vector3 pos, vel, spin;
        public float age;
        public int mode; // 0 free, 1 in G.'s hand, 2 flying, 3 lying in the snow
    }

    private sealed class Cloud
    {
        public Vector3 c;
        public float age;
    }

    private WorkshopWalker walker;
    private Camera eyes;
    private Font font;
    private ScreenWipe wipe;
    private DialogueBox box;
    private GrinchCharacter grinch;
    private StarShard shard;
    private AudioSource voice;
    private AudioClip windClip, freezeClip, burstClip, needleHitClip, throwClip, impactClip, landClip, laughClip, ringClip, shardClip, crackClip, shatterClip;
    private float needleHitClock; // (one tinkle at a time, when needles hit trunks)
    private Material puff;
    private MeshCollider snowCollider, bankCollider;
    private GameObject treePrefab, needlePrefab, lumpPrefab;
    private ParticleSystem glints, smoke, marks;
    private Image blindImage, frost;
    private CanvasGroup caption;
    private Text captionTitle, captionDetail;
    private Coroutine captionRun;
    private Coroutine grinchRun; // a hop between perches or a throw
    private MaterialPropertyBlock block;

    private readonly List<Tree> trees = new();
    private readonly List<Needle> needles = new();
    private readonly List<Lump> lumps = new();
    private readonly List<Cloud> clouds = new();

    // The ice gate in the east bank: crystal columns that burst apart once the fourth shard is taken.
    private sealed class Crystal
    {
        public Transform t;
        public Vector3 home, scale, vel, spin;
    }
    private readonly List<Crystal> crystals = new(), fragments = new();
    private BoxCollider gateCollider;
    private Vector3 GateCentre => new(XMax, Height(XMax - .5f, (GateZ0 + GateZ1) / 2) + 1.8f, (GateZ0 + GateZ1) / 2);

    // ground heights over the wood, one per metre
    private const float GX0 = -183f, GZ0 = 1f;
    private const int GW = 68, GH = 30;
    private readonly float[,] ground = new float[GW, GH];

    private int perch;
    private float throwClock, blind, blindHold, glintClock;
    private bool pricked;        // a needle hit you this frame
    private Vector3 lastFeet, feetVelocity;
    private float baseFov;       // the camera's own field of view (the cutscenes zoom in on G.)

    public static NeedlewoodStage Begin(WorkshopWalker walker, Camera eyes, Font font)
    {
        var stage = new GameObject("Needlewood Logic").AddComponent<NeedlewoodStage>();
        stage.walker = walker;
        stage.eyes = eyes;
        stage.font = font;
        if (!stage.Build())
        {
            Destroy(stage.gameObject);
            return null;
        }
        return stage;
    }

    // ---------- setup ----------

    private bool Build()
    {
        var kit = Resources.Load<GameObject>("Props/Needlewood");
        if (kit == null) { Debug.LogWarning("Needlewood: Resources/Props/Needlewood.fbx is missing."); return false; }
        treePrefab = kit.transform.Find("Cursed spruce")?.gameObject;
        needlePrefab = kit.transform.Find("Ice needle")?.gameObject;
        lumpPrefab = kit.transform.Find("Coal lump")?.gameObject;
        var snowfield = GameObject.Find("Surroundings | Snowfield");
        if (snowfield == null || treePrefab == null) return false;
        if (!snowfield.TryGetComponent(out snowCollider)) snowCollider = snowfield.AddComponent<MeshCollider>();

        block = new MaterialPropertyBlock();
        baseFov = eyes.fieldOfView;
        puff = Resources.Load<Material>("Materials/PowderPuff");
        voice = gameObject.AddComponent<AudioSource>();
        voice.playOnAwake = false;
        voice.spatialBlend = 0;
        windClip = Resources.Load<AudioClip>("Path/Freezing");
        freezeClip = Resources.Load<AudioClip>("Path/Freeze");
        burstClip = Resources.Load<AudioClip>("Needlewood/NeedleBurst");
        needleHitClip = Resources.Load<AudioClip>("Needlewood/NeedleHit");
        throwClip = Resources.Load<AudioClip>("Needlewood/CoalThrow");
        impactClip = Resources.Load<AudioClip>("Needlewood/CoalImpact");
        landClip = Resources.Load<AudioClip>("Needlewood/GrinchLand");
        laughClip = Resources.Load<AudioClip>("Needlewood/GrinchLaugh");
        ringClip = Resources.Load<AudioClip>("Needlewood/EarRing");
        crackClip = Resources.Load<AudioClip>("Shatterwater/GateCrack");
        shatterClip = Resources.Load<AudioClip>("Shatterwater/GateShatter");
        shardClip = Resources.Load<AudioClip>("Gate/KeyRestored");

        SampleGround();
        ClearScenery();
        BuildWalls();
        BuildGate();
        FindPerches();
        PlantTrees();
        glints = Particles("Frost glints", 800);
        smoke = Particles("Coal smoke", 2500);
        marks = Particles("Coal landing marks", 40);
        ConfigureSmoke();
        ConfigureMarks();
        BuildOverlay();
        wipe = ScreenWipe.Create(transform, font);

        grinch = GrinchCharacter.Create(transform, puff);
        var blip = DialogueBox.MakeBlip("Grinch blip", 175f, .55f, .07f);
        box = DialogueBox.Create(transform, font, "THE GRINCH", new Color(.04f, .08f, .035f), new Color(.6f, .9f, .3f), new Color(.2f, .38f, .08f),
            blip, .78f, .045f, .34f);
        shard = StarShard.Create(transform, "Star shard 4", Ground(ShardXZ.x, ShardXZ.y) + Vector3.up * 1.15f, puff);
        Restore();
        return true;
    }

    private void SampleGround()
    {
        var gully = GameObject.Find("Smoke | Gully");
        MeshCollider gullyCollider = null;
        if (gully != null && !gully.TryGetComponent(out gullyCollider))
        {
            gullyCollider = gully.AddComponent<MeshCollider>();
            Physics.SyncTransforms();
        }
        for (int i = 0; i < GW; i++)
        for (int j = 0; j < GH; j++)
        {
            var ray = new Ray(new Vector3(GX0 + i, 80f, GZ0 + j), Vector3.down);
            if (snowCollider.Raycast(ray, out var hit, 200f)) ground[i, j] = hit.point.y;
            // (the snowfield has a hole where the gully is: there, the level of the gully's floor)
            else if (gullyCollider != null && gullyCollider.Raycast(new Ray(new Vector3(GX0 + i, 80f, 13f), Vector3.down), out hit, 200f)) ground[i, j] = hit.point.y;
            else ground[i, j] = 2f;
        }
    }

    private float Height(float x, float z)
    {
        float fx = Mathf.Clamp(x - GX0, 0, GW - 1.001f), fz = Mathf.Clamp(z - GZ0, 0, GH - 1.001f);
        int i = (int)fx, j = (int)fz;
        float a = Mathf.Lerp(ground[i, j], ground[i + 1, j], fx - i), b = Mathf.Lerp(ground[i, j + 1], ground[i + 1, j + 1], fx - i);
        return Mathf.Lerp(a, b, fz - j);
    }

    private Vector3 Ground(float x, float z) => new(x, Height(x, z), z);
    private Vector3 StartSpot => Ground(StartXZ.x, StartXZ.y) + Vector3.up * .06f;

    private static bool Inside(Vector3 p) => p.x > XMin && p.x < XMax && p.z > ZMin - .5f && p.z < ZMax + .5f && p.y > .5f && p.y < 12f;

    // Out with the scenery spruces standing where the wood is now (and on the mountain's north flank, between the
    // wood and the mountain).
    private void ClearScenery() => SnowBanks.ClearSpruces(new Rect(XMin - 1.5f, -12f, XMax - XMin + 3f, ZMax + 1.5f + 12f), "Needlewood");

    // Snow banks all round the wood, like the gully's: the mountain side, the forest side and the far end, open
    // where the gully comes in and where the ice gate stands. The south bank's crest is broad and flat: G. runs along it.
    private void BuildWalls()
    {
        var walls = new GameObject("Needlewood walls").transform;
        walls.SetParent(transform, false);
        var o = new SnowBanks.Options { halfWidth = BankHalfWidth, height = BankHeight, flat = c => (FloorZ0 + .3f - c.y) / 2f };
        // The banks start back inside the gully, on top of the gully's own banks (which fade out towards its
        // mouth), so the two run into each other with no dip between; they end square against the gate.
        o.taperEnd = false;
        bankCollider = SnowBanks.Build(walls, "Needlewood | Snow bank south", new[]
        {
            new Vector2(GullyX, GullyCrestZ0), new Vector2(-169f, GullyCrestZ0), new Vector2(-164f, ZMin), new Vector2(XMax, ZMin),
            new Vector2(XMax, GateZ0),
        }, 3f, Height, o);
        var o2 = new SnowBanks.Options { halfWidth = BankHalfWidth, height = BankHeight, taperStart = false };
        SnowBanks.Build(walls, "Needlewood | Snow bank north", new[]
        {
            new Vector2(XMax, GateZ1), new Vector2(XMax, ZMax), new Vector2(XMin, ZMax), new Vector2(XMin, GullyCrestZ1), new Vector2(GullyX, GullyCrestZ1),
        }, 3f, Height, o2);

        // (and invisible walls along the crests, in case anyone finds a way up)
        void Wall(Vector2 a, Vector2 b)
        {
            var box = new GameObject("Needlewood wall").AddComponent<BoxCollider>();
            box.transform.SetParent(walls, false);
            var mid = (a + b) / 2;
            box.transform.SetPositionAndRotation(new Vector3(mid.x, Height(mid.x, mid.y) + 3f, mid.y), Quaternion.LookRotation(new Vector3(b.x - a.x, 0, b.y - a.y)));
            box.size = new Vector3(.4f, 14f, (b - a).magnitude + .4f);
        }
        Wall(new Vector2(XMin, ZMin), new Vector2(XMax, ZMin));
        Wall(new Vector2(XMin, ZMax), new Vector2(XMax, ZMax));
        Wall(new Vector2(XMax, ZMin), new Vector2(XMax, GateZ0 - .2f));
        Wall(new Vector2(XMax, GateZ1 + .2f), new Vector2(XMax, ZMax));
        Wall(new Vector2(XMin, ZMin), new Vector2(XMin, MouthZ0));
        Wall(new Vector2(XMin, MouthZ1), new Vector2(XMin, ZMax));
    }

    // ---------- the ice gate ----------

    // A six-sided ice crystal, flat-shaded: base at the origin, 1 across and 1 tall (scaled per crystal).
    private static Mesh CrystalMesh()
    {
        var v = new List<Vector3>();
        var t = new List<int>();
        const float Body = .78f;
        Vector3 Ring(int i, float y) { float a = i * Mathf.PI / 3; return new Vector3(Mathf.Cos(a), y, Mathf.Sin(a)); }
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d) { int n = v.Count; v.Add(a); v.Add(b); v.Add(c); v.Add(d); t.Add(n); t.Add(n + 1); t.Add(n + 2); t.Add(n); t.Add(n + 2); t.Add(n + 3); }
        void Tri(Vector3 a, Vector3 b, Vector3 c) { int n = v.Count; v.Add(a); v.Add(b); v.Add(c); t.Add(n); t.Add(n + 1); t.Add(n + 2); }
        var tip = new Vector3(0, 1, 0);
        for (int i = 0; i < 6; i++)
        {
            Vector3 a0 = Ring(i, 0), a1 = Ring(i + 1, 0), b0 = Ring(i, Body), b1 = Ring(i + 1, Body);
            Quad(a0, b0, b1, a1);
            Tri(b0, tip, b1);
            Tri(Vector3.zero, a0, a1); // (closed underneath too: the chunks tumble)
        }
        var mesh = new Mesh { name = "Ice gate crystal" };
        mesh.SetVertices(v);
        mesh.SetTriangles(t, 0);
        mesh.RecalculateNormals();
        // outward faces: flip if the first side faces in
        if (Vector3.Dot(mesh.normals[0], Ring(0, 0) + Ring(1, 0)) < 0)
        {
            for (int i = 0; i < t.Count; i += 3) (t[i + 1], t[i + 2]) = (t[i + 2], t[i + 1]);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals();
        }
        mesh.RecalculateBounds();
        return mesh;
    }

    private void BuildGate()
    {
        var root = new GameObject("Needlewood | Ice gate").transform;
        root.SetParent(transform, false);
        Material ice = null;
        if (needlePrefab != null && needlePrefab.GetComponentInChildren<Renderer>() is { } nr) ice = nr.sharedMaterial;
        var mesh = CrystalMesh();
        var rng = new System.Random(2312);
        float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        Transform Piece(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            go.GetComponent<MeshRenderer>().sharedMaterial = ice;
            return go.transform;
        }
        float z0 = GateZ0 - 1f, z1 = GateZ1 + 1f, zc = (GateZ0 + GateZ1) / 2;
        for (int row = 0; row < 2; row++)
        for (float z = z0 + row * .42f; z <= z1; z += R(.72f, .9f))
        {
            float middle = 1 - Mathf.Abs(z - zc) / ((z1 - z0) / 2);
            float x = XMax + (row == 0 ? -.32f : .36f) + R(-.12f, .12f);
            float rad = R(.36f, .58f), h = (row == 0 ? 1f : .82f) * Mathf.Lerp(2.4f, 4.5f, Mathf.SmoothStep(0, 1, middle)) * R(.85f, 1.1f);
            var t = Piece("Ice crystal", root);
            var foot = new Vector3(x, Mathf.Min(Height(x, z), Height(x - 1f, z)) - .3f, z);
            t.SetPositionAndRotation(foot, Quaternion.Euler(R(-9f, 9f), R(0f, 60f), R(-9f, 9f)));
            t.localScale = new Vector3(rad, h, rad);
            crystals.Add(new Crystal { t = t, home = foot, scale = t.localScale });
            // ...and the chunks it bursts into
            for (int k = 0; k < 3; k++)
            {
                var f = Piece("Ice chunk", root);
                f.gameObject.SetActive(false);
                fragments.Add(new Crystal { t = f, home = foot + Vector3.up * h * (.18f + .3f * k), scale = new Vector3(rad * R(.7f, .95f), h * R(.22f, .3f), rad * R(.7f, .95f)) });
            }
        }
        gateCollider = root.gameObject.AddComponent<BoxCollider>();
        gateCollider.center = new Vector3(XMax, GateCentre.y + 1f, zc);
        gateCollider.size = new Vector3(1.6f, 8f, GateZ1 - GateZ0 + 1.2f);
    }

    private void SetGate(bool standing)
    {
        gateCollider.enabled = standing;
        foreach (var c in crystals)
        {
            c.t.gameObject.SetActive(standing);
            c.t.position = c.home;
        }
        foreach (var f in fragments) f.t.gameObject.SetActive(false);
    }

    private IEnumerator ShatterGate()
    {
        var centre = GateCentre;
        StartCoroutine(Zoom(baseFov * .85f, .9f));
        yield return LookAt(centre, .9f);
        Play(crackClip, 1f);
        // it groans and shivers, and frost spits from the cracks...
        for (float t = 0; t < 1.5f; t += Time.deltaTime)
        {
            float k = t / 1.5f;
            foreach (var c in crystals) c.t.position = c.home + Random.insideUnitSphere * .06f * k * k;
            if (Random.value < .2f + .6f * k) Glint(centre + new Vector3(Random.Range(-.7f, .7f), Random.Range(-1.6f, 2.2f), Random.Range(-3f, 3f)));
            yield return null;
        }
        // ...and bursts
        Play(shatterClip, 1f);
        gateCollider.enabled = false;
        StartCoroutine(Shake(.55f, 2.2f));
        StartCoroutine(Zoom(baseFov, 1.2f));
        var from = centre - Vector3.right * 2.5f;
        foreach (var c in crystals) c.t.gameObject.SetActive(false);
        foreach (var f in fragments)
        {
            f.t.gameObject.SetActive(true);
            f.t.SetPositionAndRotation(f.home, Random.rotation);
            f.t.localScale = f.scale;
            var away = f.home - from;
            away.y = 0;
            f.vel = away.normalized * Random.Range(2.5f, 6.5f) + Vector3.up * Random.Range(2f, 5.5f);
            f.spin = Random.onUnitSphere * Random.Range(160f, 520f);
        }
        for (int i = 0; i < 80; i++) Glint(centre + new Vector3(Random.Range(-1f, 1f), Random.Range(-1.8f, 2.4f), Random.Range(-3.2f, 3.2f)));
        for (float t = 0; t < 2.4f; t += Time.deltaTime)
        {
            float dt = Time.deltaTime;
            float shrink = Mathf.Clamp01((2.4f - t) / 1f);
            foreach (var f in fragments)
            {
                f.vel += Gravity * dt;
                var p = f.t.position + f.vel * dt;
                float floor = Height(Mathf.Min(p.x, -116.5f), p.z) + .1f;
                if (p.y < floor)
                {
                    p.y = floor;
                    f.vel = new Vector3(f.vel.x * .45f, -f.vel.y * .3f, f.vel.z * .45f);
                    f.spin *= .5f;
                }
                f.t.position = p;
                f.t.Rotate(f.spin * dt, Space.World);
                f.t.localScale = f.scale * shrink;
            }
            yield return null;
        }
        foreach (var f in fragments) f.t.gameObject.SetActive(false);
    }

    // G.'s perches along the crest of the south bank.
    private void FindPerches()
    {
        Physics.SyncTransforms();
        Perches = new Vector3[PerchCount];
        for (int i = 0; i < PerchCount; i++)
        {
            float x = PerchX0 + i * PerchStep;
            Perches[i] = new Vector3(x, Height(x, ZMin) + BankHeight, ZMin);
            float top = float.MinValue;
            for (float z = ZMin - 1.5f; z <= ZMin + 3f; z += .25f)
                if (bankCollider.Raycast(new Ray(new Vector3(x, 60f, z), Vector3.down), out var hit, 120f) && hit.point.y > top)
                {
                    top = hit.point.y;
                    Perches[i] = hit.point - Vector3.up * .04f;
                }
        }
    }

    // where G. hides behind the south bank, out of sight below its crest
    private static Vector3 BehindBank(Vector3 perchAt, float dx) => perchAt + new Vector3(dx, -3.6f, -6.5f);

    private static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        float t = ab.sqrMagnitude > 0 ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude) : 0;
        return (a + ab * t - p).magnitude;
    }

    private static float WayDistance(Vector2 p)
    {
        float best = float.MaxValue;
        for (int i = 1; i < Way.Length; i++) best = Mathf.Min(best, SegmentDistance(p, Way[i - 1], Way[i]));
        return best;
    }

    // Spruces everywhere, right up to the feet of the banks, except along the hidden way through.
    private void PlantTrees()
    {
        var rng = new System.Random(1224);
        float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        var spots = new List<Vector2>();
        var introPerch = new Vector2(Perches[0].x, Perches[0].z);
        for (int tries = 0; tries < 5000; tries++)
        {
            var at = new Vector2(R(FloorX0 + .5f, FloorX1 - .3f), R(FloorZ0 + .25f, FloorZ1 - .25f));
            if (WayDistance(at) < SafeDist) continue;
            bool decoy = false;
            for (int i = 0; i < Decoys.Length; i += 2) decoy |= SegmentDistance(at, Decoys[i], Decoys[i + 1]) < DecoyDist;
            if (decoy) continue;
            if ((at - ShardXZ).magnitude < 3.5f || (at - StartXZ).magnitude < 3.5f) continue;
            if (SegmentDistance(at, StartXZ, introPerch) < 2f) continue; // (so you can see G.'s entrance)
            bool crowded = false;
            foreach (var s in spots) if ((s - at).sqrMagnitude < Spacing * Spacing) { crowded = true; break; }
            if (!crowded) spots.Add(at);
        }
        int n = 0;
        foreach (var at in spots)
        {
            float scale = R(.92f, 1.05f);
            var t = Instantiate(treePrefab, transform).transform;
            t.name = "Needlewood | Cursed spruce " + (++n).ToString("00");
            var foot = Ground(at.x, at.y);
            float yaw = R(0, 360);
            t.SetPositionAndRotation(foot - Vector3.up * .08f, Quaternion.Euler(0, yaw, 0));
            t.localScale = Vector3.one * scale;
            var col0 = t.gameObject.AddComponent<CapsuleCollider>();
            col0.radius = TreeRadius;
            col0.height = 6f;
            col0.center = Vector3.up * 3f;
            var tree = new Tree { t = t, foot = foot, scale = scale, yaw = yaw, radius = TreeRadius * scale, renderers = t.GetComponentsInChildren<Renderer>() };
            tree.baseColors = new Color[tree.renderers.Length];
            for (int i = 0; i < tree.renderers.Length; i++)
            {
                var m = tree.renderers[i].sharedMaterial;
                tree.baseColors[i] = m != null && m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.white;
            }
            trees.Add(tree);
        }
    }

    private ParticleSystem Particles(string name, int max)
    {
        var ps = new GameObject(name).AddComponent<ParticleSystem>();
        ps.transform.SetParent(transform, false);
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startSpeed = 0;
        main.maxParticles = max;
        main.startLifetime = new ParticleSystem.MinMaxCurve(.5f, 1.1f);
        main.startSize = new ParticleSystem.MinMaxCurve(.04f, .1f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(.4f, .85f, 1f, 1f), new Color(.85f, .97f, 1f, 1f));
        var emission = ps.emission;
        emission.rateOverTime = 0;
        var shape = ps.shape;
        shape.enabled = false;
        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
            new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .2f), new GradientAlphaKey(0, 1) });
        fade.color = g;
        var pr = ps.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = puff;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ps.Play();
        return ps;
    }

    private void ConfigureSmoke()
    {
        var noise = smoke.noise;
        noise.enabled = true;
        noise.strength = .45f;
        noise.frequency = .35f;
        var spin = smoke.rotationOverLifetime;
        spin.enabled = true;
        spin.z = new ParticleSystem.MinMaxCurve(-.8f, .8f);
        var size = smoke.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.EaseInOut(0, .5f, 1, 1.3f));
        var fade = smoke.colorOverLifetime;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
            new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .1f), new GradientAlphaKey(.85f, .6f), new GradientAlphaKey(0, 1) });
        fade.color = g;
        var pr = smoke.GetComponent<ParticleSystemRenderer>();
        pr.sortMode = ParticleSystemSortMode.Distance;
        pr.maxParticleSize = 4f;
    }

    // Dark rings on the snow where the coal is going to land, darkening as it falls.
    private void ConfigureMarks()
    {
        var pr = marks.GetComponent<ParticleSystemRenderer>();
        pr.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
        var fade = marks.colorOverLifetime;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
            new[] { new GradientAlphaKey(.15f, 0), new GradientAlphaKey(.85f, .95f), new GradientAlphaKey(0, 1) });
        fade.color = g;
        var size = marks.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 1.4f, 1, .7f));
    }

    private void BuildOverlay()
    {
        var go = new GameObject("Needlewood overlay", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        go.transform.SetParent(transform, false);
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 30;
        var scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = .5f;

        blindImage = FullScreen(go.transform, "Coal smoke", new Color(Soot.r, Soot.g, Soot.b, 0));
        frost = FullScreen(go.transform, "Frost", new Color(.55f, .82f, 1f, 0));

        var cap = new GameObject("Caption", typeof(RectTransform), typeof(CanvasGroup));
        var rt = (RectTransform)cap.transform;
        rt.SetParent(go.transform, false);
        rt.anchorMin = rt.anchorMax = new Vector2(.5f, .5f);
        rt.anchoredPosition = new Vector2(0, 170);
        rt.sizeDelta = new Vector2(1500, 160);
        caption = cap.GetComponent<CanvasGroup>();
        var band = new GameObject("Band", typeof(RectTransform)).AddComponent<Image>();
        band.rectTransform.SetParent(rt, false);
        band.rectTransform.sizeDelta = new Vector2(1480, 170);
        band.sprite = HudSprites.Rounded();
        band.type = Image.Type.Sliced;
        band.color = new Color(.03f, .07f, .05f, .74f);
        band.raycastTarget = false;
        caption.alpha = 0;
        captionTitle = Label(rt, "Title", 64, new Vector2(0, 30), new Color(.93f, 1f, .93f));
        captionDetail = Label(rt, "Detail", 28, new Vector2(0, -36), new Color(.82f, .95f, .85f));
    }

    private static Image FullScreen(Transform parent, string name, Color c)
    {
        var img = new GameObject(name, typeof(RectTransform)).AddComponent<Image>();
        img.rectTransform.SetParent(parent, false);
        img.rectTransform.anchorMin = Vector2.zero;
        img.rectTransform.anchorMax = Vector2.one;
        img.rectTransform.offsetMin = img.rectTransform.offsetMax = Vector2.zero;
        img.color = c;
        img.raycastTarget = false;
        return img;
    }

    private Text Label(RectTransform parent, string name, int size, Vector2 pos, Color color)
    {
        var t = new GameObject(name, typeof(RectTransform)).AddComponent<Text>();
        t.rectTransform.SetParent(parent, false);
        t.rectTransform.sizeDelta = new Vector2(1440, size * 1.6f);
        t.rectTransform.anchoredPosition = pos;
        t.font = font;
        t.fontSize = size;
        t.color = color;
        t.alignment = TextAnchor.MiddleCenter;
        t.raycastTarget = false;
        var o = t.gameObject.AddComponent<Outline>();
        o.effectColor = new Color(.02f, .06f, .03f, .85f);
        o.effectDistance = new Vector2(2, -2);
        return TextFit.Shrink(t);
    }

    private void Caption(string title, string detail, float hold)
    {
        captionTitle.text = Loc.T(title);
        captionDetail.text = Loc.T(detail);
        if (captionRun != null) StopCoroutine(captionRun);
        captionRun = StartCoroutine(ShowCaption(hold));
    }

    private IEnumerator ShowCaption(float hold)
    {
        for (float t = caption.alpha; t < 1; t += Time.deltaTime / .3f) { caption.alpha = t; yield return null; }
        caption.alpha = 1;
        yield return new WaitForSeconds(hold);
        for (float t = 1; t > 0; t -= Time.deltaTime / .6f) { caption.alpha = t; yield return null; }
        caption.alpha = 0;
        captionRun = null;
    }

    private void Play(AudioClip clip, float volume, float pitch = 1f)
    {
        if (clip == null || volume < .01f) return;
        voice.pitch = pitch;
        voice.PlayOneShot(clip, volume * WorkshopTitleMenu.SfxVolume);
    }

    private float Near(Vector3 at, float full, float none)
    {
        float d = Vector3.Distance(at, walker.transform.position);
        return Mathf.Clamp01(1 - (d - full) / (none - full));
    }

    // ---------- the trees ----------

    private Needle TakeNeedle()
    {
        foreach (var n in needles) if (n.mode == 0) return n;
        if (needlePrefab == null) return null;
        var t = Instantiate(needlePrefab, transform).transform;
        t.name = "Ice needle";
        foreach (var r in t.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var needle = new Needle { t = t };
        needles.Add(needle);
        return needle;
    }

    private void FreeNeedle(Needle n)
    {
        n.mode = 0;
        n.owner = null;
        n.t.gameObject.SetActive(false);
    }

    private void Wind(Tree tree)
    {
        tree.state = TreeState.Winding;
        tree.clock = 0;
        tree.ringTurn = Random.Range(0f, 360f / RingCount);
        Play(windClip, .55f * Near(tree.foot, 4f, 22f), 1.25f);
        for (int i = 0; i < RingCount; i++)
        {
            var n = TakeNeedle();
            if (n == null) break;
            float a = (tree.ringTurn + i * 360f / RingCount) * Mathf.Deg2Rad;
            n.dir = new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a));
            n.owner = tree;
            n.mode = 1;
            n.travelled = 0;
            n.t.SetPositionAndRotation(tree.foot + n.dir * SkirtRadius * .7f * tree.scale + Vector3.up * NeedleHeight, Quaternion.LookRotation(n.dir));
            n.t.localScale = Vector3.one * NeedleSize * .1f;
            n.t.gameObject.SetActive(true);
            tree.ring.Add(n);
        }
    }

    private void Burst(Tree tree)
    {
        tree.state = TreeState.Frozen;
        tree.clock = 0;
        Play(burstClip, .8f * Near(tree.foot, 4f, 26f), Random.Range(.94f, 1.08f));
        foreach (var n in tree.ring)
        {
            n.mode = 2;
            n.pos = tree.foot + n.dir * 1.15f * SkirtRadius * tree.scale + Vector3.up * NeedleHeight;
            n.travelled = 0;
        }
        tree.ring.Clear();
        // more shoot out of the crown in every direction (they fly high over your head)
        for (int i = 0; i < 9; i++)
        {
            var n = TakeNeedle();
            if (n == null) break;
            var d = Quaternion.Euler(-Random.Range(25f, 70f), Random.Range(0f, 360f), 0) * Vector3.forward;
            n.mode = 3;
            n.owner = tree;
            n.pos = tree.foot + Vector3.up * Random.Range(2.2f, 4f) * tree.scale + new Vector3(d.x, 0, d.z) * .6f;
            n.vel = d * NeedleSpeed;
            n.life = 1.2f;
            n.t.gameObject.SetActive(true);
        }
        for (int i = 0; i < 30; i++) Glint(tree.foot + new Vector3(Random.Range(-1.2f, 1.2f), Random.Range(.2f, 4f), Random.Range(-1.2f, 1.2f)));
    }

    private void Glint(Vector3 at)
    {
        glints.Emit(new ParticleSystem.EmitParams { position = at, applyShapeToPosition = false, velocity = Random.insideUnitSphere * .4f }, 1);
    }

    private void Tint(Tree tree, float k)
    {
        if (k == tree.tint || k > 0 && Mathf.Abs(k - tree.tint) < .002f) return;
        tree.tint = k;
        if (k <= 0) // its own colours again
        {
            foreach (var r in tree.renderers) r.SetPropertyBlock(null);
            return;
        }
        for (int i = 0; i < tree.renderers.Length; i++)
        {
            tree.renderers[i].GetPropertyBlock(block);
            block.SetColor("_BaseColor", Color.Lerp(tree.baseColors[i], IceTint, k * (i == 0 ? 1f : .85f)));
            tree.renderers[i].SetPropertyBlock(block);
        }
    }

    private void RunTrees(float dt)
    {
        foreach (var tree in trees)
        {
            tree.clock += dt;
            float shiver = 0;
            switch (tree.state)
            {
                case TreeState.Winding:
                {
                    float k = Mathf.Clamp01(tree.clock / WindUp);
                    Tint(tree, Mathf.SmoothStep(0, 1, k));
                    shiver = k;
                    foreach (var n in tree.ring)
                    {
                        // the needles push out of the branches, pointing where they'll fly
                        n.t.position = tree.foot + n.dir * Mathf.Lerp(.7f, 1.15f, k) * SkirtRadius * tree.scale + Vector3.up * NeedleHeight;
                        n.t.rotation = Quaternion.LookRotation(n.dir);
                        n.t.localScale = Vector3.one * NeedleSize * Mathf.Lerp(.1f, 1f, k);
                    }
                    if (tree.clock >= WindUp) Burst(tree);
                    break;
                }
                case TreeState.Frozen:
                    Tint(tree, 1);
                    if (tree.clock >= FrozenFor) { tree.state = TreeState.Thawing; tree.clock = 0; }
                    break;
                case TreeState.Thawing:
                    Tint(tree, 1 - Mathf.Clamp01(tree.clock / ThawFor));
                    if (tree.clock >= ThawFor) { tree.state = TreeState.Resting; tree.clock = 0; }
                    break;
                case TreeState.Resting:
                    Tint(tree, 0);
                    if (tree.clock >= RestFor) tree.state = TreeState.Idle;
                    break;
                default:
                    Tint(tree, 0);
                    break;
            }
            float wobble = shiver > 0 ? Mathf.Sin(Time.time * 60f) * 1.5f * shiver : 0;
            if (wobble == 0 && !tree.shaken) continue; // (left alone while it stands still, so that Merged can have it)
            tree.shaken = wobble != 0;
            tree.t.localRotation = Quaternion.Euler(wobble, tree.yaw, wobble * .6f);
        }
    }

    private bool Dangerous(Tree tree) => tree.state == TreeState.Frozen || tree.state == TreeState.Winding && tree.clock > WindUp * .5f
                                         || tree.state == TreeState.Thawing && tree.clock < ThawFor * .6f;

    // Moves the flying needles; returns true if one hit the player.
    private bool RunNeedles(float dt, Vector3 feet)
    {
        bool hit = false;
        needleHitClock -= dt;
        foreach (var n in needles)
        {
            if (n.mode == 2)
            {
                Vector3 from = n.pos;
                float step = NeedleSpeed * dt;
                n.pos += n.dir * step;
                n.travelled += step;
                n.pos.y = Height(n.pos.x, n.pos.z) + NeedleHeight;
                n.t.position = n.pos;
                n.t.rotation = Quaternion.LookRotation(n.dir);
                n.t.localScale = Vector3.one * NeedleSize;
                bool done = n.travelled > NeedleRange || n.pos.x < XMin - 1 || n.pos.x > XMax + 1 || n.pos.z < ZMin - 1 || n.pos.z > ZMax + 1;
                // a trunk in the way stops it
                foreach (var tree in trees)
                {
                    if (tree == n.owner) continue;
                    var d = n.pos - tree.foot;
                    d.y = 0;
                    if (d.sqrMagnitude < (tree.radius * .8f) * (tree.radius * .8f))
                    {
                        done = true;
                        // a tinkle as it shatters on the bark (one at a time, or a burst would be a racket)
                        if (needleHitClock <= 0)
                        {
                            Play(needleHitClip, .35f * Near(n.pos, 3f, 18f), Random.Range(.9f, 1.2f));
                            needleHitClock = .12f;
                        }
                        break;
                    }
                }
                if (!done && walker.enabled && !hit)
                {
                    // closest pass to the player's middle, along this frame's flight
                    Vector2 a = new(from.x, from.z), b = new(n.pos.x, n.pos.z), q = new(feet.x, feet.z);
                    Vector2 ab = b - a;
                    float t = ab.sqrMagnitude > 0 ? Mathf.Clamp01(Vector2.Dot(q - a, ab) / ab.sqrMagnitude) : 0;
                    if ((a + ab * t - q).sqrMagnitude < .33f * .33f && n.pos.y > feet.y - .06f && n.pos.y < feet.y + 1.5f)
                    {
                        hit = true;
                        done = true;
                    }
                }
                if (done)
                {
                    for (int i = 0; i < 4; i++) Glint(n.pos);
                    FreeNeedle(n);
                }
            }
            else if (n.mode == 3)
            {
                n.vel += Gravity * .5f * dt;
                n.pos += n.vel * dt;
                n.life -= dt;
                n.t.position = n.pos;
                if (n.vel.sqrMagnitude > .01f) n.t.rotation = Quaternion.LookRotation(n.vel);
                n.t.localScale = Vector3.one * NeedleSize * Mathf.Clamp01(n.life * 3f);
                if (n.life <= 0) FreeNeedle(n);
            }
        }
        return hit;
    }

    // ---------- the coal ----------

    private Lump TakeLump()
    {
        Lump oldest = null;
        foreach (var l in lumps)
        {
            if (l.mode == 0) return l;
            if (l.mode == 3 && (oldest == null || l.age > oldest.age)) oldest = l;
        }
        if (lumps.Count >= 14 && oldest != null) return oldest;
        if (lumpPrefab == null) return null;
        var t = Instantiate(lumpPrefab, transform).transform;
        t.name = "Thrown coal";
        t.localScale = Vector3.one * 1.3f;
        var lump = new Lump { t = t };
        lumps.Add(lump);
        return lump;
    }

    private IEnumerator ThrowCoal()
    {
        var lump = TakeLump();
        if (lump == null) yield break;
        lump.mode = 1;
        lump.age = 0;
        lump.t.gameObject.SetActive(true);
        lump.t.position = grinch.Hand;
        grinch.Laugh(.4f);
        if (Random.value < .3f) Play(laughClip, .45f, Random.Range(.95f, 1.1f));
        yield return grinch.Throw(lump.t, hand =>
        {
            Vector3 feet = walker.transform.position;
            float flight = .75f + Vector3.Distance(hand, feet) / 42f;
            Vector3 target;
            if (Random.value < .35f)
            {
                // onto the way ahead
                target = feet + new Vector3(Random.Range(3f, 6f), 0, Random.Range(-2.5f, 2.5f));
            }
            else
            {
                Vector3 lead = feetVelocity;
                lead.y = 0;
                target = feet + lead * flight * .8f + (Vector3)(Random.insideUnitCircle * 1.6f);
                target = new Vector3(target.x, 0, target.z + Random.Range(-1.4f, 1.4f));
            }
            target.x = Mathf.Clamp(target.x, FloorX0 + .5f, FloorX1 - .5f);
            target.z = Mathf.Clamp(target.z, FloorZ0 + .5f, FloorZ1 - .5f);
            target = Ground(target.x, target.z) + Vector3.up * .12f;
            lump.mode = 2;
            lump.pos = hand;
            lump.vel = (target - hand) / flight - .5f * Gravity * flight;
            lump.spin = Random.onUnitSphere * 540f;
            marks.Emit(new ParticleSystem.EmitParams
            {
                position = target + Vector3.up * .05f, startLifetime = flight, startSize = 1.9f, startColor = new Color(.05f, .04f, .05f, 1f),
                applyShapeToPosition = false,
            }, 1);
            Play(throwClip, .6f, Random.Range(.92f, 1.08f));
        });
    }

    private void RunCoal(float dt)
    {
        foreach (var l in lumps)
        {
            if (l.mode == 2)
            {
                l.vel += Gravity * dt;
                l.pos += l.vel * dt;
                l.t.position = l.pos;
                l.t.Rotate(l.spin * dt, Space.World);
                float floor = Height(l.pos.x, l.pos.z) + .12f;
                if (l.vel.y < 0 && l.pos.y <= floor)
                {
                    l.pos.y = floor;
                    l.t.position = l.pos;
                    l.mode = 3;
                    l.age = 0;
                    Land(l.pos);
                }
            }
            else if (l.mode == 3)
            {
                l.age += dt;
                if (l.age > 14f) { l.mode = 0; l.t.gameObject.SetActive(false); }
            }
        }

        for (int i = clouds.Count - 1; i >= 0; i--)
        {
            var c = clouds[i];
            c.age += dt;
            if (c.age > CloudLife) { clouds.RemoveAt(i); continue; }
            float k = c.age / CloudLife;
            float rate = Mathf.Lerp(34f, 4f, k) * dt;
            int count = (int)rate + (Random.value < rate - (int)rate ? 1 : 0);
            float r = Mathf.Lerp(1.6f, 3.4f, Mathf.Sqrt(k));
            for (int j = 0; j < count; j++)
            {
                var off = Random.insideUnitSphere * r;
                off.y = Mathf.Abs(off.y) * .6f;
                SmokePuff(c.c + off, new Vector3(off.x, .25f, off.z) * .15f, Random.Range(1.6f, 3f), Random.Range(2.2f, 3.4f));
            }
        }
    }

    private void SmokePuff(Vector3 at, Vector3 velocity, float size, float life)
    {
        float g = Random.Range(.03f, .13f);
        smoke.Emit(new ParticleSystem.EmitParams
        {
            position = at, velocity = velocity, startSize = size, startLifetime = life, startColor = new Color(g, g, g * 1.05f, .92f),
            rotation = Random.Range(0f, 360f), applyShapeToPosition = false,
        }, 1);
    }

    // A lump hits the snow: thump, and a burst of black smoke. Too close and it blacks out your view.
    private void Land(Vector3 at)
    {
        var c = new Cloud { c = at + Vector3.up * .8f };
        clouds.Add(c);
        for (int i = 0; i < 46; i++)
        {
            var d = Random.onUnitSphere;
            d.y = Mathf.Abs(d.y) * .7f;
            SmokePuff(at + Vector3.up * .4f + d * .3f, d * Random.Range(2.5f, 5.5f), Random.Range(1f, 2.2f), Random.Range(1.4f, 2.6f));
        }
        float near = Near(at, 3f, 30f);
        Play(impactClip, .9f * near, Random.Range(.9f, 1.05f));
        var feet = walker.transform.position;
        var flat = at - feet;
        flat.y = 0;
        float d0 = flat.magnitude;
        if (d0 < 5.5f) Flash(1f, .55f);
        else if (d0 < 9f) Flash(Mathf.Lerp(.9f, .35f, (d0 - 5.5f) / 3.5f), .2f);
    }

    private void Flash(float amount, float hold)
    {
        if (amount >= .9f && blind < .5f) Play(ringClip, .5f); // ears ringing, as the world goes black
        if (amount >= blind) blind = amount;
        blindHold = Mathf.Max(blindHold, hold);
    }

    private void RunBlind(float dt)
    {
        if (blindHold > 0) blindHold -= dt;
        else blind = Mathf.MoveTowards(blind, 0, dt / 2.6f);
        // walking through a cloud that's still thick
        Vector3 eye = eyes.transform.position;
        foreach (var c in clouds)
        {
            float r = Mathf.Lerp(1.6f, 3.4f, Mathf.Sqrt(c.age / CloudLife));
            if (c.age < CloudLife * .8f && (eye - c.c).sqrMagnitude < r * r) blind = Mathf.Max(blind, .9f);
        }
        float a = blind * blind * (3 - 2 * blind); // eased: the last bit clears slowly
        blindImage.color = new Color(Soot.r, Soot.g, Soot.b, Mathf.Min(.985f, a));
    }

    // ---------- G. ----------

    private int NearestPerch(float x)
    {
        int best = 0;
        for (int i = 1; i < Perches.Length; i++) if (Mathf.Abs(Perches[i].x - x) < Mathf.Abs(Perches[best].x - x)) best = i;
        return best;
    }

    private IEnumerator LookAt(Vector3 target, float time)
    {
        Vector3 at = walker.transform.position;
        float yaw0 = walker.transform.eulerAngles.y, pitch0 = walker.Pitch;
        Vector3 look = target - (at + Vector3.up * 1.24f);
        float yaw1 = Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg;
        float pitch1 = -Mathf.Atan2(look.y, new Vector2(look.x, look.z).magnitude) * Mathf.Rad2Deg;
        for (float t = 0; t < 1; t += Time.deltaTime / time)
        {
            float k = Mathf.SmoothStep(0, 1, t);
            walker.Place(at, Quaternion.Euler(0, Mathf.LerpAngle(yaw0, yaw1, k), 0), Mathf.LerpAngle(pitch0, pitch1, k));
            yield return null;
        }
        walker.Place(at, Quaternion.Euler(0, yaw1, 0), pitch1);
    }

    private IEnumerator Shake(float time, float strength)
    {
        Vector3 at = walker.transform.position;
        var facing = walker.transform.rotation;
        float pitch = walker.Pitch;
        for (float t = 0; t < 1; t += Time.deltaTime / time)
        {
            walker.Place(at, facing * Quaternion.Euler(0, Random.Range(-1f, 1f) * strength * (1 - t), 0), pitch + Random.Range(-1f, 1f) * strength * (1 - t));
            yield return null;
        }
        walker.Place(at, facing, pitch);
    }

    private IEnumerator Zoom(float to, float time)
    {
        float from = eyes.fieldOfView;
        for (float t = 0; t < 1; t += Time.deltaTime / time) { eyes.fieldOfView = Mathf.Lerp(from, to, Mathf.SmoothStep(0, 1, t)); yield return null; }
        eyes.fieldOfView = to;
    }

    private IEnumerator RaiseSack(float to, float time)
    {
        float from = grinch.RaiseSack;
        for (float t = 0; t < 1; t += Time.deltaTime / time) { grinch.RaiseSack = Mathf.Lerp(from, to, Mathf.SmoothStep(0, 1, t)); yield return null; }
        grinch.RaiseSack = to;
    }

    private IEnumerator Intro()
    {
        Busy = true;
        walker.enabled = false;
        walker.SpeedMultiplier = 1;
        Vector3 feet = walker.transform.position;
        grinch.Show(true);
        var behind = BehindBank(Perches[0], 3f);
        grinch.Stand(behind, Perches[0] - behind);
        perch = 0;
        yield return LookAt(Perches[0] + Vector3.up * 2f, .8f);
        yield return new WaitForSeconds(.25f);
        yield return grinch.Leap(Perches[0], 4.5f, 1f, feet, () => Play(landClip, 1f));
        yield return Shake(.35f, 1.2f);
        StartCoroutine(Zoom(baseFov * .7f, .9f));
        grinch.Laugh(1.4f);
        Play(laughClip, .8f);
        yield return box.Say("Well, well, WELL. If it isn't the little shard-snatcher.");
        yield return box.Say("Three shards! THREE! Do you know how long it took me to hide those?");
        yield return box.Say("So I did a little gardening. Every spruce in this wood is cursed. Get too close and they freeze solid...");
        grinch.Laugh(1f);
        yield return box.Say("...and then they SHOOT! One prick from an ice needle and you're a popsicle. Touch a frozen tree? Same thing!");
        yield return box.Say("And did you really think I'd make it EASY? Oh no. I brought a little something.");
        StartCoroutine(RaiseSack(1, .5f));
        grinch.Laugh(.8f);
        yield return box.Say("COAL! A whole sack of it. Somebody sent me coal once, instead of a present. Now it's YOUR turn.");
        yield return box.Say("Let's see how well you dodge in the dark, slowpoke!");
        yield return box.Close();
        StartCoroutine(Zoom(baseFov, .6f));
        StartCoroutine(RaiseSack(0, .5f));
        grinch.Laugh(1.2f);
        GameProgress.Reach(Milestone.ForestEntered, StartSpot, Yaw);
        Caption("NEEDLEWOOD", "Cursed spruces wake when you come close. Find the way between them, jump any needles, and never touch a frozen tree!", 4f);
        throwClock = 2.5f;
        walker.enabled = true;
        Busy = false;
    }

    private IEnumerator Outro()
    {
        Busy = true;
        walker.enabled = false;
        walker.SpeedMultiplier = 1;
        Play(shardClip, .9f);
        GameProgress.Reach(Milestone.FourthShard, Ground(ShardXZ.x, ShardXZ.y) + Vector3.up * .06f, Yaw);
        // G. drops whatever he was doing
        if (grinchRun != null) StopCoroutine(grinchRun);
        grinchRun = null;
        grinch.Stand(Perches[perch], grinch.transform.forward); // (landing him, if he was mid-hop)
        foreach (var l in lumps) if (l.mode == 1 || l.mode == 2) { l.mode = 0; l.t.gameObject.SetActive(false); }
        marks.Clear();
        yield return shard.Take(eyes);
        // the curse goes with him: the spruces thaw out for good
        foreach (var tree in trees)
        {
            foreach (var n in tree.ring) FreeNeedle(n);
            tree.ring.Clear();
            if (tree.state != TreeState.Idle) { tree.state = TreeState.Thawing; tree.clock = 0; }
        }
        Vector3 feet = walker.transform.position;
        // G. comes along the bank to have his say
        int near = NearestPerch(feet.x);
        if (near != perch)
        {
            perch = near;
            yield return grinch.Leap(Perches[near], 2.4f, .7f, feet, () => Play(landClip, .7f));
        }
        StartCoroutine(Zoom(baseFov * .8f, 1f));
        yield return LookAt(grinch.transform.position + Vector3.up * 2f, .7f);
        yield return box.Say("GRRRR! Four! FOUR shards, you pesky little shard-snatcher!");
        yield return box.Say("You think you're winning? There are eight more out there, and the clock is ticking, slowpoke.");
        yield return box.Say("...Fifty years ago I wrote somebody a letter. My very best handwriting. And what did I get back? A lump of coal and a shut door.");
        yield return box.Say("Go on, ask your jolly old man in the red coat. Ask him who he left out in the cold.");
        grinch.Laugh(1f);
        Play(laughClip, .8f, .92f);
        yield return box.Say("This isn't over, elf. I'll be back! You'll see. I'LL BE BACK!");
        yield return box.Close();
        StartCoroutine(Zoom(baseFov, 1.4f));
        // ...and off the back of the bank, out of sight
        var off = BehindBank(grinch.transform.position, 2f);
        yield return grinch.Leap(off, 3.5f, 1f, off + (off - grinch.transform.position));
        grinch.Show(false);
        // with the curse gone, G.'s ice gate can't hold
        yield return ShatterGate();
        Caption("FOURTH SHARD!", "G.'s ice gate has shattered: the way east is open.", 3.4f);
        walker.enabled = true;
        Busy = false;
    }

    // ---------- getting frozen ----------

    private IEnumerator FreezeSolid(string title, string detail)
    {
        Busy = true;
        walker.enabled = false;
        walker.SpeedMultiplier = 1;
        Play(freezeClip, 1f);
        Vector3 p = walker.transform.position;
        var facing = walker.transform.rotation;
        float pitch = walker.Pitch;
        for (int i = 0; i < 40; i++) Glint(p + new Vector3(Random.Range(-.5f, .5f), Random.Range(.2f, 1.4f), Random.Range(-.5f, .5f)));
        for (float t = 0; t < 1; t += Time.deltaTime / .3f)
        {
            var shiver = new Vector3(Random.Range(-1f, 1f), 0, Random.Range(-1f, 1f)) * .012f * (1 - t);
            walker.Place(p + shiver, facing, pitch + Random.Range(-1f, 1f) * (1 - t));
            frost.color = new Color(.55f, .82f, 1f, .55f * Mathf.SmoothStep(0, 1, t));
            yield return null;
        }
        yield return wipe.Run(title, detail, Frozen,
            t => frost.color = new Color(.55f, .82f, 1f, .55f + .3f * t),
            () =>
            {
                frost.color = Color.clear;
                ResetWood();
                walker.Place(StartSpot, Quaternion.Euler(0, Yaw, 0), 4f);
            },
            coverTime: .16f, hold: .25f, revealTime: .2f);
        walker.enabled = true;
        Busy = false;
    }

    // Every tree thawed, the air cleared, G. back on his first perch.
    private void ResetWood()
    {
        if (grinchRun != null) StopCoroutine(grinchRun);
        grinchRun = null;
        foreach (var n in needles) FreeNeedle(n);
        foreach (var tree in trees)
        {
            tree.ring.Clear();
            tree.state = TreeState.Idle;
            tree.clock = 0;
            tree.tint = -1;
            Tint(tree, 0);
            tree.t.localRotation = Quaternion.Euler(0, tree.yaw, 0);
        }
        foreach (var l in lumps) { l.mode = 0; l.t.gameObject.SetActive(false); }
        clouds.Clear();
        smoke.Clear();
        marks.Clear();
        glints.Clear();
        blind = blindHold = 0;
        blindImage.color = Color.clear;
        perch = 0;
        throwClock = 4f; // (a moment to get going after being sent back)
        bool here = GameProgress.Has(Milestone.ForestEntered) && !GameProgress.Has(Milestone.FourthShard);
        grinch.Show(here);
        if (here) grinch.Stand(Perches[0], new Vector3(0, 0, 1)); // (on the bank, facing into the wood)
    }

    // ---------- state ----------

    public void Restore()
    {
        StopAllCoroutines();
        captionRun = null;
        Busy = false;
        caption.alpha = 0;
        frost.color = Color.clear;
        box.Clear();
        eyes.fieldOfView = baseFov;
        grinch.RaiseSack = 0;
        ResetWood();
        shard.Restore(GameProgress.Has(Milestone.FourthShard));
        SetGate(!GameProgress.Has(Milestone.FourthShard));
    }

    private void Update()
    {
        if (walker == null || Time.timeScale == 0) return;
        float dt = Time.deltaTime;
        Vector3 p = walker.transform.position;
        feetVelocity = Vector3.Lerp(feetVelocity, (p - lastFeet) / Mathf.Max(dt, 1e-4f), dt * 6f);
        lastFeet = p;
        bool here = Inside(p);

        grinch.Talk = box.Talk;
        grinch.Watch(p, dt);
        RunTrees(dt);
        pricked = RunNeedles(dt, p) || pricked;
        RunCoal(dt);
        RunBlind(dt);
        glintClock += dt * 30f;
        for (; glintClock >= 1; glintClock--)
        {
            var tree = trees[Random.Range(0, trees.Count)];
            if (tree.tint > .5f) Glint(tree.foot + new Vector3(Random.Range(-1.3f, 1.3f), Random.Range(.3f, 4.5f), Random.Range(-1.3f, 1.3f)) * tree.scale);
        }

        if (Busy || !walker.enabled || SmogHollow.Busy) { pricked = false; return; }
        if (!GameProgress.Has(Milestone.SmokeCleared) || !here) { pricked = false; return; }
        if (!GameProgress.Has(Milestone.ForestEntered))
        {
            pricked = false;
            if (p.x > IntroX) StartCoroutine(Intro());
            return;
        }
        if (GameProgress.Has(Milestone.FourthShard)) { pricked = false; return; }

        if (pricked)
        {
            pricked = false;
            StartCoroutine(FreezeSolid("PRICKED!", "An ice needle froze you solid. Back to the edge of Needlewood"));
            return;
        }
        foreach (var tree in trees)
        {
            var d = tree.foot - p;
            d.y = 0;
            float dist = d.magnitude;
            if (tree.state == TreeState.Idle && dist < Trigger * tree.scale) Wind(tree);
            if (Dangerous(tree) && dist < tree.radius + .25f + .14f)
            {
                StartCoroutine(FreezeSolid("FROZEN SOLID!", "You touched a frozen spruce. Back to the edge of Needlewood"));
                return;
            }
        }

        if (shard.InReach(p, 1.4f))
        {
            StartCoroutine(Outro());
            return;
        }

        // G. keeps level with you along the mountain, and keeps the coal coming
        if (!grinch.Busy)
        {
            int want = NearestPerch(p.x);
            if (want != perch && Mathf.Abs(Perches[perch].x - p.x) > 4.5f)
            {
                perch = want;
                grinchRun = StartCoroutine(grinch.Leap(Perches[want], 2.4f, .7f, p, () => Play(landClip, .55f * Near(Perches[want], 5f, 30f), Random.Range(.95f, 1.1f))));
                throwClock = Mathf.Max(throwClock, 1.2f);
            }
            else if ((throwClock -= dt) <= 0)
            {
                throwClock = Random.Range(2.8f, 4f);
                grinchRun = StartCoroutine(ThrowCoal());
            }
        }
    }

    private void OnDestroy() => Busy = false;
}
