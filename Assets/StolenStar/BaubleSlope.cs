using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Bauble Slope: the climb up Icy Mountain to G.'s cave. Above the cave mouth stands an enormous box of Christmas tree
// ornaments that never got used, and G. has tipped it over: giant glass baubles come bouncing down the run. He's
// laughing about it too, so loudly that the laughs themselves fly out of the cave and slam down on the slope: HA HA in
// English, CHA CHA in Lithuanian (both models are exactly the same size). A red patch on the snow shows where one is
// about to land, and fills up until it does.
//   - three hearts for the whole climb; a bauble or a laugh costs one, and with none left it's back to the foot,
//   - baubles break on a laugh stuck in the snow and go round the rocks, so there's shelter behind both,
//     but a laugh always comes for where you stand.
// The mountain itself is IcyMountain.cs; the models are Resources/Props/BaubleSlope.fbx (ArtSource/BaubleSlope.blend).
internal sealed class BaubleSlope : MonoBehaviour
{
    public static BaubleSlope Instance { get; private set; }
    public static bool Busy { get; private set; }
    public static float Music => Instance != null ? Instance.mix : 0; // how far this stage's music has taken over

    private const float StartZ = -110.5f;           // walking past this starts it
    private const float GateZ = IcyMountain.FootZ;  // G.'s bars come up here behind you
    private const float FinishZ = IcyMountain.LedgeZ - 1.5f;
    private const int Hearts = 3;
    private const float WordHalfX = 3.75f, WordHalfZ = 1.45f; // the red patch, and just what a laugh hits
    private const float WordFlight = 2.7f, WordStays = 1.3f;

    public static readonly Vector3 Start_ = new(IcyMountain.X, IcyMountain.Height(-111.5f) + .1f, -111.5f);
    private static readonly Vector3 Top = new(IcyMountain.X, IcyMountain.Height(-282f) + .1f, -282f);

    // Rocks to shelter behind (metres right of the middle line, z).
    private static readonly Vector2[] Rocks =
    {
        new(-3.6f, -134), new(4.4f, -152), new(-3.2f, -171), new(5.2f, -192), new(-4.8f, -205), new(3.4f, -226), new(-4.2f, -247), new(4.6f, -258),
    };
    private const float RockRadius = 1.45f;

    private sealed class Bauble
    {
        public Transform t;
        public Vector3 at;        // its middle
        public float r, h, vh, vx, vz, hop;
        public Color colour;
        public bool live, heard;
    }

    private sealed class Word
    {
        public Transform root, ha, cha;
        public MeshRenderer frame, fill;
        public MeshFilter frameMesh, fillMesh;
        public BoxCollider solid;
        public Vector3 from, to;
        public float t, spin;
        public bool live, landed;
    }

    private WorkshopWalker walker;
    private Camera eyes;
    private Font font;
    private WorkshopTutorial tutorial;
    private StageCaption caption;
    private ScreenWipe wipe;
    private DialogueBox talk;
    private Material puff;
    private GameObject kit;
    private GrinchCharacter grinch;
    private Transform bars, door, box;
    private BoxCollider barsSolid, mouth;
    private Transform inside;
    private Light glow;
    private ParticleSystem glass, spray;
    private Coroutine scene;
    private readonly List<Bauble> baubles = new();
    private readonly List<Word> words = new();
    private readonly Dictionary<string, AudioClip> clips = new();
    private bool running;
    private int hearts;
    private float nextBauble, nextWord, secondWord, unhurt, shake, knock, laughing;
    private float baseFov;
    private Vector3 lastFeet, drift;

    private AudioSource music;
    private float mix, mixTo;

    private CanvasGroup hud;
    private readonly Image[] heartIcons = new Image[Hearts];
    private Text distance, lookOut;
    private RectTransform progress;
    private Image flash;

    public static BaubleSlope Begin(WorkshopWalker walker, Camera eyes, Font font, WorkshopTutorial tutorial)
    {
        var stage = new GameObject("Bauble Slope Logic").AddComponent<BaubleSlope>();
        stage.walker = walker;
        stage.eyes = eyes;
        stage.font = font;
        stage.tutorial = tutorial;
        Instance = stage;
        stage.Build();
        stage.Restore();
        return stage;
    }

    private void OnDestroy()
    {
        if (Instance != this) return;
        Instance = null;
        Busy = false;
    }

    // ---------- where things are ----------

    private static bool OnRun(Vector3 p) =>
        p.z < GateZ - .3f && p.z > IcyMountain.CaveZ - 12f && Mathf.Abs(p.x - IcyMountain.X) < IcyMountain.Half(p.z) + 3f && p.y > -5f;

    // Label for a manual save here (null = not here).
    public static string PlaceAt(Vector3 p) => !OnRun(p) ? null : p.z < FinishZ + 3f ? "G.'s Doorstep" : "Bauble Slope";

    private static Vector3 Ground(float x, float z) => new(x, IcyMountain.Height(z), z);

    // ---------- building ----------

    private void Build()
    {
        IcyMountain.Build();
        SnowBanks.ClearSpruces(Rect.MinMaxRect(IcyMountain.X - 24f, -312f, IcyMountain.X + 24f, GateZ + 3f), "Bauble Slope");
        puff = Resources.Load<Material>("Materials/PowderPuff");
        baseFov = eyes.fieldOfView;
        caption = StageCaption.Create(transform, font);
        wipe = ScreenWipe.Create(transform, font);
        talk = DialogueBox.Create(transform, font, "THE GRINCH", new Color(.04f, .08f, .035f), new Color(.6f, .9f, .3f), new Color(.2f, .38f, .08f),
            DialogueBox.MakeBlip("Grinch blip", 175f, .55f, .07f), .78f, .045f, .34f);
        music = gameObject.AddComponent<AudioSource>();
        music.clip = Undertunnels.Seamless("Slope/SlopeMusic");
        music.loop = true;
        music.playOnAwake = false;
        music.spatialBlend = 0;
        glass = Burst("Glass", 1.3f, .07f, .26f);
        spray = Burst("Snow spray", .7f, .25f, .9f);
        kit = Resources.Load<GameObject>("Props/BaubleSlope");
        BuildWalls();
        BuildCave();
        BuildRocks();
        BuildBars();
        for (int i = 0; i < 30; i++) baubles.Add(MakeBauble(i));
        for (int i = 0; i < 3; i++) words.Add(MakeWord());
        BuildHud();
    }

