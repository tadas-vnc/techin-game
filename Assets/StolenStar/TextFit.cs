using UnityEngine;
using UnityEngine.UI;

// Keeps text inside its box whatever language it's in. Two ways:
//   Hug    - the box grows (never below its designed width) to fit its one line of text: prompts, badges, tags;
//   Shrink - the box stays put and the text gets smaller until it fits: captions, HUD panels, signs.
// It re-fits whenever the text or the box changes. (Menu buttons slide their long labels instead: MenuMarquee.)
[DefaultExecutionOrder(1000)] // after everything that sets text, so it's right in the very frame it changes
[DisallowMultipleComponent]
internal sealed class TextFit : MonoBehaviour
{
    private const float Smallest = .55f; // of the designed size

    private Text label;
    private RectTransform box;
    private float padding, minWidth;
    private int size;
    private string fitted;
    private Vector2 fittedTo;

    // padding: everything in the box beside the text itself (icon, margins).
    public static void Hug(Text label, RectTransform box, float padding)
    {
        var fit = Attach(label);
        fit.box = box;
        fit.padding = padding;
        fit.minWidth = box.sizeDelta.x;
        label.horizontalOverflow = HorizontalWrapMode.Overflow;
    }

    public static Text Shrink(Text label)
    {
        Attach(label);
        return label;
    }

    private static TextFit Attach(Text label)
    {
        var fit = label.gameObject.AddComponent<TextFit>();
        fit.label = label;
        fit.size = label.fontSize;
        return fit;
    }

    // For text that's typed out letter by letter: sets the size the whole line will need (it doesn't jump as it types).
    public static void Prepare(Text label, string line, int size)
    {
        label.text = line;
        Fit(label, size);
        label.text = "";
    }

    private void LateUpdate()
    {
        if (label.text == fitted && label.rectTransform.rect.size == fittedTo) return;
        if (box != null) box.sizeDelta = new Vector2(Mathf.Max(minWidth, Mathf.Ceil(label.preferredWidth) + padding), box.sizeDelta.y);
        else Fit(label, size);
        fitted = label.text;
        fittedTo = label.rectTransform.rect.size;
    }

    private static void Fit(Text label, int size)
    {
        int least = Mathf.Max(1, Mathf.CeilToInt(size * Smallest));
        for (int s = size; ; s--)
        {
            label.fontSize = s;
            if (s <= least || Fits(label)) return;
        }
    }

    private static bool Fits(Text label)
    {
        var room = label.rectTransform.rect.size;
        if (string.IsNullOrEmpty(label.text) || room.x <= 0) return true;
        if (label.horizontalOverflow == HorizontalWrapMode.Overflow) return label.preferredWidth <= room.x + .5f;
        // wrapped: all its lines have to fit (a box may be a touch lower than a single line), and no word may be split
        if (label.preferredHeight > Mathf.Max(room.y, label.fontSize * 1.35f) + .5f) return false;
        var settings = label.GetGenerationSettings(Vector2.zero);
        foreach (var word in label.text.Split(' ', '\n'))
            if (word.Length > 6 && !word.Contains("<") && label.cachedTextGeneratorForLayout.GetPreferredWidth(word, settings) / label.pixelsPerUnit > room.x + .5f) return false;
        return true;
    }
}
