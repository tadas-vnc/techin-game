using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// The Firwood Trail beyond the gate: a roped-off path with fallen logs to jump. Touching a log trips
// you and you tumble back to the start of the logs; powder drifts slow you to half speed.
// Geometry comes from ArtSource/FirwoodTrailCourse.blend ("Firwood Trail Course" in the scene).
internal sealed class FirwoodTrailCourse : MonoBehaviour
{
    public static bool Busy { get; private set; } // true during the trip transition

    // Where a trip sends you: just past the warning sign, facing the first log.
    private static readonly Vector3 StartPoint = new(-30.0f, .05f, -6.0f);
    private const float StartYaw = -90f;

    // Rope fence lines (Unity XZ). Keep in sync with the .blend.
    private static readonly Vector2[] North =
        { new(-13.2f, 2.05f), new(-19.6f, 1.9f), new(-24.0f, -1.4f), new(-28.2f, -3.5f), new(-84.0f, -3.5f) };
    private static readonly Vector2[] South =
        { new(-13.2f, -1.05f), new(-19.0f, -2.9f), new(-24.6f, -6.2f), new(-27.6f, -8.5f), new(-84.0f, -8.5f) };

    private const float PowderSpeed = .5f;
    private const float LogGrace = .03f; // grazing the very edge of a snowy log doesn't count
    private const float StumbleVolume = .75f;
    private static readonly Color GrinchGreen = new(.22f, .45f, .12f);

    private static readonly Color Ink = new(.24f, .14f, .08f);
    private static readonly Color Night = new(.035f, .059f, .10f, 1f);
    private static readonly Color Cream = new(0.985f, 0.951f, 0.87f);

    private struct Drift
    {
        public Vector3 center;
        public float rx, rz, top;
    }

    private WorkshopWalker walker;
    private CharacterController body;
    private Font font;
    private readonly HashSet<Collider> logs = new();
    private readonly List<Drift> drifts = new();
    private readonly Collider[] hits = new Collider[12];
    private Material puff;
    private ParticleSystem kick;
    private bool wasInPowder;
    private AudioSource voice;
    private AudioClip thud;
    private RectTransform wipe;
    private CanvasGroup wipeText;

    public static FirwoodTrailCourse Begin(WorkshopWalker walker, Font font)
    {
        var root = GameObject.Find("Firwood Trail Course");
        if (root == null) return null;
        var course = new GameObject("Firwood Trail Logic").AddComponent<FirwoodTrailCourse>();
        course.walker = walker;
        course.body = walker.GetComponent<CharacterController>();
        course.font = font;
        course.Build(root.transform);
        return course;
    }

    // ---------- setup ----------

    private void Build(Transform root)
    {
        puff = Resources.Load<Material>("Materials/PowderPuff");
        voice = gameObject.AddComponent<AudioSource>();
        voice.playOnAwake = false;
        voice.spatialBlend = 0;
        thud = Resources.Load<AudioClip>("Trail/Stumble");

        var snowfield = GameObject.Find("Surroundings | Snowfield");
        if (snowfield != null && !snowfield.TryGetComponent<Collider>(out _))
            snowfield.AddComponent<MeshCollider>();

        BuildFenceWalls();
        foreach (Transform child in root)
        {
            if (child.name.StartsWith("Course | Log")) AddLog(child);
            else if (child.name.StartsWith("Course | Powder drift")) AddDrift(child);
            else if (child.name == "Course | Sign board") AddSignText(child);
        }
        kick = MakeParticles("Powder kick", transform);
        ConfigureKick(kick);
        BuildWipe();
    }

    // Invisible walls along the rope fences keep you on the trail and out of the forest.
    private void BuildFenceWalls()
    {
        void Wall(Vector2 a, Vector2 b)
        {
            var dir = new Vector3(b.x - a.x, 0, b.y - a.y);
            var wall = new GameObject("Trail fence wall").AddComponent<BoxCollider>();
            wall.transform.SetParent(transform, false);
            wall.transform.SetPositionAndRotation(new Vector3((a.x + b.x) / 2, 2.5f, (a.y + b.y) / 2), Quaternion.LookRotation(dir));
            wall.size = new Vector3(.3f, 6f, dir.magnitude + .3f);
        }
        for (int i = 0; i < North.Length - 1; i++) Wall(North[i], North[i + 1]);
        for (int i = 0; i < South.Length - 1; i++) Wall(South[i], South[i + 1]);
        Wall(North[^1], South[^1]);
    }

