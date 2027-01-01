using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// How it ends. G. takes the photo, hands over the twelfth shard and opens the old box he's never shown anyone: a second
// print of the same photo, and his letter to Santa. And then Santa walks in, having climbed the mountain himself, with
// everybody you met on the way up behind him. He says what he should have said fifty years ago, G. puts the last shard
// in, and the star shines again (a little bit green). The words are the jam's own "Santa's Secret" wherever they can be.
internal sealed partial class GrinchCave
{
    // (worked out when asked for: statics in two files have no order to rely on)
    private static Vector3 GAt => At(120.8f, -1.5f);
    private static Vector3 BoxAt => At(121.3f, .9f);
    private static Vector3 ElfAt => At(122.3f, 3f);
    private static Vector3 SantaAt => At(117.5f, -1.1f);
    private static Vector3 DoorAt => At(107.5f, 0);
    private static Vector3 StarAt => At(120.6f, -.2f, 4.9f);

    public static bool Curtained => Instance != null && Instance.cine; // (the rest of the screen's furniture stays away meanwhile)

    private bool ending, cine, outdoors, posed;
    private Vector3? grinchLook;
    private Vector3 camFrom, camTo, lookFrom, lookTo;
    private Transform camRig; // (the camera rides along with this, when there is one)
    private float camClock, camTime;
    private Image fade;
    private RectTransform barTop, barBottom;
    private Text narration, narrationHint;
    private RawImage heldPhoto;
    private CanvasGroup bigPhoto, letter, card;
    private Text cardHint;
    private readonly List<Canvas> hidden = new();
    private readonly List<GameObject> actors = new();
    private DialogueBox santaTalk, elfTalk;
    private Transform boxLid, handPhoto, handShard, armchair;
    private StarShard twelfth;
    private AudioSource endMusic;
    private float endLevel;
    private bool endPlaying;
    private Santa santa;
    private ThiefElf elf;
    private Transform playerElf, dogTail;
    private readonly List<Transform> penguins = new();
    private Transform star, starBack;
    private readonly Transform[] starPieces = new Transform[12];
    private Material starGold, starGreen;
    private Light starLight;
    private WorkshopTitleNight night;
    private Transform sleigh;
    private readonly List<(Transform leg, float phase)> deerLegs = new();

    // Santa himself: the model's body, head and arms, moved about by hand.
    private sealed class Santa
    {
        public Transform root, head, armL, armR;
        public float walk, talk, reach;
        private float stride;

        public void Pose(float dt)
        {
            float t = Time.time;
            stride += walk * dt * 6.5f;
            float swing = 26f * walk * Mathf.Sin(stride);
            armL.localRotation = Quaternion.Euler(swing - 8f * talk * Mathf.Sin(t * 5f), 0, 0);
            armR.localRotation = Quaternion.Euler(-swing - 62f * reach + 12f * talk * Mathf.Sin(t * 4.3f + 1), 0, 0);
            head.localRotation = Quaternion.Euler(-6f * talk + 2f * Mathf.Sin(t * 1.3f), 5f * Mathf.Sin(t * .6f), 4f * talk * Mathf.Sin(t * 15f));
            head.parent.localPosition = new Vector3(0, .06f * walk * Mathf.Abs(Mathf.Sin(stride)), 0);
            head.parent.localRotation = Quaternion.Euler(0, 0, 2.5f * walk * Mathf.Sin(stride));
        }
    }

    // ---------- building ----------

    private void BuildEnding()
    {
        // G.'s home at the far end
        Lamp(At(118.6f, .4f, 5.2f), new Color(.72f, 1f, .84f), 17f, 11f);
        armchair = Put("Armchair", 124.2f, -4.4f, 0, 0);
        armchair.rotation = Quaternion.Euler(0, 28, 0);
        Put("Bare tree", 124.6f, 3.6f, 0, 20);
        var wood = Paint("Lair timber", new Color(.42f, .28f, .16f));
        var rug = StageKit.Prim(PrimitiveType.Cylinder, transform, "Rug", At(121, -.6f, .012f), new Vector3(6.4f, .012f, 5f), Paint("Rug", new Color(.36f, .2f, .22f), .14f, false), Quaternion.identity);
        rug.name = "Rug";
        StageKit.Prim(PrimitiveType.Cylinder, transform, "Rug middle", At(121, -.6f, .02f), new Vector3(5.2f, .012f, 3.9f), Paint("Rug middle", new Color(.28f, .4f, .2f), .14f, false), Quaternion.identity);
        Slab("Box stand", 121.3f, .9f, .22f, new Vector3(1.25f, .44f, .95f), wood, true);
        Put("Old box", 121.3f, .9f, .44f, 0);
        // (the lid is hinged along the back of the box: its pivot sits where the kit has it)
        boxLid = Piece(kit, "Old box lid", transform, true);
        boxLid.position = At(121.3f, .9f, .44f) + boxLid.localPosition;
        var paper = Paint("Old paper", new Color(.93f, .88f, .74f), .3f);
        StageKit.Part(PrimitiveType.Cube, transform, "Folded letter", At(121.3f, .98f, .74f), new Vector3(.46f, .02f, .3f), paper, new Vector3(0, 9, 0));
        var picture = new Material(Paint("Old photo", Color.white, .2f));
        picture.SetTexture("_BaseMap", Resources.Load<Texture2D>("Undertunnels/OldPhoto"));
        picture.SetColor("_EmissionColor", new Color(.38f, .38f, .38f));
        Transform Photo(string name, float size)
        {
            var q = StageKit.Part(PrimitiveType.Quad, transform, name, Vector3.zero, new Vector3(size, size * .84f, 1), picture);
            q.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return q;
        }
        var inBox = Photo("Photo in the box", .5f);
        inBox.SetPositionAndRotation(At(121.3f, .85f, .775f), Quaternion.Euler(90, 176, 0));
        handPhoto = Photo("Photo in his hand", .42f);
        handPhoto.gameObject.SetActive(false);
        twelfth = StarShard.Create(transform, "Star shard 12", GAt + Vector3.up * 1.8f, puff);
        twelfth.Restore(true);

        santaTalk = DialogueBox.Create(transform, font, "SANTA CLAUS", new Color(.14f, .04f, .05f), new Color(.95f, .85f, .7f), new Color(.66f, .13f, .14f),
            DialogueBox.MakeBlip("Santa voice", 150, .12f, .07f), .8f, .03f, .32f);
        elfTalk = DialogueBox.Create(transform, font, "ELF", new Color(.16f, .06f, .07f), new Color(.93f, .77f, .47f), new Color(.6f, .17f, .15f),
            DialogueBox.MakeBlip("Elf voice", 520, .05f), .8f, .06f, .3f);
        endMusic = gameObject.AddComponent<AudioSource>();
        endMusic.clip = Resources.Load<AudioClip>("Music/WhereTheStarWentOut");
        endMusic.loop = true;
        endMusic.playOnAwake = false;

        BuildStar();
        BuildEndingScreen();
    }

