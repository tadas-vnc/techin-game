using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

// The quick night-blue wipe used when a mishap sends the player back to a checkpoint:
// it sweeps in from the left, holds with a short message, then slides off to the right.
internal sealed class ScreenWipe : MonoBehaviour
{
    private static readonly Color Night = new(.035f, .059f, .10f, 1f);
    private static readonly Color Cream = new(0.985f, 0.951f, 0.87f);
    private static readonly Color Gold = new(.93f, .77f, .47f);

    private RectTransform wipe;
    private Image wipeImage;
    private CanvasGroup text;
    private Text title, subtitle;

    public static ScreenWipe Create(Transform parent, Font font)
    {
        var canvasGo = new GameObject("Screen Wipe", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        canvasGo.transform.SetParent(parent, false);
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 35;
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1600, 900);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        var w = canvasGo.AddComponent<ScreenWipe>();
        w.Build(font);
        return w;
    }

    private void Build(Font font)
    {
        wipe = (RectTransform)new GameObject("Wipe", typeof(RectTransform), typeof(Image)).transform;
        wipe.SetParent(transform, false);
        wipeImage = wipe.GetComponent<Image>();
        wipeImage.color = Night;
        wipeImage.raycastTarget = false;
        wipe.offsetMin = wipe.offsetMax = Vector2.zero;
        Set(0, 0);

        var textRect = (RectTransform)new GameObject("Message", typeof(RectTransform), typeof(CanvasGroup)).transform;
        textRect.SetParent(transform, false);
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = textRect.offsetMax = Vector2.zero;
        text = textRect.GetComponent<CanvasGroup>();
        text.alpha = 0;
        text.blocksRaycasts = false;
        title = new GameObject("Title", typeof(RectTransform)).AddComponent<Text>();
        title.rectTransform.SetParent(textRect, false);
        title.rectTransform.sizeDelta = new Vector2(1400, 110);
        title.rectTransform.anchoredPosition = new Vector2(0, 26);
        title.font = font;
        title.fontSize = 64;
        title.color = Cream;
        title.alignment = TextAnchor.MiddleCenter;
        TextFit.Shrink(title);
        subtitle = new GameObject("Subtitle", typeof(RectTransform)).AddComponent<Text>();
        subtitle.rectTransform.SetParent(textRect, false);
        subtitle.rectTransform.sizeDelta = new Vector2(1400, 50);
        subtitle.rectTransform.anchoredPosition = new Vector2(0, -42);
        subtitle.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        subtitle.fontSize = 24;
        subtitle.color = Gold;
        subtitle.alignment = TextAnchor.MiddleCenter;
        TextFit.Shrink(subtitle);
    }

    // The wipe covers the screen between x = from and x = to (0..1 of the width).
    private void Set(float from, float to)
    {
        wipe.anchorMin = new Vector2(from, 0);
        wipe.anchorMax = new Vector2(to, 1);
        wipe.gameObject.SetActive(to > from);
    }

    // during(t) runs every frame while the wipe sweeps in (t 0..1); covered() runs once the screen is hidden.
    public IEnumerator Run(string heading, string detail, Color tint, Action<float> during, Action covered,
        float coverTime = .28f, float hold = .55f, float revealTime = .3f)
    {
        title.text = Loc.T(heading);
        subtitle.text = Loc.T(detail);
        wipeImage.color = tint.a > 0 ? tint : Night;
        for (float t = 0; t < 1; t += Time.unscaledDeltaTime / coverTime)
        {
            during?.Invoke(t);
            Set(0, t * t);
            text.alpha = Mathf.Clamp01((t - .5f) * 2);
            yield return null;
        }
        during?.Invoke(1);
        Set(0, 1);
        text.alpha = 1;
        covered?.Invoke();
        yield return new WaitForSecondsRealtime(hold);

        for (float t = 0; t < 1; t += Time.unscaledDeltaTime / revealTime)
        {
            Set(1 - (1 - t) * (1 - t), 1);
            text.alpha = 1 - Mathf.Clamp01(t * 2.5f);
            yield return null;
        }
        Set(0, 0);
        text.alpha = 0;
    }
}
