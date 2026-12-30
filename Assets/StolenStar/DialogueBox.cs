using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// A talking character's text box along the bottom of the screen: each line types out letter by letter
// with a short beep for every other letter (the same letter always gets the same note, so it sounds like a
// voice). E / Space / Enter / click finishes the line, and pressed again moves on.
internal sealed class DialogueBox : MonoBehaviour
{
    private static readonly Color Cream = new(0.985f, 0.951f, 0.87f);
    private static readonly Color Gold = new(0.93f, 0.77f, 0.47f);
    private const float LettersPerSecond = 42f;

    private Font font;
    private CanvasGroup box;
    private Text lineText, hintText;
    private AudioSource voice;
    private AudioClip blip;
    private float pitchLow, pitchStep, loudness;

    // Jumps to 1 on every letter and dies away: drive a head bob or a jaw with it.
    public float Talk { get; private set; }
    public bool Showing => box.alpha > 0;

    public static DialogueBox Create(Transform parent, Font font, string speaker, Color frame, Color edge, Color tag,
        AudioClip blip, float pitchLow, float pitchStep, float loudness)
    {
        var go = new GameObject(speaker + " dialogue", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        go.transform.SetParent(parent, false);
        var d = go.AddComponent<DialogueBox>();
        d.font = font;
        d.blip = blip;
        d.pitchLow = pitchLow;
        d.pitchStep = pitchStep;
        d.loudness = loudness;
        d.Build(go, Loc.T(speaker), frame, edge, tag);
        return d;
    }

    // A short voice blip: a waveform at `hz` that drops a little in pitch; `buzz` (0..1) mixes in a square wave
    // for a rougher, growlier voice.
    public static AudioClip MakeBlip(string name, float hz, float buzz, float length = .06f)
    {
        const int rate = 44100;
        int n = (int)(rate * length);
        var data = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)rate;
            float env = Mathf.Min(1f, t / .004f) * Mathf.Exp(-t * 45f * .06f / length);
            float f = hz * (1f - .18f * t / length);
            float ph = 2 * Mathf.PI * f * t;
            float tri = Mathf.Asin(Mathf.Sin(ph)) * (2f / Mathf.PI);
            float sq = Mathf.Sign(Mathf.Sin(ph)) * .6f + Mathf.Sign(Mathf.Sin(ph * 1.5f)) * .2f;
            data[i] = (Mathf.Lerp(tri, sq, buzz) * .55f + Mathf.Sin(ph * 2f) * .15f) * env * Mathf.Lerp(1f, .6f, buzz);
        }
        var clip = AudioClip.Create(name, n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private void Build(GameObject go, string speaker, Color frameColor, Color edgeColor, Color tagColor)
    {
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 24;
        var scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1600, 900);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

        voice = go.AddComponent<AudioSource>();
        voice.playOnAwake = false;
        voice.spatialBlend = 0;

        var b = new GameObject("Box", typeof(RectTransform), typeof(CanvasGroup));
        var brt = (RectTransform)b.transform;
        brt.SetParent(go.transform, false);
        brt.anchorMin = brt.anchorMax = new Vector2(.5f, 0);
        brt.pivot = new Vector2(.5f, 0);
        brt.anchoredPosition = new Vector2(0, 44);
        brt.sizeDelta = new Vector2(1120, 196);
        box = b.GetComponent<CanvasGroup>();
        box.alpha = 0;
        box.blocksRaycasts = false;
        var frame = Img(brt, "Frame", new Color(frameColor.r, frameColor.g, frameColor.b, .92f));
        Stretch(frame.rectTransform, 0);
        var edge = Img(frame.rectTransform, "Edge", new Color(edgeColor.r, edgeColor.g, edgeColor.b, .4f));
        Stretch(edge.rectTransform, 3);
        var inner = Img(edge.rectTransform, "Inner", new Color(frameColor.r, frameColor.g, frameColor.b, 1f));
        Stretch(inner.rectTransform, 2);

        var tag = Img(brt, "Name tag", tagColor);
        tag.rectTransform.anchorMin = tag.rectTransform.anchorMax = new Vector2(0, 1);
        tag.rectTransform.pivot = new Vector2(0, .5f);
        tag.rectTransform.anchoredPosition = new Vector2(34, 2);
        tag.rectTransform.sizeDelta = new Vector2(Mathf.Max(230, speaker.Length * 19 + 60), 46);
        var nameText = Label(tag.rectTransform, speaker, 28, Cream, TextAnchor.MiddleCenter);
        Stretch(nameText.rectTransform, 0);
        TextFit.Hug(nameText, tag.rectTransform, 60);

        lineText = Label(brt, "", 30, Cream, TextAnchor.UpperLeft);
        lineText.rectTransform.anchorMin = Vector2.zero;
        lineText.rectTransform.anchorMax = Vector2.one;
        lineText.rectTransform.offsetMin = new Vector2(44, 40);
        lineText.rectTransform.offsetMax = new Vector2(-44, -36);
        lineText.horizontalOverflow = HorizontalWrapMode.Wrap;
        lineText.verticalOverflow = VerticalWrapMode.Overflow;
        lineText.lineSpacing = 1.1f;

        hintText = Label(brt, "", 20, Gold, TextAnchor.LowerRight);
        hintText.rectTransform.anchorMin = hintText.rectTransform.anchorMax = new Vector2(1, 0);
        hintText.rectTransform.pivot = new Vector2(1, 0);
        hintText.rectTransform.anchoredPosition = new Vector2(-28, 14);
        hintText.rectTransform.sizeDelta = new Vector2(600, 30);
    }