    // The star in its twelve pieces, just as it came apart in the opening.
    private void BuildStar()
    {
        star = new GameObject("The guiding star").transform;
        star.SetParent(transform, false);
        var glow = Resources.Load<Shader>("TitleLampGlow");
        starGold = new Material(glow) { name = "Starglass" };
        starGreen = new Material(glow) { name = "Green gleam" };
        for (int i = 0; i < 12; i++)
        {
            var mesh = StarOpening.CutShard(StarOpening.Sites, i);
            starPieces[i] = Show("Star piece", mesh, starGold, false, star).transform;
        }
        starBack = new GameObject("Green gleam").transform;
        starBack.SetParent(star, false);
        starBack.localPosition = new Vector3(0, 0, .1f);
        starBack.localScale = new Vector3(1.13f, 1.13f, .3f);
        for (int i = 0; i < 12; i++) Show("Gleam", starPieces[i].GetComponent<MeshFilter>().sharedMesh, starGreen, false, starBack).transform.localPosition = StarOpening.Sites[i];
        starLight = Lamp(StarAt - Ahead * 1.5f, new Color(1f, .85f, .45f), 20f, 0, star);
        star.gameObject.SetActive(false);
    }

    private void BuildEndingScreen()
    {
        var canvas = StageKit.Overlay(transform, "Ending", 22);
        canvas.GetComponent<GraphicRaycaster>().enabled = false;
        RectTransform Band(float y)
        {
            var b = StageKit.Fill(canvas.transform, "Bar", new Vector2(.5f, y), Vector2.zero, new Vector2(6000, 0), Color.black);
            b.sprite = null;
            return b.rectTransform;
        }
        barTop = Band(1);
        barBottom = Band(0);
        fade = StageKit.Fill(canvas.transform, "Fade", new Vector2(.5f, .5f), Vector2.zero, new Vector2(6000, 4000), Color.clear);
        fade.sprite = null;
        var over = StageKit.Overlay(transform, "Ending words", 27);
        over.GetComponent<GraphicRaycaster>().enabled = false;
        narration = StageKit.Label(over.transform, font, "", 30, StageKit.Cream, TextAnchor.MiddleCenter, new Vector2(.5f, 0), new Vector2(0, 22), new Vector2(1380, 100));
        StageKit.Outlined(narration);
        narrationHint = StageKit.Label(over.transform, font, "E / click  >", 18, StageKit.Gold, TextAnchor.LowerRight, new Vector2(.5f, 0), new Vector2(0, 6), new Vector2(1540, 26));
        narrationHint.gameObject.SetActive(false);

        var photo = Resources.Load<Texture2D>("Undertunnels/OldPhoto");
        var size = new Vector2(1316, 1108);
        heldPhoto = StageKit.Rect(canvas.transform, "Photo held out", new Vector2(.5f, 0), new Vector2(330, -600), size * .36f).gameObject.AddComponent<RawImage>();
        heldPhoto.texture = photo;
        heldPhoto.raycastTarget = false;
        heldPhoto.rectTransform.localRotation = Quaternion.Euler(0, 0, -7);

        var hand = GrinchHandwriting.Font(font);
        var big = StageKit.Rect(over.transform, "Photo", new Vector2(.5f, .5f), new Vector2(0, 46), size * .58f);
        bigPhoto = big.gameObject.AddComponent<CanvasGroup>();
        big.localRotation = Quaternion.Euler(0, 0, 1.8f);
        var image = StageKit.Rect(big, "Picture", new Vector2(.5f, .5f), Vector2.zero, size * .58f).gameObject.AddComponent<RawImage>();
        image.texture = photo;
        image.raycastTarget = false;

        var sheet = StageKit.Fill(over.transform, "Letter", new Vector2(.5f, .5f), new Vector2(0, 30), new Vector2(860, 620), new Color(.94f, .89f, .76f));
        letter = sheet.gameObject.AddComponent<CanvasGroup>();
        sheet.rectTransform.localRotation = Quaternion.Euler(0, 0, -1.2f);
        foreach (float x in new[] { -143f, 143f }) StageKit.Fill(sheet.transform, "Fold", new Vector2(.5f, .5f), new Vector2(x, 0), new Vector2(3, 606), new Color(.5f, .42f, .3f, .22f));
        var rng = new System.Random(1950);
        var lines = new[]
        {
            ("Dear Santa,", -190f), ("I don't need any presents this year.", 0f), ("I just want to come to the workshop", 0f), ("again and help you.", 0f), ("You are my only friend.", 0f), ("- G.", 250f),
        };
        for (int i = 0; i < lines.Length; i++) GrinchHandwriting.Line(sheet.rectTransform, hand, lines[i].Item1, 50 + i * 88, 44, lines[i].Item2, rng);
        var hint = StageKit.Label(sheet.transform, font, "E   close", 22, StageKit.Gold, TextAnchor.MiddleCenter, new Vector2(.5f, .5f), new Vector2(0, -372), new Vector2(500, 30));

        var end = StageKit.Overlay(transform, "The end", 29);
        end.GetComponent<GraphicRaycaster>().enabled = false;
        card = end.gameObject.AddComponent<CanvasGroup>();
        var heading = StageKit.Label(end.transform, font, "CHRISTMAS IS SAVED!", 92, StageKit.Gold, TextAnchor.MiddleCenter, new Vector2(.5f, .5f), new Vector2(0, -205), new Vector2(1480, 130));
        StageKit.Outlined(heading);
        var thanks = StageKit.Label(end.transform, font, "Thank you for making it before midnight!", 38, StageKit.Cream, TextAnchor.MiddleCenter, new Vector2(.5f, .5f), new Vector2(0, -292), new Vector2(1400, 60));
        StageKit.Outlined(thanks);
        cardHint = StageKit.Label(end.transform, font, "E   back to the title", 24, StageKit.Cream, TextAnchor.MiddleCenter, new Vector2(.5f, 0), new Vector2(0, 46), new Vector2(900, 34));
        StageKit.Outlined(cardHint);
    }

