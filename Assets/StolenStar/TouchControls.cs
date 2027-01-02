using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;
using Finger = UnityEngine.InputSystem.EnhancedTouch.Touch;
using Phase = UnityEngine.InputSystem.TouchPhase;

// Playing with your fingers, on a phone or a tablet: a stick under the left thumb (pushed out past its ring, you sprint),
// the rest of the screen to look around, and buttons to jump, to use things and to pause. In the chase you swipe, and
// where somebody's talking you tap. All of it ends up as the key presses and mouse moves the stages already know.
internal sealed class TouchControls : MonoBehaviour
{
    public enum Mode { None, Walk, Ride, Run, Tap, Clock }

    // Is the game being played by touch right now? (A laptop with a touch screen can change its mind.)
    public static bool On { get; private set; }
    // The stick, each way -1..1: how far it's pushed is how fast you walk.
    public static Vector2 Stick { get; private set; }
    internal static bool Pretend; // (for testing in the editor)

    private const float RingSize = 210, KnobSize = 92, SprintAt = 1.4f, Dead = .16f;
    private const float LookDegrees = 150f;            // for a swipe as long as the screen is high
    private const float SwipeLength = .07f;            // of the screen's height
    private const float Larger = 1.15f;                // everything on a phone's wide little screen

    private enum Job { None, Stick, Look, Jump, Use, Swipe }

    private sealed class Held
    {
        public Job job;
        public Vector2 start, last;
        public Key swiped;
    }

    private Func<Mode> ask;
    private Mode mode;
    private readonly Dictionary<int, Held> fingers = new();
    private readonly HashSet<Key> pulses = new();
    private readonly List<Key> keys = new();
    private bool keysDown, clickDown, sprinting;
    private Vector2 look;
    private Vector2? click;

    private Canvas canvas;
    private RectTransform ring, knob;
    private Image ringImage, jump, use, pause;
    private GameObject pauseIcon, backIcon;
    private float sweepIn;
    private readonly HashSet<CanvasScaler> scaled = new();

    public static void Begin(GameObject owner, Func<Mode> ask)
    {
        Detect();
        Stick = Vector2.zero;
        owner.AddComponent<TouchControls>().ask = ask;
    }

