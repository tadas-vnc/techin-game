using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Shatterwater: the lake past Needlewood's ice gate. G. smashed its ice to pieces, and what's left drifts
// round and round on the open water. The gate opens straight onto the water, so there's no walking round it:
// hop east from floe to floe, then turn left (an arrow-shaped floe points the way) and ride the floes all the
// way up the lake's long north arm, timing each jump as they swing near and away. The water is freezing: fall
// in and you're back at the gate. There's no shard on the far shore, only G.'s footprints heading into the trees.
// The lake is carved into the snowfield (and the frozen lake's north rim): the triangles under it are swapped for
// a finer copy, sunk into a basin, with a little lip of snow raised round it wherever the ground is lower than the
// water. No floe ever drifts within jumping distance of any shore but the far one, and an invisible fence just
// past the waterline catches anyone who tries anyway.
internal sealed class ShatterwaterStage : MonoBehaviour
{
    public static bool Busy { get; private set; } // fallen in, or just come ashore

    // ---------- the lie of the lake (Unity world space) ----------
    // An L: a short leg east from the gate, then the long arm north (to the left as you come through the gate).
    private static readonly Rect LegA = Rect.MinMaxRect(-118f, 4.6f, -99f, 21.5f);
    private static readonly Rect LegB = Rect.MinMaxRect(-110.5f, 4.6f, -88.5f, 78f);
    private const float CornerA = 3f, CornerB = 4f;
    private const float Falloff = 1.2f, Deep = 1.4f;              // how quickly the bed drops away, and how far
    private const float Lip = 2.5f, LipFade = 2.5f;               // the raised shore: full height, then fading out
    private static readonly Rect Clearing = Rect.MinMaxRect(-111.1f, 77f, -87.9f, 90f); // the far (north) shore
    private const float ShoreZ = 77.5f;                           // come ashore past here
    private static readonly Vector2 StartXZ = new(-119.2f, 10.8f); // in the shattered gate
    private const float Yaw = 90f;
    private const float EnterX = -118.6f;                         // out of the gate: the caption
    private const float FloeTop = .3f;                            // above the water
    private const float GateZ0 = 8.2f, GateZ1 = 13.4f;            // Needlewood's gate gap

    // The floes you can stand on, in order up the lake, and how each one drifts:
    // x = cx + ax sin(fx w t + px), z = cz + az sin(fz w t + pz), w = 2 pi / period. (Tuned so every jump
    // opens up for a while each lap, no two floes ever meet, and none comes near a shore but the far one.)
    private readonly struct Drift
    {
        public readonly Vector2 centre;
        public readonly float r, ax, az, period, fx, fz, px, pz, spin;
        public Drift(float cx, float cz, float r, float ax, float az, float period, float fx = 1, float fz = 1, float px = 0, float pz = Mathf.PI / 2, float spin = 0)
        {
            centre = new Vector2(cx, cz); this.r = r; this.ax = ax; this.az = az; this.period = period; this.fx = fx; this.fz = fz; this.px = px; this.pz = pz; this.spin = spin;
        }
        public Vector2 At(float t)
        {
            float w = 2 * Mathf.PI / period;
            return centre + new Vector2(ax * Mathf.Sin(fx * w * t + px), az * Mathf.Sin(fz * w * t + pz));
        }
    }

    private const int ArrowIndex = 3;
    private static readonly Drift[] Course =
    {
        new(-114.6f, 11.2f, 1.4f, .3f, .3f, 7f),                        // bobbing just off the gate
        new(-110.6f, 11.8f, 1.2f, 0, 2.2f, 6f, pz: 0),                  // sliding back and forth
        new(-106.6f, 12.4f, 1.25f, 1.2f, 1.2f, 8f),                     // going round in circles
        new(-101.8f, 12.8f, 2f, 0, 1.5f, 7f, pz: 0),                    // the arrow: turn left! (nodding that way)
        new(-100.4f, 18.4f, 1.3f, 1.8f, 0, 6f, pz: 0),                  // to and fro across the arm
        new(-99.4f, 23.2f, 1.7f, .4f, .4f, 11f, px: 1, pz: 1 + Mathf.PI / 2, spin: 14f), // a big one, turning
        new(-100.4f, 27.8f, 1.1f, 1.5f, 0, 5f, pz: 0),                  // to and fro, quickly
        new(-99.6f, 32.6f, 1.3f, 1.2f, 1.3f, 10f, fz: 2, px: .5f, pz: 0), // a figure of eight
        new(-98.8f, 37.9f, 1.5f, .8f, .8f, 9f),
        new(-100.2f, 42.9f, 1.2f, 0, 1.5f, 6f, pz: 0),
        new(-99.4f, 47.8f, 1.6f, .35f, .35f, 8f, spin: -10f),           // a big slow one halfway: catch your breath
        new(-98.4f, 52.2f, 1.1f, 1.6f, 0, 4.5f, pz: 0),
        new(-99.6f, 56.8f, 1.3f, 1.1f, 1.1f, 7f),
        new(-100.4f, 61.8f, 1.2f, 1.2f, 1f, 9f, fz: 2, px: 1, pz: 0),
        new(-99f, 67f, 1.4f, 0, 1.2f, 6.5f, pz: 0),
        new(-99.6f, 71.3f, 1.2f, 1.7f, 0, 5f, pz: 1),
        new(-99.2f, 75.1f, 1.6f, .5f, .5f, 8f),                         // the last one, by the far shore
    };