    private void RestoreEnding()
    {
        ending = cine = outdoors = posed = false;
        grinchLook = null;
        camRig = null;
        fade.color = Color.clear;
        SetBars(0);
        narration.text = "";
        narrationHint.gameObject.SetActive(false);
        bigPhoto.alpha = letter.alpha = card.alpha = 0;
        heldPhoto.gameObject.SetActive(false);
        handPhoto.gameObject.SetActive(false);
        santaTalk.Clear();
        elfTalk.Clear();
        foreach (var c in hidden) if (c != null) c.enabled = true;
        hidden.Clear();
        if (grinch != null)
        {
            grinch.transform.SetParent(transform, true);
            grinch.transform.localScale = Vector3.one;
            Sack(true);
        }
        foreach (var a in actors) if (a != null) Destroy(a);
        actors.Clear();
        penguins.Clear();
        deerLegs.Clear();
        santa = null;
        elf = null;
        playerElf = dogTail = sleigh = null;
        star.gameObject.SetActive(false);
        starLight.intensity = 0;
        twelfth.Restore(true);
        bool open = GameProgress.Has(Milestone.ChristmasSaved);
        boxLid.localRotation = Quaternion.Euler(open ? -105 : 0, 0, 0);
        if (night != null) { Destroy(night.gameObject); night = null; }
        eyes.fieldOfView = baseFov;
        endPlaying = false;
        endLevel = 0;
        endMusic.Stop();
    }

    private void Sack(bool on)
    {
        foreach (var t in grinch.GetComponentsInChildren<Transform>(true)) if (t.name == "Coal sack") t.gameObject.SetActive(on);
    }

    private void AnimateEndMusic()
    {
        endLevel = Mathf.MoveTowards(endLevel, endPlaying ? 1 : 0, Time.unscaledDeltaTime / 3f);
        if (endPlaying && !endMusic.isPlaying && endMusic.clip != null) endMusic.Play();
        endMusic.volume = .5f * endLevel * WorkshopTitleMenu.MusicVolume;
    }

    // ---------- the cast ----------

    private static Transform Seek(Transform root, string name)
    {
        if (root != null) foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
        return null;
    }

    // A stand-in for somebody from an earlier stage.
    private Transform Double(Transform from, string name)
    {
        if (from == null) return null;
        var copy = Instantiate(from.gameObject, transform);
        copy.name = name;
        foreach (var b in copy.GetComponentsInChildren<MonoBehaviour>(true)) b.enabled = false;
        foreach (var c in copy.GetComponentsInChildren<Collider>(true)) c.enabled = false;
        foreach (var l in copy.GetComponentsInChildren<Light>(true)) l.enabled = false;
        foreach (var a in copy.GetComponentsInChildren<AudioSource>(true)) a.enabled = false;
        foreach (var r in copy.GetComponentsInChildren<Renderer>(true)) r.enabled = !(r is ParticleSystemRenderer);
        copy.SetActive(true);
        DimAll(copy.transform);
        actors.Add(copy);
        return copy.transform;
    }

