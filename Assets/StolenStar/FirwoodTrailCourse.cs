using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// The Firwood Trail beyond the gate: a roped-off path with fallen logs to jump. Touching a log trips
// you and you tumble back to the start of the logs; powder drifts slow you to half speed.
// Geometry comes from ArtSource/FirwoodTrailCourse.blend ("Firwood Trail Course" in the scene).
// The trail carries on west through a rocky pass to the frozen lake (FrozenLakeStage).
internal sealed class FirwoodTrailCourse : MonoBehaviour
{
    public static bool Busy { get; private set; } // true during the trip transition

    // Where a trip sends you: just past the warning sign, facing the first log.
    private static readonly Vector3 StartPoint = new(-30.0f, .05f, -6.0f);
    private const float StartYaw = -90f;
    private const float CourseEntryX = -28.8f;          // passing the sign = arriving at the fallen logs
    private const float CourseClearedX = -81.2f;        // the last log is at x = -80
    private static readonly Vector3 ClearedPoint = new(-82.2f, .05f, -6.0f);

    // Rope fence lines (Unity XZ). Keep in sync with the .blend. Past x = -84 the frozen-lake model
    // brings its own walls.
    private static readonly Vector2[] North =
        { new(-13.2f, 2.05f), new(-19.6f, 1.9f), new(-24.0f, -1.4f), new(-28.2f, -3.5f), new(-84.0f, -3.5f) };
    private static readonly Vector2[] South =
        { new(-13.2f, -1.05f), new(-19.0f, -2.9f), new(-24.6f, -6.2f), new(-27.6f, -8.5f), new(-84.0f, -8.5f) };

    private const float PowderSpeed = .5f;
    // Grazing the snowy edge of a log doesn't count: the trip hitbox is a slimmer core inside the log
    // (radius ~.15 m of its ~.25 m) and stops short of the log ends.
    private const float LogGrace = .1f;
    private const float LogEndGrace = .25f;
    private const float StumbleVolume = .75f;

    private static readonly Color Ink = new(.24f, .14f, .08f);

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
    private ScreenWipe wipe;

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
        wipe = ScreenWipe.Create(transform, font);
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
    }

    private void AddLog(Transform log)
    {
        var mesh = log.GetComponent<MeshFilter>().sharedMesh.bounds; // local space; the log runs along local Z
        var capsule = log.gameObject.AddComponent<CapsuleCollider>();
        capsule.isTrigger = true;
        capsule.direction = 2;
        capsule.center = mesh.center;
        capsule.radius = Mathf.Min(mesh.size.x, mesh.size.y) / 2 - LogGrace;
        capsule.height = mesh.size.z - LogEndGrace * 2;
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
        var hand = GrinchHandwriting.Font(font);
        var rng = new System.Random(1223);
        string[] scrawl =
        {
            "Swept clear? HA! Not anymore. I piled up",
            "the powder myself - deep, soft and oh-so-SLOW.",
            "Wade right in and waddle at half speed, slowpoke.",
            "Tick-tock... midnight won't wait for you!",
        };
        for (int i = 0; i < scrawl.Length; i++)
            GrinchHandwriting.Line(rect, hand, scrawl[i], 600 + i * 80, 60, -8 + i * 6, rng);
        GrinchHandwriting.Line(rect, hand, "- G.   heh heh heh", 935, 66, 450, rng);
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
        image.color = GrinchHandwriting.Green;
        image.raycastTarget = false;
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

        if (!walker.enabled) return;
        if (TouchingLog()) { StartCoroutine(Trip()); return; }

        // Autosave checkpoints along the course.
        if (feet.x < CourseEntryX && feet.x > CourseClearedX && feet.z < -2.5f)
            GameProgress.Reach(Milestone.FallenLogs, StartPoint, StartYaw);
        else if (feet.x < CourseClearedX && feet.x > -84f && GameProgress.Has(Milestone.FallenLogs))
            GameProgress.Reach(Milestone.LogsCleared, ClearedPoint, StartYaw);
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

        // Stumble forward (the view pitches down) while the wipe sweeps across.
        var position = walker.transform.position;
        var facing = walker.transform.rotation;
        float pitch = walker.Pitch;
        yield return wipe.Run("Whoops! You tripped.", "Back to the start of the fallen logs", default,
            t => walker.Place(position, facing, Mathf.Lerp(pitch, 62f, Mathf.SmoothStep(0, 1, t))),
            () =>
            {
                walker.Place(StartPoint, Quaternion.Euler(0, StartYaw, 0), 4f);
                wasInPowder = false;
            });
        walker.enabled = true;
        Busy = false;
    }

    private void OnDestroy() => Busy = false;
}
