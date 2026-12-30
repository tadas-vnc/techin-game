using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// G.'s old tunnels: the way on from Penguin Post. G. dug them years ago so he could visit the workshop every winter
// without the elves running off screaming (he was told not to come in the end, so now they go nowhere). The penguins
// have been guarding shard 5 right on top of his hatch without knowing it; climb down it and the tunnels run all the way under the North Pole to
// the foot of Icy Mountain, with three star shards on the way:
//   G.'s Tunnel     - the way in, with a few pits to hop and G.'s note by the ladder,
//   Crystal Grotto  - turn crystal mirrors to lead a beam of light to G.'s ice door (shard 6 behind it), across a chasm,
//   Frost Run       - icicles and powder drifts,
//   Snore Hollow    - Mumbles the yeti is asleep on shard 7: sneak in, take it, sneak out (the noise meter),
//                     all at double speed until G.'s cursed clock is stopped (Undertunnels.Clock.cs),
//   G.'s Express    - an old mine cart down G.'s rail line: jump the gaps and the coal, keep your head down under the
//                     low beams, pick the right points at the junctions (shard 8 at the last stop...
//   The chase       - ...until somebody snatches it: run after them (Undertunnels.Chase.cs),
// and an old lift up to daylight, beside Icy Mountain.
//
// Everything down here is built in code along one centre line (a run of straights and arcs, laid out from under
// Penguin Post towards the mountain, 40-60 m underground). A point in the tunnels is (s, u, v): metres along the line,
// metres to its right, metres above the floor there.
internal sealed partial class Undertunnels : MonoBehaviour
{
    public static Undertunnels Instance { get; private set; }
    public static bool Busy { get; private set; }
    public static bool PlayerInside { get; private set; }

    // ---------- the centre line ----------

    private static readonly Vector2 Origin = new(-101f, 99f); // under Penguin Post
    private const float OriginYaw = 150f;                     // (heading on towards the mountain)

    // (length, turn over it in degrees; + = to the right)
    private static readonly Vector2[] Legs =
    {
        new(10, 0), new(16, 40), new(20, 0),     // G.'s Tunnel               0 .. 46
        new(54, 0),                              // Crystal Grotto           46 .. 100
        new(14, -50), new(20, 0), new(18, 35),   // Frost Run               100 .. 152
        new(52, 0),                              // Snore Hollow            152 .. 204
        new(22, -60),                            // down to the station     204 .. 226
        new(16, 0),                              // the station             226 .. 242
        new(30, 50), new(25, 0), new(25, -70),   // G.'s Express            242 .. 322
        new(40, 0),                              //   the first junction    322 .. 362
        new(30, 60), new(20, 0), new(20, -30),   //                         362 .. 432
        new(40, 0),                              //   the second junction   432 .. 472
        new(25, 40), new(23, 0),                 //                         472 .. 520
        new(26, 0),                              // the last stop           520 .. 546
        new(30, -55), new(26, 0), new(20, 40), new(16, 0), new(24, -70), new(20, 0), // the chase  546 .. 914
        new(20, 40), new(16, 0), new(24, -55), new(26, 0), new(30, 40), new(20, 0),
        new(20, -70), new(16, 0), new(20, 55), new(26, 0), new(14, 0),
        new(26, 0),                              // the lift room           914 .. 940
    };

    // (s, value) keys, eased between.
    private static readonly Vector2[] FloorKeys =
    {
        new(0, -40), new(46, -41), new(100, -41), new(152, -39.5f), new(204, -39.5f), new(226, -43), new(244, -43),
        new(270, -50), new(300, -50.5f), new(322, -49), new(362, -49), new(392, -55), new(412, -55), new(432, -53),
        new(472, -53), new(498, -58), new(546, -58),
        new(600, -60), new(660, -64), new(700, -63), new(760, -68), new(820, -66), new(880, -70), new(940, -70),
    };
    private static readonly Vector2[] WidthKeys = // half widths
    {
        new(0, 1.9f), new(44, 1.9f), new(53, 13), new(88, 13), new(94, 2.6f), new(100, 2.2f), new(150, 2.2f), new(159, 11.5f),
        new(196, 11.5f), new(203, 2.2f), new(226, 2.2f), new(229, 3.6f), new(240, 3.6f), new(247, 2.9f), new(318, 2.9f),
        new(324, 6.5f), new(358, 6.5f), new(364, 2.9f), new(428, 2.9f), new(434, 6.5f), new(468, 6.5f), new(474, 2.9f),
        new(518, 2.9f), new(522, 4.2f), new(540, 4.2f), new(548, 3.1f), new(908, 3.1f), new(916, 4.6f), new(940, 4.6f),
    };
    private static readonly Vector2[] HeightKeys =
    {
        new(0, 3.3f), new(44, 3.3f), new(55, 11), new(86, 11), new(94, 3.6f), new(100, 3.4f), new(150, 3.6f), new(160, 9.5f),
        new(194, 9.5f), new(203, 3.4f), new(226, 3.4f), new(229, 4.2f), new(240, 4.2f), new(246, 4.4f), new(518, 4.4f),
        new(522, 5), new(542, 5), new(550, 4.2f), new(906, 4.2f), new(916, 5.2f), new(940, 5.2f),
    };
    private static readonly Vector2[] DepthKeys = // how far the rock goes on down below the floor (into the pits)
    {
        new(0, 4), new(44, 4), new(52, 8), new(90, 8), new(96, 4), new(238, 4), new(246, 16), new(518, 16), new(522, 3), new(540, 3),
        new(552, 9), new(904, 9), new(912, 3), new(940, 3),
    };

    private const float Step = .5f;
    private static readonly Vector2[] Line;   // centre line every Step metres (x, z)
    private static readonly float[] Yaw;      // heading there
    public static readonly float Length;

    // the sections
    public const float GrottoFrom = 46, GrottoTo = 100, HollowFrom = 152, HollowTo = 204, StationFrom = 226, RideFrom = 243, RideTo = 520;

    static Undertunnels()
    {
        float total = 0;
        foreach (var l in Legs) total += l.x;
        Length = total;
        int n = Mathf.RoundToInt(total / Step) + 1;
        Line = new Vector2[n];
        Yaw = new float[n];
        Vector2 p = Origin;
        float yaw = OriginYaw;
        int leg = 0;
        float into = 0;
        Line[0] = p;
        Yaw[0] = yaw;
        for (int i = 1; i < n; i++)
        {
            // half a step at the old heading, turn, half a step at the new one (exact for arcs to second order)
            float rate = Legs[Mathf.Min(leg, Legs.Length - 1)].y / Legs[Mathf.Min(leg, Legs.Length - 1)].x;
            p += Dir(yaw) * Step * .5f;
            yaw += rate * Step;
            p += Dir(yaw) * Step * .5f;
            Line[i] = p;
            Yaw[i] = yaw;
            into += Step;
            if (leg < Legs.Length && into >= Legs[leg].x - 1e-3f) { into = 0; leg++; }
        }
    }

