using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// Converts every material embedded in the Stolen Star models into a "Stolen Star/Toon"
// material asset and remaps the model importers to use it, so the whole game shares the
// flat, outlined look of the living-room reference.
// Re-run after adding a new model: existing toon materials are kept (and keep any hand tweaks).
internal static class ToonStyleApplier
{
    private const string ModelFolder = "Assets/StolenStar";
    private const string MaterialFolder = "Assets/StolenStar/Materials/Toon";
    private const string ShaderName = "Stolen Star/Toon";

    // Reference palette values (living-room.blend, FG_Toon).
    private static readonly Color WarmShadow = new Color(0.84f, 0.80f, 0.92f);
    private static readonly Color SnowShadow = new Color(0.76f, 0.80f, 0.95f);
    private static readonly Color FoliageShadow = new Color(0.74f, 0.80f, 0.92f);
    private static readonly Color Outline = new Color(0.392f, 0.298f, 0.255f); // #644c41

    [MenuItem("Stolen Star/Apply Toon Style")]
    public static void Apply()
    {
        var shader = Shader.Find(ShaderName);
        if (shader == null)
        {
            Debug.LogError("Stolen Star: shader '" + ShaderName + "' not found.");
            return;
        }

        Directory.CreateDirectory(MaterialFolder);
        var made = new Dictionary<string, Material>();
        int remapped = 0;

        foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { ModelFolder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!(AssetImporter.GetAtPath(path) is ModelImporter importer))
                continue;

            bool changed = false;
            foreach (Object sub in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                if (!(sub is Material source))
                    continue;
                if (!made.TryGetValue(source.name, out Material toon))
                {
                    toon = GetOrCreate(source, shader);
                    made[source.name] = toon;
                }
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(source), toon);
                changed = true;
                remapped++;
            }

            if (changed)
                importer.SaveAndReimport();
        }

        AssetDatabase.SaveAssets();
        Debug.Log($"Stolen Star: toon style applied ({made.Count} materials, {remapped} remaps).");
    }

    private static Material GetOrCreate(Material source, Shader shader)
    {
        string file = MaterialFolder + "/" + Sanitize(source.name) + ".mat";
        var existing = AssetDatabase.LoadAssetAtPath<Material>(file);
        if (existing != null)
            return existing;

        var toon = new Material(shader) { name = source.name };
        Color baseColor = source.HasProperty("_BaseColor") ? source.GetColor("_BaseColor") : source.color;
        if (source.HasProperty("_BaseMap") && source.GetTexture("_BaseMap") != null)
            toon.SetTexture("_BaseMap", source.GetTexture("_BaseMap"));

        string n = source.name.ToLowerInvariant();
        toon.SetColor("_BaseColor", Pastel(baseColor));
        toon.SetColor("_ShadowTint", WarmShadow);
        toon.SetColor("_OutlineColor", Outline);
        toon.SetFloat("_Rim", 0f);
        toon.SetFloat("_Spec", 0f);
        toon.SetFloat("_OutlineWidth", 1.6f);

        if (Has(n, "snow", "powder", "icing", "frost", "ice", "parchment"))
        {
            toon.SetColor("_ShadowTint", SnowShadow);
            toon.SetFloat("_Rim", 0.05f);
        }
        if (Has(n, "spruce", "needle", "leaf", "juniper", "foliage"))
        {
            toon.SetColor("_ShadowTint", FoliageShadow);
            toon.SetFloat("_Rim", 0.06f);
        }
        if (Has(n, "brass", "metal", "iron", "steel", "gold"))
        {
            toon.SetFloat("_Spec", 0.6f);
            toon.SetFloat("_Rim", 0.2f);
        }
        if (Has(n, "rubber", "leather", "ceramic", "glaze"))
            toon.SetFloat("_Spec", 0.2f);

        // Glowing glass keeps its lamplight.
        if (source.IsKeywordEnabled("_EMISSION") || Has(n, "lamplight", "glow", "ember"))
        {
            Color emission = source.HasProperty("_EmissionColor") ? source.GetColor("_EmissionColor") : baseColor;
            toon.SetColor("_EmissionColor", emission * 0.55f);
        }

        // Decals and tiny facial details read better without a hull.
        if (Has(n, "soot", "ink", "eye", "iris", "pupil", "brow", "freckle", "lettering", "paint"))
            toon.SetFloat("_OutlineWidth", 0f);

        AssetDatabase.CreateAsset(toon, file);
        return toon;
    }

    // The reference keeps darks lifted and saturation gentle (illustrated, not photographic).
    private static Color Pastel(Color c)
    {
        Color.RGBToHSV(c, out float h, out float s, out float v);
        v = Mathf.Lerp(Mathf.Max(v, 0.26f), 1f, 0.06f);
        s = Mathf.Min(s, 0.72f) * 0.94f;
        Color result = Color.HSVToRGB(h, s, v);
        result.a = c.a;
        return result;
    }

    private static bool Has(string name, params string[] words)
    {
        foreach (string w in words)
            if (name.Contains(w))
                return true;
        return false;
    }

    private static string Sanitize(string name)
    {
        foreach (char c in Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');
        return name.Replace('|', '_').Trim();
    }
}