    private static readonly Color[] Colours =
    {
        new(.80f, .12f, .17f), new(.10f, .45f, .72f), new(.16f, .52f, .24f), new(.55f, .22f, .62f), new(.90f, .45f, .12f), new(.88f, .30f, .52f),
    };
    private readonly Dictionary<string, Material> paints = new();

    private Material Paint(Material from, Color? main = null)
    {
        string name = from.name;
        if (name.StartsWith("Bauble main") && main.HasValue) name += main.Value.ToString();
        if (paints.TryGetValue(name, out var m)) return m;
        if (name.StartsWith("Slope glow core")) m = StageKit.Glow(name, new Color(.95f, 1.6f, .5f));
        else if (name.StartsWith("Slope glow")) m = StageKit.Glow(name, new Color(.16f, .62f, .12f));
        else m = StageKit.Toon(name, main.HasValue && name.StartsWith("Bauble main") ? main.Value : from.GetColor("_BaseColor"));
        return paints[name] = m;
    }

    // One of the kit's models under a pivot of its own (the imported model keeps its own turn).
    private Transform Piece(string part, Transform parent, Color? main = null)
    {
        var pivot = new GameObject(part).transform;
        pivot.SetParent(parent, false);
        var source = kit != null ? kit.transform.Find(part) : null;
        if (source == null) return pivot;
        var body = Instantiate(source.gameObject, pivot).transform;
        body.localPosition = Vector3.zero;
        body.localRotation = kit.transform.rotation * source.localRotation;
        body.localScale = Vector3.Scale(kit.transform.localScale, source.localScale);
        foreach (var r in body.GetComponentsInChildren<Renderer>())
        {
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++) mats[i] = Paint(mats[i], main);
            r.sharedMaterials = mats;
        }
        return pivot;
    }

    private BoxCollider Solid(string name, Vector3 at, Vector3 size, float yaw = 0)
    {
        var c = new GameObject(name).AddComponent<BoxCollider>();
        c.transform.SetParent(transform, false);
        c.transform.SetPositionAndRotation(at, Quaternion.Euler(0, yaw, 0));
        c.size = size;
        return c;
    }

    private void BuildWalls()
    {
        foreach (int side in new[] { -1, 1 })
            for (float z = GateZ; z > IcyMountain.CaveZ - 4f; z -= 6f)
            {
                if (side > 0 && z < -279f && z > -291f) continue; // (the way out onto the Howling Ledge)
                Vector3 a = Ground(IcyMountain.X + side * (IcyMountain.Half(z) + .5f), z), b = Ground(IcyMountain.X + side * (IcyMountain.Half(z - 6f) + .5f), z - 6f);
                var c = Solid("Slope wall", (a + b) / 2 + Vector3.up * 5f, new Vector3(.4f, 18f, 6.6f));
                c.transform.rotation = Quaternion.LookRotation(new Vector3(b.x - a.x, 0, b.z - a.z));
            }
        // nobody walks into the cave
        mouth = Solid("Cave mouth wall", IcyMountain.Cave + new Vector3(0, 6f, 2.2f), new Vector3(30f, 14f, .4f));
        // once the door has melted you can step inside, but only just
        inside = new GameObject("Cave walls").transform;
        inside.SetParent(transform, false);
        foreach (int side in new[] { -1, 1 })
        {
            Solid("Cave front", IcyMountain.Cave + new Vector3(side * 10.2f, 6f, 2.2f), new Vector3(9.6f, 14f, .4f)).transform.SetParent(inside, true);
            Solid("Cave side", IcyMountain.Cave + new Vector3(side * 5.4f, 6f, -2f), new Vector3(.4f, 14f, 8.4f)).transform.SetParent(inside, true);
        }
        Solid("Cave back", IcyMountain.Cave + new Vector3(0, 6f, -2.2f), new Vector3(12f, 14f, .4f)).transform.SetParent(inside, true);
        // either side of the ledge's opening
        Solid("Ledge opening", new Vector3(25.9f, 66f, -280.7f), new Vector3(.4f, 18f, 2f));
        Solid("Ledge opening", new Vector3(25.9f, 66f, -290.4f), new Vector3(.4f, 18f, 4.6f));
    }

    private void BuildCave()
    {
        var cave = Piece("Cave", transform);
        cave.position = IcyMountain.Cave;
        Piece("Cave inside", transform).position = IcyMountain.Cave;
        box = Piece("Box", transform);
        box.SetPositionAndRotation(IcyMountain.Cave + new Vector3(0, 14.2f, 1.6f), Quaternion.Euler(11f, 0, 0));
        // a heap of baubles still in the box
        var pile = new System.Random(5);
        for (int i = 0; i < 16; i++)
        {
            float r = .75f + .45f * (float)pile.NextDouble();
            var b = Piece("Ball " + "ABC"[i % 3], box, Colours[i % Colours.Length]);
            b.localPosition = new Vector3(-4f + 2.65f * (i % 4) + (float)pile.NextDouble() * .5f, .4f + r + i / 8 * 1.7f, -1.6f - i / 4 % 2 * 2.2f);
            b.localRotation = Quaternion.Euler(pile.Next(-50, 50), pile.Next(360), pile.Next(-40, 40));
            b.localScale = Vector3.one * r;
        }
        // what it says on the lid
        var board = StageKit.Toon("Box label", new Color(.93f, .87f, .72f));
        var label = StageKit.Part(PrimitiveType.Cube, box, "Box label", new Vector3(0, -1.5f, 1.72f), new Vector3(8.4f, 1.9f, .1f), board, new Vector3(-23f, 0, 0));
        StageKit.Sign(box, font, "ORNAMENTS FOR OUR TREE\nnever used   - G.", label.position + label.forward * .16f, label.forward, 8.1f, 1.8f, 120, new Color(.13f, .3f, .1f));
        glow = new GameObject("Cave glow").AddComponent<Light>();
        glow.transform.SetParent(transform, false);
        glow.transform.position = IcyMountain.Cave + new Vector3(0, 4.5f, 2f);
        glow.type = LightType.Point;
        glow.color = new Color(.5f, 1f, .3f);
        glow.range = 24f;
        glow.intensity = 2.2f;
        grinch = GrinchCharacter.Create(transform, puff);
        if (grinch != null) grinch.transform.localScale = Vector3.one * 1.9f;

        // G.'s door: a slab of ice that grows across the cave mouth
        door = new GameObject("Ice door").transform;
        door.SetParent(transform, false);
        door.position = IcyMountain.Cave + new Vector3(0, 0, -.6f);
        var ice = StageKit.Toon("Ice door", new Color(.55f, .78f, .92f));
        var pale = StageKit.Toon("Ice door edge", new Color(.78f, .92f, 1f));
        for (int i = 0; i < 7; i++)
        {
            float x = -5.7f + i * 1.9f, h = 9.6f - Mathf.Abs(i - 3) * .75f;
            StageKit.Part(PrimitiveType.Cube, door, "Ice slab", new Vector3(x, h / 2 - .4f, i % 2 * .35f), new Vector3(2.1f, h, 1f), i % 2 == 0 ? ice : pale, new Vector3(0, i * 13 % 17 - 8, i * 7 % 9 - 4));
        }
    }

    private void BuildRocks()
    {
        for (int i = 0; i < Rocks.Length; i++)
        {
            var rock = Piece(i % 2 == 0 ? "Rock A" : "Rock B", transform);
            rock.SetPositionAndRotation(Ground(IcyMountain.X + Rocks[i].x, Rocks[i].y) - Vector3.up * .25f, Quaternion.Euler(0, i * 67, 0));
            var c = new GameObject("Rock (solid)").AddComponent<CapsuleCollider>();
            c.transform.SetParent(rock, false);
            c.center = Vector3.up * 1f;
            c.radius = RockRadius - .15f;
            c.height = 6f;
        }
    }

    // The gap in the yard's fence, and the bars that shut it behind you.
    private void BuildBars()
    {
        var wood = StageKit.Toon("Yard fence", new Color(.47f, .3f, .17f));
        bars = new GameObject("G.'s bars").transform;
        bars.SetParent(transform, false);
        bars.position = new Vector3(IcyMountain.X, StageKit.Ground(IcyMountain.X, GateZ), GateZ);
        for (int i = 0; i < 9; i++)
            StageKit.Part(PrimitiveType.Cube, bars, "Bar", new Vector3(-3.2f + i * .8f, 1.0f, 0), new Vector3(.24f, 2.6f + i * 5 % 3 * .22f, .24f), wood, new Vector3(0, i * 23, i * 7 % 9 - 4));
        foreach (float y in new[] { .7f, 1.6f })
            StageKit.Part(PrimitiveType.Cube, bars, "Rail", new Vector3(0, y, -.16f), new Vector3(7.1f, .16f, .1f), wood);
        barsSolid = Solid("Bars (solid)", new Vector3(IcyMountain.X, bars.position.y + 5f, GateZ), new Vector3(16.6f, 14f, .4f));
    }

    private Bauble MakeBauble(int i)
    {
        var c = Colours[i % Colours.Length];
        var b = new Bauble { t = Piece("Ball " + "ABC"[i % 3], transform, c), colour = c };
        b.t.gameObject.SetActive(false);
        return b;
    }

    private Word MakeWord()
    {
        var w = new Word { root = new GameObject("G.'s laugh").transform };
        w.root.SetParent(transform, false);
        w.ha = Piece("HA HA", w.root);
        w.cha = Piece("CHA CHA", w.root);
        w.solid = w.root.gameObject.AddComponent<BoxCollider>();
        w.solid.center = new Vector3(0, 1.2f, 0);
        w.solid.size = new Vector3(7f, 2.4f, .95f);
        (MeshFilter, MeshRenderer) Patch(string name, Material m)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var f = go.AddComponent<MeshFilter>();
            f.sharedMesh = new Mesh { name = name };
            f.sharedMesh.MarkDynamic();
            Merged.Reshaped.Add(f.sharedMesh);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return (f, r);
        }
        (w.frameMesh, w.frame) = Patch("Landing patch edge", StageKit.Glow("Landing patch edge", new Color(1f, .08f, .05f)));
        (w.fillMesh, w.fill) = Patch("Landing patch", new Material(Resources.Load<Shader>("TitleSnowParticle")) { name = "Landing patch" });
        Hide(w);
        return w;
    }

    private ParticleSystem Burst(string name, float gravity, float small, float big)
    {
        var ps = new GameObject(name).AddComponent<ParticleSystem>();
        ps.transform.SetParent(transform, false);
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(.5f, 1.2f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(2f, 7f);
        main.startSize = new ParticleSystem.MinMaxCurve(small, big);
        main.gravityModifier = gravity;
        main.maxParticles = 700;
        var emission = ps.emission;
        emission.rateOverTime = 0;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = .8f;
        var pr = ps.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = puff;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return ps;
    }

    private static void Emit(ParticleSystem ps, Vector3 at, int count, Color c, Vector3 spread)
    {
        ps.transform.position = at;
        var shape = ps.shape;
        shape.scale = spread;
        var main = ps.main;
        main.startColor = c;
        ps.Emit(count);
    }

    private void BuildHud()
    {
        var canvas = StageKit.Overlay(transform, "Slope HUD", 23);
        canvas.GetComponent<GraphicRaycaster>().enabled = false;
        flash = StageKit.Fill(canvas.transform, "Hurt flash", new Vector2(.5f, .5f), Vector2.zero, Vector2.zero, Color.clear);
        flash.sprite = null;
        flash.rectTransform.anchorMin = Vector2.zero;
        flash.rectTransform.anchorMax = Vector2.one;
        flash.rectTransform.offsetMin = flash.rectTransform.offsetMax = Vector2.zero;
        var rt = StageKit.Rect(canvas.transform, "Slope", new Vector2(.5f, 0), new Vector2(0, 34), new Vector2(560, 124));
        hud = rt.gameObject.AddComponent<CanvasGroup>();
        hud.alpha = 0;
        hud.blocksRaycasts = false;
        StageKit.Fill(rt, "Back", new Vector2(.5f, .5f), Vector2.zero, new Vector2(560, 124), StageKit.Ink);
        for (int i = 0; i < Hearts; i++)
        {
            heartIcons[i] = StageKit.Fill(rt, "Heart", new Vector2(.5f, 1), new Vector2((i - 1) * 62, -10), new Vector2(50, 50), Color.white);
            heartIcons[i].sprite = HudSprites.Heart();
            heartIcons[i].type = Image.Type.Simple;
            heartIcons[i].rectTransform.pivot = new Vector2(.5f, .5f);
            heartIcons[i].rectTransform.anchoredPosition = new Vector2((i - 1) * 62, -36);
        }
        distance = StageKit.Label(rt, font, "", 22, StageKit.Cream, TextAnchor.MiddleCenter, new Vector2(.5f, 0), new Vector2(0, 28), new Vector2(520, 30));
        StageKit.Fill(rt, "Track", new Vector2(.5f, 0), new Vector2(0, 14), new Vector2(480, 9), new Color(1, 1, 1, .16f));
        progress = StageKit.Fill(rt, "Progress", new Vector2(.5f, 0), new Vector2(-240, 14), new Vector2(0, 9), new Color(.6f, .9f, .35f)).rectTransform;
        progress.pivot = new Vector2(0, 0);
        progress.anchoredPosition = new Vector2(-240, 14);
        lookOut = StageKit.Label(canvas.transform, font, "LOOK OUT!", 46, new Color(1f, .35f, .25f), TextAnchor.MiddleCenter, new Vector2(.5f, 0), new Vector2(0, 176), new Vector2(700, 64));
        StageKit.Outlined(lookOut);
        lookOut.gameObject.SetActive(false);
    }

    // ---------- state ----------

    public void Restore()
    {
        if (scene != null) StopCoroutine(scene);
        StopAllCoroutines();
        scene = null;
        Busy = false;
        caption.Hide();
        talk.Clear();
        Calm();
        eyes.fieldOfView = baseFov;
        if (shake > 0 && walker != null) walker.Roll = 0;
        shake = knock = 0;
        hud.alpha = 0;
        bool climbed = GameProgress.Has(Milestone.SlopeClimbed), begun = GameProgress.Has(Milestone.SlopeStarted);
        SetBars(begun && !climbed ? 1 : 0);
        bool melted = GameProgress.Has(Milestone.GateMelted);
        SetDoor(climbed && !melted ? 1 : 0);
        OpenMouth(melted);
        if (grinch != null)
        {
            grinch.Show(!climbed);
            if (!climbed) grinch.Stand(IcyMountain.Cave + new Vector3(0, 0, 1f), Vector3.forward);
        }
        running = begun && !climbed;
        if (!running) return;
        // (a climb always begins at the foot, wherever it was saved)
        walker.Place(Start_, Quaternion.Euler(0, 180f, 0), -6f);
        Ready();
        caption.Show("BAUBLE SLOPE", "Dodge the baubles and G.'s laughter, all the way up to his cave. You have three hearts!", 4f);
    }

    // Clears the slope.
    private void Calm()
    {
        running = false;
        mixTo = 0;
        secondWord = 0;
        foreach (var b in baubles) { b.live = false; b.t.gameObject.SetActive(false); }
        foreach (var w in words) Hide(w);
        lookOut.gameObject.SetActive(false);
    }

    private void Ready()
    {
        running = true;
        hearts = Hearts;
        unhurt = 1.5f;
        nextBauble = 0;
        nextWord = 6f;
        secondWord = 0;
        lastFeet = walker.transform.position;
        drift = Vector3.zero;
        mixTo = 1;
        // some are on their way already
        for (int i = 0; i < 6; i++) Throw(-262f + i * 15f + Random.Range(-4f, 4f));
    }

    private void SetBars(float up)
    {
        bars.gameObject.SetActive(up > 0);
        var p = bars.position;
        p.y = StageKit.Ground(IcyMountain.X, GateZ) - 2.7f * (1 - up);
        bars.position = p;
        barsSolid.enabled = up > 0;
    }

    private void SetDoor(float up)
    {
        door.gameObject.SetActive(up > 0);
        door.localScale = new Vector3(1, Mathf.Max(.01f, up), 1);
    }

    // The fire beside it melts the door (0 = whole, 1 = gone; see HowlingLedge.cs).
    public Vector3 Door => door.position;
    public void MeltDoor(float gone)
    {
        SetDoor(1 - gone);
        if (gone > 0) door.localScale = new Vector3(1 - .12f * gone, Mathf.Max(.01f, 1 - gone), 1 - .55f * gone);
    }

    public void OpenMouth(bool open)
    {
        mouth.enabled = !open;
        inside.gameObject.SetActive(open);
    }

    private static void Hide(Word w)
    {
        w.live = w.landed = false;
        w.root.gameObject.SetActive(false);
        w.solid.enabled = false;
        w.frame.enabled = w.fill.enabled = false;
    }

    // ---------- every frame ----------

    private void Update()
    {
        AnimateMusic();
        if (walker == null || Time.timeScale == 0) return;
        float dt = Time.deltaTime;
        var p = walker.transform.position;
        laughing = Mathf.Max(0, laughing - dt);
        glow.intensity = 2.2f + (laughing > 0 ? 4f * Mathf.Abs(Mathf.Sin(Time.time * 11f)) : .4f * Mathf.Sin(Time.time * 1.7f));
        if (grinch != null && grinch.gameObject.activeSelf && !grinch.Busy) { grinch.Talk = talk.Talk; grinch.Watch(p, dt); }
        flash.color = Color.Lerp(flash.color, Color.clear, dt * 5f);
        for (int i = 0; i < Hearts; i++)
        {
            bool full = i < hearts;
            heartIcons[i].color = full ? new Color(.93f, .22f, .26f) : new Color(1, 1, 1, .15f);
            float beat = full && hearts == 1 ? 1 + .12f * Mathf.Abs(Mathf.Sin(Time.time * 5f)) : 1;
            heartIcons[i].rectTransform.localScale = Vector3.one * beat;
        }
        hud.alpha = Mathf.MoveTowards(hud.alpha, running && !Busy ? 1 : 0, dt * 4f);

        bool playing = running && !Busy;
        if (playing) drift = Vector3.Lerp(drift, (p - lastFeet) / Mathf.Max(dt, .001f), 1 - Mathf.Exp(-5f * dt));
        lastFeet = p;
        MoveBaubles(dt, p, playing);
        MoveWords(dt, p, playing);
        if (Busy) return;

        if (shake > 0)
        {
            shake = Mathf.Max(0, shake - dt * 1.7f);
            walker.Roll = Mathf.Sin(Time.time * 46f) * 5f * shake;
        }
        if (knock > 0)
        {
            knock -= dt;
            walker.Carry(new Vector3(0, 0, 5.5f * dt)); // (knocked back down the slope a little)
        }
        if (!walker.enabled) return;

        if (!running)
        {
            if (!OnRun(p) || !GameProgress.Has(Milestone.MountainReached) || GameProgress.Has(Milestone.SlopeClimbed)) return;
            tutorial?.OfferMarker(IcyMountain.Cave + Vector3.up * 5f, "G.'s cave");
            if (p.z < StartZ) scene = StartCoroutine(Opening());
            return;
        }

        unhurt -= dt;
        float share = Mathf.InverseLerp(GateZ, FinishZ, p.z);
        distance.text = Loc.F("{0} m to G.'s cave", Mathf.Max(0, Mathf.RoundToInt(p.z - FinishZ)));
        progress.sizeDelta = new Vector2(480 * share, 9);

        nextBauble -= dt;
        if (nextBauble <= 0)
        {
            Throw();
            nextBauble = Mathf.Lerp(1.5f, 1f, share) * Random.Range(.75f, 1.25f);
        }
        nextWord -= dt;
        if (nextWord <= 0 && p.z > FinishZ + 9f)
        {
            Laugh(p, drift * .8f);
            nextWord = Mathf.Lerp(7.5f, 5.5f, share) * Random.Range(.9f, 1.15f);
            secondWord = share > .45f && Random.value < .5f ? 1.1f : 0;
        }
        if (secondWord > 0 && (secondWord -= dt) <= 0 && p.z > FinishZ + 9f) Laugh(p, drift * 1.6f, false);

        if (hearts <= 0) scene = StartCoroutine(Lost());
        else if (p.z < FinishZ && OnRun(p)) scene = StartCoroutine(Arrive());
    }

    // ---------- baubles ----------

    // Sends one out of the box (or, at the start, from somewhere already on its way down).
    private void Throw(float z = 0)
    {
        Bauble b = null;
        foreach (var c in baubles) if (!c.live && (b == null || Random.value < .3f)) b = c;
        if (b == null) return;
        bool boxed = z == 0;
        b.live = true;
        b.heard = false;
        b.r = Random.value < .22f ? Random.Range(.5f, .65f) : Random.Range(.8f, 1.15f);
        b.vz = Random.Range(7.5f, 9.8f) * (b.r < .7f ? 1.15f : 1f);
        b.hop = Random.Range(1.5f, 5.5f);
        float x = IcyMountain.X + Random.Range(-4f, 4f);
        if (boxed) z = IcyMountain.CaveZ + 4.5f;
        b.h = boxed ? 15.2f : 0;
        b.vh = 1f;
        // some of them are meant for you, the rest go anywhere
        var me = walker.transform.position;
        float aim = Random.value < .4f ? me.x + Random.Range(-1.2f, 1.2f) : IcyMountain.X + Random.Range(-6.5f, 6.5f);
        b.vx = Mathf.Clamp((aim - x) / Mathf.Max(1.5f, (Mathf.Max(me.z, z + 20f) - z) / b.vz), -2.6f, 2.6f);
        b.at = new Vector3(x, IcyMountain.Height(z) + b.r + b.h, z);
        b.t.localScale = Vector3.one * b.r;
        b.t.SetPositionAndRotation(b.at, Random.rotation);
        b.t.gameObject.SetActive(true);
    }

    private void MoveBaubles(float dt, Vector3 me, bool playing)
    {
        foreach (var b in baubles)
        {
            if (!b.live) continue;
            float half = IcyMountain.Half(b.at.z) - b.r + .2f;
            float x = b.at.x + b.vx * dt, z = b.at.z + b.vz * dt;
            if (Mathf.Abs(x - IcyMountain.X) > half)
            {
                x = IcyMountain.X + Mathf.Sign(x - IcyMountain.X) * half;
                b.vx = -b.vx * .8f;
            }
            b.vh -= 16f * dt;
            b.h += b.vh * dt;
            if (b.h <= 0)
            {
                b.h = 0;
                if (b.vh < -2f || b.vh < 0 && b.hop > 2.2f)
                {
                    float near = Vector3.Distance(b.at, me);
                    if (near < 26f) Play("Slope/BaubleBounce", .5f * Mathf.Clamp01(b.hop / 4f), Random.Range(.85f, 1.2f) / Mathf.Lerp(.8f, 1.2f, b.r), b.at);
                    if (near < 40f) Emit(spray, new Vector3(x, IcyMountain.Height(z) + .1f, z), 5, new Color(.95f, .97f, 1f, .8f), new Vector3(1, .3f, 1));
                }
                b.vh = b.hop * Random.Range(.75f, 1.15f);
            }
            var to = new Vector3(x, IcyMountain.Height(z) + b.r + b.h, z);
            var step = to - b.at;
            b.at = to;
            var axis = Vector3.Cross(Vector3.up, new Vector3(step.x, 0, step.z));
            b.t.SetPositionAndRotation(to, Quaternion.AngleAxis(new Vector2(step.x, step.z).magnitude / b.r * Mathf.Rad2Deg, axis) * b.t.rotation);

            if (z > GateZ - 1.5f) { Shatter(b, me); continue; }
            bool broke = false;
            if (b.h < 2.2f)
            {
                foreach (var rock in Rocks)
                {
                    var off = new Vector2(x - IcyMountain.X - rock.x, z - rock.y);
                    if (off.magnitude >= b.r + RockRadius - .25f || off.y > .3f) continue;
                    // square on, it breaks; anything else glances off to the side
                    if (Mathf.Abs(off.x) < .45f) broke = true;
                    else b.vx = Mathf.Sign(off.x) * Mathf.Max(4.5f, Mathf.Abs(b.vx));
                }
                foreach (var w in words)
                    if (w.live && w.landed && Mathf.Abs(x - w.to.x) < 3.5f + b.r * .6f && Mathf.Abs(z - w.to.z) < .5f + b.r) broke = true;
            }
            if (Mathf.Abs(b.vx) > 2.6f) b.vx = Mathf.MoveTowards(b.vx, Mathf.Sign(b.vx) * 1.5f, dt * 5f);
            if (broke) { Shatter(b, me); continue; }
            if (!playing) continue;
            // you, from the boots to the hat
            var close = me + Vector3.up * Mathf.Clamp(b.at.y - me.y, .25f, 1.2f);
            if ((b.at - close).magnitude < b.r * .93f + .25f)
            {
                Shatter(b, me);
                Hurt();
            }
        }
    }

    private void Shatter(Bauble b, Vector3 me)
    {
        b.live = false;
        b.t.gameObject.SetActive(false);
        if (Vector3.Distance(b.at, me) > 70f) return;
        Emit(glass, b.at, 26, b.colour, Vector3.one * b.r);
        Emit(glass, b.at, 8, new Color(1f, .85f, .5f), Vector3.one * b.r);
        Play("Slope/BaubleSmash", .75f, Random.Range(.9f, 1.15f), b.at);
    }

    // ---------- G.'s laugh ----------

    private void Laugh(Vector3 me, Vector3 lead, bool aloud = true)
    {
        Word w = null;
        foreach (var c in words) if (!c.live) w = c;
        if (w == null) return;
        w.live = true;
        w.landed = false;
        w.t = 0;
        w.spin = Random.value < .5f ? -1 : 1;
        w.from = IcyMountain.Cave + new Vector3(0, 4f, 3f);
        float z = Mathf.Clamp(me.z + Mathf.Clamp(lead.z, -5f, 3f), FinishZ + 4f, GateZ - 4f);
        float x = IcyMountain.X + Mathf.Clamp(me.x + Mathf.Clamp(lead.x, -2f, 2f) - IcyMountain.X, -4.1f, 4.1f);
        w.to = Ground(x, z);
        w.ha.gameObject.SetActive(!Loc.Lithuanian);
        w.cha.gameObject.SetActive(Loc.Lithuanian);
        w.root.position = w.from;
        w.root.localScale = Vector3.one * .1f;
        w.root.gameObject.SetActive(true);
        Frame(w.frameMesh.sharedMesh, w.to, WordHalfX, WordHalfZ, .2f);
        w.frame.enabled = true;
        w.fill.enabled = true;
        FillPatch(w, .02f);
        if (aloud)
        {
            Play(Undertunnels.Louder(ref laughClips[laughTurn], "Slope/Laugh" + (laughTurn + 1), .9f), .85f, Random.Range(.92f, 1.04f));
            laughTurn = (laughTurn + 1) % laughClips.Length;
        }
        laughing = 2.2f;
        if (grinch != null) grinch.Laugh(2.4f);
    }

    private readonly AudioClip[] laughClips = new AudioClip[3];
    private int laughTurn;

    // The patch lies on the snow: a mesh that follows the slope.
    private static readonly List<Vector3> patchVerts = new();
    private static readonly List<int> patchTris = new();
    private static readonly List<Vector2> patchUvs = new();
    private static readonly List<Color> patchColours = new();

    private static void Quad(Vector3 at, float x0, float x1, float z0, float z1, float lift)
    {
        const int Steps = 4;
        for (int i = 0; i < Steps; i++)
        {
            float a = Mathf.Lerp(z0, z1, i / (float)Steps), b = Mathf.Lerp(z0, z1, (i + 1f) / Steps);
            int n = patchVerts.Count;
            foreach (var (x, z) in new[] { (x0, a), (x1, a), (x0, b), (x1, b) }) patchVerts.Add(Ground(at.x + x, at.z + z) + Vector3.up * lift);
            foreach (int k in new[] { 0, 2, 1, 1, 2, 3 }) patchTris.Add(n + k);
        }
    }

    private static void Commit(Mesh m)
    {
        m.Clear();
        m.SetVertices(patchVerts);
        if (patchUvs.Count > 0) { m.SetUVs(0, patchUvs); m.SetColors(patchColours); }
        m.SetTriangles(patchTris, 0);
        m.RecalculateBounds();
        patchUvs.Clear();
        patchColours.Clear();
        patchVerts.Clear();
        patchTris.Clear();
    }

    private static void Frame(Mesh m, Vector3 at, float hx, float hz, float thick)
    {
        const float Lift = .24f; // (clear of the bumps in the snow)
        Quad(at, -hx, hx, -hz, -hz + thick, Lift);
        Quad(at, -hx, hx, hz - thick, hz, Lift);
        Quad(at, -hx, -hx + thick, -hz + thick, hz - thick, Lift);
        Quad(at, hx - thick, hx, -hz + thick, hz - thick, Lift);
        Commit(m);
    }

    private static void FillPatch(Word w, float k)
    {
        Quad(w.to, -WordHalfX * k, WordHalfX * k, -WordHalfZ * k, WordHalfZ * k, .21f);
        // (see-through: its shader takes the colour from the corners, and is at its fullest in the middle of the uv square)
        var c = new Color(1f, .25f, .15f, Mathf.Lerp(.3f, .6f, k));
        for (int i = 0; i < patchVerts.Count; i++) { patchUvs.Add(new Vector2(.5f, .5f)); patchColours.Add(c); }
        Commit(w.fillMesh.sharedMesh);
    }

    private void MoveWords(float dt, Vector3 me, bool playing)
    {
        bool under = false;
        foreach (var w in words)
        {
            if (!w.live) continue;
            w.t += dt;
            if (!w.landed)
            {
                float k = Mathf.Clamp01(w.t / WordFlight), over = Mathf.Clamp01(k / .72f), drop = Mathf.Clamp01((k - .72f) / .28f);
                // out of the cave in a high arc, growing, to hang over the patch; then down it comes
                var above = w.to + Vector3.up * 13f;
                var at = Vector3.Lerp(w.from, above, Mathf.SmoothStep(0, 1, over)) + Vector3.up * (Mathf.Sin(over * Mathf.PI) * 11f);
                if (drop > 0) at = Vector3.Lerp(above, w.to, drop * drop);
                w.root.SetPositionAndRotation(at, Quaternion.Euler((1 - over) * 200f, (1 - over) * 340f * w.spin, Mathf.Sin(w.t * 9f) * 5f * (1 - drop)));
                w.root.localScale = Vector3.one * Mathf.Lerp(.15f, 1f, over);
                FillPatch(w, Mathf.Max(.02f, k));
                w.frame.enabled = k < .5f || Mathf.Repeat(w.t * 7f, 1) < .65f; // (blinks when it's close)
                if (w.t - dt < WordFlight * .45f && w.t >= WordFlight * .45f) Play("Slope/WordWhistle", .55f, 1.15f, null);
                bool inside = Mathf.Abs(me.x - w.to.x) < WordHalfX + .25f && Mathf.Abs(me.z - w.to.z) < WordHalfZ + .25f;
                under |= inside;
                if (k < 1) continue;
                w.landed = true;
                w.t = 0;
                w.root.SetPositionAndRotation(w.to - Vector3.up * .15f, Quaternion.Euler(-4f, 0, w.spin * 2f));
                w.frame.enabled = w.fill.enabled = false;
                float near = Vector3.Distance(me, w.to);
                Play("Slope/WordSlam", 1f, Random.Range(.92f, 1.06f), w.to);
                Emit(spray, w.to + Vector3.up * .3f, 60, new Color(.95f, .97f, 1f, .9f), new Vector3(4.2f, .4f, 1.2f));
                if (playing) shake = Mathf.Max(shake, .7f * Mathf.Clamp01(1 - near / 18f));
                if (playing && inside && me.y - w.to.y < 4f)
                {
                    Crumble(w);
                    Hurt();
                }
                else w.solid.enabled = true; // (stuck in the snow, it stops baubles)
            }
            else if (w.t > WordStays) Crumble(w);
        }
        lookOut.gameObject.SetActive(playing && under);
        if (under) lookOut.color = Color.Lerp(new Color(1f, .35f, .25f), new Color(1f, .85f, .4f), Mathf.PingPong(Time.time * 6f, 1));
    }

    private void Crumble(Word w)
    {
        Emit(glass, w.root.position + Vector3.up * 1.2f, 60, new Color(.4f, .75f, .25f), new Vector3(4.2f, 1.3f, .6f));
        Emit(spray, w.root.position + Vector3.up * .4f, 16, new Color(.95f, .97f, 1f, .8f), new Vector3(4.2f, .4f, .6f));
        Hide(w);
    }

    // ---------- hearts ----------

    private void Hurt()
    {
        if (unhurt > 0 || hearts <= 0) return;
        hearts--;
        unhurt = 1.6f;
        shake = 1;
        knock = .35f;
        flash.color = new Color(.85f, .1f, .08f, .5f);
        Play("Slope/Hit", 1f, Random.Range(.95f, 1.05f));
    }

    private IEnumerator Lost()
    {
        Busy = true;
        walker.enabled = false;
        lookOut.gameObject.SetActive(false);
        if (grinch != null) grinch.Laugh(5f);
        laughing = 3f;
        var at = walker.transform.position;
        var rot = walker.transform.rotation;
        float pitch = walker.Pitch;
        for (float t = 0; t < 1; t += Time.deltaTime / .6f)
        {
            walker.Roll = 38f * t * t;
            walker.Place(at, rot, Mathf.Lerp(pitch, -28f, t));
            yield return null;
        }
        yield return wipe.Run("KNOCKED OFF THE MOUNTAIN!", "Out of hearts. Back to the foot of the slope you go.", default, null, () =>
        {
            Calm();
            walker.Roll = 0;
            shake = knock = 0;
            hearts = Hearts;
            walker.Place(Start_, Quaternion.Euler(0, 180f, 0), -6f);
        });
        Ready();
        walker.enabled = true;
        Busy = false;
        scene = null;
    }

    // ---------- the beginning and the end ----------

    private IEnumerator Look(Vector3 target, float fov, float time)
    {
        var rot = walker.transform.rotation;
        float pitch = walker.Pitch, fov0 = eyes.fieldOfView;
        var at = walker.transform.position;
        var d = target - (at + Vector3.up * 1.24f);
        var to = Quaternion.LookRotation(new Vector3(d.x, 0, d.z));
        float up = -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
        for (float t = 0; t < 1; t += Time.deltaTime / time)
        {
            float e = Mathf.SmoothStep(0, 1, t);
            walker.Place(at, Quaternion.Slerp(rot, to, e), Mathf.Lerp(pitch, up, e));
            eyes.fieldOfView = Mathf.Lerp(fov0, fov, e);
            yield return null;
        }
        walker.Place(at, to, up);
        eyes.fieldOfView = fov;
    }

    private IEnumerator Opening()
    {
        Busy = true;
        walker.enabled = false;
        GameProgress.Reach(Milestone.SlopeStarted, Start_, 180f);
        // the bars come up behind you
        Play("Undertunnels/GateRise", .8f, 1.2f);
        for (float t = 0; t < 1; t += Time.deltaTime / .6f) { SetBars(Mathf.SmoothStep(.02f, 1, t)); yield return null; }
        SetBars(1);
        // up there, by the cave: G. himself
        yield return Look(IcyMountain.Cave + Vector3.up * 9f, 10f, 1.3f);
        if (grinch != null) grinch.RaiseSack = 1;
        yield return talk.Say("WHO'S THAT ON MY MOUNTAIN?! Can't you read? KEEP OUT!");
        if (grinch != null) grinch.RaiseSack = 0;
        yield return talk.Say("See this box? Christmas tree ornaments. Fifty years I've kept them, for a tree nobody ever asked me to help with.");
        Play("Slope/BoxTip", 1f);
        yield return talk.Say("Santa's little helper wants Christmas back? Then CATCH!");
        yield return talk.Close();
        Play(Undertunnels.Louder(ref laughClips[0], "Slope/Laugh1", .9f), .9f);
        if (grinch != null) grinch.Laugh(2.5f);
        laughing = 2.5f;
        for (int i = 0; i < 5; i++) { Throw(); yield return new WaitForSeconds(.22f); }
        yield return Look(IcyMountain.Cave + Vector3.up * 9f, baseFov, .8f);
        Ready();
        caption.Show("BAUBLE SLOPE", "Dodge the baubles and G.'s laughter, all the way up to his cave. You have three hearts!", 4f);
        walker.enabled = true;
        Busy = false;
        scene = null;
    }

    private IEnumerator Arrive()
    {
        Busy = true;
        walker.enabled = false;
        walker.Roll = 0;
        shake = knock = 0;
        GameProgress.Reach(Milestone.SlopeClimbed, Top, 180f);
        var me = walker.transform.position;
        foreach (var b in baubles) if (b.live) Shatter(b, me);
        foreach (var w in words) if (w.live) Crumble(w);
        Calm();
        laughing = 0;
        SetBars(0);
        var g = IcyMountain.Cave + new Vector3(0, 0, 1f);
        yield return Look(g + Vector3.up * 3.4f, baseFov * .75f, .9f);
        yield return talk.Say("HA HA HA... ha... huh? You... climbed all the way up here?");
        yield return talk.Say("Nobody ever climbs up here. Nobody ever even tried.");
        yield return talk.Say("Hmph! Don't you look at me like that. Go home!");
        yield return talk.Close();
        Coroutine drop = null;
        if (grinch != null)
        {
            // off he goes in such a hurry that something falls out of his sack
            if (HowlingLedge.Instance != null) drop = StartCoroutine(HowlingLedge.Instance.DropShard(grinch.transform.position + Vector3.up * 3.6f));
            Play("Needlewood/GrinchLand", .6f);
            yield return grinch.Leap(IcyMountain.Cave + new Vector3(0, 0, -7.5f), 2.2f, .75f, IcyMountain.Cave + new Vector3(0, 0, -20f));
        }
        Play("Path/Freeze", .9f);
        Play(Undertunnels.Louder(ref doorClip, "Undertunnels/GateRise", .85f), .9f, .85f);
        for (float t = 0; t < 1; t += Time.deltaTime / 1.3f)
        {
            SetDoor(Mathf.SmoothStep(.02f, 1, t));
            walker.Roll = Mathf.Sin(Time.time * 40f) * 1.2f * (1 - t);
            yield return null;
        }
        SetDoor(1);
        walker.Roll = 0;
        if (grinch != null) grinch.Show(false);
        if (drop != null)
        {
            yield return drop;
            yield return Look(HowlingLedge.NinthAt, baseFov * .8f, .7f);
            yield return talk.Say("...Wait. One, two, three... MY SHARD! I dropped a shard!");
            yield return talk.Say("Bah! Keep it! You're STILL not getting in here!");
            yield return talk.Close();
        }
        yield return Look(HowlingLedge.NinthAt, baseFov, .4f);
        caption.Show("G.'S DOORSTEP", "He froze his door shut... but he dropped a shard on the way in!", 5f);
        walker.enabled = true;
        Busy = false;
        scene = null;
    }

    private AudioClip doorClip;

    // ---------- sounds ----------

    private void AnimateMusic()
    {
        if (music == null) return;
        mix = Mathf.MoveTowards(mix, mixTo, Time.unscaledDeltaTime / (mixTo > 0 ? .8f : 1.6f));
        if (mix > 0 && !music.isPlaying && music.clip != null) { music.time = 0; music.Play(); }
        else if (mix <= 0 && music.isPlaying) music.Stop();
        music.volume = mix * .5f * WorkshopTitleMenu.MusicVolume * (Time.timeScale == 0 ? .3f : 1f);
    }

    private void Play(string name, float volume, float pitch = 1f, Vector3? at = null)
    {
        if (!clips.TryGetValue(name, out var clip)) clips[name] = clip = Resources.Load<AudioClip>(name);
        Play(clip, volume, pitch, at);
    }

    private void Play(AudioClip clip, float volume, float pitch = 1f, Vector3? at = null)
    {
        if (clip == null || volume * WorkshopTitleMenu.SfxVolume < .005f) return;
        var go = new GameObject("Slope sound");
        go.transform.SetParent(transform, false);
        var s = go.AddComponent<AudioSource>();
        if (at.HasValue)
        {
            go.transform.position = at.Value;
            s.spatialBlend = 1;
            s.minDistance = 5;
            s.maxDistance = 48;
            s.rolloffMode = AudioRolloffMode.Linear;
        }
        s.pitch = pitch;
        s.PlayOneShot(clip, volume * WorkshopTitleMenu.SfxVolume);
        Destroy(go, clip.length / Mathf.Max(.1f, pitch) + .2f);
    }
}