    private static Vector2 Dir(float yaw) => new(Mathf.Sin(yaw * Mathf.Deg2Rad), Mathf.Cos(yaw * Mathf.Deg2Rad));

    private static float Key(Vector2[] keys, float s)
    {
        if (s <= keys[0].x) return keys[0].y;
        for (int i = 1; i < keys.Length; i++)
            if (s <= keys[i].x) return Mathf.Lerp(keys[i - 1].y, keys[i].y, Mathf.SmoothStep(0, 1, (s - keys[i - 1].x) / (keys[i].x - keys[i - 1].x)));
        return keys[^1].y;
    }

    public static float FloorY(float s) => Key(FloorKeys, s);
    public static float HalfWidth(float s) => Key(WidthKeys, s);
    public static float Height(float s) => Key(HeightKeys, s);
    public static float Depth(float s) => Key(DepthKeys, s);

    public static float YawAt(float s)
    {
        float f = Mathf.Clamp(s, 0, Length) / Step;
        int i = Mathf.Min((int)f, Line.Length - 2);
        return Mathf.Lerp(Yaw[i], Yaw[i + 1], f - i);
    }

    public static Vector3 Forward(float s) => Quaternion.Euler(0, YawAt(s), 0) * Vector3.forward;
    public static Vector3 Right(float s) => Quaternion.Euler(0, YawAt(s), 0) * Vector3.right;

    // The point s metres along, u to the right of the centre line and v above the floor.
    public static Vector3 At(float s, float u, float v = 0)
    {
        float f = Mathf.Clamp(s, 0, Length) / Step;
        int i = Mathf.Min((int)f, Line.Length - 2);
        var xz = Vector2.Lerp(Line[i], Line[i + 1], f - i);
        // (beyond either end, straight on)
        if (s < 0) xz += Dir(Yaw[0]) * s;
        else if (s > Length) xz += Dir(Yaw[^1]) * (s - Length);
        var r = Right(s);
        return new Vector3(xz.x + r.x * u, FloorY(s) + v, xz.y + r.z * u);
    }

    // Where p is in tunnel terms: s along, u across; v = height above the floor.
    public static float Along(Vector3 p, out float u, out float v)
    {
        var q = new Vector2(p.x, p.z);
        float best = float.PositiveInfinity, bestS = 0;
        for (int i = 0; i < Line.Length - 1; i++)
        {
            Vector2 a = Line[i], ab = Line[i + 1] - a;
            float t = Vector2.Dot(q - a, ab) / ab.sqrMagnitude;
            if (i == 0) t = Mathf.Max(t, -4f); else if (i == Line.Length - 2) t = Mathf.Min(t, 1 + 4f); else t = Mathf.Clamp01(t);
            float d = (a + ab * t - q).sqrMagnitude;
            if (d < best) { best = d; bestS = (i + t) * Step; }
        }
        var c = At(bestS, 0);
        u = Vector3.Dot(p - c, Right(bestS));
        v = p.y - c.y;
        return bestS;
    }

    public static bool Inside(Vector3 p)
    {
        if (p.y > -20f) return false; // (quick: nothing down here comes near the snow)
        float s = Along(p, out float u, out float v);
        return s > -1 && s < Length + 1 && Mathf.Abs(u) < HalfWidth(s) + 2f && v > -Depth(s) - 3f && v < Height(s) + 2f;
    }

    public static Vector3 SpawnAt(float s, float u = 0) => At(s, u, .05f);

    // ---------- milestones ----------

    // Where each milestone down here puts you back (a fall, an icicle, a wake-up, a crash, or loading its autosave).
    public static Vector3 Spawn(Milestone m) => m switch
    {
        Milestone.TunnelsEntered => SpawnAt(2.5f),
        Milestone.GrottoEntered => SpawnAt(51f),
        Milestone.GrottoLit => SpawnAt(86f, 3f),
        Milestone.SixthShard => SpawnAt(98.5f),
        Milestone.HollowEntered => SpawnAt(156f),
        Milestone.SeventhShard => SpawnAt(ShardHollowS - 1.6f, ShardHollowU - .3f),
        Milestone.ClockFixed or Milestone.PhotoFound => SpawnAt(195.5f, 1f),
        Milestone.StationReached => SpawnAt(231f),
        Milestone.EighthShard => SpawnAt(ChaseTo + 5, .6f),
        Milestone.ShardStolen => SpawnAt(536.2f, -1f),
        _ => SpawnAt(2.5f),
    };

    public static float SpawnYaw(Milestone m) => YawAt(Along(Spawn(m), out _, out _));

    // Label for a manual save down here (null = not down here).
    public static string PlaceAt(Vector3 p)
    {
        if (InYard(p)) return "Foot of Icy Mountain";
        if (!Inside(p)) return null;
        float s = Along(p, out _, out _);
        if (s < GrottoFrom) return "G.'s Tunnel";
        if (s < GrottoTo) return s > DoorS ? "Behind G.'s Ice Door" : "Crystal Grotto";
        if (s < HollowFrom) return "Frost Run";
        if (s < HollowTo) return "Snore Hollow";
        if (s < RideFrom) return "G.'s Express";
        if (s < RideTo) return "G.'s Express";
        return s < ChaseFrom ? "Last Stop" : s < ChaseTo ? "The Long Tunnel" : "The Old Lift";
    }

    // ---------- the stage ----------

    private WorkshopWalker walker;
    private Camera eyes;
    private Font font;
    private WorkshopTutorial tutorial;
    private StageCaption caption;
    private ScreenWipe wipe;
    private DialogueBox talk;
    private Material puff;
    private Coroutine scene;
    private AudioClip[] caveSteps, caveJumps, caveLandings;
    private bool stepsSet;

    public static Undertunnels Begin(WorkshopWalker walker, Camera eyes, Font font, WorkshopTutorial tutorial)
    {
        var stage = new GameObject("Undertunnels Logic").AddComponent<Undertunnels>();
        stage.walker = walker;
        stage.eyes = eyes;
        stage.font = font;
        stage.tutorial = tutorial;
        Instance = stage;
        stage.Build();
        stage.Restore();
        return stage;
    }

