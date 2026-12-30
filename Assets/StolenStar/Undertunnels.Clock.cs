using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// G.'s cursed alarm clock, at the far end of Snore Hollow. While its curse lasts, everything in the hollow runs twice
// as fast (the snores, you, the icicles, the lot), and an iron gate keeps the tunnel beyond it shut. A star shard's
// light can break the curse: with the seventh in hand, stop the clock's three runaway hands at midnight one after
// another (E or SPACE as the lit hand crosses the green; miss, and the last one you stopped slips loose again).
// Then time runs true, the drawer under the clock springs open, and in it lies a photo taken fifty years ago:
// G. and Santa, arm in arm. Take it and the gate goes up.
internal sealed partial class Undertunnels
{
    private const float CursedSpeed = 2f;
    private const float ClockS = 198.2f, ClockU = 2.3f;
    private const float ExitGateS = 202.4f, IceWallS = 101.3f;
    private const float FaceHeight = 1.62f; // the middle of the dial (Props/CursedClock)

    // The three hands, in the order they're stopped: how fast each runs (degrees a second) and how far either side
    // of midnight still counts.
    private static readonly (string part, float speed, float zone)[] HandRules =
    {
        ("Hand hour", 120f, 20f), ("Hand minute", 170f, 17f), ("Hand second", 215f, 16f),
    };

    private sealed class ClockHand
    {
        public Transform t;
        public Quaternion rest;
        public Renderer look;
        public Material plain;
        public float angle;     // clockwise from midnight
    }

    private readonly ClockHand[] hands = new ClockHand[3];
    private Transform clock, clockHammer, clockDrawer, exitGate, iceWall;
    private Quaternion hammerRest;
    private Vector3 drawerShut;
    private GameObject drawerPhoto, zoneMark;
    private Mesh zoneMesh;
    private Light curseLight, photoLight;
    private AudioSource ticking;
    private Material handLit, handDone;
    private CanvasGroup clockHud;
    private Text clockHint;
    private readonly Image[] clockPips = new Image[3];
    private int stopped;            // hands stopped so far (while fixing it)
    private bool fixing;
    private float gateUp;           // 0 shut .. 1 raised
    private float shardHintAt;
    private bool speeding;
    private float speed = 1f;
    private GameObject photoView;
    private CanvasGroup photoGroup;
    private RectTransform photoPaper;
    private GameObject photoFront, photoBack;

    private static bool Cursed => !GameProgress.Has(Milestone.ClockFixed);

    // ---------- time ----------

    // Doubles the game's speed in the hollow while the clock is cursed. (Pausing sets the speed to 0 and resuming to
    // 1, so it's put back every frame.)
    private void UpdateSpeed(bool inside, Vector3 p)
    {
        if (Time.timeScale == 0) return;
        bool on = false;
        if (inside && !riding && Cursed)
        {
            float s = Along(p, out _, out _);
            on = s > HollowFrom + 3 && s < HollowTo;
        }
        if (!on && !speeding) return;
        speed = Mathf.MoveTowards(speed, on ? CursedSpeed : 1f, Time.unscaledDeltaTime * 1.4f);
        Time.timeScale = speed;
        speeding = on || speed > 1f;
    }

    private void NormalSpeed()
    {
        if (speeding && Time.timeScale != 0) Time.timeScale = 1f;
        speeding = false;
        speed = 1f;
    }

    // ---------- building ----------

