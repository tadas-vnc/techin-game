using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// The Gauntlet: the tunnel out of the Muddle Maze climbs back up to the surface, and G. has packed
// everything from the earlier stages into it. In order, going up:
//   a ramp of powder drifts (half speed) under icicles that shake loose as you pass (IcicleField),
//   frozen pillars over a pit to jump between,
//   a floor full of holes with hexed signs beside them (HexSigns: confused, then you stumble in),
//   stone ledges over the pit with more icicles above,
// and at the top, where the tunnel ends in rock, a star shard on a pedestal. It's a fake: grab it and it
// turns to coal, with a note from G. that stays on the pedestal to be read again. Once the note's been read
// the ice sealing the side passage on the right cracks apart, and that passage leads out to Frostbite Path.
// Falling or getting hit sends you back to the bottom of the climb, which re-hangs the icicles and
// re-arms the signs.
// Geometry is the "Ascent | ..." part of ArtSource/IcicleCave.blend (Blender x = -Unity x, y = -Unity z).
internal sealed class AscentStage : MonoBehaviour
{
    public static bool Busy { get; private set; } // falling, knocked out, or reading G.'s note

    public const float MouthX = -288f;          // the cliff face (the side passage comes out through it)
    private const float Yaw = -90f;             // facing up the climb, toward the mouth
    private static readonly Vector3 ClimbStart = new(-239.3f, -5f, -15f);
    private static readonly Vector3 TopSave = new(-282.4f, .75f, -15f);
    private static readonly Vector3 CoalSave = new(-286.3f, 1f, -15f);
    private static readonly Vector3 Pedestal = new(-285f, 0, -15f);
    private const float StartedX = -238.6f;
    private const float ToppedX = -281.9f;
    private const float PitFromX = -251.8f;     // below the ramp the floor is solid; from here on there's a pit
    private static readonly Color Chasm = new(.03f, .04f, .08f, 1f);
    private static readonly Color Knocked = new(.09f, .13f, .22f, 1f);
    private static readonly Color CrystalLight = new(.5f, .78f, 1f);
    private static readonly Color Paper = new(.95f, .9f, .76f);
    private const float ReadRange = 2.1f;

    // Everything you can stand on past the ramp, as (from, to, top) along Blender x (= -Unity x).
    // Fall more than .7 m below the lowest surface near you and you've missed.
    private static readonly Vector3[] Footing =
    {
        new(251.6f, 252.2f, -2.6f),                                       // the top of the ramp
        new(253.05f, 254.55f, -2.25f), new(255.48f, 256.92f, -1.9f),      // frozen pillars
        new(257.85f, 259.35f, -1.55f), new(260.18f, 261.62f, -1.25f),
        new(262.6f, 272f, -1f),                                           // the floor with holes
        new(272.75f, 274.25f, -.7f), new(274.9f, 276.3f, -.35f),          // stone ledges
        new(277f, 278.4f, 0f), new(279.05f, 280.55f, .35f),
        new(281.6f, 292f, .75f),                                          // the top landing
    };

    private WorkshopWalker walker;
    private Camera eyes;
    private Font font;
    private ScreenWipe wipe;
    private AudioSource voice;
    private AudioClip hurt, fall, shardClip, thud, crack, paperOpen, paperClose;
    private IcicleField icicles;
    private HexSigns signs;
    private Material puff;
    private StarShard shard;
    private Renderer coal;
    private ParticleSystem soot;
    private GameObject note;
    private CanvasGroup noteGroup;
    private RectTransform notePaper;
    private bool noteOpen;
    private WorkshopTutorial tutorial;
    private Renderer noteOnCoal;
    private Transform exitIce;
    private Collider exitIceCollider;
    private ParticleSystem iceBurst;
    private AudioClip shake;