    private void Gather()
    {
        santa = new Santa { root = new GameObject("Santa Claus").transform };
        santa.root.SetParent(transform, false);
        santa.root.localScale = Vector3.one * 1.22f;
        actors.Add(santa.root.gameObject);
        var hips = new GameObject("Hips").transform;
        hips.SetParent(santa.root, false);
        var suit = Resources.Load<GameObject>("Props/Santa");
        Piece(suit, "Body", hips, true);
        santa.head = Piece(suit, "Head", hips, true);
        santa.armL = Piece(suit, "Arm L", hips, true);
        santa.armR = Piece(suit, "Arm R", hips, true);

        playerElf = Double(GameObject.Find("Player - Toy Repair Elf")?.transform, "You");
        elf = ThiefElf.Create(transform, m => Dim(m), Paint("Thief shade", Color.black));
        if (elf != null)
        {
            actors.Add(elf.gameObject);
            elf.Mask(false);
            elf.Still();
        }
        for (int i = 1; i <= 4; i++)
        {
            var p = Double(Seek(PenguinPost.Instance != null ? PenguinPost.Instance.transform : null, "Penguin " + i), "Penguin guest");
            if (p != null) { p.localScale = Vector3.one * 1.1f; penguins.Add(p); }
        }
        var yeti = Double(Seek(Undertunnels.Instance != null ? Undertunnels.Instance.transform : null, "Mumbles the yeti"), "Mumbles, awake");
        if (yeti != null)
        {
            Seek(yeti, "Eyes open")?.gameObject.SetActive(true);
            Seek(yeti, "Eyes shut")?.gameObject.SetActive(false);
            Stand(yeti, At(108.2f, -4.6f), SantaAt);
        }
        // Max came in from the cold
        var dog = new GameObject("Max").transform;
        dog.SetParent(transform, false);
        actors.Add(dog.gameObject);
        var pack = Resources.Load<GameObject>("Props/HowlingLedge");
        foreach (string part in new[] { "Dog body", "Dog head", "Dog jaw", "Dog ear L", "Dog ear R", "Dog leg FL", "Dog leg FR", "Dog leg BL", "Dog leg BR" }) Piece(pack, part, dog, true);
        dogTail = Piece(pack, "Dog tail", dog, true);
        dog.localScale = Vector3.one * 1.25f;
        Stand(dog, At(119.4f, -3.5f), GAt);

        if (playerElf != null) Stand(playerElf, ElfAt, BoxAt);
        Stand(santa.root, DoorAt, GAt);
        if (elf != null) Stand(elf.transform, At(106.6f, 2f), GAt);
        for (int i = 0; i < penguins.Count; i++) Stand(penguins[i], At(105.6f - i % 2 * .9f, -1.6f - i * .75f), GAt);
        grinch.Show(true);
        grinch.Stand(GAt, BoxAt - GAt);
        Sack(false);
        // (the walker stays put, out of the way, so the cave stays dark and the sounds stay near)
        walker.Place(At(116, 8, .1f), Quaternion.Euler(0, SpawnYaw, 0), 0);
    }

    private static void Stand(Transform t, Vector3 at, Vector3 facing) => t.SetPositionAndRotation(at, Quaternion.LookRotation(Flat(facing - at)));

    // ---------- the camera, the bars and the words ----------

    private void Cam(Vector3 from, Vector3 look, float fov = 42f, Vector3? to = null, float time = 14f, Vector3? lookEnd = null)
    {
        camFrom = from;
        camTo = to ?? from + (look - from).normalized * .5f;
        lookFrom = look;
        lookTo = lookEnd ?? look;
        camClock = 0;
        camTime = time;
        eyes.fieldOfView = fov;
        Aim();
    }

    private void Aim()
    {
        float k = Mathf.Clamp01(camClock / camTime);
        k = k * k * (3 - 2 * k);
        Vector3 at = Vector3.Lerp(camFrom, camTo, k), look = Vector3.Lerp(lookFrom, lookTo, k);
        if (camRig != null) { at = camRig.TransformPoint(at); look = camRig.TransformPoint(look); }
        eyes.transform.SetPositionAndRotation(at, Quaternion.LookRotation(look - at) * Quaternion.Euler(0, 0, Mathf.Sin(Time.time * 46f) * 2f * shake));
    }

    private void LateUpdate()
    {
        if (!cine || Time.timeScale == 0) return;
        float dt = Time.deltaTime;
        camClock += dt;
        if (santa != null)
        {
            santa.talk = santaTalk.Talk;
            santa.Pose(dt);
        }
        if (dogTail != null) dogTail.localRotation = Quaternion.Euler(0, 0, 30f * Mathf.Sin(Time.time * 15f));
        for (int i = 0; i < penguins.Count; i++) penguins[i].localRotation = Quaternion.Euler(0, penguins[i].localEulerAngles.y, 5f * Mathf.Sin(Time.time * 3f + i * 1.7f));
        if (handPhoto.gameObject.activeSelf) HoldInHand(handPhoto);
        foreach (var (leg, phase) in deerLegs) leg.localRotation = Quaternion.Euler(34f * Mathf.Sin(Time.time * 9f + phase), 0, 0);
        Aim();
    }

    private void HoldInHand(Transform what)
    {
        what.SetPositionAndRotation(grinch.Hand + grinch.transform.forward * .12f + Vector3.up * .1f, Quaternion.LookRotation(grinch.transform.forward, Vector3.up) * Quaternion.Euler(20, 0, 6));
    }

    private void SetBars(float k)
    {
        barTop.sizeDelta = new Vector2(6000, 84 * k);
        barBottom.sizeDelta = new Vector2(6000, 132 * k);
    }

    private IEnumerator Fade(float to, float time)
    {
        float from = fade.color.a;
        for (float t = 0; t < 1; t += Time.deltaTime / time) { fade.color = new Color(0, 0, 0, Mathf.Lerp(from, to, t)); yield return null; }
        fade.color = new Color(0, 0, 0, to);
    }

    private static IEnumerator Show(CanvasGroup group, float to, float time = .35f)
    {
        float from = group.alpha;
        for (float t = 0; t < 1; t += Time.deltaTime / time) { group.alpha = Mathf.Lerp(from, to, t); yield return null; }
        group.alpha = to;
    }

