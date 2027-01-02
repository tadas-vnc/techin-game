using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// First-steps tutorial shown at the top of the screen after a new game starts:
// move (WASD) -> look (mouse) -> jump (Space) -> walk to G.'s note on the Dispatch door and press E.
// The letter (with the Grinch's map) can be read with E at any time afterwards too.
internal sealed class WorkshopTutorial : MonoBehaviour
{
    private const float ReadRange = 2.6f;
    private const string NoteName = "G - pinned note";

    private static readonly Color Cream = new(0.985f, 0.951f, 0.87f);
    private static readonly Color Muted = new(0.75f, 0.825f, 0.86f);
    private static readonly Color Gold = new(0.93f, 0.77f, 0.47f);
    private static readonly Color KeyIdle = new(0.16f, 0.24f, 0.32f, 0.95f);
    private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

    public static bool LetterOpen { get; private set; }
    // The "E  do this" prompt while it's showing (on a touch screen it can be tapped), or null.
    public static RectTransform Prompt { get; private set; }

    // Once the tutorial is done, the top panel shows whatever objective this supplies
    // (label, text, progress 0..1 or negative for no bar).
    public System.Func<(string label, string text, float progress)> Objective;
    public bool Finished => step == Step.Done;
    private bool objectiveReady;
    private string shownObjective;

    // Other systems offer the E prompt / guide marker each frame; LateUpdate shows whichever was offered.
    private string offeredPrompt;
    private bool markerOffered;
    private Vector3 markerTarget;
    private string markerName;
    private Text promptLabel;
    private Image progressTrack;

    public void OfferPrompt(string label) => offeredPrompt = label;

    public void OfferMarker(Vector3 target, string name)
    {
        markerOffered = true;
        markerTarget = target;
        markerName = name;
    }

    private enum Step { Move, Look, Jump, Sprint, FindLetter, Done }

    private WorkshopWalker walker;
    private CharacterController body;
    private Camera eyes;
    private Font serif, sans;
    private Sprite rounded;
    private Renderer note;
    private MaterialPropertyBlock noteGlow;
    private Vector3 noteCenter;

    private Step step;
    private float progress, shownProgress;
    private Vector3 lastPosition;
    private int jumps;
    private bool advancing;

    private Canvas canvas;
    private CanvasGroup panelGroup;
    private RectTransform panel;
    private Text stepLabel, instruction;
    private RectTransform keyRow;
    private readonly System.Collections.Generic.List<(Image cap, Key key)> caps = new();
    private Image progressFill;
    private RectTransform marker;
    private Image markerIcon, markerArrow;
    private Text markerLabel;
    private RectTransform prompt;
    private Text capText;
    private Image capHand;
    private GameObject letterView;
    private CanvasGroup letterGroup;
    private RectTransform letterPaper;
    private AudioSource paperSound;
    private AudioClip paperOpen, paperClose;
    private bool letterClosing;
    private const float PaperVolume = .7f;

    public static WorkshopTutorial Begin(WorkshopWalker walker, Camera eyes, Font serif, Font sans, bool firstTime)
    {
        var tutorial = new GameObject("Workshop Tutorial").AddComponent<WorkshopTutorial>();
        tutorial.walker = walker;
        tutorial.body = walker.GetComponent<CharacterController>();
        tutorial.eyes = eyes;
        tutorial.serif = serif;
        tutorial.sans = sans;
        tutorial.Build(firstTime);
        return tutorial;
    }

    private void Build(bool firstTime)
    {
        rounded = CreateRoundedSprite();
        noteGlow = new MaterialPropertyBlock();
        var noteObject = GameObject.Find(NoteName);
        if (noteObject != null && noteObject.TryGetComponent(out note))
            noteCenter = note.bounds.center;

        var root = new GameObject("Tutorial Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        root.transform.SetParent(transform, false);
        canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 20; // under the pause menu (30)
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1600, 900);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        var rootRect = (RectTransform)root.transform;

        BuildMarker(rootRect);
        BuildPrompt(rootRect);
        BuildPanel(rootRect);
        BuildLetter(rootRect);

        lastPosition = walker.transform.position;
        if (firstTime) SetStep(Step.Move);
        else
        {
            step = Step.Done;
            objectiveReady = true;
            panel.gameObject.SetActive(false); // the objective pops in once the quest provides it
        }
    }

