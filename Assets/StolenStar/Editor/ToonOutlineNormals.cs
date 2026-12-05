using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Bakes averaged ("smooth") normals into UV channel 3 of every model under Assets/StolenStar.
// The Stolen Star/Toon outline pass pushes its inverted hull along these, so flat-shaded
// low-poly meshes get an unbroken outline instead of cracks at every hard edge.
internal sealed class ToonOutlineNormals : AssetPostprocessor
{
    private const string Root = "Assets/StolenStar/";
    private const int Channel = 3;

    public override uint GetVersion() => 1;

    private void OnPostprocessModel(GameObject root)
    {
        if (!assetPath.StartsWith(Root, System.StringComparison.Ordinal))
            return;

        var done = new HashSet<Mesh>();
        foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
            Bake(filter.sharedMesh, done);
        foreach (var skinned in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            Bake(skinned.sharedMesh, done);
    }

    private static void Bake(Mesh mesh, HashSet<Mesh> done)
    {
        if (mesh == null || !done.Add(mesh))
            return;

        Vector3[] positions = mesh.vertices;
        Vector3[] normals = mesh.normals;
        if (normals == null || normals.Length != positions.Length)
            return;

        // Weld by quantised position, sum the face normals that meet there.
        var sums = new Dictionary<Vector3Int, Vector3>(positions.Length);
        var keys = new Vector3Int[positions.Length];
        for (int i = 0; i < positions.Length; i++)
        {
            Vector3 p = positions[i] * 10000f;
            var key = new Vector3Int(Mathf.RoundToInt(p.x), Mathf.RoundToInt(p.y), Mathf.RoundToInt(p.z));
            keys[i] = key;
            sums.TryGetValue(key, out Vector3 sum);
            sums[key] = sum + normals[i];
        }

        var smooth = new List<Vector3>(positions.Length);
        for (int i = 0; i < positions.Length; i++)
        {
            Vector3 n = sums[keys[i]];
            smooth.Add(n.sqrMagnitude > 1e-8f ? n.normalized : normals[i]);
        }
        mesh.SetUVs(Channel, smooth);
    }
}