    private IEnumerator HoldPhoto(float up, float time)
    {
        var rt = heldPhoto.rectTransform;
        heldPhoto.gameObject.SetActive(true);
        float from = rt.anchoredPosition.y, to = Mathf.Lerp(-600, 150, up);
        for (float t = 0; t < 1; t += Time.deltaTime / time) { rt.anchoredPosition = new Vector2(330, Mathf.Lerp(from, to, Mathf.SmoothStep(0, 1, t))); yield return null; }
        rt.anchoredPosition = new Vector2(330, to);
        heldPhoto.gameObject.SetActive(up > 0);
    }

    private static bool Onward() => Keyboard.current != null && (Keyboard.current.eKey.wasPressedThisFrame || Keyboard.current.spaceKey.wasPressedThisFrame || Keyboard.current.enterKey.wasPressedThisFrame)
        || Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;

    private static IEnumerator ForKey()
    {
        yield return null;
        while (!Onward() || Time.timeScale == 0) yield return null;
    }

    // The storyteller, in the bar along the bottom: moves on by itself, or when you press E.
    private IEnumerator Tell(string line, bool stay = false)
    {
        yield return Hush();
        line = Loc.T(line);
        TextFit.Prepare(narration, line, 30);
        narration.text = line;
        narrationHint.gameObject.SetActive(!stay);
        yield return null;
        for (float t = 0; t < .35f; t += Time.deltaTime) { narration.color = Color.Lerp(Color.clear, StageKit.Cream, t / .35f); yield return null; }
        narration.color = StageKit.Cream;
        float hold = 2.5f + line.Length * .06f;
        for (float t = 0; t < hold && !Onward(); t += Time.deltaTime) yield return null;
        if (!stay) Untell();
    }

    private void Untell()
    {
        narration.text = "";
        narrationHint.gameObject.SetActive(false);
    }

    private DialogueBox speaking;

    private IEnumerator Say(DialogueBox who, string line)
    {
        if (speaking != who) yield return Hush();
        speaking = who;
        yield return who.Say(line);
    }

    private IEnumerator Hush()
    {
        if (speaking != null) yield return speaking.Close(.15f);
        speaking = null;
    }

    // ---------- the ending ----------

    private IEnumerator Ending(bool fromPhoto)
    {
        Busy = ending = true;
        walker.enabled = false;
        fighting = false;
        Calm();
        walker.SpeedMultiplier = 1;
        speaking = null;
        if (fromPhoto) yield return TakesIt();
        else fade.color = Color.black;
        endPlaying = true;
        yield return Fade(1, fromPhoto ? 1f : .05f);
        caption.Hide();
        Curtain();
        Gather();
        cine = true;
        SetBars(1);
        yield return TheBox();
        yield return SantaComes();
        yield return TheStar();
        yield return TheSleigh();
    }

    // Everything else that's on the screen, off it.
    private void Curtain()
    {
        foreach (var c in FindObjectsByType<Canvas>())
            if (c.enabled && c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay && !c.transform.IsChildOf(transform)) { c.enabled = false; hidden.Add(c); }
    }

    // The third time. (Still through your own eyes.)
    private IEnumerator TakesIt()
    {
        StartCoroutine(TurnTo(grinch.transform.position + Vector3.up * 2.75f, .4f));
        Play("Undertunnels/PhotoDrop", .9f);
        yield return HoldPhoto(1, .5f);
        yield return Say(grinchTalk, "Get that thing away from...");
        yield return new WaitForSeconds(.5f);
        endPlaying = true;
        yield return Say(grinchTalk, "...That's me. And that's him. We're decorating the tree.");
        yield return HoldPhoto(0, .5f);
        Play("Undertunnels/PhotoDrop", .6f, 1.2f);
        yield return Say(grinchTalk, "I found this in the snow, the winter I was told not to come. I shut it away so I'd never have to look at it again. And you carried it all the way up here?");
        yield return Say(grinchTalk, "Fifty years I've sat in this cave. And you're the first one who came.");
        yield return Say(grinchTalk, "I never destroyed your star, you know. I only wanted somebody to come to me, just once... the way I used to go to them.");
        yield return Say(grinchTalk, "Here. It's the last piece. Take it, before I change my mind.");
        yield return Hush();
        // out of his fist and into yours
        var shardAt = grinch.Hand;
        twelfth.Model.gameObject.SetActive(true);
        for (float t = 0; t < 1; t += Time.deltaTime / .6f)
        {
            twelfth.Model.position = shardAt + Vector3.up * (.5f * t);
            twelfth.Model.localScale = Vector3.one * Mathf.SmoothStep(0, 1, t);
            twelfth.Model.Rotate(0, 200 * Time.deltaTime, 0, Space.World);
            yield return null;
        }
        Play("Lights/AllLit", .8f, .9f);
        yield return twelfth.Take(eyes);
        GameProgress.Reach(Milestone.TwelfthShard, Spawn(Milestone.TwelfthShard), SpawnYaw);
        caption.Show("THE TWELFTH SHARD!", "All twelve! But G. has something else to show you...", 4f);
        yield return new WaitForSeconds(4.2f);
    }

