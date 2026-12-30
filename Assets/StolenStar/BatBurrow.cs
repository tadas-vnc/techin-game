using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Batwing Burrow: the pitch-dark tunnel behind the Gauntlet's side door, winding under the cave hill
// and back up into the rock hood where Frostbite Path starts.
// Just inside the door G. has left a burning torch in a bracket (and a note). Take it and the clock
// starts: it burns for BurnTime seconds. Get through before it goes out, past
//   pits in the floor (jump them),
//   bat streams that pour out of a crack in one wall and into the other every few seconds (wait for a gap),
// and the bats roosting on the ceiling scatter as your light comes by. If the torch goes out, a bat
// stream catches you or you fall into a pit, the bats see you back to the bracket, where the torch
// is waiting, lit again.
// In the far mouth Old Flake, G.'s snowman (SnowmanGuard), won't let you out until you answer his Christmas riddle:
// a wrong answer sends you back to the torch as well.
// Geometry is the "Dark | ..." part of ArtSource/IcicleCave.blend (text blocks dark_defs, dark_build,
// dark_props; Blender x = -Unity x, y = -Unity z).
internal sealed class BatBurrow : MonoBehaviour
{
    public static bool Busy { get; private set; } // knocked down, or reading nothing: any send-back

    private const float BurnTime = 36f;          // seconds of light per torch
    private const float LowAt = 9f;              // the flame starts to gutter with this much left
    private const float RestartS = 2.5f;         // where you come back to, by the bracket
    private const float ClearedFromEnd = 2.6f;   // this close to the hood: made it through
    private const float StreamPeriod = 3.7f;     // one burst of bats every this many seconds...
    private const float StreamGap = .16f;        // ...a bat every this many seconds...
    private const int StreamBats = 8;            // ...this many to a burst...
    private const float StreamCross = .5f;       // ...each taking this long to cross
    private const float StreamWarn = .9f;        // the chittering starts this long before a burst
    private const float StreamReach = .75f;      // stand this close to a stream (along the tunnel) while it pours and you're hit
    private static readonly Color Bats = new(.07f, .05f, .09f, 1f);
    private static readonly Color Pit = new(.03f, .04f, .08f, 1f);
    private static readonly Color Flame = new(1f, .62f, .26f);
    private static readonly Color Glow = new(1f, .86f, .7f);    // the light the torch throws: warm but pale, so the rock keeps its colour
    private const float GlowIntensity = 1.9f;
    private const float TunnelSunlight = .035f; // how much of the sun the burrow's own rock still gets (shader _MainLightScale)
    private static readonly Color Dark = new(.006f, .007f, .012f);

    // Centre line of the tunnel, one point per metre from the door (y = the floor).
    private static readonly Vector3[] Centre =
    {
        new(-284.23f, 0.77f, -12.40f), new(-284.25f, 0.77f, -11.40f), new(-284.11f, 0.77f, -10.41f), new(-283.64f, 0.77f, -9.55f), new(-282.78f, 0.76f, -9.05f),
        new(-281.81f, 0.68f, -8.84f), new(-280.81f, 0.52f, -8.78f), new(-279.81f, 0.32f, -8.78f), new(-278.81f, 0.10f, -8.79f), new(-277.81f, -0.13f, -8.80f),
        new(-276.81f, -0.34f, -8.81f), new(-275.81f, -0.50f, -8.82f), new(-274.81f, -0.59f, -8.83f), new(-273.81f, -0.60f, -8.84f), new(-272.81f, -0.60f, -8.85f),
        new(-271.81f, -0.60f, -8.85f), new(-270.81f, -0.60f, -8.85f), new(-269.81f, -0.60f, -8.84f), new(-268.81f, -0.60f, -8.83f), new(-267.81f, -0.60f, -8.82f),
        new(-266.81f, -0.60f, -8.81f), new(-265.81f, -0.60f, -8.80f), new(-264.81f, -0.60f, -8.80f), new(-263.81f, -0.60f, -8.81f), new(-262.81f, -0.60f, -8.82f),
        new(-261.81f, -0.60f, -8.82f), new(-260.81f, -0.60f, -8.79f), new(-259.81f, -0.60f, -8.75f), new(-258.82f, -0.60f, -8.66f), new(-257.86f, -0.60f, -8.39f),
        new(-257.00f, -0.60f, -7.89f), new(-256.34f, -0.60f, -7.15f), new(-256.64f, -0.60f, -6.25f), new(-257.44f, -0.60f, -5.66f), new(-258.40f, -0.60f, -5.37f),
        new(-259.39f, -0.60f, -5.27f), new(-260.39f, -0.60f, -5.22f), new(-261.39f, -0.60f, -5.19f), new(-262.39f, -0.60f, -5.17f), new(-263.39f, -0.60f, -5.17f),
        new(-264.39f, -0.60f, -5.18f), new(-265.39f, -0.59f, -5.20f), new(-266.39f, -0.49f, -5.20f), new(-267.39f, -0.29f, -5.21f), new(-268.39f, -0.04f, -5.23f),
        new(-269.39f, 0.26f, -5.24f), new(-270.39f, 0.57f, -5.25f), new(-271.39f, 0.87f, -5.25f), new(-272.39f, 1.13f, -5.26f), new(-273.39f, 1.33f, -5.25f),
        new(-274.39f, 1.44f, -5.23f), new(-275.39f, 1.45f, -5.17f), new(-276.38f, 1.56f, -5.07f), new(-277.37f, 1.89f, -4.90f), new(-278.31f, 2.32f, -4.59f),
        new(-279.18f, 2.75f, -4.09f), new(-279.95f, 3.10f, -3.45f), new(-280.34f, 3.25f, -2.56f), new(-279.94f, 3.26f, -1.67f), new(-279.90f, 3.26f, -1.60f),
    };
    private static readonly float[] CentreS = new float[Centre.Length];
    public static float Length => CentreS[^1];

    // Gaps in the floor: (distance of the middle, half length).
    private static readonly Vector2[] Pits = { new(17f, .7f), new(24.6f, .8f), new(39.4f, .75f) };
    // Bat streams: where they cross, and the cracks they pour between (left of travel, right of travel).
    private static readonly float[] StreamS = { 20.8f, 35.8f, 47.4f };
    private static readonly Vector3[] CrackL = { new(-266.02f, .86f, -7.39f), new(-260.25f, .85f, -6.65f), new(-271.77f, 2.41f, -6.69f) };
    private static readonly Vector3[] CrackR = { new(-266.00f, .86f, -10.24f), new(-260.13f, .83f, -3.78f), new(-271.78f, 2.44f, -3.85f) };
    private static readonly float[] StreamPhase = { 0f, 1.4f, 2.6f };
    // Where bats hang from the ceiling: (distance, sideways) - they scatter when your light comes by.
    private static readonly Vector2[] Roosts =
    {
        new(6.6f, .3f), new(9.2f, -.4f), new(12.8f, .2f), new(15.4f, -.3f), new(22.9f, .4f), new(27.4f, -.2f), new(28.6f, .35f),
        new(29.7f, -.4f), new(30.6f, .1f), new(31.4f, -.15f), new(32.3f, .45f), new(33.2f, -.3f), new(42.6f, .25f), new(51.2f, -.2f),
    };
    private static readonly Vector3 TorchAxis = new Vector3(.0997f, .4605f, -.1344f).normalized; // as it sits in the bracket
    private static readonly Vector3 TorchTop = new(.1f, .47f, -.137f);

    static BatBurrow()
    {
        for (int i = 1; i < Centre.Length; i++)
        {
            Vector3 a = Centre[i - 1], b = Centre[i];
            CentreS[i] = CentreS[i - 1] + new Vector2(b.x - a.x, b.z - a.z).magnitude;
        }
    }

    // ---------- where in the tunnel ----------