    // The arrow floe's outline (pointing +z, which is left as you come out of the gate), and a point it's
    // star-shaped about.
    private static readonly Vector2[] ArrowRim =
    {
        new(.65f, .2f), new(1.6f, .2f), new(0, 2f), new(-1.6f, .2f), new(-.65f, .2f), new(-.65f, -2f), new(.65f, -2f),
    };
    private static readonly Vector2 ArrowHub = new(0, .3f);

    private sealed class Floe
    {
        public Drift drift;
        public Transform t, foam;
        public float yaw0, bobPhase, dip, dipVel;
        public bool decor;
    }

    private WorkshopWalker walker;
    private Camera eyes;
    private Font font;
    private ScreenWipe wipe;
    private AudioSource voice, lapping;
    private AudioClip splashClip, landClip, ashoreClip;
    private Material puff;
    private MeshCollider snowCollider, lakeRimCollider;
    private readonly List<Collider> grounds = new();
    private ParticleSystem spray;
    private Image chill;
    private CanvasGroup caption;
    private Text captionTitle, captionDetail;
    private Coroutine captionRun;

    private readonly List<Floe> floes = new();
    private readonly Dictionary<Collider, Floe> floeOf = new();
    private float waterY, clock;
    private Floe underfoot;
    private bool welcomed;

    public static ShatterwaterStage Begin(WorkshopWalker walker, Camera eyes, Font font)
    {
        var stage = new GameObject("Shatterwater Logic").AddComponent<ShatterwaterStage>();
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
        var snowfield = GameObject.Find("Surroundings | Snowfield");
        if (snowfield == null) return false;
        if (!snowfield.TryGetComponent(out snowCollider)) snowCollider = snowfield.AddComponent<MeshCollider>();
        grounds.Add(snowCollider);
        // the frozen lake's bowl comes up to just south of here: its north rim gets carved too
        var lakeRim = GameObject.Find("Lake | Basin");
        if (lakeRim != null && lakeRim.TryGetComponent<MeshFilter>(out _))
        {
            if (!lakeRim.TryGetComponent(out lakeRimCollider)) lakeRimCollider = lakeRim.AddComponent<MeshCollider>();
            grounds.Add(lakeRimCollider);
        }
        var kit = Resources.Load<GameObject>("Props/Needlewood");
        var ice = kit != null && kit.transform.Find("Ice needle") is { } needle && needle.GetComponentInChildren<Renderer>() is { } nr ? nr.sharedMaterial : null;

        puff = Resources.Load<Material>("Materials/PowderPuff");
        voice = gameObject.AddComponent<AudioSource>();
        voice.playOnAwake = false;
        voice.spatialBlend = 0;
        lapping = gameObject.AddComponent<AudioSource>();
        lapping.playOnAwake = false;
        lapping.spatialBlend = 0;
        lapping.loop = true;
        lapping.volume = 0;
        lapping.clip = Resources.Load<AudioClip>("Shatterwater/WaterLoop");
        splashClip = Resources.Load<AudioClip>("Shatterwater/Splash");
        landClip = Resources.Load<AudioClip>("Shatterwater/FloeLand");
        ashoreClip = Resources.Load<AudioClip>("Gate/KeyRestored");

        SnowBanks.ClearSpruces(Rect.MinMaxRect(-118.6f, 1.5f, -95.5f, 25f), "Shatterwater");
        SnowBanks.ClearSpruces(Rect.MinMaxRect(-113.5f, 1.5f, -85.5f, 81f), "Shatterwater");
        SnowBanks.ClearSpruces(Rect.MinMaxRect(-110.6f, 77f, -88.4f, 89.4f), "Shatterwater");
        // the water sits a little below the floor of the gate (the shore is raised wherever the ground is lower)
        waterY = Mathf.Clamp(Ground(StartXZ.x, StartXZ.y) - .75f, .6f, 2.2f);
        Carve(snowfield, snowCollider, "Shatterwater | Basin");
        if (lakeRimCollider != null) Carve(lakeRimCollider.gameObject, lakeRimCollider, "Shatterwater | Basin (frozen lake rim)");
        Physics.SyncTransforms();
        BuildWater();
        BuildFences();
        BuildFloes(ice);
        BuildFootprints();
        spray = Spray();
        BuildOverlay();
        wipe = ScreenWipe.Create(transform, font);
        Restore();
        return true;
    }