    private void BuildClock()
    {
        clock = new GameObject("Cursed clock").transform;
        clock.SetParent(transform, false);
        var at = At(ClockS, ClockU);
        var toward = At(ClockS - 5f, 0) - at;
        toward.y = 0;
        clock.SetPositionAndRotation(at, Quaternion.LookRotation(toward));
        var prefab = Resources.Load<GameObject>("Props/CursedClock");
        var model = Instantiate(prefab, clock).transform;
        foreach (var r in model.GetComponentsInChildren<Renderer>())
        {
            // (its own colours, but lit like everything else down here)
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
                mats[i] = Paint(mats[i].name, mats[i].HasProperty("_BaseColor") ? mats[i].GetColor("_BaseColor") : mats[i].color, .15f, -1, true, .14f);
            r.sharedMaterials = mats;
        }
        handLit = Glowing("Clock hand lit", new Color(1f, .75f, .25f), new Color(1.1f, .65f, .15f), .2f);
        handDone = Glowing("Clock hand stopped", new Color(.45f, .85f, .4f), new Color(.2f, .55f, .18f), .2f);
        for (int i = 0; i < 3; i++)
        {
            var t = model.Find(HandRules[i].part);
            var r = t.GetComponent<Renderer>();
            hands[i] = new ClockHand { t = t, rest = t.rotation, look = r, plain = r.sharedMaterial, angle = 70f + i * 110f };
        }
        clockHammer = model.Find("Hammer");
        hammerRest = clockHammer.rotation;
        clockDrawer = model.Find("Drawer");
        drawerShut = clockDrawer.position;

        var solid = new GameObject("Clock (solid)").AddComponent<BoxCollider>();
        solid.transform.SetParent(clock, false);
        solid.transform.localPosition = new Vector3(0, 1.4f, 0);
        solid.size = new Vector3(2f, 2.8f, 1f);

        // the bit of the dial the hands have to stop in
        zoneMark = new GameObject("Midnight mark", typeof(MeshFilter), typeof(MeshRenderer));
        zoneMark.transform.SetParent(clock, false);
        zoneMark.transform.localPosition = new Vector3(0, FaceHeight, .297f);
        zoneMesh = new Mesh { name = "Midnight mark" };
        zoneMark.GetComponent<MeshFilter>().sharedMesh = zoneMesh;
        zoneMark.GetComponent<MeshRenderer>().sharedMaterial = Glowing("Midnight mark", new Color(.3f, .8f, .3f), new Color(.15f, .55f, .15f), .1f);
        zoneMark.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        zoneMark.GetComponent<MeshRenderer>().sharedMaterial.SetShaderPassEnabled("SRPDefaultUnlit", false);

        curseLight = ClockLight("Curse light", new Vector3(0, 1.7f, 1.5f), new Color(.45f, 1f, .35f), 9f);
        photoLight = ClockLight("Photo light", new Vector3(0, .9f, 1f), new Color(1f, .85f, .55f), 3f);

        // the photo, lying in the drawer
        drawerPhoto = GameObject.CreatePrimitive(PrimitiveType.Quad);
        drawerPhoto.name = "Old photo";
        Destroy(drawerPhoto.GetComponent<Collider>());
        drawerPhoto.transform.SetParent(clockDrawer, true);
        drawerPhoto.transform.SetPositionAndRotation(clock.TransformPoint(new Vector3(0, .32f, .2f)), clock.rotation * Quaternion.Euler(38f, 180f, 4f));
        SetWorldScale(drawerPhoto.transform, new Vector3(.5f, .42f, 1f));
        var picture = Paint("Old photo", Color.white, .1f, -1, false, .35f);
        picture.SetTexture("_BaseMap", Resources.Load<Texture2D>("Undertunnels/OldPhoto"));
        drawerPhoto.GetComponent<Renderer>().sharedMaterial = picture;

        ticking = clock.gameObject.AddComponent<AudioSource>();
        ticking.clip = Seamless("Undertunnels/ClockTick");
        ticking.loop = true;
        ticking.playOnAwake = false;
        ticking.spatialBlend = 1;
        ticking.minDistance = 3;
        ticking.maxDistance = 46;
        ticking.rolloffMode = AudioRolloffMode.Linear;

        // the iron gate across the way out
        var iron = Paint("Gate iron", new Color(.26f, .27f, .32f), .1f, .4f);
        exitGate = new GameObject("Hollow gate").transform;
        exitGate.SetParent(transform, false);
        exitGate.SetPositionAndRotation(At(ExitGateS, 0), Quaternion.Euler(0, YawAt(ExitGateS), 0));
        float half = HalfWidth(ExitGateS) + .8f, tall = Height(ExitGateS) + .3f;
        for (float x = -half; x <= half; x += .34f)
            StageKit.Part(PrimitiveType.Cube, exitGate, "Gate bar", new Vector3(x, tall / 2, 0), new Vector3(.08f, tall, .08f), iron);
        for (float y = .4f; y < tall; y += .85f)
            StageKit.Part(PrimitiveType.Cube, exitGate, "Gate rail", new Vector3(0, y, 0), new Vector3(half * 2, .09f, .11f), iron);
        var bars = new GameObject("Gate (solid)").AddComponent<BoxCollider>();
        bars.transform.SetParent(exitGate, false);
        bars.transform.localPosition = new Vector3(0, tall / 2, 0);
        bars.size = new Vector3(half * 2 + 1, tall + 1, .5f);

        // and back at the grotto: a wall of ice past the sixth shard, which only its light can shatter
        float wide = HalfWidth(IceWallS) * 2 + 2f, high = Height(IceWallS) + 1f;
        iceWall = StageKit.Box(transform, "Ice wall", At(IceWallS, 0, high / 2 - .4f), new Vector3(wide, high, .5f),
            Paint("Door ice", new Color(.6f, .85f, .95f), .3f, .7f), YawAt(IceWallS), true);
        BuildClockHud();
        BuildPhotoView();
    }

