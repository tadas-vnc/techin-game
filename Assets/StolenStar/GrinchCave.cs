using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Inside G.'s cave, the last stage. Step through the melted door and it goes:
//   the way in          - where G. has been counting the winters nobody came,
//   the Unwrapping Machine - conveyor belts and presses over a furnace: presents in, coal out. Shard 11 powers it,
//   G.'s home           - and G. He throws everything he's got at you (GrinchCave.Boss.cs) until you've got close
//                         enough to show him the old photo from Snore Hollow, three times,
//   the ending          - the twelfth shard, the old box, and everybody who came up after you (GrinchCave.Ending.cs).
//
// It's built in code along one straight line, well out of the way of everything else (you step in and out with a wipe). A point is (s, u, v): metres in from the door,
// metres to the right, metres above the floor. The models are Resources/Props/Finale.fbx (ArtSource/Finale.blend).
internal sealed partial class GrinchCave : MonoBehaviour
{
    public static GrinchCave Instance { get; private set; }
    public static bool Busy { get; private set; }
    public static bool PlayerInside { get; private set; }

    private static readonly Vector3 Origin = new(200f, -60f, -700f);
    private static readonly Vector3 Ahead = Vector3.back, Side = Vector3.left;

    private const float HallFrom = 17f, HallTo = 76.2f;      // the furnace hall (floor only on its platforms)
    private const float HeartS = 81f, GateS = 86.5f;
    private const float CentreS = 110f, Radius = 21f, Length = 130f;
    private const float PitDepth = 9f;

    public static Vector3 At(float s, float u, float v = 0) => Origin + Ahead * s + Side * u + Vector3.up * v;
    private static float SOf(Vector3 p) => Vector3.Dot(p - Origin, Ahead);
    private static float UOf(Vector3 p) => Vector3.Dot(p - Origin, Side);

    public static bool Inside(Vector3 p)
    {
        float s = SOf(p), v = p.y - Origin.y;
        return s > -3f && s < Length + 4f && Mathf.Abs(UOf(p)) < Radius + 4f && v > -14f && v < 20f;
    }

    // Label for a manual save here (null = not here).
    public static string PlaceAt(Vector3 p)
    {
        if (!Inside(p)) return null;
        float s = SOf(p);
        return s < HallFrom ? "G.'s Cave" : s < GateS ? "G.'s Machine" : "G.'s Home";
    }

    public static Vector3 Spawn(Milestone m) => At(m >= Milestone.TwelfthShard ? 116f : m >= Milestone.PhotoShown ? 91f : m >= Milestone.EleventhShard ? 83.5f : 2.2f, 0, .1f);
    public const float SpawnYaw = 180f;

    private static float Circle(float s)
    {
        float d = s - CentreS;
        return Mathf.Sqrt(Mathf.Max(0, Radius * Radius - d * d));
    }

    private static float HalfWidth(float s)
    {
        if (s < 16f) return 4f;
        if (s < 18f) return Mathf.Lerp(4f, 7f, (s - 16f) / 2);
        if (s < 82f) return 7f;
        if (s < 86f) return Mathf.Lerp(7f, 4f, (s - 82f) / 4);
        return s < CentreS ? Mathf.Max(4f, Circle(s)) : Mathf.Max(5f, Circle(s));
    }

    private static float Height(float s)
    {
        if (s < 16f) return 5f;
        if (s < 18f) return Mathf.Lerp(5f, 9f, (s - 16f) / 2);
        if (s < 82f) return 9f;
        if (s < 86f) return Mathf.Lerp(9f, 5f, (s - 82f) / 4);
        return 5f + 10f * Circle(s) / Radius;
    }

    private static float Depth(float s) => s > HallFrom && s < HallTo ? PitDepth : 1.4f;
    private static float Amplitude(float s) => .2f + .05f * HalfWidth(s);

    private WorkshopWalker walker;
    private Camera eyes;
    private Font font;
    private WorkshopTutorial tutorial;
    private StageCaption caption;
    private ScreenWipe wipe;
    private Material puff;
    private GameObject kit;
    private Coroutine scene;
    private StarShard shard;
    private Transform gate;
    private BoxCollider gateSolid;
    private float gateUp = 1;
    private AudioClip[] caveSteps, caveJumps, caveLandings;
    private bool stepsSet;
    private float baseFov;
    private readonly Dictionary<string, AudioClip> clips = new();

