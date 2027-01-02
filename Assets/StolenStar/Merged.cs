using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// The stages are put together from thousands of little pieces: every board, rail and icicle is a thing of its own, and in
// a browser each one costs the same to ask for, however small. This draws the ones that stand still together, a block of
// the world at a time. The pieces themselves stay, only unseen; as soon as one moves, changes or goes, its block is taken
// apart again that moment, and put back together later without it.
internal sealed class Merged : MonoBehaviour
{
    private const int Largest = 1500, Fewest = 3;       // corners in a piece; pieces in a block
    private const float Still = 3f, Small = .7f;        // seconds without moving before it's believed; metres
    private const int CornersPerFrame = 6000, LooksPerFrame = 400, Turns = 4;
    private const string Look = "Stolen Star/Toon";     // (the one shader that works from where things are in the world)

    public static readonly HashSet<Mesh> Reshaped = new();     // meshes that are changed in place: never to be used here

    private static readonly int FadeEnd = Shader.PropertyToID("_OutlineFadeEnd");

    private sealed class Piece
    {
        public MeshRenderer renderer;
        public Transform at;
        public MeshFilter filter;
        public Mesh mesh;
        public Material[] materials;
    }

    private sealed class Block
    {
        public readonly List<Piece> pieces = new();
        public GameObject made;
        public MeshRenderer renderer;
        public Mesh mesh;
        public Bounds bounds;
        public float largest;       // of its pieces, as FarCull measures them
        public bool hidden, far;
        public float outlined;      // how far off its outlines can still be seen
        public Material[] materials;
    }

    private static readonly HashSet<MeshRenderer> taken = new();
    private readonly HashSet<MeshRenderer> moved = new(), restless = new();
    private readonly List<Block> blocks = new();
    private readonly List<MeshRenderer> waiting = new();
    private readonly Queue<List<Piece>> toBuild = new();
    private readonly List<Material> asked = new();
    private readonly Dictionary<Mesh, (bool fits, int kind)> known = new();
    private readonly Dictionary<Material, Material> plain = new();
    private Camera eyes;
    private Transform home;
    private float wait = 1f, forgive;
    private int step, next;
    private MeshRenderer[] all = { };

    // (also true of the blocks: this sees to hiding those)
    public static bool Has(MeshRenderer r) => taken.Contains(r);

    public static void Begin(Camera eyes)
    {
        taken.Clear();
        var m = eyes.gameObject.AddComponent<Merged>();
        m.eyes = eyes;
        m.home = new GameObject("Merged pieces").transform;
    }

    private void OnDestroy()
    {
        while (blocks.Count > 0) TakeApart(blocks.Count - 1, false);
        taken.Clear();
        foreach (var m in plain.Values) Destroy(m);
    }

    private void LateUpdate()
    {
        var at = eyes.transform.position;
        int turn = Time.frameCount % Turns;
        for (int i = blocks.Count - 1; i >= 0; i--)
        {
            var b = blocks[i];
            bool near = b.bounds.SqrDistance(at) < 144f;
            if ((near || i % Turns == turn) && !AsItWas(b)) { TakeApart(i, true); continue; }
            bool hide = FarCull.Hide(b.bounds, b.largest, at, b.hidden);
            if (hide != b.hidden) b.renderer.forceRenderingOff = b.hidden = hide;
            if (!hide && b.bounds.SqrDistance(at) > b.outlined * b.outlined != b.far) Plain(b, !b.far);
        }
        Gather();
    }

    // Past the distance where the outlines have thinned out to nothing, don't ask for them at all.
    private void Plain(Block b, bool far)
    {
        b.far = far;
        if (!far) { b.renderer.sharedMaterials = b.materials; return; }
        var some = new Material[b.materials.Length];
        for (int i = 0; i < some.Length; i++)
        {
            var m = b.materials[i];
            if (!plain.TryGetValue(m, out some[i])) plain[m] = some[i] = new Material(m);
            else some[i].CopyPropertiesFromMaterial(m);
            some[i].SetShaderPassEnabled("SRPDefaultUnlit", false);
        }
        b.renderer.sharedMaterials = some;
    }

    private static bool AsItWas(Block b)
    {
        foreach (var p in b.pieces) if (!AsItWas(p)) return false;
        return true;
    }

    private static bool AsItWas(Piece p) =>
        p.renderer != null && !p.at.hasChanged && p.renderer.enabled && p.renderer.gameObject.activeInHierarchy
        && p.filter.sharedMesh == p.mesh && p.renderer.sharedMaterial == p.materials[0] && !p.renderer.HasPropertyBlock();

