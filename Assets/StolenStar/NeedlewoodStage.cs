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
    private AudioClip windClip, freezeClip, burstClip, needleHitClip, throwClip, impactClip, landClip, laughClip, ringClip, shardClip;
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

    // ground heights over the wood, one per metre
    private const float GX0 = -177f, GZ0 = 1f;
    private const int GW = 62, GH = 30;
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
        shardClip = Resources.Load<AudioClip>("Gate/KeyRestored");

        SampleGround();
        ClearScenery();
        BuildWalls();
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
        for (int i = 0; i < GW; i++)
        for (int j = 0; j < GH; j++)
        {
            var ray = new Ray(new Vector3(GX0 + i, 80f, GZ0 + j), Vector3.down);
            ground[i, j] = snowCollider.Raycast(ray, out var hit, 200f) ? hit.point.y : 2f;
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

    // The scenery forest's spruces are merged into big chunks: take out the ones standing where the wood is now
    private void ClearScenery()
    {
        var root = GameObject.Find("North Pole Surroundings");
        if (root == null) return;
        // (and the ones on the mountain's north flank, between the wood and G.'s perches)
        var area = new Rect(XMin - 1.5f, -12f, XMax - XMin + 3f, ZMax + 1.5f + 12f);
        foreach (Transform chunk in root.transform)
        {
            if (!chunk.name.StartsWith("Surroundings | Spruce stand") || !chunk.TryGetComponent<MeshFilter>(out var filter) || !chunk.TryGetComponent<Renderer>(out var r)) continue;
            var b = r.bounds;
            if (b.max.x < area.xMin || b.min.x > area.xMax || b.max.z < area.yMin || b.min.z > area.yMax) continue;
            var mesh = filter.sharedMesh;
            if (mesh == null || !mesh.isReadable) continue;
            var verts = mesh.vertices;
            var world = chunk.localToWorldMatrix;

            // weld by position, then group triangles into separate trees
            var weld = new Dictionary<Vector3Int, int>();
            var id = new int[verts.Length];
            for (int i = 0; i < verts.Length; i++)
            {
                var key = Vector3Int.RoundToInt(verts[i] * 200f);
                if (!weld.TryGetValue(key, out id[i])) { id[i] = weld.Count; weld[key] = id[i]; }
            }
            var parent = new int[weld.Count];
            for (int i = 0; i < parent.Length; i++) parent[i] = i;
            int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
            var subs = new int[mesh.subMeshCount][];
            for (int s = 0; s < subs.Length; s++)
            {
                subs[s] = mesh.GetTriangles(s);
                for (int k = 0; k < subs[s].Length; k += 3)
                {
                    int a = Find(id[subs[s][k]]), bb = Find(id[subs[s][k + 1]]), c = Find(id[subs[s][k + 2]]);
                    parent[bb] = a;
                    parent[Find(c)] = a;
                }
            }
            // each group's footprint: the lowest point is the foot of the tree
            var low = new Dictionary<int, Vector3>();
            for (int i = 0; i < verts.Length; i++)
            {
                int g = Find(id[i]);
                var w = world.MultiplyPoint3x4(verts[i]);
                if (!low.TryGetValue(g, out var have) || w.y < have.y) low[g] = w;
            }
            bool cut = false;
            var keep = new List<int>[subs.Length];
            for (int s = 0; s < subs.Length; s++)
            {
                keep[s] = new List<int>(subs[s].Length);
                for (int k = 0; k < subs[s].Length; k += 3)
                {
                    var foot = low[Find(id[subs[s][k]])];
                    if (area.Contains(new Vector2(foot.x, foot.z))) { cut = true; continue; }
                    keep[s].Add(subs[s][k]); keep[s].Add(subs[s][k + 1]); keep[s].Add(subs[s][k + 2]);
                }
            }
            if (!cut) continue;
            var copy = Instantiate(mesh);
            copy.name = mesh.name + " (Needlewood cleared)";
            for (int s = 0; s < subs.Length; s++) copy.SetTriangles(keep[s], s);
            filter.sharedMesh = copy;
        }
    }

    // Snow banks all round the wood, like the gully's: the mountain side, the forest side and the far end, open
    // only where the gully comes in. The south bank's crest is broad and flat: G. runs along it.
    private void BuildWalls()
    {
        var walls = new GameObject("Needlewood walls").transform;
        walls.SetParent(transform, false);
        var line = Fillet(new[]
        {
            new Vector2(XMin, MouthZ0), new Vector2(XMin, ZMin), new Vector2(XMax, ZMin), new Vector2(XMax, ZMax),
            new Vector2(XMin, ZMax), new Vector2(XMin, MouthZ1),
        }, 3f, .5f);
        var bank = new GameObject("Needlewood | Snow bank");
        bank.transform.SetParent(walls, false);
        var mesh = BankMesh(line);
        bank.AddComponent<MeshFilter>().sharedMesh = mesh;
        var gully = GameObject.Find("Smoke | Gully");
        Material snow = null;
        if (gully != null && gully.TryGetComponent<Renderer>(out var gr) && gr.sharedMaterials.Length > 0) snow = gr.sharedMaterials[0];
        if (snow == null && snowCollider.TryGetComponent<Renderer>(out var sr)) snow = sr.sharedMaterial;
        bank.AddComponent<MeshRenderer>().sharedMaterial = snow;
        bankCollider = bank.AddComponent<MeshCollider>();
        bankCollider.sharedMesh = mesh;

        // (and invisible walls along the crests, in case anyone scrambles up a slope)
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
        Wall(new Vector2(XMax, ZMin), new Vector2(XMax, ZMax));
        Wall(new Vector2(XMin, ZMin), new Vector2(XMin, MouthZ0));
        Wall(new Vector2(XMin, MouthZ1), new Vector2(XMin, ZMax));
    }

    // A polyline with its corners rounded off, resampled every `step` metres.
    private static List<Vector2> Fillet(Vector2[] pts, float radius, float step)
    {
        var rough = new List<Vector2> { pts[0] };
        for (int i = 1; i < pts.Length - 1; i++)
        {
            Vector2 a = pts[i - 1] - pts[i], b = pts[i + 1] - pts[i];
            float r = Mathf.Min(radius, a.magnitude * .5f, b.magnitude * .5f);
            Vector2 p0 = pts[i] + a.normalized * r, p2 = pts[i] + b.normalized * r;
            for (int k = 0; k <= 8; k++)
            {
                float t = k / 8f;
                rough.Add((1 - t) * (1 - t) * p0 + 2 * (1 - t) * t * pts[i] + t * t * p2);
            }
        }
        rough.Add(pts[pts.Length - 1]);
        var even = new List<Vector2> { rough[0] };
        float carry = 0;
        for (int i = 1; i < rough.Count; i++)
        {
            Vector2 a = rough[i - 1], b = rough[i];
            float len = (b - a).magnitude;
            if (len < 1e-4f) continue;
            float s = step - carry;
            while (s <= len) { even.Add(Vector2.Lerp(a, b, s / len)); s += step; }
            carry = len - (s - step);
        }
        if ((even[even.Count - 1] - rough[rough.Count - 1]).magnitude > step * .3f) even.Add(rough[rough.Count - 1]);
        return even;
    }

    // A rounded, lumpy bank of snow along the line, sitting on the snowfield, with a skirt tucked under it.
    private Mesh BankMesh(List<Vector2> line)
    {
        const int Across = 18;
        int n = line.Count, row = Across + 3;
        var verts = new List<Vector3>(n * row);
        var tris = new List<int>((n - 1) * (row - 1) * 6);
        float total = 0, along = 0;
        for (int i = 1; i < n; i++) total += (line[i] - line[i - 1]).magnitude;
        for (int i = 0; i < n; i++)
        {
            if (i > 0) along += (line[i] - line[i - 1]).magnitude;
            Vector2 dir = (line[Mathf.Min(i + 1, n - 1)] - line[Mathf.Max(i - 1, 0)]).normalized;
            Vector2 side = new(-dir.y, dir.x), c = line[i];
            float south = Mathf.Clamp01((FloorZ0 + .3f - c.y) / 2f); // the south bank: flat-topped, for G. to run along
            float p = Mathf.Lerp(2.2f, 4.5f, south);
            float wander = (Mathf.PerlinNoise(along * .09f, 3.1f) - .5f) * .8f * (1 - south * .8f);
            float h = BankHeight * Mathf.Lerp(.85f + .35f * Mathf.PerlinNoise(along * .13f, 7.7f), 1.05f, south);
            h *= Mathf.Lerp(.15f, 1f, Mathf.SmoothStep(0, 1, Mathf.Min(along, total - along) / 2f)); // round noses at the gully
            for (int k = -1; k <= Across + 1; k++)
            {
                bool skirt = k < 0 || k > Across;
                float u = Mathf.Clamp(k / (float)Across * 2f - 1f, -1f, 1f);
                float prof = skirt ? 0 : Mathf.Pow(Mathf.Max(0, 1 - Mathf.Pow(Mathf.Abs(u), p)), 1f / p);
                // bulges in the faces, so the light picks out the shape of the snow (the crest itself stays smooth)
                float face = 4f * prof * (1 - prof);
                var c0 = c + side * u * BankHalfWidth;
                float bulge = (Mathf.PerlinNoise(c0.x * .55f + 11f, c0.y * .55f + 5f) - .5f) * 1.1f * face;
                var xz = c + side * (u * BankHalfWidth * (skirt ? 1.06f : 1f) + wander + Mathf.Sign(u) * bulge);
                float g = Height(xz.x, xz.y);
                float y;
                if (skirt) y = g - 1.2f;
                else
                {
                    float lump = (Mathf.PerlinNoise(xz.x * .45f + 40f, xz.y * .45f) - .5f) * (.4f * (1 - south * .85f) + .7f * face);
                    y = g - .05f + h * prof + lump * prof;
                }
                verts.Add(new Vector3(xz.x, y, xz.y));
            }
        }
        for (int i = 0; i < n - 1; i++)
        for (int k = 0; k < row - 1; k++)
        {
            int a = i * row + k, b = a + 1, c = a + row, d = c + 1;
            tris.Add(a); tris.Add(b); tris.Add(c);
            tris.Add(b); tris.Add(d); tris.Add(c);
        }
        var mesh = new Mesh { name = "Needlewood snow bank" };
        mesh.indexFormat = verts.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        mesh.SetVertices(verts);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        // the normals should point up out of the snow; flip the winding if they don't
        var nm = mesh.normals;
        if (nm[row / 2].y < 0)
        {
            for (int t = 0; t < tris.Count; t += 3) (tris[t + 1], tris[t + 2]) = (tris[t + 2], tris[t + 1]);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
        }
        return mesh;
    }

    // G.'s perches along the crest of the south bank.
    private void FindPerches()
    {
        Physics.SyncTransforms();
        Perches = new Vector3[PerchCount];
        for (int i = 0; i < PerchCount; i++)
        {
            float x = PerchX0 + i * PerchStep;
            Perches[i] = bankCollider.Raycast(new Ray(new Vector3(x, 60f, ZMin), Vector3.down), out var hit, 120f)
                ? hit.point - Vector3.up * .04f
                : new Vector3(x, Height(x, ZMin) + BankHeight, ZMin);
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
        t.rectTransform.sizeDelta = new Vector2(1460, size * 1.6f);
        t.rectTransform.anchoredPosition = pos;
        t.font = font;
        t.fontSize = size;
        t.color = color;
        t.alignment = TextAnchor.MiddleCenter;
        t.raycastTarget = false;
        var o = t.gameObject.AddComponent<Outline>();
        o.effectColor = new Color(.02f, .06f, .03f, .85f);
        o.effectDistance = new Vector2(2, -2);
        return t;
    }

    private void Caption(string title, string detail, float hold)
    {
        captionTitle.text = title;
        captionDetail.text = detail;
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
        if (Mathf.Abs(k - tree.tint) < .002f) return;
        tree.tint = k;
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
        yield return box.Say("COAL! A whole sack of it. Every lump I ever got in my stocking, and I kept them ALL.");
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
        yield return box.Say("...Fifty years ago I sat at a window all night. Listening for bells. Not one. Not one knock.");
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
        Caption("FOURTH SHARD!", "G. has fled back up the mountain... for now.", 3f);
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
