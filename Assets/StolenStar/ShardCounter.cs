using System.Collections;
using UnityEngine;
using UnityEngine.UI;

// Star-shard tally in the top-right corner. Hidden until the first shard is picked up; each new shard
// makes it pop and the star spin.
internal sealed class ShardCounter : MonoBehaviour
{
    private static readonly Color Gold = new(1f, .82f, .42f);
    private static readonly Color Cream = new(.97f, .94f, .86f);
    private static readonly Color Muted = new(.72f, .76f, .82f);

    private Canvas canvas;
    private RectTransform panel;
    private CanvasGroup group;
    private Image star, flash;
    private Text count;
    private int shown = -1;
    private Coroutine anim;

    public static ShardCounter Create(Font serif, Font sans)
    {
        var go = new GameObject("Shard Counter", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        var counter = go.AddComponent<ShardCounter>();
        counter.Build(serif, sans);
        GameProgress.Changed += counter.OnProgress;
        counter.Sync(false);
        return counter;
    }

    private void Build(Font serif, Font sans)
    {
        canvas = GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 21; // over the tutorial panel, under the pause menu (30)
        var scaler = GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1600, 900);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

        panel = (RectTransform)new GameObject("Panel", typeof(RectTransform)).transform;
        panel.SetParent(transform, false);
        panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(1, 1);
        panel.anchoredPosition = new Vector2(-26, -26);
        panel.sizeDelta = new Vector2(196, 72);
        group = panel.gameObject.AddComponent<CanvasGroup>();
        group.interactable = group.blocksRaycasts = false;

        var border = Img(panel, "Border", new Color(.32f, .36f, .40f, .85f), HudSprites.Rounded());
        Stretch(border.rectTransform, -1.5f);
        var surface = Img(panel, "Surface", new Color(.035f, .059f, .10f, .9f), HudSprites.Rounded());
        Stretch(surface.rectTransform, 0);
        flash = Img(panel, "Flash", new Color(Gold.r, Gold.g, Gold.b, 0), HudSprites.Rounded());
        Stretch(flash.rectTransform, 0);

        var glow = Img(panel, "Star Glow", new Color(Gold.r, Gold.g, Gold.b, .22f), HudSprites.Star());
        Place(glow.rectTransform, 38, 0, 66);
        star = Img(panel, "Star", Gold, HudSprites.Star());
        Place(star.rectTransform, 38, 0, 50);

        var label = Txt(panel, "Label", "STAR SHARDS", sans, 12, Muted);
        label.rectTransform.anchorMin = label.rectTransform.anchorMax = new Vector2(0, .5f);
        label.rectTransform.pivot = new Vector2(0, .5f);
        label.rectTransform.anchoredPosition = new Vector2(74, 15);
        label.rectTransform.sizeDelta = new Vector2(112, 16);
        count = Txt(panel, "Count", "", serif, 30, Cream);
        count.rectTransform.anchorMin = count.rectTransform.anchorMax = new Vector2(0, .5f);
        count.rectTransform.pivot = new Vector2(0, .5f);
        count.rectTransform.anchoredPosition = new Vector2(74, -8);
        count.rectTransform.sizeDelta = new Vector2(120, 36);
    }

    private static void Place(RectTransform r, float x, float y, float size)
    {
        r.anchorMin = r.anchorMax = new Vector2(0, .5f);
        r.pivot = new Vector2(.5f, .5f);
        r.anchoredPosition = new Vector2(x, y);
        r.sizeDelta = new Vector2(size, size);
    }

    private static void Stretch(RectTransform r, float inset)
    {
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.offsetMin = new Vector2(-inset, -inset);
        r.offsetMax = new Vector2(inset, inset);
    }

    private static Image Img(RectTransform parent, string name, Color color, Sprite sprite)
    {
        var image = new GameObject(name, typeof(RectTransform)).AddComponent<Image>();
        image.rectTransform.SetParent(parent, false);
        image.sprite = sprite;
        image.type = sprite == HudSprites.Rounded() ? Image.Type.Sliced : Image.Type.Simple;
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private static Text Txt(RectTransform parent, string name, string value, Font font, int size, Color color)
    {
        var text = new GameObject(name, typeof(RectTransform)).AddComponent<Text>();
        text.rectTransform.SetParent(parent, false);
        text.font = font;
        text.fontSize = size;
        text.text = Loc.T(value);
        text.color = color;
        text.alignment = TextAnchor.MiddleLeft;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false;
        return TextFit.Shrink(text);
    }

    private void OnProgress() => Sync(!GameProgress.Restoring);

    // Matches the tally to GameProgress; animate only when a shard was just picked up.
    public void Sync(bool animate)
    {
        int n = GameProgress.Shards;
        if (n == shown) return;
        bool gained = animate && shown >= 0 && n > shown;
        bool appearing = shown <= 0 && n > 0;
        shown = n;
        count.text = $"{n} / {GameProgress.ShardTotal}";
        if (anim != null) StopCoroutine(anim);
        anim = null;
        star.rectTransform.localRotation = Quaternion.identity;
        panel.localScale = Vector3.one;
        flash.color = new Color(Gold.r, Gold.g, Gold.b, 0);
        if (n <= 0) { panel.gameObject.SetActive(false); return; }
        panel.gameObject.SetActive(true);
        group.alpha = 1;
        panel.anchoredPosition = new Vector2(-26, -26);
        if (gained) anim = StartCoroutine(Celebrate(appearing));
    }

    private IEnumerator Celebrate(bool appearing)
    {
        if (appearing)
        {
            // Slide in from the right edge.
            for (float t = 0; t < 1; t += Time.unscaledDeltaTime / .4f)
            {
                float k = 1 - Mathf.Pow(1 - t, 3);
                group.alpha = k;
                panel.anchoredPosition = new Vector2(Mathf.Lerp(220, -26, k), -26);
                yield return null;
            }
            panel.anchoredPosition = new Vector2(-26, -26);
            group.alpha = 1;
        }
        for (float t = 0; t < 1; t += Time.unscaledDeltaTime / .9f)
        {
            float pop = Mathf.Sin(Mathf.Clamp01(t / .45f) * Mathf.PI);
            panel.localScale = Vector3.one * (1 + .18f * pop);
            star.rectTransform.localRotation = Quaternion.Euler(0, 0, -360f * Mathf.SmoothStep(0, 1, t));
            flash.color = new Color(Gold.r, Gold.g, Gold.b, .35f * (1 - t));
            yield return null;
        }
        panel.localScale = Vector3.one;
        star.rectTransform.localRotation = Quaternion.identity;
        flash.color = new Color(Gold.r, Gold.g, Gold.b, 0);
        anim = null;
    }

    private void Update() => canvas.enabled = Time.timeScale != 0 && !WorkshopTutorial.LetterOpen && !GrinchCave.Curtained;

    private void OnDestroy() => GameProgress.Changed -= OnProgress;
}
