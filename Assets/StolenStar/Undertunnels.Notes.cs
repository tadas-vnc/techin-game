using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// G.'s notes down in the tunnels: a sheet of paper pinned to the rock that opens full screen with E (like the coal note).
internal sealed partial class Undertunnels
{
    private static readonly Color NotePaper = new(.93f, .9f, .78f);

    private sealed class Note
    {
        public float s, side;
        public Vector3 at;
        public GameObject view;
        public CanvasGroup group;
        public RectTransform paper;
        public bool read;
    }

    private readonly List<Note> notes = new();
    private Note reading;
    private bool noteOpen;
    private AudioClip paperOpen, paperClose;

    private void BuildNotes()
    {
        paperOpen = Resources.Load<AudioClip>("Letter/LetterOpen");
        paperClose = Resources.Load<AudioClip>("Letter/LetterClose");
        AddNote(4.5f, 1, 1231, new[]
        {
            ("MY TUNNELS. Every one of them dug by me.", 62),
            ("I dug them so I could visit the workshop", 46),
            ("every winter without the elves running", 46),
            ("off screaming. Some of them did anyway.", 46),
            ("Then I was told not to come any more.", 46),
            ("So now they go nowhere. Like everything.", 46),
            ("Three more shards are down here somewhere.", 44),
            ("Mind the dark.   - G.", 58),
        });
        AddNote(GrottoFrom + 3.5f, -1, 1232, new[]
        {
            ("Shard number six is behind my ice door.", 50),
            ("Only light opens it. And down here", 46),
            ("there's only the one light, isn't there?", 46),
            ("Bend it, bounce it, turn my mirrors round.", 46),
            ("Or just stand there in the dark. Your choice.", 44),
            ("   - G.", 58),
        });
        AddNote(StationFrom + 1.2f, 1, 1233, new[]
        {
            ("G.'S EXPRESS.  Every winter I rode it", 50),
            ("all the way to the workshop and back.", 46),
            ("Fifty years the rails have been rusting.", 46),
            ("Bits of it are missing. Bits fell in the dark.", 44),
            ("SPACE to jump the gaps. A and D for the points.", 44),
            ("Keep your head DOWN under the beams.", 46),
            ("Last stop: my mountain.   - G.", 56),
        });
    }

    private void AddNote(float s, float side, int seed, (string line, int size)[] lines)
    {
        // The rock's lumpy, so the note goes on a board standing just clear of the lumps, flat against the wall's slope.
        var at = FlatWall(ref s, side, 1.5f, .66f, .78f, out var normal, out float bumps);
        var n = new Note { s = s, side = side, at = at };
        var sheet = new GameObject("G.'s note").transform;
        sheet.SetParent(transform, false);
        sheet.SetPositionAndRotation(at, Quaternion.LookRotation(normal, Vector3.up) * Quaternion.Euler(0, 0, side * 3f));
        float thick = bumps + .14f;
        StageKit.Part(PrimitiveType.Cube, sheet, "Note board", new Vector3(0, 0, -thick / 2), new Vector3(.66f, .78f, thick), Paint("Note board", new Color(.36f, .23f, .13f)));
        StageKit.Part(PrimitiveType.Cube, sheet, "Note paper", new Vector3(0, 0, .006f), new Vector3(.5f, .62f, .012f), Paint("Note paper", NotePaper, .4f));
        StageKit.Part(PrimitiveType.Cube, sheet, "Note pin", new Vector3(0, .27f, .02f), Vector3.one * .04f, Paint("Pin", new Color(.75f, .15f, .12f)));
        // a few green squiggles on it, so it reads as writing from a distance
        var ink = Paint("Note ink", GrinchHandwriting.Green, .4f);
        for (int i = 0; i < 6; i++)
            StageKit.Part(PrimitiveType.Cube, sheet, "Note scrawl", new Vector3(0, .18f - i * .075f, .014f), new Vector3(.36f - (i == 5 ? .2f : 0), .012f, .004f), ink, new Vector3(0, 0, (i * 7) % 5 - 2));
        BuildNoteView(n, seed, lines);
        notes.Add(n);
    }

    private void RestoreNotes()
    {
        reading = null;
        noteOpen = false;
        foreach (var n in notes) n.view.SetActive(false);
    }

    // The flattest bit of wall for something w x h, within a metre or so of s: the middle of it, standing just clear of
    // its highest lump, which way it faces, and how deep the lumps go.
    private static Vector3 FlatWall(ref float s, float side, float v, float w, float h, out Vector3 normal, out float bumps)
    {
        Physics.SyncTransforms();
        var best = At(s, HalfWidth(s) * side, v);
        normal = -Right(s) * side;
        bumps = float.PositiveInfinity;
        float bestS = s;
        var pts = new List<Vector3>();
        for (float o = -1.25f; o <= 1.25f; o += .25f)
        {
            float at = s + o;
            var dir = Right(at) * side;
            var along = Forward(at);
            var middle = At(at, 0, v);
            pts.Clear();
            Vector3 n = Vector3.zero, sum = Vector3.zero;
            for (int i = -3; i <= 3; i++)
                for (int j = -3; j <= 3; j++)
                {
                    var from = middle + along * (i * w / 6f) + Vector3.up * (j * h / 6f);
                    foreach (var hit in Physics.RaycastAll(from, dir, HalfWidth(at) + 4f, ~0, QueryTriggerInteraction.Ignore))
                        if (hit.collider.name.StartsWith("Tunnel rock")) { pts.Add(hit.point); n += hit.normal; sum += hit.point; break; }
                }
            if (pts.Count < 49) continue;
            n.Normalize();
            sum /= pts.Count;
            float low = float.PositiveInfinity, high = float.NegativeInfinity;
            foreach (var p in pts) { float d = Vector3.Dot(p - sum, n); low = Mathf.Min(low, d); high = Mathf.Max(high, d); }
            if (high - low >= bumps) continue;
            bumps = high - low;
            normal = n;
            best = sum + n * (high + .02f);
            bestS = at;
        }
        if (float.IsInfinity(bumps)) bumps = .2f;
        s = bestS;
        return best;
    }