    private Light ClockLight(string name, Vector3 local, Color c, float range)
    {
        var l = new GameObject(name).AddComponent<Light>();
        l.transform.SetParent(clock, false);
        l.transform.localPosition = local;
        l.type = LightType.Point;
        l.color = c;
        l.range = range;
        l.intensity = 0;
        l.shadows = LightShadows.None;
        return l;
    }

    private static void SetWorldScale(Transform t, Vector3 size)
    {
        t.localScale = Vector3.one;
        var s = t.lossyScale;
        t.localScale = new Vector3(size.x / s.x, size.y / s.y, size.z / s.z);
    }

    // A slice of ring round midnight, `half` degrees either side.
    private void ShapeZone(float half)
    {
        const int N = 14;
        const float In = .70f, Out = .895f;
        var v = new Vector3[(N + 1) * 2];
        var n = new Vector3[v.Length];
        var t = new int[N * 6];
        for (int i = 0; i <= N; i++)
        {
            float a = Mathf.Lerp(-half, half, i / (float)N) * Mathf.Deg2Rad;
            // (seen from the front, the clock's right is on your left)
            var d = new Vector3(-Mathf.Sin(a), Mathf.Cos(a), 0);
            v[i * 2] = d * In;
            v[i * 2 + 1] = d * Out;
            n[i * 2] = n[i * 2 + 1] = Vector3.forward;
            if (i == N) break;
            int k = i * 6, b = i * 2;
            t[k] = b; t[k + 1] = b + 2; t[k + 2] = b + 1;
            t[k + 3] = b + 1; t[k + 4] = b + 2; t[k + 5] = b + 3;
        }
        if (Vector3.Dot(Vector3.Cross(v[t[1]] - v[t[0]], v[t[2]] - v[t[0]]), Vector3.forward) < 0)
            for (int i = 0; i < t.Length; i += 3) (t[i + 1], t[i + 2]) = (t[i + 2], t[i + 1]);
        zoneMesh.Clear();
        zoneMesh.vertices = v;
        zoneMesh.normals = n;
        zoneMesh.triangles = t;
        zoneMesh.RecalculateBounds();
    }

