using System;
using System.Collections.Generic;
using UnityEngine;

// Rounded banks of snow laid along a line over the snowfield: the walls round Needlewood.
// The bank you see is lumpy, but every lump dents inward; the bank you bump into is smooth and steep from
// the foot up, so there's no ledge anywhere to scramble up on.
internal static class SnowBanks
{
    public sealed class Options
    {
        public float halfWidth = 1.7f, height = 3f;
        public bool taperStart = true, taperEnd = true; // round noses (buried in another bank); else a blunt end
        public Func<Vector2, float> flat;               // 0 = a rounded crest, 1 = broad and flat (G. runs along it)
    }

    // The snow the gully's banks are made of (or the snowfield's own, if the gully isn't there).
    public static Material Snow()
    {
        var gully = GameObject.Find("Smoke | Gully");
        if (gully != null && gully.TryGetComponent<Renderer>(out var gr) && gr.sharedMaterials.Length > 0 && gr.sharedMaterials[0] != null)
            return gr.sharedMaterials[0];
        var field = GameObject.Find("Surroundings | Snowfield");
        return field != null && field.TryGetComponent<Renderer>(out var fr) ? fr.sharedMaterial : null;
    }

    public static MeshCollider Build(Transform parent, string name, Vector2[] corners, float cornerRadius, Func<float, float, float> ground, Options o)
    {
        var line = Fillet(corners, cornerRadius, .5f);
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = BankMesh(line, ground, o, true);
        go.AddComponent<MeshRenderer>().sharedMaterial = Snow();
        var col = go.AddComponent<MeshCollider>();
        col.sharedMesh = BankMesh(line, ground, o, false);
        // A character controller jumping into even a steep slope slides up it, so the banks are fenced off
        // at the foot, where the snow already rises almost straight up: you stop where the bank begins.
        var fence = new GameObject(name + " (fence)");
        fence.transform.SetParent(go.transform, false);
        fence.AddComponent<MeshCollider>().sharedMesh = FenceMesh(line, ground, o);
        return col;
    }