    public static GrinchCave Begin(WorkshopWalker walker, Camera eyes, Font font, WorkshopTutorial tutorial)
    {
        var stage = new GameObject("Grinch Cave Logic").AddComponent<GrinchCave>();
        stage.walker = walker;
        stage.eyes = eyes;
        stage.font = font;
        stage.tutorial = tutorial;
        Instance = stage;
        stage.Build();
        stage.Restore();
        return stage;
    }

    private void Build()
    {
        puff = Resources.Load<Material>("Materials/PowderPuff");
        kit = Resources.Load<GameObject>("Props/Finale");
        baseFov = eyes.fieldOfView;
        caption = StageCaption.Create(transform, font);
        wipe = ScreenWipe.Create(transform, font);
        caveSteps = Resources.LoadAll<AudioClip>("Cave/Steps");
        caveJumps = Resources.LoadAll<AudioClip>("Cave/Jump");
        caveLandings = Resources.LoadAll<AudioClip>("Cave/Land");
        BuildRock();
        Physics.SyncTransforms();
        BuildWayIn();
        BuildMachine();
        BuildGate();
        BuildBoss();
        BuildEnding();
    }

    public void Restore()
    {
        if (scene != null) StopCoroutine(scene);
        scene = null;
        StopAllCoroutines();
        Busy = false;
        caption.Hide();
        shake = 0;
        knock = Vector3.zero;
        RestoreEnding();
        RestoreMachine();
        RestoreBoss();
        bool eleven = GameProgress.Has(Milestone.EleventhShard);
        SetGate(eleven ? 1 : 0);
        if (walker == null) return;
        var p = walker.transform.position;
        if (!Inside(p)) return;
        float s = SOf(p);
        if (GameProgress.Has(Milestone.ChristmasSaved)) return;
        // (a save half way over the machine goes back to the platform before; one in G.'s home starts its round again)
        if (GameProgress.Has(Milestone.TwelfthShard)) { scene = StartCoroutine(Ending(false)); return; }
        if (!eleven && s > GateS - 1f) Put(HeartS - 3f);
        else if (!eleven && s > HallFrom) Put(SafeBefore(s));
        else if (s > GateS) Put(91f);
    }

    private void Put(float s, float u = 0) => walker.Place(At(s, u, .1f), Quaternion.Euler(0, SpawnYaw, 0), 0);

    private void OnDestroy()
    {
        Undarken();
        if (walker != null && stepsSet) walker.StepOverride = walker.JumpOverride = walker.LandOverride = null;
        if (Instance != this) return;
        Instance = null;
        PlayerInside = false;
        Busy = false;
    }

    // ---------- materials and models ----------

    private readonly Dictionary<(string, Color), Material> paints = new();
    private readonly Dictionary<Material, Material> dims = new();

    // A toon material for in here: next to none of the sun reaches it, and a little glow of its own stands in for
    // the ambient light the shader doesn't have.
    private Material Paint(string name, Color c, float ambient = .1f, bool outline = true)
    {
        if (paints.TryGetValue((name, c), out var m)) return m;
        m = Darken(StageKit.Toon(name, c), c, ambient);
        if (!outline) m.SetShaderPassEnabled("SRPDefaultUnlit", false);
        return paints[(name, c)] = m;
    }