    private void BuildClockHud()
    {
        var canvas = StageKit.Overlay(transform, "Clock HUD", 25);
        canvas.GetComponent<GraphicRaycaster>().enabled = false;
        var rt = StageKit.Rect(canvas.transform, "Clock", new Vector2(.5f, 0), new Vector2(0, 36), new Vector2(900, 128));
        clockHud = rt.gameObject.AddComponent<CanvasGroup>();
        clockHud.alpha = 0;
        clockHud.blocksRaycasts = false;
        StageKit.Fill(rt, "Back", new Vector2(.5f, .5f), Vector2.zero, new Vector2(900, 128), StageKit.Ink);
        for (int i = 0; i < 3; i++)
            clockPips[i] = StageKit.Fill(rt, "Pip", new Vector2(.5f, 1), new Vector2((i - 1) * 74, -14), new Vector2(62, 12), StageKit.Muted);
        clockHint = StageKit.Label(rt, font, "", 28, StageKit.Cream, TextAnchor.MiddleCenter, new Vector2(.5f, .5f), new Vector2(0, 2), new Vector2(870, 40));
        StageKit.Label(rt, font, "E / SPACE  stop the hand   ·   Esc  step back", 19, StageKit.Muted, TextAnchor.MiddleCenter, new Vector2(.5f, 0), new Vector2(0, 10), new Vector2(870, 28));
    }

    private void BuildPhotoView()
    {
        var canvas = StageKit.Overlay(transform, "Old photo view", 45);
        canvas.GetComponent<GraphicRaycaster>().enabled = false;
        photoView = canvas.gameObject;
        photoGroup = photoView.AddComponent<CanvasGroup>();
        var dim = StageKit.Rect(canvas.transform, "Dim", new Vector2(.5f, .5f), Vector2.zero, new Vector2(4000, 3000)).gameObject.AddComponent<Image>();
        dim.color = new Color(.02f, .02f, .03f, .78f);
        dim.raycastTarget = false;
        var size = new Vector2(1316, 1108) * .64f;
        photoPaper = StageKit.Rect(canvas.transform, "Photo", new Vector2(.5f, .5f), new Vector2(0, -14), size);
        photoPaper.localRotation = Quaternion.Euler(0, 0, -1.6f);
        var tex = Resources.Load<Texture2D>("Undertunnels/OldPhoto");
        var hand = GrinchHandwriting.Font(font);

        photoFront = StageKit.Rect(photoPaper, "Front", new Vector2(.5f, .5f), Vector2.zero, size).gameObject;
        var front = photoFront.AddComponent<RawImage>();
        front.texture = tex;
        front.raycastTarget = false;
        GrinchHandwriting.Line((RectTransform)photoFront.transform, hand, "Me and S.  The best winter.", 618, 40, 30, new System.Random(50));

        photoBack = StageKit.Rect(photoPaper, "Back", new Vector2(.5f, .5f), Vector2.zero, size).gameObject;
        var back = photoBack.AddComponent<Image>();
        back.sprite = HudSprites.Rounded();
        back.type = Image.Type.Sliced;
        back.color = new Color(.87f, .82f, .69f);
        back.raycastTarget = false;
        var rng = new System.Random(51);
        var lines = new[]
        {
            ("Fifty years ago. He had two printed:", 46), ("one for him, one for me.", 46), ("Mine still hangs in my cave.", 46),
            ("This one I found out in the snow,", 46), ("the winter I was told not to come.", 46), ("So I made winter run twice as fast.   - G.", 44),
        };
        for (int i = 0; i < lines.Length; i++)
            GrinchHandwriting.Line((RectTransform)photoBack.transform, hand, lines[i].Item1, 60 + i * 88, lines[i].Item2, (i * 7) % 5 * 6 - 12, rng);
        StageKit.Label(canvas.transform, font, "E   turn over  /  close", 22, new Color(.85f, .88f, .8f, .9f), TextAnchor.MiddleCenter, new Vector2(.5f, 0), new Vector2(0, 26), new Vector2(700, 34));
        photoView.SetActive(false);
    }

    // ---------- state ----------

    private void RestoreClock()
    {
        fixing = false;
        stopped = 0;
        zoneMark.SetActive(false);
        clockHud.alpha = 0;
        photoView.SetActive(false);
        bool mended = !Cursed, found = GameProgress.Has(Milestone.PhotoFound);
        for (int i = 0; i < 3; i++)
        {
            hands[i].look.sharedMaterial = hands[i].plain;
            if (mended) hands[i].angle = 0;
        }
        SetDrawer(mended ? 1 : 0);
        drawerPhoto.SetActive(mended && !found);
        SetGate(found ? 1 : 0);
        iceWall.gameObject.SetActive(!GameProgress.Has(Milestone.SixthShard));
        PoseHands();
    }