    // Upright ribbons along both feet of the bank (and across any blunt end), from under the ground to well over
    // the crest; double-sided.
    private static Mesh FenceMesh(List<Vector2> line, Func<float, float, float> ground, Options o)
    {
        int n = line.Count;
        var verts = new List<Vector3>();
        var tris = new List<int>();
        var feet = new Vector2[2][];
        float along = 0;
        for (int sideSign = 0; sideSign < 2; sideSign++) feet[sideSign] = new Vector2[n];
        for (int i = 0; i < n; i++)
        {
            if (i > 0) along += (line[i] - line[i - 1]).magnitude;
            Vector2 dir = (line[Mathf.Min(i + 1, n - 1)] - line[Mathf.Max(i - 1, 0)]).normalized;
            Vector2 side = new(-dir.y, dir.x);
            float flat = o.flat != null ? Mathf.Clamp01(o.flat(line[i])) : 0;
            float wander = (Mathf.PerlinNoise(along * .09f, 3.1f) - .5f) * .8f * (1 - flat * .8f);
            feet[0][i] = line[i] + side * (-.96f * o.halfWidth + wander);
            feet[1][i] = line[i] + side * (.96f * o.halfWidth + wander);
        }
        void Ribbon(IList<Vector2> pts)
        {
            int first = verts.Count;
            foreach (var q in pts)
            {
                float g = ground(q.x, q.y);
                verts.Add(new Vector3(q.x, g - 1f, q.y));
                verts.Add(new Vector3(q.x, g + o.height + 5f, q.y));
            }
            for (int i = 0; i < pts.Count - 1; i++)
            {
                int a = first + i * 2, b = a + 1, c = a + 2, d = a + 3;
                tris.Add(a); tris.Add(b); tris.Add(c); tris.Add(b); tris.Add(d); tris.Add(c);
                tris.Add(a); tris.Add(c); tris.Add(b); tris.Add(b); tris.Add(c); tris.Add(d);
            }
        }
        Ribbon(feet[0]);
        Ribbon(feet[1]);
        if (!o.taperStart) Ribbon(new[] { feet[0][0], feet[1][0] });
        if (!o.taperEnd) Ribbon(new[] { feet[0][n - 1], feet[1][n - 1] });
        var mesh = new Mesh { name = "Snow bank fence" };
        mesh.indexFormat = verts.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        mesh.SetVertices(verts);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    // A polyline with its corners rounded off, resampled every `step` metres.
    public static List<Vector2> Fillet(Vector2[] pts, float radius, float step)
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

    // A bank along the line, sitting on the ground, with a skirt tucked under it. `visual` adds the lumps.
    private static Mesh BankMesh(List<Vector2> line, Func<float, float, float> ground, Options o, bool visual)
    {
        const int Across = 18;
        int n = line.Count, row = Across + 3;
        var verts = new List<Vector3>(n * row + 2);
        var tris = new List<int>((n - 1) * (row - 1) * 6 + row * 6);
        float total = 0, along = 0;
        for (int i = 1; i < n; i++) total += (line[i] - line[i - 1]).magnitude;
        for (int i = 0; i < n; i++)
        {
            if (i > 0) along += (line[i] - line[i - 1]).magnitude;
            Vector2 dir = (line[Mathf.Min(i + 1, n - 1)] - line[Mathf.Max(i - 1, 0)]).normalized;
            Vector2 side = new(-dir.y, dir.x), c = line[i];
            float flat = o.flat != null ? Mathf.Clamp01(o.flat(c)) : 0;
            float p = Mathf.Lerp(2.2f, 4.5f, flat);
            float wander = (Mathf.PerlinNoise(along * .09f, 3.1f) - .5f) * .8f * (1 - flat * .8f);
            float h = o.height * Mathf.Lerp(.85f + .35f * Mathf.PerlinNoise(along * .13f, 7.7f), 1.05f, flat);
            float fromStart = o.taperStart ? along : 99f, fromEnd = o.taperEnd ? total - along : 99f;
            h *= Mathf.Lerp(.15f, 1f, Mathf.SmoothStep(0, 1, Mathf.Min(fromStart, fromEnd) / 2f));
            for (int k = -1; k <= Across + 1; k++)
            {
                bool skirt = k < 0 || k > Across;
                float u = Mathf.Clamp(k / (float)Across * 2f - 1f, -1f, 1f);
                float prof = skirt ? 0 : Mathf.Pow(Mathf.Max(0, 1 - Mathf.Pow(Mathf.Abs(u), p)), 1f / p);
                // hollows in the faces, so the light picks out the shape of the snow; always inward, never a shelf
                float face = 4f * prof * (1 - prof);
                var c0 = c + side * u * o.halfWidth;
                float hollow = visual ? Mathf.PerlinNoise(c0.x * .55f + 11f, c0.y * .55f + 5f) * .5f * face : 0;
                var xz = c + side * (u * o.halfWidth * (skirt ? 1.06f : 1f) + wander - Mathf.Sign(u) * hollow);
                float g = ground(xz.x, xz.y);
                float y;
                if (skirt) y = g - 1.2f;
                else
                {
                    float dent = visual ? Mathf.PerlinNoise(xz.x * .45f + 40f, xz.y * .45f) * (.35f * (1 - flat * .85f) + .45f * face) : 0;
                    y = g - .05f + (h - dent) * prof;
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
        // the faces should point up out of the snow: check one on the crest, and flip the winding if not
        {
            int a = row / 2, b = a + 1, c = a + row;
            if (Vector3.Cross(verts[b] - verts[a], verts[c] - verts[a]).y < 0)
                for (int t = 0; t < tris.Count; t += 3) (tris[t + 1], tris[t + 2]) = (tris[t + 2], tris[t + 1]);
        }
        // blunt ends get a cap (its own vertices, so its flat normal doesn't bend the bank's): rungs across the
        // arch, each side's point joined to the matching one on the other side
        void Cap(int rowStart, Vector2 outward)
        {
            int first = verts.Count;
            for (int k = 0; k < row; k++) verts.Add(verts[rowStart + k]);
            var o3 = new Vector3(outward.x, 0, outward.y);
            void Face(int a, int b, int c)
            {
                if (Vector3.Dot(Vector3.Cross(verts[b] - verts[a], verts[c] - verts[a]), o3) >= 0) { tris.Add(a); tris.Add(b); tris.Add(c); }
                else { tris.Add(a); tris.Add(c); tris.Add(b); }
            }
            for (int k = 0; k < row / 2; k++)
            {
                int l0 = first + k, l1 = first + k + 1, r0 = first + row - 1 - k, r1 = first + row - 2 - k;
                if (l1 >= r1) { if (l1 == r1) Face(l0, l1, r0); break; }
                Face(l0, l1, r1);
                Face(l0, r1, r0);
            }
        }
        if (!o.taperStart) Cap(0, (line[0] - line[1]).normalized);
        if (!o.taperEnd) Cap((n - 1) * row, (line[n - 1] - line[n - 2]).normalized);

        var mesh = new Mesh { name = visual ? "Snow bank" : "Snow bank (collider)" };
        mesh.indexFormat = verts.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        mesh.SetVertices(verts);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    // The scenery forest's spruces are merged into big chunks: takes out the trees standing inside `area` (x, z).
    public static void ClearSpruces(Rect area, string why)
    {
        var root = GameObject.Find("North Pole Surroundings");
        if (root == null) return;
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
            var copy = UnityEngine.Object.Instantiate(mesh);
            copy.name = mesh.name.Split(new[] { " (" }, StringSplitOptions.None)[0] + " (cleared for " + why + ")";
            for (int s = 0; s < subs.Length; s++) copy.SetTriangles(keep[s], s);
            filter.sharedMesh = copy;
        }
    }
}