    private void AddLog(Transform log)
    {
        var mesh = log.GetComponent<MeshFilter>().sharedMesh.bounds; // local space; the log runs along local Z
        var capsule = log.gameObject.AddComponent<CapsuleCollider>();
        capsule.isTrigger = true;
        capsule.direction = 2;
        capsule.center = mesh.center;
        capsule.radius = Mathf.Min(mesh.size.x, mesh.size.y) / 2 - LogGrace;
        capsule.height = mesh.size.z;
        logs.Add(capsule);
    }

    private void AddDrift(Transform drift)
    {
        var r = drift.GetComponent<Renderer>().bounds;
        var d = new Drift
        {
            center = new Vector3(r.center.x, r.min.y, r.center.z),
            rx = r.extents.x * .92f, rz = r.extents.z * .92f, top = r.max.y
        };
        drifts.Add(d);

        // Loose powder glitters and swirls up off the drift.
        var sparkle = MakeParticles("Powder sparkle", drift);
        sparkle.transform.position = new Vector3(d.center.x, d.top - .18f, d.center.z);
        var main = sparkle.main;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(2f, 3.2f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(.04f, .18f);
        main.startSize = new ParticleSystem.MinMaxCurve(.03f, .075f);
        main.startColor = new Color(1, 1, 1, .9f);
        main.gravityModifier = -.015f;
        main.maxParticles = 80;
        var emission = sparkle.emission;
        emission.rateOverTime = Mathf.Clamp(d.rx * d.rz * 4f, 4f, 22f);
        var shape = sparkle.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(d.rx * 1.6f, .25f, d.rz * 1.6f);
        var noise = sparkle.noise;
        noise.enabled = true;
        noise.strength = .18f;
        noise.frequency = .6f;
        FadeInOut(sparkle);
        sparkle.Play();
    }

    private ParticleSystem MakeParticles(string name, Transform parent)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.playOnAwake = false;
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = puff;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return ps;
    }

