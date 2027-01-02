using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Howling Ledge: G. has frozen his door shut, so something has to melt it. An arrow in the snow points left of the door,
// where a narrow ledge (LedgePath.cs) runs round the mountainside.
//   - the wind comes down off the peak in gusts and pushes you out over the drop: a howl warns you, and there are slabs of
//     rock to wait behind. Two plank bridges have nothing to hide behind at all,
//   - but waiting means standing still, and then G.'s dog creeps up (LedgeDog.cs). He takes a boot and drops it further
//     along; you hobble until you've picked it up again. Falling off gets it back too,
//   - the tenth shard is half way, and its cold light keeps the ledge iced over until you take it; sticks and G.'s lighter at the far end,
//   - then all the way back, to light a fire beside the door and fan it until the ice is gone. The dog's still about.
// It starts with the ninth shard, which falls out of G.'s sack at the top of Bauble Slope.
// Models: Resources/Props/HowlingLedge.fbx (ArtSource/HowlingLedge.blend).
internal sealed class HowlingLedge : MonoBehaviour
{
    public static HowlingLedge Instance { get; private set; }
    public static bool Busy { get; private set; }

    // Has the ninth shard fallen out of G.'s sack yet? (He talks first.)
    public static bool ShardOut => Instance == null || Instance.dropping || !Instance.ninth.Taken;

    private const float WindFrom = 15f, WindTo = 139f;     // nowhere to be blown off before and after that
    private const float Warning = 1.6f, Blow = 2.9f, Push = 4.1f;
    private const float SlabU = .75f;
    private static readonly float[] Slabs = { 21f, 33.5f, 50f, 61f, 76f, 88f, 100.5f, 116f, 123.5f, 136.5f };
    private static readonly float[] Outward = { 50f, 116f }, Homeward = { 100.5f, 76f, 33.5f }; // checkpoints
    private const float FireS = -7f, FireU = 2.7f;
    private const float FanTime = 17f;                     // seconds of fanning to melt the door
    private const float Bootless = .6f;
    private const float MouthS = 1.6f;                     // the ice across the start of it, until you've got the ninth
    private const float IceS = 80f;                        // the ice across the ledge, just past the tenth shard

    public static readonly Vector3 NinthAt = new(16.6f, IcyMountain.Height(-286.4f) + 1f, -286.4f);
    public static readonly Vector3 StartAt = new(17.5f, IcyMountain.Height(-284.6f) + .1f, -284.6f);

    private WorkshopWalker walker;
    private Camera eyes;
    private Font font;
    private WorkshopTutorial tutorial;
    private StageCaption caption;
    private ScreenWipe wipe;
    private Material puff;
    private GameObject kit;
    private StarShard ninth, tenth;
    private LedgeDog dog;
    private Transform boot, sticks, lighter, held, fire, fireSticks, arrow;
    private Ice mouthIce, midIce;           // nobody goes round the corner without the ninth shard, or past the tenth
    private Light fireLight, bootGlow;
    private ParticleSystem flame, smoke, streaks, flurry, steam;
    private AudioSource howl, crackle;
    private readonly List<Transform> flags = new();
    private readonly Dictionary<string, Material> paints = new();
    private readonly Dictionary<string, AudioClip> clips = new();
    private Coroutine scene;

    private float windClock, calm, gust;    // windClock counts up from the start of a warning; below 0 it's calm
    private float still, melt, fan, limp, sniff, shake;
    private bool bootGone, bootDown, metDog, toldWind, toldIce, toldMouth, dropping;
    private int fireStage;                  // 0 nothing, 1 sticks laid, 2 burning
    private float checkS;
    private Vector3 lastFeet;

    private Text windText, bootText;
    private CanvasGroup bootHud, meltHud;
    private Image bootIcon;
    private RectTransform meltBar;

    // A row of big crystals right across the path, held up by a star shard's cold light: take the shard and it shatters.
    private sealed class Ice
    {
        public float s;
        public BoxCollider solid;
        public readonly List<(Transform t, Vector3 at, Quaternion turn)> parts = new();
    }

    public static HowlingLedge Begin(WorkshopWalker walker, Camera eyes, Font font, WorkshopTutorial tutorial)
    {
        var stage = new GameObject("Howling Ledge Logic").AddComponent<HowlingLedge>();
        stage.walker = walker;
        stage.eyes = eyes;
        stage.font = font;
        stage.tutorial = tutorial;
        Instance = stage;
        stage.Build();
        stage.Restore();
        return stage;
    }

    private void OnDestroy()
    {
        if (Instance != this) return;
        Instance = null;
        Busy = false;
    }

    // Label for a manual save here (null = not here).
    public static string PlaceAt(Vector3 p)
    {
        if (!Here(p, out float s, out _) || s < 2f) return null;
        return s > LedgePath.CampS - 4f ? "End of the Howling Ledge" : "Howling Ledge";
    }

    private static bool Here(Vector3 p, out float s, out float u)
    {
        s = u = 0;
        if (p.y < 40f || p.x < IcyMountain.X - 14f || p.z > -240f) return false;
        LedgePath.From(p, out s, out u);
        return s > -26f && s < LedgePath.Length + 3f && Mathf.Abs(u) < 9f;
    }

    // ---------- building ----------

    private Material Paint(Material from)
    {
        if (paints.TryGetValue(from.name, out var m)) return m;
        return paints[from.name] = StageKit.Toon(from.name, from.GetColor("_BaseColor"));
    }