    public static AscentStage Begin(WorkshopWalker walker, Camera eyes, Font font, WorkshopTutorial tutorial)
    {
        var root = GameObject.Find("Icicle Cave");
        if (root == null) return null;
        var stage = new GameObject("Ascent Logic").AddComponent<AscentStage>();
        stage.walker = walker;
        stage.eyes = eyes;
        stage.font = font;
        stage.tutorial = tutorial;
        stage.Build(root.transform);
        return stage;
    }

    // ---------- setup ----------

    private void Build(Transform root)
    {
        voice = gameObject.AddComponent<AudioSource>();
        voice.playOnAwake = false;
        voice.spatialBlend = 0;
        voice.ignoreListenerPause = true;
        hurt = Resources.Load<AudioClip>("Cave/Hurt");
        fall = Resources.Load<AudioClip>("Cave/Fall");
        shardClip = Resources.Load<AudioClip>("Gate/KeyRestored");
        thud = Resources.Load<AudioClip>("Trail/Stumble");
        paperOpen = Resources.Load<AudioClip>("Letter/LetterOpen");
        paperClose = Resources.Load<AudioClip>("Letter/LetterClose");
        var shakes = Resources.LoadAll<AudioClip>("Cave/Shake");
        shake = shakes.Length > 0 ? shakes[0] : null;
        puff = Resources.Load<Material>("Materials/PowderPuff");
        icicles = new IcicleField(transform, puff);
        signs = new HexSigns(transform, walker, font, puff);
        crack = icicles.NextSmash();

        var icicleParts = new List<Transform>();
        var signParts = new List<Transform>();
        foreach (Transform child in root)
        {
            string n = child.name;
            if (!n.StartsWith("Ascent |")) continue;
            if (n == "Ascent | Tube" || n == "Ascent | Pit floor" || n == "Ascent | Pedestal" || n == "Ascent | Mound"
                || n == "Ascent | Cliff" || n == "Ascent | Side tunnel" || n == "Ascent | Dead end"
                || n.StartsWith("Ascent | Floor") || n.StartsWith("Ascent | Platform") || n.StartsWith("Ascent | Ledge"))
                child.gameObject.AddComponent<MeshCollider>();
            else if (n == "Ascent | Exit ice")
            {
                exitIce = child;
                exitIceCollider = child.gameObject.AddComponent<MeshCollider>();
            }
            else if (n == "Ascent | Coal note") noteOnCoal = child.GetComponent<Renderer>();
            else if (n.StartsWith("Ascent | Icicle")) icicleParts.Add(child);
            else if (n.StartsWith("Ascent | Sign")) signParts.Add(child);
            else if (n.StartsWith("Ascent | Glow crystals")) AddCrystalLight(child);
            else if (n.StartsWith("Ascent | Powder drift")) PowderDrifts.Add(child, puff);
            else if (n == "Ascent | Coal") coal = child.GetComponent<Renderer>();
            else if (n.StartsWith("Ascent | Hole shaft")) MakePitch(child);
            if (n == "Ascent | Floor holes") NoOutline(child); // its outline shell showed brown down inside the holes
            // The outcrop over the mouth throws the shade; everything inside is lit by the crystals.
            if (child.TryGetComponent<Renderer>(out var r) && n != "Ascent | Mound" && n != "Ascent | Cliff")
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        Physics.SyncTransforms();
        icicleParts.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
        foreach (var t in icicleParts) icicles.Add(t);
        signParts.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
        foreach (var t in signParts) signs.Add(t);

        var spot = Pedestal;
        spot.y = Ground(Pedestal) + .55f;
        shard = StarShard.Create(transform, "Star shard (fake)", spot, puff);
        soot = MakeSoot();
        iceBurst = MakeIceBurst();
        BuildNote();
        wipe = ScreenWipe.Create(transform, font);
        Restore();
    }

    // The shafts under the holes: plain black, whatever light reaches them, so a hole reads as a drop into the dark.
    private static Material pitchBlack;

    private static void MakePitch(Transform shaft)
    {
        if (!shaft.TryGetComponent<Renderer>(out var r)) return;
        if (pitchBlack == null)
        {
            // From the cave's own toon material (always in the build): black, no sun, no rim, no outline.
            var template = GameObject.Find("Ascent | Floor holes")?.GetComponent<Renderer>()?.sharedMaterial;
            pitchBlack = template != null ? new Material(template) : new Material(Shader.Find("Stolen Star/Toon"));
            pitchBlack.name = "Hole pitch black";
            pitchBlack.mainTexture = null;
            if (pitchBlack.HasProperty("_BaseColor")) pitchBlack.SetColor("_BaseColor", Color.black);
            if (pitchBlack.HasProperty("_EmissionColor")) pitchBlack.SetColor("_EmissionColor", Color.black);
            if (pitchBlack.HasProperty("_MainLightScale")) pitchBlack.SetFloat("_MainLightScale", 0f);
            if (pitchBlack.HasProperty("_Rim")) pitchBlack.SetFloat("_Rim", 0f);
            if (pitchBlack.HasProperty("_Spec")) pitchBlack.SetFloat("_Spec", 0f);
            pitchBlack.SetShaderPassEnabled("SRPDefaultUnlit", false);
        }
        var mats = r.sharedMaterials;
        for (int i = 0; i < mats.Length; i++) mats[i] = pitchBlack;
        r.sharedMaterials = mats;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    private static void NoOutline(Transform t)
    {
        if (!t.TryGetComponent<Renderer>(out var r)) return;
        var mats = r.sharedMaterials;
        for (int i = 0; i < mats.Length; i++)
        {
            if (mats[i] == null) continue;
            mats[i] = new Material(mats[i]) { name = mats[i].name + " (no outline)" };
            mats[i].SetShaderPassEnabled("SRPDefaultUnlit", false);
        }
        r.sharedMaterials = mats;
    }

    private void AddCrystalLight(Transform crystals)
    {
        var b = crystals.GetComponent<Renderer>().bounds;
        var light = new GameObject(crystals.name + " light").AddComponent<Light>();
        light.transform.SetParent(transform, false);
        light.transform.position = b.center + new Vector3(0, .2f, Mathf.Sign(-15f - b.center.z) * .6f);
        light.type = LightType.Point;
        light.color = CrystalLight;
        light.range = 7.5f;
        light.intensity = 2.4f;
        light.shadows = LightShadows.None;
    }

    private static float Ground(Vector3 p)
    {
        float best = float.NegativeInfinity;
        foreach (var hit in Physics.RaycastAll(new Vector3(p.x, p.y + 6f, p.z), Vector3.down, 14f, ~0, QueryTriggerInteraction.Ignore))
            if (!(hit.collider is CharacterController) && hit.point.y > best) best = hit.point.y;
        return float.IsNegativeInfinity(best) ? p.y : best;
    }

    // Black soot and G.'s green sparks when the "shard" turns.
    private ParticleSystem MakeSoot()
    {
        var ps = new GameObject("Coal soot").AddComponent<ParticleSystem>();
        ps.transform.SetParent(transform, false);
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(.8f, 1.6f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(.4f, 1.6f);
        main.startSize = new ParticleSystem.MinMaxCurve(.06f, .2f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(.12f, .11f, .12f, 1f), new Color(.3f, .85f, .25f, 1f));
        main.gravityModifier = -.08f;
        main.maxParticles = 200;
        var emission = ps.emission;
        emission.rateOverTime = 0;
        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = .15f;
        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.EaseInOut(0, .6f, 1, 1.8f));
        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
            new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .1f), new GradientAlphaKey(.8f, .5f), new GradientAlphaKey(0, 1) });
        fade.color = g;
        var pr = ps.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = puff;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return ps;
    }

    // Chips of ice when the seal on the side passage breaks.
    private ParticleSystem MakeIceBurst()
    {
        var ps = new GameObject("Exit ice burst").AddComponent<ParticleSystem>();
        ps.transform.SetParent(transform, false);
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(.6f, 1.3f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 4.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(.05f, .18f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(.75f, .92f, 1f, 1f), new Color(.45f, .95f, .4f, 1f));
        main.gravityModifier = 1.1f;
        main.maxParticles = 300;
        var emission = ps.emission;
        emission.rateOverTime = 0;
        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(2.2f, 3f, .3f);
        var pr = ps.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = puff;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return ps;
    }

    // ---------- G.'s note ----------

    private void BuildNote()
    {
        note = new GameObject("Coal note", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
        note.transform.SetParent(transform, false);
        var canvas = note.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 45;
        var scaler = note.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = .5f;
        noteGroup = note.GetComponent<CanvasGroup>();

        var dim = new GameObject("Dim", typeof(RectTransform)).AddComponent<Image>();
        dim.rectTransform.SetParent(note.transform, false);
        dim.rectTransform.anchorMin = Vector2.zero;
        dim.rectTransform.anchorMax = Vector2.one;
        dim.rectTransform.offsetMin = dim.rectTransform.offsetMax = Vector2.zero;
        dim.color = new Color(.02f, .03f, .02f, .62f);
        dim.raycastTarget = false;

        var paper = new GameObject("Paper", typeof(RectTransform)).AddComponent<Image>();
        notePaper = paper.rectTransform;
        notePaper.SetParent(note.transform, false);
        notePaper.sizeDelta = new Vector2(1060, 760);
        notePaper.anchoredPosition = new Vector2(0, 24);
        notePaper.localRotation = Quaternion.Euler(0, 0, -1.6f);
        paper.sprite = HudSprites.Rounded();
        paper.type = Image.Type.Sliced;
        paper.color = Paper;
        paper.raycastTarget = false;
        var edge = paper.gameObject.AddComponent<Outline>();
        edge.effectColor = new Color(.45f, .36f, .2f, .9f);
        edge.effectDistance = new Vector2(3, -3);

        // A sooty thumbprint in the corner. He handled the coal, after all.
        var smudge = new GameObject("Smudge", typeof(RectTransform)).AddComponent<Image>();
        smudge.rectTransform.SetParent(notePaper, false);
        smudge.rectTransform.anchorMin = smudge.rectTransform.anchorMax = new Vector2(0, 1);
        smudge.rectTransform.sizeDelta = new Vector2(70, 86);
        smudge.rectTransform.anchoredPosition = new Vector2(70, -74);
        smudge.rectTransform.localRotation = Quaternion.Euler(0, 0, 28);
        smudge.sprite = HudSprites.Rounded();
        smudge.type = Image.Type.Sliced;
        smudge.color = new Color(.1f, .09f, .09f, .32f);
        smudge.raycastTarget = false;

        var hand = GrinchHandwriting.Font(font);
        var rng = new System.Random(1227);
        GrinchHandwriting.Line(notePaper, hand, "HA! Fooled you, shard-snatcher!", 20, 62, 0, rng);
        GrinchHandwriting.Line(notePaper, hand, "That's no star - it's COAL. Fitting,", 112, 46, -10, rng);
        GrinchHandwriting.Line(notePaper, hand, "isn't it? Coal is what you get when", 176, 46, 8, rng);
        GrinchHandwriting.Line(notePaper, hand, "you're forgotten... I mean, NAUGHTY.", 240, 46, -4, rng);
        GrinchHandwriting.Line(notePaper, hand, "Fifty years ago, on a night like this,", 324, 46, 6, rng);
        GrinchHandwriting.Line(notePaper, hand, "somebody's letter never got an answer.", 388, 46, -8, rng);
        GrinchHandwriting.Line(notePaper, hand, "Ask the old man what he sent instead.", 452, 44, 4, rng);
        GrinchHandwriting.Line(notePaper, hand, "He remembers. Oh, he remembers.", 516, 46, -6, rng);
        GrinchHandwriting.Line(notePaper, hand, "Keep the coal.   - G.", 600, 58, 170, rng);

        var hint = new GameObject("Close hint", typeof(RectTransform)).AddComponent<Text>();
        hint.rectTransform.SetParent(note.transform, false);
        hint.rectTransform.anchorMin = hint.rectTransform.anchorMax = new Vector2(.5f, 0);
        hint.rectTransform.sizeDelta = new Vector2(600, 40);
        hint.rectTransform.anchoredPosition = new Vector2(0, 52);
        hint.font = font;
        hint.text = Loc.T("E  /  Esc   close");
        hint.fontSize = 22;
        hint.color = new Color(.85f, .88f, .8f, .85f);
        hint.alignment = TextAnchor.MiddleCenter;
        hint.raycastTarget = false;
        note.SetActive(false);
    }

    private IEnumerator FadeNote(bool open)
    {
        if (open) note.SetActive(true);
        for (float t = 0; t < 1; t += Time.unscaledDeltaTime / .25f)
        {
            float k = Mathf.SmoothStep(0, 1, open ? t : 1 - t);
            noteGroup.alpha = k;
            notePaper.localScale = Vector3.one * Mathf.Lerp(.9f, 1f, k);
            yield return null;
        }
        noteGroup.alpha = open ? 1 : 0;
        notePaper.localScale = Vector3.one;
        if (!open) note.SetActive(false);
    }

    // ---------- the fake shard ----------

    private IEnumerator TurnToCoal()
    {
        Busy = true;
        walker.enabled = false;
        walker.SpeedMultiplier = 1;
        signs.ClearConfusion();
        shard.Hold();
        var model = shard.Model;
        Vector3 home = model.position;
        Play(shardClip, .9f);

        // It rises toward you like the real ones did...
        for (float t = 0; t < 1; t += Time.deltaTime / .7f)
        {
            model.position = home + Vector3.up * Mathf.SmoothStep(0, .35f, t);
            model.Rotate(0, 260 * Time.deltaTime, 0, Space.World);
            yield return null;
        }
        // ...then stalls, shudders, and its light goes sickly green.
        home = model.position;
        Color gold = shard.Glow.color;
        for (float t = 0; t < 1; t += Time.deltaTime / 1.1f)
        {
            model.position = home + Random.insideUnitSphere * .025f * t;
            model.Rotate(0, 260 * (1 - t) * Time.deltaTime, 0, Space.World);
            shard.Glow.color = Color.Lerp(gold, HexSigns.Hex, t);
            shard.Glow.intensity = 2.2f + Mathf.Sin(t * 40f) * 1.2f * t;
            if (Random.value < .3f) { soot.transform.position = home; soot.Emit(2); }
            yield return null;
        }
        // Crack: the "shard" is gone, and a lump of coal thumps down onto the pedestal.
        Play(crack, 1f);
        soot.transform.position = home;
        soot.Emit(70);
        model.gameObject.SetActive(false);
        shard.Glow.enabled = false;
        GameProgress.Reach(Milestone.FakeShard, CoalSave, Yaw);

        coal.enabled = true;
        // (The lump's pivot is the model origin and its mesh already sits on the pedestal, so it only
        // ever moves straight up and down.)
        var lump = coal.transform;
        float y = home.y - (Ground(Pedestal) + .1f);
        for (float v = 0; y > 0; v += 14f * Time.deltaTime)
        {
            lump.localPosition = new Vector3(0, y, 0);
            yield return null;
            y -= v * Time.deltaTime;
        }
        lump.localPosition = Vector3.zero;
        Play(thud, .8f);
        soot.transform.position = Pedestal + Vector3.up * (Ground(Pedestal) + .1f);
        soot.Emit(20);
        yield return new WaitForSeconds(.9f);

        // And of course he left a note underneath it.
        if (noteOnCoal != null) noteOnCoal.enabled = true;
        yield return ReadNote();
        // Reading it breaks the seal on the side passage: that's the way out now.
        yield return OpenExit();
        walker.enabled = true;
        Busy = false;
    }

    private IEnumerator ReadNote()
    {
        Play(paperOpen, .9f);
        noteOpen = true;
        yield return FadeNote(true);
        while (noteOpen) yield return null;
        Play(paperClose, .9f);
        yield return FadeNote(false);
        yield return null; // let this frame's Esc pass before the pause menu listens again
    }

    private IEnumerator Reread()
    {
        Busy = true;
        walker.enabled = false;
        yield return ReadNote();
        walker.enabled = true;
        Busy = false;
    }

    // The ice plugging the passage on the right shudders, glows G.'s green, and bursts apart.
    private IEnumerator OpenExit()
    {
        if (exitIce == null || !exitIce.gameObject.activeSelf) yield break;
        Vector3 home = exitIce.localPosition;
        var r = exitIce.GetComponent<Renderer>();
        var block = new MaterialPropertyBlock();
        int emission = Shader.PropertyToID("_EmissionColor");
        Play(shake, 1f);
        for (float t = 0; t < 1; t += Time.deltaTime / .9f)
        {
            exitIce.localPosition = home + Random.insideUnitSphere * .03f * t;
            r.GetPropertyBlock(block);
            block.SetColor(emission, HexSigns.Hex * (t * t * 1.4f));
            r.SetPropertyBlock(block);
            yield return null;
        }
        Play(crack, 1f);
        iceBurst.transform.SetPositionAndRotation(r.bounds.center, exitIce.rotation);
        iceBurst.Emit(160);
        soot.transform.position = r.bounds.center;
        soot.Emit(30);
        exitIce.localPosition = home;
        r.SetPropertyBlock(null);
        exitIce.gameObject.SetActive(false);
        yield return new WaitForSeconds(.5f);
    }

    // ---------- falling / getting hit ----------

    private float LowestFooting(float bx)
    {
        float lowest = float.PositiveInfinity;
        foreach (var f in Footing)
            if (bx > f.x - 1.6f && bx < f.y + 1.6f) lowest = Mathf.Min(lowest, f.z);
        return lowest;
    }

    private IEnumerator SendBack(bool fellIn)
    {
        Busy = true;
        walker.enabled = false;
        walker.SpeedMultiplier = 1;
        signs.ClearConfusion();
        Vector3 p = walker.transform.position;
        var facing = walker.transform.rotation;
        float pitch = walker.Pitch;

        if (fellIn)
        {
            Play(fall, .9f);
            float v = 3f;
            for (float t = 0; t < .3f; t += Time.deltaTime)
            {
                v += 17f * Time.deltaTime;
                p.y -= v * Time.deltaTime;
                pitch = Mathf.Lerp(pitch, -40f, Time.deltaTime * 5f);
                walker.Place(p, facing, pitch);
                yield return null;
            }
        }
        else
        {
            Play(hurt, 1f);
            for (float t = 0; t < .22f; t += Time.deltaTime)
            {
                var shake = new Vector3(Random.Range(-1f, 1f), 0, Random.Range(-1f, 1f)) * .04f;
                walker.Place(p + shake, facing, pitch + 10f * (t / .22f) + Random.Range(-2f, 2f));
                yield return null;
            }
        }

        float startY = p.y, startPitch = walker.Pitch;
        yield return wipe.Run(fellIn ? "WHOOPS! Down into the dark." : "OUCH! An icicle got you.",
            "Back to the bottom of the Gauntlet", fellIn ? Chasm : Knocked,
            t =>
            {
                if (fellIn) walker.Place(new Vector3(p.x, startY - 7f * t * t, p.z), facing, Mathf.Lerp(startPitch, -55f, t));
                else walker.Place(new Vector3(p.x, Mathf.Lerp(startY, startY - .9f, t * t), p.z), facing, Mathf.Lerp(startPitch, 35f, t));
            },
            () =>
            {
                icicles.Reset();
                signs.ArmAll();
                walker.Place(ClimbStart + Vector3.up * .05f, Quaternion.Euler(0, Yaw, 0), 2f);
            },
            coverTime: .26f, hold: .3f, revealTime: .22f);
        walker.enabled = true;
        Busy = false;
    }

    private void Play(AudioClip clip, float volume)
    {
        if (clip != null) voice.PlayOneShot(clip, volume * WorkshopTitleMenu.SfxVolume);
    }

    // ---------- state ----------

    public void Restore()
    {
        StopAllCoroutines();
        Busy = false;
        noteOpen = false;
        if (note != null) note.SetActive(false);
        icicles.Reset();
        signs.ClearConfusion();
        signs.ArmAll();
        bool turned = GameProgress.Has(Milestone.FakeShard);
        if (shard != null) shard.Restore(turned);
        if (coal != null)
        {
            coal.enabled = turned;
            coal.transform.localPosition = Vector3.zero;
            coal.transform.localRotation = Quaternion.identity;
        }
        if (noteOnCoal != null) noteOnCoal.enabled = turned;
        if (exitIce != null)
        {
            exitIce.gameObject.SetActive(!turned);
            exitIce.GetComponent<Renderer>().SetPropertyBlock(null);
        }
    }

    private void Update()
    {
        if (walker == null || Time.timeScale == 0) return;
        if (noteOpen)
        {
            var keys = Keyboard.current;
            var mouse = Mouse.current;
            if ((keys != null && (keys.eKey.wasPressedThisFrame || keys.escapeKey.wasPressedThisFrame))
                || (mouse != null && mouse.leftButton.wasPressedThisFrame))
                noteOpen = false;
            return;
        }
        signs.Tick();
        if (Busy || !walker.enabled) return;
        Vector3 p = walker.transform.position;
        float bx = -p.x;
        if (bx < 238f || p.x < MouthX - 6f || p.z > -7.5f) return; // not in the Gauntlet
        if (BatBurrow.InTunnel(p)) return; // Batwing Burrow runs under here

        if (GameProgress.Has(Milestone.MazeSolved) && p.x < StartedX)
            GameProgress.Reach(Milestone.ClimbStarted, ClimbStart + Vector3.up * .05f, Yaw);
        if (GameProgress.Has(Milestone.ClimbStarted) && p.x < ToppedX && p.y > .4f)
            GameProgress.Reach(Milestone.ClimbTopped, TopSave + Vector3.up * .05f, Yaw);

        if (shard != null && shard.InReach(p, 1.05f))
        {
            StartCoroutine(TurnToCoal());
            return;
        }
        if (noteOnCoal != null && noteOnCoal.enabled && CanRead())
        {
            tutorial?.OfferPrompt("Read G.'s note");
            if (Keyboard.current?.eKey.wasPressedThisFrame == true)
            {
                StartCoroutine(Reread());
                return;
            }
        }
        if (p.x < PitFromX && p.x > MouthX && p.y < LowestFooting(bx) - .7f)
        {
            StartCoroutine(SendBack(true));
            return;
        }
        if (icicles.Update(p))
        {
            StartCoroutine(SendBack(false));
            return;
        }
        signs.Check(p);
    }

    private bool CanRead()
    {
        Vector3 eye = eyes.transform.position;
        Vector3 to = noteOnCoal.bounds.center - eye;
        return to.magnitude < ReadRange && Vector3.Dot(eyes.transform.forward, to.normalized) > .55f;
    }

    private void OnDestroy()
    {
        Busy = false;
        if (walker != null) { walker.Confused = false; walker.Roll = 0; }
    }
}
