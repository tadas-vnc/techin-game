using System.Collections.Generic;
using UnityEngine;

// Icy Mountain, where G. lives: a broad mountain south of his lift yard. It takes the place of the steep one that came
// with the scene. A wide run of snow climbs straight up its north side from the yard to a ledge with G.'s cave in the
// rock behind it, gently enough to walk all the way (see BaubleSlope.cs for what comes down it).
internal static class IcyMountain
{
    public const float X = 14f;                                  // the run goes straight up along this line
    public const float FootZ = -106f, LedgeZ = -279f, CaveZ = -292f;
    private const float FootY = .35f, Climb = 60f;
    private const float EndZ = -304f;
    private const string Name = "Icy Mountain (climbable)";

    public static Vector3 Cave => new(X, Height(CaveZ), CaveZ);
    public static MeshCollider Run { get; private set; }

    // Half the width of the run between its banks.
    public static float Half(float z) => Mathf.Lerp(7.6f, 11.5f, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-262f, -279f, z)));

    // The height of the run along its middle: slightly steeper pitches and gentler ones, four times over, and then the
    // ledge, which still rises a little so the cave can be seen from the foot.
    public static float Height(float z)
    {
        float p = Mathf.InverseLerp(FootZ, LedgeZ, z);
        return FootY + Climb * (p - .006f * Mathf.Sin(8 * Mathf.PI * p)) + 3f * Mathf.InverseLerp(LedgeZ, CaveZ, z);
    }

    // Swaps the scene's mountain for this one (once per scene).
    public static void Build()
    {
        if (GameObject.Find(Name) != null) return;
        var old = GameObject.Find("Surroundings | Icy Mountain - Grinch lair");
        if (old == null) return;
        var mats = old.GetComponent<Renderer>().sharedMaterials;
        old.SetActive(false);
        var oldCave = GameObject.Find("Surroundings | Grinch cave");
        if (oldCave != null) oldCave.SetActive(false);
        var root = new GameObject(Name).transform;
        BuildBulk(root, mats[0], mats[mats.Length - 1]);
        BuildRun(root, mats[mats.Length - 1]);
        StageKit.MoreGround.Add(LedgePath.BuildPath(root, mats[0], mats[mats.Length - 1]));
    }

    private static float Noise(float x, float z, float scale, float seed) => Mathf.PerlinNoise(x / scale + seed, z / scale + seed * 1.7f) - .5f;

    // The mountain at large: a tall cone with its sides drawn in, broken up by ridges, tucked under the run.
    private static float Bulk(float x, float z)
    {
        const float PeakX = 26f, PeakZ = -405f;
        float dx = x - PeakX, dz = z - PeakZ;
        float turn = Mathf.Atan2(dx, dz);
        float q = new Vector2(dx / 300f, dz / (dz > 0 ? 305f : 200f)).magnitude * (1 + .07f * Mathf.Sin(turn * 5f + .6f) + .04f * Mathf.Sin(turn * 11f));
        float y = 172f * Mathf.Pow(Mathf.Max(0, 1 - q), 1.6f) - 5f;
        float rough = Mathf.Clamp01((1 - q) * 3f);
        y += rough * (Noise(x, z, 46f, 13.1f) * 26f + Noise(x, z, 19f, 41.7f) * 11f);
        float u = Mathf.Abs(x - X);
        if (z > EndZ - 13f && z < FootZ + 14f)
            y = Mathf.Lerp(Height(z) - 5f, y, Mathf.SmoothStep(0, 1, (u - 24f) / 38f));
        return LedgePath.Carve(x, z, y);
    }

    private static void BuildBulk(Transform root, Material rock, Material snow)
    {
        const float Cell = 11f, X0 = -305f, Z0 = -620f;
        const int W = 60, D = 49;
        var grid = new Vector3[W + 1, D + 1];
        var state = Random.state;
        Random.InitState(1224);
        for (int i = 0; i <= W; i++)
        for (int k = 0; k <= D; k++)
        {
            float x = X0 + i * Cell + Random.Range(-3.2f, 3.2f), z = Z0 + k * Cell + Random.Range(-3.2f, 3.2f);
            if (z > FootZ - 1 && Mathf.Abs(x - X) < 26f) z = FootZ - 1; // (keeps clear of the yard)
            grid[i, k] = new Vector3(x, Bulk(x, z), z);
        }
        Random.state = state;
        // every face its own corners, for flat facets like the rest of the scenery's mountains
        var verts = new List<Vector3>();
        var tris = new[] { new List<int>(), new List<int>() };
        void Face(Vector3 a, Vector3 b, Vector3 c)
        {
            if (Mathf.Max(a.y, b.y, c.y) < -2f) return;
            var n = Vector3.Cross(b - a, c - a).normalized;
            int first = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c);
            var t = tris[n.y < .76f ? 0 : 1];
            t.Add(first); t.Add(first + 1); t.Add(first + 2);
        }
        for (int i = 0; i < W; i++)
        for (int k = 0; k < D; k++)
        {
            Vector3 a = grid[i, k], b = grid[i, k + 1], c = grid[i + 1, k], d = grid[i + 1, k + 1];
            if ((i + k) % 2 == 0) { Face(a, b, c); Face(c, b, d); }
            else { Face(a, b, d); Face(a, d, c); }
        }
        Make(root, "Mountain", verts, tris, new[] { rock, snow });
    }

    // The run: snow between two banks whose far sides dive under the rest of the mountain.
    private static void BuildRun(Transform root, Material snow)
    {
        var across = new List<(float edge, float out_)>(); // (share of the half width, metres beyond it)
        for (int i = -7; i <= 7; i++) across.Add((i / 7f, 0));
        float[] beyond = { .9f, 1.9f, 3f, 4.4f, 6.5f, 9.5f, 14f };
        foreach (float o in beyond) { across.Insert(0, (-1, -o)); across.Add((1, o)); }
        int row = across.Count, n = Mathf.RoundToInt((FootZ + .4f - EndZ) / 1.5f);
        var verts = new List<Vector3>();
        var tris = new List<int>();
        for (int i = 0; i <= n; i++)
        {
            float z = Mathf.Lerp(FootZ + .4f, EndZ, i / (float)n), h = Height(z);
            float grown = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(FootZ, FootZ - 9f, z));
            foreach (var (edge, o) in across)
            {
                float x = X + edge * Half(z) + o, b = Mathf.Abs(o), y = h;
                if (b <= 0) y += Noise(x, z, 5f, 3.3f) * .3f * grown;
                else
                {
                    float bank = b < 3.7f ? Mathf.Sin(b / 3.7f * Mathf.PI * .5f) * 3.1f : 3.1f - (b - 3.7f) * 1.15f;
                    // (by the start of the ledge it stays high until the ledge's own rock has taken over)
                    if (o > 0 && z < -288.4f && b > 3.7f) bank = b < 6.6f ? 3.4f : 3.4f - (b - 6.5f) * .95f;
                    bank += Noise(x, z, 6f, 9.1f) * 1.5f * Mathf.Min(1, b / 2f);
                    // (on the left of G.'s door the bank's open, for the way out onto the ledge: LedgePath.cs)
                    if (o > 0 && z > -288.4f && z < -281.7f) bank = b < 2f ? 0 : -Mathf.Min(b - 1.6f, 1.2f);
                    y += b < 5.5f ? bank * grown : bank;
                }
                verts.Add(new Vector3(x, y, z));
            }
        }
        for (int i = 0; i < n; i++)
        for (int k = 0; k < row - 1; k++)
        {
            int a = i * row + k, b = a + 1, c = a + row, d = c + 1;
            tris.Add(a); tris.Add(b); tris.Add(c);
            tris.Add(b); tris.Add(d); tris.Add(c);
        }
        var run = Make(root, "Snow run", verts, new[] { tris }, new[] { snow });
        Run = run.gameObject.AddComponent<MeshCollider>();
        Run.sharedMesh = run.GetComponent<MeshFilter>().sharedMesh;
        StageKit.MoreGround.RemoveAll(c => c == null);
        StageKit.MoreGround.Add(Run);
    }

    internal static Transform Make(Transform root, string name, List<Vector3> verts, List<int>[] tris, Material[] mats)
    {
        var mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32, subMeshCount = tris.Length };
        mesh.SetVertices(verts);
        for (int i = 0; i < tris.Length; i++) mesh.SetTriangles(tris[i], i);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        var go = new GameObject(name);
        go.transform.SetParent(root, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterials = mats;
        return go.transform;
    }
}
