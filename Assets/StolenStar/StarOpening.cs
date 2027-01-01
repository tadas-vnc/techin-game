using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

internal static class StarOpening
{
    // Six outer tips and six unevenly spaced interior fracture sites.
    internal static readonly Vector2[] Sites = {
        new(.04f,.76f), new(.66f,.39f), new(.54f,-.34f), new(-.04f,-.79f),
        new(-.68f,-.39f), new(-.61f,.38f), new(-.21f,.15f), new(.04f,.28f),
        new(.25f,.09f), new(.12f,-.23f), new(-.16f,-.32f), new(-.30f,-.07f)
    };

    public static IEnumerator Play(Camera camera, AudioSource effects, GameObject menuCanvas, Font font)
    {
        var crack = Resources.Load<AudioClip>("TitleAudio/dragon-studio-glass-breaking-386153");
        var shatter = Resources.Load<AudioClip>("TitleAudio/dragon-studio-glass-breaking-504033");
        var star = new GameObject("Guiding Star");
        star.transform.position = new Vector3(-2, 10.5f, -6);
        camera.orthographic = false;
        camera.fieldOfView = 29f;
        camera.transform.position = star.transform.position + new Vector3(5.4f, -2.8f, 12.8f);
        var shot = Quaternion.LookRotation(star.transform.position - camera.transform.position);
        camera.transform.rotation = shot;
        star.transform.rotation = shot;

        var sites = Sites;
        var parts = new Transform[sites.Length];
        var paths = new Vector3[sites.Length];
        var spin = new Vector3[sites.Length];
        var meshes = new Mesh[sites.Length];
        var random = new System.Random(2312);
        float Range(float low, float high) => Mathf.Lerp(low, high, (float)random.NextDouble());
        var gold = new Material(Resources.Load<Shader>("TitleLampGlow"));
        gold.SetColor("_Glow", new Color(1f,.80f,.38f) * 1.6f);
        for (int i = 0; i < sites.Length; i++)
        {
            var piece = new GameObject("Shard " + (i + 1), typeof(MeshFilter), typeof(MeshRenderer));
            parts[i] = piece.transform;
            piece.transform.SetParent(star.transform, false);
            piece.transform.localPosition = sites[i];
            meshes[i] = CutShard(sites, i);
            piece.GetComponent<MeshFilter>().sharedMesh = meshes[i];
            piece.GetComponent<MeshRenderer>().sharedMaterial = gold;
            paths[i] = new Vector3(sites[i].x + .19f, sites[i].y - .09f, Range(-.42f,.32f)).normalized * Range(1.9f, 4.8f);
            spin[i] = new Vector3(Range(-153,160),Range(-135,144),Range(-170,180));
        }
        const float burst = 4.85f;
        int beat = 0;
        float[] cues = { 1.75f, 2.9f, 3.95f, burst };
        float[] pitches = { .86f, 1.06f, 1.24f, 1f };
        var rest = new Vector3[12];
        for (int i = 0; i < parts.Length; i++) rest[i] = parts[i].localPosition;
        for (float t = 0; t < 6.1f; t += Time.unscaledDeltaTime)
        {
            while (beat < cues.Length && t >= cues[beat])
            {
                var voice = star.AddComponent<AudioSource>();
                voice.playOnAwake = false;
                voice.clip = beat == 3 ? shatter : crack;
                voice.pitch = pitches[beat];
                voice.volume = effects.volume * (.64f + .12f * beat);
                voice.mute = effects.mute;
                voice.Play();
                beat++;
            }
            for (int i = 0; i < parts.Length; i++)
            {
                // The first chip lifts off one shoulder. Later breaks open a
                // second branch and loosen the core before all twelve detach.
                Vector3 drift = Vector3.zero;
                float first = Mathf.SmoothStep(0, 1, (t - cues[0]) / .16f);
                float second = Mathf.SmoothStep(0, 1, (t - cues[1]) / .18f);
                float third = Mathf.SmoothStep(0, 1, (t - cues[2]) / .22f);
                if (i == 5 || i == 6) drift += new Vector3(-.057f,.034f,-.018f) * first;
                if (sites[i].y > .12f) drift += new Vector3(.012f,.074f,-.025f) * second;
                if (sites[i].x > .06f) drift += new Vector3(.091f,-.033f,.012f) * third;
                float flight = Mathf.Max(0, t - burst);
                parts[i].localPosition = rest[i] + drift + paths[i] * flight + Vector3.down * (1.9f * flight * flight);
                parts[i].localRotation = Quaternion.Euler(spin[i] * flight);
            }
            yield return null;
        }

        var card = new GameObject("Next morning", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        var canvas = card.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = menuCanvas.GetComponent<Canvas>().sortingOrder + 1;
        var scaler = card.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1600, 900);
        var black = new GameObject("Black", typeof(RectTransform), typeof(Image));
        var rect = (RectTransform)black.transform;
        rect.SetParent(card.transform, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        black.GetComponent<Image>().color = Color.black;
        var caption = new GameObject("Caption", typeof(RectTransform), typeof(Text));
        var box = (RectTransform)caption.transform;
        box.SetParent(rect, false);
        box.anchorMin = Vector2.zero;
        box.anchorMax = Vector2.one;
        box.offsetMin = box.offsetMax = Vector2.zero;
        var text = caption.GetComponent<Text>();
        text.font = font;
        text.fontSize = 62;
        text.text = Loc.T("Next morning");
        text.alignment = TextAnchor.MiddleCenter;
        yield return new WaitForSecondsRealtime(2.1f);
        Object.Destroy(card);
        Object.Destroy(star);
        foreach (var mesh in meshes) Object.Destroy(mesh);
        Object.Destroy(gold);
    }

    // Clip each convex fan triangle against the site's perpendicular bisectors.
    // Shared cuts meet exactly in the intact, concave star silhouette.
    internal static Mesh CutShard(Vector2[] sites, int index)
    {
        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        Vector2 Tip(int i)
        {
            float angle = i * Mathf.PI / 6;
            return new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * (i % 2 == 0 ? 1.1f : .40f);
        }
        for (int sector = 0; sector < 12; sector++)
        {
            var polygon = new List<Vector2> { Vector2.zero, Tip(sector), Tip(sector + 1) };
            for (int i = 0; i < sites.Length && polygon.Count > 0; i++)
            {
                if (i == index) continue;
                Vector2 normal = sites[i] - sites[index];
                Vector2 midpoint = (sites[i] + sites[index]) * .5f;
                var clipped = new List<Vector2>();
                Vector2 previous = polygon[polygon.Count - 1];
                float before = Vector2.Dot(previous - midpoint, normal);
                foreach (var point in polygon)
                {
                    float after = Vector2.Dot(point - midpoint, normal);
                    if ((before < 0) != (after < 0))
                        clipped.Add(Vector2.Lerp(previous, point, before / (before - after)));
                    if (after <= 0) clipped.Add(point);
                    previous = point;
                    before = after;
                }
                polygon = clipped;
            }
            if (polygon.Count < 3) continue;
            int start = vertices.Count;
            int n = polygon.Count;
            foreach (var point in polygon) vertices.Add(point - sites[index]);
            foreach (var point in polygon) vertices.Add((Vector3)(point - sites[index]) + Vector3.forward * .09f);
            for (int j = 1; j < n - 1; j++)
                triangles.AddRange(new[] { start, start+j, start+j+1, start+n, start+n+j+1, start+n+j });
            for (int j = 0; j < n; j++)
            {
                int a = start+j, b = start+(j+1)%n;
                triangles.AddRange(new[] { a,b+n,b,a,a+n,b+n });
            }
        }
        var mesh = new Mesh { name = "Fractured starglass" };
        mesh.SetVertices(vertices);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        return mesh;
    }
}