    // A save made on the far side of something that should still be shut (from before it was there).
    private static bool PastShutGate(float s) =>
        s > IceWallS - .6f && !GameProgress.Has(Milestone.SixthShard) || s > ExitGateS - .6f && !GameProgress.Has(Milestone.PhotoFound) ||
        // (the chase starts over from the platform, and once it's done the tunnel has fallen in)
        s > ChaseFrom - 6 && !GameProgress.Has(Milestone.EighthShard) || s > RideTo && s < ChaseTo && GameProgress.Has(Milestone.EighthShard);

    private void SetDrawer(float open) => clockDrawer.position = drawerShut + clock.forward * (.36f * open);

    private void SetGate(float up)
    {
        gateUp = up;
        exitGate.position = At(ExitGateS, 0) + Vector3.up * ((Height(ExitGateS) + 1.2f) * up);
        exitGate.gameObject.SetActive(up < 1);
    }

    private void PoseHands()
    {
        foreach (var h in hands) h.t.rotation = Quaternion.AngleAxis(h.angle, clock.forward) * h.rest;
    }

    private void AnimateClock()
    {
        if (clock == null) return;
        float s = walker != null && PlayerInside ? Along(walker.transform.position, out _, out _) : -100;
        bool near = s > HollowFrom - 6 && s < HollowTo + 12;
        if (!near)
        {
            if (ticking.isPlaying) ticking.Stop();
            return;
        }
        float t = Time.time;
        bool cursed = Cursed;
        if (!ticking.isPlaying && ticking.clip != null) ticking.Play();
        ticking.pitch = Mathf.MoveTowards(ticking.pitch, cursed ? 2.1f : .95f, Time.unscaledDeltaTime * 1.2f);
        ticking.volume = (cursed ? .55f : .3f) * WorkshopTitleMenu.SfxVolume * (Time.timeScale == 0 ? 0 : 1);
        curseLight.intensity = cursed ? (fixing ? .45f : .8f) * (4.5f + 1.3f * Mathf.Sin(t * 5f) + .6f * Mathf.Sin(t * 17f)) : 0;
        photoLight.intensity = drawerPhoto.activeSelf ? 2.4f + .5f * Mathf.Sin(t * 3f) : 0;
        clockHammer.rotation = Quaternion.AngleAxis(cursed ? 14f * Mathf.Sin(t * 23f) : 0, clock.forward) * hammerRest;
        if (cursed && !fixing)
        {
            hands[0].angle += 95f * Time.deltaTime;
            hands[1].angle += 330f * Time.deltaTime;
            hands[2].angle += 760f * Time.deltaTime;
        }
        else if (!cursed) hands[2].angle = Mathf.Floor(t) * 6f; // (just the second hand, ticking round quietly)
        PoseHands();
    }

    // ---------- playing it ----------

    // The clock's part of the hollow, once the seventh shard is in hand. True if it has offered something to do.
    private void ClockUpdate(Vector3 p)
    {
        var d = clock.position + clock.forward * .9f - p;
        d.y = 0;
        bool close = d.magnitude < 2.1f;
        if (Cursed)
        {
            tutorial?.OfferMarker(clock.position + Vector3.up * 3.6f, "Cursed clock");
            if (!close) return;
            tutorial?.OfferPrompt("Fix the cursed clock");
            if (Keyboard.current?.eKey.wasPressedThisFrame == true) scene = StartCoroutine(FixClock());
            return;
        }
        if (!GameProgress.Has(Milestone.PhotoFound))
        {
            tutorial?.OfferMarker(drawerPhoto.transform.position + Vector3.up * .45f, "Clock drawer");
            if (!close) return;
            tutorial?.OfferPrompt("Take the old photo");
            if (Keyboard.current?.eKey.wasPressedThisFrame == true) scene = StartCoroutine(FindPhoto());
            return;
        }
        tutorial?.OfferMarker(At(HollowTo + 2, 0, 1.6f), "Onwards");
    }