    // One of the kit's models under a pivot of its own, at the place it has in the kit.
    private Transform Piece(string part, Transform parent)
    {
        var pivot = new GameObject(part).transform;
        pivot.SetParent(parent, false);
        var source = kit != null ? kit.transform.Find(part) : null;
        if (source == null) return pivot;
        pivot.localPosition = kit.transform.rotation * Vector3.Scale(kit.transform.localScale, source.localPosition);
        var body = Instantiate(source.gameObject, pivot).transform;
        body.localPosition = Vector3.zero;
        body.localRotation = kit.transform.rotation * source.localRotation;
        body.localScale = Vector3.Scale(kit.transform.localScale, source.localScale);
        foreach (var r in body.GetComponentsInChildren<Renderer>())
        {
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++) mats[i] = Paint(mats[i]);
            r.sharedMaterials = mats;
        }
        return pivot;
    }

    private BoxCollider Solid(string name, Vector3 at, Vector3 size, float yaw)
    {
        var c = new GameObject(name).AddComponent<BoxCollider>();
        c.transform.SetParent(transform, false);
        c.transform.SetPositionAndRotation(at, Quaternion.Euler(0, yaw, 0));
        c.size = size;
        return c;
    }

    private void Build()
    {
        puff = Resources.Load<Material>("Materials/PowderPuff");
        kit = Resources.Load<GameObject>("Props/HowlingLedge");
        caption = StageCaption.Create(transform, font);
        wipe = ScreenWipe.Create(transform, font);

        BuildWalls();
        BuildRocksAndBridges();
        mouthIce = BuildIce(MouthS, 9);
        midIce = BuildIce(IceS, 10);
        BuildFlags();
        BuildArrow();
        BuildCamp();
        BuildFire();
        BuildWind();
        BuildHud();

        ninth = StarShard.Create(transform, "Ninth shard", NinthAt, puff);
        tenth = StarShard.Create(transform, "Tenth shard", LedgePath.At(LedgePath.MidS - 3.2f, 1.6f, 1.05f), puff);

        boot = Piece("Boot", transform);
        bootGlow = new GameObject("Boot glow").AddComponent<Light>();
        bootGlow.transform.SetParent(boot, false);
        bootGlow.transform.localPosition = Vector3.up * .7f;
        bootGlow.type = LightType.Point;
        bootGlow.color = new Color(1f, .7f, .4f);
        bootGlow.range = 3.5f;
        bootGlow.intensity = 1.6f;

        dog = LedgeDog.Create(transform, Piece);
        dog.Appeared = d =>
        {
            Snow(d.transform.position, 26);
            Play("Ledge/Dive", .5f, 1.15f, d.transform.position);
            Play("Ledge/Bark", .75f, Random.Range(.95f, 1.08f), d.transform.position);
            if (metDog) return;
            metDog = true;
            caption.Show("G.'S DOG!", "Max creeps up on you when you stand still. Keep moving, or he'll have your boot!", 5f);
        };
        dog.Dived = d => { Snow(d.transform.position, 40); Play("Ledge/Dive", .9f, Random.Range(.95f, 1.08f), d.transform.position); };
        dog.Shooed = d => Play("Ledge/Bark", .7f, Random.Range(1.08f, 1.2f), d.transform.position);
        dog.Stolen = d =>
        {
            bootGone = true;
            bootDown = false;
            shake = 1;
            Play("Ledge/Snatch", 1f);
            boot.gameObject.SetActive(true);
            caption.Show("HEY! MY BOOT!", fireStage == 2 ? "Too cold to tend the fire in one sock. Get your boot back first!" : "Max ran off with it. Hobble after him and pick it up!", 3.5f);
        };
        dog.Dropped = d =>
        {
            bootDown = true;
            boot.SetPositionAndRotation(LedgePath.At(d.S, 0, .02f), Quaternion.Euler(0, 30f, 0));
            Play("Ledge/Bark", .8f, 1f, d.transform.position);
        };
    }

    private void BuildWalls()
    {
        for (float s = 1f; s < LedgePath.Length; s += 2.5f)
        {
            float t = Mathf.Min(s + 2.5f, LedgePath.Length + .5f);
            void Side(float sign)
            {
                Vector3 a = LedgePath.At(s, sign * (LedgePath.Half(s) + .45f)), b = LedgePath.At(t, sign * (LedgePath.Half(t) + .45f));
                var d = b - a;
                Solid("Ledge wall", (a + b) / 2 + Vector3.up * 4f, new Vector3(.4f, 26f, d.magnitude + .3f), Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg);
            }
            Side(1);
            if (s < 14f || s > LedgePath.CampS + 1f) Side(-1);
        }
        Solid("Ledge end", LedgePath.At(LedgePath.Length - .6f, 0, 4f), new Vector3(13f, 14f, .4f), LedgePath.YawAt(LedgePath.Length));
    }

    private void BuildRocksAndBridges()
    {
        for (int i = 0; i < Slabs.Length; i++)
        {
            float s = Slabs[i];
            var slab = Piece(i % 2 == 0 ? "Slab A" : "Slab B", transform);
            slab.SetPositionAndRotation(LedgePath.At(s, SlabU, -.05f), Quaternion.LookRotation(LedgePath.Out(s)));
            var c = slab.gameObject.AddComponent<BoxCollider>();
            c.center = new Vector3(0, 1f, 0);
            c.size = new Vector3(2.7f, 3.4f, .95f);
        }
        foreach (var b in LedgePath.Bridges)
        {
            int n = Mathf.RoundToInt(b.y - b.x) + 1;
            for (int i = 0; i < n; i++)
            {
                float s = b.x - .5f + (b.y - b.x + 1f) * (i + .5f) / n;
                Vector3 a = LedgePath.At(s - .5f, 0), z = LedgePath.At(s + .5f, 0);
                var plank = Piece(i % 2 == 0 ? "Planks A" : "Planks B", transform);
                plank.SetPositionAndRotation(LedgePath.At(s, 0, .06f), Quaternion.LookRotation(z - a));
                var c = plank.gameObject.AddComponent<BoxCollider>();
                c.center = new Vector3(0, -.12f, 0);
                c.size = new Vector3(LedgePath.BridgeHalf * 2, .24f, 1.12f);
            }
        }
    }

    // Wall to edge at `at` along the path.
    private Ice BuildIce(float at, int seed)
    {
        var ice = new Ice { s = at };
        var paint = new[] { StageKit.Toon("Ledge ice", new Color(.58f, .84f, .96f)), StageKit.Toon("Ledge ice dark", new Color(.4f, .68f, .88f)) };
        var rnd = new System.Random(seed);
        float R(float a, float b) => Mathf.Lerp(a, b, (float)rnd.NextDouble());
        float half = LedgePath.Half(at);
        for (int row = 0; row < 2; row++)
            for (float u = -half - .1f + row * .45f; u < half + 1.1f; u += .9f)
            {
                float r = R(.52f, .68f), h = R(2.7f, 3.7f) + row * .7f + Mathf.Max(0, u) * .25f, slant = R(.5f, 1f);
                const int N = 6;
                var v = new List<Vector3>();
                var tris = new List<int>();
                void Tri(Vector3 a, Vector3 b, Vector3 c) { int n = v.Count; v.Add(a); v.Add(b); v.Add(c); tris.Add(n); tris.Add(n + 1); tris.Add(n + 2); }
                Vector3 Rim(int i, float y, float wide) { float a = i % N * 2 * Mathf.PI / N; return new Vector3(Mathf.Sin(a) * wide, y, Mathf.Cos(a) * wide); }
                var tip = new Vector3(r * .25f, h, 0);
                for (int i = 0; i < N; i++)
                {
                    Vector3 a = Rim(i, -.8f, r * .85f), b = Rim(i + 1, -.8f, r * .85f);
                    Vector3 c = Rim(i, h - slant, r), d = Rim(i + 1, h - slant, r);
                    Tri(a, b, d); Tri(a, d, c); Tri(c, d, tip);
                }
                var mesh = new Mesh { name = "Ice crystal" };
                mesh.SetVertices(v);
                mesh.SetTriangles(tris, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                var go = new GameObject("Ice crystal");
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = paint[(ice.parts.Count + row) % 2];
                go.transform.SetPositionAndRotation(LedgePath.At(at + row * .75f, u), Quaternion.Euler(R(-9f, 9f), R(0, 60f), R(-9f, 9f)));
                ice.parts.Add((go.transform, go.transform.position, go.transform.rotation));
            }
        ice.solid = Solid("Ledge ice", LedgePath.At(at + .3f, 0, 4f), new Vector3(half * 2 + (at < 3f ? 1.4f : 9f), 16f, 1.7f), LedgePath.YawAt(at));
        return ice;
    }

    private static void ShowIce(Ice ice, bool there)
    {
        ice.solid.enabled = there;
        foreach (var (t, at, turn) in ice.parts)
        {
            t.SetPositionAndRotation(at, turn);
            t.localScale = Vector3.one;
            t.gameObject.SetActive(there);
        }
    }

    private IEnumerator BreakIce(Ice ice)
    {
        ice.solid.enabled = false;
        Play("Shatterwater/GateShatter", 1f);
        shake = Mathf.Max(shake, .5f);
        for (int i = 0; i < ice.parts.Count; i += 2) Snow(ice.parts[i].at + Vector3.up * 1.2f, 14);
        var away = LedgePath.Along(ice.s);
        for (float t = 0; t < 1.1f; t += Time.deltaTime)
        {
            for (int i = 0; i < ice.parts.Count; i++)
            {
                var (c, at, turn) = ice.parts[i];
                float side = (i * 7 % 5 - 2) * .5f;
                c.position = at + (away * (1.4f + side * .5f) + LedgePath.Out(ice.s) * side) * t + Vector3.up * (2f * t - 6f * t * t);
                c.rotation = Quaternion.AngleAxis((60f + 25f * (i % 4)) * t, Quaternion.Euler(0, 50f * i, 0) * Vector3.right) * turn;
                c.localScale = Vector3.one * (1 - Mathf.Clamp01((t - .25f) / .8f));
            }
            yield return null;
        }
        ShowIce(ice, false);
    }

    // Pennants along the edge: they show the drop, and the wind.
    private void BuildFlags()
    {
        foreach (float s in new[] { 17f, 27.5f, 36f, 48f, 56f, 67f, 82f, 93f, 102f, 114f, 120f, 130f, 140f })
        {
            var pole = Piece("Pole", transform);
            pole.SetPositionAndRotation(LedgePath.At(s, -LedgePath.Half(s) + .25f), Quaternion.Euler(0, LedgePath.YawAt(s), 0));
            var flag = Piece("Flag", pole);
            flag.localPosition = new Vector3(-.04f, 1.55f, 0);
            flags.Add(flag);
        }
    }

    // The hint on the snow beside the door: an arrow in G.'s green paint, and paw prints going the same way.
    private void BuildArrow()
    {
        arrow = new GameObject("Arrow in the snow").transform;
        arrow.SetParent(transform, false);
        Vector3 On(float x, float z) => new(x, StageKit.Ground(x, z) + .05f, z);
        void Lay(string name, Material m, List<Vector3> verts, List<int> tris)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            var go = new GameObject(name);
            go.transform.SetParent(arrow, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        var v = new List<Vector3>();
        var t = new List<int>();
        const float X = 19.6f, Z = -284.6f;
        const int Long = 26, Wide = 8;
        // (rows of quads from the tail to the tip: narrow for the shaft, then wide and tapering for the head)
        float HalfAt(float k, bool after) => k < .6f || k <= .6001f && !after ? .33f : 1.05f * (1 - (k - .6f) / .4f);
        for (int i = 0; i < Long; i++)
            for (int j = 0; j < Wide; j++)
            {
                float a = i / (float)Long, b = (i + 1f) / Long;
                if (a < .6f && b > .6f) b = .6f;
                if (i > 0 && a > .6f && (i - 1f) / Long < .6f) a = .6f;
                float ha = HalfAt(a, true), hb = HalfAt(b, false), p = j / (float)Wide * 2 - 1, q = (j + 1f) / Wide * 2 - 1;
                int n = v.Count;
                v.Add(On(X + a * 4.4f, Z + p * ha)); v.Add(On(X + b * 4.4f, Z + p * hb)); v.Add(On(X + a * 4.4f, Z + q * ha)); v.Add(On(X + b * 4.4f, Z + q * hb));
                foreach (int k in new[] { 0, 2, 1, 1, 2, 3 }) t.Add(n + k);
            }
        Lay("Arrow", StageKit.Glow("Green paint", new Color(.2f, .62f, .16f)), v, t);

        v = new List<Vector3>();
        t = new List<int>();
        void Pad(Vector3 c, float r)
        {
            int n = v.Count;
            for (int i = 0; i < 8; i++) v.Add(c + new Vector3(Mathf.Sin(i * Mathf.PI / 4), 0, Mathf.Cos(i * Mathf.PI / 4)) * r);
            for (int i = 1; i < 7; i++) { t.Add(n); t.Add(n + i); t.Add(n + i + 1); }
        }
        for (float s = -4f; s < 33f; s += .55f)
        {
            float u = -1.7f + .5f * Mathf.Sin(s * .4f) + (Mathf.Round(s / .55f) % 2 == 0 ? .14f : -.14f);
            Vector3 f = LedgePath.Along(s), o = LedgePath.Out(s), c = LedgePath.Flat(s, u);
            c.y = StageKit.Ground(c.x, c.z) + .05f;
            Pad(c, .075f);
            for (int k = -1; k <= 1; k++) Pad(c + f * (.115f - Mathf.Abs(k) * .025f) + o * (k * .065f), .033f);
        }
        // a rim of blue ice along the edge of the path, or snow against snow hides where the drop begins
        var rim = new List<Vector3>();
        var rimTris = new List<int>();
        bool joined = false;
        for (float s = 13f; s <= LedgePath.CampS + 1f; s += .75f)
        {
            if (LedgePath.OnBridge(s, .2f)) { joined = false; continue; }
            float wide = .24f + .09f * Mathf.Sin(s * 2.3f) + .06f * Mathf.Sin(s * 5.1f), half = LedgePath.Half(s);
            foreach (float e in new[] { .02f, .5f + wide })
            {
                var c = LedgePath.Flat(s, -half + e);
                rim.Add(On(c.x, c.z));
            }
            int n = rim.Count;
            if (joined) foreach (int k in new[] { -4, -2, -3, -3, -2, -1 }) rimTris.Add(n + k);
            joined = true;
        }
        Lay("Icy edge", StageKit.Glow("Icy edge", new Color(.66f, .8f, .93f)), rim, rimTris);
        Lay("Paw prints", StageKit.Glow("Paw prints", new Color(.42f, .53f, .68f)), v, t);
    }

    private void BuildCamp()
    {
        float s = LedgePath.Length - 4.2f;
        var sledge = Piece("Old sledge", transform);
        sledge.SetPositionAndRotation(LedgePath.At(s, 1.7f), Quaternion.Euler(0, LedgePath.YawAt(s) + 205f, 0));
        var c = sledge.gameObject.AddComponent<BoxCollider>();
        c.center = new Vector3(0, .5f, 0);
        c.size = new Vector3(1.3f, 1.4f, 2.5f);
        sticks = Piece("Sticks", transform);
        sticks.SetPositionAndRotation(LedgePath.At(s - 1.4f, -.9f, .03f), Quaternion.Euler(0, LedgePath.YawAt(s) + 25f, 0));
        sticks.localScale = Vector3.one * 1.25f;
        lighter = Piece("Lighter", sticks);
        lighter.localPosition = new Vector3(.1f, .3f, .05f);
        lighter.localRotation = Quaternion.Euler(-70f, 35f, 0);

        // whose sticks they are
        float bs = LedgePath.Length - 1.7f;
        var face = -LedgePath.Along(bs);
        var spot = LedgePath.At(bs, -1.1f);
        var wood = StageKit.Toon("Dog board", new Color(.47f, .3f, .17f));
        var turn = Quaternion.LookRotation(face);
        foreach (int side in new[] { -1, 1 })
            StageKit.Prim(PrimitiveType.Cube, transform, "Board post", spot + turn * new Vector3(side * 1.2f, .7f, -.08f), new Vector3(.12f, 2.2f, .12f), wood, turn);
        StageKit.Prim(PrimitiveType.Cube, transform, "Dog board", spot + Vector3.up * 1.5f, new Vector3(3f, 1f, .08f), StageKit.Toon("Keep out board", new Color(.16f, .3f, .14f)), turn);
        StageKit.Sign(transform, font, "MAX'S FETCHING STICKS.\nHANDS OFF! GOOD BOY.   - G.", spot + Vector3.up * 1.5f + face * .05f, face, 2.8f, .9f, 30, new Color(.75f, .95f, .55f));

        // carried in front of you on the way back
        held = Piece("Sticks", eyes.transform);
        held.localPosition = new Vector3(.34f, -.46f, .72f);
        held.localRotation = Quaternion.Euler(8f, 62f, 6f);
        held.localScale = Vector3.one * .62f;
        foreach (var r in held.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    private ParticleSystem Particles(string name, Transform parent, Color a, Color b, float life, float small, float big, float gravity, bool loop, int most)
    {
        var ps = new GameObject(name).AddComponent<ParticleSystem>();
        ps.transform.SetParent(parent, false);
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = loop;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(life * .6f, life);
        main.startSize = new ParticleSystem.MinMaxCurve(small, big);
        main.startColor = new ParticleSystem.MinMaxGradient(a, b);
        main.gravityModifier = gravity;
        main.maxParticles = most;
        var emission = ps.emission;
        emission.rateOverTime = 0;
        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
            new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .15f), new GradientAlphaKey(.8f, .6f), new GradientAlphaKey(0, 1) });
        fade.color = g;
        var pr = ps.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = puff;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return ps;
    }

    private void BuildFire()
    {
        fire = Piece("Campfire", transform);
        fire.position = LedgePath.At(FireS, FireU, .02f);
        fireSticks = Piece("Campfire sticks", fire);
        fireSticks.localPosition = Vector3.zero;
        var c = fire.gameObject.AddComponent<CapsuleCollider>();
        c.radius = .75f;
        c.height = 2.2f;
        c.center = Vector3.up * .5f;

        flame = Particles("Campfire flame", fire, new Color(1f, .82f, .35f, .9f), new Color(1f, .42f, .1f, .8f), .75f, .25f, .55f, -.32f, true, 160);
        flame.transform.localPosition = Vector3.up * .22f;
        var shape = flame.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = .2f;
        var main = flame.main;
        main.startSpeed = new ParticleSystem.MinMaxCurve(.1f, .5f);
        var size = flame.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.EaseInOut(0, 1, 1, .1f));
        smoke = Particles("Campfire smoke", fire, new Color(.55f, .57f, .62f, .3f), new Color(.75f, .77f, .8f, .22f), 3f, .4f, .9f, -.06f, true, 80);
        smoke.transform.localPosition = Vector3.up * .9f;
        shape = smoke.shape;
        shape.radius = .15f;
        main = smoke.main;
        main.startSpeed = new ParticleSystem.MinMaxCurve(.2f, .5f);

        fireLight = new GameObject("Campfire light").AddComponent<Light>();
        fireLight.transform.SetParent(fire, false);
        fireLight.transform.localPosition = Vector3.up * 1f;
        fireLight.type = LightType.Point;
        fireLight.color = new Color(1f, .62f, .28f);
        fireLight.range = 11f;
        crackle = Loop("Torch/Burn", fire, 3f, 16f);

        steam = Particles("Door steam", transform, new Color(.9f, .95f, 1f, .45f), new Color(1, 1, 1, .3f), 1.8f, .7f, 1.7f, -.1f, true, 160);
        steam.transform.position = IcyMountain.Cave + new Vector3(0, 1.2f, .4f);
        shape = steam.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(11f, 2f, .6f);
    }

    private AudioSource Loop(string name, Transform at, float near, float far)
    {
        var a = at.gameObject.AddComponent<AudioSource>();
        a.clip = Undertunnels.Seamless(name);
        a.loop = true;
        a.playOnAwake = false;
        a.volume = 0;
        a.spatialBlend = far > 0 ? 1 : 0;
        a.rolloffMode = AudioRolloffMode.Linear;
        a.minDistance = near;
        a.maxDistance = Mathf.Max(near + 1, far);
        return a;
    }

    private void BuildWind()
    {
        streaks = Particles("Wind streaks", transform, new Color(1, 1, 1, .5f), new Color(.85f, .93f, 1f, .35f), .9f, .05f, .11f, .05f, true, 500);
        var shape = streaks.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(16f, 6f, 1f);
        var main = streaks.main;
        main.startSpeed = new ParticleSystem.MinMaxCurve(15f, 22f);
        var pr = streaks.GetComponent<ParticleSystemRenderer>();
        pr.renderMode = ParticleSystemRenderMode.Stretch;
        pr.lengthScale = 5f;
        pr.velocityScale = .06f;
        flurry = Particles("Snow burst", transform, new Color(.95f, .97f, 1f, .9f), Color.white, .9f, .15f, .45f, 1.1f, false, 300);
        shape = flurry.shape;
        shape.shapeType = ParticleSystemShapeType.Hemisphere;
        shape.radius = .4f;
        shape.rotation = new Vector3(-90f, 0, 0);
        main = flurry.main;
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 4f);
        howl = Loop("Path/Blizzard", transform, 1f, 0);
    }

    private void Snow(Vector3 at, int count)
    {
        at.y = Mathf.Max(at.y, 0);
        LedgePath.From(at, out float s, out float u);
        flurry.transform.position = LedgePath.At(s, u, .15f);
        flurry.Emit(count);
    }

    private void BuildHud()
    {
        var canvas = StageKit.Overlay(transform, "Ledge HUD", 23);
        canvas.GetComponent<GraphicRaycaster>().enabled = false;
        windText = StageKit.Label(canvas.transform, font, "", 40, Color.white, TextAnchor.MiddleCenter, new Vector2(.5f, 0), new Vector2(0, 190), new Vector2(1100, 60));
        StageKit.Outlined(windText);

        CanvasGroup Box(string name, Vector2 at, Vector2 size)
        {
            var rt = StageKit.Rect(canvas.transform, name, new Vector2(.5f, 0), at, size);
            var group = rt.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0;
            group.blocksRaycasts = false;
            StageKit.Fill(rt, "Back", new Vector2(.5f, .5f), Vector2.zero, size, StageKit.Ink);
            return group;
        }
        bootHud = Box("Boot", new Vector2(0, 34), new Vector2(460, 84));
        bootIcon = StageKit.Fill(bootHud.transform, "Boot icon", new Vector2(0, .5f), new Vector2(18, 0), new Vector2(58, 58), StageKit.Bad);
        bootIcon.sprite = HudSprites.Boot();
        bootIcon.type = Image.Type.Simple;
        bootText = StageKit.Label(bootHud.transform, font, "", 26, StageKit.Cream, TextAnchor.MiddleLeft, new Vector2(0, .5f), new Vector2(92, 0), new Vector2(350, 60));

        meltHud = Box("Door", new Vector2(0, 236), new Vector2(460, 74));
        StageKit.Label(meltHud.transform, font, "G.'S ICE DOOR", 22, StageKit.Cream, TextAnchor.MiddleCenter, new Vector2(.5f, 1), new Vector2(0, -10), new Vector2(430, 30));
        StageKit.Fill(meltHud.transform, "Track", new Vector2(.5f, 0), new Vector2(0, 16), new Vector2(400, 12), new Color(1, 1, 1, .16f));
        meltBar = StageKit.Fill(meltHud.transform, "Ice left", new Vector2(.5f, 0), new Vector2(-200, 16), new Vector2(400, 12), new Color(.6f, .86f, 1f)).rectTransform;
        meltBar.pivot = new Vector2(0, 0);
        meltBar.anchoredPosition = new Vector2(-200, 16);
    }

    // ---------- state ----------

    public void Restore()
    {
        StopAllCoroutines();
        scene = null;
        Busy = false;
        dropping = false;
        caption.Hide();
        if (shake > 0 || bootGone) walker.Roll = 0;
        bool climbed = GameProgress.Has(Milestone.SlopeClimbed), nine = GameProgress.Has(Milestone.NinthShard),
            found = GameProgress.Has(Milestone.SticksFound), melted = GameProgress.Has(Milestone.GateMelted);
        ninth.Restore(nine || !climbed);
        tenth.Restore(GameProgress.Has(Milestone.TenthShard));
        ShowIce(mouthIce, !nine);
        ShowIce(midIce, !GameProgress.Has(Milestone.TenthShard));
        dog.Limit = GameProgress.Has(Milestone.TenthShard) ? LedgePath.Length : IceS - 2f;
        toldIce = toldMouth = false;
        arrow.gameObject.SetActive(climbed);
        GiveBoot();
        dog.Vanish(9f);
        metDog = GameProgress.Has(Milestone.TenthShard);
        toldWind = metDog;
        Calm(3f);
        still = limp = fan = shake = 0;
        sticks.gameObject.SetActive(!found);
        fireStage = melted ? 2 : 0;
        melt = melted ? 1 : 0;
        ShowFire();
        held.gameObject.SetActive(false);
        bootHud.alpha = meltHud.alpha = 0;
        windText.text = "";
        checkS = found ? LedgePath.CampS + 2f : GameProgress.Has(Milestone.TenthShard) ? LedgePath.MidS - 5f : 4f;
        lastFeet = walker.transform.position;
        if (melted) SettleDog();
    }

    private void SettleDog() => dog.Settle(FireS + 1.9f, FireU - .5f, fire.position - LedgePath.At(FireS + 1.9f, FireU - .5f));

    private void Calm(float seconds)
    {
        windClock = -seconds;
        gust = 0;
    }

    private void GiveBoot()
    {
        bootGone = bootDown = false;
        boot.SetParent(transform, false);
        boot.gameObject.SetActive(false);
        walker.Hobble = 1;
    }

    private void ShowFire()
    {
        fire.gameObject.SetActive(fireStage > 0);
        if (fireStage == 2) { if (!flame.isPlaying) { flame.Play(); smoke.Play(); } if (!crackle.isPlaying && crackle.clip != null) crackle.Play(); }
        else if (fireStage == 1) { flame.Stop(); smoke.Stop(); }
        fireLight.enabled = fireStage == 2;
        if (melt <= 0 || melt >= 1) steam.Stop();
    }

    // ---------- every frame ----------

    private void Update()
    {
        if (walker == null) return;
        float dt = Time.deltaTime;
        var p = walker.transform.position;
        bool here = Here(p, out float s, out float u) && GameProgress.Has(Milestone.SlopeClimbed);
        AnimateSounds(here, s);
        if (Time.timeScale == 0) return;
        float went = new Vector2(p.x - lastFeet.x, p.z - lastFeet.z).magnitude / Mathf.Max(dt, .001f);
        lastFeet = p;
        AnimateFire(dt);
        bool playing = here && !Busy && !BaubleSlope.Busy;
        bool nine = GameProgress.Has(Milestone.NinthShard), found = GameProgress.Has(Milestone.SticksFound), melted = GameProgress.Has(Milestone.GateMelted);
        held.gameObject.SetActive(playing && found && fireStage == 0);
        if (held.gameObject.activeSelf) held.localPosition = new Vector3(.34f, -.46f + .012f * Mathf.Sin(Time.time * (walker.IsMoving ? 9f : 1.6f)), .72f);
        bootHud.alpha = Mathf.MoveTowards(bootHud.alpha, playing && bootGone ? 1 : 0, dt * 5f);
        meltHud.alpha = Mathf.MoveTowards(meltHud.alpha, playing && fireStage == 2 && !melted && s < 6f ? 1 : 0, dt * 4f);
        AnimateBoot();
        Wind(dt, p, s, u, playing && !melted);
        if (Busy) return;
        if (!here)
        {
            if (bootGone) GiveBoot(); // (gone off somewhere without it: let them have it back)
            if (dog.Out && !dog.Resting) dog.Vanish(8f);
            return;
        }
        if (!playing || !walker.enabled) return;

        // you, by what your feet do rather than which keys are down (the wind pushing you along doesn't count)
        still = walker.IsMoving && went > .5f ? 0 : still + dt;
        if (dog.Resting) dog.Rest(dt);
        else
        {
            bool open = nine && !melted && (s > 7f && !found || found && (s > 1f || fireStage > 0 || dog.Out)) && !bootGone || dog.Carrying;
            bool wasCreeping = dog.Creeping;
            dog.Tick(dt, s, u, still > .3f, open, Slabs, SlabU);
            sniff -= dt;
            if (dog.Creeping && !wasCreeping && sniff <= 0) { sniff = 3f; Play("Ledge/Sneak", .9f, 1f, dog.transform.position); }
        }

        if (shake > 0)
        {
            shake = Mathf.Max(0, shake - dt * 1.6f);
            walker.Roll = Mathf.Sin(Time.time * 40f) * 5f * shake;
            if (shake <= 0) walker.Roll = 0;
        }
        else if (bootGone)
        {
            limp += walker.IsMoving ? dt * 7f : 0;
            walker.Roll = walker.IsMoving ? Mathf.Sin(limp) * 2.2f : Mathf.Lerp(walker.Roll, 0, dt * 6f);
        }
        walker.Hobble = bootGone ? Bootless : 1f;
        if (bootGone && bootDown)
        {
            float far = Vector3.Distance(p, boot.position);
            bootText.text = Loc.F("YOUR BOOT  ·  {0} m", Mathf.RoundToInt(far));
            tutorial?.OfferMarker(boot.position + Vector3.up * .6f, "Your boot");
            if (far < 1.25f)
            {
                GiveBoot();
                walker.Roll = 0;
                Play("Ledge/Snatch", .5f, 1.35f);
                Play("PenguinPost/Golden", .35f, 1.2f);
                caption.Show("BOOT'S BACK ON!", "Better keep moving...", 1.6f);
                dog.ComeBackIn(Random.Range(17f, 25f));
            }
        }
        else if (bootGone) bootText.text = Loc.T("Max's got your boot!");

        // over the edge
        if (s > 3f && p.y < LedgePath.Floor(s, 0) - 1.7f) { scene = StartCoroutine(Fell()); return; }

        // safe spots along the way: past each bridge (and the shards and sticks set theirs when they're taken)
        foreach (float c in found ? Homeward : Outward)
            if (found ? s < c - .5f : s > c + .5f) checkS = found ? Mathf.Min(checkS, c) : Mathf.Max(checkS, c);

        if (!nine)
        {
            if (dropping) return;
            if (!bootGone) tutorial?.OfferMarker(NinthAt, "Star shard");
            if (!toldMouth && s > MouthS - 3.4f)
            {
                toldMouth = true;
                caption.Show("ICED OVER!", "The star shard's cold light is holding this ice up. Take the shard!", 4f);
            }
            if (ninth.InReach(p, 1.3f))
                scene = StartCoroutine(TakeShard(ninth, Milestone.NinthShard, StartAt, 90f, "THE NINTH SHARD!", "Nine of twelve! And somebody left an arrow in the snow, pointing round the mountain..."));
            return;
        }
        if (!GameProgress.Has(Milestone.TenthShard) && s > IceS - .2f)
        {
            // (a save from before there was any ice here: back to the shard's side of it)
            float back = LedgePath.MidS - 5f;
            if (bootGone) { GiveBoot(); dog.Vanish(9f); }
            walker.Roll = 0;
            walker.Place(LedgePath.At(back, -.5f, .15f), Quaternion.Euler(0, LedgePath.YawAt(back), 0), 0);
            lastFeet = walker.transform.position;
            return;
        }
        if (!GameProgress.Has(Milestone.TenthShard) && !toldIce && s > IceS - 3.2f)
        {
            toldIce = true;
            caption.Show("ICED OVER!", "The star shard's cold light is holding this ice up. Take the shard!", 4f);
        }
        if (!GameProgress.Has(Milestone.TenthShard) && tenth.InReach(p, 1.3f))
        {
            checkS = LedgePath.MidS - 5f;
            scene = StartCoroutine(TakeShard(tenth, Milestone.TenthShard, LedgePath.At(checkS, -.5f, .15f), LedgePath.YawAt(checkS),
                "THE TENTH SHARD!", "Ten of twelve! And the ice has shattered. Now for something to melt that door..."));
            return;
        }
        if (!found)
        {
            if (!GameProgress.Has(Milestone.TenthShard))
            {
                if (s < 5f) tutorial?.OfferMarker(LedgePath.At(MouthS + 5f, 0, 1.5f), "Follow the arrow");
                else if (!bootGone && s > 30f) tutorial?.OfferMarker(tenth.Home, "Star shard");
                return;
            }
            if (!bootGone && s > LedgePath.CampS - 25f) tutorial?.OfferMarker(sticks.position + Vector3.up * .6f, "Sticks");
            if (Near(p, sticks.position, 2.1f))
            {
                tutorial?.OfferPrompt("Take the sticks and the lighter");
                if (Pressed()) TakeSticks(s);
            }
            return;
        }
        if (!melted) Campfire(dt, p, s);
    }

    private static bool Near(Vector3 a, Vector3 b, float range) => new Vector2(a.x - b.x, a.z - b.z).magnitude < range;
    private static bool Pressed() => Keyboard.current?.eKey.wasPressedThisFrame == true;

    // ---------- the wind ----------

    private bool Sheltered(float s, float u)
    {
        foreach (float r in Slabs) if (Mathf.Abs(s - r) < 1.5f && u < SlabU && u > SlabU - 3.2f) return true;
        return false;
    }

    private void Wind(float dt, Vector3 p, float s, float u, bool playing)
    {
        bool windy = playing && s > WindFrom - 3f && s < WindTo + 3f && GameProgress.Has(Milestone.NinthShard);
        float blow = 0;
        if (windy)
        {
            float before = windClock;
            windClock += dt;
            if (before < 0 && windClock >= 0)
            {
                Play("Ledge/Gust", .9f, Random.Range(.94f, 1.05f));
                if (!toldWind)
                {
                    toldWind = true;
                    caption.Show("HOLD ON!", "The wind wants you off this ledge. When it howls, get behind a rock!", 4f);
                }
            }
            if (windClock > Warning) blow = Mathf.Clamp01((windClock - Warning) / .35f) * Mathf.Clamp01((Warning + Blow - windClock) / .6f);
            if (windClock > Warning + Blow) Calm(Random.Range(4.2f, 6.2f));
        }
        else if (windClock > -2.5f) Calm(2.5f);
        gust = blow;

        bool safe = Sheltered(s, u), coming = windy && windClock >= 0;
        var out_ = LedgePath.Out(s);
        if (blow > 0 && !safe && s > WindFrom && s < WindTo && walker.enabled)
            walker.Carry(out_ * (Push * blow * dt));

        string say = !coming ? "" : safe ? "SAFE BEHIND THE ROCK" : windClock < Warning ? "THE WIND'S COMING!" : "HOLD ON!";
        windText.text = say.Length == 0 ? "" : Loc.T(say);
        windText.color = safe ? StageKit.Good : Color.Lerp(new Color(.7f, .9f, 1f), Color.white, Mathf.PingPong(Time.time * 5f, 1));

        // snow streaking past
        var rate = streaks.emission;
        rate.rateOverTime = !coming ? 0 : windClock < Warning ? 35 : 240 * Mathf.Max(.2f, blow);
        if (coming)
        {
            streaks.transform.SetPositionAndRotation(p + Vector3.up * 2.2f - out_ * 8f + LedgePath.Along(s) * 1f, Quaternion.LookRotation(out_ + Vector3.down * .08f));
            if (!streaks.isPlaying) streaks.Play();
        }
        // the pennants hang along the path and stream out over the drop
        float lift = !coming ? .12f : windClock < Warning ? .35f + .3f * windClock / Warning : Mathf.Lerp(.4f, 1f, blow);
        flagLift = Mathf.MoveTowards(flagLift, lift, dt * 2.5f);
        for (int i = 0; i < flags.Count; i++)
        {
            float flutter = Mathf.Sin(Time.time * Mathf.Lerp(3f, 21f, flagLift) + i * 1.7f) * Mathf.Lerp(9f, 14f, flagLift);
            // (the flag points along its own -x; the pole faces along the path, so out over the drop is its -x too, or its +x turned round)
            flags[i].localRotation = Quaternion.Euler(0, flutter, Mathf.Lerp(72f, 4f, flagLift));
        }
    }

    private float flagLift;

    private IEnumerator Fell()
    {
        Busy = true;
        walker.enabled = false;
        walker.Roll = 0;
        shake = 0;
        bool blown = gust > .05f;
        dog.Vanish(9f);
        Play("Slope/WordWhistle", .6f, .9f);
        var at = walker.transform.position;
        var rot = walker.transform.rotation;
        float pitch = walker.Pitch, fall = 0;
        yield return wipe.Run(blown ? "BLOWN OFF THE LEDGE!" : "OVER THE EDGE!",
            bootGone ? "The snow's deep down there. You climb back up... and find your boot on the way." : "The snow's deep down there. You climb back up to where it was safe.",
            default, t =>
            {
                fall += Time.unscaledDeltaTime * (6f + 26f * t);
                walker.Place(at + Vector3.down * fall, rot, Mathf.Lerp(pitch, -35f, t));
                walker.Roll = 25f * t;
            }, () =>
            {
                GiveBoot();
                walker.Roll = 0;
                float s = checkS;
                bool back = GameProgress.Has(Milestone.SticksFound);
                walker.Place(LedgePath.At(s, -.7f, .15f), Quaternion.Euler(0, LedgePath.YawAt(s) + (back ? 180f : 0), 0), 0);
                lastFeet = walker.transform.position;
                Calm(4f);
            });
        walker.enabled = true;
        Busy = false;
        scene = null;
    }

    // ---------- shards, sticks and fire ----------

    // The ninth shard falls out of G.'s sack and bounces down onto the doorstep (called from BaubleSlope as he runs inside).
    public IEnumerator DropShard(Vector3 from)
    {
        dropping = true;
        ninth.Restore(false);
        ninth.Hold();
        var m = ninth.Model;
        Vector3 floor = NinthAt - Vector3.up * .75f, a = from, mid = Vector3.Lerp(from, floor, .72f);
        mid.y = IcyMountain.Height(mid.z) + .25f;
        yield return Tumble(m, a, mid, .55f, 1.3f);
        Play("Gate/FragmentPickup", .8f, 1.2f, mid);
        yield return Tumble(m, mid, floor, .5f, 1f);
        Play("Gate/FragmentPickup", .6f, .95f, floor);
        for (float t = 0; t < 1; t += Time.deltaTime / .6f)
        {
            m.position = Vector3.Lerp(floor, NinthAt, Mathf.SmoothStep(0, 1, t));
            m.Rotate(0, 200 * Time.deltaTime, 0, Space.World);
            yield return null;
        }
        ninth.Restore(false);
        dropping = false;
    }

    private static IEnumerator Tumble(Transform m, Vector3 a, Vector3 b, float time, float high)
    {
        for (float t = 0; t < 1; t += Time.deltaTime / time)
        {
            m.position = Vector3.Lerp(a, b, t) + Vector3.up * (4 * high * t * (1 - t));
            m.Rotate(420 * Time.deltaTime, 0, 260 * Time.deltaTime, Space.World);
            yield return null;
        }
        m.position = b;
    }

    private IEnumerator TakeShard(StarShard shard, Milestone m, Vector3 back, float yaw, string heading, string line)
    {
        Busy = true;
        walker.enabled = false;
        Play("PenguinPost/Golden", .5f);
        Play("Gate/KeyRestored", .8f);
        GameProgress.Reach(m, back, yaw);
        yield return shard.Take(eyes);
        if (m == Milestone.NinthShard) yield return LookAtPath();
        StartCoroutine(BreakIce(m == Milestone.NinthShard ? mouthIce : midIce));
        if (m == Milestone.TenthShard) dog.Limit = LedgePath.Length;
        caption.Show(heading, line, 5f);
        Calm(5f);
        walker.enabled = true;
        Busy = false;
        scene = null;
    }

    // You take the ninth shard looking at the door, with the arrow and the way on out of sight to your left.
    private IEnumerator LookAtPath()
    {
        var feet = walker.transform.position;
        var d = LedgePath.At(MouthS, 0, .5f) - (feet + Vector3.up * 1.24f);
        float yaw = walker.transform.eulerAngles.y, pitch = walker.Pitch;
        float turn = Mathf.DeltaAngle(yaw, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg), down = Mathf.Clamp(-Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg, 5f, 30f);
        for (float t = 0; t < 1;)
        {
            t = Mathf.Min(1, t + Time.deltaTime / .9f);
            float k = Mathf.SmoothStep(0, 1, t);
            walker.Place(feet, Quaternion.Euler(0, yaw + turn * k, 0), Mathf.Lerp(pitch, down, k));
            yield return null;
        }
    }

    private void TakeSticks(float s)
    {
        sticks.gameObject.SetActive(false);
        Play("Gate/FragmentPickup", .8f);
        Play("Ledge/Lighter", .7f);
        checkS = LedgePath.CampS + 2f;
        GameProgress.Reach(Milestone.SticksFound, LedgePath.At(checkS, -.4f, .15f), LedgePath.YawAt(checkS) + 180f);
        caption.Show("STICKS AND A LIGHTER!", "Dry wood, and a lighter with a G on it. Get them back to his door!", 4.5f);
        dog.ComeBackIn(5f);
    }

    private void Campfire(float dt, Vector3 p, float s)
    {
        var spot = LedgePath.At(FireS, FireU);
        if (fireStage < 2)
        {
            if (!bootGone) tutorial?.OfferMarker(spot + Vector3.up * .8f, "Light a fire here");
            if (!Near(p, spot, 2.4f)) return;
            tutorial?.OfferPrompt(fireStage == 0 ? "Lay the sticks" : "Light the fire");
            if (!Pressed()) return;
            fireStage++;
            ShowFire();
            if (fireStage == 1) Play("Slope/BoxTip", .35f, 1.5f);
            else
            {
                Play("Ledge/Lighter", 1f);
                Play("Torch/Light", .8f);
                fan = 1;
                caption.Show("FAN THE FLAMES!", "Hold E by the fire to melt the door. But standing still is just what Max likes...", 5f);
                dog.ComeBackIn(3.5f);
            }
            return;
        }
        bool near = Near(p, spot, 2.6f);
        if (near && !bootGone) tutorial?.OfferPrompt("Fan the flames (hold)");
        else if (!bootGone) tutorial?.OfferMarker(spot + Vector3.up * 1f, "Fan the flames");
        // (no kneeling in the snow in one sock: the boot comes first)
        bool fanning = near && !bootGone && Keyboard.current?.eKey.isPressed == true && !walker.IsMoving;
        fan = Mathf.MoveTowards(fan, fanning ? 1 : 0, dt * (fanning ? 2.5f : 1.2f));
        if (!fanning) return;
        float before = melt;
        melt = Mathf.Min(1, melt + dt / FanTime);
        BaubleSlope.Instance?.MeltDoor(melt * .85f);
        meltBar.sizeDelta = new Vector2(400 * (1 - melt), 12);
        if (!steam.isPlaying) steam.Play();
        foreach (float crack in new[] { .3f, .6f, .85f })
            if (before < crack && melt >= crack) { Play("Shatterwater/GateCrack", .8f, Random.Range(.92f, 1.05f)); shake = Mathf.Max(shake, .35f); }
        if (melt >= 1) scene = StartCoroutine(Open());
    }

    private IEnumerator Open()
    {
        Busy = true;
        walker.enabled = false;
        walker.Roll = 0;
        shake = 0;
        dog.Vanish(99f);
        // step back and watch it go
        var at = walker.transform.position;
        var rot = walker.transform.rotation;
        float pitch = walker.Pitch;
        var d = IcyMountain.Cave + Vector3.up * 3f - (at + Vector3.up * 1.24f);
        var to = Quaternion.LookRotation(new Vector3(d.x, 0, d.z));
        float up = -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
        for (float t = 0; t < 1; t += Time.deltaTime / .7f)
        {
            walker.Place(at, Quaternion.Slerp(rot, to, Mathf.SmoothStep(0, 1, t)), Mathf.Lerp(pitch, up, t));
            yield return null;
        }
        Play("Shatterwater/GateShatter", 1f);
        for (float t = 0; t < 1; t += Time.deltaTime / 1.1f)
        {
            BaubleSlope.Instance?.MeltDoor(Mathf.Lerp(.85f, 1f, t * t));
            walker.Roll = Mathf.Sin(Time.time * 40f) * 1.6f * (1 - t);
            yield return null;
        }
        walker.Roll = 0;
        BaubleSlope.Instance?.MeltDoor(1);
        BaubleSlope.Instance?.OpenMouth(true);
        steam.Stop();
        GiveBoot();
        GameProgress.Reach(Milestone.GateMelted, StartAt, 200f);
        SettleDog();
        Play("Ledge/Bark", .7f, .95f, dog.transform.position);
        caption.Show("THE DOOR'S GONE!", "G.'s cave lies open. And Max? He just wanted somewhere warm to lie down.", 6.5f);
        walker.enabled = true;
        Busy = false;
        scene = null;
    }

    private void AnimateFire(float dt)
    {
        if (fireStage != 2) return;
        bool melted = GameProgress.Has(Milestone.GateMelted);
        float k = melted ? .55f : fan;
        var main = flame.main;
        main.startSize = new ParticleSystem.MinMaxCurve(Mathf.Lerp(.2f, .4f, k), Mathf.Lerp(.4f, .85f, k));
        main.startLifetime = new ParticleSystem.MinMaxCurve(Mathf.Lerp(.3f, .6f, k), Mathf.Lerp(.55f, 1.05f, k));
        var rate = flame.emission;
        rate.rateOverTime = Mathf.Lerp(32, 90, k);
        rate = smoke.emission;
        rate.rateOverTime = Mathf.Lerp(3, 9, k);
        rate = steam.emission;
        rate.rateOverTime = melted ? 0 : 45 * fan;
        fireLight.intensity = Mathf.Lerp(2f, 5f, k) * (1 + .14f * Mathf.Sin(Time.time * 13f) + .09f * Mathf.Sin(Time.time * 23f));
    }

    private void AnimateBoot()
    {
        if (!bootGone) return;
        bootIcon.rectTransform.localRotation = Quaternion.Euler(0, 0, 8f * Mathf.Sin(Time.time * 5f));
        if (bootDown)
        {
            boot.position = new Vector3(boot.position.x, LedgePath.Floor(BootS(), 0) + .12f + .06f * Mathf.Sin(Time.time * 3f), boot.position.z);
            boot.Rotate(0, 60f * Time.deltaTime, 0, Space.World);
        }
        else boot.SetPositionAndRotation(dog.Mouth.position - Vector3.up * .28f, dog.transform.rotation * Quaternion.Euler(0, 90f, 0));
    }

    private float BootS() { LedgePath.From(boot.position, out float s, out _); return s; }

    // ---------- sounds ----------

    private void AnimateSounds(bool here, float s)
    {
        float quiet = Time.timeScale == 0 ? .3f : 1f;
        float want = here && s > 6f ? .16f + .2f * gust : 0;
        howl.volume = Mathf.MoveTowards(howl.volume, want * WorkshopTitleMenu.SfxVolume * quiet, Time.unscaledDeltaTime * .3f);
        if (howl.volume > 0 && !howl.isPlaying && howl.clip != null) howl.Play();
        else if (howl.volume <= 0 && howl.isPlaying) howl.Stop();
        crackle.volume = fireStage == 2 ? Mathf.Lerp(.5f, .9f, fan) * WorkshopTitleMenu.SfxVolume * quiet : 0;
    }

    private void Play(string name, float volume, float pitch = 1f, Vector3? at = null)
    {
        if (!clips.TryGetValue(name, out var clip) || clip == null)
            clips[name] = clip = name.StartsWith("Ledge/") ? Undertunnels.Louder(name, .9f) : Resources.Load<AudioClip>(name);
        if (clip == null || volume * WorkshopTitleMenu.SfxVolume < .005f) return;
        var go = new GameObject("Ledge sound");
        go.transform.SetParent(transform, false);
        var a = go.AddComponent<AudioSource>();
        if (at.HasValue)
        {
            go.transform.position = at.Value;
            a.spatialBlend = 1;
            a.minDistance = 4;
            a.maxDistance = 34;
            a.rolloffMode = AudioRolloffMode.Linear;
        }
        a.pitch = pitch;
        a.PlayOneShot(clip, volume * WorkshopTitleMenu.SfxVolume);
        Destroy(go, clip.length / Mathf.Max(.1f, pitch) + .2f);
    }
}