    public void Restore()
    {
        if (scene != null) StopCoroutine(scene);
        scene = null;
        StopAllCoroutines();
        Busy = false;
        caption.Hide();
        talk.Clear();
        if (walker != null && !walker.enabled && (riding || chasing)) walker.enabled = true;
        RestoreHatch();
        RestoreGrotto();
        RestoreFrost();
        RestoreHollow();
        if (fixing) walker.Roll = 0;
        RestoreClock();
        RestoreNotes();
        RestoreMine();
        RestoreChase();
        RestoreYard();
        // A save made somewhere you can't stand (mid-ride, half way down a pit): back to its milestone's spot.
        if (walker == null) return;
        var p = walker.transform.position;
        if (Inside(p))
        {
            float s = Along(p, out float u, out float v);
            if (s > RideFrom - 1 && s < RideTo || v < -.6f || PastShutGate(s))
            {
                var m = Latest();
                walker.Place(Spawn(m), Quaternion.Euler(0, SpawnYaw(m), 0), 0);
            }
        }
    }

    // The furthest milestone reached down here (a place to send you back to).
    private static Milestone Latest()
    {
        var m = GameProgress.Reached;
        if (m > Milestone.EighthShard) m = Milestone.EighthShard;
        if (m < Milestone.TunnelsEntered) m = Milestone.TunnelsEntered;
        return m;
    }

    private void Build()
    {
        puff = Resources.Load<Material>("Materials/PowderPuff");
        caption = StageCaption.Create(transform, font);
        wipe = ScreenWipe.Create(transform, font);
        caveSteps = Resources.LoadAll<AudioClip>("Cave/Steps");
        caveJumps = Resources.LoadAll<AudioClip>("Cave/Jump");
        caveLandings = Resources.LoadAll<AudioClip>("Cave/Land");
        talk = DialogueBox.Create(transform, font, "G.'S NOTE", new Color(.1f, .14f, .08f), new Color(.6f, .85f, .45f), new Color(.22f, .4f, .15f),
            DialogueBox.MakeBlip("Note voice", 300, .2f), .5f, .05f, .3f);
        BuildRock();
        BuildLanterns();
        BuildHatch();
        BuildIntro();
        BuildGrotto();
        BuildFrost();
        BuildHollow();
        BuildClock();
        BuildMine();
        BuildChase();
        BuildYard();
        BuildNotes();
    }

    // ---------- materials ----------

    private readonly Dictionary<(string, Color, float), Material> paints = new();