    public void RefreshObjective()
    {
        if (!Finished || Objective == null) return;
        var (label, text, value) = Objective();
        instruction.text = Loc.T(text);
        if (!objectiveReady) return; // still showing "TUTORIAL COMPLETE"
        stepLabel.text = Loc.T(label);
        progressTrack.gameObject.SetActive(value >= 0);
        progress = Mathf.Max(0, value);
        string key = label + "|" + text;
        if (key == shownObjective) return;
        bool first = shownObjective == null;
        shownObjective = key;
        if (first) shownProgress = progress;
        StartCoroutine(Pop(panel));
    }

    // The player got ahead of the tutorial (e.g. mended the key and opened the gate without reading G.'s note):
    // drop the remaining steps and go straight to the quest's objective. The note can still be read with E.
    public void Skip()
    {
        if (Finished) return;
        StopAllCoroutines(); // a pending Advance() would step past Done
        advancing = false;
        step = Step.Done;
        objectiveReady = true;
        shownObjective = null;
        instruction.color = Cream;
        foreach (Transform child in keyRow) Destroy(child.gameObject);
        caps.Clear();
        instruction.rectTransform.sizeDelta = new Vector2(672, 40);
        RefreshObjective();
    }

    private IEnumerator HandToObjective()
    {
        yield return new WaitForSeconds(3.5f);
        objectiveReady = true;
        RefreshObjective();
    }

    // ---------- top panel ----------

    private void BuildPanel(RectTransform root)
    {
        panel = Rect(root, "Tutorial Panel", new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -26), new Vector2(720, 132));
        panelGroup = panel.gameObject.AddComponent<CanvasGroup>();
        var border = Img(panel, "Border", new Color(.32f, .36f, .40f, .85f));
        Stretch(border.rectTransform, -1.5f);
        var surface = Img(panel, "Surface", new Color(.035f, .059f, .10f, .9f));
        Stretch(surface.rectTransform, 0);

        stepLabel = Txt(panel, "Step", "", sans, 15, Gold, TextAnchor.UpperLeft);
        Place(stepLabel.rectTransform, 24, 14, 300, 20);
        instruction = Txt(panel, "Instruction", "", serif, 30, Cream, TextAnchor.UpperLeft);
        Place(instruction.rectTransform, 24, 40, 470, 40);

        keyRow = Rect(panel, "Keys", new Vector2(1, 1), new Vector2(1, 1), new Vector2(-24, -30), new Vector2(210, 46));
        keyRow.pivot = new Vector2(1, 1);

        TextFit.Shrink(instruction);