    private void BuildNoteView(Note n, int seed, (string line, int size)[] lines)
    {
        var view = new GameObject("Tunnel note", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
        view.transform.SetParent(transform, false);
        var canvas = view.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 45;
        var scaler = view.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = .5f;
        n.group = view.GetComponent<CanvasGroup>();
        var dim = new GameObject("Dim", typeof(RectTransform)).AddComponent<Image>();
        dim.rectTransform.SetParent(view.transform, false);
        dim.rectTransform.anchorMin = Vector2.zero;
        dim.rectTransform.anchorMax = Vector2.one;
        dim.rectTransform.offsetMin = dim.rectTransform.offsetMax = Vector2.zero;
        dim.color = new Color(.02f, .03f, .02f, .62f);
        dim.raycastTarget = false;
        var paper = new GameObject("Paper", typeof(RectTransform)).AddComponent<Image>();
        n.paper = paper.rectTransform;
        n.paper.SetParent(view.transform, false);
        float height = 120 + lines.Length * 80;
        n.paper.sizeDelta = new Vector2(1060, height);
        n.paper.anchoredPosition = new Vector2(0, 24);
        n.paper.localRotation = Quaternion.Euler(0, 0, (seed % 3 - 1) * 1.4f);
        paper.sprite = HudSprites.Rounded();
        paper.type = Image.Type.Sliced;
        paper.color = NotePaper;
        paper.raycastTarget = false;
        var edge = paper.gameObject.AddComponent<Outline>();
        edge.effectColor = new Color(.45f, .36f, .2f, .9f);
        edge.effectDistance = new Vector2(3, -3);
        var hand = GrinchHandwriting.Font(font);
        var rng = new System.Random(seed);
        float y = 20;
        for (int i = 0; i < lines.Length; i++)
        {
            bool last = i == lines.Length - 1;
            float shift = last ? 150 : (float)(rng.NextDouble() * 20 - 10);
            GrinchHandwriting.Line(n.paper, hand, lines[i].line, y, lines[i].size, shift, rng);
            y += i == 0 ? 92 : 64 + (last ? 20 : 0);
        }
        var hint = new GameObject("Close hint", typeof(RectTransform)).AddComponent<Text>();
        hint.rectTransform.SetParent(view.transform, false);
        hint.rectTransform.anchorMin = hint.rectTransform.anchorMax = new Vector2(.5f, 0);
        hint.rectTransform.sizeDelta = new Vector2(600, 40);
        hint.rectTransform.anchoredPosition = new Vector2(0, 52);
        hint.font = font;
        hint.text = Loc.T("E  /  Esc   close");
        hint.fontSize = 22;
        hint.color = new Color(.85f, .88f, .8f, .85f);
        hint.alignment = TextAnchor.MiddleCenter;
        hint.raycastTarget = false;
        n.view = view;
        view.SetActive(false);
    }

    // Offers "Read G.'s note" when one's close by; E opens it.
    private bool NoteUpdate(float s, float u)
    {
        if (walker == null) return false;
        foreach (var n in notes)
        {
            var d = walker.transform.position - n.at;
            d.y = 0;
            if (d.magnitude > 2.2f) continue;
            tutorial?.OfferPrompt("Read G.'s note");
            if (Keyboard.current?.eKey.wasPressedThisFrame == true) scene = StartCoroutine(ReadNote(n));
            return true;
        }
        return false;
    }

    private IEnumerator ReadNote(Note n)
    {
        Busy = true;
        walker.enabled = false;
        if (paperOpen != null) AudioSource.PlayClipAtPoint(paperOpen, walker.transform.position, .7f * WorkshopTitleMenu.SfxVolume);
        n.view.SetActive(true);
        yield return FadeNote(n, true);
        yield return null;
        while (Keyboard.current != null && !Keyboard.current.eKey.wasPressedThisFrame && !Keyboard.current.escapeKey.wasPressedThisFrame) yield return null;
        if (paperClose != null) AudioSource.PlayClipAtPoint(paperClose, walker.transform.position, .7f * WorkshopTitleMenu.SfxVolume);
        yield return FadeNote(n, false);
        n.view.SetActive(false);
        n.read = true;
        yield return null; // (this frame's Esc isn't also the pause menu's)
        walker.enabled = true;
        Busy = false;
        scene = null;
    }

    private static IEnumerator FadeNote(Note n, bool open)
    {
        for (float t = 0; t < 1; t += Time.unscaledDeltaTime / .25f)
        {
            float k = Mathf.SmoothStep(0, 1, open ? t : 1 - t);
            n.group.alpha = k;
            n.paper.localScale = Vector3.one * Mathf.Lerp(.9f, 1f, k);
            yield return null;
        }
        n.group.alpha = open ? 1 : 0;
        n.paper.localScale = Vector3.one;
    }
}