    // At the clock without the shard: it can't be broken yet.
    private void ClockTooSoon(Vector3 p)
    {
        var d = clock.position - p;
        d.y = 0;
        if (d.magnitude > 3.2f || Time.unscaledTime < shardHintAt) return;
        shardHintAt = Time.unscaledTime + 9f;
        caption.Show("G.'S CURSED CLOCK", "Only the light of a star shard can break the curse... and Mumbles is sitting on one.", 4.5f);
    }

    private static bool StopPressed()
    {
        var keys = Keyboard.current;
        return keys != null && (keys.eKey.wasPressedThisFrame || keys.spaceKey.wasPressedThisFrame) || Mouse.current?.leftButton.wasPressedThisFrame == true;
    }

    // The hands are timed in real seconds, so the curse doesn't double them as well.
    private IEnumerator FixClock()
    {
        Busy = true;
        walker.enabled = false;
        caption.Hide();
        fixing = true;
        stopped = 0;
        // step up to it and look it in the face
        var from = walker.transform.position;
        var rot = walker.transform.rotation;
        float pitch = walker.Pitch;
        var stand = clock.position + clock.forward * 2.9f;
        stand.y = from.y;
        var face = Quaternion.LookRotation(-clock.forward);
        float lookUp = -Mathf.Atan2(clock.position.y + FaceHeight + .1f - (stand.y + 1.24f), 2.6f) * Mathf.Rad2Deg;
        for (float t = 0; t < 1; t += Time.unscaledDeltaTime / .5f)
        {
            float e = Mathf.SmoothStep(0, 1, t);
            walker.Place(Vector3.Lerp(from, stand, e), Quaternion.Slerp(rot, face, e), Mathf.Lerp(pitch, lookUp, e));
            clockHud.alpha = t;
            yield return null;
        }
        walker.Place(stand, face, lookUp);
        clockHud.alpha = 1;
        zoneMark.SetActive(true);
        ShowHands("Stop the lit hand at midnight!");

        float way = 1, turnIn = 2f, shake = 0;
        bool left = false;
        hands[0].angle = 180;
        while (stopped < 3)
        {
            yield return null;
            if (Time.timeScale == 0) continue;
            float dt = Time.unscaledDeltaTime;
            var h = hands[stopped];
            var rule = HandRules[stopped];
            h.angle += rule.speed * way * dt;
            float off = Mathf.DeltaAngle(0, h.angle);
            // the ones still to come twitch where they are; the last hand keeps changing its mind which way to go
            for (int i = stopped + 1; i < 3; i++) hands[i].angle += Mathf.Sin(Time.unscaledTime * 31f + i) * 40f * dt;
            turnIn -= dt;
            if (stopped == 2 && turnIn <= 0 && Mathf.Abs(off) > 70f)
            {
                way = -way;
                turnIn = Random.Range(1.3f, 2.6f);
            }
            shake = Mathf.Max(0, shake - dt * 2.5f);
            walker.Roll = Mathf.Sin(Time.unscaledTime * 45f) * 2.2f * shake;
            walker.Place(stand, face, lookUp);
            if (Keyboard.current?.escapeKey.wasPressedThisFrame == true) { left = true; break; }
            if (!StopPressed()) continue;
            if (Mathf.Abs(off) <= rule.zone + 2f)
            {
                h.angle = 0;
                stopped++;
                way = 1;
                turnIn = 2f;
                PlayClip("Undertunnels/ClockLock", .9f, .9f + stopped * .1f);
                if (stopped < 3)
                {
                    hands[stopped].angle = 180;
                    ShowHands(stopped == 1 ? "One! Now the next hand." : "Two! The last one keeps changing its mind...");
                }
            }
            else
            {
                PlayClip("Undertunnels/ClockSlip", .8f);
                shake = 1;
                if (stopped > 0) stopped--;
                hands[stopped].angle = 180;
                way = 1;
                ShowHands("It slipped loose! Try again.");
            }
        }
        walker.Roll = 0;
        zoneMark.SetActive(false);
        fixing = false;
        foreach (var h in hands) h.look.sharedMaterial = h.plain;
        if (left)
        {
            clockHud.alpha = 0;
            yield return null; // (this frame's Esc isn't also the pause menu's)
            Free();
            yield break;
        }

        // midnight: the curse breaks, and everything slows back down
        for (int i = 0; i < 3; i++) clockPips[i].color = StageKit.Good;
        foreach (var h in hands) h.angle = 0;
        GameProgress.Reach(Milestone.ClockFixed, SpawnAt(195.5f, 1f), YawAt(195.5f));
        PlayClip("Undertunnels/ClockFixed", 1f);
        iceBurst.transform.SetPositionAndRotation(clock.position + Vector3.up * FaceHeight + clock.forward * .5f, clock.rotation);
        var burst = iceBurst.main;
        var was = burst.startColor;
        burst.startColor = new Color(.55f, 1f, .45f);
        iceBurst.Emit(140);
        burst.startColor = was;
        for (float t = 1; t > 0; t -= Time.unscaledDeltaTime / .6f) { clockHud.alpha = t; yield return null; }
        clockHud.alpha = 0;
        yield return new WaitForSecondsRealtime(1.5f);
        // the drawer springs open
        drawerPhoto.SetActive(true);
        PlayClip("Undertunnels/PhotoDrop", .9f);
        for (float t = 0; t < 1; t += Time.unscaledDeltaTime / .45f)
        {
            SetDrawer(1 - (1 - t) * (1 - t));
            walker.Place(stand, face, Mathf.Lerp(lookUp, 18f, Mathf.SmoothStep(0, 1, t)));
            yield return null;
        }
        SetDrawer(1);
        caption.Show("THE CURSE IS BROKEN!", "Time runs true again. And something was hidden in the clock's drawer...", 4f);
        Free();
    }