    // Distance along the tunnel of the point nearest p, how far p is from the centre line (flat), and the floor there.
    public static float Along(Vector3 p, out float off, out float floor)
    {
        float best = float.PositiveInfinity, bestS = 0, bestF = 0;
        Vector2 q = new(p.x, p.z);
        for (int i = 0; i < Centre.Length - 1; i++)
        {
            Vector2 a = new(Centre[i].x, Centre[i].z), b = new(Centre[i + 1].x, Centre[i + 1].z), ab = b - a;
            float len = ab.magnitude;
            if (len < 1e-4f) continue;
            // (the first piece runs on back through the door into the Gauntlet)
            float t = Mathf.Clamp(Vector2.Dot(q - a, ab) / (len * len), i == 0 ? -2f / len : 0f, 1f);
            float d = (a + ab * t - q).sqrMagnitude;
            if (d < best)
            {
                best = d;
                bestS = CentreS[i] + t * len;
                bestF = Mathf.Lerp(Centre[i].y, Centre[i + 1].y, Mathf.Clamp01(t));
            }
        }
        off = Mathf.Sqrt(best);
        floor = bestF;
        return bestS;
    }

    // True inside the tunnel, short of `until` metres along it (other stages use this to stay out of here).
    public static bool InTunnel(Vector3 p, float until = float.MaxValue)
    {
        float s = Along(p, out float off, out float floor);
        return s > .4f && s < Mathf.Min(Length - .05f, until) && off < 2.1f && p.y > floor - 8f && p.y < floor + 4.6f;
    }

    private static Vector3 Point(float s)
    {
        s = Mathf.Clamp(s, 0, Length);
        int i = 1;
        while (i < Centre.Length - 1 && CentreS[i] < s) i++;
        float t = Mathf.InverseLerp(CentreS[i - 1], CentreS[i], s);
        return Vector3.Lerp(Centre[i - 1], Centre[i], t);
    }

    private static Vector3 Ahead(float s)
    {
        var d = Point(s + .5f) - Point(s - .5f);
        d.y = 0;
        return d.normalized;
    }

