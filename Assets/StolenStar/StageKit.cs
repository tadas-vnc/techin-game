using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Bits and pieces for the stages built from primitives (Penguin Post): toon materials and props, the ground,
// fences and invisible walls, painted signs, overlay UI, one-off sounds and the middle-of-the-screen caption.
internal static class StageKit
{
    public static readonly Color Cream = new(.985f, .951f, .87f);
    public static readonly Color Gold = new(.93f, .77f, .47f);
    public static readonly Color Muted = new(.72f, .78f, .84f);
    public static readonly Color Ink = new(.1f, .05f, .04f, .82f);
    public static readonly Color Panel = new(.055f, .075f, .11f, .96f);
    public static readonly Color Card = new(.11f, .15f, .21f, .97f);
    public static readonly Color Good = new(.45f, .82f, .42f);
    public static readonly Color Bad = new(.95f, .45f, .38f);

    // ---------- props ----------

    public static Material Toon(string name, Color c)
    {
        var m = new Material(SnowBanks.Snow()) { name = name };
        m.SetColor("_BaseColor", c);
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", Texture2D.whiteTexture);
        return m;
    }

    public static Material Glow(string name, Color c)
    {
        var m = new Material(Resources.Load<Shader>("TitleLampGlow")) { name = name };
        m.SetColor("_Glow", c);
        return m;
    }

    public static Transform Prim(PrimitiveType type, Transform parent, string name, Vector3 at, Vector3 size, Material m, Quaternion rot, bool solid = false)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        if (!solid) Object.Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(at, rot);
        go.transform.localScale = size;
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = m;
        return go.transform;
    }

    public static Transform Box(Transform parent, string name, Vector3 at, Vector3 size, Material m, float yaw = 0, bool solid = false) =>
        Prim(PrimitiveType.Cube, parent, name, at, size, m, Quaternion.Euler(0, yaw, 0), solid);

    // A primitive placed in its parent's local space.
    public static Transform Part(PrimitiveType type, Transform parent, string name, Vector3 local, Vector3 size, Material m, Vector3 euler = default)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        Object.Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = local;
        go.transform.localEulerAngles = euler;
        go.transform.localScale = size;
        go.GetComponent<Renderer>().sharedMaterial = m;
        return go.transform;
    }

    // ---------- the ground ----------

    private static MeshCollider snow;
    // Ground that a stage made itself (a basin carved out of the snowfield), looked at as well as the snowfield.
    public static readonly List<Collider> MoreGround = new();

    public static float Ground(float x, float z)
    {
        if (snow == null)
        {
            var go = GameObject.Find("Surroundings | Snowfield");
            if (go != null) snow = go.GetComponent<MeshCollider>();
        }
        var down = new Ray(new Vector3(x, 80f, z), Vector3.down);
        float best = float.NegativeInfinity;
        if (snow != null && snow.Raycast(down, out var hit, 200f)) best = hit.point.y;
        foreach (var c in MoreGround)
            if (c != null && c.Raycast(down, out var more, 200f)) best = Mathf.Max(best, more.point.y);
        return float.IsNegativeInfinity(best) ? 3f : best;
    }

    // An invisible fence from a to b (x, z), standing on the ground.
    public static BoxCollider Wall(Transform parent, string name, Vector2 a, Vector2 b)
    {
        var box = new GameObject(name).AddComponent<BoxCollider>();
        box.transform.SetParent(parent, false);
        var mid = (a + b) / 2;
        box.transform.SetPositionAndRotation(new Vector3(mid.x, Mathf.Min(Ground(a.x, a.y), Ground(b.x, b.y), Ground(mid.x, mid.y)) + 5f, mid.y),
            Quaternion.LookRotation(new Vector3(b.x - a.x, 0, b.y - a.y)));
        box.size = new Vector3(.4f, 18f, (b - a).magnitude + .4f);
        return box;
    }

    // A rough post-and-rail fence from a to b (like the glade's).
    public static void Fence(Transform parent, Vector2 from, Vector2 to, Material wood)
    {
        int posts = Mathf.Max(1, Mathf.RoundToInt((to - from).magnitude / 2.4f));
        Vector3 At(int i) { var q = Vector2.Lerp(from, to, i / (float)posts); return new Vector3(q.x, Ground(q.x, q.y), q.y); }
        for (int i = 0; i <= posts; i++)
            Box(parent, "Post", At(i) + Vector3.up * .6f, new Vector3(.18f, 1.4f, .18f), wood, (i * 37) % 9 - 4);
        for (int i = 0; i < posts; i++)
        {
            Vector3 a = At(i), b = At(i + 1);
            foreach (float h in new[] { .45f, .95f })
            {
                var rail = Box(parent, "Rail", (a + b) / 2 + Vector3.up * h, new Vector3(.07f, .1f, (b - a).magnitude + .1f), wood);
                rail.rotation = Quaternion.LookRotation(b - a);
            }
        }
    }

    // Words painted on a board: a world-space canvas facing along `facing`.
    public static Text Sign(Transform parent, Font font, string text, Vector3 at, Vector3 facing, float width, float height, int size, Color color)
    {
        var go = new GameObject("Sign text", typeof(RectTransform), typeof(Canvas));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.position = at;
        rt.rotation = Quaternion.LookRotation(-facing);
        const float PixelsPerMetre = 200f;
        rt.sizeDelta = new Vector2(width, height) * PixelsPerMetre;
        rt.localScale = Vector3.one / PixelsPerMetre;
        go.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        var t = new GameObject("Text", typeof(RectTransform)).AddComponent<Text>();
        t.rectTransform.SetParent(rt, false);
        t.rectTransform.anchorMin = Vector2.zero;
        t.rectTransform.anchorMax = Vector2.one;
        t.rectTransform.offsetMin = t.rectTransform.offsetMax = Vector2.zero;
        t.font = font;
        t.fontSize = size;
        t.color = color;
        t.alignment = TextAnchor.MiddleCenter;
        t.text = Loc.T(text);
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        return TextFit.Shrink(t);
    }

    // ---------- UI ----------

    public static Canvas Overlay(Transform parent, string name, int order)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        go.transform.SetParent(parent, false);
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = order;
        var scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1600, 900);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        return canvas;
    }

    public static RectTransform Rect(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        var rt = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = rt.pivot = anchor;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        return rt;
    }

    public static Image Fill(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, Color color)
    {
        var image = Rect(parent, name, anchor, pos, size).gameObject.AddComponent<Image>();
        image.sprite = HudSprites.Rounded();
        image.type = Image.Type.Sliced;
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    public static Text Label(Transform parent, Font font, string text, int size, Color color, TextAnchor align, Vector2 anchor, Vector2 pos, Vector2 box)
    {
        var t = Rect(parent, "Label", anchor, pos, box).gameObject.AddComponent<Text>();
        t.font = font;
        t.fontSize = size;
        t.color = color;
        t.alignment = align;
        t.text = Loc.T(text);
        t.raycastTarget = false;
        t.supportRichText = true;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        return TextFit.Shrink(t);
    }

    public static Outline Outlined(Text t)
    {
        var o = t.gameObject.AddComponent<Outline>();
        o.effectColor = new Color(.06f, .03f, .02f, .85f);
        o.effectDistance = new Vector2(1.5f, -1.5f);
        return o;
    }

    // ---------- sounds ----------

    private static readonly Dictionary<string, AudioClip> clips = new();

    public static AudioClip Clip(string name)
    {
        if (!clips.TryGetValue(name, out var c) || c == null) clips[name] = c = Resources.Load<AudioClip>("PenguinPost/" + name);
        return c;
    }

    // A one-off sound at its own pitch (PlayOneShot shares its source's pitch), flat or out in the world.
    public static void Sound(MonoBehaviour host, string name, float volume, float pitch = 1f, Vector3? at = null)
    {
        var clip = Clip(name);
        if (clip == null || volume * WorkshopTitleMenu.SfxVolume < .005f) return;
        AudioSource s;
        if (at.HasValue)
        {
            var go = new GameObject("Stage sound");
            go.transform.position = at.Value;
            s = go.AddComponent<AudioSource>();
            s.spatialBlend = 1;
            s.minDistance = 3;
            s.maxDistance = 30;
            s.rolloffMode = AudioRolloffMode.Linear;
            Object.Destroy(go, clip.length / pitch + .2f);
        }
        else
        {
            s = host.gameObject.AddComponent<AudioSource>();
            s.spatialBlend = 0;
            Object.Destroy(s, clip.length / pitch + .2f);
        }
        s.playOnAwake = false;
        s.pitch = pitch;
        s.PlayOneShot(clip, volume * WorkshopTitleMenu.SfxVolume);
    }
}