    private void Free()
    {
        walker.enabled = true;
        Busy = false;
        scene = null;
    }

    private void ShowHands(string hint)
    {
        clockHint.text = Loc.T(hint);
        for (int i = 0; i < 3; i++)
        {
            hands[i].look.sharedMaterial = i < stopped ? handDone : i == stopped ? handLit : hands[i].plain;
            clockPips[i].color = i < stopped ? StageKit.Good : i == stopped ? StageKit.Gold : new Color(1, 1, 1, .18f);
        }
        if (stopped < 3) ShapeZone(HandRules[stopped].zone);
    }

    private IEnumerator FindPhoto()
    {
        Busy = true;
        walker.enabled = false;
        caption.Hide();
        if (paperOpen != null) PlayClip(paperOpen, .7f);
        photoFront.SetActive(true);
        photoBack.SetActive(false);
        photoView.SetActive(true);
        for (float t = 0; t < 1; t += Time.unscaledDeltaTime / .45f)
        {
            float k = Mathf.SmoothStep(0, 1, t);
            photoGroup.alpha = k;
            photoPaper.localScale = Vector3.one * Mathf.Lerp(.7f, 1f, k);
            yield return null;
        }
        photoGroup.alpha = 1;
        photoPaper.localScale = Vector3.one;
        drawerPhoto.SetActive(false);
        yield return null;
        while (!Turned()) yield return null;
        // over it goes, to what G. wrote on the back
        PlayClip(paperClose, .6f, 1.1f);
        for (float t = 0; t < 1; t += Time.unscaledDeltaTime / .4f)
        {
            if (t > .5f && photoFront.activeSelf) { photoFront.SetActive(false); photoBack.SetActive(true); }
            photoPaper.localScale = new Vector3(Mathf.Abs(Mathf.Cos(t * Mathf.PI)), 1, 1);
            yield return null;
        }
        photoFront.SetActive(false);
        photoBack.SetActive(true);
        photoPaper.localScale = Vector3.one;
        yield return null;
        while (!Turned()) yield return null;
        PlayClip(paperClose, .7f);
        for (float t = 1; t > 0; t -= Time.unscaledDeltaTime / .3f) { photoGroup.alpha = t; yield return null; }
        photoView.SetActive(false);
        GameProgress.Reach(Milestone.PhotoFound, SpawnAt(195.5f, 1f), YawAt(195.5f));
        caption.Show("G. AND SANTA?", "Friends, fifty years ago. So what went wrong? G.'s gate is opening: follow the tunnel.", 5.5f);
        PlayClip(Louder("Undertunnels/GateRise", .85f), 1f, 1f, exitGate.position + Vector3.up * 1.5f);
        walker.enabled = true;
        Busy = false;
        for (float t = 0; t < 1; t += Time.deltaTime / 1.9f) { SetGate(t); yield return null; }
        SetGate(1);
        scene = null;
    }