    private static float Smooth(float a, float b, float x) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, x));

    // ---------- the ground overhead ----------
    // The world snowfield (NorthPoleSurroundings.fbx) runs straight through the burrow a few metres up, and from
    // below its outline hull shows as a grey slab (and its collider bumps heads). Its big triangles over the
    // tunnel get split small: the bits inside the tunnel are dropped where the hill covers them, and where it
    // doesn't they move to a lid that still shows as snow from above but has no outline to see from below.

    private const float CutPiece = .6f; // split until no edge is longer than this

    private struct GroundVertex
    {
        public Vector3 p, n, smooth; // smooth: the outline's baked smooth normal (UV4)
        public Vector2 uv;
        public Color c;
        public static GroundVertex Mid(GroundVertex a, GroundVertex b) => new()
        {
            p = (a.p + b.p) * .5f, n = (a.n + b.n).normalized, smooth = (a.smooth + b.smooth).normalized, uv = (a.uv + b.uv) * .5f, c = Color.Lerp(a.c, b.c, .5f),
        };
    }

    private sealed class GroundBuilder
    {
        public readonly List<Vector3> p = new(), n = new(), smooth = new();
        public readonly List<Vector2> uv = new();
        public readonly List<Color> c = new();
        public readonly List<int> tri = new();
        public void Add(GroundVertex a, GroundVertex b, GroundVertex d)
        {
            foreach (var x in new[] { a, b, d }) { tri.Add(p.Count); p.Add(x.p); n.Add(x.n); smooth.Add(x.smooth); uv.Add(x.uv); c.Add(x.c); }
        }
        public Mesh Build(string name, bool hasUv, bool hasColour, bool hasSmooth)
        {
            var mesh = new Mesh { name = name };
            if (p.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(p);
            mesh.SetNormals(n);
            if (hasUv) mesh.SetUVs(0, uv);
            if (hasColour) mesh.SetColors(c);
            if (hasSmooth) mesh.SetUVs(3, smooth);
            mesh.SetTriangles(tri, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    private static bool OverTunnel(Vector3 g)
    {
        float s = Along(g, out float off, out float floor);
        return s > 1.5f && s < Length - .2f && off < 2.75f && g.y > floor - 1f && g.y < floor + 7f;
    }

    // Within the passage itself: between the walls, above the floor and under the roof.
    private static bool InsideTunnel(Vector3 g)
    {
        float s = Along(g, out float off, out float floor);
        return s > 1f && s < Length - .2f && off < 1.45f && g.y > floor + .15f && g.y < floor + 3.7f;
    }

    private static bool MightTouchTunnel(Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 g = (a + b + c) / 3f;
        float r = Mathf.Sqrt(Mathf.Max((a - g).sqrMagnitude, Mathf.Max((b - g).sqrMagnitude, (c - g).sqrMagnitude)));
        Along(g, out float off, out _);
        return off - r < 2.8f;
    }

    private void CutSnowfield()
    {
        var ground = GameObject.Find("Surroundings | Snowfield");
        if (ground == null || !ground.TryGetComponent<MeshFilter>(out var filter) || filter.sharedMesh == null) return;
        var src = filter.sharedMesh;
        if (!src.isReadable) { Debug.LogWarning("Batwing Burrow: the snowfield mesh isn't readable, so it can't be cut"); return; }
        var toWorld = ground.transform.localToWorldMatrix;
        Vector3[] v = src.vertices, nrm = src.normals;
        Vector2[] uv = src.uv;
        Color[] col = src.colors;
        int[] tri = src.triangles;
        var smoothList = new List<Vector3>();
        src.GetUVs(3, smoothList);
        bool hasUv = uv.Length == v.Length, hasColour = col.Length == v.Length, hasSmooth = smoothList.Count == v.Length;
        if (nrm.Length != v.Length) { src.RecalculateNormals(); nrm = src.normals; }

        Vector3 lo = Vector3.positiveInfinity, hi = Vector3.negativeInfinity;
        foreach (var c in Centre) { lo = Vector3.Min(lo, c); hi = Vector3.Max(hi, c); }
        lo -= new Vector3(4f, 2f, 4f);
        hi += new Vector3(4f, 9f, 4f);

        var keep = new GroundBuilder();
        var lid = new GroundBuilder();
        var kept = new List<int>(tri.Length);
        int dropped = 0;
        GroundVertex At(int i) => new() { p = v[i], n = nrm[i], smooth = hasSmooth ? smoothList[i] : nrm[i], uv = hasUv ? uv[i] : default, c = hasColour ? col[i] : Color.white };

        bool Covered(Vector3 g)
        {
            foreach (var h in Physics.RaycastAll(g + Vector3.up * 40f, Vector3.down, 45f))
                if (h.collider is MeshCollider && h.collider.gameObject != ground && !h.collider.name.StartsWith("Dark |") && h.point.y > g.y - .05f)
                    return true;
            return false;
        }

        void Emit(GroundVertex a, GroundVertex b, GroundVertex c)
        {
            Vector3 wa = toWorld.MultiplyPoint3x4(a.p), wb = toWorld.MultiplyPoint3x4(b.p), wc = toWorld.MultiplyPoint3x4(c.p);
            float edge = Mathf.Max((wa - wb).magnitude, Mathf.Max((wb - wc).magnitude, (wc - wa).magnitude));
            if (edge > CutPiece && MightTouchTunnel(wa, wb, wc))
            {
                GroundVertex ab = GroundVertex.Mid(a, b), bc = GroundVertex.Mid(b, c), ca = GroundVertex.Mid(c, a);
                Emit(a, ab, ca); Emit(ab, b, bc); Emit(ca, bc, c); Emit(ab, bc, ca);
                return;
            }
            Vector3 g = (wa + wb + wc) / 3f;
            if (!OverTunnel(g)) keep.Add(a, b, c);
            else if (Covered(g) || InsideTunnel(wa) || InsideTunnel(wb) || InsideTunnel(wc) || InsideTunnel(g)) dropped++; // (inside it, snow would float in the passage)
            else lid.Add(a, b, c);
        }

        for (int i = 0; i < tri.Length; i += 3)
        {
            Vector3 wa = toWorld.MultiplyPoint3x4(v[tri[i]]), wb = toWorld.MultiplyPoint3x4(v[tri[i + 1]]), wc = toWorld.MultiplyPoint3x4(v[tri[i + 2]]);
            Vector3 tlo = Vector3.Min(wa, Vector3.Min(wb, wc)), thi = Vector3.Max(wa, Vector3.Max(wb, wc));
            bool near = tlo.x < hi.x && thi.x > lo.x && tlo.y < hi.y && thi.y > lo.y && tlo.z < hi.z && thi.z > lo.z;
            if (near && MightTouchTunnel(wa, wb, wc)) Emit(At(tri[i]), At(tri[i + 1]), At(tri[i + 2]));
            else { kept.Add(tri[i]); kept.Add(tri[i + 1]); kept.Add(tri[i + 2]); }
        }
        if (dropped == 0 && lid.tri.Count == 0) return;

        // the cut ground: the untouched triangles keep their vertices, the split ones come after
        int baseCount = v.Length;
        var all = new GroundBuilder();
        for (int i = 0; i < v.Length; i++) { all.p.Add(v[i]); all.n.Add(nrm[i]); all.smooth.Add(hasSmooth ? smoothList[i] : nrm[i]); all.uv.Add(hasUv ? uv[i] : default); all.c.Add(hasColour ? col[i] : Color.white); }
        all.tri.AddRange(kept);
        all.p.AddRange(keep.p); all.n.AddRange(keep.n); all.smooth.AddRange(keep.smooth); all.uv.AddRange(keep.uv); all.c.AddRange(keep.c);
        foreach (int k in keep.tri) all.tri.Add(baseCount + k);
        var cut = all.Build(src.name + " (cut for Batwing Burrow)", hasUv, hasColour, hasSmooth);
        filter.sharedMesh = cut;
        if (ground.TryGetComponent<MeshCollider>(out var groundCollider)) groundCollider.sharedMesh = cut;

        if (lid.tri.Count > 0 && ground.TryGetComponent<MeshRenderer>(out var groundRenderer))
        {
            var lidGo = new GameObject("Snowfield lid over Batwing Burrow");
            lidGo.transform.SetParent(ground.transform, false);
            var mesh = lid.Build("Snowfield lid", hasUv, hasColour, hasSmooth);
            lidGo.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mat = new Material(groundRenderer.sharedMaterial) { name = "Moonlit snow (no outline)" };
            mat.SetShaderPassEnabled("SRPDefaultUnlit", false); // the outline hull is what shows from underneath
            lidGo.AddComponent<MeshRenderer>().sharedMaterial = mat;
            lidGo.AddComponent<MeshCollider>().sharedMesh = mesh;
        }
        Physics.SyncTransforms();
    }

    // ---------- bats ----------

    private enum Mode { Hidden, Hanging, Fleeing, Streaming, Swarming }

    private sealed class Bat
    {
        public Transform body, wingL, wingR;
        public Mode mode;
        public Vector3 pos, vel, home, a, b, jitter;
        public float flap, flapSpeed, clock, delay;
        public int stream;
    }

    private struct Stream
    {
        public float clock;
        public bool fromLeft, warned;
        public AudioSource loop, voice;
        public readonly List<Bat> bats;
        public Stream(List<Bat> bats) { this.bats = bats; clock = 0; fromLeft = true; warned = false; loop = null; voice = null; }
    }

    private WorkshopWalker walker;
    private Camera eyes;
    private Font font;
    private WorkshopTutorial tutorial;
    private ScreenWipe wipe;
    private AudioSource voice, burn;
    private AudioClip lightUp, goOut, attack, chitter, flyby, fallClip;
    private Material puff;
    private Transform torch, torchParent, bracketSpot;
    private Vector3 torchHome;
    private Light torchLight;
    private ParticleSystem flame;
    private GameObject batBody, batWingL, batWingR;
    private Vector3 wingOffsetL, wingOffsetR;
    private readonly List<Bat> roosting = new(), swarm = new();
    private Stream[] streams;
    private bool holding;
    private float burnLeft;
    private bool sputtered;
    private float darkTimer;   // seconds spent in the dark without a light

    // Old Flake, the snowman in the far mouth: answer his riddle to get out.
    private const float SnowmanS = 57.1f;       // where he stands
    private const float SnowmanReach = 2.5f;    // he stops you this far short of him
    private SnowmanGuard snowman;
    private bool talking;

    // the darkness: the toon shader has no ambient term, so the sun (and the fog) are what get dimmed
    private Light sun;
    private float sunBase, fogStartBase, fogEndBase;
    private Color fogBase;
    private bool captured;
    private float dark;

    // HUD
    private CanvasGroup gauge;
    private Image gaugeFill;
    private CanvasGroup caption;
    private Text captionTitle, captionDetail;
    private Coroutine captionRun;

    public static BatBurrow Begin(WorkshopWalker walker, Camera eyes, Font font, WorkshopTutorial tutorial)
    {
        var root = GameObject.Find("Icicle Cave");
        if (root == null) return null;
        var stage = new GameObject("Batwing Burrow Logic").AddComponent<BatBurrow>();
        stage.walker = walker;
        stage.eyes = eyes;
        stage.font = font;
        stage.tutorial = tutorial;
        stage.Build(root.transform);
        return stage;
    }

    // ---------- setup ----------

    private readonly Dictionary<Material, Material> unlit = new();

    // A copy of a toon material that the sun barely reaches (except at the far mouth), without outlines.
    // The outside of the burrow's skin: sunlit as usual, but without the outline shell (that's what showed as a slab).
    private readonly Dictionary<Material, Material> outside = new();

    private Material Outside(Material burrowCopy)
    {
        if (burrowCopy == null || !burrowCopy.HasProperty("_MainLightScale")) return burrowCopy;
        if (outside.TryGetValue(burrowCopy, out var copy)) return copy;
        copy = new Material(burrowCopy) { name = burrowCopy.name + " outside" };
        copy.SetFloat("_MainLightScale", 1f);
        copy.SetShaderPassEnabled("SRPDefaultUnlit", false);
        outside[burrowCopy] = copy;
        return copy;
    }

    private Material Unlit(Material m)
    {
        if (m == null || !m.HasProperty("_MainLightScale")) return m;
        if (unlit.TryGetValue(m, out var copy)) return copy;
        copy = new Material(m) { name = m.name + " (burrow)" };
        copy.SetFloat("_MainLightScale", TunnelSunlight);
        // No outline shell: the burrow's walls are open-backed, and at the bright mouth the shell's inside shows as a slab.
        copy.SetShaderPassEnabled("SRPDefaultUnlit", false);
        unlit[m] = copy;
        return copy;
    }

    // Adds a flipped copy of every triangle (normals turned round), so the mesh shows from both sides.
    private void DoubleSided(Transform t)
    {
        if (!t.TryGetComponent<MeshFilter>(out var mf) || mf.sharedMesh == null || !mf.sharedMesh.isReadable) return;
        if (!t.TryGetComponent<Renderer>(out var r)) return;
        var front = r.sharedMaterials;
        var both = new Material[front.Length * 2];
        for (int i = 0; i < front.Length; i++) { both[i] = front[i]; both[front.Length + i] = Outside(front[i]); }
        r.sharedMaterials = both;
        var src = mf.sharedMesh;
        var v = src.vertices;
        var nrm = src.normals;
        var uv = src.uv;
        var col = src.colors;
        var smooth = new List<Vector3>();
        src.GetUVs(3, smooth);
        int n = v.Length;
        var v2 = new Vector3[n * 2];
        var n2 = new Vector3[n * 2];
        v.CopyTo(v2, 0); v.CopyTo(v2, n);
        for (int i = 0; i < n; i++) { n2[i] = nrm.Length == n ? nrm[i] : Vector3.up; n2[n + i] = -n2[i]; }
        var mesh = new Mesh { name = src.name + " (both sides)", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        mesh.vertices = v2;
        mesh.normals = n2;
        if (uv.Length == n) { var u2 = new Vector2[n * 2]; uv.CopyTo(u2, 0); uv.CopyTo(u2, n); mesh.uv = u2; }
        if (col.Length == n) { var c2 = new Color[n * 2]; col.CopyTo(c2, 0); col.CopyTo(c2, n); mesh.colors = c2; }
        if (smooth.Count == n)
        {
            var s2 = new List<Vector3>(smooth);
            foreach (var s in smooth) s2.Add(-s);
            mesh.SetUVs(3, s2);
        }
        // The back faces get submeshes of their own (after the front ones): they face the outdoors, so they're lit
        // by the sun like any other rock out there.
        int count = src.subMeshCount;
        mesh.subMeshCount = count * 2;
        for (int sm = 0; sm < count; sm++)
        {
            var tri = src.GetTriangles(sm);
            var back = new int[tri.Length];
            for (int i = 0; i < tri.Length; i += 3)
            {
                back[i] = tri[i] + n;
                back[i + 1] = tri[i + 2] + n;
                back[i + 2] = tri[i + 1] + n;
            }
            mesh.SetTriangles(tri, sm);
            mesh.SetTriangles(back, count + sm);
        }
        mesh.RecalculateBounds();
        mf.sharedMesh = mesh;
    }

    private void Build(Transform root)
    {
        voice = gameObject.AddComponent<AudioSource>();
        voice.playOnAwake = false;
        voice.spatialBlend = 0;
        lightUp = Resources.Load<AudioClip>("Torch/Light");
        goOut = Resources.Load<AudioClip>("Torch/Out");
        attack = Resources.Load<AudioClip>("Bats/Attack");
        chitter = Resources.Load<AudioClip>("Bats/Chitter");
        flyby = Resources.Load<AudioClip>("Bats/Flyby");
        fallClip = Resources.Load<AudioClip>("Cave/Fall");
        puff = Resources.Load<Material>("Materials/PowderPuff");

        foreach (Transform child in root)
        {
            string n = child.name;
            if (!n.StartsWith("Dark |")) continue;
            if (child.TryGetComponent<Renderer>(out var r))
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                // Deep rock stays dark wherever it's seen from (even from the bright Gauntlet): only the torch lights it.
                // (the torch too: it never leaves the burrow alight)
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) mats[i] = Unlit(mats[i]);
                r.sharedMaterials = mats;
            }
            // The rock is a single skin: where the hill and the exit hood were cut away for it (and at seams), its
            // back shows - and back faces aren't drawn, so you saw straight through. Give it a back side.
            if (n == "Dark | Tunnel") DoubleSided(child);
            if (n == "Dark | Tunnel" || n.StartsWith("Dark | Floor") || n.StartsWith("Dark | Pit floor"))
                child.gameObject.AddComponent<MeshCollider>();
            else if (n == "Dark | Torch") torch = child;
            else if (n == "Dark | Bat body") batBody = child.gameObject;
            else if (n == "Dark | Bat wing L") batWingL = child.gameObject;
            else if (n == "Dark | Bat wing R") batWingR = child.gameObject;
            else if (n == "Dark | Grinch note") AddNoteText(child);
        }
        // The exit hood and the hill were cut open where the burrow passes through them: give them an inside too,
        // or you see through the cut (and their brown outline shell) into the snow beyond.
        // Their outline shells go too: through the seams between hood, hill, collar and tunnel they showed as brown strips.
        foreach (var name in new[] { "Ascent | Exit hood", "Ascent | Mound", "Exit | Mouth collar", "Exit | Ridge" })
            if (root.Find(name) is Transform cutOpen)
            {
                DoubleSided(cutOpen);
                if (cutOpen.TryGetComponent<Renderer>(out var cr))
                {
                    var mats = cr.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++) mats[i] = Outside(mats[i]);
                    cr.sharedMaterials = mats;
                }
            }
        // The ridge over the last climb is solid (you can walk up onto it from the path), and it covers the snow under it.
        if (root.Find("Exit | Ridge") is Transform ridge && !ridge.TryGetComponent<Collider>(out _)) ridge.gameObject.AddComponent<MeshCollider>();
        Physics.SyncTransforms();
        CutSnowfield();
        // The far mouth gets its daylight back: the sun reaches in over the last few metres (StolenStarToon SunReach).
        Vector3 mouth = Point(Length) + Ahead(Length - .5f) * .6f + Vector3.up * 1.2f;
        Shader.SetGlobalVector("_DaylightFrom", Point(Length - 6.5f) + Vector3.up * 1.2f);
        Shader.SetGlobalVector("_DaylightTo", new Vector4(mouth.x, mouth.y, mouth.z, 8f));
        sun = RenderSettings.sun;
        if (sun == null) sun = GameObject.Find("Winter Sun")?.GetComponent<Light>();

        if (torch != null)
        {
            torchHome = torch.position;
            torchParent = torch.parent;
            bracketSpot = new GameObject("Torch bracket spot").transform;
            bracketSpot.SetParent(transform, false);
            bracketSpot.SetPositionAndRotation(torch.position, torch.rotation);
            BuildFlame();
            // Its own flame lights the handle from right above, so most of it faced away and showed black:
            // while it burns the torch glows warm by itself.
            if (torch.TryGetComponent<Renderer>(out var tr))
            {
                var mats = tr.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null || !mats[i].HasProperty("_EmissionColor")) continue;
                    mats[i] = new Material(mats[i]) { name = mats[i].name + " (glowing)" };
                    torchGlow.Add(mats[i]);
                }
                tr.sharedMaterials = mats;
            }
            burn = torch.gameObject.AddComponent<AudioSource>();
            burn.playOnAwake = false;
            burn.loop = true;
            burn.clip = Resources.Load<AudioClip>("Torch/Burn");
            burn.spatialBlend = .85f;
            burn.minDistance = 1.5f;
            burn.maxDistance = 14f;
            burn.rolloffMode = AudioRolloffMode.Linear;
        }
        if (batBody != null && batWingL != null && batWingR != null)
        {
            wingOffsetL = batWingL.transform.position - batBody.transform.position;
            wingOffsetR = batWingR.transform.position - batBody.transform.position;
            batBody.SetActive(false);
            batWingL.SetActive(false);
            batWingR.SetActive(false);
            foreach (var r in Roosts) roosting.Add(NewBat());
            for (int i = 0; i < 14; i++) swarm.Add(NewBat());
            streams = new Stream[StreamS.Length];
            for (int k = 0; k < streams.Length; k++)
            {
                var list = new List<Bat>();
                for (int i = 0; i < StreamBats; i++) { var b = NewBat(); b.stream = k; list.Add(b); }
                streams[k] = new Stream(list)
                {
                    loop = Source3D("Stream " + (k + 1), (CrackL[k] + CrackR[k]) / 2, Resources.Load<AudioClip>("Bats/Swarm"), true),
                    voice = Source3D("Stream voice " + (k + 1), (CrackL[k] + CrackR[k]) / 2, null, false),
                };
            }
        }
        else streams = new Stream[0];

        BuildHud();
        snowman = SnowmanGuard.Create(transform, Point(SnowmanS) + Vector3.up * .02f, -Ahead(SnowmanS), font);
        wipe = ScreenWipe.Create(transform, font);
        Restore();
    }

    private AudioSource Source3D(string name, Vector3 at, AudioClip clip, bool loop)
    {
        var src = new GameObject(name).AddComponent<AudioSource>();
        src.transform.SetParent(transform, false);
        src.transform.position = at;
        src.playOnAwake = false;
        src.loop = loop;
        src.clip = clip;
        src.spatialBlend = 1;
        src.rolloffMode = AudioRolloffMode.Linear;
        src.minDistance = 2f;
        src.maxDistance = 20f;
        src.volume = 0;
        return src;
    }

    private Bat NewBat()
    {
        var body = Instantiate(batBody, transform);
        body.name = "Bat";
        var l = Instantiate(batWingL, body.transform);
        var r = Instantiate(batWingR, body.transform);
        l.transform.localPosition = wingOffsetL;
        r.transform.localPosition = wingOffsetR;
        l.transform.localRotation = r.transform.localRotation = Quaternion.identity;
        l.SetActive(true);
        r.SetActive(true);
        foreach (var rend in body.GetComponentsInChildren<Renderer>()) rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        body.SetActive(false);
        return new Bat { body = body.transform, wingL = l.transform, wingR = r.transform, flap = Random.value * 10f, flapSpeed = Random.Range(24f, 32f) };
    }

    // (scaled by building a new range: with two constants, startSizeMultiplier would overwrite the max one)
    private static ParticleSystem.MinMaxCurve FlameSize(float k) => new(.05f * k, .1f * k);

    private void BuildFlame()
    {
        torchLight = new GameObject("Torch light").AddComponent<Light>();
        torchLight.transform.SetParent(torch, false);
        torchLight.transform.localPosition = TorchTop + TorchAxis * .12f;
        torchLight.type = LightType.Point;
        torchLight.color = Glow;
        torchLight.range = 6.5f;
        torchLight.intensity = GlowIntensity;
        torchLight.shadows = LightShadows.None;

        flame = new GameObject("Torch flame").AddComponent<ParticleSystem>();
        flame.transform.SetParent(torch, false);
        flame.transform.localPosition = TorchTop - TorchAxis * .03f;
        flame.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = flame.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(.25f, .45f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(.05f, .2f);
        main.startSize = FlameSize(1f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, .8f, .35f, .85f), new Color(1f, .42f, .1f, .7f));
        main.gravityModifier = -.35f;
        main.maxParticles = 120;
        var emission = flame.emission;
        emission.rateOverTime = 70;
        var shape = flame.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = .02f;
        var size = flame.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.EaseInOut(0, 1, 1, .1f));
        var fade = flame.colorOverLifetime;
        fade.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(new Color(1f, .5f, .2f), .6f), new GradientColorKey(new Color(.3f, .25f, .25f), 1) },
            new[] { new GradientAlphaKey(.9f, 0), new GradientAlphaKey(.7f, .5f), new GradientAlphaKey(0, 1) });
        fade.color = g;
        var pr = flame.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = puff;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    private void BuildHud()
    {
        var go = new GameObject("Torch HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        go.transform.SetParent(transform, false);
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 19;
        var scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1600, 900);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

        // The torch gauge sits just above the stamina bar.
        var g = new GameObject("Torch gauge", typeof(RectTransform), typeof(CanvasGroup));
        var rt = (RectTransform)g.transform;
        rt.SetParent(go.transform, false);
        rt.anchorMin = rt.anchorMax = new Vector2(.5f, 0);
        rt.pivot = new Vector2(.5f, 0);
        rt.anchoredPosition = new Vector2(0, 64);
        rt.sizeDelta = new Vector2(420, 50);
        gauge = g.GetComponent<CanvasGroup>();
        gauge.alpha = 0;
        var frame = Img(rt, "Frame", new Color(.035f, .059f, .10f, .82f));
        frame.rectTransform.anchorMin = new Vector2(0, 0);
        frame.rectTransform.anchorMax = new Vector2(1, 0);
        frame.rectTransform.pivot = new Vector2(.5f, 0);
        frame.rectTransform.sizeDelta = new Vector2(0, 22);
        var track = Img(frame.rectTransform, "Track", new Color(.25f, .2f, .2f, .9f));
        track.rectTransform.anchorMin = Vector2.zero;
        track.rectTransform.anchorMax = Vector2.one;
        track.rectTransform.offsetMin = new Vector2(4, 4);
        track.rectTransform.offsetMax = new Vector2(-4, -4);
        gaugeFill = Img(track.rectTransform, "Fill", Flame);
        gaugeFill.rectTransform.anchorMin = Vector2.zero;
        gaugeFill.rectTransform.anchorMax = Vector2.one;
        gaugeFill.rectTransform.offsetMin = gaugeFill.rectTransform.offsetMax = Vector2.zero;
        var label = new GameObject("Label", typeof(RectTransform)).AddComponent<Text>();
        label.rectTransform.SetParent(rt, false);
        label.rectTransform.anchorMin = label.rectTransform.anchorMax = new Vector2(.5f, 0);
        label.rectTransform.anchoredPosition = new Vector2(0, 36);
        label.rectTransform.sizeDelta = new Vector2(400, 26);
        label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        label.fontSize = 17;
        label.text = Loc.T("T O R C H");
        label.color = new Color(1f, .85f, .62f, .9f);
        label.alignment = TextAnchor.MiddleCenter;
        label.raycastTarget = false;

        var cap = new GameObject("Caption", typeof(RectTransform), typeof(CanvasGroup));
        var crt = (RectTransform)cap.transform;
        crt.SetParent(go.transform, false);
        crt.anchorMin = crt.anchorMax = new Vector2(.5f, .5f);
        crt.anchoredPosition = new Vector2(0, 150);
        crt.sizeDelta = new Vector2(1300, 150);
        caption = cap.GetComponent<CanvasGroup>();
        caption.alpha = 0;
        var band = Img(crt, "Band", new Color(.06f, .03f, .02f, .72f));
        band.rectTransform.sizeDelta = new Vector2(1180, 140);
        captionTitle = Label(crt, "Title", 54, new Vector2(0, 26), new Color(1f, .9f, .72f));
        captionDetail = Label(crt, "Detail", 25, new Vector2(0, -32), new Color(1f, .8f, .55f));
    }

    private static Image Img(Transform parent, string name, Color color)
    {
        var image = new GameObject(name, typeof(RectTransform)).AddComponent<Image>();
        image.rectTransform.SetParent(parent, false);
        image.sprite = HudSprites.Rounded();
        image.type = Image.Type.Sliced;
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private Text Label(RectTransform parent, string name, int size, Vector2 pos, Color color)
    {
        var t = new GameObject(name, typeof(RectTransform)).AddComponent<Text>();
        t.rectTransform.SetParent(parent, false);
        t.rectTransform.sizeDelta = new Vector2(1140, size * 1.6f);
        t.rectTransform.anchoredPosition = pos;
        t.font = font;
        t.fontSize = size;
        t.color = color;
        t.alignment = TextAnchor.MiddleCenter;
        t.raycastTarget = false;
        var o = t.gameObject.AddComponent<Outline>();
        o.effectColor = new Color(.1f, .04f, .02f, .85f);
        o.effectDistance = new Vector2(2, -2);
        return TextFit.Shrink(t);
    }

    // G.'s note, nailed to the wall across from the torch.
    private void AddNoteText(Transform paper)
    {
        var rect = GrinchHandwriting.NoteCanvas(paper, new Vector3(-282.73f, 2.19f, -10.16f), new Vector3(-.6f, 0, .8f), .52f, .4f);
        var hand = GrinchHandwriting.Font(font);
        var rng = new System.Random(1229);
        GrinchHandwriting.Line(rect, hand, "Dark in here, isn't it? HA!", 2, 27, 0, rng);
        GrinchHandwriting.Line(rect, hand, "Take the torch. I'm not a MONSTER.", 44, 23, -4, rng);
        GrinchHandwriting.Line(rect, hand, "It won't last, though. Nothing does.", 82, 23, 4, rng);
        GrinchHandwriting.Line(rect, hand, "My bats hate the light... but they", 128, 23, -4, rng);
        GrinchHandwriting.Line(rect, hand, "LOVE the dark. Fifty years they've", 166, 23, 4, rng);
        GrinchHandwriting.Line(rect, hand, "kept me company. Nobody else did.", 204, 23, -6, rng);
        GrinchHandwriting.Line(rect, hand, "- G.", 252, 32, 150, rng);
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

    // ---------- the torch ----------

    private bool CanTake()
    {
        if (torch == null || holding || GameProgress.Has(Milestone.BatsCleared)) return false;
        Vector3 top = torch.TransformPoint(TorchTop * .5f);
        Vector3 to = top - eyes.transform.position;
        return to.magnitude < 2.4f && Vector3.Dot(eyes.transform.forward, to.normalized) > .7f;
    }

    private IEnumerator TakeTorch()
    {
        holding = true;
        burnLeft = BurnTime;
        sputtered = false;
        darkTimer = 0;
        Play(lightUp, .9f);
        GameProgress.Reach(Milestone.BatsEntered, RestartSpot(out float yaw), yaw);
        Caption("TAKE THE TORCH", "It won't burn for long - get through the burrow before it goes out!", 2.6f);
        // Into the right hand, held up and a little out in front.
        torch.SetParent(eyes.transform, true);
        Vector3 fromPos = torch.localPosition;
        Quaternion fromRot = torch.localRotation;
        Quaternion toRot = Quaternion.FromToRotation(TorchAxis, new Vector3(-.16f, 1f, .3f).normalized);
        Vector3 toPos = new(.3f, -.42f, .62f);
        for (float t = 0; t < 1 && holding; t += Time.deltaTime / .3f)
        {
            float k = Mathf.SmoothStep(0, 1, t);
            torch.localPosition = Vector3.Lerp(fromPos, toPos, k);
            torch.localRotation = Quaternion.Slerp(fromRot, toRot, k);
            yield return null;
        }
        if (!holding) yield break;
        torch.localPosition = toPos;
        torch.localRotation = toRot;
    }

    // Lit and back in its bracket.
    private void ReturnTorch()
    {
        holding = false;
        if (torch == null) return;
        torch.SetParent(torchParent, true);
        torch.SetPositionAndRotation(bracketSpot.position, bracketSpot.rotation);
        bool cleared = GameProgress.Has(Milestone.BatsCleared);
        torch.gameObject.SetActive(!cleared);
        SetFlame(cleared ? 0 : 1);
        burnLeft = BurnTime;
    }

    private readonly List<Material> torchGlow = new();

    // How brightly the torch itself glows (0 = out).
    private void SetGlow(float k)
    {
        foreach (var m in torchGlow)
        {
            Color c = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.white;
            m.SetColor("_EmissionColor", new Color(c.r * 1f, c.g * .85f, c.b * .7f) * (.45f * k));
        }
    }

    private void SetFlame(float k)
    {
        SetGlow(k > 0 ? 1 : 0);
        if (torchLight != null) torchLight.enabled = k > 0;
        if (flame == null) return;
        if (k > 0 && !flame.isPlaying) flame.Play();
        else if (k <= 0 && flame.isPlaying) flame.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        if (burn != null)
        {
            if (k > 0 && !burn.isPlaying && burn.clip != null) burn.Play();
            else if (k <= 0 && burn.isPlaying) burn.Stop();
        }
    }

    // The flame flickers; with little left it gutters, shrinks and the pool of light closes in.
    private void Flicker()
    {
        if (torchLight == null || !torchLight.enabled) return;
        float left = holding ? burnLeft : BurnTime;
        float low = 1 - Mathf.Clamp01(left / LowAt);
        float n = Mathf.PerlinNoise(Time.time * 7f, 3.1f);
        float gutter = low > 0 ? Mathf.Clamp01(Mathf.PerlinNoise(Time.time * 13f, 8.7f) * 1.6f - .55f) * low : 0;
        torchLight.intensity = GlowIntensity * (1 - .35f * low) * (.9f + .2f * n) * (1 - .7f * gutter);
        torchLight.range = Mathf.Lerp(6.5f, 3.8f, low) * (.95f + .1f * n);
        SetGlow((1 - .45f * low) * (.9f + .2f * n) * (1 - .7f * gutter));
        var main = flame.main;
        main.startSize = FlameSize(Mathf.Lerp(1f, .45f, low) * (1 - .5f * gutter));
        if (burn != null) burn.volume = .55f * WorkshopTitleMenu.SfxVolume * (1 - .5f * gutter);
    }

    // ---------- the darkness ----------

    private void UpdateDarkness(Vector3 p)
    {
        float target = 0;
        float s = Along(p, out float off, out float floor);
        if (off < 2.4f && p.y > floor - 8f && p.y < floor + 4.8f && s > -.5f && s < Length + .5f)
            target = Smooth(.4f, 4.2f, s) * (1 - Smooth(Length - 5.5f, Length - .2f, s));
        dark = Mathf.MoveTowards(dark, target, Time.deltaTime * 1.5f);
        if (sun == null) return;
        if (dark <= 0)
        {
            if (captured) Undarken();
            return;
        }
        if (!captured)
        {
            captured = true;
            sunBase = sun.intensity;
            fogBase = RenderSettings.fogColor;
            fogStartBase = RenderSettings.fogStartDistance;
            fogEndBase = RenderSettings.fogEndDistance;
        }
        float k = Mathf.SmoothStep(0, 1, dark);
        sun.intensity = sunBase * (1 - .975f * k);
        RenderSettings.fogColor = Color.Lerp(fogBase, Dark, k);
        RenderSettings.fogStartDistance = Mathf.Lerp(fogStartBase, 1.2f, k);
        RenderSettings.fogEndDistance = Mathf.Lerp(fogEndBase, 12f, k);
    }

    private void Undarken()
    {
        if (!captured) return;
        captured = false;
        if (sun != null) sun.intensity = sunBase;
        RenderSettings.fogColor = fogBase;
        RenderSettings.fogStartDistance = fogStartBase;
        RenderSettings.fogEndDistance = fogEndBase;
    }

    // ---------- bat flying ----------

    private void Pose(Bat b, Vector3 at, Vector3 heading, bool upsideDown, float flapAmount)
    {
        b.body.gameObject.SetActive(true);
        b.body.position = at;
        if (heading.sqrMagnitude > 1e-6f)
            b.body.rotation = Quaternion.LookRotation(-heading.normalized, upsideDown ? Vector3.down : Vector3.up); // (the model faces -z)
        b.flap += Time.deltaTime * b.flapSpeed;
        float a = flapAmount > 0 ? Mathf.Sin(b.flap) * 62f * flapAmount + 8f : -78f; // folded when hanging
        b.wingL.localRotation = Quaternion.Euler(0, 0, a);
        b.wingR.localRotation = Quaternion.Euler(0, 0, -a);
    }

    private static void Hide(Bat b)
    {
        b.mode = Mode.Hidden;
        b.body.gameObject.SetActive(false);
    }

    private void HangAll()
    {
        for (int i = 0; i < roosting.Count; i++)
        {
            var b = roosting[i];
            float s = Roosts[i].x;
            Vector3 c = Point(s), ahead = Ahead(s), side = Vector3.Cross(Vector3.up, ahead);
            Vector3 from = c + side * Roosts[i].y + Vector3.up * 1.6f;
            float top = Physics.Raycast(from, Vector3.up, out var hit, 4f, ~0, QueryTriggerInteraction.Ignore) ? hit.point.y : c.y + 3.6f;
            b.home = new Vector3(from.x, top - .13f, from.z);
            b.mode = Mode.Hanging;
            b.clock = Random.value * 5f;
            Pose(b, b.home, Quaternion.AngleAxis(Random.Range(0, 360f), Vector3.up) * Vector3.forward, true, 0);
        }
    }

    private void UpdateRoost(Vector3 player, float playerS, bool lit)
    {
        for (int i = 0; i < roosting.Count; i++)
        {
            var b = roosting[i];
            if (b.mode == Mode.Hanging)
            {
                // a little shuffle now and then
                b.clock -= Time.deltaTime;
                if (b.clock < 0) { b.clock = Random.Range(2f, 6f); b.flap = 0; }
                float stir = b.clock > 0 && b.flap < Mathf.PI * 2 ? .25f : 0;
                Pose(b, b.home, b.body.rotation * Vector3.back, true, stir);
                if (lit && (b.home - player).sqrMagnitude < 3.4f * 3.4f)
                {
                    // scatter down the tunnel, away from the light
                    b.mode = Mode.Fleeing;
                    b.pos = b.home;
                    b.clock = 0;
                    float s = Roosts[i].x;
                    b.delay = Mathf.Sign(s - playerS + .01f); // which way along the tunnel
                    b.a = new Vector3(Random.Range(-.3f, .3f), Random.Range(-.2f, .15f), 0);
                    if (flyby != null && Random.value < .6f)
                        AudioSource.PlayClipAtPoint(flyby, b.home, .7f * WorkshopTitleMenu.SfxVolume);
                }
            }
            else if (b.mode == Mode.Fleeing)
            {
                b.clock += Time.deltaTime;
                float s = Roosts[i].x + b.delay * (b.clock * 7.5f);
                Vector3 c = Point(s), ahead = Ahead(s) * b.delay, side = Vector3.Cross(Vector3.up, ahead);
                Vector3 at = c + Vector3.up * (2.2f + b.a.y + .25f * Mathf.Sin(b.clock * 9f)) + side * (b.a.x + .2f * Mathf.Sin(b.clock * 6f + i));
                Vector3 dir = at - b.pos;
                b.pos = at;
                Pose(b, at, dir.sqrMagnitude > 1e-6f ? dir : ahead, false, 1);
                if (b.clock > 2.6f || s < 1f || s > Length - 1f) Hide(b);
            }
        }
    }

    private void UpdateStreams(Vector3 player, float playerS, bool here)
    {
        for (int k = 0; k < streams.Length; k++)
        {
            ref var st = ref streams[k];
            st.clock += Time.deltaTime;
            if (st.clock >= StreamPeriod)
            {
                st.clock -= StreamPeriod;
                st.fromLeft = !st.fromLeft;
                st.warned = false;
                for (int i = 0; i < st.bats.Count; i++)
                {
                    var b = st.bats[i];
                    b.mode = Mode.Streaming;
                    b.delay = i * StreamGap;
                    b.jitter = new Vector3(Random.Range(-.22f, .22f), Random.Range(-.35f, .35f), Random.Range(-.3f, .3f));
                }
            }
            if (!st.warned && st.clock > StreamPeriod - StreamWarn)
            {
                st.warned = true;
                if (here && chitter != null) st.voice.PlayOneShot(chitter, .9f * WorkshopTitleMenu.SfxVolume);
            }
            Vector3 a = st.fromLeft ? CrackL[k] : CrackR[k], b2 = st.fromLeft ? CrackR[k] : CrackL[k];
            Vector3 along = Ahead(StreamS[k]);
            bool pouring = false;
            foreach (var b in st.bats)
            {
                if (b.mode != Mode.Streaming) continue;
                float t = (st.clock - b.delay) / StreamCross;
                if (t < 0) { b.body.gameObject.SetActive(false); continue; }
                if (t > 1) { Hide(b); continue; }
                pouring = true;
                Vector3 at = Vector3.Lerp(a, b2, t) + Vector3.up * (.35f * Mathf.Sin(t * Mathf.PI) + b.jitter.y)
                             + along * (b.jitter.z * Mathf.Sin(t * Mathf.PI));
                Pose(b, at, b2 - a, false, 1);
            }
            float want = here && pouring ? 1f : 0f;
            st.loop.volume = Mathf.MoveTowards(st.loop.volume, want * .9f * WorkshopTitleMenu.SfxVolume, Time.deltaTime * 6f);
            if (st.loop.volume > 0 && !st.loop.isPlaying && st.loop.clip != null) st.loop.Play();
            else if (st.loop.volume <= 0 && st.loop.isPlaying) st.loop.Stop();
        }
    }

    private bool StreamHits(float playerS, Vector3 p)
    {
        for (int k = 0; k < streams.Length; k++)
        {
            if (Mathf.Abs(playerS - StreamS[k]) > StreamReach) continue;
            float floor = Point(StreamS[k]).y;
            if (p.y > floor + 2.4f) continue;
            foreach (var b in streams[k].bats)
            {
                if (b.mode != Mode.Streaming) continue;
                float t = (streams[k].clock - b.delay) / StreamCross;
                if (t >= 0 && t <= 1) return true;
            }
        }
        return false;
    }

    private void ResetStreams()
    {
        for (int k = 0; k < streams.Length; k++)
        {
            streams[k].clock = StreamPhase[k];
            streams[k].warned = streams[k].clock > StreamPeriod - StreamWarn;
            foreach (var b in streams[k].bats) Hide(b);
            if (streams[k].loop != null) { streams[k].loop.volume = 0; streams[k].loop.Stop(); }
        }
    }

    // ---------- sent back ----------

    private enum Mishap { Stream, Dark, Fall }

    private IEnumerator SendBack(Mishap why)
    {
        Busy = true;
        walker.enabled = false;
        walker.SpeedMultiplier = 1;
        Vector3 p = walker.transform.position;
        var facing = walker.transform.rotation;
        float pitch = walker.Pitch;

        if (why == Mishap.Fall)
        {
            Play(fallClip, .9f);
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
            if (why == Mishap.Dark)
            {
                // The light dies... and in the dark, eyes. Lots of eyes.
                if (holding && torchLight != null && torchLight.enabled)
                {
                    Play(goOut, 1f);
                    float i0 = torchLight.intensity;
                    for (float t = 0; t < 1; t += Time.deltaTime / .7f)
                    {
                        torchLight.intensity = i0 * (1 - t) * (Random.value < .3f ? .3f : 1f);
                        var main = flame.main;
                        main.startSize = FlameSize(.4f * (1 - t));
                        yield return null;
                    }
                }
                SetFlame(0);
                Play(chitter, 1f);
                Vector3 eye = eyes.transform.position;
                for (int i = 0; i < swarm.Count; i++)
                {
                    var b = swarm[i];
                    b.mode = Mode.Swarming;
                    b.a = Random.onUnitSphere; b.a.y = Mathf.Abs(b.a.y) * .5f;
                    b.delay = Random.Range(0f, .5f);
                }
                for (float t = 0; t < 1.3f; t += Time.deltaTime)
                {
                    eye = eyes.transform.position;
                    foreach (var b in swarm)
                    {
                        float k = Mathf.Clamp01((t - b.delay) / .9f);
                        Vector3 at = eye + b.a * Mathf.Lerp(7f, 2.2f, k) + Vector3.up * .3f * Mathf.Sin(t * 5f + b.flapSpeed);
                        Pose(b, at, eye - at, false, 1);
                    }
                    walker.Place(p, facing, Mathf.Lerp(walker.Pitch, pitch, .1f));
                    yield return null;
                }
            }
            // The swarm hits: wings everywhere.
            Play(attack, 1f);
            foreach (var b in swarm)
            {
                b.mode = Mode.Swarming;
                b.a = Random.onUnitSphere;
                b.vel = Random.onUnitSphere;
                b.clock = Random.value * 6f;
            }
            for (float t = 0; t < .7f; t += Time.deltaTime)
            {
                Vector3 eye = eyes.transform.position;
                foreach (var b in swarm)
                {
                    b.clock += Time.deltaTime * 7f;
                    Vector3 orbit = Quaternion.AngleAxis(b.clock * 60f, b.vel) * b.a;
                    Vector3 at = eye + orbit * Mathf.Lerp(1.6f, .45f, t / .7f) + eyes.transform.forward * .3f;
                    Pose(b, at, Vector3.Cross(b.vel, orbit), false, 1);
                }
                var shake = new Vector3(Random.Range(-1f, 1f), 0, Random.Range(-1f, 1f)) * .05f;
                walker.Place(p + shake, facing, pitch + Random.Range(-4f, 4f));
                yield return null;
            }
        }

        string title = why switch
        {
            Mishap.Fall => "WHOOPS! Down into the dark.",
            Mishap.Dark => holding ? "THE TORCH WENT OUT!" : "TOO DARK TO GO ON!",
            _ => "BATTED DOWN!",
        };
        float startY = p.y, startPitch = walker.Pitch;
        bool cleared = GameProgress.Has(Milestone.BatsCleared);
        yield return wipe.Run(title, cleared ? "The bats chase you back out into the snow" : "The bats chase you back to the torch", why == Mishap.Fall ? Pit : Bats,
            t =>
            {
                if (why == Mishap.Fall) walker.Place(new Vector3(p.x, startY - 7f * t * t, p.z), facing, Mathf.Lerp(startPitch, -55f, t));
                else walker.Place(new Vector3(p.x, Mathf.Lerp(startY, startY - .9f, t * t), p.z), facing, Mathf.Lerp(startPitch, 30f, t));
            },
            () =>
            {
                ResetStage();
                Vector3 at = RestartSpot(out float yaw);
                walker.Place(at, Quaternion.Euler(0, yaw, 0), 6f);
            },
            coverTime: .26f, hold: .45f, revealTime: .24f);
        walker.enabled = true;
        Busy = false;
    }

    // Old Flake stops you in the mouth with a riddle: right, he hops off out of the way; wrong, he bowls you back to the torch.
    private IEnumerator MeetSnowman()
    {
        Busy = true;
        talking = true;
        walker.enabled = false;
        walker.SpeedMultiplier = 1;
        // turn to face him
        Vector3 p = walker.transform.position;
        Quaternion fromRot = walker.transform.rotation;
        float fromPitch = walker.Pitch;
        Vector3 to = snowman.Face - (p + Vector3.up * 1.24f);
        Vector3 flat = new(to.x, 0, to.z);
        Quaternion toRot = Quaternion.LookRotation(flat.sqrMagnitude > 1e-4f ? flat : walker.transform.forward, Vector3.up);
        float toPitch = -Mathf.Atan2(to.y, flat.magnitude) * Mathf.Rad2Deg + 4f;
        for (float t = 0; t < 1; t += Time.deltaTime / .5f)
        {
            float k = Mathf.SmoothStep(0, 1, t);
            walker.Place(p, Quaternion.Slerp(fromRot, toRot, k), Mathf.Lerp(fromPitch, toPitch, k));
            yield return null;
        }

        bool right = false;
        yield return snowman.Converse(r => right = r);
        if (right)
        {
            yield return snowman.Leave(Ahead(Length - .3f), new Vector3(-.2f, 0, 1f)); // (north, along the foot of the mountain: Frostbite Path bends off east)
            talking = false;
            GameProgress.Reach(Milestone.BatsCleared, Point(Length - 1.2f) + Vector3.up * .05f, Mathf.Atan2(Ahead(Length - 1f).x, Ahead(Length - 1f).z) * Mathf.Rad2Deg);
            Caption("THROUGH THE BURROW!", "Daylight ahead...", 1.8f);
        }
        else
        {
            yield return snowman.Throw(eyes.transform);
            float startY = p.y, startPitch = walker.Pitch;
            yield return wipe.Run("WRONG ANSWER!", "Old Flake bowls you back to the torch", default,
                t => walker.Place(new Vector3(p.x, Mathf.Lerp(startY, startY - .6f, t * t), p.z), walker.transform.rotation, Mathf.Lerp(startPitch, 25f, t)),
                () =>
                {
                    ResetStage();
                    Vector3 at = RestartSpot(out float yaw);
                    walker.Place(at, Quaternion.Euler(0, yaw, 0), 6f);
                },
                coverTime: .22f, hold: .6f, revealTime: .24f);
        }
        talking = false;
        walker.enabled = true;
        Busy = false;
    }

    // By the bracket, looking down the tunnel with the torch just in view on the left.
    private Vector3 RestartSpot(out float yaw)
    {
        if (GameProgress.Has(Milestone.BatsCleared))
        {
            // Through already: back at the far mouth, facing out into the daylight.
            Vector3 ahead = Ahead(Length - 1f);
            yaw = Mathf.Atan2(ahead.x, ahead.z) * Mathf.Rad2Deg;
            return Point(Length - 1.2f) + Vector3.up * .05f;
        }
        Vector3 at = Point(RestartS) + Vector3.up * .05f;
        Vector3 look = Ahead(RestartS) + (torchHome - at).normalized * .9f;
        yaw = Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg;
        return at;
    }

    private void Play(AudioClip clip, float volume)
    {
        if (clip != null) voice.PlayOneShot(clip, volume * WorkshopTitleMenu.SfxVolume);
    }

    // ---------- state ----------

    private void ResetStage()
    {
        ReturnTorch();
        sputtered = false;
        darkTimer = 0;
        foreach (var b in swarm) Hide(b);
        HangAll();
        ResetStreams();
        gauge.alpha = 0;
        talking = false;
        if (snowman != null) snowman.ResetGuard(GameProgress.Has(Milestone.BatsCleared));
    }

    public void Restore()
    {
        StopAllCoroutines();
        captionRun = null;
        Busy = false;
        caption.alpha = 0;
        ResetStage();
    }

    private void Update()
    {
        if (walker == null) return;
        if (Time.timeScale == 0)
        {
            foreach (var st in streams) if (st.loop != null) st.loop.volume = 0;
            if (burn != null) burn.volume = 0;
            return;
        }
        Vector3 p = walker.transform.position;
        UpdateDarkness(p);
        Flicker();
        float s = Along(p, out float off, out float floor);
        bool here = off < 2.4f && s > -2.5f && s < Length + 1f && p.y > floor - 8f && p.y < floor + 4.8f;
        bool cleared = GameProgress.Has(Milestone.BatsCleared);
        bool lit = holding && torchLight != null && torchLight.enabled;
        Vector3 light = lit ? torch.position : p;
        UpdateRoost(light, s, lit || cleared);
        if (!cleared) UpdateStreams(p, s, here);
        else foreach (var st in streams) { foreach (var b in st.bats) if (b.mode != Mode.Hidden) Hide(b); if (st.loop != null) st.loop.volume = 0; }

        if (snowman != null) snowman.Watch(p, Time.deltaTime);
        gauge.alpha = Mathf.MoveTowards(gauge.alpha, holding && !cleared && !talking ? 1 : 0, Time.deltaTime * 4f);
        if (holding)
        {
            float k = Mathf.Clamp01(burnLeft / BurnTime);
            gaugeFill.rectTransform.anchorMax = new Vector2(k, 1);
            gaugeFill.color = burnLeft < LowAt ? Color.Lerp(new Color(.93f, .3f, .2f), Flame, Mathf.PingPong(Time.time * 3f, 1f)) : Flame;
        }

        if (Busy || !walker.enabled) return;
        // Wandered off with the torch (back into the Gauntlet, or out into the snow): it goes back in its bracket.
        if (holding && (!here || s < -.8f || s > Length - .3f) && !InTunnel(p))
        {
            if (cleared && s > Length - 1f) { Play(goOut, .7f); SetFlame(0); torch.gameObject.SetActive(false); holding = false; }
            else if (!cleared) ReturnTorch();
        }
        if (cleared)
        {
            // Wandering back into the dark without a light: the bats drive you out into the snow again.
            if (InTunnel(p) && s > 5.2f && s < Length - 4.5f)
            {
                darkTimer += Time.deltaTime;
                if (darkTimer > .8f) { StartCoroutine(SendBack(Mishap.Dark)); return; }
            }
            else darkTimer = 0;
            if (InTunnel(p) && p.y < floor - 1.1f) StartCoroutine(SendBack(Mishap.Fall));
            return;
        }
        if (!GameProgress.Has(Milestone.FakeShard)) return;

        if (!holding && s < 6f && here && CanTake())
        {
            tutorial?.OfferPrompt("Take the torch");
            if (Keyboard.current?.eKey.wasPressedThisFrame == true) { StartCoroutine(TakeTorch()); return; }
        }
        if (!InTunnel(p)) return;

        if (holding)
        {
            burnLeft -= Time.deltaTime;
            if (!sputtered && burnLeft < LowAt)
            {
                sputtered = true;
                Caption("THE TORCH IS GUTTERING!", "Hurry - it's about to go out.", 1.6f);
            }
            if (burnLeft <= 0) { StartCoroutine(SendBack(Mishap.Dark)); return; }
        }
        else if (s > 5.2f)
        {
            // In the pitch dark without a light, the bats close in fast.
            darkTimer += Time.deltaTime;
            if (darkTimer > .8f) { StartCoroutine(SendBack(Mishap.Dark)); return; }
        }
        if (p.y < floor - 1.1f)
        {
            StartCoroutine(SendBack(Mishap.Fall));
            return;
        }
        if (StreamHits(s, p))
        {
            StartCoroutine(SendBack(Mishap.Stream));
            return;
        }
        if (snowman != null && !snowman.Gone)
        {
            if (s > SnowmanS - SnowmanReach) StartCoroutine(MeetSnowman());
            return;
        }
        if (s > Length - ClearedFromEnd && holding)
        {
            GameProgress.Reach(Milestone.BatsCleared, Point(Length - 1.2f) + Vector3.up * .05f, Mathf.Atan2(Ahead(Length - 1f).x, Ahead(Length - 1f).z) * Mathf.Rad2Deg);
            Caption("THROUGH THE BURROW!", "Daylight ahead...", 1.8f);
        }
    }

    private void OnDestroy()
    {
        Busy = false;
        Undarken();
        Shader.SetGlobalVector("_DaylightTo", Vector4.zero);
    }
}
