using UnityEngine;
using UnityEngine.UI;

// The stamina bar at the bottom of the screen. It fades in while you sprint or recover and fades out
// once it's been full for a moment; it turns red while you're out of breath.
internal sealed class StaminaBar : MonoBehaviour
{
    private static readonly Color Fill = new(1f, .82f, .42f);
    private static readonly Color Tired = new(.93f, .36f, .3f);

    private WorkshopWalker walker;
    private Canvas canvas;
    private CanvasGroup group;
    private Image fill;
    private float fullFor;

    public static StaminaBar Create(WorkshopWalker walker)
    {
        var go = new GameObject("Stamina Bar", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
        var bar = go.AddComponent<StaminaBar>();
        bar.walker = walker;
        bar.Build();
        return bar;
    }

    private void Build()
    {
        canvas = GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 19; // under the tutorial/objective panel and the pause menu
        var scaler = GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1600, 900);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        group = GetComponent<CanvasGroup>();
        group.alpha = 0;
        group.interactable = group.blocksRaycasts = false;

        var frame = Img(transform, "Frame", new Color(.035f, .059f, .10f, .82f));
        frame.rectTransform.anchorMin = frame.rectTransform.anchorMax = new Vector2(.5f, 0);
        frame.rectTransform.pivot = new Vector2(.5f, 0);
        frame.rectTransform.anchoredPosition = new Vector2(0, 34);
        frame.rectTransform.sizeDelta = new Vector2(340, 18);

        var track = Img(frame.transform, "Track", new Color(.31f, .39f, .45f, .9f));
        track.rectTransform.anchorMin = Vector2.zero;
        track.rectTransform.anchorMax = Vector2.one;
        track.rectTransform.offsetMin = new Vector2(4, 4);
        track.rectTransform.offsetMax = new Vector2(-4, -4);

        fill = Img(track.transform, "Fill", Fill);
        fill.rectTransform.anchorMin = Vector2.zero;
        fill.rectTransform.anchorMax = Vector2.one;
        fill.rectTransform.pivot = new Vector2(0, .5f);
        fill.rectTransform.offsetMin = fill.rectTransform.offsetMax = Vector2.zero;
    }

    private static Image Img(Transform parent, string name, Color color)
    {
        var image = new GameObject(name, typeof(RectTransform)).AddComponent<Image>();
        image.rectTransform.SetParent(parent, false);
        image.sprite = HudSprites.Rounded();
        image.type = Image.Type.Sliced;
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private void Update()
    {
        if (walker == null) { Destroy(gameObject); return; }
        canvas.enabled = Time.timeScale != 0 && walker.isActiveAndEnabled;
        float s = walker.Stamina;
        fill.rectTransform.anchorMax = new Vector2(s, 1);
        fill.color = walker.Exhausted ? Color.Lerp(Tired, Fill, Mathf.PingPong(Time.time * 2.5f, .35f)) : Fill;
        fullFor = s >= 1 && !walker.IsSprinting ? fullFor + Time.deltaTime : 0;
        float target = fullFor > .8f ? 0 : 1;
        group.alpha = Mathf.MoveTowards(group.alpha, target, Time.deltaTime / (target > 0 ? .15f : .45f));
    }
}
