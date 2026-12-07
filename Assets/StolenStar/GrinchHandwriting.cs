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

    // y is measured down from the top edge of the parent (plus a 40-unit margin), shiftX from its centre.
    public static void Line(RectTransform parent, Font font, string text, float y, int size, float shiftX, System.Random rng)
    {
        float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        font.RequestCharactersInTexture(text, size);
        float width = 0;
        foreach (char c in text)
            width += font.GetCharacterInfo(c, out var info, size) ? info.advance : size * .3f;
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