    private static void Detect()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        On = StolenStarTouch() != 0;
#else
        On = Pretend || Application.isMobilePlatform;
#endif
    }

    private void OnEnable() => EnhancedTouchSupport.Enable();

    private void OnDisable()
    {
        LetGo();
        EnhancedTouchSupport.Disable();
    }

    private void Update()
    {
        bool was = On;
        Detect();
        if (On != was)
        {
            LetGo();
            MouseGrab.Set(MouseGrab.Wanted);
        }
        if (canvas != null) canvas.enabled = On;
        if (!On) return;
        if (canvas == null) Build();
        Enlarge();

        mode = ask();
        look = Vector2.zero;
        foreach (var touch in Finger.activeTouches) Follow(touch);
        Gather();
        Send();
        Draw();
    }

    // ---------- fingers ----------

    private void Follow(Finger touch)
    {
        int id = touch.finger.index;
        Vector2 at = touch.screenPosition;
        if (touch.phase == Phase.Began)
        {
            var job = Give(at);
            fingers[id] = new Held { job = job, start = at, last = at };
            return;
        }
        if (!fingers.TryGetValue(id, out var f)) return;
        if (touch.phase == Phase.Ended || touch.phase == Phase.Canceled) { fingers.Remove(id); return; }
        if (f.job == Job.Look && (mode == Mode.Walk || mode == Mode.Ride)) look += at - f.last;
        if (f.job == Job.Swipe && mode == Mode.Run) Swipe(f, at);
        f.last = at;
    }

    // What this finger is for, by where it came down.
    private Job Give(Vector2 at)
    {
        if (mode == Mode.None) return Job.None;
        if (pause.gameObject.activeSelf && On_(pause, at)) { pulses.Add(Key.Escape); return Job.None; }
        if (mode == Mode.Tap || mode == Mode.Clock)
        {
            pulses.Add(Key.E);
            click = at;
            return Job.None;
        }
        if (mode == Mode.Run) return Job.Swipe;
        if (On_(jump, at)) return Job.Jump;
        if (mode == Mode.Walk)
        {
            var prompt = WorkshopTutorial.Prompt;
            if (On_(use, at) || prompt != null && RectTransformUtility.RectangleContainsScreenPoint(prompt, at, null)) return Job.Use;
        }
        bool taken = false;
        foreach (var f in fingers.Values) taken |= f.job == Job.Stick;
        return !taken && at.x < Screen.width * .42f && at.y < Screen.height * .78f ? Job.Stick : Job.Look;
    }

    private static bool On_(Image button, Vector2 at)
    {
        var rt = button.rectTransform;
        Vector2 middle = rt.TransformPoint(rt.rect.center);
        return (at - middle).magnitude < rt.rect.width * .5f * rt.lossyScale.x * 1.18f;
    }

    private void Swipe(Held f, Vector2 at)
    {
        var d = at - f.start;
        if (d.magnitude < Screen.height * SwipeLength) return;
        var key = Mathf.Abs(d.x) > Mathf.Abs(d.y) ? d.x < 0 ? Key.A : Key.D : d.y > 0 ? Key.Space : Key.S;
        f.start = at;
        if (key == f.swiped) return; // (still the same long swipe)
        f.swiped = key;
        pulses.Add(key);
    }

    // ---------- keys ----------

    private void Gather()
    {
        keys.Clear();
        Stick = Vector2.zero;
        sprinting = false;
        bool moving = mode == Mode.Walk || mode == Mode.Ride;
        foreach (var f in fingers.Values)
        {
            if (!moving) break;
            if (f.job == Job.Jump) keys.Add(Key.Space);
            else if (f.job == Job.Use && mode == Mode.Walk) keys.Add(Key.E);
            else if (f.job == Job.Stick)
            {
                float radius = RingSize * .5f * ring.lossyScale.x;
                var push = (f.last - f.start) / radius;
                // (the ring comes along after a finger that wanders off, so turning back works at once)
                if (push.magnitude > SprintAt + .3f)
                {
                    f.start = f.last - push.normalized * (SprintAt + .3f) * radius;
                    push = push.normalized * (SprintAt + .3f);
                }
                if (push.magnitude < Dead) continue;
                sprinting = push.magnitude > SprintAt;
                push = Vector2.ClampMagnitude(push, 1);
                if (mode == Mode.Walk)
                {
                    Stick = push;
                    if (push.x < -.35f) keys.Add(Key.A);
                    if (push.x > .35f) keys.Add(Key.D);
                    if (push.y < -.35f) keys.Add(Key.S);
                    if (push.y > .35f) keys.Add(Key.W);
                    if (sprinting) keys.Add(Key.LeftShift);
                }
                else if (push.magnitude > .5f) // (in the cart: one way at a time)
                    keys.Add(Mathf.Abs(push.x) > Mathf.Abs(push.y) ? push.x < 0 ? Key.A : Key.D : push.y < 0 ? Key.S : Key.W);
            }
        }
        foreach (var k in pulses) if (!keys.Contains(k)) keys.Add(k);
        pulses.Clear();
    }

    private void Send()
    {
        var board = Keyboard.current ?? InputSystem.AddDevice<Keyboard>();
        var mouse = Mouse.current ?? InputSystem.AddDevice<Mouse>();
        if (keys.Count > 0 || keysDown) InputSystem.QueueStateEvent(board, new KeyboardState(keys.ToArray()));
        keysDown = keys.Count > 0;
        if (look != Vector2.zero || click != null || clickDown)
        {
            var state = new MouseState { position = click ?? mouse.position.ReadValue(), delta = look * (LookDegrees / .1f / Screen.height) };
            InputSystem.QueueStateEvent(mouse, state.WithButton(MouseButton.Left, click != null));
            clickDown = click != null;
            click = null;
        }
    }

    private void LetGo()
    {
        fingers.Clear();
        pulses.Clear();
        Stick = Vector2.zero;
        if (keysDown && Keyboard.current != null) InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
        if (clickDown && Mouse.current != null) InputSystem.QueueStateEvent(Mouse.current, new MouseState { position = Mouse.current.position.ReadValue() });
        keysDown = clickDown = false;
    }

    // ---------- what you see ----------

    private void Build()
    {
        canvas = StageKit.Overlay(transform, "Touch controls", 21);
        canvas.GetComponent<GraphicRaycaster>().enabled = false;
        var root = canvas.transform;
        ringImage = Round(root, "Stick", new Vector2(0, 0), new Vector2(196, 190), RingSize, new Color(.035f, .059f, .10f, .4f), out ring);
        Ring(ring, RingSize);
        var k = Round(ring, "Knob", new Vector2(.5f, .5f), Vector2.zero, KnobSize, new Color(.985f, .951f, .87f, .8f), out knob);
        jump = Button(root, "Jump", new Vector2(1, 0), new Vector2(-140, 140), 156, Arrow());
        use = Button(root, "Use", new Vector2(1, 0), new Vector2(-322, 108), 124, Hand());
        pause = Button(root, "Pause", new Vector2(0, 1), new Vector2(76, -70), 84, null);
        pauseIcon = new GameObject("Bars", typeof(RectTransform));
        pauseIcon.transform.SetParent(pause.transform, false);
        foreach (int side in new[] { -1, 1 })
            StageKit.Fill(pauseIcon.transform, "Bar", new Vector2(.5f, .5f), new Vector2(side * 10, 0), new Vector2(11, 34), StageKit.Cream);
        backIcon = Icon(pause.transform, Arrow(), 40).gameObject;
        backIcon.transform.localRotation = Quaternion.Euler(0, 0, 90);
    }

    private void Draw()
    {
        bool moving = mode == Mode.Walk || mode == Mode.Ride;
        ring.gameObject.SetActive(moving);
        jump.gameObject.SetActive(moving);
        use.gameObject.SetActive(mode == Mode.Walk);
        pause.gameObject.SetActive(moving || mode == Mode.Run || mode == Mode.Clock);
        pauseIcon.SetActive(mode != Mode.Clock);
        backIcon.SetActive(mode == Mode.Clock);
        if (!moving) return;

        Held stick = null;
        bool jumping = false, using_ = false;
        foreach (var f in fingers.Values)
        {
            if (f.job == Job.Stick) stick = f;
            jumping |= f.job == Job.Jump;
            using_ |= f.job == Job.Use;
        }
        float scale = canvas.transform.lossyScale.x, radius = RingSize * .5f;
        if (stick == null)
        {
            ring.anchoredPosition = new Vector2(196, 190);
            knob.anchoredPosition = Vector2.zero;
        }
        else
        {
            ring.position = stick.start;
            knob.anchoredPosition = Vector2.ClampMagnitude((stick.last - stick.start) / scale, radius * (SprintAt + .1f));
        }
        ringImage.color = new Color(.035f, .059f, .10f, stick != null ? .55f : .35f);
        knob.GetComponent<Image>().color = sprinting ? StageKit.Gold : new Color(.985f, .951f, .87f, stick != null ? .9f : .6f);
        Light(jump, jumping, true);
        Light(use, using_, WorkshopTutorial.Prompt != null);
    }

    private static void Light(Image button, bool pressed, bool ready)
    {
        button.color = pressed ? new Color(.93f, .77f, .47f, .95f) : new Color(.035f, .059f, .10f, ready ? .62f : .3f);
        var icon = button.transform.Find("Icon").GetComponent<Image>();
        icon.color = pressed ? new Color(.1f, .14f, .17f) : ready ? StageKit.Gold : new Color(.985f, .951f, .87f, .45f);
        button.transform.localScale = Vector3.one * (pressed ? .94f : 1);
    }

    // On a phone everything in the game's overlays is a bit bigger. Its screen is much wider than it's high, so there's
    // room at the sides; a screen of the usual shape has none to spare and stays as it is.
    private void Enlarge()
    {
        sweepIn -= Time.unscaledDeltaTime;
        if (sweepIn > 0) return;
        sweepIn = .5f;
        float by = Mathf.Clamp(Screen.width / (float)Screen.height / (16f / 9f), 1, Larger);
        scaled.RemoveWhere(s => s == null);
        foreach (var s in FindObjectsByType<CanvasScaler>(FindObjectsInactive.Include))
        {
            if (s.uiScaleMode != CanvasScaler.ScaleMode.ScaleWithScreenSize || s.name == "Old photo view") continue;
            if (!scaled.Contains(s) && s.referenceResolution != new Vector2(1600, 900)) continue;
            scaled.Add(s);
            s.referenceResolution = new Vector2(1600, 900) / by;
        }
    }

    // ---------- drawing them ----------

    private static Image Round(Transform parent, string name, Vector2 anchor, Vector2 at, float size, Color color, out RectTransform rt)
    {
        rt = StageKit.Rect(parent, name, anchor, at, Vector2.one * size);
        rt.pivot = new Vector2(.5f, .5f);
        rt.anchoredPosition = at;
        var image = rt.gameObject.AddComponent<Image>();
        image.sprite = Disc();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private static void Ring(Transform on, float size)
    {
        var image = Icon(on, Edge(), size);
        image.name = "Edge";
        image.color = new Color(.985f, .951f, .87f, .5f);
    }

    private static Image Button(Transform parent, string name, Vector2 anchor, Vector2 at, float size, Sprite icon)
    {
        var image = Round(parent, name, anchor, at, size, new Color(.035f, .059f, .10f, .62f), out var rt);
        Ring(rt, size);
        if (icon != null) Icon(rt, icon, size * .56f);
        return image;
    }

    private static Image Icon(Transform parent, Sprite sprite, float size)
    {
        var rt = StageKit.Rect(parent, "Icon", new Vector2(.5f, .5f), Vector2.zero, Vector2.one * size);
        var image = rt.gameObject.AddComponent<Image>();
        image.sprite = sprite;
        image.color = StageKit.Cream;
        image.raycastTarget = false;
        return image;
    }

    private static Sprite disc, edge, arrow, hand;

    private static Sprite Disc() => disc != null ? disc : disc = Shape("Touch disc", 128, p => p.magnitude - .98f);
    private static Sprite Edge() => edge != null ? edge : edge = Shape("Touch ring", 192, p => Mathf.Abs(p.magnitude - .96f) - .018f);

    private static Sprite Arrow() => arrow != null ? arrow : arrow = Shape("Touch arrow", 96, p =>
        Mathf.Min(Line(p, new Vector2(0, -.72f), new Vector2(0, .62f)), Mathf.Min(Line(p, new Vector2(0, .68f), new Vector2(-.55f, .12f)), Line(p, new Vector2(0, .68f), new Vector2(.55f, .12f)))) - .15f);

    // A mitten with one finger out.
    internal static Sprite Hand() => hand != null ? hand : hand = Shape("Touch hand", 96, p =>
    {
        float finger = Line(p, new Vector2(-.18f, .74f), new Vector2(-.18f, -.1f)) - .16f;
        float palm = Line(p, new Vector2(.02f, -.3f), new Vector2(.28f, -.3f)) - .42f;
        float knuckles = Mathf.Min(Line(p, new Vector2(.16f, .12f), new Vector2(.16f, -.2f)) - .15f, Line(p, new Vector2(.48f, .02f), new Vector2(.48f, -.2f)) - .15f);
        float thumb = Line(p, new Vector2(-.66f, -.06f), new Vector2(-.3f, -.42f)) - .15f;
        return Mathf.Min(Mathf.Min(finger, palm), Mathf.Min(knuckles, thumb));
    });

    private static float Line(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        return (p - a - ab * Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude)).magnitude;
    }

    // White where `far` (the distance from the shape's edge, in a picture that runs from -1 to 1) is below 0.
    private static Sprite Shape(string name, int size, Func<Vector2, float> far)
    {
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = name };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            var p = new Vector2((x + .5f) / size * 2 - 1, (y + .5f) / size * 2 - 1);
            pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255 * Mathf.Clamp01(.5f - far(p) * size * .5f)));
        }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * .5f, 100f);
    }

#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] private static extern int StolenStarTouch();
#endif
}
