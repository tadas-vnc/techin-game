using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// The last fight, which isn't really one: you can't hurt G., and you don't want to. Get close enough to show him the
// old photo while he throws everything he's used on the way here at you:
//   - a roar that shoves you back unless you jump it or stand behind a pillar (the closer you are, the oftener),
//   - icicles shaken off the roof, and lumps of coal (shelter from the coal behind the pillars),
//   - from the second time on, green smoke out of the floor grates, and the third time round giant baubles too.
// Twice he looks away and leaps off; the third time he takes it. Five hearts, back to full each time he's seen it.
internal sealed partial class GrinchCave
{
    private const int Hearts = 5;
    private const float ShowRange = 2.8f, RingSpeed = 10f, RingFar = 17f;
    private const float SmokeRadius = 2.5f, SmokeWarn = 1.2f, SmokeLasts = 5f;

    private static readonly Vector2[] Perches = { new(12, 0), new(-3, 13), new(10, -11), new(-10, -10) }; // ahead of the middle, to its right
    private static readonly Vector2[] Pillars = { new(-8, 1), new(.5f, 6), new(1.5f, -6.5f), new(7, 6.5f), new(-3, -13.5f) };
    private static readonly Vector2[] Grates = { new(-12.5f, 4.5f), new(-4, -3), new(4, 1), new(5, 12), new(5.5f, -12), new(-7.5f, 9) };
    private const float PillarRadius = 1.15f;

    private sealed class Icicle { public Transform t; public Patch patch; public float clock = -1; public Vector3 to; }
    private sealed class Lump { public Transform t; public Patch patch; public Vector3 v; public bool live, held; public float clock; }
    private sealed class Cloud { public Vector3 at; public Patch patch; public float clock = -1; public float puffing; }
    private sealed class Ball { public Transform t; public Vector3 v; public bool live; public float age; public Color colour; }

    private sealed class Patch
    {
        public Transform root, fill;
        public void Show(Vector3 at, float radius) { root.position = at + Vector3.up * .03f; root.localScale = new Vector3(radius, 1, radius); root.gameObject.SetActive(true); Fill(0); }
        public void Fill(float k) { fill.localScale = new Vector3(Mathf.Max(.02f, k), 1, Mathf.Max(.02f, k)); }
        public void Hide() => root.gameObject.SetActive(false);
    }

    private GrinchCharacter grinch;
    private readonly List<Icicle> icicles = new();
    private readonly List<Lump> lumps = new();
    private readonly List<Cloud> clouds = new();
    private readonly List<Ball> balls = new();
    private ParticleSystem iceBits, glass, dust, smoke;
    private Transform ring;
    private float ringAt = -1;
    private Vector3 ringFrom;
    private bool ringDone;
    private bool fighting;
    private int round, hearts;
    private float nextIce, nextCoal, nextRoar, nextSmoke, nextBall, roaring, unhurt, breath, fled;
    private Vector3 lastFeet, drift;
    private Coroutine throwing, shouting;
    private AudioClip[] iceSmash;
    private AudioSource bossMusic;
    private float mix;
    public static float Music => Instance != null ? Instance.mix : 0; // how far this stage's music has taken over

    private CanvasGroup hud;
    private readonly Image[] heartIcons = new Image[Hearts];
    private readonly Image[] seenIcons = new Image[3];
    private Text tip, jump;
    private Image flash;
    private DialogueBox grinchTalk;

    private static Vector3 Arena(Vector2 at, float v = 0) => At(CentreS + at.x, at.y, v);

    // ---------- building ----------