    private float Ground(float x, float z)
    {
        var ray = new Ray(new Vector3(x, 80f, z), Vector3.down);
        float y = float.MinValue;
        foreach (var c in grounds)
            if (c != null && c.Raycast(ray, out var hit, 200f)) y = Mathf.Max(y, hit.point.y);
        return y == float.MinValue ? 2f : y;
    }

    private Vector3 Spot(Vector2 xz) => new(xz.x, Ground(xz.x, xz.y), xz.y);
    private Vector3 StartSpot => Spot(StartXZ) + Vector3.up * .06f;

    private static bool OverLake(Vector3 p) => Inside(p.x, p.z) > -2.6f;
    private static bool InStage(Vector3 p) => (Inside(p.x, p.z) > -3f || Clearing.Contains(new Vector2(p.x, p.z))) && p.y > -2f && p.y < 14f;

    // Signed distance inside a rounded rectangle (negative outside).
    private static float InRect(Rect r, float corner, float x, float z)
    {
        var half = r.size / 2 - Vector2.one * corner;
        var q = new Vector2(Mathf.Abs(x - r.center.x), Mathf.Abs(z - r.center.y)) - half;
        return -(Vector2.Max(q, Vector2.zero).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0) - corner);
    }

    // ... and inside the whole L.
    private static float Inside(float x, float z) => Mathf.Max(InRect(LegA, CornerA, x, z), InRect(LegB, CornerB, x, z));

    // The shore wanders in and out a little (not by the gate or the far shore, where the first and last jumps are).
    private static float Shore(float x, float z)
    {
        float ends = Mathf.Clamp01((Mathf.Min(x - LegA.xMin, LegB.yMax - z) - 3f) / 3f);
        return Inside(x, z) - Mathf.PerlinNoise(x * .16f + 3f, z * .16f + 9f) * .8f * ends;
    }

    // How far down the bed is sunk (0..1), and how much of the raised lip there is (0..1).
    private static float Sink(float x, float z) => Mathf.SmoothStep(0, 1, Shore(x, z) / Falloff);
    private static float LipAt(float x, float z)
    {
        float out_ = -Shore(x, z);
        return out_ <= Lip ? 1 : 1 - Mathf.SmoothStep(0, 1, (out_ - Lip) / LipFade);
    }

    private static bool NearLake(float x0, float x1, float z0, float z1)
    {
        const float M = Lip + LipFade + .5f;
        // (not west of the gate: Needlewood's floor stays as it is)
        bool a = x1 > LegA.xMin - .6f && x0 < LegA.xMax + M && z1 > LegA.yMin - M && z0 < LegA.yMax + M;
        bool b = x1 > LegB.xMin - M && x0 < LegB.xMax + M && z1 > LegB.yMin - M && z0 < LegB.yMax + M;
        return a || b;
    }

    // Swaps a ground mesh's triangles round the lake for a finer copy of them: sunk into the lake bed inside, raised
    // into a lip just outside wherever the ground is lower than the shore should be, and left exactly where they were
    // further out, so the join can't be seen.
    private void Carve(GameObject ground, MeshCollider collider, string name)
    {
        var filter = ground.GetComponent<MeshFilter>();
        var src = filter != null ? filter.sharedMesh : null;
        if (src == null || !src.isReadable) return;
        var world = ground.transform.localToWorldMatrix;
        var verts = src.vertices;
        var normals = src.normals;
        var uvs = src.uv;
        bool hasNormals = normals != null && normals.Length == verts.Length, hasUv = uvs != null && uvs.Length == verts.Length;
        float bottom = waterY - Deep, lipY = waterY + .3f;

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
                bool over = NearLake(Mathf.Min(a.x, b.x, c.x), Mathf.Max(a.x, b.x, c.x), Mathf.Min(a.z, b.z, c.z), Mathf.Max(a.z, b.z, c.z));
                var into = over ? taken[s] : keep[s];
                into.Add(tris[k]); into.Add(tris[k + 1]); into.Add(tris[k + 2]);
                if (over) count++;
            }
        }
        if (count == 0) return;
        var cut = Instantiate(src);
        cut.name = src.name.Split(new[] { " (" }, System.StringSplitOptions.None)[0] + " (cut for Shatterwater)";
        for (int s = 0; s < keep.Length; s++) cut.SetTriangles(keep[s], s);
        filter.sharedMesh = cut;
        if (collider != null)
        {
            collider.sharedMesh = null;
            collider.sharedMesh = cut;
        }

        // each taken triangle split into N x N, welded where they meet (within a submesh)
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
        var basin = new Mesh { name = name };
        basin.indexFormat = bv.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        basin.SetVertices(bv);
        basin.SetUVs(0, bu);
        basin.subMeshCount = src.subMeshCount;
        for (int s = 0; s < bt.Length; s++) basin.SetTriangles(bt[s], s);
        basin.RecalculateNormals();
        // the ground's own normals where it's untouched, so the shading carries on over the join
        var made = basin.normals;
        for (int i = 0; i < made.Length; i++) made[i] = Vector3.Slerp(bn[i], made[i], moved[i]);
        basin.normals = made;
        basin.RecalculateBounds();
        var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(transform, false);
        go.GetComponent<MeshFilter>().sharedMesh = basin;
        go.GetComponent<MeshRenderer>().sharedMaterials = ground.GetComponent<MeshRenderer>().sharedMaterials;
        var col = go.AddComponent<MeshCollider>();
        col.sharedMesh = basin;
        grounds.Add(col);
    }

    private Material Paint(string name, Color c, float spec, float outline)
    {
        var m = new Material(SnowBanks.Snow()) { name = name };
        m.SetColor("_BaseColor", c);
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", Texture2D.whiteTexture);
        if (m.HasProperty("_Spec")) m.SetFloat("_Spec", spec);
        if (m.HasProperty("_OutlineWidth")) m.SetFloat("_OutlineWidth", outline);
        return m;
    }

    // The water: a 1 m grid over the L, a little past its edge (where the raised shore is above it).
    private void BuildWater()
    {
        float x0 = LegA.xMin - 3f, z0 = LegA.yMin - 3f;
        int nx = Mathf.CeilToInt(LegB.xMax + 3f - x0), nz = Mathf.CeilToInt(LegB.yMax + 3f - z0);
        var v = new List<Vector3>();
        var t = new List<int>();
        var index = new Dictionary<int, int>();
        int Corner(int i, int j)
        {
            int key = i * 10000 + j;
            if (index.TryGetValue(key, out int at)) return at;
            v.Add(new Vector3(x0 + i, waterY, z0 + j));
            index[key] = v.Count - 1;
            return v.Count - 1;
        }
        for (int i = 0; i < nx; i++)
        for (int j = 0; j < nz; j++)
        {
            float best = Mathf.Max(Mathf.Max(Inside(x0 + i, z0 + j), Inside(x0 + i + 1, z0 + j)), Mathf.Max(Inside(x0 + i, z0 + j + 1), Inside(x0 + i + 1, z0 + j + 1)));
            if (best < -1.2f) continue;
            int a = Corner(i, j), b = Corner(i, j + 1), c = Corner(i + 1, j + 1), d = Corner(i + 1, j);
            t.Add(a); t.Add(b); t.Add(c);
            t.Add(a); t.Add(c); t.Add(d);
        }
        var mesh = new Mesh { name = "Shatterwater water" };
        mesh.SetVertices(v);
        mesh.SetTriangles(t, 0);
        mesh.RecalculateNormals();
        if (mesh.normals.Length > 0 && mesh.normals[0].y < 0)
        {
            for (int k = 0; k < t.Count; k += 3) (t[k + 1], t[k + 2]) = (t[k + 2], t[k + 1]);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals();
        }
        mesh.RecalculateBounds();
        var go = new GameObject("Shatterwater | Water", typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(transform, false);
        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = Paint("Shatterwater water", new Color(.1f, .29f, .4f), .55f, 0);
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    // Invisible fences just past the waterline all round (but for the gate and the far shore), and round the far
    // shore's clearing, so a wild leap from a floe can only end in the water. The floes never come near them.
    private void BuildFences()
    {
        var fences = new GameObject("Shatterwater fences").transform;
        fences.SetParent(transform, false);
        void Wall(Vector2 a, Vector2 b)
        {
            var box = new GameObject("Shatterwater fence").AddComponent<BoxCollider>();
            box.transform.SetParent(fences, false);
            var mid = (a + b) / 2;
            box.transform.SetPositionAndRotation(new Vector3(mid.x, waterY + 6f, mid.y), Quaternion.LookRotation(new Vector3(b.x - a.x, 0, b.y - a.y)));
            box.size = new Vector3(.4f, 16f, (b - a).magnitude + .4f);
        }
        const float Out = .6f;
        float w = LegA.xMin, s = LegA.yMin - Out, e = LegB.xMax + Out, nA = LegA.yMax + Out, wB = LegB.xMin - Out;
        Wall(new Vector2(-120.2f, GateZ0 - .1f), new Vector2(w + .7f, GateZ0 - .1f));  // either side of the gate,
        Wall(new Vector2(-120.2f, GateZ1 + .1f), new Vector2(w + .7f, GateZ1 + .1f));  // along the foot of the bank
        Wall(new Vector2(w - 1f, s), new Vector2(e, s));                              // south
        Wall(new Vector2(e, s), new Vector2(e, Clearing.yMax));                       // east
        Wall(new Vector2(-119.8f, nA), new Vector2(wB, nA));                            // north of the first leg
        Wall(new Vector2(wB, nA), new Vector2(wB, Clearing.yMax));                    // west of the long arm
        Wall(new Vector2(wB, Clearing.yMax), new Vector2(e, Clearing.yMax));          // the far side of the clearing
    }

    // ---------- the floes ----------

    private static Vector2[] RoundRim(float r, int seed)
    {
        var rng = new System.Random(seed);
        const int Sides = 9;
        var rim = new Vector2[Sides];
        for (int i = 0; i < Sides; i++)
        {
            float a = (i + (float)rng.NextDouble() * .35f) / Sides * Mathf.PI * 2;
            float k = .95f + .08f * (float)rng.NextDouble();
            rim[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r * k;
        }
        return rim;
    }

    // A slab of ice: a top with a bevelled rim, ice sides tapering away under the water. The rim goes round
    // anticlockwise (seen from above) and the whole outline must be visible from the hub.
    private static Mesh FloeMesh(Vector2[] rim, Vector2 hub)
    {
        int sides = rim.Length;
        Vector3 At(Vector2 p, float k, float y) { var q = hub + (p - hub) * k; return new Vector3(q.x, y, q.y); }
        var v = new List<Vector3>();
        var top = new List<int>();
        var flanks = new List<int>();
        // top: a fan at FloeTop, out to 90% of the rim
        v.Add(new Vector3(hub.x, FloeTop, hub.y));
        for (int i = 0; i < sides; i++) v.Add(At(rim[i], .9f, FloeTop));
        for (int i = 0; i < sides; i++) { top.Add(0); top.Add(1 + (i + 1) % sides); top.Add(1 + i); }
        void Quad(List<int> into, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int n = v.Count;
            v.Add(a); v.Add(b); v.Add(c); v.Add(d);
            into.Add(n); into.Add(n + 1); into.Add(n + 2);
            into.Add(n); into.Add(n + 2); into.Add(n + 3);
        }
        for (int i = 0; i < sides; i++)
        {
            Vector2 a = rim[i], b = rim[(i + 1) % sides];
            // the bevel (top material), then the side (ice) down under the water
            Quad(top, At(a, .9f, FloeTop), At(b, .9f, FloeTop), At(b, 1, FloeTop - .09f), At(a, 1, FloeTop - .09f));
            Quad(flanks, At(a, 1, FloeTop - .09f), At(b, 1, FloeTop - .09f), At(b, .82f, -.55f), At(a, .82f, -.55f));
        }
        var mesh = new Mesh { name = "Ice floe", subMeshCount = 2 };
        mesh.SetVertices(v);
        mesh.SetTriangles(top, 0);
        mesh.SetTriangles(flanks, 1);
        mesh.RecalculateNormals();
        // the top should face up; flip everything if it doesn't
        if (mesh.normals[0].y < 0)
        {
            for (int s = 0; s < 2; s++)
            {
                var t = mesh.GetTriangles(s);
                for (int i = 0; i < t.Length; i += 3) (t[i + 1], t[i + 2]) = (t[i + 2], t[i + 1]);
                mesh.SetTriangles(t, s);
            }
            mesh.RecalculateNormals();
        }
        mesh.RecalculateBounds();
        return mesh;
    }

    // A ring of foam on the water round a floe's outline.
    private static Mesh FoamMesh(Vector2[] rim, Vector2 hub)
    {
        int steps = rim.Length;
        var v = new List<Vector3>();
        var t = new List<int>();
        for (int i = 0; i < steps; i++)
        {
            var d = rim[i] - hub;
            float wob = 1 + .07f * Mathf.Sin(i * 2.3f + 1);
            var p0 = hub + d * .88f;
            var p1 = hub + d * 1.04f + d.normalized * (.22f * wob);
            v.Add(new Vector3(p0.x, 0, p0.y));
            v.Add(new Vector3(p1.x, 0, p1.y));
        }
        for (int i = 0; i < steps; i++)
        {
            int a = i * 2, b = (i + 1) % steps * 2;
            t.Add(a); t.Add(b); t.Add(a + 1);
            t.Add(b); t.Add(b + 1); t.Add(a + 1);
        }
        var mesh = new Mesh { name = "Floe foam" };
        mesh.SetVertices(v);
        mesh.SetTriangles(t, 0);
        mesh.RecalculateNormals();
        if (mesh.normals[0].y < 0)
        {
            for (int i = 0; i < t.Count; i += 3) (t[i + 1], t[i + 2]) = (t[i + 2], t[i + 1]);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals();
        }
        return mesh;
    }

    // The arrow's head, as one convex piece (its shaft is a box).
    private static Mesh ArrowHeadMesh()
    {
        var mesh = new Mesh { name = "Arrow floe head" };
        mesh.SetVertices(new[]
        {
            new Vector3(0, -.55f, 2f), new Vector3(1.6f, -.55f, .05f), new Vector3(-1.6f, -.55f, .05f),
            new Vector3(0, FloeTop, 2f), new Vector3(1.6f, FloeTop, .05f), new Vector3(-1.6f, FloeTop, .05f),
        });
        mesh.SetTriangles(new[] { 0, 1, 2, 3, 5, 4, 0, 3, 4, 0, 4, 1, 1, 4, 5, 1, 5, 2, 2, 5, 3, 2, 3, 0 }, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private void BuildFloes(Material ice)
    {
        var snow = SnowBanks.Snow();
        var foamMat = Paint("Floe foam", new Color(.78f, .9f, .95f), 0, 0);
        if (ice == null) ice = Paint("Floe ice", new Color(.62f, .84f, .95f), .5f, 1.2f);
        // the arrow's top is clear blue ice, so it stands out against the snowy floes round it
        var arrowTop = Paint("Arrow floe ice", new Color(.45f, .8f, 1f), .7f, 1.2f);
        void Add(Drift d, int seed, bool decor, bool arrow)
        {
            var go = new GameObject(arrow ? "Shatterwater | Arrow floe" : decor ? "Shatterwater | Ice chunk" : "Shatterwater | Ice floe", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(transform, false);
            var rim = arrow ? ArrowRim : RoundRim(d.r, seed);
            var hub = arrow ? ArrowHub : Vector2.zero;
            var mesh = FloeMesh(rim, hub);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            go.GetComponent<MeshRenderer>().sharedMaterials = new[] { arrow ? arrowTop : snow, ice };
            var foam = new GameObject("Foam", typeof(MeshFilter), typeof(MeshRenderer));
            foam.transform.SetParent(transform, false);
            foam.GetComponent<MeshFilter>().sharedMesh = FoamMesh(rim, hub);
            var fr = foam.GetComponent<MeshRenderer>();
            fr.sharedMaterial = foamMat;
            fr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var floe = new Floe { drift = d, t = go.transform, foam = foam.transform, yaw0 = arrow ? 0 : seed * 37f % 360f, bobPhase = seed * 1.7f, decor = decor };
            if (arrow)
            {
                var head = go.AddComponent<MeshCollider>();
                head.sharedMesh = ArrowHeadMesh();
                head.convex = true;
                var shaft = go.AddComponent<BoxCollider>();
                shaft.center = new Vector3(0, (FloeTop - .55f) / 2, -.9f);
                shaft.size = new Vector3(1.3f, FloeTop + .55f, 2.3f);
                floeOf[head] = floe;
                floeOf[shaft] = floe;
            }
            else if (!decor)
            {
                var col = go.AddComponent<MeshCollider>();
                col.sharedMesh = mesh;
                col.convex = true;
                floeOf[col] = floe;
            }
            floes.Add(floe);
        }
        for (int i = 0; i < Course.Length; i++) Add(Course[i], 100 + i, false, i == ArrowIndex);
        // little chunks bobbing about, just for show (too small to stand on, nowhere near the course or the shore)
        var rng = new System.Random(77);
        float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        int placed = 0;
        for (int tries = 0; tries < 900 && placed < 22; tries++)
        {
            var c = new Vector2(R(LegA.xMin, LegB.xMax), R(LegA.yMin, LegB.yMax));
            float r = R(.3f, .6f), swing = R(.2f, .6f);
            if (Shore(c.x, c.y) < Falloff + 2f + r + swing) continue;
            bool clear = true;
            foreach (var f in floes)
            {
                float reach = f.drift.r + Mathf.Max(f.drift.ax, f.drift.az) + r + swing + .8f;
                if ((f.drift.centre - c).magnitude < reach) { clear = false; break; }
            }
            if (!clear) continue;
            Add(new Drift(c.x, c.y, r, swing, swing, R(6f, 12f), px: R(0, 6f), pz: R(0, 6f)), 300 + placed, true, false);
            placed++;
        }
        PlaceFloes(0);
    }

    private void PlaceFloes(float dt)
    {
        foreach (var f in floes)
        {
            var xz = f.drift.At(clock);
            // a little spring: they dip when landed on, and sit lower while carrying you
            float load = f == underfoot ? .05f : 0;
            f.dipVel += (-(f.dip - load) * 60f - f.dipVel * 9f) * dt;
            f.dip += f.dipVel * dt;
            float y = waterY + Mathf.Sin(clock * 1.4f + f.bobPhase) * (f.decor ? .05f : .03f) - f.dip;
            var turn = Quaternion.Euler(0, f.yaw0 + f.drift.spin * clock, 0);
            f.t.SetPositionAndRotation(new Vector3(xz.x, y, xz.y), turn);
            f.foam.SetPositionAndRotation(new Vector3(xz.x, waterY + .012f, xz.y), turn);
        }
    }

    // ---------- G.'s footprints on the far shore ----------

    // Long, clawed and blackened, like the ones the elves found outside the workshop, heading off into the trees.
    private void BuildFootprints()
    {
        var mesh = new Mesh { name = "G. footprint" };
        var v = new List<Vector3> { Vector3.zero };
        var t = new List<int>();
        const int Steps = 12;
        for (int i = 0; i < Steps; i++)
        {
            float a = i / (float)Steps * Mathf.PI * 2;
            float wide = Mathf.Sin(a) > 0 ? .13f : .1f; // broader at the toes
            v.Add(new Vector3(Mathf.Cos(a) * wide, 0, Mathf.Sin(a) * .26f));
        }
        for (int i = 0; i < Steps; i++) { t.Add(0); t.Add(1 + (i + 1) % Steps); t.Add(1 + i); }
        // three claws out past the toes
        for (int c = -1; c <= 1; c++)
        {
            int n = v.Count;
            v.Add(new Vector3(c * .07f - .03f, 0, .2f));
            v.Add(new Vector3(c * .07f + .03f, 0, .2f));
            v.Add(new Vector3(c * .1f, 0, .42f));
            t.Add(n); t.Add(n + 2); t.Add(n + 1);
        }
        mesh.SetVertices(v);
        mesh.SetTriangles(t, 0);
        mesh.RecalculateNormals();
        if (mesh.normals[0].y < 0)
        {
            for (int i = 0; i < t.Count; i += 3) (t[i + 1], t[i + 2]) = (t[i + 2], t[i + 1]);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals();
        }
        mesh.RecalculateBounds();
        var mat = Paint("G. footprint", new Color(.07f, .12f, .06f), 0, 0);
        var trail = new GameObject("G. footprints").transform;
        trail.SetParent(transform, false);
        var from = new Vector2(-98.6f, 78.4f);
        var to = new Vector2(-101.5f, 89.4f);
        var heading = (to - from).normalized;
        var side = new Vector2(heading.y, -heading.x);
        float yaw = Mathf.Atan2(heading.x, heading.y) * Mathf.Rad2Deg;
        int count = Mathf.FloorToInt((to - from).magnitude / .75f);
        for (int i = 0; i <= count; i++)
        {
            var at = from + heading * (i * .75f) + side * (i % 2 == 0 ? .17f : -.17f);
            var go = new GameObject("Footprint", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(trail, false);
            go.transform.SetPositionAndRotation(new Vector3(at.x, Ground(at.x, at.y) + .025f, at.y), Quaternion.Euler(0, yaw + (i % 2 == 0 ? 6f : -6f), 0));
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }

    // ---------- splashes and captions ----------

    private ParticleSystem Spray()
    {
        var ps = new GameObject("Splash spray").AddComponent<ParticleSystem>();
        ps.transform.SetParent(transform, false);
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startSpeed = 0;
        main.maxParticles = 400;
        main.gravityModifier = 1.2f;
        var emission = ps.emission;
        emission.rateOverTime = 0;
        var shape = ps.shape;
        shape.enabled = false;
        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
            new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(.8f, .6f), new GradientAlphaKey(0, 1) });
        fade.color = g;
        var pr = ps.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = puff;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ps.Play();
        return ps;
    }

    private void Splash(Vector3 at)
    {
        for (int i = 0; i < 70; i++)
        {
            var d = Random.insideUnitCircle;
            spray.Emit(new ParticleSystem.EmitParams
            {
                position = new Vector3(at.x + d.x * .4f, waterY + .05f, at.z + d.y * .4f),
                velocity = new Vector3(d.x * 2.2f, Random.Range(2.5f, 6f), d.y * 2.2f),
                startSize = Random.Range(.08f, .25f), startLifetime = Random.Range(.6f, 1.2f),
                startColor = Color.Lerp(new Color(.7f, .88f, 1f), Color.white, Random.value), applyShapeToPosition = false,
            }, 1);
        }
    }

    private void BuildOverlay()
    {
        var go = new GameObject("Shatterwater overlay", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        go.transform.SetParent(transform, false);
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 30;
        var scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = .5f;

        chill = new GameObject("Chill", typeof(RectTransform)).AddComponent<Image>();
        chill.rectTransform.SetParent(go.transform, false);
        chill.rectTransform.anchorMin = Vector2.zero;
        chill.rectTransform.anchorMax = Vector2.one;
        chill.rectTransform.offsetMin = chill.rectTransform.offsetMax = Vector2.zero;
        chill.color = Color.clear;
        chill.raycastTarget = false;

        var cap = new GameObject("Caption", typeof(RectTransform), typeof(CanvasGroup));
        var rt = (RectTransform)cap.transform;
        rt.SetParent(go.transform, false);
        rt.anchorMin = rt.anchorMax = new Vector2(.5f, .5f);
        rt.anchoredPosition = new Vector2(0, 170);
        rt.sizeDelta = new Vector2(1500, 160);
        caption = cap.GetComponent<CanvasGroup>();
        caption.alpha = 0;
        var band = new GameObject("Band", typeof(RectTransform)).AddComponent<Image>();
        band.rectTransform.SetParent(rt, false);
        band.rectTransform.sizeDelta = new Vector2(1480, 170);
        band.sprite = HudSprites.Rounded();
        band.type = Image.Type.Sliced;
        band.color = new Color(.03f, .07f, .1f, .74f);
        band.raycastTarget = false;
        captionTitle = Label(rt, "Title", 64, new Vector2(0, 30), new Color(.9f, .97f, 1f));
        captionDetail = Label(rt, "Detail", 28, new Vector2(0, -36), new Color(.8f, .9f, .97f));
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
        o.effectColor = new Color(.02f, .05f, .08f, .85f);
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

    // ---------- falling in, and coming ashore ----------

    private IEnumerator FallIn()
    {
        Busy = true;
        walker.enabled = false;
        walker.SpeedMultiplier = 1;
        underfoot = null;
        Vector3 p = walker.transform.position;
        var facing = walker.transform.rotation;
        float pitch = walker.Pitch;
        Play(splashClip, 1f, Random.Range(.95f, 1.05f));
        Splash(p);
        // under you go
        for (float t = 0; t < 1; t += Time.deltaTime / .35f)
        {
            walker.Place(new Vector3(p.x, Mathf.Lerp(p.y, waterY - 1f, t * t), p.z), facing, Mathf.Lerp(pitch, -25f, t));
            chill.color = new Color(.12f, .35f, .5f, .7f * t);
            yield return null;
        }
        yield return wipe.Run("SPLASH!", "That water is freezing! Back to the gate", new Color(.08f, .27f, .4f, 1f),
            t => chill.color = new Color(.12f, .35f, .5f, .7f + .3f * t),
            () =>
            {
                chill.color = Color.clear;
                walker.Place(StartSpot, Quaternion.Euler(0, Yaw, 0), 6f);
            },
            coverTime: .2f, hold: .35f, revealTime: .25f);
        walker.enabled = true;
        Busy = false;
    }

    private void ComeAshore(Vector3 p)
    {
        Play(ashoreClip, .6f, .85f);
        GameProgress.Reach(Milestone.FloesCrossed, p, walker.transform.eulerAngles.y);
        Caption("ACROSS SHATTERWATER!", "No shard on this shore... only long green footprints, clawed and blackened, heading into the trees.", 4.6f);
    }

    // ---------- state ----------

    public void Restore()
    {
        StopAllCoroutines();
        captionRun = null;
        Busy = false;
        caption.alpha = 0;
        chill.color = Color.clear;
        underfoot = null;
        welcomed = GameProgress.Has(Milestone.FloesCrossed);
    }

    private void Update()
    {
        if (walker == null || Time.timeScale == 0) return;
        Vector3 p = walker.transform.position;
        bool near = Inside(p.x, p.z) > -10f;
        if (lapping.clip != null)
        {
            float want = near && !GameProgress.Restoring ? .45f * WorkshopTitleMenu.SfxVolume : 0;
            lapping.volume = Mathf.MoveTowards(lapping.volume, want, Time.deltaTime * .5f);
            if (lapping.volume > 0 && !lapping.isPlaying) lapping.Play();
            else if (lapping.volume <= 0 && lapping.isPlaying) lapping.Stop();
        }
        if (Busy || !walker.enabled || NeedlewoodStage.Busy || !GameProgress.Has(Milestone.FourthShard) || !InStage(p)) return;

        if (!welcomed && p.x > EnterX)
        {
            welcomed = true;
            Caption("SHATTERWATER", "G. smashed the lake's ice to pieces. Hop the drifting floes and time your jumps: the water is freezing!", 4.5f);
        }
        if (OverLake(p) && underfoot == null && p.y < waterY - .05f)
        {
            StartCoroutine(FallIn());
            return;
        }
        // ashore: standing on the far shore's dry ground (not just flying over it)
        if (!GameProgress.Has(Milestone.FloesCrossed) && underfoot == null && p.z > ShoreZ)
        {
            float ground = Ground(p.x, p.z);
            if (ground > waterY + .2f && p.y < ground + .2f) ComeAshore(p);
        }
    }

    // The floes drift after everyone has moved, and carry along whoever is standing on one.
    private void LateUpdate()
    {
        if (walker == null || Time.timeScale == 0) return;
        float dt = Time.deltaTime;
        Vector3 p = walker.transform.position;
        Floe on = null;
        if (walker.enabled && !Busy && OverLake(p)
            && Physics.SphereCast(p + Vector3.up * .35f, .22f, Vector3.down, out var hit, .3f, ~0, QueryTriggerInteraction.Ignore))
            floeOf.TryGetValue(hit.collider, out on);
        if (on != null && on != underfoot)
        {
            on.dipVel -= .6f; // it gives under you
            Play(landClip, .75f, Random.Range(.92f, 1.08f));
        }
        underfoot = on;

        Vector3 local = default;
        if (on != null) local = Quaternion.Inverse(on.t.rotation) * (p - on.t.position);
        clock += dt;
        PlaceFloes(dt);
        Physics.SyncTransforms();
        if (on != null) walker.Carry(on.t.position + on.t.rotation * local - p);
    }

    private void OnDestroy() => Busy = false;
}