    private IEnumerator TheBox()
    {
        grinchLook = BoxAt;
        Cam(At(114.9f, -3.6f, 2.2f), At(120.9f, .2f, 1.75f), 46f, At(115.6f, -3.1f, 2f));
        yield return Fade(0, 1.2f);
        yield return Tell("When the twelfth shard was found inside the Grinch's cave itself, an old, dusty box lay beside it.");
        yield return Say(grinchTalk, "I've never shown this to anyone.");
        yield return Hush();
        Cam(At(119.55f, 1.15f, 2.05f), At(121.35f, .9f, .75f), 40f, At(119.9f, 1.05f, 1.75f), 7f);
        Play("Gate/GateOpen", .5f, 1.6f);
        Emit(dust, At(121.1f, .9f, 1f), 16, new Color(.7f, .66f, .58f, .5f));
        for (float t = 0; t < 1; t += Time.deltaTime / 1.3f) { boxLid.localRotation = Quaternion.Euler(-105f * Mathf.SmoothStep(0, 1, t), 0, 0); yield return null; }
        yield return new WaitForSeconds(.5f);
        StartCoroutine(Show(bigPhoto, 1));
        yield return Tell("Inside was a photograph showing a young Santa Claus and a small green boy decorating a Christmas tree together.");
        yield return Show(bigPhoto, 0);
        yield return Tell("Beneath the photo lay a folded letter, written in crooked, childlike letters:");
        Play("Letter/LetterOpen", .8f);
        yield return Show(letter, 1);
        yield return ForKey();
        Play("Letter/LetterClose", .8f);
        yield return Show(letter, 0);
        grinchLook = ElfAt;
        Cam(At(118.2f, .9f, 2.5f), At(120.8f, -1.5f, 2.62f), 42f);
        yield return Say(grinchTalk, "I wrote it out twice, so there wouldn't be any mistakes. I sent him the good one.");
        yield return Say(grinchTalk, "He never wrote back.");
        yield return Say(santaTalk, "...Because I never opened it.");
        grinchLook = DoorAt;
        yield return new WaitForSeconds(.5f);
    }

    private IEnumerator SantaComes()
    {
        yield return Hush();
        if (playerElf != null) Stand(playerElf, ElfAt, DoorAt);
        Cam(At(113.6f, 1.9f, 1.5f), At(107.5f, -.5f, 1.85f), 46f, At(112.6f, 1.4f, 1.6f), 9f);
        Play("Undertunnels/HoodReveal", .6f, .8f);
        yield return Tell("Santa Claus had climbed Icy Mountain himself.");
        yield return Say(elfTalk, "He wouldn't take the lift. He said he owed somebody every step.");
        yield return Hush();
        // up the cave to G., and the others trail in after him
        StartCoroutine(WalkTo(santa.root, SantaAt, GAt, 2.3f));
        if (elf != null) StartCoroutine(WalkTo(elf.transform, At(115.2f, 2.9f), GAt, 2.3f));
        for (int i = 0; i < penguins.Count; i++) StartCoroutine(WalkTo(penguins[i], At(115.6f - i % 2 * 1.1f, -3.4f - i * .8f), GAt, 2.1f));
        Cam(At(122.6f, -3.6f, 2.5f), At(114f, -.4f, 1.6f), 46f, At(122.2f, -3.3f, 2.3f), 5f, SantaAt + Vector3.up * 1.8f);
        grinchLook = null;
        for (float t = 0; t < 4.6f; t += Time.deltaTime) { grinchLook = santa.root.position; yield return null; }
        Cam(At(118.9f, 5f, 1.9f), At(119.2f, -1.3f, 1.95f), 47f, At(119f, 4.5f, 2f), 12f);
        yield return Say(grinchTalk, "YOU.");
        yield return Tell("Santa was silent for a long time, and then he finally spoke.");
        Cam(At(120.5f, .4f, 2.2f), SantaAt + Vector3.up * 2f, 42f, null, 20f);
        yield return Say(santaTalk, "Fifty years ago, you used to come to the workshop every winter. You were different: green, angular, with sharp claws. Some of the elves were afraid of you and complained that you scared the children.");
        yield return Say(santaTalk, "On that Christmas Eve I didn't want anger in the workshop. So I told you not to come anymore.");
        yield return Say(santaTalk, "And instead of a gift, rushing and getting my lists mixed up, I sent you coal.");
        Cam(At(117.9f, .7f, 2.5f), GAt + Vector3.up * 2.62f, 40f, null, 14f);
        yield return Say(grinchTalk, "...The coal was a MISTAKE?");
        Cam(At(120.5f, .4f, 2.2f), SantaAt + Vector3.up * 2.05f, 37f, null, 20f);
        yield return Say(santaTalk, "I never opened your letter. I only found it many years later, and I was too ashamed to come and apologize.");
        yield return Say(santaTalk, "I'm sorry, my friend. I should have climbed this mountain fifty years ago.");
        Cam(At(118.9f, 5f, 1.9f), At(118.2f, -1.3f, 1.8f), 50f, At(119f, 4.4f, 1.9f), 14f);
        yield return Say(elfTalk, "We're sorry too. We were so scared of your claws that nobody ever asked if you'd like some cocoa.");
        Cam(At(117.9f, .7f, 2.5f), GAt + Vector3.up * 2.62f, 40f, null, 14f);
        yield return Say(grinchTalk, "...I do like cocoa.");
        Cam(At(118.9f, 5f, 1.9f), At(119.2f, -1.3f, 1.95f), 47f, At(119f, 4.5f, 2f), 12f);
        for (float t = 0; t < 1; t += Time.deltaTime / .5f) { santa.reach = t; yield return null; }
        yield return Say(santaTalk, "Then come and help us. There's one piece left to put in, and it ought to be you who does it.");
        yield return Hush();
    }

    private IEnumerator WalkTo(Transform who, Vector3 to, Vector3 facing, float speed)
    {
        bool isSanta = santa != null && who == santa.root;
        while (who != null && Flat(to - who.position).magnitude > .05f)
        {
            var d = Flat(to - who.position);
            who.position = Vector3.MoveTowards(who.position, to, speed * Time.deltaTime);
            who.rotation = Quaternion.Slerp(who.rotation, Quaternion.LookRotation(d), Time.deltaTime * 6f);
            if (isSanta) santa.walk = 1;
            else if (elf != null && who == elf.transform) { elf.Run = .35f; elf.Speed = speed; }
            yield return null;
        }
        if (isSanta && santa != null) santa.walk = 0;
        else if (elf != null && who == elf.transform) elf.Run = 0;
        for (float t = 0; t < .5f && who != null; t += Time.deltaTime) { who.rotation = Quaternion.Slerp(who.rotation, Quaternion.LookRotation(Flat(facing - who.position)), Time.deltaTime * 8f); yield return null; }
    }