    private static void Stretch(RectTransform rt, float inset)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(inset, inset);
        rt.offsetMax = new Vector2(-inset, -inset);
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

    private Text Label(RectTransform parent, string text, int size, Color color, TextAnchor anchor)
    {
        var t = new GameObject("Text", typeof(RectTransform)).AddComponent<Text>();
        t.rectTransform.SetParent(parent, false);
        t.font = font;
        t.fontSize = size;
        t.color = color;
        t.alignment = anchor;
        t.text = text;
        t.raycastTarget = false;
        var o = t.gameObject.AddComponent<Outline>();
        o.effectColor = new Color(0, 0, 0, .6f);
        o.effectDistance = new Vector2(1.5f, -1.5f);
        return t;
    }

    private void Beep(char c)
    {
        if (blip == null) return;
        int k = char.ToLowerInvariant(c) * 7 % 9;
        voice.pitch = pitchLow + k * pitchStep;
        voice.PlayOneShot(blip, loudness * WorkshopTitleMenu.SfxVolume);
    }

    private static bool Advance()
    {
        var k = Keyboard.current;
        var m = Mouse.current;
        return k != null && (k.eKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame || k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame)
               || m != null && m.leftButton.wasPressedThisFrame;
    }

    private IEnumerator Fade(float to, float time)
    {
        float from = box.alpha;
        for (float t = 0; t < 1; t += Time.deltaTime / time) { box.alpha = Mathf.Lerp(from, to, t); yield return null; }
        box.alpha = to;
    }

    // Types a line out. With waitForKey it then waits for E / click before returning.
    public IEnumerator Say(string line, bool waitForKey = true)
    {
        line = Loc.T(line);
        if (box.alpha < 1) yield return Fade(1, .2f);
        TextFit.Prepare(lineText, line, 30);
        hintText.text = "";
        yield return null; // (the key that opened this line doesn't also skip it)
        float shown = 0;
        int typed = 0, beeps = 0;
        while (typed < line.Length)
        {
            if (Advance()) { typed = line.Length; lineText.text = line; break; }
            shown += Time.deltaTime * LettersPerSecond;
            while (typed < Mathf.Min(line.Length, (int)shown))
            {
                char c = line[typed++];
                if (char.IsLetterOrDigit(c))
                {
                    if (beeps++ % 2 == 0) Beep(c);
                    Talk = 1;
                }
                if ((c == '.' || c == '!' || c == '?') && typed < line.Length && line[typed] == ' ') shown -= LettersPerSecond * .18f;
            }
            lineText.text = line.Substring(0, typed);
            yield return null;
        }
        if (!waitForKey) yield break;
        hintText.text = Loc.T("E / click  >");
        yield return null;
        while (!Advance())
        {
            hintText.color = new Color(Gold.r, Gold.g, Gold.b, .55f + .45f * Mathf.PingPong(Time.time * 2f, 1f));
            yield return null;
        }
        hintText.text = "";
    }

    public IEnumerator Close(float time = .25f) => Fade(0, time);

    public void Clear()
    {
        StopAllCoroutines();
        box.alpha = 0;
        lineText.text = hintText.text = "";
        Talk = 0;
    }

    private void Update() => Talk = Mathf.MoveTowards(Talk, 0, Time.deltaTime * 5f);
}
