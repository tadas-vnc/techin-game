using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// A menu button's label that's too long for the button: it's clipped at the button's edge, and while the pointer is
// over the button it slides slowly to show the rest, pauses, and slides back (over and over). Off the button it
// eases back to the start. Uses unscaled time, so it works in the pause menu too.
internal sealed class MenuMarquee : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    private const float Speed = 70f;       // px per second
    private const float Rest = .8f;        // pause at each end
    private const float EndPadding = 6f;

    public Text label;
    public RectTransform clip;
    private bool hovered;
    private float clock;
    private float offset;

    public void OnPointerEnter(PointerEventData eventData) { hovered = true; clock = 0; }
    public void OnPointerExit(PointerEventData eventData) => hovered = false;

    private void OnDisable()
    {
        hovered = false;
        offset = 0;
        Apply();
    }

    private void Update()
    {
        if (label == null || clip == null) return;
        float overflow = Mathf.Max(0, label.preferredWidth - clip.rect.width + EndPadding);
        float target = 0;
        if (hovered && overflow > 0)
        {
            clock += Time.unscaledDeltaTime;
            float travel = overflow / Speed;
            float cycle = 2 * (Rest + travel);
            float t = clock % cycle;
            if (t < Rest) target = 0;
            else if (t < Rest + travel) target = (t - Rest) * Speed;
            else if (t < 2 * Rest + travel) target = overflow;
            else target = overflow - (t - 2 * Rest - travel) * Speed;
            offset = target;
        }
        else offset = Mathf.MoveTowards(offset, 0, Time.unscaledDeltaTime * Speed * 4);
        Apply();
    }

    private void Apply()
    {
        if (label == null) return;
        var p = label.rectTransform.anchoredPosition;
        label.rectTransform.anchoredPosition = new Vector2(-offset, p.y);
    }
}