    private static bool Turned()
    {
        var keys = Keyboard.current;
        return keys == null || keys.eKey.wasPressedThisFrame || keys.escapeKey.wasPressedThisFrame || keys.spaceKey.wasPressedThisFrame;
    }

    // The ice past the sixth shard goes the way of G.'s door.
    private void ShatterIceWall()
    {
        if (!iceWall.gameObject.activeSelf) return;
        PlayClip("Shatterwater/GateShatter", .9f);
        iceBurst.transform.SetPositionAndRotation(At(IceWallS, 0, 1.6f), iceWall.rotation);
        iceBurst.Emit(220);
        iceWall.gameObject.SetActive(false);
    }

    // ---------- loops ----------

    // A clip that was recorded too quietly, brought up so its loudest moment is at `peak`.
    // (the same, made once and kept in `kept`)
    internal static AudioClip Louder(ref AudioClip kept, string name, float peak) => kept != null ? kept : kept = Louder(name, peak);

    internal static AudioClip Louder(string name, float peak)
    {
        var clip = Resources.Load<AudioClip>(name);
        if (clip == null) return null;
        var data = new float[clip.samples * clip.channels];
        if (!clip.GetData(data, 0)) return clip;
        Scale(data, peak);
        var made = AudioClip.Create(clip.name + " louder", clip.samples, clip.channels, clip.frequency, false);
        made.SetData(data, 0);
        return made;
    }

    private static void Scale(float[] data, float peak)
    {
        float top = .0001f;
        foreach (float x in data) top = Mathf.Max(top, Mathf.Abs(x));
        for (int i = 0; i < data.Length; i++) data[i] *= peak / top;
    }

    // An mp3 that loops without a hole in it: the silence at either end cut off, and its tail blended into its start.
    internal static AudioClip Seamless(string name, float peak = 0)
    {
        var clip = Resources.Load<AudioClip>(name);
        if (clip == null) return null;
        int ch = clip.channels;
        var data = new float[clip.samples * ch];
        if (!clip.GetData(data, 0)) return clip;
        int first = 0, last = clip.samples - 1;
        bool Quiet(int i) { for (int c = 0; c < ch; c++) if (Mathf.Abs(data[i * ch + c]) > .002f) return false; return true; }
        while (first < last && Quiet(first)) first++;
        while (last > first && Quiet(last)) last--;
        int blend = Mathf.Min(clip.frequency / 8, (last - first) / 4), n = last - first + 1 - blend;
        if (n <= blend) return clip;
        var loop = new float[n * ch];
        for (int i = 0; i < n; i++)
            for (int c = 0; c < ch; c++)
            {
                float x = data[(first + i) * ch + c];
                if (i < blend) x = Mathf.Lerp(data[(first + n + i) * ch + c], x, i / (float)blend);
                loop[i * ch + c] = x;
            }
        if (peak > 0) Scale(loop, peak);
        var made = AudioClip.Create(clip.name + " loop", n, ch, clip.frequency, false);
        made.SetData(loop, 0);
        return made;
    }
}