// The title-and-line caption across the middle of the screen (like the other stages').
internal sealed class StageCaption : MonoBehaviour
{
    private CanvasGroup group;
    private Text title, detail;
    private Coroutine run;

    public static StageCaption Create(Transform parent, Font font)
    {
        var canvas = StageKit.Overlay(parent, "Stage caption", 26);
        canvas.GetComponent<GraphicRaycaster>().enabled = false;
        var c = canvas.gameObject.AddComponent<StageCaption>();
        var rt = StageKit.Rect(canvas.transform, "Caption", new Vector2(.5f, .5f), new Vector2(0, 150), new Vector2(1200, 140));
        c.group = rt.gameObject.AddComponent<CanvasGroup>();
        c.group.alpha = 0;
        c.group.blocksRaycasts = false;
        StageKit.Fill(rt, "Band", new Vector2(.5f, .5f), Vector2.zero, new Vector2(1180, 140), StageKit.Ink);
        c.title = StageKit.Label(rt, font, "", 50, StageKit.Cream, TextAnchor.MiddleCenter, new Vector2(.5f, .5f), new Vector2(0, 26), new Vector2(1160, 70));
        StageKit.Outlined(c.title);
        c.detail = StageKit.Label(rt, font, "", 23, new Color(.95f, .9f, .8f), TextAnchor.MiddleCenter, new Vector2(.5f, .5f), new Vector2(0, -32), new Vector2(1120, 60));
        StageKit.Outlined(c.detail);
        return c;
    }

    public void Show(string heading, string line, float hold = 3.5f)
    {
        title.text = Loc.T(heading);
        detail.text = Loc.T(line);
        if (run != null) StopCoroutine(run);
        run = StartCoroutine(Showing(hold));
    }

    public void Hide()
    {
        if (run != null) StopCoroutine(run);
        run = null;
        group.alpha = 0;
    }

    private IEnumerator Showing(float hold)
    {
        for (float t = group.alpha; t < 1; t += Time.unscaledDeltaTime / .25f) { group.alpha = t; yield return null; }
        group.alpha = 1;
        for (float t = 0; t < hold; t += Time.timeScale > 0 ? Time.unscaledDeltaTime : 0) yield return null; // (real time: it reads the same in the sped-up hollow)
        for (float t = 1; t > 0; t -= Time.unscaledDeltaTime / .5f) { group.alpha = t; yield return null; }
        group.alpha = 0;
        run = null;
    }
}