        var track = progressTrack = Img(panel, "Progress Track", new Color(.31f, .39f, .45f, .9f));
        Place(track.rectTransform, 24, 98, 672, 12);
        progressFill = Img(track.rectTransform, "Progress Fill", Gold);
        progressFill.rectTransform.anchorMin = Vector2.zero;
        progressFill.rectTransform.anchorMax = new Vector2(0, 1);
        progressFill.rectTransform.pivot = new Vector2(0, .5f);
        progressFill.rectTransform.offsetMin = progressFill.rectTransform.offsetMax = Vector2.zero;
    }

    private void SetStep(Step next)
    {
        step = next;
        progress = shownProgress = 0;
        jumps = 0;
        foreach (Transform child in keyRow) Destroy(child.gameObject);
        caps.Clear();
        int index = (int)next + 1;
        stepLabel.text = Loc.T(next == Step.Done ? "TUTORIAL COMPLETE" : $"TUTORIAL  ·  {index} / 5");
        switch (next)
        {
            case Step.Move:
                instruction.text = Loc.T("Use W A S D to move");
                if (TouchControls.On) break;
                AddCap("W", Key.W, 44); AddCap("A", Key.A, 44); AddCap("S", Key.S, 44); AddCap("D", Key.D, 44);
                break;
            case Step.Look:
                instruction.text = Loc.T("Move the mouse to look around");
                if (!TouchControls.On) AddCap("MOUSE", Key.None, 96);
                break;
            case Step.Jump:
                instruction.text = Loc.T("Press Space to jump");
                if (!TouchControls.On) AddCap("SPACE", Key.Space, 150);
                break;
            case Step.Sprint:
                instruction.text = Loc.T("Hold Shift while moving to sprint");
                if (TouchControls.On) break;
                AddCap("SHIFT", Key.LeftShift, 96); AddCap("W", Key.W, 44);
                break;
            case Step.FindLetter:
                instruction.text = Loc.T("Read the note pinned to the door");
                if (!TouchControls.On) AddCap("E", Key.E, 44);
                break;
            case Step.Done:
                instruction.text = Loc.T(Objective != null ? Objective().text : "Go through the gate to find the first shard");
                progress = shownProgress = 1;
                progressTrack.gameObject.SetActive(false);
                StartCoroutine(HandToObjective());
                break;
        }
        // Without key caps the instruction can use the whole panel width.
        instruction.rectTransform.sizeDelta = new Vector2(caps.Count > 0 ? 470 : 672, 40);
        progressFill.rectTransform.anchorMax = new Vector2(shownProgress, 1);
        StartCoroutine(Pop(panel));
    }

    private void AddCap(string label, Key key, float width)
    {
        var cap = Img(keyRow, label, KeyIdle);
        var rect = cap.rectTransform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1, 1);
        rect.sizeDelta = new Vector2(width, 44);
        // New caps go in at the right edge and push earlier ones left, keeping W A S D in reading order.
        foreach (var (c, _) in caps) c.rectTransform.anchoredPosition -= new Vector2(width + 8, 0);
        rect.anchoredPosition = Vector2.zero;
        var text = Txt(rect, "Label", label, sans, label.Length > 1 ? 15 : 20, Cream, TextAnchor.MiddleCenter);
        Stretch(text.rectTransform, 0);
        TextFit.Shrink(text);
        caps.Add((cap, key));
    }

    // ---------- guidance marker + prompt ----------

    private void BuildMarker(RectTransform root)
    {
        marker = Rect(root, "Letter Marker", Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(120, 90));
        marker.pivot = new Vector2(.5f, 0);
        markerIcon = Img(marker, "Diamond", Gold);
        markerIcon.rectTransform.anchorMin = markerIcon.rectTransform.anchorMax = new Vector2(.5f, 0);
        markerIcon.rectTransform.sizeDelta = new Vector2(22, 22);
        markerIcon.rectTransform.anchoredPosition = new Vector2(0, 14);
        markerIcon.rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
        var pill = Img(marker, "Label Backing", new Color(.035f, .059f, .10f, .82f));
        pill.rectTransform.anchorMin = pill.rectTransform.anchorMax = new Vector2(.5f, 0);
        pill.rectTransform.sizeDelta = new Vector2(128, 28);
        pill.rectTransform.anchoredPosition = new Vector2(0, 62);
        markerLabel = Txt(pill.rectTransform, "Distance", "", sans, 17, Cream, TextAnchor.MiddleCenter);
        Stretch(markerLabel.rectTransform, 0);
        TextFit.Hug(markerLabel, pill.rectTransform, 24);
        markerArrow = Img(marker, "Arrow", Gold);
        markerArrow.sprite = CreateArrowSprite();
        markerArrow.type = Image.Type.Simple;
        markerArrow.rectTransform.anchorMin = markerArrow.rectTransform.anchorMax = new Vector2(.5f, 0);
        markerArrow.rectTransform.sizeDelta = new Vector2(30, 30);
        markerArrow.rectTransform.anchoredPosition = new Vector2(0, 14);
        marker.gameObject.SetActive(false);
    }

    private void BuildPrompt(RectTransform root)
    {
        prompt = Rect(root, "Read Prompt", new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 150), new Vector2(330, 56));
        var bg = Img(prompt, "Surface", new Color(.035f, .059f, .10f, .88f));
        Stretch(bg.rectTransform, 0);
        var cap = Img(prompt, "E", Gold);
        Place(cap.rectTransform, 10, 8, 40, 40);
        capText = Txt(cap.rectTransform, "Label", "E", sans, 22, new Color(.10f, .14f, .17f), TextAnchor.MiddleCenter);
        Stretch(capText.rectTransform, 0);
        capHand = Img(cap.rectTransform, "Hand", new Color(.10f, .14f, .17f));
        capHand.sprite = TouchControls.Hand();
        capHand.type = Image.Type.Simple;
        Stretch(capHand.rectTransform, -5);
        var label = promptLabel = Txt(prompt, "Label", "Read the letter", serif, 26, Cream, TextAnchor.MiddleLeft);
        Place(label.rectTransform, 64, 0, 260, 56);
        TextFit.Hug(label, prompt, 64 + 22);
        prompt.gameObject.SetActive(false);
    }

    // ---------- the letter ----------

    private void BuildLetter(RectTransform root)
    {
        letterView = new GameObject("Letter View", typeof(RectTransform));
        var rect = (RectTransform)letterView.transform;
        rect.SetParent(root, false);
        Stretch(rect, 0);
        var letterCanvas = letterView.AddComponent<Canvas>();
        letterCanvas.overrideSorting = true;
        letterCanvas.sortingOrder = 25;
        letterGroup = letterView.AddComponent<CanvasGroup>();
        var dim = Img(rect, "Dim", new Color(.02f, .03f, .06f, .78f));
        dim.sprite = null;
        Stretch(dim.rectTransform, 0);

        var texture = Resources.Load<Texture2D>(Loc.Lithuanian ? "GrinchLetter_lt" : "GrinchLetter");
        letterPaper = Rect(rect, "Letter", new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(0, 18), new Vector2(1440, 900));
        var paper = letterPaper.gameObject.AddComponent<RawImage>();
        paper.texture = texture;
        paper.raycastTarget = false;
        var fit = letterPaper.gameObject.AddComponent<AspectRatioFitter>();
        fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        fit.aspectRatio = texture != null ? (float)texture.width / texture.height : 1.6f;
        letterPaper.anchorMin = new Vector2(.04f, .09f);
        letterPaper.anchorMax = new Vector2(.96f, .97f);
        letterPaper.sizeDelta = Vector2.zero;
        letterPaper.anchoredPosition = Vector2.zero;

        var hint = Txt(rect, "Close Hint", "E  /  Esc   close", sans, 19, Muted, TextAnchor.MiddleCenter);
        hint.rectTransform.anchorMin = new Vector2(.5f, 0);
        hint.rectTransform.anchorMax = new Vector2(.5f, 0);
        hint.rectTransform.sizeDelta = new Vector2(400, 30);
        hint.rectTransform.anchoredPosition = new Vector2(0, 34);
        letterView.SetActive(false);

        paperOpen = Resources.Load<AudioClip>("Letter/LetterOpen");
        paperClose = Resources.Load<AudioClip>("Letter/LetterClose");
        paperSound = gameObject.AddComponent<AudioSource>();
        paperSound.playOnAwake = false;
        paperSound.spatialBlend = 0;
        paperSound.ignoreListenerPause = true;
    }

    private void PlayPaper(AudioClip clip)
    {
        if (clip != null) paperSound.PlayOneShot(clip, PaperVolume * WorkshopTitleMenu.SfxVolume);
    }

    private void OpenLetter()
    {
        LetterOpen = true;
        PlayPaper(paperOpen);
        walker.SetControl(false);
        letterView.SetActive(true);
        prompt.gameObject.SetActive(false);
        marker.gameObject.SetActive(false);
        StartCoroutine(FadeLetter(true));
        if (step == Step.FindLetter) { progress = 1; }
    }

    private void CloseLetter()
    {
        if (letterClosing) return;
        letterClosing = true;
        PlayPaper(paperClose);
        StartCoroutine(FadeLetter(false));
    }

    private IEnumerator FadeLetter(bool open)
    {
        float t = 0;
        while (t < 1)
        {
            t += Time.unscaledDeltaTime / .22f;
            float k = Mathf.SmoothStep(0, 1, open ? t : 1 - t);
            letterGroup.alpha = k;
            letterPaper.localScale = Vector3.one * Mathf.Lerp(.94f, 1f, k);
            yield return null;
        }
        if (!open)
        {
            letterView.SetActive(false);
            yield return null; // let this frame's Esc pass before the pause menu listens again
            LetterOpen = false;
            letterClosing = false;
            if (Time.timeScale > 0) walker.SetControl(true);
            if (step == Step.FindLetter) StartCoroutine(Advance());
        }
    }

    // ---------- update ----------

    private void Update()
    {
        var keys = Keyboard.current;
        bool paused = Time.timeScale == 0;
        canvas.enabled = (!paused || LetterOpen) && !GrinchCave.Curtained;
        if (paused || keys == null) return;

        if (LetterOpen)
        {
            if (keys.eKey.wasPressedThisFrame || keys.escapeKey.wasPressedThisFrame) CloseLetter();
            return;
        }

        bool control = walker != null && walker.enabled;
        TrackStep(keys, control);
        foreach (var (cap, key) in caps)
            cap.color = key != Key.None && keys[key].isPressed ? Gold : KeyIdle;

        shownProgress = Mathf.MoveTowards(shownProgress, progress, Time.deltaTime * 1.8f);
        progressFill.rectTransform.anchorMax = new Vector2(shownProgress, 1);
        if (!advancing && step < Step.FindLetter && shownProgress >= 1f) StartCoroutine(Advance());

        UpdateNote(keys, control);
        lastPosition = walker.transform.position;
    }

    private void TrackStep(Keyboard keys, bool control)
    {
        if (!control || advancing) return;
        switch (step)
        {
            case Step.Move:
                bool moving = keys.wKey.isPressed || keys.aKey.isPressed || keys.sKey.isPressed || keys.dKey.isPressed;
                Vector3 delta = walker.transform.position - lastPosition;
                delta.y = 0;
                if (moving) progress = Mathf.Min(1, progress + delta.magnitude / 5f);
                break;
            case Step.Look:
                var mouse = Mouse.current;
                if (mouse != null) progress = Mathf.Min(1, progress + mouse.delta.ReadValue().magnitude / 900f);
                break;
            case Step.Jump:
                // Use last frame's grounded state: if the walker already ran this frame it has
                // left the ground, and isGrounded would read false for the very jump we're counting.
                if (keys.spaceKey.wasPressedThisFrame && groundedLastFrame)
                {
                    jumps++;
                    progress = Mathf.Min(1, jumps / 2f);
                }
                break;
            case Step.Sprint:
                // Sprint a few metres; the stamina bar shows up at the bottom while you do.
                Vector3 run = walker.transform.position - lastPosition;
                run.y = 0;
                if (walker.IsSprinting) progress = Mathf.Min(1, progress + run.magnitude / 8f);
                break;
        }
    }

    private void UpdateNote(Keyboard keys, bool control)
    {
        if (note == null) return;
        bool guiding = step == Step.FindLetter;
        Vector3 eye = eyes.transform.position;
        Vector3 toNote = noteCenter - eye;
        float distance = toNote.magnitude;
        bool facing = Vector3.Dot(eyes.transform.forward, toNote.normalized) > .55f;
        bool inReach = control && distance < ReadRange && facing;

        if (guiding && !advancing)
        {
            if (startDistance < 0) startDistance = Mathf.Max(distance, ReadRange + .01f);
            progress = Mathf.Max(progress, Mathf.Clamp01(.9f * (startDistance - distance) / (startDistance - ReadRange)));
        }

        // Soft gold pulse on the note itself while it still needs reading.
        float glow = guiding ? .18f + .14f * Mathf.Sin(Time.time * 3.2f) : 0;
        note.GetPropertyBlock(noteGlow);
        noteGlow.SetColor(EmissionColor, new Color(1f, .78f, .35f) * glow);
        note.SetPropertyBlock(noteGlow);

        if (inReach)
        {
            OfferPrompt("Read the letter");
            if (keys.eKey.wasPressedThisFrame) { OpenLetter(); return; }
        }

        if (guiding && control && !inReach) OfferMarker(noteCenter + Vector3.up * .45f, "Letter");
    }

    private float startDistance = -1;
    private bool groundedLastFrame = true;

    private void LateUpdate()
    {
        if (body != null) groundedLastFrame = body.isGrounded;

        bool show = !LetterOpen && Time.timeScale > 0;
        prompt.gameObject.SetActive(show && offeredPrompt != null);
        if (offeredPrompt != null) promptLabel.text = Loc.T(offeredPrompt);
        Prompt = prompt.gameObject.activeSelf ? prompt : null;
        capText.enabled = !TouchControls.On;
        capHand.enabled = TouchControls.On;
        marker.gameObject.SetActive(show && markerOffered);
        if (show && markerOffered) PlaceMarker();
        offeredPrompt = null;
        markerOffered = false;
    }

    private void PlaceMarker()
    {
        var scale = ((RectTransform)canvas.transform).localScale.x;
        Vector3 target = markerTarget;
        float distance = Vector3.Distance(eyes.transform.position, target);
        Vector3 screen = eyes.WorldToScreenPoint(target);
        bool behind = screen.z < 0;
        Vector2 size = new(Screen.width, Screen.height);
        Vector2 p = screen;
        const float margin = 70;
        bool offscreen = behind || p.x < margin || p.x > size.x - margin || p.y < margin || p.y > size.y - margin * 1.6f;
        if (offscreen)
        {
            Vector2 center = size * .5f;
            // Direction in the camera's own frame stays correct even when the note is behind us.
            Vector3 local = eyes.transform.InverseTransformPoint(target);
            Vector2 dir = new(local.x, local.y);
            if (behind) dir.y = Mathf.Min(dir.y, 0);           // behind: point to the side or down, never up
            if (dir.sqrMagnitude < 1e-4f) dir = Vector2.down;
            dir.Normalize();
            float sx = (size.x * .5f - margin) / Mathf.Max(Mathf.Abs(dir.x), 1e-4f);
            float sy = (size.y * .5f - margin * 1.6f) / Mathf.Max(Mathf.Abs(dir.y), 1e-4f);
            p = center + dir * Mathf.Min(sx, sy);
            markerArrow.rectTransform.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90);
        }
        markerArrow.enabled = offscreen;
        markerIcon.enabled = !offscreen;
        float bob = offscreen ? 0 : Mathf.Sin(Time.time * 2.6f) * 5f;
        marker.anchoredPosition = p / scale + new Vector2(0, bob);
        markerLabel.text = $"{Loc.T(markerName)}  ·  {Mathf.Max(1, Mathf.RoundToInt(distance))} m";
    }

    private IEnumerator Advance()
    {
        advancing = true;
        progress = shownProgress = 1;
        progressFill.rectTransform.anchorMax = Vector2.one;
        instruction.color = Gold;
        yield return new WaitForSeconds(.75f);
        instruction.color = Cream;
        SetStep(step + 1);
        advancing = false;
    }

    private IEnumerator Pop(RectTransform target)
    {
        float t = 0;
        panel.gameObject.SetActive(true);
        while (t < 1)
        {
            t += Time.unscaledDeltaTime / .28f;
            float k = Mathf.SmoothStep(0, 1, t);
            panelGroup.alpha = k;
            target.anchoredPosition = new Vector2(0, Mathf.Lerp(0, -26, k));
            yield return null;
        }
    }

    private void OnDestroy()
    {
        LetterOpen = false;
        Prompt = null;
        if (note != null) note.SetPropertyBlock(null);
    }

    // ---------- small UI helpers ----------

    private static RectTransform Rect(RectTransform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 position, Vector2 size)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.pivot = new Vector2(.5f, 1);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        return rect;
    }

    private static void Place(RectTransform rect, float x, float y, float w, float h)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(w, h);
    }

    private static void Stretch(RectTransform rect, float inset)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(-inset, -inset);
        rect.offsetMax = new Vector2(inset, inset);
    }

    private Image Img(RectTransform parent, string name, Color color)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        var image = rect.gameObject.AddComponent<Image>();
        image.sprite = rounded;
        image.type = Image.Type.Sliced;
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private static Text Txt(RectTransform parent, string name, string value, Font font, int size, Color color, TextAnchor anchor)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        var text = rect.gameObject.AddComponent<Text>();
        text.font = font;
        text.fontSize = size;
        text.text = Loc.T(value);
        text.color = color;
        text.alignment = anchor;
        text.raycastTarget = false;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        return text;
    }

    private static Sprite CreateRoundedSprite()
    {
        const int size = 32;
        const float radius = 7;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Tutorial Corners" };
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
        return Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * .5f, 100f, 0,
            SpriteMeshType.FullRect, new Vector4(8, 8, 8, 8));
    }

    private static Sprite CreateArrowSprite()
    {
        const int size = 48;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Tutorial Arrow" };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            // upward-pointing chevron triangle
            float u = (x + .5f) / size - .5f, v = (y + .5f) / size;
            bool inside = v > .12f && v < .92f && Mathf.Abs(u) < (.92f - v) * .62f;
            pixels[y * size + x] = new Color32(255, 255, 255, (byte)(inside ? 255 : 0));
        }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * .5f, 100f);
    }
}