    private void TakeApart(int index, bool judge)
    {
        var b = blocks[index];
        blocks[index] = blocks[^1];
        blocks.RemoveAt(blocks.Count - 1);
        foreach (var p in b.pieces)
        {
            taken.Remove(p.renderer);
            if (p.renderer == null) continue;
            p.renderer.forceRenderingOff = false;
            if (judge && !AsItWas(p)) Moved(p.renderer);
        }
        taken.Remove(b.renderer);
        if (b.made != null) Destroy(b.made);
        Destroy(b.mesh);
    }

    // (put somewhere else once, by a stage starting over, is nothing; but what does it again is left alone for a while)
    private void Moved(MeshRenderer r)
    {
        if (!moved.Add(r)) restless.Add(r);
    }

    // Find the pieces not in a block yet, wait to see which of them stand still, and sort those by where they are.
    private void Gather()
    {
        switch (step)
        {
            case 0:
                if ((wait -= Time.deltaTime) > 0) return;
                all = FindObjectsByType<MeshRenderer>();
                if (Time.time > forgive)
                {
                    moved.Clear();
                    restless.Clear();
                    forgive = Time.time + 90f;
                }
                waiting.Clear();
                next = 0;
                step = 1;
                return;
            case 1:
                for (int n = 0; n < LooksPerFrame && next < all.Length; n++, next++)
                {
                    var r = all[next];
                    if (r == null || taken.Contains(r) || restless.Contains(r) || !Fits(r)) continue;
                    r.transform.hasChanged = false;
                    waiting.Add(r);
                }
                if (next < all.Length) return;
                all = System.Array.Empty<MeshRenderer>();
                wait = Still;
                step = 2;
                return;
            case 2:
                if ((wait -= Time.deltaTime) > 0) return;
                Sort();
                step = 3;
                return;
            default:
                int corners = 0;
                while (toBuild.Count > 0 && corners < CornersPerFrame) corners += Build(toBuild.Dequeue());
                if (toBuild.Count > 0) return;
                wait = Still;
                step = 0;
                return;
        }
    }

    private bool Fits(MeshRenderer r)
    {
        if (!r.enabled || r.shadowCastingMode == ShadowCastingMode.ShadowsOnly || r.HasPropertyBlock()) return false;
        if (!r.TryGetComponent(out MeshFilter f) || f.sharedMesh == null) return false;
        var mesh = f.sharedMesh;
        if (!known.TryGetValue(mesh, out var k))
        {
            k.fits = mesh.isReadable && mesh.vertexCount > 2 && mesh.vertexCount <= Largest && mesh.HasVertexAttribute(VertexAttribute.Normal) && !Reshaped.Contains(mesh);
            for (int i = 0; i < mesh.subMeshCount; i++) k.fits &= mesh.GetTopology(i) == MeshTopology.Triangles;
            k.kind = (mesh.HasVertexAttribute(VertexAttribute.TexCoord0) ? 1 : 0) + (mesh.HasVertexAttribute(VertexAttribute.Color) ? 2 : 0);
            if (mesh.vertexCount > 2) known[mesh] = k;
        }
        if (!k.fits) return false;
        r.GetSharedMaterials(asked);
        if (asked.Count != mesh.subMeshCount) return false;
        foreach (var m in asked) if (m == null || m.shader.name != Look) return false;
        return true;
    }

    private void Sort()
    {
        var groups = new Dictionary<(Vector3Int, int, int, int, uint), List<Piece>>();
        foreach (var r in waiting)
        {
            if (r == null || !r.gameObject.activeInHierarchy || !Fits(r)) continue;
            if (r.transform.hasChanged) continue;
            var b = r.bounds;
            bool small = b.extents.sqrMagnitude < Small * Small;
            var cell = Vector3Int.FloorToInt(b.center / (small ? 12f : 20f));
            var mesh = r.GetComponent<MeshFilter>().sharedMesh;
            var key = (cell, small ? 1 : 0, known[mesh].kind * 64 + r.gameObject.layer, (int)r.shadowCastingMode * 2 + (r.receiveShadows ? 1 : 0), r.renderingLayerMask);
            if (!groups.TryGetValue(key, out var list)) groups[key] = list = new();
            list.Add(new Piece { renderer = r, at = r.transform, filter = r.GetComponent<MeshFilter>(), mesh = mesh, materials = r.sharedMaterials });
        }
        waiting.Clear();
        foreach (var g in groups.Values) if (g.Count >= Fewest) toBuild.Enqueue(g);
    }

