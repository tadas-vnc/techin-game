using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Below the Icicle Cave lies G.'s Muddle Maze. The elves' signs at its junctions all point exactly the
// wrong way (he turned them around), so going against the arrow is the way out. Each sign is also
// enchanted: walk up to one that's still glowing green and you're confused for a few seconds (mouse look
// and WASD flipped). A sign only does that once, until you fall down one of the holes and start the maze
// over, which re-arms every sign. Geometry is the "Maze | ..." part of ArtSource/IcicleCave.blend.
internal sealed class MuddleMazeStage : MonoBehaviour
{
    public static bool Busy { get; private set; }

    private const float FloorY = -5f;
    private static readonly Vector3 MazeStart = new(-206.6f, FloorY, -6f);
    private static readonly Vector3 ExitSave = new(-234.6f, FloorY, -15f);
    private const float Yaw = -90f;
    private const float EnteredX = -205.8f;
    private const float SolvedX = -232.6f;
    private const float MazeFromX = -205.2f, MazeToX = -239f;
    private const float FallY = FloorY - .6f;
    private const float SignRange = 1.8f;
    private const float ConfuseTime = 5f;
    private static readonly Color Hex = new(.35f, 1f, .3f);          // G.'s green magic
    private static readonly Color HoleTint = new(.03f, .05f, .04f, 1f);
    private static readonly Color CrystalLight = new(.5f, .78f, 1f);

    private sealed class Sign
    {
        public Transform post;
        public Renderer look;
        public Material[] plain, hexed;
        public Light glow;
        public ParticleSystem motes;
        public bool armed;
    }

    private WorkshopWalker walker;
    private Camera eyes;
    private Font font;
    private ScreenWipe wipe;
    private AudioSource voice;
    private AudioClip fall, wobble;
    private Material puff;
    private readonly List<Sign> signs = new();
    private float confusedLeft;
    private GameObject hud;
    private Image haze;
    private Text hudTitle, hudTimer;

    public static MuddleMazeStage Begin(WorkshopWalker walker, Camera eyes, Font font)
    {
        var root = GameObject.Find("Icicle Cave");
        if (root == null) return null;
        var stage = new GameObject("Muddle Maze Logic").AddComponent<MuddleMazeStage>();
        stage.walker = walker;
        stage.eyes = eyes;
        stage.font = font;
        stage.Build(root.transform);
        return stage;
    }

    // ---------- setup ----------

