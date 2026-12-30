using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Frostbite Path: the trail from the Gauntlet's side passage (which comes out under a rock hood on the
// south flank of the cave hill) west along the snowy valley toward the next stage.
// The first time you step out onto it, G.'s blizzard comes howling down the path and the snow on both
// sides freezes into a glowing, spiky crust, with drifts of it lying right across the trail. Unlike
// powder snow (which only slows you down), freezing snow freezes you solid: touch it and you're sent
// back to the start of the path. Stay on the trail and jump the drifts.
// Geometry is the "Path | ..." part of ArtSource/IcicleCave.blend (Blender x = -Unity x, y = -Unity z).
internal sealed class FrostbitePath : MonoBehaviour
{
    public static bool Busy { get; private set; } // the blizzard cutscene, or freezing solid

    private const float Yaw = 20f;                // facing along the start of the path
    private static readonly Vector3 PathStart = new(-279.3f, 3.66f, -0.05f);
    private const float StartS = 0f;               // trail distance of Centre[0] (one point per metre after)
    private const float BandFrom = -1.6f;          // the freezing snow starts here: back beside the hood, so there's no gap at the mouth
    private const float BandTo = 51.7f;            // ...and ends here (anywhere past the end of the trail measures as 52)
    private const float EndS = 49f;                // past the last drift: the path is crossed
    private const float ShardS = 51f;              // the third star shard floats here, over the end of the trail
    private const float SafeHalfWidth = 1.18f;     // feet further than this from the centre line touch the crust
    private const float CrustHeight = .2f;         // drifts across the trail stand this high
    private static readonly Color Frozen = new(.1f, .27f, .42f, 1f);
    private static readonly Color Ice = new(.72f, .9f, 1f);

    // Centre line of the trail, one point per metre (y = the trail surface).
    private static readonly Vector3[] Centre =
    {
        new(-279.90f, 3.27f, -1.60f), new(-279.56f, 3.40f, -0.66f), new(-279.20f, 3.59f, 0.27f), new(-278.85f, 3.72f, 1.21f), new(-278.45f, 3.83f, 2.13f),
        new(-277.96f, 3.94f, 3.00f), new(-277.42f, 4.06f, 3.84f), new(-276.84f, 4.18f, 4.65f), new(-276.19f, 4.30f, 5.41f), new(-275.47f, 4.42f, 6.11f),
        new(-274.72f, 4.53f, 6.77f), new(-273.93f, 4.62f, 7.38f), new(-273.09f, 4.70f, 7.93f), new(-272.21f, 4.76f, 8.40f), new(-271.29f, 4.81f, 8.80f),
        new(-270.35f, 4.84f, 9.14f), new(-269.40f, 4.86f, 9.43f), new(-268.43f, 4.86f, 9.69f), new(-267.46f, 4.83f, 9.92f), new(-266.48f, 4.78f, 10.11f),
        new(-265.49f, 4.72f, 10.26f), new(-264.50f, 4.64f, 10.39f), new(-263.50f, 4.55f, 10.50f), new(-262.51f, 4.46f, 10.60f), new(-261.51f, 4.38f, 10.68f),
        new(-260.51f, 4.28f, 10.74f), new(-259.51f, 4.18f, 10.79f), new(-258.52f, 4.06f, 10.83f), new(-257.52f, 3.93f, 10.86f), new(-256.52f, 3.78f, 10.90f),
        new(-255.52f, 3.63f, 10.94f), new(-254.52f, 3.47f, 10.97f), new(-253.52f, 3.32f, 11.01f), new(-252.52f, 3.16f, 11.04f), new(-251.52f, 3.00f, 11.07f),
        new(-250.52f, 2.86f, 11.10f), new(-249.52f, 2.72f, 11.13f), new(-248.52f, 2.60f, 11.17f), new(-247.52f, 2.49f, 11.20f), new(-246.52f, 2.38f, 11.23f),
        new(-245.52f, 2.28f, 11.27f), new(-244.52f, 2.17f, 11.30f), new(-243.52f, 2.06f, 11.33f), new(-242.52f, 1.96f, 11.37f), new(-241.52f, 1.85f, 11.40f),
        new(-240.53f, 1.75f, 11.43f), new(-239.53f, 1.64f, 11.47f), new(-238.53f, 1.54f, 11.50f), new(-237.53f, 1.43f, 11.53f), new(-236.53f, 1.33f, 11.57f),
        new(-235.53f, 1.22f, 11.60f), new(-234.53f, 1.12f, 11.63f), new(-233.53f, 1.03f, 11.67f),
    };

