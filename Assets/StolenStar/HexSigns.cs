using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// The elves' "WAY OUT" signs that G. turned around and enchanted. Walk up to one that's still glowing
// green and you're confused for a few seconds (mouse look and WASD flipped, the view rolls). A sign
// only does that once, until ArmAll() re-enchants them (the owning stage does that when you fall and
// start over). Used by the Muddle Maze and the Ascent.
internal sealed class HexSigns
{
    private const float SignRange = 1.8f;
    private const float ConfuseTime = 5f;
    public static readonly Color Hex = new(.35f, 1f, .3f);          // G.'s green magic

    private sealed class Sign
    {
        public Transform post;
        public Renderer look;
        public Material[] plain, hexed;
        public Light glow;
        public ParticleSystem motes;
        public bool armed;
    }

    private readonly Transform host;
    private readonly WorkshopWalker walker;
    private readonly Font font;
    private readonly Material puff;
    private readonly AudioSource voice;
    private readonly AudioClip wobble;
    private readonly List<Sign> signs = new();
    private float confusedLeft;
    private GameObject hud;
    private Image haze;
    private Text hudTitle, hudTimer;

    public bool Confused => confusedLeft > 0;

    public HexSigns(Transform host, WorkshopWalker walker, Font font, Material puff)
    {
        this.host = host;
        this.walker = walker;
        this.font = font;
        this.puff = puff;
        voice = host.gameObject.AddComponent<AudioSource>();
        voice.playOnAwake = false;
        voice.spatialBlend = 0;
        wobble = Resources.Load<AudioClip>("Maze/Confused");
        BuildHud(host);
    }

    // "... | Sign 03 +Z": the last word is the (Unity) direction the arrow points.
    private static Vector3 ArrowOf(string name)
    {
        string d = name.Substring(name.LastIndexOf(' ') + 1);
        return d switch { "+X" => Vector3.right, "-X" => Vector3.left, "+Z" => Vector3.forward, _ => Vector3.back };
    }

    public void Add(Transform post)
    {
        var look = post.GetComponent<Renderer>();
        look.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var arrow = ArrowOf(post.name);
        var side = Vector3.Cross(Vector3.up, arrow);

        // A thin collider for the post so it can't be walked through.
        var pole = new GameObject(post.name + " pole").AddComponent<CapsuleCollider>();
        pole.transform.SetParent(host, false);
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
            text.text = Loc.T("WAY OUT");
            text.fontSize = 150;
            text.fontStyle = FontStyle.Bold;
            text.color = new Color(.25f, .13f, .07f);
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            TextFit.Shrink(text);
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
        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
            new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .2f), new GradientAlphaKey(1, .6f), new GradientAlphaKey(0, 1) });
        fade.color = g;
        var pr = ps.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = puff;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        signs.Add(sign);
    }

    private static void Arm(Sign sign, bool armed)
    {
        sign.armed = armed;
        sign.look.sharedMaterials = armed ? sign.hexed : sign.plain;
        sign.glow.enabled = armed;
        if (armed) sign.motes.Play();
        else sign.motes.Stop(true, ParticleSystemStopBehavior.StopEmitting);
    }

    public void ArmAll()
    {
        foreach (var s in signs) Arm(s, true);
    }

    // Walking up to a still-enchanted sign sets the spell off.
    public void Check(Vector3 feet)
    {
        foreach (var s in signs)
        {
            if (!s.armed) continue;
            var d = s.post.position - feet;
            if (Mathf.Abs(d.y) > 2.5f) continue;
            d.y = 0;
            if (d.magnitude < SignRange)
            {
                Arm(s, false);
                Confuse();
            }
        }
    }

    // ---------- confusion ----------

    private void BuildHud(Transform host)
    {
        hud = new GameObject("Confusion HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        hud.transform.SetParent(host, false);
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
        hudTitle = HudText("CONFUSED!", hand, 74, new Vector2(0, -205), Hex);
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
        t.text = Loc.T(s);
        t.fontSize = size;
        t.fontStyle = FontStyle.Bold;
        t.color = color;
        t.alignment = TextAnchor.MiddleCenter;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.raycastTarget = false;
        var shadow = t.gameObject.AddComponent<Outline>();
        shadow.effectColor = new Color(0, 0, 0, .75f);
        shadow.effectDistance = new Vector2(2, -2);
        return TextFit.Shrink(t);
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

    public void ClearConfusion()
    {
        bool was = confusedLeft > 0;
        confusedLeft = 0;
        if (walker != null && was)
        {
            walker.Confused = false;
            walker.Roll = 0;
        }
        if (hud != null) hud.SetActive(false);
    }

    // Counts the spell down; call every unpaused frame.
    public void Tick()
    {
        if (confusedLeft <= 0) return;
        confusedLeft -= Time.deltaTime;
        if (confusedLeft <= 0) { confusedLeft = .001f; ClearConfusion(); return; }
        float ease = Mathf.Clamp01(confusedLeft / .6f); // settles back level as it wears off
        walker.Roll = Mathf.Sin(Time.time * 2.3f) * 6f * ease;
        haze.color = new Color(Hex.r, Hex.g, Hex.b, (.08f + .06f * Mathf.Sin(Time.time * 5f)) * ease);
        hudTitle.rectTransform.localRotation = Quaternion.Euler(0, 0, 180f + Mathf.Sin(Time.time * 3f) * 4f); // upside down, of course
        hudTimer.text = Loc.T("Everything's back to front!") + "   " + Mathf.CeilToInt(confusedLeft) + "s";
    }
}