    private void Build(Transform root)
    {
        voice = gameObject.AddComponent<AudioSource>();
        voice.playOnAwake = false;
        voice.spatialBlend = 0;
        fall = Resources.Load<AudioClip>("Cave/Fall");
        wobble = Resources.Load<AudioClip>("Maze/Confused");
        puff = Resources.Load<Material>("Materials/PowderPuff");

        Transform note = null;
        foreach (Transform child in root)
        {
            string n = child.name;
            if (!n.StartsWith("Maze |")) continue;
            if (n == "Maze | Walls" || n == "Maze | Floor" || n == "Maze | Ceiling")
                child.gameObject.AddComponent<MeshCollider>();
            else if (n.StartsWith("Maze | Sign")) AddSign(child);
            else if (n.StartsWith("Maze | Glow crystals")) AddCrystalLight(child);
            else if (n == "Maze | Grinch note") note = child;
            if (child.TryGetComponent<Renderer>(out var r)) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        if (note != null) AddNoteText(note);
        BuildHud();
        wipe = ScreenWipe.Create(transform, font);
        Restore();
    }

    private void AddCrystalLight(Transform crystals)
    {
        var b = crystals.GetComponent<Renderer>().bounds;
        var light = new GameObject(crystals.name + " light").AddComponent<Light>();
        light.transform.SetParent(transform, false);
        light.transform.position = b.center + Vector3.up * .2f;
        light.type = LightType.Point;
        light.color = CrystalLight;
        light.range = 7f;
        light.intensity = 2.2f;
        light.shadows = LightShadows.None;
    }

    // "Maze | Sign 03 +Z": the last word is the (Unity) direction the arrow points.
    private static Vector3 ArrowOf(string name)
    {
        string d = name.Substring(name.LastIndexOf(' ') + 1);
        return d switch { "+X" => Vector3.right, "-X" => Vector3.left, "+Z" => Vector3.forward, _ => Vector3.back };
    }

    private void AddSign(Transform post)
    {
        var look = post.GetComponent<Renderer>();
        var arrow = ArrowOf(post.name);
        var side = Vector3.Cross(Vector3.up, arrow);

        // A thin collider for the post so it can't be walked through.
        var pole = new GameObject(post.name + " pole").AddComponent<CapsuleCollider>();
        pole.transform.SetParent(transform, false);
        pole.transform.position = post.position + Vector3.up * 1f - arrow * .05f;
        pole.radius = .09f;
        pole.height = 2f;

        // "WAY OUT" painted on both faces of the arrow board (the board sits just off the post).
        Vector3 board = post.position + Vector3.up * 1.66f - arrow * .14f - side * .095f;
        foreach (float s in new[] { 1f, -1f })
        {
            var canvasGo = new GameObject("Sign lettering", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            var rect = (RectTransform)canvasGo.transform;
            rect.SetParent(post, true);
            var normal = side * s;
            rect.SetPositionAndRotation(board + normal * .032f, Quaternion.LookRotation(-normal, Vector3.up));
            rect.localScale = Vector3.one * .001f / post.lossyScale.x;
            rect.sizeDelta = new Vector2(680, 250);
            canvasGo.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            canvasGo.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 3;
            var text = new GameObject("Text", typeof(RectTransform)).AddComponent<Text>();
            text.rectTransform.SetParent(rect, false);
            text.rectTransform.anchorMin = Vector2.zero;
            text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.offsetMin = text.rectTransform.offsetMax = Vector2.zero;
            text.font = font;
            text.text = "WAY OUT";
            text.fontSize = 150;
            text.fontStyle = FontStyle.Bold;
            text.color = new Color(.25f, .13f, .07f);
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
        }

        var sign = new Sign { post = post, look = look, plain = look.sharedMaterials };
        sign.hexed = new Material[sign.plain.Length];
        for (int i = 0; i < sign.plain.Length; i++)
        {
            var m = new Material(sign.plain[i]) { name = sign.plain[i].name + " (hexed)" };
            m.SetColor("_OutlineColor", Hex);
            m.SetFloat("_OutlineWidth", 5.5f);
            m.SetFloat("_OutlineFadeStart", 60f);
            m.SetFloat("_OutlineFadeEnd", 120f);
            m.SetColor("_RimColor", Hex);
            m.SetFloat("_Rim", .45f);
            m.SetColor("_EmissionColor", new Color(.04f, .16f, .03f));
            sign.hexed[i] = m;
        }

        sign.glow = new GameObject("Hex glow").AddComponent<Light>();
        sign.glow.transform.SetParent(post, false);
        sign.glow.transform.position = board + Vector3.up * .2f;
        sign.glow.type = LightType.Point;
        sign.glow.color = Hex;
        sign.glow.range = 3.2f;
        sign.glow.intensity = 2f;
        sign.glow.shadows = LightShadows.None;

        var ps = sign.motes = new GameObject("Hex motes").AddComponent<ParticleSystem>();
        ps.transform.SetParent(post, false);
        ps.transform.position = board;
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1f, 1.8f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(.05f, .2f);
        main.startSize = new ParticleSystem.MinMaxCurve(.03f, .07f);
        main.startColor = new Color(.5f, 1f, .4f, 1f);
        main.gravityModifier = -.05f;
        var emission = ps.emission;
        emission.rateOverTime = 12;
        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = .5f;
        Fade(ps);
        var pr = ps.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = puff;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        signs.Add(sign);
    }

    private static void Fade(ParticleSystem ps)
    {
        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
            new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .2f), new GradientAlphaKey(1, .6f), new GradientAlphaKey(0, 1) });
        fade.color = g;
    }

    private void Arm(Sign sign, bool armed)
    {
        sign.armed = armed;
        sign.look.sharedMaterials = armed ? sign.hexed : sign.plain;
        sign.glow.enabled = armed;
        if (armed) sign.motes.Play();
        else sign.motes.Stop(true, ParticleSystemStopBehavior.StopEmitting);
    }

    // G.'s note at the bottom of the descent.
    private void AddNoteText(Transform paper)
    {
        var rect = GrinchHandwriting.NoteCanvas(paper, new Vector3(-203.6f, -3.84f, -4.25f), new Vector3(.849f, 0, -.529f).normalized, .95f, .72f);
        var hand = GrinchHandwriting.Font(font);
        var rng = new System.Random(1226);
        GrinchHandwriting.Line(rect, hand, "Welcome to my Muddle Maze!", 34, 52, 0, rng);
        GrinchHandwriting.Line(rect, hand, "Those soppy elves put up signs to", 106, 42, -8, rng);
        GrinchHandwriting.Line(rect, hand, "show the way out... so I turned", 162, 42, 6, rng);
        GrinchHandwriting.Line(rect, hand, "every last one of them AROUND!", 218, 42, -4, rng);
        GrinchHandwriting.Line(rect, hand, "And get too close to one and you", 274, 42, 4, rng);
        GrinchHandwriting.Line(rect, hand, "won't know your up from your down.", 330, 42, -6, rng);
        GrinchHandwriting.Line(rect, hand, "Try not to get too confused! Heh!", 396, 46, 6, rng);
        GrinchHandwriting.Line(rect, hand, "(Mind the holes.)   - G.", 466, 50, 60, rng);
    }

    // ---------- confusion ----------

    private void BuildHud()
    {
        hud = new GameObject("Confusion HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        hud.transform.SetParent(transform, false);
        var canvas = hud.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 40;
        var scaler = hud.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = .5f;

        haze = new GameObject("Haze", typeof(RectTransform)).AddComponent<Image>();
        haze.rectTransform.SetParent(hud.transform, false);
        haze.rectTransform.anchorMin = Vector2.zero;
        haze.rectTransform.anchorMax = Vector2.one;
        haze.rectTransform.offsetMin = haze.rectTransform.offsetMax = Vector2.zero;
        haze.color = new Color(Hex.r, Hex.g, Hex.b, .1f);
        haze.raycastTarget = false;

        var hand = GrinchHandwriting.Font(font);
        hudTitle = HudText("CONFUSED!", hand, 74, new Vector2(0, -205), GrinchHandwriting.Green);
        hudTitle.color = Hex;
        hudTimer = HudText("", font, 30, new Vector2(0, -275), new Color(.92f, 1f, .9f));
        hud.SetActive(false);
    }

    private Text HudText(string s, Font f, int size, Vector2 pos, Color color)
    {
        var t = new GameObject(s, typeof(RectTransform)).AddComponent<Text>();
        t.rectTransform.SetParent(hud.transform, false);
        t.rectTransform.anchorMin = t.rectTransform.anchorMax = new Vector2(.5f, 1);
        t.rectTransform.sizeDelta = new Vector2(1200, 100);
        t.rectTransform.anchoredPosition = pos;
        t.font = f;
        t.text = s;
        t.fontSize = size;
        t.fontStyle = FontStyle.Bold;
        t.color = color;
        t.alignment = TextAnchor.MiddleCenter;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.raycastTarget = false;
        var shadow = t.gameObject.AddComponent<Outline>();
        shadow.effectColor = new Color(0, 0, 0, .75f);
        shadow.effectDistance = new Vector2(2, -2);
        return t;
    }

    private void Confuse()
    {
        confusedLeft = ConfuseTime;
        walker.Confused = true;
        hud.SetActive(true);
        if (wobble != null)
        {
            voice.pitch = 1f;
            voice.PlayOneShot(wobble, .8f * WorkshopTitleMenu.SfxVolume);
        }
    }

    private void ClearConfusion()
    {
        confusedLeft = 0;
        if (walker != null)
        {
            walker.Confused = false;
            walker.Roll = 0;
        }
        if (hud != null) hud.SetActive(false);
    }

    private void UpdateConfusion()
    {
        if (confusedLeft <= 0) return;
        confusedLeft -= Time.deltaTime;
        if (confusedLeft <= 0) { ClearConfusion(); return; }
        float ease = Mathf.Clamp01(confusedLeft / .6f); // settles back level as it wears off
        walker.Roll = Mathf.Sin(Time.time * 2.3f) * 6f * ease;
        haze.color = new Color(Hex.r, Hex.g, Hex.b, (.08f + .06f * Mathf.Sin(Time.time * 5f)) * ease);
        hudTitle.rectTransform.localRotation = Quaternion.Euler(0, 0, 180f + Mathf.Sin(Time.time * 3f) * 4f); // upside down, of course
        hudTimer.text = "Everything's back to front!   " + Mathf.CeilToInt(confusedLeft) + "s";
    }

    // ---------- falling ----------

    private IEnumerator SendBack()
    {
        Busy = true;
        walker.enabled = false;
        walker.SpeedMultiplier = 1;
        ClearConfusion();
        Vector3 p = walker.transform.position;
        var facing = walker.transform.rotation;
        float pitch = walker.Pitch;
        if (fall != null) voice.PlayOneShot(fall, .9f * WorkshopTitleMenu.SfxVolume);
        float v = 3f;
        for (float t = 0; t < .3f; t += Time.deltaTime)
        {
            v += 17f * Time.deltaTime;
            p.y -= v * Time.deltaTime;
            pitch = Mathf.Lerp(pitch, -40f, Time.deltaTime * 5f);
            walker.Place(p, facing, pitch);
            yield return null;
        }
        float startY = p.y, startPitch = walker.Pitch;
        yield return wipe.Run("WHOOPS! Down a hole.", "Back to the start of the Muddle Maze", HoleTint,
            t => walker.Place(new Vector3(p.x, startY - 6f * t * t, p.z), facing, Mathf.Lerp(startPitch, -55f, t)),
            () =>
            {
                foreach (var s in signs) Arm(s, true); // every sign is enchanted again
                walker.Place(new Vector3(MazeStart.x, FloorY + .05f, MazeStart.z), Quaternion.Euler(0, Yaw, 0), 2f);
            },
            coverTime: .26f, hold: .3f, revealTime: .22f);
        walker.enabled = true;
        Busy = false;
    }

    // ---------- state ----------

    public void Restore()
    {
        StopAllCoroutines();
        Busy = false;
        ClearConfusion();
        foreach (var s in signs) Arm(s, true);
    }

    private void Update()
    {
        if (walker == null) return;
        if (Time.timeScale == 0) return;
        UpdateConfusion();
        if (Busy || !walker.enabled) return;
        Vector3 p = walker.transform.position;

        if (GameProgress.Has(Milestone.SecondShard) && p.x < EnteredX)
            GameProgress.Reach(Milestone.MazeEntered, new Vector3(MazeStart.x, FloorY + .05f, MazeStart.z), Yaw);
        if (GameProgress.Has(Milestone.MazeEntered) && p.x < SolvedX)
            GameProgress.Reach(Milestone.MazeSolved, new Vector3(ExitSave.x, FloorY + .05f, ExitSave.z), Yaw);

        if (p.x > MazeFromX || p.x < MazeToX) return;
        if (p.y < FallY)
        {
            StartCoroutine(SendBack());
            return;
        }
        foreach (var s in signs)
        {
            if (!s.armed) continue;
            var d = s.post.position - p;
            if (Mathf.Abs(d.y) > 2.5f) continue;
            d.y = 0;
            if (d.magnitude < SignRange)
            {
                Arm(s, false);
                Confuse();
            }
        }
    }

    private void OnDestroy()
    {
        Busy = false;
        if (walker != null) { walker.Confused = false; walker.Roll = 0; }
    }
}