    // Drifts of freezing snow lying across the trail: (trail distance of the middle, half length).
    private static readonly Vector2[] Drifts =
    {
        new(7.5f, .28f), new(12.5f, .3f), new(17.5f, .33f), new(22.5f, .25f), new(24.8f, .25f),
        new(30f, .33f), new(35f, .28f), new(40f, .3f), new(42.4f, .25f), new(47.5f, .33f),
    };

    private struct Piece
    {
        public Transform t;
        public Renderer r;
        public float s;       // where along the trail it sits (for the order it freezes in)
    }

    private WorkshopWalker walker;
    private Camera eyes;
    private Font font;
    private ScreenWipe wipe;
    private AudioSource voice, wind;
    private AudioClip freeze, crackle, storming, freezing;
    private AudioClip[] crunch;
    private readonly List<Piece> pieces = new();
    private StarShard shard;
    private AudioClip shardClip;
    private ParticleSystem blizzard, mist, glints;
    private Material puff;
    private Image whiteout;
    private Image frost;
    private CanvasGroup caption;
    private Text captionTitle, captionDetail;
    private float storm;      // 0..1 how hard the blizzard is blowing right now
    private float stormGoal;
    private float mistClock, glintClock;
    private bool frozenOut;   // the freezing snow is showing

    public static FrostbitePath Begin(WorkshopWalker walker, Camera eyes, Font font)
    {
        var root = GameObject.Find("Icicle Cave");
        if (root == null) return null;
        var stage = new GameObject("Frostbite Path Logic").AddComponent<FrostbitePath>();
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
        wind = gameObject.AddComponent<AudioSource>();
        wind.playOnAwake = false;
        wind.spatialBlend = 0;
        wind.loop = true;
        wind.volume = 0;
        wind.clip = Resources.Load<AudioClip>("TitleAudio/soundreality-wind-blowing-457954");
        freeze = Resources.Load<AudioClip>("Path/Freeze");
        storming = Resources.Load<AudioClip>("Path/Blizzard");
        freezing = Resources.Load<AudioClip>("Path/Freezing");
        crunch = Resources.LoadAll<AudioClip>("Cave/Shake");
        var smashes = Resources.LoadAll<AudioClip>("Cave/Smash");
        crackle = smashes.Length > 0 ? smashes[0] : null;
        puff = Resources.Load<Material>("Materials/PowderPuff");

        foreach (Transform child in root)
        {
            string n = child.name;
            if (!n.StartsWith("Path |")) continue;
            var r = child.GetComponent<Renderer>();
            if (r != null) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (n == "Path | Trail")
            {
                child.gameObject.AddComponent<MeshCollider>();
                continue;
            }
            if (!n.StartsWith("Path | Freeze") || r == null) continue;
            pieces.Add(new Piece { t = child, r = r, s = TrailDistance(r.bounds.center, out _) });
        }
        pieces.Sort((a, b) => a.s.CompareTo(b.s));

        shardClip = Resources.Load<AudioClip>("Gate/KeyRestored");
        shard = StarShard.Create(transform, "Star shard 3", TrailPoint(ShardS) + Vector3.up * 1.15f, puff);

        blizzard = MakeBlizzard();
        mist = MakeMist();
        glints = MakeGlints();
        BuildOverlay();
        wipe = ScreenWipe.Create(transform, font);
        Restore();
    }