    private static void FadeInOut(ParticleSystem ps)
    {
        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
            new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .2f), new GradientAlphaKey(1, .6f), new GradientAlphaKey(0, 1) });
        fade.color = g;
    }

    // Puffs of powder kicked up around your boots while you wade.
    private static void ConfigureKick(ParticleSystem ps)
    {
        var main = ps.main;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(.45f, .9f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(.5f, 1.4f);
        main.startSize = new ParticleSystem.MinMaxCurve(.08f, .22f);
        main.startColor = new Color(.97f, .98f, 1f, .9f);
        main.gravityModifier = .55f;
        main.maxParticles = 150;
        var emission = ps.emission;
        emission.rateOverTime = 0;
        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 38;
        shape.radius = .22f;
        shape.rotation = new Vector3(-90, 0, 0); // spray upwards
        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.EaseInOut(0, .6f, 1, 1.4f));
        FadeInOut(ps);
        ps.Play();
    }

    private void AddSignText(Transform board)
    {
        // The board's face points along its local +Z; a UI canvas shows its front towards -Z, hence the flip.
        var canvasGo = new GameObject("Sign text", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        var rect = (RectTransform)canvasGo.transform;
        rect.SetParent(board, false);
        rect.localPosition = new Vector3(0, 1.325f, .04f);
        rect.localRotation = Quaternion.Euler(0, 180, 0);
        rect.localScale = Vector3.one * .001f;
        rect.sizeDelta = new Vector2(1760, 1060);
        canvasGo.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        canvasGo.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 3;

        // The rangers' neat lettering...
        SignLine(rect, "FALLEN LOGS", 0, 165, 145, FontStyle.Bold);
        SignLine(rect, "Don't trip over them!", 160, 110, 86, FontStyle.Italic);
        SignLine(rect, "Jump over every log. Touch one and you'll\ntumble all the way back to this sign.", 262, 140, 58, FontStyle.Normal);
        SignLine(rect, "The trail is swept clear of deep snow.", 440, 62, 52, FontStyle.Normal);
        SignLine(rect, "- the Firwood rangers", 500, 50, 44, FontStyle.Italic);
        Strike(rect, 474, 960, -1.2f);

        // ...and what the Grinch scrawled underneath when he heaped up the powder drifts.
        var hand = Font.CreateDynamicFontFromOSFont(new[] { "Ink Free", "Segoe Print", "Comic Sans MS" }, 60) ?? font;
        var rng = new System.Random(1223);
        string[] scrawl =
        {
            "Swept clear? HA! Not anymore. I piled up",
            "the powder myself - deep, soft and oh-so-SLOW.",
            "Wade right in and waddle at half speed, slowpoke.",
            "Tick-tock... midnight won't wait for you!",
        };
        for (int i = 0; i < scrawl.Length; i++)
            Scrawl(rect, hand, scrawl[i], 600 + i * 80, 60, -8 + i * 6, rng);
        Scrawl(rect, hand, "- G.   heh heh heh", 935, 66, 450, rng);
    }

    // A green slash through the rangers' promise.
    private static void Strike(RectTransform parent, float y, float width, float angle)
    {
        var line = (RectTransform)new GameObject("Grinch strike", typeof(RectTransform), typeof(Image)).transform;
        line.SetParent(parent, false);
        line.anchorMin = line.anchorMax = new Vector2(.5f, 1);
        line.sizeDelta = new Vector2(width, 9);
        line.anchoredPosition = new Vector2(0, -y - 40);
        line.localRotation = Quaternion.Euler(0, 0, angle);
        var image = line.GetComponent<Image>();
        image.color = GrinchGreen;
        image.raycastTarget = false;
    }

    // Crooked handwriting: every letter sits a little off the line, tilted and sized at random.
    private static void Scrawl(RectTransform parent, Font hand, string text, float y, int size, float shiftX, System.Random rng)
    {
        float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        hand.RequestCharactersInTexture(text, size);
        float width = 0;
        foreach (char c in text)
            width += hand.GetCharacterInfo(c, out var info, size) ? info.advance : size * .3f;
        float x = -width / 2 + shiftX;
        float slope = R(-.025f, .025f); // the whole line drifts uphill or downhill
        foreach (char c in text)
        {
            float advance = hand.GetCharacterInfo(c, out var info, size) ? info.advance : size * .3f;
            if (c != ' ')
            {
                var letter = (RectTransform)new GameObject(c.ToString(), typeof(RectTransform)).transform;
                letter.SetParent(parent, false);
                letter.anchorMin = letter.anchorMax = new Vector2(.5f, 1);
                letter.sizeDelta = new Vector2(size * 1.4f, size * 1.6f);
                letter.anchoredPosition = new Vector2(x + advance / 2, -y - 40 - x * slope + R(-5f, 5f));
                letter.localRotation = Quaternion.Euler(0, 0, R(-9f, 9f));
                var t = letter.gameObject.AddComponent<Text>();
                t.font = hand;
                t.text = c.ToString();
                t.fontSize = Mathf.RoundToInt(size * R(.9f, 1.12f));
                t.fontStyle = FontStyle.Bold;
                t.color = GrinchGreen;
                t.alignment = TextAnchor.MiddleCenter;
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
                t.verticalOverflow = VerticalWrapMode.Overflow;
                t.raycastTarget = false;
            }
            x += advance;
        }
    }

    private void SignLine(RectTransform parent, string text, float top, float height, int size, FontStyle style)
    {
        var rect = (RectTransform)new GameObject("Line", typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(0, 1);
        rect.anchorMax = new Vector2(1, 1);
        rect.pivot = new Vector2(.5f, 1);
        rect.anchoredPosition = new Vector2(0, -top - 40);
        rect.sizeDelta = new Vector2(-110, height);
        var t = rect.gameObject.AddComponent<Text>();
        t.font = font;
        t.text = text;
        t.fontSize = size;
        t.fontStyle = style;
        t.color = Ink;
        t.alignment = TextAnchor.MiddleCenter;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
    }

    private void BuildWipe()
    {
        var canvasGo = new GameObject("Trip Transition", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        canvasGo.transform.SetParent(transform, false);
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 35;
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1600, 900);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

        wipe = (RectTransform)new GameObject("Wipe", typeof(RectTransform), typeof(Image)).transform;
        wipe.SetParent(canvasGo.transform, false);
        wipe.GetComponent<Image>().color = Night;
        wipe.GetComponent<Image>().raycastTarget = false;
        wipe.offsetMin = wipe.offsetMax = Vector2.zero;
        SetWipe(0, 0);

        var textRect = (RectTransform)new GameObject("Tripped", typeof(RectTransform), typeof(CanvasGroup)).transform;
        textRect.SetParent(canvasGo.transform, false);
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = textRect.offsetMax = Vector2.zero;
        wipeText = textRect.GetComponent<CanvasGroup>();
        wipeText.alpha = 0;
        wipeText.blocksRaycasts = false;
        var title = new GameObject("Title", typeof(RectTransform)).AddComponent<Text>();
        title.rectTransform.SetParent(textRect, false);
        title.rectTransform.sizeDelta = new Vector2(900, 110);
        title.rectTransform.anchoredPosition = new Vector2(0, 26);
        title.font = font;
        title.fontSize = 64;
        title.color = Cream;
        title.alignment = TextAnchor.MiddleCenter;
        title.text = "Whoops! You tripped.";
        var sub = new GameObject("Subtitle", typeof(RectTransform)).AddComponent<Text>();
        sub.rectTransform.SetParent(textRect, false);
        sub.rectTransform.sizeDelta = new Vector2(900, 50);
        sub.rectTransform.anchoredPosition = new Vector2(0, -42);
        sub.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        sub.fontSize = 24;
        sub.color = new Color(.93f, .77f, .47f);
        sub.alignment = TextAnchor.MiddleCenter;
        sub.text = "Back to the start of the fallen logs";
    }

    // The wipe covers the screen between x = from and x = to (0..1 of the width).
    private void SetWipe(float from, float to)
    {
        wipe.anchorMin = new Vector2(from, 0);
        wipe.anchorMax = new Vector2(to, 1);
        wipe.gameObject.SetActive(to > from);
    }

    // ---------- per frame ----------

    private void Update()
    {
        if (walker == null || Busy || Time.timeScale == 0) return;
        Vector3 feet = walker.transform.position;

        bool inPowder = false;
        foreach (var d in drifts)
        {
            float x = (feet.x - d.center.x) / d.rx, z = (feet.z - d.center.z) / d.rz;
            if (x * x + z * z < 1 && feet.y < d.top + .05f) { inPowder = true; break; }
        }
        walker.SpeedMultiplier = inPowder ? PowderSpeed : 1f;

        kick.transform.position = feet + Vector3.up * .15f;
        var emission = kick.emission;
        emission.rateOverTime = inPowder && walker.enabled && walker.IsMoving ? 30f : 0f;
        if (inPowder && !wasInPowder) kick.Emit(14); // plunging in
        wasInPowder = inPowder;

        if (walker.enabled && TouchingLog()) StartCoroutine(Trip());
    }

    private bool TouchingLog()
    {
        if (body == null) return false;
        float r = body.radius;
        Vector3 bottom = walker.transform.TransformPoint(body.center + Vector3.down * (body.height / 2 - r));
        Vector3 top = walker.transform.TransformPoint(body.center + Vector3.up * (body.height / 2 - r));
        int n = Physics.OverlapCapsuleNonAlloc(bottom, top, r, hits, ~0, QueryTriggerInteraction.Collide);
        for (int i = 0; i < n; i++)
            if (logs.Contains(hits[i])) return true;
        return false;
    }

    private IEnumerator Trip()
    {
        Busy = true;
        walker.enabled = false; // keeps the cursor locked, unlike SetControl
        walker.SpeedMultiplier = 1;
        var emission = kick.emission;
        emission.rateOverTime = 0;
        if (thud != null)
        {
            voice.pitch = Random.Range(.95f, 1.05f);
            voice.PlayOneShot(thud, StumbleVolume * WorkshopTitleMenu.SfxVolume);
        }

        // Stumble forward (the view pitches down) while the night-blue wipe sweeps across.
        var position = walker.transform.position;
        var facing = walker.transform.rotation;
        float pitch = walker.Pitch;
        for (float t = 0; t < 1; t += Time.unscaledDeltaTime / .28f)
        {
            float k = t * t;
            walker.Place(position, facing, Mathf.Lerp(pitch, 62f, Mathf.SmoothStep(0, 1, t)));
            SetWipe(0, k);
            wipeText.alpha = Mathf.Clamp01((t - .5f) * 2);
            yield return null;
        }
        SetWipe(0, 1);
        wipeText.alpha = 1;

        walker.Place(StartPoint, Quaternion.Euler(0, StartYaw, 0), 4f);
        wasInPowder = false;
        yield return new WaitForSecondsRealtime(.55f);

        for (float t = 0; t < 1; t += Time.unscaledDeltaTime / .3f)
        {
            float k = 1 - (1 - t) * (1 - t);
            SetWipe(k, 1);
            wipeText.alpha = 1 - Mathf.Clamp01(t * 2.5f);
            yield return null;
        }
        SetWipe(0, 0);
        wipeText.alpha = 0;
        walker.enabled = true;
        Busy = false;
    }

    private void OnDestroy() => Busy = false;
}