    private static Material Darken(Material m, Color c, float ambient)
    {
        if (m.HasProperty("_MainLightScale")) m.SetFloat("_MainLightScale", .04f);
        if (m.HasProperty("_EmissionColor"))
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", new Color(c.r * ambient + .012f, c.g * ambient + .012f, c.b * ambient * 1.15f + .018f));
        }
        return m;
    }

    private Material Glowing(string name, Color c, Color glow)
    {
        var m = Paint(name, c);
        m.SetColor("_EmissionColor", glow);
        return m;
    }

    // Somebody else's material, for in here.
    private Material Dim(Material from, float ambient = .3f)
    {
        if (from == null) return null;
        if (dims.TryGetValue(from, out var m)) return m;
        if (from.shader.name.Contains("Glow") && !from.HasProperty("_BaseColor")) return dims[from] = from;
        if (from.name.StartsWith("Machine glow")) return dims[from] = StageKit.Glow("Machine glow", new Color(1.5f, .55f, .15f));
        var c = from.HasProperty("_BaseColor") ? from.GetColor("_BaseColor") : Color.grey;
        m = from.HasProperty("_MainLightScale") ? new Material(from) : StageKit.Toon(from.name, c);
        return dims[from] = Darken(m, c, ambient);
    }

    private void DimAll(Transform root, bool shadows = false)
    {
        foreach (var r in root.GetComponentsInChildren<Renderer>(true))
        {
            if (r is ParticleSystemRenderer) continue;
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++) mats[i] = Dim(mats[i]);
            r.sharedMaterials = mats;
            if (!shadows) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }

    // One of a kit's models under a pivot of its own (`placed`: where the kit has it, for the parts of an animal).
    private Transform Piece(GameObject from, string part, Transform parent, bool placed = false)
    {
        var pivot = new GameObject(part).transform;
        pivot.SetParent(parent, false);
        var source = from != null ? from.transform.Find(part) : null;
        if (source == null) return pivot;
        if (placed) pivot.localPosition = from.transform.rotation * Vector3.Scale(from.transform.localScale, source.localPosition);
        var body = Instantiate(source.gameObject, pivot).transform;
        body.localPosition = Vector3.zero;
        body.localRotation = from.transform.rotation * source.localRotation;
        body.localScale = Vector3.Scale(from.transform.localScale, source.localScale);
        DimAll(body);
        return pivot;
    }

    private Transform Put(string part, float s, float u, float v, float yaw, Transform parent = null)
    {
        var t = Piece(kit, part, parent != null ? parent : transform);
        t.SetPositionAndRotation(At(s, u, v), Quaternion.Euler(0, yaw, 0));
        return t;
    }

    private Transform Slab(string name, float s, float u, float v, Vector3 size, Material m, bool solid = false) =>
        StageKit.Box(transform, name, At(s, u, v), size, m, 0, solid);

    private BoxCollider SolidBox(string name, Vector3 at, Vector3 size)
    {
        var c = new GameObject(name).AddComponent<BoxCollider>();
        c.transform.SetParent(transform, false);
        c.transform.position = at;
        c.size = size;
        return c;
    }

    // ---------- the rock ----------

    private static float Rough(Vector3 p, float scale)
    {
        float a = Mathf.PerlinNoise(p.x * .37f + 211.3f, p.z * .37f + p.y * .29f + 300f);
        float b = Mathf.PerlinNoise(p.y * .41f + 3.7f, p.x * .23f - p.z * .31f + 7.1f);
        float c = Mathf.PerlinNoise(p.x * 1.1f + p.y * .7f + 90f, p.z * 1.1f + 700f) * .35f;
        return (a + b + c - 1.175f) * scale;
    }

    private static Vector3[] Ring(float s)
    {
        const int Arch = 30;
        float hw = HalfWidth(s), h = Height(s), d = Depth(s), amp = Amplitude(s);
        var pts = new Vector3[Arch + 5];
        for (int k = 0; k <= Arch; k++)
        {
            float th = Mathf.PI * (1 - k / (float)Arch), c = Mathf.Cos(th), sn = Mathf.Max(0, Mathf.Sin(th));
            var w = At(s, hw * Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), .55f), h * Mathf.Pow(sn, .7f));
            var n = new Vector2(c / hw, sn / h).normalized;
            pts[k] = w + (Side * n.x + Vector3.up * n.y) * Rough(w, amp);
        }
        pts[Arch + 1] = At(s, hw, -d * .45f);
        pts[Arch + 2] = At(s, hw * .95f, -d);
        pts[Arch + 3] = At(s, -hw * .95f, -d);
        pts[Arch + 4] = At(s, -hw, -d * .45f);
        return pts;
    }

    private sealed class MeshMaker
    {
        public readonly List<Vector3> v = new();
        public readonly List<int> t = new();

        // A triangle that faces `towards`.
        public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 towards)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), towards - (a + b + c) / 3) < 0) (b, c) = (c, b);
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(c);
            t.Add(i); t.Add(i + 1); t.Add(i + 2);
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 towards) { Tri(a, b, c, towards); Tri(a, c, d, towards); }

        public void Box(Vector3 mid, Vector3 size)
        {
            var h = size / 2;
            for (int axis = 0; axis < 3; axis++)
                foreach (int sign in new[] { -1, 1 })
                {
                    Vector3 n = Vector3.zero, a = Vector3.zero, b = Vector3.zero;
                    n[axis] = h[axis] * sign; a[(axis + 1) % 3] = h[(axis + 1) % 3]; b[(axis + 2) % 3] = h[(axis + 2) % 3];
                    Quad(mid + n + a + b, mid + n - a + b, mid + n - a - b, mid + n + a - b, mid + n * 3);
                }
        }

        public Mesh Done(string name)
        {
            var mesh = new Mesh { name = name };
            if (v.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(v);
            mesh.SetTriangles(t, 0);
            var uv = new Vector2[v.Count];
            for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2(v[i].x + v[i].y, v[i].z) * .2f;
            mesh.uv = uv;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    private GameObject Show(string name, Mesh mesh, Material m, bool solid, Transform parent = null)
    {
        var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(parent != null ? parent : transform, false);
        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        if (solid) go.AddComponent<MeshCollider>().sharedMesh = mesh;
        return go;
    }

    private static readonly Vector2[] Platforms = { new(0, HallFrom), new(36f, 40f), new(55.4f, 59f), new(HallTo, Length) };

    private void BuildRock()
    {
        var hall = Paint("Lair rock hall", new Color(.5f, .4f, .37f), .1f, false);
        var home = Paint("Lair rock", new Color(.4f, .48f, .46f), .15f, false);
        var floor = Paint("Lair floor", new Color(.55f, .6f, .57f), .14f);
        var lip = Paint("Lair ledge", new Color(.3f, .27f, .27f), .07f, false);
        // (in short lengths: only so many lamps reach any one mesh. Split left and right too, where it's wide.)
        for (float a = 0; a < Length; a += 6.5f)
        {
            float b = Mathf.Min(Length, a + 6.5f);
            int n = Mathf.Max(1, Mathf.RoundToInt(b - a));
            var halves = new[] { new MeshMaker(), new MeshMaker() };
            for (int i = 0; i < n; i++)
            {
                float s0 = Mathf.Lerp(a, b, i / (float)n), s1 = Mathf.Lerp(a, b, (i + 1f) / n);
                Vector3[] p = Ring(s0), q = Ring(s1);
                var axis = At((s0 + s1) / 2, 0, Height((s0 + s1) / 2) * .35f);
                for (int j = 0; j < p.Length; j++)
                {
                    int k = (j + 1) % p.Length;
                    var half = halves[UOf(p[j]) + UOf(p[k]) < 0 ? 0 : 1];
                    half.Quad(p[j], q[j], q[k], p[k], axis);
                }
                if (s0 <= 0 || s1 >= Length)
                {
                    var end = s0 <= 0 ? p : q;
                    float s = s0 <= 0 ? s0 : s1;
                    var mid = At(s, 0, Height(s) * .4f);
                    for (int j = 0; j < end.Length; j++) halves[0].Tri(mid, end[j], end[(j + 1) % end.Length], mid + Ahead * (s0 <= 0 ? 5 : -5));
                }
            }
            foreach (var half in halves) Show("Lair rock", half.Done("Lair rock"), a > HallFrom - 4 && a < 80 ? hall : home, true);
        }
        foreach (var p in Platforms)
        {
            for (float a = p.x; a < p.y - .01f; a += 9f)
            {
                float b = Mathf.Min(p.y, a + 9f);
                float reach = 0;
                for (float s = a; s <= b; s += .5f) reach = Mathf.Max(reach, HalfWidth(s) + Amplitude(s) + .5f);
                for (float u = -Mathf.Ceil(reach / 9f) * 9f; u < reach; u += 9f)
                {
                    float u0 = Mathf.Max(u, -reach), u1 = Mathf.Min(u + 9f, reach);
                    if (u1 <= u0) continue;
                    var m = new MeshMaker();
                    m.Quad(At(a, u0), At(b, u0), At(b, u1), At(a, u1), At(a, u0, 50));
                    Show("Lair floor", m.Done("Lair floor"), floor, true);
                }
            }
            foreach (float e in new[] { p.x, p.y })
            {
                if (e <= 0 || e >= Length) continue;
                var m = new MeshMaker();
                m.Quad(At(e, -8), At(e, 8), At(e, 8, -PitDepth), At(e, -8, -PitDepth), At(e + (e == p.x ? -50 : 50), 0, -4));
                Show("Lair ledge", m.Done("Lair ledge"), lip, true);
            }
        }
        // the furnace, far below
        var fire = new MeshMaker();
        fire.Quad(At(HallFrom, -9, -7.4f), At(HallTo, -9, -7.4f), At(HallTo, 9, -7.4f), At(HallFrom, 9, -7.4f), At(40, 0, 50));
        furnace = StageKit.Glow("Furnace", new Color(1.3f, .36f, .06f));
        Show("Furnace", fire.Done("Furnace"), furnace, false);
        for (float s = 22; s < 75; s += 10.5f) furnaceLights.Add((Lamp(At(s, 0, -2.6f), new Color(1f, .45f, .15f), 19f, 26f), 26f));
    }

    private Material furnace;
    private readonly List<(Light light, float full)> furnaceLights = new();
    private readonly List<(Light light, float phase, float full)> lamps = new();

    private Light Lamp(Vector3 at, Color c, float range, float intensity, Transform parent = null)
    {
        var l = new GameObject("Lair light").AddComponent<Light>();
        l.transform.SetParent(parent != null ? parent : transform, false);
        l.transform.position = at;
        l.type = LightType.Point;
        l.color = c;
        l.range = range;
        l.intensity = intensity;
        l.shadows = LightShadows.None;
        return l;
    }

    // Where the rock is, straight out from a point.
    private static Vector3 Wall(Vector3 from, Vector3 dir, float far)
    {
        foreach (var hit in Physics.RaycastAll(from, dir, far, ~0, QueryTriggerInteraction.Ignore))
            if (hit.collider.name == "Lair rock") return hit.point;
        return from + dir * far;
    }

    private void Lantern(Vector3 from, Vector3 dir, float range = 10f, float intensity = 6f)
    {
        var at = Wall(from, dir, 30f) - dir * .34f;
        var iron = Paint("Lantern iron", new Color(.16f, .14f, .13f));
        var flame = Glowing("Lantern flame", new Color(1f, .8f, .5f), new Color(1.6f, 1f, .45f));
        var root = new GameObject("Lantern").transform;
        root.SetParent(transform, false);
        root.SetPositionAndRotation(at, Quaternion.LookRotation(-dir));
        StageKit.Part(PrimitiveType.Cube, root, "Bracket", new Vector3(0, .17f, -.2f), new Vector3(.06f, .06f, .5f), iron);
        StageKit.Part(PrimitiveType.Cube, root, "Lantern top", new Vector3(0, .17f, 0), new Vector3(.28f, .06f, .28f), iron);
        StageKit.Part(PrimitiveType.Cube, root, "Lantern base", new Vector3(0, -.19f, 0), new Vector3(.28f, .06f, .28f), iron);
        StageKit.Part(PrimitiveType.Cube, root, "Lantern glass", new Vector3(0, -.01f, 0), new Vector3(.2f, .3f, .2f), flame);
        lamps.Add((Lamp(at - dir * .2f, new Color(1f, .76f, .48f), range, intensity, root), Random.Range(0f, 10f), intensity));
    }

    // ---------- the way in ----------

    private void BuildWayIn()
    {
        int side = 1;
        foreach (float s in new[] { 3f, 9f, 15f }) { Lantern(At(s, 0, 2.3f), Side * side, 9f, 5f); side = -side; }
        foreach (float s in new[] { 38f, 57f, 79f }) { Lantern(At(s, 0, 2.8f), Side, 11f, 6f); Lantern(At(s, 0, 2.8f), -Side, 11f, 6f); }
        foreach (float s in new[] { 24f, 31f, 45f, 51.5f, 64f, 71f }) { Lantern(At(s, 0, 3.6f), Side * side, 13f, 9f); side = -side; }
        // the daylight behind you
        var day = new MeshMaker();
        day.Quad(At(.9f, -1.5f), At(.9f, 1.5f), At(.9f, 1.3f, 2.9f), At(.9f, -1.3f, 2.9f), At(5, 0, 1));
        Show("Daylight", day.Done("Daylight"), StageKit.Glow("Daylight", new Color(.75f, .88f, 1f)), false);
        Lamp(At(1.8f, 0, 1.8f), new Color(.7f, .85f, 1f), 7f, 3f);
        var frame = Paint("Lair timber", new Color(.42f, .28f, .16f));
        foreach (int k in new[] { -1, 1 }) Slab("Door post", .8f, k * 1.62f, 1.5f, new Vector3(.28f, 3.1f, .3f), frame);
        Slab("Door beam", .8f, 0, 3.05f, new Vector3(3.8f, .3f, .34f), frame);

        Board(At(7f, 0, 1.75f), Side, 2.1f, 1.3f, ("GO HOME.", 210), ("(I mean it.)   - G.", 165));
        // the winters, counted off on a board in fives
        var board = Board(At(12f, 0, 1.9f), -Side, 3.1f, 1.9f, ("WINTERS NOBODY CAME:", 190));
        var chalk = Paint("Chalk", new Color(.9f, .92f, .85f), .5f, false);
        var rng = new System.Random(50);
        for (int i = 0; i < 50; i++)
        {
            int five = i / 5, one = i % 5;
            var at = new Vector3(-1.2f + five % 5 * .58f + (one < 4 ? one * .1f : .15f), .1f - five / 5 * .62f, .05f);
            StageKit.Part(PrimitiveType.Cube, board, "Winter", at, new Vector3(.028f, .42f, .02f), chalk, new Vector3(0, 0, one < 4 ? rng.Next(-5, 6) : 58f));
        }
        Board(At(14.2f, 0, 1.8f), Side, 2.6f, 1.5f, ("G.'S UNWRAPPING MACHINE", 150), ("Presents in. Coal out.", 130), ("Mind your head.", 120));
    }

    // One of G.'s boards on the wall `dir` from `from`, with his scrawl on it.
    private Transform Board(Vector3 from, Vector3 dir, float width, float height, params (string text, int size)[] lines)
    {
        var at = Wall(from, dir, 12f) - dir * .42f;
        var root = new GameObject("G.'s board").transform;
        root.SetParent(transform, false);
        root.SetPositionAndRotation(at, Quaternion.LookRotation(-dir));
        var wood = Paint("Board", new Color(.2f, .17f, .15f), .2f);
        StageKit.Part(PrimitiveType.Cube, root, "Board", Vector3.zero, new Vector3(width, height, .07f), wood);
        StageKit.Part(PrimitiveType.Cube, root, "Prop", new Vector3(0, -.1f, -.3f), new Vector3(.12f, .12f, .6f), wood);
        var rt = (RectTransform)new GameObject("Board text", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler)).transform;
        rt.SetParent(root, false);
        rt.localPosition = new Vector3(0, 0, .045f);
        rt.localRotation = Quaternion.Euler(0, 180, 0);
        rt.localScale = Vector3.one * .001f;
        rt.sizeDelta = new Vector2(width, height) * 1000f;
        rt.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        rt.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 2;
        var hand = GrinchHandwriting.Font(font);
        var rng = new System.Random(width.GetHashCode());
        float y = lines.Length == 1 ? 120 : (height * 1000 - 80 - lines.Length * 330) / 2 + 130;
        foreach (var (text, size) in lines) { GrinchHandwriting.Line(rt, hand, text, y, size, 0, rng); y += 330; }
        foreach (var t in rt.GetComponentsInChildren<Text>()) t.color = new Color(.72f, .93f, .5f);
        return root;
    }

    private void BuildGate()
    {
        gate = new GameObject("G.'s gate").transform;
        gate.SetParent(transform, false);
        var iron = Paint("Gate iron", new Color(.3f, .32f, .36f), .16f);
        for (int i = -5; i <= 5; i++) Bar(new Vector3(i * .8f, 2.6f, 0), new Vector3(.16f, 5.4f, .16f));
        foreach (float y in new[] { .7f, 2.4f, 4.1f }) Bar(new Vector3(0, y, 0), new Vector3(8.6f, .18f, .1f));
        void Bar(Vector3 at, Vector3 size) => StageKit.Part(PrimitiveType.Cube, gate, "Bar", at, size, iron);
        gateSolid = SolidBox("Gate (solid)", At(GateS, 0, 3), new Vector3(10, 7, .4f));
    }

    private void SetGate(float up)
    {
        gateUp = up;
        gate.position = At(GateS, 0, 5.6f * up);
        gateSolid.enabled = up < .8f;
    }

    private IEnumerator MoveGate(float to)
    {
        float from = gateUp;
        Play("Undertunnels/GateRise", .9f, to > from ? 1 : 1.3f, At(GateS, 0, 2));
        for (float t = 0; t < 1; t += Time.deltaTime / 1.3f) { SetGate(Mathf.Lerp(from, to, t * t * (3 - 2 * t))); yield return null; }
        SetGate(to);
    }

    // ---------- every frame ----------

    private float shake;
    private Vector3 knock;

    private void Update()
    {
        if (walker == null) return;
        var p = walker.transform.position;
        bool inside = Inside(p);
        SetInside(inside && !outdoors);
        AnimateMusic();
        if (inside) foreach (var (light, phase, full) in lamps) light.intensity = full * (1 + .07f * Mathf.Sin(Time.time * 9.1f + phase) + .05f * Mathf.Sin(Time.time * 23.7f + phase * 2));
        if (Time.timeScale == 0) return;
        float dt = Time.deltaTime;
        if (!inside)
        {
            if (!Busy && walker.enabled) DoorUpdate(p);
            return;
        }
        float s = SOf(p), u = UOf(p), v = p.y - Origin.y;
        AnimateMachine(dt, s, u, v);
        AnimateBoss(dt, p);
        if (shake > 0)
        {
            shake = Mathf.Max(0, shake - dt * 1.7f);
            if (!cine) walker.Roll = Mathf.Sin(Time.time * 46f) * 5f * shake;
        }
        if (Busy || !walker.enabled) return;
        if (knock.sqrMagnitude > .04f)
        {
            walker.Carry(knock * dt);
            knock *= Mathf.Exp(-3.2f * dt);
        }
        if (v < -1.6f) { scene = StartCoroutine(Mishap("TOASTY!", "G.'s furnace is not for elves. Back to solid ground with you!")); return; }
        if (s < 1.9f && Mathf.Abs(u) < 1.9f)
        {
            tutorial?.OfferPrompt("Go back outside");
            if (Keyboard.current?.eKey.wasPressedThisFrame == true) scene = StartCoroutine(StepOut());
            return;
        }
        if (s < GateS) MachineUpdate(s);
        else BossUpdate(p, dt);
    }

    // In and out through the melted door.
    private void DoorUpdate(Vector3 p)
    {
        if (!GameProgress.Has(Milestone.GateMelted) || HowlingLedge.Busy || BaubleSlope.Busy) return;
        var d = p - IcyMountain.Cave;
        if (Mathf.Abs(d.x) > 8f || d.z > 16f || d.z < -4f || Mathf.Abs(d.y) > 5f) return;
        if (!GameProgress.Has(Milestone.EleventhShard)) tutorial?.OfferMarker(IcyMountain.Cave + new Vector3(0, 2.4f, -1f), "G.'s cave");
        if (d.z < -.4f) scene = StartCoroutine(StepIn());
    }

    private IEnumerator StepIn()
    {
        Busy = true;
        walker.enabled = false;
        yield return wipe.Run("G.'S CAVE", "It's warm in here. Somebody's home.", default, null, () => Put(2.2f));
        walker.enabled = true;
        Busy = false;
        scene = null;
        GameProgress.Reach(Milestone.LairEntered, Spawn(Milestone.LairEntered), SpawnYaw);
    }

    private IEnumerator StepOut()
    {
        Busy = true;
        walker.enabled = false;
        yield return wipe.Run("BACK OUTSIDE", "Brr.", default, null, () => walker.Place(IcyMountain.Cave + new Vector3(0, .15f, 3.4f), Quaternion.identity, 0));
        walker.enabled = true;
        Busy = false;
        scene = null;
    }

    private static float SafeBefore(float s) => s > HallTo ? HallTo + .9f : s > 55.4f ? 56.6f : s > 36f ? 37.4f : 15.4f;

    private IEnumerator Mishap(string title, string line)
    {
        Busy = true;
        walker.enabled = false;
        float back = safe;
        yield return wipe.Run(title, line, default, null, () => Put(back));
        walker.enabled = true;
        Busy = false;
        scene = null;
    }

    private IEnumerator TurnTo(Vector3 target, float time)
    {
        var at = walker.transform.position;
        var d = target - at;
        var from = walker.transform.rotation;
        var to = Quaternion.LookRotation(new Vector3(d.x, 0, d.z));
        float pitch = walker.Pitch, want = Mathf.Atan2(at.y + 1.24f - target.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
        for (float t = 0; t < 1; t += Time.deltaTime / time)
        {
            float e = Mathf.SmoothStep(0, 1, t);
            walker.Place(at, Quaternion.Slerp(from, to, e), Mathf.Lerp(pitch, want, e));
            yield return null;
        }
        walker.Place(at, to, want);
    }

    // ---------- the dark ----------

    private bool captured, fogOnBase;
    private Color fogBase;
    private float fogStartBase, fogEndBase;

    private void SetInside(bool inside)
    {
        if (inside != PlayerInside)
        {
            PlayerInside = inside;
            walker.StepOverride = inside ? caveSteps : null;
            walker.StepOverrideVolume = .8f;
            walker.JumpOverride = inside ? caveJumps : null;
            walker.JumpOverrideVolume = .5f;
            walker.LandOverride = inside ? caveLandings : null;
            walker.LandOverrideVolume = .6f;
            stepsSet = inside;
            if (!inside) { walker.SpeedMultiplier = 1; walker.Roll = 0; }
        }
        if (!inside) { Undarken(); return; }
        if (!captured)
        {
            captured = true;
            fogBase = RenderSettings.fogColor;
            fogStartBase = RenderSettings.fogStartDistance;
            fogEndBase = RenderSettings.fogEndDistance;
            fogOnBase = RenderSettings.fog;
        }
        RenderSettings.fog = true;
        RenderSettings.fogColor = new Color(.02f, .024f, .03f);
        RenderSettings.fogStartDistance = 14f;
        RenderSettings.fogEndDistance = 75f;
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

    // ---------- sounds ----------

    private void Play(string name, float volume, float pitch = 1f, Vector3? at = null)
    {
        if (!clips.TryGetValue(name, out var clip)) clips[name] = clip = Resources.Load<AudioClip>(name);
        if (clip == null || volume * WorkshopTitleMenu.SfxVolume < .005f) return;
        var go = new GameObject("Lair sound");
        go.transform.SetParent(transform, false);
        var s = go.AddComponent<AudioSource>();
        if (at.HasValue)
        {
            go.transform.position = at.Value;
            s.spatialBlend = 1;
            s.minDistance = 6;
            s.maxDistance = 50;
            s.rolloffMode = AudioRolloffMode.Linear;
        }
        s.pitch = pitch;
        s.clip = clip;
        s.volume = volume * WorkshopTitleMenu.SfxVolume;
        s.Play();
        Destroy(go, clip.length / Mathf.Abs(pitch) + .2f);
    }

    private ParticleSystem Burst(string name, float gravity, float small, float big)
    {
        var ps = new GameObject(name).AddComponent<ParticleSystem>();
        ps.transform.SetParent(transform, false);
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(.5f, 1.2f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 6f);
        main.startSize = new ParticleSystem.MinMaxCurve(small, big);
        main.gravityModifier = gravity;
        main.maxParticles = 600;
        var emission = ps.emission;
        emission.rateOverTime = 0;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = .5f;
        var pr = ps.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = puff;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return ps;
    }

    private static void Emit(ParticleSystem ps, Vector3 at, int count, Color c)
    {
        ps.transform.position = at;
        var main = ps.main;
        main.startColor = c;
        ps.Emit(count);
    }
}