    // A toon material for down here: lit by the lanterns, with only a little of the sun (none of it really reaches).
    // (The toon shader has no ambient light, so down here everything gets a faint cool glow of its own instead:
    // just enough to make out the rock between the lanterns.)
    private Material Paint(string name, Color c, float sun = .05f, float spec = -1, bool outline = true, float ambient = .075f)
    {
        if (paints.TryGetValue((name, c, sun), out var m)) return m;
        m = StageKit.Toon(name, c);
        if (m.HasProperty("_MainLightScale")) m.SetFloat("_MainLightScale", sun);
        if (m.HasProperty("_EmissionColor") && ambient > 0)
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", new Color(c.r * ambient + .01f, c.g * ambient * 1.1f + .013f, c.b * ambient * 1.3f + .025f));
        }
        if (spec >= 0 && m.HasProperty("_Spec")) m.SetFloat("_Spec", spec);
        if (!outline) m.SetShaderPassEnabled("SRPDefaultUnlit", false);
        return paints[(name, c, sun)] = m;
    }

    private Material Glowing(string name, Color c, Color glow, float sun = .05f)
    {
        var m = Paint(name, c, sun, -1, true, 0);
        if (m.HasProperty("_EmissionColor")) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", glow); }
        return m;
    }

    // ---------- bottomless pits ----------

    // Everything reaching down below the floor fades to black on the way, so a pit has no bottom to see. How far down
    // the fade goes at s (it's done well before the rock closes in underneath):
    private static float FadeDepth(float s) => Depth(s) * .45f;

    private static Material Bottomless(Material m)
    {
        if (m.HasProperty("_DepthFade")) m.SetFloat("_DepthFade", 1);
        return m;
    }

    // Marks how far down each of a thing's corners is (for a Bottomless material): `floor` is the floor's height by it.
    private static void MarkDepth(GameObject go, float floor, float fade)
    {
        var filter = go.GetComponent<MeshFilter>();
        var mesh = Instantiate(filter.sharedMesh);
        var colors = new List<Color>();
        foreach (var v in mesh.vertices) colors.Add(new Color((floor - go.transform.TransformPoint(v).y) / fade, 0, 0, 1));
        mesh.SetColors(colors);
        filter.sharedMesh = mesh;
    }

    // ---------- the rock ----------

    // Walls and ceiling: a ring of points round each cross-section (a flat floor, an arched roof, and below the floor
    // the rock going on down into the pits), roughed up with noise and faceted.
    private const int Arch = 22;

    private static List<(Vector2 p, Vector2 n)> Profile(float s)
    {
        float hw = HalfWidth(s), h = Height(s), d = Depth(s);
        var ring = new List<(Vector2, Vector2)>(Arch + 6);
        for (int k = 0; k <= Arch; k++)
        {
            float th = Mathf.PI * (1 - k / (float)Arch);
            float c = Mathf.Cos(th), sn = Mathf.Max(0, Mathf.Sin(th));
            float u = hw * Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), .55f);
            float v = h * Mathf.Pow(sn, .7f);
            ring.Add((new Vector2(u, v), new Vector2(c / hw, sn / h).normalized));
        }
        ring.Add((new Vector2(hw * 1.0f, -d * .45f), Vector2.right));
        ring.Add((new Vector2(hw * .85f, -d), new Vector2(.4f, -1).normalized));
        ring.Add((new Vector2(-hw * .85f, -d), new Vector2(-.4f, -1).normalized));
        ring.Add((new Vector2(-hw * 1.0f, -d * .45f), Vector2.left));
        return ring;
    }

    private static float Rough(Vector3 p, float scale)
    {
        float a = Mathf.PerlinNoise(p.x * .37f + 11.3f, p.z * .37f + p.y * .29f);
        float b = Mathf.PerlinNoise(p.y * .41f + 3.7f, p.x * .23f - p.z * .31f + 7.1f);
        float c = Mathf.PerlinNoise(p.x * 1.1f + p.y * .7f, p.z * 1.1f - 5.5f) * .35f;
        return (a + b + c - 1.175f) * scale;
    }

    private static float Amplitude(float s) => .22f + .07f * HalfWidth(s);

    private void BuildRock()
    {
        var plain = Bottomless(Paint("Tunnel rock", new Color(.42f, .45f, .55f), .05f, -1, false));
        var crystal = Bottomless(Paint("Grotto rock", new Color(.36f, .38f, .6f), .05f, -1, false, .09f));
        var frozen = Bottomless(Paint("Hollow rock", new Color(.55f, .62f, .74f), .05f, -1, false, .09f));
        var mine = Bottomless(Paint("Mine rock", new Color(.43f, .38f, .36f), .04f, -1, false, .055f));
        var cuts = new[] { 0f, GrottoFrom - 2, GrottoTo, HollowFrom - 4, HollowTo, StationFrom, 300, 380, 460, RideTo, ChaseFrom, FrostFrom, 730, FrostTo, 860, ChaseTo, Length };
        for (int c = 0; c < cuts.Length - 1; c++)
        {
            float a = cuts[c], b = cuts[c + 1];
            float mid = (a + b) / 2;
            var m = mid > GrottoFrom - 3 && mid < GrottoTo ? crystal : mid > HollowFrom - 5 && mid < HollowTo || InFrost(mid) ? frozen : mid > StationFrom ? mine : plain;
            var mesh = WallMesh(a, b, c == 0, c == cuts.Length - 2);
            Solid("Tunnel rock " + c, mesh, m);
        }
        var floorRock = Paint("Tunnel floor", new Color(.62f, .66f, .74f));
        var grottoFloor = Paint("Grotto floor", new Color(.55f, .6f, .82f));
        var hollowFloor = Paint("Hollow floor", new Color(.86f, .9f, .97f));
        var mineFloor = Paint("Mine floor", new Color(.5f, .45f, .42f));
        var edge = Bottomless(Paint("Floor edge", new Color(.3f, .32f, .4f), .05f, -1, false));
        var fcuts = new[] { 0f, GrottoFrom - 2, 75, GrottoTo, HollowFrom - 4, HollowTo, StationFrom, RideFrom, RideTo, ChaseFrom, FrostFrom, FrostTo, ChaseTo, Length };
        for (int c = 0; c < fcuts.Length - 1; c++)
        {
            float a = fcuts[c], b = fcuts[c + 1];
            float mid = (a + b) / 2;
            if (mid > RideFrom && mid < RideTo) continue; // (the chasm under the rails: no floor)
            var top = mid > GrottoFrom - 3 && mid < GrottoTo ? grottoFloor : mid > HollowFrom - 5 && mid < HollowTo || InFrost(mid) ? hollowFloor : mid > StationFrom ? mineFloor : floorRock;
            var (floor, rim) = FloorMesh(a, b);
            Solid("Tunnel floor " + c, floor, top);
            if (rim != null) Solid("Floor edge " + c, rim, edge);
        }
    }

    private GameObject Solid(string name, Mesh mesh, Material m, bool collide = true)
    {
        var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(transform, false);
        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        if (collide) go.AddComponent<MeshCollider>().sharedMesh = mesh;
        return go;
    }

    private static Mesh WallMesh(float from, float to, bool capStart, bool capEnd)
    {
        var verts = new List<Vector3>();
        var tris = new List<int>();
        var down = new List<Color>();
        int rings = Mathf.Max(1, Mathf.RoundToInt(to - from));
        var pts = new Vector3[rings + 1][];
        for (int i = 0; i <= rings; i++)
        {
            float s = Mathf.Lerp(from, to, i / (float)rings);
            var prof = Profile(s);
            float amp = Amplitude(s);
            var r = Right(s);
            pts[i] = new Vector3[prof.Count];
            for (int j = 0; j < prof.Count; j++)
            {
                var (p, n) = prof[j];
                var w = At(s, p.x, p.y);
                var dir = r * n.x + Vector3.up * n.y;
                // ends of the line: keep the noise off the caps' rims so they close neatly
                float k = s < .6f || s > Length - .6f ? .3f : 1f;
                pts[i][j] = w + dir * Rough(w, amp) * k;
            }
        }
        void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 axis, float sa, float sb, float sc)
        {
            var n = Vector3.Cross(b - a, c - a);
            if (Vector3.Dot(n, axis - (a + b + c) / 3) < 0) (b, c, sb, sc) = (c, b, sc, sb);
            int i0 = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c);
            down.Add(Down(a, sa)); down.Add(Down(b, sb)); down.Add(Down(c, sc));
            tris.Add(i0); tris.Add(i0 + 1); tris.Add(i0 + 2);
        }
        for (int i = 0; i < rings; i++)
        {
            float s = Mathf.Lerp(from, to, (i + .5f) / rings);
            float s0 = Mathf.Lerp(from, to, i / (float)rings), s1 = Mathf.Lerp(from, to, (i + 1f) / rings);
            var axis = At(s, 0, Height(s) * .35f);
            int n = pts[i].Length;
            for (int j = 0; j < n; j++)
            {
                int k = (j + 1) % n;
                Tri(pts[i][j], pts[i + 1][j], pts[i + 1][k], axis, s0, s1, s1);
                Tri(pts[i][j], pts[i + 1][k], pts[i][k], axis, s0, s1, s0);
            }
        }
        void Cap(int i, float s, float back)
        {
            var centre = At(s, 0, (Height(s) - Depth(s)) / 2);
            var axis = centre + Forward(s) * back;
            int n = pts[i].Length;
            for (int j = 0; j < n; j++) Tri(centre, pts[i][j], pts[i][(j + 1) % n], axis, s, s, s);
        }
        if (capStart) Cap(0, from, 1);
        if (capEnd) Cap(rings, to, -1);
        return Finish("Tunnel rock", verts, tris, down);
    }

    private static Color Down(Vector3 at, float s) => new((FloorY(s) - at.y) / FadeDepth(s), 0, 0, 1);

    private static Mesh Finish(string name, List<Vector3> verts, List<int> tris, List<Color> down)
    {
        var mesh = new Mesh { name = name };
        mesh.indexFormat = verts.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        mesh.SetVertices(verts);
        mesh.SetTriangles(tris, 0);
        mesh.SetColors(down);
        var uv = new Vector2[verts.Count];
        for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2(verts[i].x + verts[i].y, verts[i].z) * .2f;
        mesh.uv = uv;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    // Where the floor is (false over the pits, the grotto chasm, the yeti's ice holes and the whole of the rail line).
    private static bool FloorAt(float s, float u)
    {
        if (s > RideFrom && s < RideTo) return false;
        foreach (var pit in Pits) if (s > pit.x && s < pit.y) return false;
        if (s > ChasmFrom && s < ChasmTo || InChasePit(s)) return false;
        foreach (var hole in HollowHoles) if (new Vector2(s - hole.x, u - hole.y).sqrMagnitude < hole.z * hole.z) return false;
        return true;
    }

    // The walkable floor in half-metre cells, with a lip of rock down round every hole in it.
    private static (Mesh floor, Mesh rim) FloorMesh(float from, float to)
    {
        var verts = new List<Vector3>();
        var tris = new List<int>();
        var rv = new List<Vector3>();
        var rt = new List<int>();
        var rd = new List<Color>();
        const float C = .5f;
        int rows = Mathf.Max(1, Mathf.RoundToInt((to - from) / C));
        for (int i = 0; i < rows; i++)
        {
            float s0 = from + i * C, s1 = s0 + C, sc = s0 + C / 2;
            float reach = HalfWidth(sc) + Amplitude(sc) + .4f;
            int cols = Mathf.CeilToInt(reach / C);
            for (int j = -cols; j < cols; j++)
            {
                float u0 = j * C, u1 = u0 + C, uc = u0 + C / 2;
                if (!FloorAt(sc, uc)) continue;
                int b = verts.Count;
                verts.Add(At(s0, u0)); verts.Add(At(s1, u0)); verts.Add(At(s1, u1)); verts.Add(At(s0, u1));
                tris.Add(b); tris.Add(b + 1); tris.Add(b + 2); tris.Add(b); tris.Add(b + 2); tris.Add(b + 3);
                // lips where the next cell along is a hole
                void Lip(Vector3 a, Vector3 c, Vector3 into)
                {
                    int q = rv.Count;
                    float deep = FadeDepth(sc); // (down to where it's all black)
                    rv.Add(a); rv.Add(c); rv.Add(c + Vector3.down * deep); rv.Add(a + Vector3.down * deep);
                    rd.Add(Color.black); rd.Add(Color.black); rd.Add(Color.red); rd.Add(Color.red);
                    var n = Vector3.Cross(c - a, Vector3.down);
                    if (Vector3.Dot(n, into) < 0) { rt.Add(q); rt.Add(q + 2); rt.Add(q + 1); rt.Add(q); rt.Add(q + 3); rt.Add(q + 2); }
                    else { rt.Add(q); rt.Add(q + 1); rt.Add(q + 2); rt.Add(q); rt.Add(q + 2); rt.Add(q + 3); }
                }
                if (!FloorAt(sc + C, uc)) Lip(At(s1, u0), At(s1, u1), Forward(s1));
                if (!FloorAt(sc - C, uc)) Lip(At(s0, u0), At(s0, u1), -Forward(s0));
                if (Mathf.Abs(uc + C) < reach && !FloorAt(sc, uc + C)) Lip(At(s0, u1), At(s1, u1), Right(sc));
                if (Mathf.Abs(uc - C) < reach && !FloorAt(sc, uc - C)) Lip(At(s0, u0), At(s1, u0), -Right(sc));
            }
        }
        var floor = new Mesh { name = "Tunnel floor" };
        floor.indexFormat = verts.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        floor.SetVertices(verts);
        floor.SetTriangles(tris, 0);
        var uv = new Vector2[verts.Count];
        for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2(verts[i].x, verts[i].z) * .25f;
        floor.uv = uv;
        floor.RecalculateNormals();
        floor.RecalculateBounds();
        Mesh rim = null;
        if (rv.Count > 0) rim = Finish("Floor edge", rv, rt, rd);
        return (floor, rim);
    }

    // ---------- lanterns ----------

    private static readonly Color LampWarm = new(1f, .74f, .45f);
    private readonly List<(Light light, float phase, float baseI)> lamps = new();

    // A wall point at height v on one side (found by a ray from the middle, since the rock is lumpy).
    private static Vector3 WallPoint(float s, float side, float v, out Vector3 inward)
    {
        var from = At(s, 0, v);
        var dir = Right(s) * side;
        inward = -dir;
        Physics.SyncTransforms();
        foreach (var hit in Physics.RaycastAll(from, dir, HalfWidth(s) + 4f, ~0, QueryTriggerInteraction.Ignore))
            if (hit.collider.name.StartsWith("Tunnel rock")) return hit.point;
        return from + dir * HalfWidth(s);
    }

    private void Lantern(float s, float side, float v = 2.1f, float range = 8.5f, float intensity = 5f)
    {
        var wall = WallPoint(s, side, v, out var inward);
        var iron = Paint("Lantern iron", new Color(.16f, .14f, .13f));
        var flame = Glowing("Lantern flame", new Color(1f, .8f, .5f), new Color(1.6f, 1f, .45f));
        var at = wall + inward * .32f;
        var root = new GameObject("Lantern").transform;
        root.SetParent(transform, false);
        root.SetPositionAndRotation(at, Quaternion.LookRotation(inward));
        StageKit.Part(PrimitiveType.Cube, root, "Bracket", new Vector3(0, .12f, -.2f), new Vector3(.05f, .05f, .42f), iron);
        StageKit.Part(PrimitiveType.Cube, root, "Lantern top", new Vector3(0, .12f, 0), new Vector3(.2f, .05f, .2f), iron);
        StageKit.Part(PrimitiveType.Cube, root, "Lantern base", new Vector3(0, -.14f, 0), new Vector3(.2f, .05f, .2f), iron);
        StageKit.Part(PrimitiveType.Cube, root, "Lantern glass", new Vector3(0, -.01f, 0), new Vector3(.15f, .22f, .15f), flame);
        var light = new GameObject("Lantern light").AddComponent<Light>();
        light.transform.SetParent(root, false);
        light.transform.localPosition = new Vector3(0, 0, .15f);
        light.type = LightType.Point;
        light.color = LampWarm;
        light.range = range;
        light.intensity = intensity;
        light.shadows = LightShadows.None;
        lamps.Add((light, Random.Range(0f, 10f), intensity));
    }

    private void BuildLanterns()
    {
        int side = 1;
        void Run(float a, float b, float every)
        {
            for (float s = a; s < b; s += every) { Lantern(s, side); side = -side; }
        }
        Run(3, GrottoFrom - 2, 8);
        Run(GrottoTo - 4, HollowFrom - 3, 9);
        Run(HollowTo + 1, StationFrom, 8);
        // the station: a lamp each side
        Lantern(229, -1); Lantern(237, 1);
        // the rail line, high on the walls
        for (float s = RideFrom + 6; s < RideTo; s += 13) { Lantern(s, side, 2.8f, 11f, 6f); side = -side; }
        Lantern(523, -1, 2.4f, 10f); Lantern(531, 1, 2.4f, 10f); Lantern(540, -1, 2.4f, 10f);
        // the chase, and the lift room past it
        for (float s = ChaseFrom + 4; s < ChaseTo - 4; s += 11) { Lantern(s, side, 2.5f, 11f, 6f); side = -side; }
        Lantern(916, 1, 2.4f, 10f); Lantern(921, -1, 2.4f, 10f); Lantern(926, 1, 2.4f, 10f); Lantern(934, -1, 2.4f, 10f);
    }

    // ---------- every frame ----------

    private void Update()
    {
        if (walker == null) return;
        var p = walker.transform.position;
        bool inside = riding || chasing || Inside(p);
        SetInside(inside);
        UpdateSpeed(inside, p);
        float t = Time.time;
        foreach (var (light, phase, baseI) in lamps)
            light.intensity = baseI * (1f + .06f * Mathf.Sin(t * 9.1f + phase) + .04f * Mathf.Sin(t * 23.7f + phase * 2));
        AnimateGrotto();
        AnimateHollow();
        AnimateClock();
        AnimateMine();
        AnimateChase();
        if (Time.timeScale == 0) return;
        // (the noise meter only shows in Snore Hollow)
        if (meter.alpha > 0 && (!inside || !(Along(p, out _, out _) is float h && h > HollowFrom && h < HollowTo))) meter.alpha = Mathf.MoveTowards(meter.alpha, 0, Time.deltaTime * 3f);
        if (riding) { RideUpdate(); return; }
        if (chasing) { ChaseUpdate(); return; }
        if (Busy || !walker.enabled) return;
        if (!inside)
        {
            HatchUpdate(p);
            YardUpdate(p);
            return;
        }
        float s = Along(p, out float u, out float v);
        if (v < -1.3f)
        {
            scene = StartCoroutine(Fell(s));
            return;
        }
        if (s < GrottoFrom) IntroUpdate(s, u);
        else if (s < GrottoTo) GrottoUpdate(p, s, u);
        else if (s < HollowFrom) FrostUpdate(p, s, u);
        else if (s < HollowTo) HollowUpdate(p, s, u);
        else if (s < RideTo) StationUpdate(p, s, u);
        else TerminusUpdate(p, s, u);
    }

    // ---------- the dark ----------

    private bool captured;
    private Color fogBase;
    private float fogStartBase, fogEndBase;
    private bool fogOnBase;
    private static readonly Color Gloom = new(.012f, .016f, .03f);

    private void SetInside(bool inside)
    {
        if (inside != PlayerInside)
        {
            PlayerInside = inside;
            if (walker != null)
            {
                walker.StepOverride = inside ? caveSteps : null;
                walker.StepOverrideVolume = .8f;
                walker.JumpOverride = inside ? caveJumps : null;
                walker.JumpOverrideVolume = .5f;
                walker.LandOverride = inside ? caveLandings : null;
                walker.LandOverrideVolume = .6f;
                stepsSet = inside;
            }
        }
        if (inside)
        {
            if (!captured)
            {
                captured = true;
                fogBase = RenderSettings.fogColor;
                fogStartBase = RenderSettings.fogStartDistance;
                fogEndBase = RenderSettings.fogEndDistance;
                fogOnBase = RenderSettings.fog;
            }
            float s = walker != null ? Along(walker.transform.position, out _, out _) : 0;
            float wide = Mathf.InverseLerp(3, 12, HalfWidth(s));
            RenderSettings.fog = true;
            RenderSettings.fogColor = Gloom;
            RenderSettings.fogStartDistance = Mathf.Lerp(5f, 10f, wide);
            RenderSettings.fogEndDistance = Mathf.Lerp(s > ChaseFrom ? 55f : 38f, 60f, wide);
        }
        else Undarken();
    }

    private void Undarken()
    {
        if (!captured) return;
        captured = false;
        RenderSettings.fogColor = fogBase;
        RenderSettings.fogStartDistance = fogStartBase;
        RenderSettings.fogEndDistance = fogEndBase;
        RenderSettings.fog = fogOnBase;
    }

    private void OnDestroy()
    {
        NormalSpeed();
        Undarken();
        if (walker != null && stepsSet) walker.StepOverride = walker.JumpOverride = walker.LandOverride = null;
        PlayerInside = false;
        Busy = false;
        if (Instance == this) Instance = null;
    }

    // ---------- falling ----------

    private IEnumerator Fell(float s)
    {
        Busy = true;
        walker.enabled = false;
        var fall = Resources.Load<AudioClip>("Cave/Fall");
        if (fall != null) AudioSource.PlayClipAtPoint(fall, walker.transform.position, .8f * WorkshopTitleMenu.SfxVolume);
        var m = Latest();
        yield return wipe.Run("WHOOPS!", "Down into the dark... and back up again.", default, null, () => SendBack(m));
        walker.enabled = true;
        Busy = false;
        scene = null;
    }

    private void SendBack(Milestone m)
    {
        var at = Spawn(m);
        // the grotto: back to whichever side of the chasm you fell from
        if (m == Milestone.GrottoEntered && Along(walker.transform.position, out _, out _) > ChasmFrom - 1) at = SpawnAt(ChasmFrom - 2.5f);
        walker.Place(at, Quaternion.Euler(0, YawAt(Along(at, out _, out _)), 0), 0);
        ResetHazards();
    }

    private void ResetHazards()
    {
        frostIcicles?.Reset();
        noise = 0;
    }

    // ---------- the way in: the hatch the penguins' shard was sitting on ----------

    private static readonly Vector2 HatchXZ = new(-99.5f, 100.6f); // (right under star shard 5)
    private Transform hatchLid;
    private GameObject hatchOpenBits;
    private const float HatchYaw = -90f; // (the lid hinges on its north edge: it opens away from you)

    private void BuildHatch()
    {
        float g = StageKit.Ground(HatchXZ.x, HatchXZ.y);
        var log = StageKit.Toon("Hatch frame", new Color(.42f, .27f, .15f));
        var plank = StageKit.Toon("Hatch lid", new Color(.55f, .37f, .2f));
        var dark = StageKit.Toon("Hatch dark", new Color(.02f, .02f, .03f));
        var root = new GameObject("G.'s hatch").transform;
        root.SetParent(transform, false);
        root.SetPositionAndRotation(new Vector3(HatchXZ.x, g, HatchXZ.y), Quaternion.Euler(0, HatchYaw, 0));
        StageKit.Part(PrimitiveType.Cube, root, "Frame", new Vector3(0, .06f, .62f), new Vector3(1.45f, .16f, .2f), log);
        StageKit.Part(PrimitiveType.Cube, root, "Frame", new Vector3(0, .06f, -.62f), new Vector3(1.45f, .16f, .2f), log);
        StageKit.Part(PrimitiveType.Cube, root, "Frame", new Vector3(.62f, .06f, 0), new Vector3(.2f, .16f, 1.05f), log);
        StageKit.Part(PrimitiveType.Cube, root, "Frame", new Vector3(-.62f, .06f, 0), new Vector3(.2f, .16f, 1.05f), log);
        hatchOpenBits = new GameObject("Open hatch").gameObject;
        hatchOpenBits.transform.SetParent(root, false);
        StageKit.Part(PrimitiveType.Cube, hatchOpenBits.transform, "Hole", new Vector3(0, .03f, 0), new Vector3(1.06f, .05f, 1.06f), dark);
        foreach (float x in new[] { -.28f, .28f })
            StageKit.Part(PrimitiveType.Cube, hatchOpenBits.transform, "Ladder rail", new Vector3(x, .3f, .45f), new Vector3(.06f, .6f, .06f), log);
        StageKit.Part(PrimitiveType.Cube, hatchOpenBits.transform, "Ladder rung", new Vector3(0, .45f, .45f), new Vector3(.56f, .05f, .05f), log);
        var hinge = new GameObject("Lid hinge").transform;
        hinge.SetParent(root, false);
        hinge.localPosition = new Vector3(.55f, .16f, 0);
        hatchLid = hinge;
        for (int i = 0; i < 4; i++)
            StageKit.Part(PrimitiveType.Cube, hinge, "Lid plank", new Vector3(-.55f, .03f, -.4f + i * .27f), new Vector3(1.14f, .06f, .25f), plank, new Vector3(0, (i * 13) % 5 - 2, 0));
        StageKit.Part(PrimitiveType.Cube, hinge, "Lid brace", new Vector3(-.55f, .07f, 0), new Vector3(.14f, .04f, 1.06f), log);
        var pull = StageKit.Part(PrimitiveType.Cylinder, hinge, "Lid ring", new Vector3(-1f, .08f, 0), new Vector3(.16f, .015f, .16f), StageKit.Toon("Iron", new Color(.2f, .2f, .22f)));
        pull.name = "Lid ring";
    }

    private void RestoreHatch() => SetHatch(GameProgress.Has(Milestone.FifthShard) ? 1 : 0);

    private void SetHatch(float open)
    {
        hatchLid.localRotation = Quaternion.Euler(0, 0, -112f * open);
        hatchOpenBits.SetActive(open > .05f);
    }

    // Called by Penguin Post once the penguins have pointed it out.
    public IEnumerator OpenHatch()
    {
        var creak = Resources.Load<AudioClip>("Gate/GateOpen");
        if (creak != null) AudioSource.PlayClipAtPoint(creak, new Vector3(HatchXZ.x, 3, HatchXZ.y), .8f * WorkshopTitleMenu.SfxVolume);
        for (float t = 0; t < 1; t += Time.deltaTime / 1.1f) { SetHatch(Mathf.SmoothStep(0, 1, t)); yield return null; }
        SetHatch(1);
    }

    // Turns the player to look at it (their controls are off: Penguin Post is mid-scene).
    public IEnumerator LookAtHatch()
    {
        var at = walker.transform.position;
        var d = HatchTop - at;
        var from = walker.transform.rotation;
        var to = Quaternion.LookRotation(new Vector3(d.x, 0, d.z));
        float pitch = walker.Pitch, down = Mathf.Atan2(at.y + 1.24f - HatchTop.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
        for (float t = 0; t < 1; t += Time.deltaTime / .5f)
        {
            float e = Mathf.SmoothStep(0, 1, t);
            walker.Place(at, Quaternion.Slerp(from, to, e), Mathf.Lerp(pitch, down, e));
            yield return null;
        }
    }

    private Vector3 HatchTop => new(HatchXZ.x, StageKit.Ground(HatchXZ.x, HatchXZ.y), HatchXZ.y);

    private void HatchUpdate(Vector3 p)
    {
        if (!GameProgress.Has(Milestone.FifthShard) || PenguinPost.Busy) return;
        var flat = new Vector2(p.x - HatchXZ.x, p.z - HatchXZ.y);
        if (!GameProgress.Has(Milestone.TunnelsEntered) && (PenguinPost.InPost(p) || PenguinPost.InPen(p)))
            tutorial?.OfferMarker(HatchTop + Vector3.up * .8f, "G.'s hatch");
        if (flat.magnitude < 1.7f && Mathf.Abs(p.y - HatchTop.y) < 1.5f)
        {
            tutorial?.OfferPrompt("Climb down the hatch");
            if (Keyboard.current?.eKey.wasPressedThisFrame == true) scene = StartCoroutine(Descend());
        }
    }

    private IEnumerator Descend()
    {
        Busy = true;
        walker.enabled = false;
        caption.Hide();
        // look down into the hole, then down you go
        var at = walker.transform.position;
        var from = walker.transform.rotation;
        float pitch = walker.Pitch;
        var to = Quaternion.LookRotation(new Vector3(HatchXZ.x - at.x, 0, HatchXZ.y - at.z));
        for (float k = 0; k < 1; k += Time.deltaTime / .5f)
        {
            float e = Mathf.SmoothStep(0, 1, k);
            walker.Place(at, Quaternion.Slerp(from, to, e), Mathf.Lerp(pitch, 60f, e));
            yield return null;
        }
        var step = Resources.Load<AudioClip>("Wood/Steps/WoodStep1");
        yield return wipe.Run("DOWN THE HATCH", "Rung after rung, down into the dark...", default, t =>
        {
            if (step != null && Random.value < .06f) AudioSource.PlayClipAtPoint(step, walker.transform.position, .5f * WorkshopTitleMenu.SfxVolume);
        }, () =>
        {
            walker.Place(SpawnAt(2.5f), Quaternion.Euler(0, YawAt(2.5f), 0), 0);
            SetInside(true);
        }, .4f, 1.4f, .5f);
        if (!GameProgress.Has(Milestone.TunnelsEntered))
        {
            GameProgress.Reach(Milestone.TunnelsEntered, SpawnAt(2.5f), YawAt(2.5f));
            caption.Show("G.'S OLD TUNNELS", "Dark, cold and very, very long. There's a note pinned up by the ladder.", 4.5f);
        }
        walker.enabled = true;
        Busy = false;
        scene = null;
    }

    // ---------- G.'s Tunnel: the way in ----------

    // Pits right across the floor: (from, to) in s. The first three are in G.'s Tunnel, the last two in Frost Run.
    private static readonly Vector2[] Pits = { new(19.3f, 20.9f), new(27.1f, 28.9f), new(35f, 37f), new(133.1f, 134.9f), new(140.9f, 143.1f) };

    private void BuildIntro()
    {
        // the ladder back up the shaft, against the end wall
        var wood = Paint("Ladder wood", new Color(.45f, .3f, .17f));
        float s0 = .55f;
        foreach (float u in new[] { -.3f, .3f })
        {
            var rail = StageKit.Box(transform, "Ladder rail", At(s0, u, 2f), new Vector3(.07f, 4.2f, .07f), wood, YawAt(s0));
            rail.name = "Ladder rail";
        }
        for (float v = .3f; v < 3.6f; v += .35f) StageKit.Box(transform, "Ladder rung", At(s0, 0, v), new Vector3(.6f, .05f, .05f), wood, YawAt(s0));
        // a patch of daylight-ish glow up the shaft
        var shaft = Glowing("Shaft light", new Color(.3f, .35f, .45f), new Color(.25f, .3f, .4f));
        StageKit.Prim(PrimitiveType.Cylinder, transform, "Shaft", At(s0 + .2f, 0, Height(s0) - .05f), new Vector3(1.1f, .02f, 1.1f), shaft, Quaternion.identity);
        // the pits get a warning scratched on the wall before the first one
        foreach (var pit in Pits)
            if (pit.x < GrottoFrom)
                for (int i = 0; i < 3; i++)
                {
                    float u = Mathf.Lerp(-1.2f, 1.2f, i / 2f);
                    StageKit.Box(transform, "Pit plank", At(pit.x - .25f, u, -.02f), new Vector3(.25f, .05f, .5f), wood, YawAt(pit.x) + i * 7 - 7);
                }
    }

    private void IntroUpdate(float s, float u)
    {
        if (s > 6f) tutorial?.OfferMarker(At(GrottoFrom + 4, 0, 1.6f), "Onwards");
        NoteUpdate(s, u);
    }

    // ---------- the way out: the lift yard at the foot of Icy Mountain ----------

    private static readonly Rect Yard = Rect.MinMaxRect(6f, -106f, 22f, -91f);
    public static readonly Vector2 LiftXZ = new(14f, -94f);
    private static bool InYard(Vector3 p) => p.x > Yard.xMin - .3f && p.x < Yard.xMax + .3f && p.z > Yard.yMin - .3f && p.z < Yard.yMax + .3f && p.y > -5f && p.y < 30f;
    public static Vector3 YardSpawn => new(LiftXZ.x, StageKit.Ground(LiftXZ.x, LiftXZ.y - 2.2f) + .05f, LiftXZ.y - 2.2f);

    private GrinchLift yardLift;

    private void BuildYard()
    {
        SnowBanks.ClearSpruces(Rect.MinMaxRect(Yard.xMin - 3, Yard.yMin - 3, Yard.xMax + 3, Yard.yMax + 3), "G.'s lift yard");
        var wood = StageKit.Toon("Yard fence", new Color(.47f, .3f, .17f));
        var beam = StageKit.Toon("Headframe timber", new Color(.38f, .24f, .13f));
        var inside = Yard.center;
        void Side(Vector2 a, Vector2 b)
        {
            StageKit.Fence(transform, a, b, wood);
            var along = (b - a).normalized;
            var n = new Vector2(-along.y, along.x);
            if (Vector2.Dot(inside - a, n) < 0) n = -n;
            StageKit.Wall(transform, "Yard wall", a + n * .35f, b + n * .35f);
        }
        Vector2 sw = new(Yard.xMin, Yard.yMin), se = new(Yard.xMax, Yard.yMin), nw = new(Yard.xMin, Yard.yMax), ne = new(Yard.xMax, Yard.yMax);
        // (the south side has a gap where the way up the mountain begins: BaubleSlope.cs shuts it with bars)
        Side(sw, new Vector2(10.5f, Yard.yMin)); Side(new Vector2(17.5f, Yard.yMin), se); Side(se, ne); Side(ne, nw); Side(nw, sw);

        // the lift tower over the shaft, with the cage at the top of it
        float g = StageKit.Ground(LiftXZ.x, LiftXZ.y);
        var top = new Vector3(LiftXZ.x, g, LiftXZ.y);
        yardLift = GrinchLift.Create(transform, "G.'s lift", top, 180f, false, m =>
            m.name.StartsWith("Lift glow") ? StageKit.Glow("Lift lantern glow", new Color(1.9f, 1.25f, .55f)) : StageKit.Toon(m.name, m.GetColor("_BaseColor")));
        var lamp = new GameObject("Lift lantern").AddComponent<Light>();
        lamp.transform.SetParent(yardLift.transform, false);
        lamp.transform.localPosition = new Vector3(-.98f, 2.2f, 1.75f);
        lamp.type = LightType.Point;
        lamp.color = new Color(1f, .74f, .4f);
        lamp.range = 6f;
        lamp.intensity = 1.1f;
        var box = new GameObject("Lift (solid)").AddComponent<BoxCollider>();
        box.transform.SetParent(transform, false);
        box.transform.position = top + new Vector3(0, 1.3f, .35f);
        box.size = new Vector3(4.3f, 3.2f, 4f);

        // G.'s board on the south fence, beside the gap, facing into the yard
        var board = StageKit.Toon("Keep out board", new Color(.16f, .3f, .14f));
        foreach (float x in new[] { 6.5f, 10.1f }) StageKit.Box(transform, "Board post", new Vector3(x, StageKit.Ground(x, Yard.yMin + .6f) + .9f, Yard.yMin + .48f), new Vector3(.14f, 1.9f, .14f), beam);
        float bg = StageKit.Ground(8.3f, Yard.yMin + .6f);
        StageKit.Box(transform, "Keep out board", new Vector3(8.3f, bg + 1.55f, Yard.yMin + .6f), new Vector3(3.9f, .9f, .08f), board);
        StageKit.Sign(transform, font, "ICY MOUNTAIN  ·  MY CAVE.\nKEEP OUT!   - G.", new Vector3(8.3f, bg + 1.55f, Yard.yMin + .65f), Vector3.forward, 3.8f, .85f, 28, new Color(.75f, .95f, .55f));
    }

    private void RestoreYard() { }

    private void YardUpdate(Vector3 p)
    {
        if (!InYard(p)) return;
        if (!GameProgress.Has(Milestone.SlopeClimbed)) tutorial?.OfferMarker(IcyMountain.Cave + Vector3.up * 5f, "G.'s cave");
    }
}