    private void BuildBoss()
    {
        var rock = Paint("Lair pillar", new Color(.38f, .46f, .44f), .15f, false);
        for (int i = 0; i < Pillars.Length; i++)
        {
            var m = new MeshMaker();
            const int N = 11, Rows = 9;
            float top = Height(CentreS + Pillars[i].x) + 1;
            Vector3 P(int row, int k)
            {
                float h = row / (float)Rows, a = k % N * Mathf.PI * 2 / N;
                float r = PillarRadius * (1 + 1.1f * Mathf.Pow(Mathf.Abs(h - .42f) * 1.7f, 2.4f)) * (.86f + .26f * Mathf.PerlinNoise(k % N * .8f + i * 9, row * .9f + 20));
                return Arena(Pillars[i], h * top - .2f) + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * r;
            }
            for (int row = 0; row < Rows; row++)
                for (int k = 0; k < N; k++)
                {
                    var mid = (P(row, k) + P(row + 1, k + 1)) / 2;
                    var axis = Arena(Pillars[i], mid.y - Origin.y);
                    m.Quad(P(row, k), P(row + 1, k), P(row + 1, k + 1), P(row, k + 1), mid + (mid - axis) * 5);
                }
            Show("Pillar", m.Done("Pillar"), rock, false);
            var c = new GameObject("Pillar (solid)").AddComponent<CapsuleCollider>();
            c.transform.SetParent(transform, false);
            c.transform.position = Arena(Pillars[i], 4);
            c.radius = PillarRadius;
            c.height = 12;
        }
        for (int i = 0; i < 12; i++)
        {
            float a = (i + .5f) * 30f * Mathf.Deg2Rad;
            var dir = new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)); // (the way in is at +z, between the first and the last)
            Lantern(Arena(Vector2.zero, 3.1f), dir, 16f, 14f);
        }
        foreach (var at in new[] { new Vector2(-9, -6), new Vector2(-9, 7), new Vector2(7, -7), new Vector2(7, 7), new Vector2(-1, 0) })
            Lamp(Arena(at, 6.5f), new Color(.75f, .95f, .8f), 25f, 60f);

        iceBits = Burst("Ice bits", 1.3f, .06f, .22f);
        glass = Burst("Glass bits", 1.3f, .07f, .26f);
        dust = Burst("Lair dust", .3f, .3f, .9f);
        smoke = BuildSmoke();
        iceSmash = Resources.LoadAll<AudioClip>("Cave/Smash");

        // icicles: some just hang there, the rest come down
        var ice = Paint("Lair ice", new Color(.66f, .87f, .97f), .35f);
        var cone = Cone();
        var rng = new System.Random(11);
        for (int i = 0; i < 46; i++)
        {
            float a = (float)rng.NextDouble() * 6.283f, r = Mathf.Sqrt((float)rng.NextDouble()) * 18f, s = CentreS + Mathf.Cos(a) * r, u = Mathf.Sin(a) * r, h = 15;
            foreach (var hit in Physics.RaycastAll(At(s, u, 2), Vector3.up, 20f)) if (hit.collider.name == "Lair rock") h = hit.point.y - Origin.y;
            var t = Show("Hanging ice", cone, ice, false).transform;
            t.position = At(s, u, h + .2f);
            float size = .7f + (float)rng.NextDouble() * .9f;
            t.localScale = new Vector3(size, size * 1.5f, size);
        }
        for (int i = 0; i < 10; i++)
        {
            var t = Show("Falling ice", cone, ice, false).transform;
            t.localScale = new Vector3(1.5f, 1.5f, 1.5f);
            t.gameObject.SetActive(false);
            icicles.Add(new Icicle { t = t, patch = MakePatch(new Color(1f, .22f, .12f)) });
        }
        for (int i = 0; i < 5; i++)
        {
            var root = new GameObject("Thrown coal").transform;
            root.SetParent(transform, false);
            Coal(root, Vector3.zero, 1f, i * 70);
            root.gameObject.SetActive(false);
            lumps.Add(new Lump { t = root, patch = MakePatch(new Color(1f, .22f, .12f)) });
        }
        foreach (var g in Grates)
        {
            Put("Smoke grate", CentreS + g.x, g.y, .01f, 0);
            clouds.Add(new Cloud { at = Arena(g), patch = MakePatch(new Color(.4f, .95f, .2f)) });
        }
        var slope = Resources.Load<GameObject>("Props/BaubleSlope");
        for (int i = 0; i < 5; i++)
        {
            var b = new Ball { t = Piece(slope, "Ball " + "ABC"[i % 3], transform), colour = Wrap[i % Wrap.Length] };
            foreach (var r in b.t.GetComponentsInChildren<Renderer>())
            {
                var mats = r.sharedMaterials;
                for (int k = 0; k < mats.Length; k++) if (mats[k].name.StartsWith("Bauble main")) mats[k] = Paint("Lair bauble " + i % Wrap.Length, b.colour, .2f);
                r.sharedMaterials = mats;
            }
            b.t.gameObject.SetActive(false);
            balls.Add(b);
        }

        // the roar: a hoop of green light that runs out along the floor
        var hoop = new MeshMaker();
        for (int i = 0; i < 72; i++)
        {
            float a = i * Mathf.PI / 36, b = (i + 1) * Mathf.PI / 36;
            Vector3 p = new(Mathf.Cos(a), 0, Mathf.Sin(a)), q = new(Mathf.Cos(b), 0, Mathf.Sin(b));
            hoop.Quad(p, q, q + Vector3.up, p + Vector3.up, p * 9);
            hoop.Quad(p, q, q + Vector3.up, p + Vector3.up, Vector3.up * .5f);
        }
        ring = Show("Roar", hoop.Done("Roar"), StageKit.Glow("Roar", new Color(.55f, 1.5f, .25f)), false).transform;
        ring.gameObject.SetActive(false);

        grinch = GrinchCharacter.Create(transform, puff);
        if (grinch != null) { grinch.name = "G. at home"; DimAll(grinch.transform); Greener(); }

        bossMusic = gameObject.AddComponent<AudioSource>();
        bossMusic.clip = Undertunnels.Seamless("Undertunnels/ChaseMusic");
        bossMusic.loop = true;
        bossMusic.playOnAwake = false;
        grinchTalk = DialogueBox.Create(transform, font, "THE GRINCH", new Color(.04f, .08f, .035f), new Color(.6f, .9f, .3f), new Color(.2f, .38f, .08f),
            DialogueBox.MakeBlip("Grinch blip", 175f, .55f, .07f), .78f, .045f, .34f);
        BuildBossHud();
    }

    // His fur goes yellow in lamplight otherwise.
    private void Greener()
    {
        foreach (var r in grinch.GetComponentsInChildren<Renderer>(true))
            foreach (var m in r.sharedMaterials)
            {
                if (m == null || !m.HasProperty("_BaseColor")) continue;
                var c = m.GetColor("_BaseColor");
                if (c.g > c.r && c.g > c.b * 1.3f) m.SetColor("_BaseColor", new Color(c.r * .62f, c.g * .92f, c.b, c.a));
            }
    }

    private static Mesh Cone()
    {
        var m = new MeshMaker();
        const int N = 7;
        float[] h = { 0, -.35f, -.95f, -1.6f }, r = { .3f, .22f, .1f, 0 };
        Vector3 P(int row, int k) { float a = k % N * Mathf.PI * 2 / N + row * .2f; return new Vector3(Mathf.Cos(a) * r[row], h[row], Mathf.Sin(a) * r[row]); }
        for (int row = 0; row < 3; row++)
            for (int k = 0; k < N; k++)
            {
                var mid = (P(row, k) + P(row + 1, k + 1)) / 2;
                m.Quad(P(row, k), P(row + 1, k), P(row + 1, k + 1), P(row, k + 1), new Vector3(mid.x * 20, mid.y, mid.z * 20));
            }
        return m.Done("Lair icicle");
    }

    private Material patchLook;

    // A marked circle on the floor (1 m across its radius), with a see-through filling that grows.
    private Patch MakePatch(Color c)
    {
        patchLook ??= new Material(Resources.Load<Shader>("TitleSnowParticle")) { name = "Lair patch" };
        Mesh Disc(float from, float to, float alpha)
        {
            var m = new MeshMaker();
            for (int i = 0; i < 40; i++)
            {
                float a = i * Mathf.PI / 20, b = (i + 1) * Mathf.PI / 20;
                Vector3 p = new(Mathf.Cos(a), 0, Mathf.Sin(a)), q = new(Mathf.Cos(b), 0, Mathf.Sin(b));
                m.Quad(p * from, p * to, q * to, q * from, Vector3.up * 5);
            }
            var mesh = m.Done("Patch");
            var uv = new Vector2[mesh.vertexCount];
            var col = new Color[uv.Length];
            for (int i = 0; i < uv.Length; i++) { uv[i] = new Vector2(.5f, .5f); col[i] = new Color(c.r, c.g, c.b, alpha); }
            mesh.uv = uv;
            mesh.colors = col;
            return mesh;
        }
        var patch = new Patch { root = new GameObject("Landing patch").transform };
        patch.root.SetParent(transform, false);
        Show("Edge", Disc(.88f, 1f, .95f), patchLook, false, patch.root);
        patch.fill = Show("Filling", Disc(0, .9f, .45f), patchLook, false, patch.root).transform;
        patch.Hide();
        return patch;
    }

    private ParticleSystem BuildSmoke()
    {
        var ps = Burst("G.'s smoke", -.03f, 1.1f, 2.2f);
        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 1.9f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(.2f, .9f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0, 6.28f);
        main.maxParticles = 900;
        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
            new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(.8f, .2f), new GradientAlphaKey(.65f, .6f), new GradientAlphaKey(0, 1) });
        fade.color = g;
        ps.GetComponent<ParticleSystemRenderer>().sortMode = ParticleSystemSortMode.Distance;
        return ps;
    }

    private void BuildBossHud()
    {
        var canvas = StageKit.Overlay(transform, "Lair HUD", 23);
        canvas.GetComponent<GraphicRaycaster>().enabled = false;
        flash = StageKit.Fill(canvas.transform, "Hurt flash", new Vector2(.5f, .5f), Vector2.zero, Vector2.zero, Color.clear);
        flash.sprite = null;
        flash.rectTransform.anchorMin = Vector2.zero;
        flash.rectTransform.anchorMax = Vector2.one;
        flash.rectTransform.offsetMin = flash.rectTransform.offsetMax = Vector2.zero;
        var rt = StageKit.Rect(canvas.transform, "Lair", Vector2.zero, new Vector2(28, 28), new Vector2(660, 118));
        hud = rt.gameObject.AddComponent<CanvasGroup>();
        hud.alpha = 0;
        hud.blocksRaycasts = false;
        StageKit.Fill(rt, "Back", new Vector2(.5f, .5f), Vector2.zero, new Vector2(660, 118), StageKit.Ink);
        for (int i = 0; i < Hearts; i++)
        {
            heartIcons[i] = StageKit.Fill(rt, "Heart", new Vector2(.5f, 1), Vector2.zero, new Vector2(44, 44), Color.white);
            heartIcons[i].sprite = HudSprites.Heart();
            heartIcons[i].type = Image.Type.Simple;
            heartIcons[i].rectTransform.pivot = new Vector2(.5f, .5f);
            heartIcons[i].rectTransform.anchoredPosition = new Vector2(-282 + i * 52, -36);
        }
        // three little photos: how often he's seen it
        for (int i = 0; i < 3; i++)
        {
            var photo = StageKit.Fill(rt, "Photo", new Vector2(.5f, 1), Vector2.zero, new Vector2(54, 44), Color.white);
            photo.rectTransform.pivot = new Vector2(.5f, .5f);
            photo.rectTransform.anchoredPosition = new Vector2(150 + i * 66, -36);
            photo.rectTransform.localRotation = Quaternion.Euler(0, 0, i * 5 - 6);
            seenIcons[i] = photo;
        }
        tip = StageKit.Label(rt, font, "", 22, StageKit.Cream, TextAnchor.MiddleCenter, new Vector2(.5f, 0), new Vector2(0, 12), new Vector2(630, 32));
        jump = StageKit.Label(canvas.transform, font, "JUMP!", 60, new Color(.7f, 1f, .35f), TextAnchor.MiddleCenter, new Vector2(.5f, 0), new Vector2(0, 168), new Vector2(700, 76));
        StageKit.Outlined(jump);
        jump.gameObject.SetActive(false);
    }

    // ---------- state ----------

    private void RestoreBoss()
    {
        grinchTalk.Clear();
        Calm();
        hud.alpha = 0;
        flash.color = Color.clear;
        fighting = false;
        round = GameProgress.Has(Milestone.PhotoShownTwice) ? 2 : GameProgress.Has(Milestone.PhotoShown) ? 1 : 0;
        if (walker != null && PlayerInside) walker.SpeedMultiplier = 1;
        bool about = !GameProgress.Has(Milestone.TwelfthShard);
        if (grinch == null) return;
        grinch.Show(about);
        if (about) grinch.Stand(Arena(Perches[round]), -Ahead);
        grinch.RaiseSack = 0;
    }

    // Everything he's thrown, gone.
    private void Calm()
    {
        foreach (var i in icicles) { i.clock = -1; i.t.gameObject.SetActive(false); i.patch.Hide(); }
        foreach (var l in lumps) { l.live = l.held = false; l.t.gameObject.SetActive(false); l.patch.Hide(); }
        foreach (var c in clouds) { c.clock = -1; c.patch.Hide(); }
        foreach (var b in balls) { b.live = false; b.t.gameObject.SetActive(false); }
        if (throwing != null) StopCoroutine(throwing);
        throwing = null;
        // (or the end of what he was shouting would close his next line)
        if (shouting != null) { StopCoroutine(shouting); grinchTalk.Clear(); }
        shouting = null;
        ringAt = -1;
        ring.gameObject.SetActive(false);
        roaring = 0;
        breath = 0;
        jump.gameObject.SetActive(false);
        if (grinch != null) grinch.RaiseSack = 0;
    }

    private void Ready()
    {
        fighting = true;
        hearts = Hearts;
        unhurt = 1f;
        nextIce = 2.2f;
        nextCoal = 1.4f;
        nextRoar = 4.5f;
        nextSmoke = 3f;
        nextBall = 4f;
        fled = 0;
        knock = Vector3.zero;
        lastFeet = walker.transform.position;
        drift = Vector3.zero;
    }

    // Whichever of his places is furthest from you.
    private static Vector3 FarPerch(Vector3 p)
    {
        var best = Arena(Perches[0]);
        foreach (var at in Perches) if (Flat(Arena(at) - p).magnitude > Flat(best - p).magnitude) best = Arena(at);
        return best;
    }

    private static Vector3 Flat(Vector3 v) => new(v.x, 0, v.z);

    private static bool AtPillar(Vector3 p, float r)
    {
        foreach (var q in Pillars) if (Flat(p - Arena(q)).magnitude < PillarRadius + r) return true;
        return false;
    }

    // Is there a pillar between two places?
    private static bool Hidden(Vector3 a, Vector3 b)
    {
        var d = Flat(b - a);
        foreach (var q in Pillars)
        {
            var o = Flat(Arena(q) - a);
            float k = Vector3.Dot(o, d) / Mathf.Max(.01f, d.sqrMagnitude);
            if (k > .02f && k < 1f && (o - d * k).magnitude < PillarRadius) return true;
        }
        return false;
    }

    // ---------- every frame ----------

    private void AnimateMusic()
    {
        bool on = fighting && !cine && PlayerInside;
        mix = Mathf.MoveTowards(mix, on || ending ? 1 : 0, Time.unscaledDeltaTime / 1.5f); // (the ending has its own song: the cave's stays away)
        bossLevel = Mathf.MoveTowards(bossLevel, on ? 1 : 0, Time.unscaledDeltaTime / 1.5f);
        if (bossLevel > 0 && !bossMusic.isPlaying && bossMusic.clip != null) bossMusic.Play();
        else if (bossLevel <= 0 && bossMusic.isPlaying) bossMusic.Stop();
        bossMusic.volume = .5f * bossLevel * WorkshopTitleMenu.MusicVolume;
        AnimateEndMusic();
    }

    private float bossLevel;

    private void AnimateBoss(float dt, Vector3 p)
    {
        if (flash.color.a > 0) flash.color = Color.Lerp(flash.color, Color.clear, dt * 5f);
        hud.alpha = Mathf.MoveTowards(hud.alpha, fighting && !Busy ? 1 : 0, dt * 4f);
        if (SOf(p) < GateS - 8f && !cine) return;
        if (grinch != null && grinch.gameObject.activeSelf && !posed)
        {
            grinch.Talk = grinchTalk.Talk;
            grinch.Watch(grinchLook ?? p, dt);
        }
        if (!fighting) return;
        for (int i = 0; i < Hearts; i++)
        {
            bool full = i < hearts;
            heartIcons[i].color = full ? new Color(.93f, .22f, .26f) : new Color(1, 1, 1, .15f);
            heartIcons[i].rectTransform.localScale = Vector3.one * (full && hearts == 1 ? 1 + .12f * Mathf.Abs(Mathf.Sin(Time.time * 5f)) : 1);
        }
        for (int i = 0; i < 3; i++) seenIcons[i].color = i < round ? new Color(.95f, .85f, .6f) : new Color(1, 1, 1, .16f);
        bool playing = !Busy && walker.enabled;
        if (playing) drift = Vector3.Lerp(drift, Flat(p - lastFeet) / Mathf.Max(dt, .001f), 1 - Mathf.Exp(-5f * dt));
        lastFeet = p;
        unhurt -= dt;
        MoveIcicles(dt, p, playing);
        MoveLumps(dt, p, playing);
        MoveClouds(dt, p, playing);
        MoveBalls(dt, p, playing);
        MoveRing(dt, p, playing);
    }

    private void BossUpdate(Vector3 p, float dt)
    {
        if (GameProgress.Has(Milestone.TwelfthShard) || grinch == null) return;
        if (!fighting)
        {
            if (SOf(p) < 90.5f) tutorial?.OfferMarker(Arena(Perches[round], 3.4f), "G.");
            else scene = StartCoroutine(round == 0 ? Meet() : Again());
            return;
        }
        if (hearts <= 0) { scene = StartCoroutine(Lost()); return; }
        var g = grinch.transform.position;
        float far = Flat(p - g).magnitude;
        tip.text = Loc.T(far < 7f ? "Almost there! Jump over his roar!" : round == 0 ? "Get close to G. and show him the old photo" : round == 1 ? "He looked away! Show him again" : "He's wavering... once more!");
        tutorial?.OfferMarker(g + Vector3.up * 3.3f, "G.");

        if (far < ShowRange && !grinch.Busy)
        {
            tutorial?.OfferPrompt("Show him the old photo");
            if (Keyboard.current?.eKey.wasPressedThisFrame == true)
            {
                scene = StartCoroutine(round < 2 ? LooksAway() : Ending(true));
                return;
            }
        }
        // he makes a run for it when you're nearly there: once, and the last time round twice
        if (fled < (round == 2 ? 2 : 1) && far < 5.5f && !grinch.Busy && roaring <= 0)
        {
            shouting = StartCoroutine(Shout(fled > 0 ? "Why won't you just GO?" : round == 0 ? "Stay AWAY from me!" : "Leave me ALONE!"));
            fled++;
            StartCoroutine(grinch.Leap(FarPerch(p), 4.5f, 1.1f, p, () => Play("Needlewood/GrinchLand", .9f, 1, grinch.transform.position)));
            nextRoar = Mathf.Max(nextRoar, 1.6f);
        }

        // the roar
        nextRoar -= dt;
        if (roaring > 0)
        {
            roaring -= dt;
            grinch.RaiseSack = Mathf.MoveTowards(grinch.RaiseSack, 1, dt * 4f);
            if (roaring <= 0) Roar();
        }
        else
        {
            grinch.RaiseSack = Mathf.MoveTowards(grinch.RaiseSack, 0, dt * 2.5f);
            if (nextRoar <= 0 && !grinch.Busy && ringAt < 0)
            {
                roaring = .75f;
                nextRoar = far < 9f ? 3.1f - .2f * round : 6.5f;
                Play("Undertunnels/YetiGrumble", .8f, 1.5f, g);
            }
            else if (far < 9f) nextRoar = Mathf.Min(nextRoar, .9f + 1.2f * Mathf.InverseLerp(3f, 9f, far));
        }

        nextIce -= dt;
        if (nextIce <= 0)
        {
            nextIce = (3f - .4f * round) * Random.Range(.85f, 1.15f);
            int n = 2 + round;
            for (int i = 0; i < n; i++) DropIcicle(i == 0 ? p + drift * .7f : p + Quaternion.Euler(0, Random.Range(0, 360f), 0) * Vector3.forward * Random.Range(2f, 6.5f));
        }
        nextCoal -= dt;
        if (nextCoal <= 0 && !grinch.Busy && roaring <= 0 && far > 3.5f)
        {
            nextCoal = (2.9f - .45f * round) * Random.Range(.85f, 1.2f);
            Lob();
        }
        if (round >= 1)
        {
            nextSmoke -= dt;
            if (nextSmoke <= 0) { nextSmoke = round == 1 ? 6f : 5f; Smoke(p); }
        }
        if (round >= 2)
        {
            nextBall -= dt;
            if (nextBall <= 0) { nextBall = 4f * Random.Range(.8f, 1.2f); Roll(p); }
        }
    }

    private void Hurt(string sound = "Slope/Hit")
    {
        if (unhurt > 0 || !fighting) return;
        unhurt = 1.6f;
        hearts--;
        shake = 1;
        flash.color = new Color(.9f, .1f, .08f, .42f);
        Play(sound, .9f);
    }

    // ---------- the roar ----------

    private void Roar()
    {
        ringAt = .8f;
        ringDone = false;
        ringFrom = grinch.transform.position;
        ring.gameObject.SetActive(true);
        shake = Mathf.Max(shake, .35f);
        Play("Undertunnels/YetiRoar", .75f, 1.3f);
        Emit(dust, ringFrom + Vector3.up * .3f, 20, new Color(.7f, .85f, .6f, .6f));
    }

    private void MoveRing(float dt, Vector3 p, bool playing)
    {
        bool warn = playing && roaring > 0 && Flat(p - grinch.transform.position).magnitude < RingFar;
        if (ringAt >= 0)
        {
            ringAt += RingSpeed * dt;
            float h = .42f * Mathf.Clamp01((RingFar - ringAt) / 4f);
            ring.position = ringFrom + Vector3.up * .05f;
            ring.localScale = new Vector3(ringAt, h, ringAt);
            float d = Flat(p - ringFrom).magnitude;
            warn |= playing && !ringDone && ringAt < d && d < RingFar;
            if (playing && !ringDone && ringAt > d - .25f)
            {
                ringDone = true;
                if (ringAt < RingFar && p.y - Origin.y < .22f && !Hidden(ringFrom, p))
                {
                    var away = Flat(p - ringFrom);
                    knock = (away.sqrMagnitude > .01f ? away.normalized : -Ahead) * 17f;
                    shake = .8f;
                    Play("Undertunnels/Stumble", .9f);
                }
            }
            if (ringAt > RingFar) { ringAt = -1; ring.gameObject.SetActive(false); }
        }
        if (jump.gameObject.activeSelf != warn) jump.gameObject.SetActive(warn);
        if (warn) jump.rectTransform.localScale = Vector3.one * (1 + .1f * Mathf.Sin(Time.time * 22f));
    }

    // ---------- icicles ----------

    private const float IceWarn = 1.15f, IceFall = .42f, IceRadius = 1.05f;

    private void DropIcicle(Vector3 at)
    {
        var i = icicles.Find(x => x.clock < 0);
        if (i == null) return;
        var from = Arena(Vector2.zero);
        at = from + Vector3.ClampMagnitude(Flat(at - from), Radius - 2f);
        if (AtPillar(at, .7f)) return;
        i.to = at;
        i.clock = 0;
        i.patch.Show(at, IceRadius);
        i.t.gameObject.SetActive(false);
    }

    private void MoveIcicles(float dt, Vector3 p, bool playing)
    {
        foreach (var i in icicles)
        {
            if (i.clock < 0) continue;
            i.clock += dt;
            i.patch.Fill(Mathf.Clamp01(i.clock / (IceWarn + IceFall)));
            if (i.clock < IceWarn) continue;
            float k = (i.clock - IceWarn) / IceFall, top = Height(SOf(i.to));
            i.t.gameObject.SetActive(true);
            i.t.position = i.to + Vector3.up * (Mathf.Lerp(top, 0, k * k) + 2.3f);
            if (k < 1) continue;
            i.clock = -1;
            i.t.gameObject.SetActive(false);
            i.patch.Hide();
            Emit(iceBits, i.to + Vector3.up * .3f, 24, new Color(.8f, .94f, 1f));
            if (iceSmash.Length > 0 && WorkshopTitleMenu.SfxVolume > .01f) AudioSource.PlayClipAtPoint(iceSmash[Random.Range(0, iceSmash.Length)], i.to, .75f * WorkshopTitleMenu.SfxVolume);
            if (playing && Flat(p - i.to).magnitude < IceRadius + .1f) Hurt();
        }
    }

    // ---------- coal ----------

    private void Lob()
    {
        var l = lumps.Find(x => !x.live && !x.held);
        if (l == null) return;
        l.held = true;
        l.t.localScale = Vector3.one * .85f;
        l.t.position = grinch.Hand;
        l.t.gameObject.SetActive(true);
        throwing = StartCoroutine(grinch.Throw(l.t, hand =>
        {
            l.held = false;
            l.live = true;
            l.clock = 0;
            var me = walker.transform.position;
            float time = Mathf.Clamp(Flat(me - hand).magnitude / 14f, .6f, 1.35f);
            var to = me + drift * time * .75f;
            to.y = Origin.y + .35f;
            l.v = (to - hand) / time + Vector3.up * (.5f * 13f * time);
            l.t.position = hand;
            to.y = Origin.y;
            if (Flat(to - Arena(Vector2.zero)).magnitude < Radius - 1f) l.patch.Show(to, .8f);
            Play("Needlewood/CoalThrow", .8f, Random.Range(.95f, 1.1f), hand);
        }));
    }

    private void MoveLumps(float dt, Vector3 p, bool playing)
    {
        foreach (var l in lumps)
        {
            if (!l.live) continue;
            l.clock += dt;
            l.patch.Fill(Mathf.Clamp01(l.clock / 1.2f));
            l.v += Vector3.down * 13f * dt;
            l.t.position += l.v * dt;
            l.t.Rotate(300 * dt, 190 * dt, 0);
            var at = l.t.position;
            var body = p + Vector3.up * Mathf.Clamp(at.y - p.y, .2f, 1.3f);
            bool hit = playing && (at - body).magnitude < .62f;
            if (!hit && at.y > Origin.y + .15f && !AtPillar(at, .2f) && Flat(at - Arena(Vector2.zero)).magnitude < Radius + 1) continue;
            l.live = false;
            l.t.gameObject.SetActive(false);
            l.patch.Hide();
            Emit(soot, at, 16, new Color(.2f, .19f, .2f, .9f));
            Play("Needlewood/CoalImpact", .7f, Random.Range(.9f, 1.1f), at);
            if (hit) Hurt();
        }
    }

    // ---------- green smoke ----------

    private static readonly Color SmokeDark = new(.25f, .58f, .16f, 1), SmokeLight = new(.58f, .9f, .32f, 1);

    private void Smoke(Vector3 p)
    {
        // the two grates nearest you (the last time round, three)
        var near = new List<Cloud>(clouds);
        near.Sort((a, b) => Flat(a.at - p).sqrMagnitude.CompareTo(Flat(b.at - p).sqrMagnitude));
        for (int i = 0; i < 1 + round; i++)
        {
            if (near[i].clock >= 0) continue;
            near[i].clock = 0;
            near[i].patch.Show(near[i].at + Vector3.up * .1f, SmokeRadius);
        }
        Play("Smoke/Blast", .6f, .8f, near[0].at);
    }

    private void MoveClouds(float dt, Vector3 p, bool playing)
    {
        bool choking = false;
        foreach (var c in clouds)
        {
            if (c.clock < 0) continue;
            c.clock += dt;
            c.patch.Fill(Mathf.Clamp01(c.clock / SmokeWarn));
            bool thick = c.clock > SmokeWarn;
            if (thick && c.clock - dt <= SmokeWarn) Play("Smoke/Blast", .8f, 1f, c.at);
            if (c.clock < SmokeWarn + SmokeLasts - 1.2f)
                for (c.puffing += dt * (thick ? 34f : 9f); c.puffing > 1; c.puffing--)
                {
                    var spot = Random.insideUnitCircle * (thick ? SmokeRadius * .85f : .7f);
                    smoke.Emit(new ParticleSystem.EmitParams
                    {
                        position = c.at + new Vector3(spot.x, Random.Range(.2f, thick ? 1.9f : .5f), spot.y),
                        startColor = Color.Lerp(SmokeDark, SmokeLight, Random.value),
                        startSize = Random.Range(1f, 2.1f) * (thick ? 1 : .4f),
                        applyShapeToPosition = false,
                    }, 1);
                }
            if (thick && playing && Flat(p - c.at).magnitude < SmokeRadius) choking = true;
            if (c.clock > SmokeWarn + SmokeLasts) { c.clock = -1; c.patch.Hide(); }
        }
        if (choking)
        {
            if (breath == 0) Play("Smoke/Cough", .8f);
            breath += dt;
            flash.color = new Color(.35f, .7f, .2f, Mathf.Max(flash.color.a, .28f));
            if (breath > 1.5f) { breath = .2f; Hurt("Smoke/Cough"); }
        }
        else breath = Mathf.Max(0, breath - dt);
        walker.SpeedMultiplier = choking ? .55f : 1f;
    }

    // ---------- baubles ----------

    private void Roll(Vector3 p)
    {
        var b = balls.Find(x => !x.live);
        if (b == null) return;
        var mid = Arena(Vector2.zero);
        var from = mid + Quaternion.Euler(0, Random.Range(-55f, 55f), 0) * (Flat(grinch.transform.position - mid).normalized * (Radius - 2.2f));
        if (Flat(from - p).magnitude < 9f) from = mid - Flat(from - mid);
        b.live = true;
        b.age = 0;
        b.t.localScale = Vector3.one * .95f;
        b.t.position = from + Vector3.up * .95f;
        b.v = Flat(p + drift * .6f - from).normalized * 7.5f;
        b.t.gameObject.SetActive(true);
        Play("Slope/BaubleBounce", .8f, .8f, from);
    }

    private void MoveBalls(float dt, Vector3 p, bool playing)
    {
        foreach (var b in balls)
        {
            if (!b.live) continue;
            b.age += dt;
            b.t.position += b.v * dt;
            b.t.rotation = Quaternion.AngleAxis(b.v.magnitude * dt / .95f * Mathf.Rad2Deg, Vector3.Cross(Vector3.up, b.v)) * b.t.rotation;
            var at = b.t.position;
            var out_ = Flat(at - Arena(Vector2.zero));
            bool hit = playing && (at - (p + Vector3.up * .7f)).magnitude < 1.25f && p.y - Origin.y < 1.3f;
            if (!hit && !AtPillar(at, .6f) && !(out_.magnitude > Radius - 1.6f && Vector3.Dot(out_, b.v) > 0) && b.age < 9) continue;
            b.live = false;
            b.t.gameObject.SetActive(false);
            Emit(glass, at, 26, b.colour);
            Play("Slope/BaubleSmash", .7f, Random.Range(.9f, 1.15f), at);
            if (hit) Hurt();
        }
    }

    // ---------- scenes ----------

    private IEnumerator Shout(string line)
    {
        yield return grinchTalk.Say(line, false);
        yield return new WaitForSeconds(1.1f);
        yield return grinchTalk.Close();
    }

    private IEnumerator Meet()
    {
        Busy = true;
        walker.enabled = false;
        StartCoroutine(MoveGate(0));
        yield return TurnTo(grinch.transform.position + Vector3.up * 2.6f, .8f);
        yield return grinchTalk.Say("So. You climbed my mountain. You broke my machine. And now you're standing in my HOUSE.");
        yield return grinchTalk.Say("Santa sent an elf. Of course he did. He'd never come up here himself!");
        grinch.Laugh(1.6f);
        Play("Needlewood/GrinchLaugh", .8f);
        yield return grinchTalk.Say("Well, you can tell him nobody was in. GET OUT!");
        yield return grinchTalk.Close();
        Fight();
        caption.Show("GET CLOSE TO G.!", "You still have his old photo. Reach him and show it to him - he'll do anything to keep you away.", 5f);
    }

    private void Fight()
    {
        Ready();
        walker.enabled = true;
        Busy = false;
        scene = null;
    }

    private IEnumerator Again()
    {
        Busy = true;
        walker.enabled = false;
        if (gateUp > .5f) StartCoroutine(MoveGate(0));
        yield return TurnTo(grinch.transform.position + Vector3.up * 2.6f, .5f);
        Fight();
        caption.Show("ONCE MORE!", "Get close to G. and show him the old photo.", 3f);
    }

    private IEnumerator Lost()
    {
        Busy = true;
        walker.enabled = false;
        yield return wipe.Run("SENT PACKING!", "G. thinks that's the end of it. It isn't. Dust yourself off and try again!", default, null, () =>
        {
            Calm();
            grinch.Stand(Arena(Perches[round]), -Ahead);
            Put(91f);
        }, hold: 1.1f);
        Fight();
    }

    // He's seen it, and doesn't want to have.
    private IEnumerator LooksAway()
    {
        Busy = true;
        walker.enabled = false;
        Calm();
        yield return TurnTo(grinch.transform.position + Vector3.up * 2.75f, .35f);
        Play("Undertunnels/PhotoDrop", .9f);
        yield return HoldPhoto(1, .45f);
        if (round == 0)
        {
            yield return grinchTalk.Say("What's THAT supposed to be? Some old...");
            yield return grinchTalk.Say("...No. NO! Where did you... Get it AWAY from me!");
        }
        else
        {
            yield return grinchTalk.Say("I said get it away! It's a trick. It's one of HIS tricks!");
            yield return grinchTalk.Say("Nobody comes up here. Nobody EVER comes up here. Not in fifty years!");
        }
        yield return grinchTalk.Close();
        StartCoroutine(HoldPhoto(0, .25f));
        yield return TurnTo(grinch.transform.position + Vector3.up * 1.1f, .25f);
        round++;
        var me = walker.transform.position;
        walker.enabled = true;
        Busy = false;
        Play("Undertunnels/YetiRoar", .8f, 1.25f);
        knock = Flat(me - grinch.transform.position).normalized * 20f;
        shake = 1;
        scene = null;
        Ready();
        nextRoar = 5f;
        GameProgress.Reach(round == 1 ? Milestone.PhotoShown : Milestone.PhotoShownTwice, Spawn(Milestone.PhotoShown), SpawnYaw);
        StartCoroutine(grinch.Leap(FarPerch(me), 5f, 1.2f, me, () =>
        {
            shake = Mathf.Max(shake, .4f);
            Play("Needlewood/GrinchLand", 1f, 1, grinch.transform.position);
        }));
        if (round == 1) caption.Show("HE LOOKED AWAY!", "But his hands were shaking. Get to him again! Keep out of the green smoke.", 4.5f);
        else caption.Show("HE'S WAVERING!", "He almost took it. One more time - and watch out for the baubles!", 4.5f);
    }
}
