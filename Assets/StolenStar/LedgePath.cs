using System.Collections.Generic;
using UnityEngine;

// The Howling Ledge's path: from G.'s doorstep it goes left, round the side of Icy Mountain, with rock on one hand and a
// long drop on the other. Places on it are (s, u): s metres along from the doorstep's edge (below 0 is the doorstep
// itself, back towards the cave), u metres in towards the mountain from the middle of the path (below 0: towards the drop).
internal static class LedgePath
{
    public const float Length = 152f;
    public const float MidS = 75f;                       // the wide spot half way
    public const float CampS = 142f;                     // from here on it's the sheltered camp at the end
    private const float R = 120f, PeakX = 26f, PeakZ = -405f; // it circles the peak

    // Gaps with a plank bridge over them (from, to).
    public static readonly Vector2[] Bridges = { new(38f, 46f), new(104f, 112f) };
    public const float BridgeHalf = .95f;

    private static float Smooth(float a, float b, float v) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, v));

    // The path weaves in and out a little.
    private static float Weave(float s) => 3.6f * Mathf.Sin((s - 16f) * .075f) * Smooth(16f, 34f, s) * (1 - Smooth(Length - 24f, Length - 8f, s));

    public static float Y(float s)
    {
        float level = 61.8f + 1.5f * Mathf.Sin(.06f * (s - 16f)) + .03f * (s - 16f);
        return level;
    }

    public static float Half(float s)
    {
        float h = 2.9f;
        h = Mathf.Lerp(h, 1.55f, Smooth(85f, 88f, s) * (1 - Smooth(95f, 98f, s)));
        h = Mathf.Lerp(h, 1.5f, Smooth(125f, 128f, s) * (1 - Smooth(132f, 135f, s)));
        h = Mathf.Lerp(h, 4.2f, Smooth(66f, 71f, s) * (1 - Smooth(79f, 84f, s)));
        return Mathf.Lerp(h, 4.6f, Smooth(CampS - 3f, CampS + 2f, s));
    }

    public static bool OnBridge(float s, float margin = 0)
    {
        foreach (var b in Bridges) if (s > b.x - margin && s < b.y + margin) return true;
        return false;
    }

    // Straight above/below the place (the height comes from Floor).
    public static Vector3 Flat(float s, float u)
    {
        if (s < 0) return new Vector3(PeakX + s, 0, PeakZ + R - u);
        float a = s / R, r = R + Weave(s) - u;
        return new Vector3(PeakX + r * Mathf.Sin(a), 0, PeakZ + r * Mathf.Cos(a));
    }

    public static float Floor(float s, float u)
    {
        float ledge = IcyMountain.Height(PeakZ + R - u);
        return s <= 3f ? ledge : Mathf.Lerp(ledge, Y(s), Smooth(3f, 16f, s));
    }

    public static Vector3 At(float s, float u, float up = 0)
    {
        var p = Flat(s, u);
        p.y = Floor(s, u) + up;
        return p;
    }

    public static void From(Vector3 p, out float s, out float u)
    {
        if (p.x < PeakX && p.z > PeakZ + R * .5f) { s = p.x - PeakX; u = PeakZ + R - p.z; return; }
        float dx = p.x - PeakX, dz = p.z - PeakZ;
        float a = Mathf.Atan2(dx, dz);
        if (a < -.5f) a += 2 * Mathf.PI;
        s = a * R;
        u = R + Weave(s) - Mathf.Sqrt(dx * dx + dz * dz);
    }

    // The way along the path, away from the doorstep, and the way out over the drop.
    public static Vector3 Along(float s) => (Flat(s + .5f, 0) - Flat(s - .5f, 0)).normalized;
    public static Vector3 Out(float s) => (Flat(s, -1f) - Flat(s, 0)).normalized;
    public static float YawAt(float s) { var d = Along(s); return Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; }

    // ---------- making room for it in the mountain ----------

    // Pushes the mountain down out of the way of the path, and further down on the side of the drop.
    public static float Carve(float x, float z, float y)
    {
        float dx = x - PeakX, dz = z - PeakZ, a = Mathf.Atan2(dx, dz);
        if (a < -.02f || a > (Length + 30f) / R) return y;
        float s = a * R, u = R + Weave(s) - Mathf.Sqrt(dx * dx + dz * dz), at = Floor(Mathf.Min(s, Length), 0);
        float w, to;
        if (u >= 0) { w = 1 - Smooth(14f, 34f, u); to = at - 6f; }
        else { w = (1 - Smooth(26f, 62f, -u)) * Smooth(28f, 44f, x - IcyMountain.X); to = at - 15f; }
        w *= 1 - Smooth(Length + 8f, Length + 28f, s);
        return Mathf.Min(y, Mathf.Lerp(y, to, w));
    }

    // How far the ground drops away under the bridges.
    private static float Gap(float s)
    {
        float g = 0;
        foreach (var b in Bridges) g = Mathf.Max(g, Smooth(b.x, b.x + .9f, s) * (1 - Smooth(b.y - .9f, b.y, s)));
        return g * 10f;
    }

    private static float Noise(float x, float z, float scale, float seed) => Mathf.PerlinNoise(x / scale + seed, z / scale + seed * 1.7f) - .5f;

    public static MeshCollider BuildPath(Transform root, Material rock, Material snow)
    {
        // the path itself: smooth trodden snow
        const float From0 = -1f, Step = .75f;
        const int Across = 10;
        int n = Mathf.CeilToInt((Length + 1f - From0) / Step);
        var verts = new List<Vector3>();
        var tris = new List<int>();
        for (int i = 0; i <= n; i++)
        {
            float s = From0 + i * Step, half = Half(s), g = Gap(s);
            for (int k = 0; k <= Across; k++)
            {
                float u = Mathf.Lerp(-half, half, k / (float)Across);
                var p = At(s, u);
                p.y += Noise(p.x, p.z, 4f, 7.7f) * .22f * Smooth(3f, 8f, s) + Mathf.Lerp(-.25f, .03f, Smooth(-1f, 2f, s)) - g;
                verts.Add(p);
            }
        }
        for (int i = 0; i < n; i++)
        for (int k = 0; k < Across; k++)
        {
            int a = i * (Across + 1) + k, b = a + 1, c = a + Across + 1, d = c + 1;
            tris.Add(a); tris.Add(c); tris.Add(b);
            tris.Add(b); tris.Add(c); tris.Add(d);
        }
        var path = IcyMountain.Make(root, "Ledge path", verts, new[] { tris }, new[] { snow });
        var solid = path.gameObject.AddComponent<MeshCollider>();
        solid.sharedMesh = path.GetComponent<MeshFilter>().sharedMesh;

        // the rock face above it and the cliff below, in flat facets
        // (both start underneath the snow of the path, so no seam opens up between them on the curves)
        float[] inE = { -.5f, .35f, 1f, 2f, 3.6f, 6f, 10f, 16f, 26f }, inH = { -.5f, 1.2f, 3.4f, 6f, 8.6f, 10.2f, 9.6f, 5f, -9f };
        float[] outE = { -.35f, .22f, .6f, 1.4f, 3f, 6f, 11f, 19f }, outH = { -.22f, -.24f, -1.6f, -5f, -10f, -15.5f, -20f, -27f };
        var face = new List<Vector3>();
        var parts = new[] { new List<int>(), new List<int>() };
        void Face(Vector3 a, Vector3 b, Vector3 c)
        {
            var normal = Vector3.Cross(b - a, c - a).normalized;
            int first = face.Count;
            face.Add(a); face.Add(b); face.Add(c);
            var t = parts[normal.y < .7f ? 0 : 1];
            t.Add(first); t.Add(first + 1); t.Add(first + 2);
        }
        const float Big = 2.25f;
        int rows = Mathf.CeilToInt((Length + 26f - From0) / Big);
        var random = new System.Random(77);
        float R1(float a) => ((float)random.NextDouble() * 2 - 1) * a;
        foreach (bool inner in new[] { true, false })
        {
            float[] es = inner ? inE : outE, hs = inner ? inH : outH;
            Vector3[] last = null;
            for (int i = 0; i <= rows; i++)
            {
                float s = From0 + i * Big, sm = Mathf.Min(s, Length + 1f), half = Half(sm), g = Gap(s);
                // (the rock begins buried in the snowbank beside the cave, and only then rises out of it)
                if (inner && s < 3f) { last = null; continue; }
                float rough = inner ? Smooth(4f, 10f, s) : Smooth(6f, 14f, s);
                var row = new Vector3[es.Length];
                for (int k = 0; k < es.Length; k++)
                {
                    float e = es[k], h = hs[k], loose = Mathf.Clamp01(e / 2f);
                    if (inner)
                    {
                        h = h > 0 ? h * Smooth(4f, 16f, s) - 1.2f * (1 - Smooth(4f, 8f, s)) * loose : h;
                        h -= g * (1 - Smooth(0, 3f, e));
                    }
                    else h = Mathf.Min(Mathf.Lerp(Mathf.Max(h, -.35f * Mathf.Max(0, e) - .22f), h, Smooth(9f, 17f, s)) , -g);
                    var p = Flat(s + R1(.7f) * loose, (inner ? 1 : -1) * (half + e + R1(.3f) * loose));
                    p.y = Floor(sm, inner ? half : -half) + h + R1(.9f) * loose * rough + (k == 0 ? .03f + Mathf.Lerp(-.25f, 0, Smooth(-1f, 2f, s)) : 0);
                    row[k] = p;
                }
                if (last != null)
                    for (int k = 0; k < es.Length - 1; k++)
                    {
                        Vector3 a = last[k], b = row[k], c = last[k + 1], d = row[k + 1];
                        if (inner) { Face(a, b, c); Face(c, b, d); }
                        else { Face(a, c, b); Face(c, d, b); }
                    }
                last = row;
            }
        }
        // the end: the rock comes round and closes it off
        Vector3[] before = null;
        for (int k = 0; k <= 8; k++)
        {
            float u = Mathf.Lerp(-Half(Length) - 1.5f, Half(Length) + 2.5f, k / 8f);
            var col = new Vector3[5];
            for (int j = 0; j < 5; j++)
            {
                float e = new[] { -.4f, .4f, 1.5f, 3.4f, 9f }[j], h = new[] { -2.5f, 1.6f, 5f, 8.5f, 11f }[j];
                var p = Flat(Length + e + R1(.35f), u);
                p.y = Y(Length) + h + R1(.7f);
                col[j] = p;
            }
            if (before != null)
                for (int j = 0; j < 4; j++) { Face(before[j], before[j + 1], col[j]); Face(col[j], before[j + 1], col[j + 1]); }
            before = col;
        }
        IcyMountain.Make(root, "Ledge rock", face, parts, new[] { rock, snow });
        return solid;
    }
}