    private ParticleSystem MakeBlizzard()
    {
        var ps = new GameObject("Blizzard").AddComponent<ParticleSystem>();
        ps.transform.SetParent(transform, false);
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2f);
        main.startSpeed = 0;
        main.startSize = new ParticleSystem.MinMaxCurve(.05f, .15f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1, 1, 1, 1f), new Color(.85f, .93f, 1f, .8f));
        main.maxParticles = 4000;
        var emission = ps.emission;
        emission.rateOverTime = 0;
        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(20f, 10f, 20f);
        // Howling down off the far mountains, straight at you as you come out of the cave.
        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(-9f, -3f);
        vel.y = new ParticleSystem.MinMaxCurve(-4f, -1.5f);
        vel.z = new ParticleSystem.MinMaxCurve(-21f, -13f);
        var noise = ps.noise;
        noise.enabled = true;
        noise.strength = 1.6f;
        noise.frequency = .4f;
        var pr = ps.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = puff;
        pr.renderMode = ParticleSystemRenderMode.Stretch;
        pr.velocityScale = .045f;
        pr.lengthScale = 1.5f;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ps.Play();
        return ps;
    }

    // Cold blue haze creeping over the freezing snow. (Powder snow only ever gets white sparkles.)
    private ParticleSystem MakeMist()
    {
        var ps = new GameObject("Freezing mist").AddComponent<ParticleSystem>();
        ps.transform.SetParent(transform, false);
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(2.2f, 3.6f);
        main.startSpeed = 0;
        main.startSize = new ParticleSystem.MinMaxCurve(.6f, 1.4f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(.45f, .78f, 1f, .5f), new Color(.6f, .9f, 1f, .35f));
        main.maxParticles = 900;
        var emission = ps.emission;
        emission.rateOverTime = 0;
        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(-.2f, .3f);
        vel.y = new ParticleSystem.MinMaxCurve(.05f, .25f);
        vel.z = new ParticleSystem.MinMaxCurve(-.9f, -.2f);
        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.EaseInOut(0, .5f, 1, 1.5f));
        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
            new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .3f), new GradientAlphaKey(0, 1) });
        fade.color = g;
        var pr = ps.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = puff;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ps.Play();
        return ps;
    }

    private ParticleSystem MakeGlints()
    {
        var ps = new GameObject("Freezing glints").AddComponent<ParticleSystem>();
        ps.transform.SetParent(transform, false);
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(.5f, 1.1f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(.1f, .5f);
        main.startSize = new ParticleSystem.MinMaxCurve(.04f, .1f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(.4f, .85f, 1f, 1f), new Color(.85f, .97f, 1f, 1f));
        main.maxParticles = 600;
        var emission = ps.emission;
        emission.rateOverTime = 0;
        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
            new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .2f), new GradientAlphaKey(0, 1) });
        fade.color = g;
        var pr = ps.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = puff;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ps.Play();
        return ps;
    }

    private void BuildOverlay()
    {
        var go = new GameObject("Blizzard overlay", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        go.transform.SetParent(transform, false);
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 30;
        var scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = .5f;

        whiteout = FullScreen(go.transform, "Whiteout", new Color(.86f, .92f, 1f, 0));
        frost = FullScreen(go.transform, "Frost", new Color(.55f, .82f, 1f, 0));

        var cap = new GameObject("Caption", typeof(RectTransform), typeof(CanvasGroup));
        var rt = (RectTransform)cap.transform;
        rt.SetParent(go.transform, false);
        rt.anchorMin = rt.anchorMax = new Vector2(.5f, .5f);
        rt.anchoredPosition = new Vector2(0, 170);
        rt.sizeDelta = new Vector2(1500, 160);
        caption = cap.GetComponent<CanvasGroup>();
        var band = new GameObject("Band", typeof(RectTransform)).AddComponent<Image>();
        band.rectTransform.SetParent(rt, false);
        band.rectTransform.sizeDelta = new Vector2(1380, 170);
        band.sprite = HudSprites.Rounded();
        band.type = Image.Type.Sliced;
        band.color = new Color(.03f, .07f, .14f, .72f);
        band.raycastTarget = false;
        caption.alpha = 0;
        captionTitle = Label(rt, "Title", 64, new Vector2(0, 30), new Color(.93f, .98f, 1f));
        captionDetail = Label(rt, "Detail", 30, new Vector2(0, -36), new Color(.8f, .92f, 1f));
    }

    private static Image FullScreen(Transform parent, string name, Color c)
    {
        var img = new GameObject(name, typeof(RectTransform)).AddComponent<Image>();
        img.rectTransform.SetParent(parent, false);
        img.rectTransform.anchorMin = Vector2.zero;
        img.rectTransform.anchorMax = Vector2.one;
        img.rectTransform.offsetMin = img.rectTransform.offsetMax = Vector2.zero;
        img.color = c;
        img.raycastTarget = false;
        return img;
    }

    private Text Label(RectTransform parent, string name, int size, Vector2 pos, Color color)
    {
        var t = new GameObject(name, typeof(RectTransform)).AddComponent<Text>();
        t.rectTransform.SetParent(parent, false);
        t.rectTransform.sizeDelta = new Vector2(1340, size * 1.6f);
        t.rectTransform.anchoredPosition = pos;
        t.font = font;
        t.fontSize = size;
        t.color = color;
        t.alignment = TextAnchor.MiddleCenter;
        t.raycastTarget = false;
        var o = t.gameObject.AddComponent<Outline>();
        o.effectColor = new Color(.03f, .08f, .16f, .85f);
        o.effectDistance = new Vector2(2, -2);
        return TextFit.Shrink(t);
    }

    // ---------- where along the trail ----------

    // Distance along the trail of the point nearest to p, and how far p is from the centre line (flat).
    private static float TrailDistance(Vector3 p, out float off)
    {
        float best = float.PositiveInfinity, bestS = 0;
        off = float.PositiveInfinity;
        for (int i = 0; i < Centre.Length - 1; i++)
        {
            Vector2 a = new(Centre[i].x, Centre[i].z), b = new(Centre[i + 1].x, Centre[i + 1].z), q = new(p.x, p.z);
            Vector2 ab = b - a;
            // (the first piece runs on a few metres behind the trail start, back into the tunnel mouth)
            float t = Mathf.Clamp(Vector2.Dot(q - a, ab) / ab.sqrMagnitude, i == 0 ? -3f / ab.magnitude : 0f, 1f);
            float d = (a + ab * t - q).sqrMagnitude;
            if (d < best) { best = d; bestS = StartS + i + t * ab.magnitude; }
        }
        off = Mathf.Sqrt(best);
        return bestS;
    }

    private static float TrailHeight(float s)
    {
        float k = Mathf.Clamp(s - StartS, 0, Centre.Length - 1.001f);
        int i = (int)k;
        return Mathf.Lerp(Centre[i].y, Centre[i + 1].y, k - i);
    }

    private static Vector3 TrailPoint(float s)
    {
        float k = Mathf.Clamp(s - StartS, 0, Centre.Length - 1.001f);
        int i = (int)k;
        return Vector3.Lerp(Centre[i], Centre[i + 1], k - i);
    }

    // True if the feet are touching freezing snow.
    private static bool Touching(Vector3 feet)
    {
        if (BatBurrow.InTunnel(feet, BatBurrow.Length - 1.8f)) return false;
        float s = TrailDistance(feet, out float off);
        if (s < BandFrom || s > BandTo || off > 12f || feet.y < TrailHeight(s) - 2.5f) return false;
        if (off > SafeHalfWidth) return true;
        foreach (var d in Drifts)
            if (Mathf.Abs(s - d.x) < d.y + .08f && feet.y < TrailHeight(s) + CrustHeight) return true;
        return false;
    }

    private static bool OnPath(Vector3 p)
    {
        if (BatBurrow.InTunnel(p, BatBurrow.Length - 1.8f)) return false;
        float s = TrailDistance(p, out float off);
        return off < 14f && s < EndS + 8f && p.y > TrailHeight(s) - 1.2f; // (not back inside the cave)
    }

    // ---------- the blizzard ----------

    private void ShowFreezing(float rise)
    {
        frozenOut = rise > 0;
        foreach (var p in pieces)
        {
            p.r.enabled = rise > 0;
            p.t.localPosition = Vector3.down * (1 - rise) * .8f;
        }
    }

    private IEnumerator Blizzard()
    {
        Busy = true;
        walker.enabled = false;
        walker.SpeedMultiplier = 1;
        Vector3 at = walker.transform.position;
        float yaw0 = walker.transform.eulerAngles.y, pitch0 = walker.Pitch;
        Vector3 look = TrailPoint(14f) - (at + Vector3.up * 1.4f);
        float yaw1 = Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg;
        float pitch1 = 8f; // a little down along the trail

        if (!wind.isPlaying) wind.Play();
        Play(storming, 1f);

        // The wind picks up and the view turns down the path...
        for (float t = 0; t < 1; t += Time.deltaTime / 1.2f)
        {
            float k = Mathf.SmoothStep(0, 1, t);
            walker.Place(at, Quaternion.Euler(0, Mathf.LerpAngle(yaw0, yaw1, k), 0), Mathf.Lerp(pitch0, pitch1, k));
            stormGoal = storm = k;
            whiteout.color = new Color(.86f, .92f, 1f, .45f * k * k);
            yield return null;
        }
        Caption("BLIZZARD!", "G. has sent a storm down the path...", .8f);

        // ...and the snow beside the trail freezes, from the cave outward.
        Play(freezing, 1f);
        foreach (var p in pieces) { p.r.enabled = true; p.t.localPosition = Vector3.down * .8f; }
        frozenOut = true;
        float span = pieces.Count > 0 ? pieces[pieces.Count - 1].s - pieces[0].s : 1;
        float s0 = pieces.Count > 0 ? pieces[0].s : 0;
        int nextCrack = 0;
        const float Spread = 1.8f;
        for (float t = 0; t < Spread + .15f; t += Time.deltaTime)
        {
            float front = t / Spread;
            foreach (var p in pieces)
            {
                float k = Mathf.Clamp01((front - (p.s - s0) / span) / .14f);
                p.t.localPosition = Vector3.down * (1 - Mathf.SmoothStep(0, 1, k)) * .8f;
            }
            if (t > nextCrack * .4f && t < Spread)
            {
                nextCrack++;
                var src = TrailPoint(Mathf.Lerp(BandFrom, BandTo, front));
                for (int i = 0; i < 25; i++) EmitAround(src, glints, 0, 1.2f);
            }
            whiteout.color = new Color(.86f, .92f, 1f, Mathf.Lerp(.45f, .18f, Mathf.Clamp01(t / 1.2f)));
            yield return null;
        }
        ShowFreezing(1);
        GameProgress.Reach(Milestone.BlizzardHit, PathStart, Yaw);

        Caption("FREEZING SNOW!", "Stay on the path and jump the frozen drifts - one touch and you'll freeze solid.", 3.2f);
        // You're free to go as soon as the warning is up; the storm eases off around you while you walk.
        walker.enabled = true;
        Busy = false;
        StartCoroutine(EaseStorm());
    }

    private IEnumerator EaseStorm()
    {
        for (float t = 0; t < 1; t += Time.deltaTime / 1.2f)
        {
            stormGoal = storm = Mathf.Lerp(1, .35f, t);
            whiteout.color = new Color(.86f, .92f, 1f, Mathf.Lerp(.18f, 0, t));
            yield return null;
        }
        whiteout.color = Color.clear;
    }

    private Coroutine captionRun;

    private void Caption(string title, string detail, float hold)
    {
        captionTitle.text = Loc.T(title);
        captionDetail.text = Loc.T(detail);
        if (captionRun != null) StopCoroutine(captionRun);
        captionRun = StartCoroutine(ShowCaption(hold));
    }

    private IEnumerator ShowCaption(float hold)
    {
        for (float t = caption.alpha; t < 1; t += Time.deltaTime / .3f) { caption.alpha = t; yield return null; }
        caption.alpha = 1;
        yield return new WaitForSeconds(hold);
        for (float t = 1; t > 0; t -= Time.deltaTime / .6f) { caption.alpha = t; yield return null; }
        caption.alpha = 0;
        captionRun = null;
    }

    // ---------- freezing solid ----------

    private IEnumerator FreezeSolid()
    {
        Busy = true;
        walker.enabled = false;
        walker.SpeedMultiplier = 1;
        Play(freeze, 1f);
        Vector3 p = walker.transform.position;
        var facing = walker.transform.rotation;
        float pitch = walker.Pitch;
        for (int i = 0; i < 40; i++) EmitAround(p + Vector3.up * .2f, glints, 0, .5f);

        // Frost creeps over the view and you shiver to a stop.
        for (float t = 0; t < 1; t += Time.deltaTime / .3f)
        {
            var shiver = new Vector3(Random.Range(-1f, 1f), 0, Random.Range(-1f, 1f)) * .012f * (1 - t);
            walker.Place(p + shiver, facing, pitch + Random.Range(-1f, 1f) * (1 - t));
            frost.color = new Color(.55f, .82f, 1f, .55f * Mathf.SmoothStep(0, 1, t));
            yield return null;
        }

        yield return wipe.Run("FROZEN SOLID!", "Back to the start of Frostbite Path", Frozen,
            t => frost.color = new Color(.55f, .82f, 1f, .55f + .3f * t),
            () =>
            {
                frost.color = Color.clear;
                walker.Place(PathStart + Vector3.up * .05f, Quaternion.Euler(0, Yaw, 0), 4f);
            },
            coverTime: .16f, hold: .2f, revealTime: .2f);
        walker.enabled = true;
        Busy = false;
    }

    private void Play(AudioClip clip, float volume)
    {
        if (clip != null) voice.PlayOneShot(clip, volume * WorkshopTitleMenu.SfxVolume);
    }

    private static void EmitAround(Vector3 c, ParticleSystem ps, float lift, float radius)
    {
        var e = new ParticleSystem.EmitParams
        {
            position = c + new Vector3(Random.Range(-radius, radius), lift + Random.Range(0, .4f), Random.Range(-radius, radius)),
            applyShapeToPosition = false,
        };
        ps.Emit(e, 1);
    }

    // A random spot on the freezing snow beside the trail (or on a drift), near distance s.
    private static Vector3 OnCrust(float s)
    {
        s = Mathf.Clamp(s, BandFrom, BandTo);
        Vector3 a = TrailPoint(s - .5f), b = TrailPoint(s + .5f);
        Vector3 along = (b - a).normalized;
        Vector3 side = new(-along.z, 0, along.x);
        float lateral = Random.value < .12f ? Random.Range(-1.1f, 1.1f) : Mathf.Sign(Random.value - .5f) * Random.Range(1.5f, 5.5f);
        if (Mathf.Abs(lateral) < 1.2f)
        {
            // on a drift: snap to the nearest one
            float best = float.PositiveInfinity;
            foreach (var d in Drifts) if (Mathf.Abs(d.x - s) < Mathf.Abs(best - s)) best = d.x;
            Vector3 dp = TrailPoint(best);
            return dp + side * lateral + Vector3.up * .3f;
        }
        Vector3 c = TrailPoint(s);
        return c + side * lateral + Vector3.up * (.25f + Mathf.Abs(lateral) * .02f);
    }

    // ---------- state ----------

    public void Restore()
    {
        StopAllCoroutines();
        captionRun = null;
        Busy = false;
        caption.alpha = 0;
        whiteout.color = Color.clear;
        frost.color = Color.clear;
        ShowFreezing(GameProgress.Has(Milestone.BlizzardHit) ? 1 : 0);
        if (shard != null) shard.Restore(GameProgress.Has(Milestone.ThirdShard));
        storm = stormGoal = 0;
    }

    private void Update()
    {
        if (walker == null || Time.timeScale == 0) return;
        Vector3 p = walker.transform.position;
        bool here = OnPath(p);

        // Weather: the storm keeps blowing over the path once it's hit, and dies away inside.
        if (!Busy) stormGoal = here && GameProgress.Has(Milestone.BlizzardHit) ? .35f : 0;
        storm = Mathf.MoveTowards(storm, stormGoal, Time.deltaTime * .6f);
        var em = blizzard.emission;
        em.rateOverTime = storm * 2400f;
        blizzard.transform.position = eyes.transform.position + new Vector3(5f, 2f, 6f);
        wind.volume = Mathf.Clamp01(storm * 1.1f) * .9f * WorkshopTitleMenu.SfxVolume;
        if (storm <= 0 && wind.isPlaying) wind.Stop();
        else if (storm > 0 && !wind.isPlaying && wind.clip != null) wind.Play();

        if (frozenOut && (here || Busy))
        {
            float s = TrailDistance(p, out _);
            mistClock += Time.deltaTime * 60f;
            for (; mistClock >= 1; mistClock--)
            {
                var e = new ParticleSystem.EmitParams { position = OnCrust(s + Random.Range(-6f, 22f)), applyShapeToPosition = false };
                mist.Emit(e, 1);
            }
            glintClock += Time.deltaTime * 45f;
            for (; glintClock >= 1; glintClock--)
            {
                var e = new ParticleSystem.EmitParams { position = OnCrust(s + Random.Range(-4f, 16f)) + Vector3.up * .15f, applyShapeToPosition = false };
                glints.Emit(e, 1);
            }
        }

        if (Busy || !walker.enabled || AscentStage.Busy || BatBurrow.Busy || !here) return;

        if (!GameProgress.Has(Milestone.BlizzardHit))
        {
            if (GameProgress.Has(Milestone.BatsCleared) && TrailDistance(p, out float o) > 1.6f && o < 3f)
                StartCoroutine(Blizzard());
            return;
        }
        if (Touching(p))
        {
            StartCoroutine(FreezeSolid());
            return;
        }
        if (TrailDistance(p, out float off) >= EndS && off < 3f)
            GameProgress.Reach(Milestone.PathCrossed, TrailPoint(EndS + .3f) + Vector3.up * .05f, 90f);
        // (The trail is narrower than the reach, so there's no slipping past it.)
        if (GameProgress.Has(Milestone.PathCrossed) && shard != null && shard.InReach(p, 1.35f))
        {
            Play(shardClip, .9f);
            GameProgress.Reach(Milestone.ThirdShard, TrailPoint(ShardS) + Vector3.up * .05f, 90f);
            StartCoroutine(shard.Take(eyes));
        }
    }

    private void OnDestroy()
    {
        Busy = false;
    }
}