    // ---------- the star ----------

    private void StarGlow(float k, float green)
    {
        float beat = 1 + .06f * Mathf.Sin(Time.time * 3.1f);
        starGold.SetColor("_Glow", new Color(1f, .8f, .38f) * Mathf.Lerp(.75f, 1.75f * beat, k));
        starGreen.SetColor("_Glow", new Color(.35f, 1.5f, .3f) * (green * (.9f + .25f * Mathf.Sin(Time.time * 2.3f))));
        starBack.gameObject.SetActive(green > .02f);
        starLight.color = Color.Lerp(new Color(1f, .85f, .45f), new Color(.6f, 1f, .45f), green * (.35f + .25f * Mathf.Sin(Time.time * 1.7f)));
        starLight.intensity = Mathf.Lerp(3f, 15f, k);
    }

    private IEnumerator TheStar()
    {
        grinchLook = At(118, -.3f);
        Cam(At(112.4f, 3.4f, 2f), At(120f, -.5f, 3.1f), 50f, At(113.2f, 3f, 2f), 16f);
        star.gameObject.SetActive(true);
        star.SetPositionAndRotation(StarAt, Quaternion.LookRotation(Ahead));
        star.localScale = Vector3.one * 1.15f;
        starBack.gameObject.SetActive(false);
        Play("PenguinPost/Golden", .7f, .8f);
        // eleven come circling in and find their places
        const int Last = 7;
        var from = new Vector3[12];
        for (int i = 0; i < 12; i++)
        {
            float a = i * Mathf.PI * 2 / 11;
            from[i] = new Vector3(Mathf.Cos(a) * 2.5f, Mathf.Sin(a) * 1.7f - .2f, -1.1f + .3f * (i % 3));
            starPieces[i].gameObject.SetActive(i != Last);
        }
        for (float t = 0; t < 1; t += Time.deltaTime / 4.2f)
        {
            for (int i = 0; i < 12; i++)
            {
                if (i == Last) continue;
                float k = Mathf.SmoothStep(0, 1, Mathf.Clamp01(t * 2f - .9f - i * .006f)), grow = Mathf.SmoothStep(0, 1, t * 5f);
                var round_ = Quaternion.Euler(0, 0, 130f * t) * from[i];
                starPieces[i].localPosition = Vector3.Lerp(round_, StarOpening.Sites[i], k);
                starPieces[i].localRotation = Quaternion.Euler(0, (1 - k) * 360f * t * 1.5f, (1 - k) * (i * 47 + 200 * t));
                starPieces[i].localScale = Vector3.one * grow;
            }
            StarGlow(.1f, 0);
            yield return null;
        }
        Place(Last);
        void Place(int but)
        {
            for (int i = 0; i < 12; i++) if (i != but) { starPieces[i].localPosition = StarOpening.Sites[i]; starPieces[i].localRotation = Quaternion.identity; starPieces[i].localScale = Vector3.one; }
        }
        Play("Slope/BaubleBounce", .5f, 1.5f);
        yield return Tell("He apologized, and invited the Grinch to place the final shard.");
        // G.'s own piece, up out of his hand
        var piece = starPieces[Last];
        piece.gameObject.SetActive(true);
        var start = star.InverseTransformPoint(grinch.Hand);
        for (float t = 0; t < 1; t += Time.deltaTime / 2.2f)
        {
            float k = Mathf.SmoothStep(0, 1, t);
            piece.localPosition = Vector3.Lerp(start, StarOpening.Sites[Last], k) + new Vector3(0, 0, -1.2f * Mathf.Sin(k * Mathf.PI));
            piece.localRotation = Quaternion.Euler(0, 0, 360f * (1 - k));
            StarGlow(.1f, 0);
            yield return null;
        }
        Place(-1);
        Play("Lights/AllLit", 1f);
        Play("Gate/KeyRestored", .8f, .8f);
        Emit(glass, StarAt, 60, new Color(1f, .86f, .5f));
        Emit(glass, StarAt, 30, new Color(.5f, 1f, .4f));
        StartCoroutine(Shine());
        for (float t = 0; t < 1; t += Time.deltaTime / .5f) { fade.color = new Color(1f, .95f, .8f, .8f * (1 - t)); yield return null; }
        fade.color = Color.clear;
        yield return Tell("When all twelve shards came together, the star shone once more, only this time a green reflection could also be seen in its light.");
        Cam(At(117.6f, 3.4f, 1.2f), At(120.4f, -.9f, 2.6f), 52f, At(117.2f, 3.6f, 1.1f), 6f, StarAt + Vector3.up * 1.5f);
        if (santa != null) santa.reach = 0;
        grinch.Laugh(1.5f);
        for (float t = 0; t < 1; t += Time.deltaTime / 3.2f) { star.position = StarAt + Vector3.up * (5f * t * t); yield return null; }
        yield return Fade(1, 1f);
    }

    private IEnumerator Shine()
    {
        for (float t = 0; ; t += Time.deltaTime)
        {
            StarGlow(Mathf.Clamp01(t / .8f), Mathf.Clamp01((t - .8f) / 1.5f));
            yield return null;
        }
    }

    // ---------- that night ----------

