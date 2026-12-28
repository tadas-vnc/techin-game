using UnityEngine;
using UnityEngine.UI;

// G.'s crooked green scrawl for world-space notes: every letter sits a little off the line,
// tilted and sized at random, and each line drifts uphill or downhill.
internal static class GrinchHandwriting
{
    public static readonly Color Green = new(.22f, .45f, .12f);

    private static Font hand;

    public static Font Font(Font fallback)
    {
        if (hand == null) hand = UnityEngine.Font.CreateDynamicFontFromOSFont(new[] { "Ink Free", "Segoe Print", "Comic Sans MS" }, 60);
        return hand != null ? hand : fallback;
    }

    // A world-space canvas laid over a paper quad (its long edges up/down), 1000 units per metre.
    // The fallback pose is used when the mesh can't be read.
    public static RectTransform NoteCanvas(Transform paper, Vector3 center, Vector3 normal, float width, float height)
    {
        var up = Vector3.up;
        var mesh = paper.GetComponent<MeshFilter>().sharedMesh;
        if (mesh != null && mesh.isReadable && mesh.vertexCount >= 4)
        {
            var corners = new System.Collections.Generic.List<Vector3>();
            foreach (var v in mesh.vertices) corners.Add(paper.TransformPoint(v));
            corners.Sort((a, b) => a.y.CompareTo(b.y));
            Vector3 bottom = (corners[0] + corners[1]) / 2, top = (corners[^2] + corners[^1]) / 2;
            up = (top - bottom).normalized;
            normal = paper.TransformDirection(mesh.normals[0]).normalized;
            center = (bottom + top) / 2;
            width = Vector3.Distance(corners[^2], corners[^1]);
            height = Vector3.Distance(bottom, top);
        }
        var canvasGo = new GameObject("Grinch note text", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        var rect = (RectTransform)canvasGo.transform;
        rect.SetParent(paper, true);
        rect.SetPositionAndRotation(center + normal * .004f, Quaternion.LookRotation(-normal, up)); // a UI canvas faces -forward
        rect.localScale = Vector3.one * .001f / paper.lossyScale.x;
        rect.sizeDelta = new Vector2(width, height) * 1000f;
        canvasGo.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        canvasGo.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 3;
        return rect;
    }

    // y is measured down from the top edge of the parent (plus a 40-unit margin), shiftX from its centre.
    public static void Line(RectTransform parent, Font font, string text, float y, int size, float shiftX, System.Random rng)
    {
        float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        text = Loc.T(text);
        float Measure()
        {
            font.RequestCharactersInTexture(text, size);
            float w = 0;
            foreach (char c in text)
                w += font.GetCharacterInfo(c, out var info, size) ? info.advance : size * .3f;
            return w;
        }
        float width = Measure();
        // a translated line can run longer than the English one: shrink it to fit the paper
        float room = parent.rect.width - 2 * Mathf.Abs(shiftX) - 60;
        if (room > 0 && width > room)
        {
            size = Mathf.Max(8, Mathf.FloorToInt(size * room / width));
            width = Measure();
        }
        float x = -width / 2 + shiftX;
        float slope = R(-.025f, .025f);
        foreach (char c in text)
        {
            float advance = font.GetCharacterInfo(c, out var info, size) ? info.advance : size * .3f;
            if (c != ' ')
            {
                var letter = (RectTransform)new GameObject(c.ToString(), typeof(RectTransform)).transform;
                letter.SetParent(parent, false);
                letter.anchorMin = letter.anchorMax = new Vector2(.5f, 1);
                letter.sizeDelta = new Vector2(size * 1.4f, size * 1.6f);
                letter.anchoredPosition = new Vector2(x + advance / 2, -y - 40 - x * slope + R(-5f, 5f));
                letter.localRotation = Quaternion.Euler(0, 0, R(-9f, 9f));
                var t = letter.gameObject.AddComponent<Text>();
                t.font = font;
                t.text = c.ToString();
                t.fontSize = Mathf.RoundToInt(size * R(.9f, 1.12f));
                t.fontStyle = FontStyle.Bold;
                t.color = Green;
                t.alignment = TextAnchor.MiddleCenter;
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
                t.verticalOverflow = VerticalWrapMode.Overflow;
                t.raycastTarget = false;
            }
            x += advance;
        }
    }
}