    private readonly List<Vector3> v = new(), n = new(), smooth = new(), inV = new(), inN = new(), inSmooth = new();
    private readonly List<Vector2> uv = new(), inUv = new();
    private readonly List<Color> c = new(), inC = new();
    private readonly List<int> inT = new();

    private int Build(List<Piece> pieces)
    {
        pieces.RemoveAll(p => !AsItWas(p) || taken.Contains(p.renderer));
        if (pieces.Count < Fewest) return 0;
        v.Clear(); n.Clear(); smooth.Clear(); uv.Clear(); c.Clear();
        var materials = new List<Material>();
        var tris = new List<List<int>>();
        int kind = known[pieces[0].mesh].kind;
        var block = new Block();
        var middle = pieces[0].renderer.bounds.center; // (kept near its own middle, so that nothing is lost to rounding)
        for (int k = 0; k < pieces.Count; k++)
        {
            var p = pieces[k];
            var bounds = p.renderer.bounds;
            if (k == 0) block.bounds = bounds; else block.bounds.Encapsulate(bounds);
            block.largest = Mathf.Max(block.largest, bounds.extents.sqrMagnitude);
            var to = p.at.localToWorldMatrix;
            var turn = to.inverse.transpose;
            bool mirrored = to.determinant < 0;
            p.mesh.GetVertices(inV);
            p.mesh.GetNormals(inN);
            p.mesh.GetUVs(3, inSmooth);
            if (inSmooth.Count == 0) p.mesh.GetUVs(0, inSmooth); // (what the shader is handed for a mesh without any)
            int first = v.Count;
            foreach (var x in inV) v.Add(to.MultiplyPoint3x4(x) - middle);
            foreach (var x in inN) n.Add(turn.MultiplyVector(x).normalized);
            if (inSmooth.Count == inV.Count) foreach (var x in inSmooth) smooth.Add(x.sqrMagnitude > .01f ? turn.MultiplyVector(x).normalized : Vector3.zero);
            else for (int i = 0; i < inV.Count; i++) smooth.Add(Vector3.zero); // (the shader then goes by the plain one)
            if ((kind & 1) != 0) { p.mesh.GetUVs(0, inUv); uv.AddRange(inUv); }
            if ((kind & 2) != 0) { p.mesh.GetColors(inC); c.AddRange(inC); }
            for (int s = 0; s < p.materials.Length; s++)
            {
                int m = materials.IndexOf(p.materials[s]);
                if (m < 0) { m = materials.Count; materials.Add(p.materials[s]); tris.Add(new List<int>()); }
                p.mesh.GetTriangles(inT, s);
                var into = tris[m];
                for (int i = 0; i + 2 < inT.Count; i += 3)
                {
                    into.Add(first + inT[i]);
                    into.Add(first + inT[mirrored ? i + 2 : i + 1]);
                    into.Add(first + inT[mirrored ? i + 1 : i + 2]);
                }
            }
        }
        var mesh = new Mesh { name = "Merged", indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        mesh.SetVertices(v);
        mesh.SetNormals(n);
        mesh.SetUVs(3, smooth);
        if ((kind & 1) != 0) mesh.SetUVs(0, uv);
        if ((kind & 2) != 0) mesh.SetColors(c);
        mesh.subMeshCount = tris.Count;
        for (int i = 0; i < tris.Count; i++) mesh.SetTriangles(tris[i], i, false);
        mesh.RecalculateBounds();
        int corners = v.Count;
        mesh.UploadMeshData(true);

        var like = pieces[0].renderer;
        block.mesh = mesh;
        block.made = new GameObject("Merged") { layer = like.gameObject.layer };
        block.made.transform.SetParent(home, false);
        block.made.transform.position = middle;
        block.made.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = block.renderer = block.made.AddComponent<MeshRenderer>();
        r.sharedMaterials = block.materials = materials.ToArray();
        foreach (var m in materials) block.outlined = Mathf.Max(block.outlined, m.GetFloat(FadeEnd) + 2f);
        r.shadowCastingMode = like.shadowCastingMode;
        r.receiveShadows = like.receiveShadows;
        r.renderingLayerMask = like.renderingLayerMask;
        taken.Add(r);
        foreach (var p in pieces) { p.renderer.forceRenderingOff = true; taken.Add(p.renderer); }
        block.pieces.AddRange(pieces);
        blocks.Add(block);
        return corners;
    }
}
