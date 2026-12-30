using UnityEngine;

// Small procedural sprites for the gameplay HUD.
internal static class HudSprites
{
    private static Sprite rounded, star, heart, boot;

    // A 9-sliced rounded rectangle.
    public static Sprite Rounded()
    {
        if (rounded != null) return rounded;
        const int size = 32;
        const float radius = 7;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "HUD Corners" };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float dx = Mathf.Max(Mathf.Abs(x + .5f - size / 2f) - (size / 2f - radius), 0);
            float dy = Mathf.Max(Mathf.Abs(y + .5f - size / 2f) - (size / 2f - radius), 0);
            byte a = (byte)Mathf.RoundToInt(255 * Mathf.Clamp01(radius + .5f - Mathf.Sqrt(dx * dx + dy * dy)));
            pixels[y * size + x] = new Color32(255, 255, 255, a);
        }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return rounded = Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * .5f, 100f, 0,
            SpriteMeshType.FullRect, new Vector4(8, 8, 8, 8));
    }

    // A five-pointed star, anti-aliased.
    public static Sprite Star()
    {
        if (star != null) return star;
        const int size = 96;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "HUD Star" };
        var pixels = new Color32[size * size];
        var pts = new Vector2[10];
        for (int i = 0; i < 10; i++)
        {
            float a = Mathf.PI / 2 + i * Mathf.PI / 5;
            float r = i % 2 == 0 ? .48f : .2f;
            pts[i] = new Vector2(.5f + Mathf.Cos(a) * r, .5f + Mathf.Sin(a) * r);
        }
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            int hits = 0;
            for (int sy = 0; sy < 3; sy++)
            for (int sx = 0; sx < 3; sx++)
                if (Inside(new Vector2((x + (sx + .5f) / 3f) / size, (y + (sy + .5f) / 3f) / size), pts)) hits++;
            pixels[y * size + x] = new Color32(255, 255, 255, (byte)(hits * 255 / 9));
        }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return star = Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * .5f, 100f);
    }

    // A heart, anti-aliased.
    public static Sprite Heart()
    {
        if (heart != null) return heart;
        const int size = 96;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "HUD Heart" };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            int hits = 0;
            for (int sy = 0; sy < 3; sy++)
            for (int sx = 0; sx < 3; sx++)
            {
                float u = ((x + (sx + .5f) / 3f) / size - .5f) * 2.5f, v = ((y + (sy + .5f) / 3f) / size - .46f) * 2.5f;
                float k = u * u + v * v - 1;
                if (k * k * k - u * u * v * v * v <= 0) hits++;
            }
            pixels[y * size + x] = new Color32(255, 255, 255, (byte)(hits * 255 / 9));
        }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return heart = Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * .5f, 100f);
    }

    // A winter boot, toe to the right, anti-aliased.
    public static Sprite Boot()
    {
        if (boot != null) return boot;
        const int size = 96;
        var shaft = new Vector2[] { new(.20f, .24f), new(.20f, .72f), new(.56f, .72f), new(.55f, .50f), new(.66f, .43f), new(.83f, .39f), new(.90f, .30f), new(.90f, .24f) };
        var cuff = new Vector2[] { new(.15f, .76f), new(.15f, .90f), new(.61f, .90f), new(.61f, .76f) };
        var sole = new Vector2[] { new(.18f, .10f), new(.18f, .20f), new(.93f, .20f), new(.92f, .10f), new(.46f, .10f), new(.44f, .14f), new(.38f, .14f), new(.37f, .10f) };
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "HUD Boot" };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            int hits = 0;
            for (int sy = 0; sy < 3; sy++)
            for (int sx = 0; sx < 3; sx++)
            {
                var p = new Vector2((x + (sx + .5f) / 3f) / size, (y + (sy + .5f) / 3f) / size);
                if (Inside(p, shaft) || Inside(p, cuff) || Inside(p, sole)) hits++;
            }
            pixels[y * size + x] = new Color32(255, 255, 255, (byte)(hits * 255 / 9));
        }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return boot = Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * .5f, 100f);
    }

    private static bool Inside(Vector2 p, Vector2[] poly)
    {
        bool inside = false;
        for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            if ((poly[i].y > p.y) != (poly[j].y > p.y) &&
                p.x < (poly[j].x - poly[i].x) * (p.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x)
                inside = !inside;
        return inside;
    }
}