    private void Harness()
    {
        sleigh = new GameObject("Santa's sleigh").transform;
        sleigh.SetParent(transform, false);
        actors.Add(sleigh.gameObject);
        Piece(kit, "Sleigh", sleigh);
        var strap = Paint("Harness", new Color(.6f, .12f, .14f), .3f);
        for (int i = 0; i < 4; i++)
        {
            var deer = new GameObject("Reindeer").transform;
            deer.SetParent(sleigh, false);
            deer.localPosition = new Vector3(i % 2 == 0 ? -.62f : .62f, 0, 3.7f + i / 2 * 2.5f);
            Piece(kit, "Deer body", deer, true);
            Piece(kit, "Deer head", deer, true);
            int k = 0;
            foreach (string leg in new[] { "FL", "FR", "BL", "BR" }) deerLegs.Add((Piece(kit, "Deer leg " + leg, deer, true), (k++ < 2 ? 0 : 2.5f) + k % 2 * .4f + i * .9f));
        }
        foreach (int side in new[] { -1, 1 })
            StageKit.Part(PrimitiveType.Cube, sleigh, "Trace", new Vector3(side * .3f, 1f, 4f), new Vector3(.05f, .05f, 5f), strap);
        // the two of them, side by side
        posed = true;
        santa.root.SetParent(sleigh, false);
        santa.root.localScale = Vector3.one * .82f;
        santa.root.localPosition = new Vector3(-.48f, .42f, -.42f);
        santa.root.localRotation = Quaternion.Euler(0, 6, 0);
        santa.reach = .5f;
        grinch.transform.SetParent(sleigh, false);
        grinch.Stand(Vector3.zero, Vector3.forward);
        grinch.transform.localScale = Vector3.one * .66f;
        grinch.transform.localPosition = new Vector3(.48f, .42f, -.42f);
        grinch.transform.localRotation = Quaternion.Euler(0, -6, 0);
        handPhoto.gameObject.SetActive(false);
    }

    private IEnumerator TheSleigh()
    {
        outdoors = true;
        SetInside(false);
        Harness();
        night = new GameObject("Christmas night").AddComponent<WorkshopTitleNight>();
        night.transform.SetParent(transform, false);
        night.Begin(eyes);
        foreach (var a in actors) if (a != null && a != sleigh.gameObject && a != santa.root.gameObject) a.SetActive(false);

        // over the workshop
        star.SetPositionAndRotation(new Vector3(-2f, 15.5f, -8f), Quaternion.identity);
        Vector3 cam = new(-10f, 2.6f, 13f), look = new(-3.5f, 8.2f, -6f);
        star.rotation = Quaternion.LookRotation(Flat(star.position - cam));
        star.localScale = Vector3.one * 1.9f;
        camRig = null;
        Cam(cam, look, 56f, cam + new Vector3(.6f, .5f, -.6f), 14f);
        Vector3 a0 = new(-34f, 7f, -16f), a1 = new(30f, 23f, -12f);
        var flight = StartCoroutine(Fly(a0, a1, 11f, 3f));
        StartCoroutine(Fade(0, 1.4f));
        Play("PenguinPost/Golden", .6f, .7f);
        yield return Tell("That night, the reindeer found their way to every home in the world.");
        yield return new WaitForSeconds(1.5f);
        yield return Fade(1, .6f);
        StopCoroutine(flight);

        // and up close
        camRig = sleigh;
        flight = StartCoroutine(Fly(new Vector3(70f, 34f, 40f), new Vector3(-230f, 44f, 10f), 40f, 1.5f));
        Cam(new Vector3(2.9f, 2.35f, 3.1f), new Vector3(0, 1.55f, -.3f), 40f, new Vector3(3.3f, 2.1f, 2.2f), 14f);
        star.SetParent(sleigh, true);
        star.localPosition = new Vector3(-9.5f, 7.6f, -15f);
        star.localRotation = Quaternion.LookRotation(new Vector3(-12f, 5f, -18f));
        star.localScale = Vector3.one * 2f;
        yield return Fade(0, .8f);
        yield return Tell("And on the sleigh next to Santa Claus, for the first time in 50 years, sat the Grinch.");
        GameProgress.Reach(Milestone.ChristmasSaved, new Vector3(-8.5f, .05f, 3.5f), 110f);
        Cam(new Vector3(5.5f, 3.2f, -9f), new Vector3(0, 2.2f, 4f), 48f, new Vector3(4.2f, 4f, -15f), 16f, new Vector3(0, 4.5f, 6f));
        star.localPosition = new Vector3(-3f, 9f, 24f);
        star.localRotation = Quaternion.LookRotation(new Vector3(-7f, 5f, 36f));
        star.localScale = Vector3.one * 3f;
        for (float t = 0; t < 1; t += Time.deltaTime / 1.5f) { SetBars(1 - t); yield return null; }
        SetBars(0);
        cardHint.gameObject.SetActive(false);
        yield return Show(card, 1, 1.5f);
        yield return new WaitForSeconds(1.5f);
        cardHint.gameObject.SetActive(true);
        yield return ForKey();
        yield return Fade(1, 1.2f);
        WorkshopTitleMenu.BackToTitle();
    }

    private IEnumerator Fly(Vector3 from, Vector3 to, float time, float sway)
    {
        for (float t = 0; ; t += Time.deltaTime / time)
        {
            sleigh.position = Vector3.LerpUnclamped(from, to, t) + Vector3.up * (Mathf.Sin(t * time * .9f) * .25f * sway);
            sleigh.rotation = Quaternion.LookRotation(to - from) * Quaternion.Euler(Mathf.Cos(t * time * .9f) * -2f * sway, 0, Mathf.Sin(t * time * .7f) * 2f);
            yield return null;
        }
    }
}
