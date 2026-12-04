using UnityEditor;
using UnityEngine;

internal sealed class WorkshopExteriorImporter : AssetPostprocessor
{
    private const string ExteriorModel = "Assets/StolenStar/WorkshopExterior.fbx";

    private void OnPostprocessModel(GameObject root)
    {
        if (assetPath != ExteriorModel)
            return;

        foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (!filter.name.StartsWith("COL_", System.StringComparison.Ordinal))
                continue;

            // Each proxy is a box built in Blender with its orientation on the transform.
            Bounds bounds = filter.sharedMesh.bounds;
            BoxCollider collider = filter.gameObject.AddComponent<BoxCollider>();
            collider.center = bounds.center;
            collider.size = bounds.size;
            Object.DestroyImmediate(filter.GetComponent<MeshRenderer>());
            Object.DestroyImmediate(filter);
        }
    }
}
