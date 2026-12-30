using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Twinkle Glade: the clearing on Shatterwater's north shore. G. has strung lights on four Christmas trees and
// left a note: step onto the ring in the snow and the trees blink in an order; then go and touch the trees in that
// same order. Each time you get it right the pattern grows by one light (it starts at three); six in a row and the
// stars on top of the trees blaze up and the gate in the fence behind them swings open. One wrong tree and the
// lights fizzle out: back to three, with a brand new pattern.
// Model: Resources/Props/ChristmasTree.fbx, from ArtSource/ChristmasTree.blend. Sounds: Resources/Lights.
internal sealed class TwinkleGlade : MonoBehaviour
{
    public static bool Busy { get; private set; } // the lights blazing up and the gate opening

    // ---------- the lie of the glade (Unity world space; you come ashore heading +z) ----------
    private static readonly Vector2 RingXZ = new(-99.5f, 79.8f);
    private const float TreeZ = 86.7f, TreeGap = 2.9f, TreeScale = .86f; // a row across the glade, facing the ring
    private const float RingRadius = 1.1f;
    private const float TouchReach = 1.4f, Rearm = 1.9f;                // from a trunk, flat
    private const float GateX = -99.5f, GateZ = 89.55f, GateHalf = 1.6f;
    private const float FenceX0 = -110.9f, FenceX1 = -88.1f;
    private const float SideZ = 76.5f;                                  // where the side fences reach the shore
    private static readonly Vector2 NoteXZ = new(-102.4f, 79.4f);
    private const int StartLength = 3, MaxLength = 6;

    // the lights on each tree, and the note each one rings (C, E, G, high C)
    private static readonly Color[] Bulb = { new(1f, .2f, .18f), new(1f, .78f, .15f), new(.25f, .6f, 1f), new(.78f, .35f, 1f) };
    private static readonly float[] Pitch = { 1f, 1.26f, 1.498f, 2f };
    private static readonly string[] TreeName = { "red", "gold", "blue", "violet" };

    // the tiers of the model: their lower rims are where the lights hang (height, radius)
    private static readonly Vector2[] Rims = { new(.5f, 1.32f), new(1.24f, 1.05f), new(1.98f, .78f), new(2.68f, .5f) };
    private static readonly int[] RimBulbs = { 11, 9, 7, 5 };
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    private sealed class Tree
    {
        public Transform t;
        public Vector2 xz;
        public Material bulbs;
        public Light glow;
        public Renderer topper, foliage;
        public Color foliageColor;
        public MaterialPropertyBlock block;
        public float flash;     // 0..1, fading
        public bool armed = true;
    }

    private enum State { Waiting, Showing, Playing, Feedback, Done }

    private WorkshopWalker walker;
    private Font font;
    private readonly Tree[] trees = new Tree[4];
    private readonly List<int> pattern = new();
    private State state;
    private int step;          // how many of the pattern you've touched so far
    private bool fresh = true; // the next showing starts a new game (the lights come on)
    private float steady;      // all the lights full on (after a win)
    private Material ringMat, topperOff, topperOn;
    private Transform ring, gateLeft, gateRight;
    private BoxCollider gateBar;     // the closed gate's invisible part
    private MeshCollider[] grounds;
    private AudioSource voice;
    private AudioClip chime, treeRight, roundRight, wrong, lightsOn, allLit, gateOpen;
    private CanvasGroup caption, status;
    private Text captionTitle, captionDetail, statusText;
    private Coroutine captionRun;
    private bool greeted, holding;

    public static TwinkleGlade Begin(WorkshopWalker walker, Font font)
    {
        var kit = Resources.Load<GameObject>("Props/ChristmasTree");
        if (kit == null) return null;
        var glade = new GameObject("Twinkle Glade Logic").AddComponent<TwinkleGlade>();
        glade.walker = walker;
        glade.font = font;
        glade.Build(kit);
        return glade;
    }

    // ---------- setup ----------

    private void Build(GameObject kit)
    {
        var found = new List<MeshCollider>();
        foreach (var c in FindObjectsByType<MeshCollider>(FindObjectsInactive.Exclude))
            if (c.name == "Surroundings | Snowfield" || c.name.StartsWith("Shatterwater | Basin")) found.Add(c);
        grounds = found.ToArray();

        voice = gameObject.AddComponent<AudioSource>();
        voice.playOnAwake = false;
        voice.spatialBlend = 0;
        chime = Resources.Load<AudioClip>("Lights/Chime");
        treeRight = Resources.Load<AudioClip>("Lights/TreeRight");
        roundRight = Resources.Load<AudioClip>("Lights/RoundRight");
        wrong = Resources.Load<AudioClip>("Lights/Wrong");
        lightsOn = Resources.Load<AudioClip>("Lights/LightsOn");
        allLit = Resources.Load<AudioClip>("Lights/AllLit");
        gateOpen = Resources.Load<AudioClip>("Gate/GateOpen");

        var glow = Resources.Load<Shader>("TitleLampGlow");
        var model = kit.transform.Find("Christmas tree") != null ? kit.transform.Find("Christmas tree").gameObject : kit;
        var bulbMesh = Resources.GetBuiltinResource<Mesh>("New-Sphere.fbx");
        for (int i = 0; i < 4; i++)
        {
            var xz = new Vector2(RingXZ.x + (i - 1.5f) * TreeGap, TreeZ);
            var t = Instantiate(model, transform).transform;
            t.name = "Twinkle Glade | Christmas tree (" + TreeName[i] + ")";
            var toRing = RingXZ - xz;
            t.SetPositionAndRotation(new Vector3(xz.x, Ground(xz.x, xz.y) - .06f, xz.y), Quaternion.LookRotation(new Vector3(-toRing.x, 0, -toRing.y)));
            t.localScale = Vector3.one * TreeScale;
            var col = t.gameObject.AddComponent<CapsuleCollider>();
            col.radius = .95f;
            col.height = 5f;
            col.center = Vector3.up * 2.5f;
            var tree = new Tree { t = t, xz = xz, bulbs = new Material(glow) { name = "Lights " + TreeName[i] } };
            var top = t.Find("Tree | Topper");
            tree.topper = top != null ? top.GetComponent<Renderer>() : null;
            var leaves = t.Find("Tree | Foliage");
            tree.foliage = leaves != null ? leaves.GetComponent<Renderer>() : null;
            if (tree.foliage != null)
            {
                tree.block = new MaterialPropertyBlock();
                tree.foliageColor = tree.foliage.sharedMaterial.HasProperty(BaseColorId) ? tree.foliage.sharedMaterial.GetColor(BaseColorId) : Color.green;
            }
            // the strings of lights round the rim of each tier
            var lights = new GameObject("Lights").transform;
            lights.SetParent(t, false);
            var rng = new System.Random(40 + i);
            for (int r = 0; r < Rims.Length; r++)
                for (int k = 0; k < RimBulbs[r]; k++)
                {
                    float b = (k + (float)rng.NextDouble() * .3f) / RimBulbs[r] * Mathf.PI * 2 + r * .7f;
                    var bulb = new GameObject("Bulb", typeof(MeshFilter), typeof(MeshRenderer)).transform;
                    bulb.SetParent(lights, false);
                    bulb.localPosition = new Vector3(Mathf.Cos(b) * Rims[r].y, Rims[r].x - .02f, Mathf.Sin(b) * Rims[r].y);
                    bulb.localScale = Vector3.one * .15f;
                    bulb.GetComponent<MeshFilter>().sharedMesh = bulbMesh;
                    var br = bulb.GetComponent<MeshRenderer>();
                    br.sharedMaterial = tree.bulbs;
                    br.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            tree.glow = new GameObject("Tree light").AddComponent<Light>();
            tree.glow.transform.SetParent(t, false);
            tree.glow.transform.localPosition = Vector3.up * 1.8f;
            tree.glow.type = LightType.Point;
            tree.glow.color = Bulb[i];
            tree.glow.range = 7f;
            tree.glow.intensity = 0;
            tree.glow.shadows = LightShadows.None;
            trees[i] = tree;
        }
        if (trees[0].topper != null)
        {
            topperOff = trees[0].topper.sharedMaterial;
            topperOn = new Material(glow) { name = "Topper lit" };
            topperOn.SetColor("_Glow", new Color(1f, .86f, .35f));
        }

        BuildRing(glow);
        BuildFence();
        BuildNote();
        BuildOverlay();
        Restore();
    }

    private float Ground(float x, float z)
    {
        var ray = new Ray(new Vector3(x, 60f, z), Vector3.down);
        float y = float.MinValue;
        foreach (var c in grounds)
            if (c != null && c.Raycast(ray, out var hit, 120f)) y = Mathf.Max(y, hit.point.y);
        return y == float.MinValue ? 1.8f : y;
    }

    private Material Toon(string name, Color c)
    {
        var m = new Material(SnowBanks.Snow()) { name = name };
        m.SetColor("_BaseColor", c);
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", Texture2D.whiteTexture);
        return m;
    }

    // A glowing ring trodden into the snow: stand on it to see the pattern.
    private void BuildRing(Shader glow)
    {
        const int Steps = 40;
        var v = new List<Vector3>();
        var tri = new List<int>();
        for (int i = 0; i < Steps; i++)
        {
            float a = i / (float)Steps * Mathf.PI * 2;
            var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            v.Add(d * (RingRadius - .14f));
            v.Add(d * RingRadius);
        }
        for (int i = 0; i < Steps; i++)
        {
            int a = i * 2, b = (i + 1) % Steps * 2;
            tri.Add(a); tri.Add(a + 1); tri.Add(b);
            tri.Add(b); tri.Add(a + 1); tri.Add(b + 1);
        }
        var mesh = new Mesh { name = "Glade ring" };
        mesh.SetVertices(v);
        mesh.SetTriangles(tri, 0);
        mesh.RecalculateNormals();
        if (mesh.normals[0].y < 0)
        {
            for (int i = 0; i < tri.Count; i += 3) (tri[i + 1], tri[i + 2]) = (tri[i + 2], tri[i + 1]);
            mesh.SetTriangles(tri, 0);
            mesh.RecalculateNormals();
        }
        var go = new GameObject("Twinkle Glade | Ring", typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(transform, false);
        ring = go.transform;
        // the snow isn't flat here: lay it a little above the highest point under it
        float y = float.MinValue;
        for (int i = 0; i < 8; i++)
        {
            float a = i / 8f * Mathf.PI * 2;
            y = Mathf.Max(y, Ground(RingXZ.x + Mathf.Cos(a) * RingRadius, RingXZ.y + Mathf.Sin(a) * RingRadius));
        }
        ring.position = new Vector3(RingXZ.x, Mathf.Max(y, Ground(RingXZ.x, RingXZ.y)) + .03f, RingXZ.y);
        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        ringMat = new Material(glow) { name = "Glade ring" };
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = ringMat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    private Transform Box(Transform parent, string name, Vector3 at, Vector3 size, Material m, float yaw = 0)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(at, Quaternion.Euler(0, yaw, 0));
        go.transform.localScale = size;
        go.GetComponent<Renderer>().sharedMaterial = m;
        return go.transform;
    }

    // A rough wooden fence across the back of the glade (just inside the invisible one), with G.'s gate in it.
    private void BuildFence()
    {
        var wood = Toon("Glade fence wood", new Color(.47f, .3f, .17f));
        var dark = Toon("Glade gate wood", new Color(.36f, .22f, .12f));
        var fence = new GameObject("Twinkle Glade | Fence").transform;
        fence.SetParent(transform, false);
        void Run(Vector2 from, Vector2 to)
        {
            int posts = Mathf.Max(1, Mathf.RoundToInt((to - from).magnitude / 2.4f));
            Vector3 At(int i) { var q = Vector2.Lerp(from, to, i / (float)posts); return new Vector3(q.x, Ground(q.x, q.y), q.y); }
            for (int i = 0; i <= posts; i++)
                Box(fence, "Post", At(i) + Vector3.up * .6f, new Vector3(.18f, 1.4f, .18f), wood, (i * 37) % 9 - 4);
            for (int i = 0; i < posts; i++)
            {
                Vector3 a = At(i), b = At(i + 1);
                foreach (float h in new[] { .45f, .95f })
                {
                    var rail = Box(fence, "Rail", (a + b) / 2 + Vector3.up * h, new Vector3(.07f, .1f, (b - a).magnitude + .1f), wood);
                    rail.rotation = Quaternion.LookRotation(b - a);
                }
            }
        }
        // across the back, either side of the gate, and down both sides of the glade to the water
        Run(new Vector2(FenceX0, GateZ), new Vector2(GateX - GateHalf - .15f, GateZ));
        Run(new Vector2(GateX + GateHalf + .15f, GateZ), new Vector2(FenceX1, GateZ));
        Run(new Vector2(FenceX0, SideZ), new Vector2(FenceX0, GateZ));
        Run(new Vector2(FenceX1, SideZ), new Vector2(FenceX1, GateZ));
        // where the side fences meet the water, a fence on out into it, so there's no slipping round the end of
        // either one along the narrow strip of shore beside the lake
        void Block(Vector2 from, Vector2 to)
        {
            var box = new GameObject("Glade shore fence").AddComponent<BoxCollider>();
            box.transform.SetParent(fence, false);
            var mid = (from + to) / 2;
            box.transform.SetPositionAndRotation(new Vector3(mid.x, Ground(mid.x, mid.y) + 4f, mid.y), Quaternion.LookRotation(new Vector3(to.x - from.x, 0, to.y - from.y)));
            box.size = new Vector3(.4f, 16f, (to - from).magnitude + .4f);
        }
        Block(new Vector2(FenceX0 - .6f, SideZ), new Vector2(FenceX0 + 4f, SideZ));
        Block(new Vector2(FenceX1 + .6f, SideZ), new Vector2(FenceX1 - 4f, SideZ));
        // and the invisible fences round the glade stand just inside the wooden ones, so there's no walking into
        // the rails; the gate's part of it goes when the gate opens (into Hollyberry Mill)
        const float In = .35f;
        float gw = GateX - GateHalf - .05f, ge = GateX + GateHalf + .05f;
        Block(new Vector2(FenceX0 + In, SideZ - .4f), new Vector2(FenceX0 + In, GateZ - In));
        Block(new Vector2(FenceX1 - In, SideZ - .4f), new Vector2(FenceX1 - In, GateZ - In));
        Block(new Vector2(FenceX0 + In, GateZ - In), new Vector2(gw, GateZ - In));
        Block(new Vector2(ge, GateZ - In), new Vector2(FenceX1 - In, GateZ - In));
        var bar = new GameObject("Glade gate (closed)").AddComponent<BoxCollider>();
        bar.transform.SetParent(fence, false);
        bar.transform.position = new Vector3(GateX, Ground(GateX, GateZ) + 4f, GateZ - In);
        bar.size = new Vector3(ge - gw + .4f, 16f, .4f);
        gateBar = bar;
        // the gate: two posts and two doors, each hung from its post
        float g = Ground(GateX, GateZ);
        Box(fence, "Gate post", new Vector3(GateX - GateHalf - .12f, g + .85f, GateZ), new Vector3(.26f, 1.9f, .26f), dark);
        Box(fence, "Gate post", new Vector3(GateX + GateHalf + .12f, g + .85f, GateZ), new Vector3(.26f, 1.9f, .26f), dark);
        Transform Door(float hingeX, float dir)
        {
            var hinge = new GameObject("Gate door").transform;
            hinge.SetParent(fence, false);
            hinge.position = new Vector3(hingeX, g, GateZ);
            for (int p = 0; p < 4; p++)
            {
                float x = dir * (.2f + p * .4f);
                var plank = Box(hinge, "Plank", Vector3.zero, new Vector3(.32f, 1.35f - (p == 3 ? .12f : 0), .07f), wood);
                plank.localPosition = new Vector3(x, .8f, 0);
            }
            foreach (float h in new[] { .45f, 1.2f })
            {
                var bar = Box(hinge, "Brace", Vector3.zero, new Vector3(1.55f, .12f, .06f), dark);
                bar.localPosition = new Vector3(dir * .8f, h, -.07f);
            }
            return hinge;
        }
        gateLeft = Door(GateX - GateHalf, 1);
        gateRight = Door(GateX + GateHalf, -1);
    }

    private void SetGate(float open)
    {
        // they swing out, away from the glade
        gateLeft.localRotation = Quaternion.Euler(0, -100f * open, 0);
        gateRight.localRotation = Quaternion.Euler(0, 100f * open, 0);
        if (gateBar != null) gateBar.enabled = open < 1f;
    }

    // G.'s note on a stake by the ring, facing whoever comes up off the floes.
    private void BuildNote()
    {
        var wood = Toon("Glade stake", new Color(.4f, .25f, .13f));
        var facing = new Vector3(.25f, 0, -1f).normalized; // the way the writing faces
        float g = Ground(NoteXZ.x, NoteXZ.y);
        var stake = new GameObject("Twinkle Glade | G.'s note").transform;
        stake.SetParent(transform, false);
        stake.SetPositionAndRotation(new Vector3(NoteXZ.x, g, NoteXZ.y), Quaternion.LookRotation(-facing));
        var pole = Box(stake, "Stake", Vector3.zero, new Vector3(.09f, 1.7f, .09f), wood);
        pole.localPosition = new Vector3(0, .75f, .03f);
        pole.localRotation = Quaternion.identity;

        const float W = .74f, H = .92f;
        var paper = new GameObject("Paper", typeof(MeshFilter), typeof(MeshRenderer));
        paper.transform.SetParent(stake, false);
        paper.transform.localPosition = new Vector3(0, 1.12f, -.02f);
        paper.transform.localRotation = Quaternion.Euler(0, 0, 1.5f);
        var mesh = new Mesh { name = "Glade note" };
        mesh.SetVertices(new[] { new Vector3(-W / 2, -H / 2, 0), new Vector3(-W / 2, H / 2, 0), new Vector3(W / 2, H / 2, 0), new Vector3(W / 2, -H / 2, 0) });
        mesh.SetNormals(new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back });
        mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
        mesh.RecalculateBounds();
        paper.GetComponent<MeshFilter>().sharedMesh = mesh;
        paper.GetComponent<MeshRenderer>().sharedMaterial = Toon("Glade note paper", new Color(.95f, .92f, .82f));

        var rect = GrinchHandwriting.NoteCanvas(paper.transform, paper.transform.position, -facing, W, H);
        var hand = GrinchHandwriting.Font(font);
        var rng = new System.Random(1224);
        GrinchHandwriting.Line(rect, hand, "Like my lights? Course you do.", 0, 38, 0, rng);
        GrinchHandwriting.Line(rect, hand, "Stand on the ring and WATCH:", 72, 36, -6, rng);
        GrinchHandwriting.Line(rect, hand, "the trees blink in an order.", 130, 36, 6, rng);
        GrinchHandwriting.Line(rect, hand, "Then touch them in that", 196, 34, -4, rng);
        GrinchHandwriting.Line(rect, hand, "SAME order. Get it right and", 250, 34, 4, rng);
        GrinchHandwriting.Line(rect, hand, "I add one more light. Six in", 304, 34, -6, rng);
        GrinchHandwriting.Line(rect, hand, "a row opens my gate. ONE wrong", 358, 34, 6, rng);
        GrinchHandwriting.Line(rect, hand, "tree and it ALL starts over. HA!", 412, 34, -4, rng);
        GrinchHandwriting.Line(rect, hand, "I never forget. Some people", 486, 32, 4, rng);
        GrinchHandwriting.Line(rect, hand, "forget their friends, 50 years back.", 538, 30, -6, rng);
        GrinchHandwriting.Line(rect, hand, "- G.", 612, 44, 200, rng);
    }

    // ---------- captions ----------

    private void BuildOverlay()
    {
        var go = new GameObject("Twinkle Glade overlay", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        go.transform.SetParent(transform, false);
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 30;
        var scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = .5f;

        var cap = new GameObject("Caption", typeof(RectTransform), typeof(CanvasGroup));
        var rt = (RectTransform)cap.transform;
        rt.SetParent(go.transform, false);
        rt.anchorMin = rt.anchorMax = new Vector2(.5f, .5f);
        rt.anchoredPosition = new Vector2(0, 170);
        rt.sizeDelta = new Vector2(1500, 160);
        caption = cap.GetComponent<CanvasGroup>();
        caption.alpha = 0;
        Band(rt, new Vector2(1480, 170));
        captionTitle = Label(rt, "Title", 64, new Vector2(0, 30), new Color(1f, .96f, .86f));
        captionDetail = Label(rt, "Detail", 28, new Vector2(0, -36), new Color(.95f, .9f, .8f));

        // the pattern, and how far along it you are, at the top of the screen
        var st = new GameObject("Status", typeof(RectTransform), typeof(CanvasGroup));
        var sr = (RectTransform)st.transform;
        sr.SetParent(go.transform, false);
        sr.anchorMin = sr.anchorMax = new Vector2(.5f, 1f);
        sr.anchoredPosition = new Vector2(0, -215);
        sr.sizeDelta = new Vector2(760, 70);
        status = st.GetComponent<CanvasGroup>();
        status.alpha = 0;
        Band(sr, new Vector2(760, 70));
        statusText = Label(sr, "Text", 32, Vector2.zero, new Color(1f, .96f, .86f));
        statusText.supportRichText = true;
        statusText.rectTransform.sizeDelta = new Vector2(730, statusText.rectTransform.sizeDelta.y);
    }

    private void Band(RectTransform parent, Vector2 size)
    {
        var band = new GameObject("Band", typeof(RectTransform)).AddComponent<Image>();
        band.rectTransform.SetParent(parent, false);
        band.rectTransform.sizeDelta = size;
        band.sprite = HudSprites.Rounded();
        band.type = Image.Type.Sliced;
        band.color = new Color(.1f, .05f, .04f, .74f);
        band.raycastTarget = false;
    }

    private Text Label(RectTransform parent, string name, int size, Vector2 pos, Color color)
    {
        var t = new GameObject(name, typeof(RectTransform)).AddComponent<Text>();
        t.rectTransform.SetParent(parent, false);
        t.rectTransform.sizeDelta = new Vector2(1440, size * 1.6f);
        t.rectTransform.anchoredPosition = pos;
        t.font = font;
        t.fontSize = size;
        t.color = color;
        t.alignment = TextAnchor.MiddleCenter;
        t.raycastTarget = false;
        var o = t.gameObject.AddComponent<Outline>();
        o.effectColor = new Color(.1f, .04f, .02f, .85f);
        o.effectDistance = new Vector2(2, -2);
        return TextFit.Shrink(t);
    }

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

    private void Status()
    {
        if (state == State.Done) { statusText.text = ""; return; }
        var dots = new System.Text.StringBuilder();
        for (int i = 0; i < pattern.Count; i++)
        {
            if (i > 0) dots.Append(' ');
            dots.Append(state == State.Playing && i < step ? "<color=#ffd66b>●</color>" : "○");
        }
        string what = state switch
        {
            State.Showing => "WATCH",
            State.Playing => "YOUR TURN",
            _ => "STAND ON THE RING",
        };
        statusText.text = $"{Loc.T(what)}   {dots}   ({Loc.F("{0} of {1}", pattern.Count, MaxLength)})";
    }

    private void Play(AudioClip clip, float volume, float pitch = 1f)
    {
        if (clip == null || volume < .01f) return;
        voice.pitch = pitch;
        voice.PlayOneShot(clip, volume * WorkshopTitleMenu.SfxVolume);
    }

    // A one-off sound at its own pitch (PlayOneShot shares the source's pitch, and chimes overlap).
    private void Ring(int tree, float volume)
    {
        if (chime == null) return;
        var s = gameObject.AddComponent<AudioSource>();
        s.playOnAwake = false;
        s.spatialBlend = 0;
        s.pitch = Pitch[tree];
        s.PlayOneShot(chime, volume * WorkshopTitleMenu.SfxVolume);
        Destroy(s, chime.length / Pitch[tree] + .2f);
    }

    // ---------- the game ----------

    private int Next(int after)
    {
        int n;
        do n = Random.Range(0, 4); while (n == after);
        return n;
    }

    private void NewPattern()
    {
        pattern.Clear();
        for (int i = 0; i < StartLength; i++) pattern.Add(Next(i > 0 ? pattern[i - 1] : -1));
        fresh = true;
    }

    private void Blink(int tree, float volume = .9f)
    {
        trees[tree].flash = 1;
        Ring(tree, volume);
    }

    private IEnumerator Show()
    {
        state = State.Showing;
        step = 0;
        Status();
        // stand still and look at the trees for the show
        holding = true;
        Busy = true;
        walker.enabled = false;
        walker.SpeedMultiplier = 1;
        Vector3 at = walker.transform.position;
        var from = walker.transform.rotation;
        float pitch0 = walker.Pitch;
        var face = Quaternion.LookRotation(new Vector3(RingXZ.x, 0, TreeZ) - new Vector3(at.x, 0, at.z));
        for (float k = 0; k < 1; k += Time.deltaTime / .45f)
        {
            float e = Mathf.SmoothStep(0, 1, k);
            walker.Place(at, Quaternion.Slerp(from, face, e), Mathf.Lerp(pitch0, 4f, e));
            yield return null;
        }
        walker.Place(at, face, 4f);
        if (fresh)
        {
            fresh = false;
            Play(lightsOn, .8f);
            yield return new WaitForSeconds(1.3f);
        }
        else yield return new WaitForSeconds(.6f);
        // a little quicker as the pattern grows
        float on = Mathf.Lerp(.62f, .45f, (pattern.Count - StartLength) / (float)(MaxLength - StartLength));
        foreach (int tree in pattern)
        {
            Blink(tree);
            yield return new WaitForSeconds(on);
            yield return new WaitForSeconds(.28f);
        }
        foreach (var t in trees) t.armed = true;
        state = State.Playing;
        Status();
        Release();
    }

    private void Release()
    {
        if (!holding) return;
        holding = false;
        Busy = false;
        if (walker != null) walker.enabled = true;
    }

    private void Touch(int tree)
    {
        Blink(tree, .75f);
        if (tree != pattern[step])
        {
            StartCoroutine(Wrong(tree));
            return;
        }
        step++;
        if (step < pattern.Count)
        {
            Play(treeRight, .55f);
            Status();
            return;
        }
        StartCoroutine(pattern.Count >= MaxLength ? Win() : RoundDone());
    }

    private IEnumerator RoundDone()
    {
        state = State.Feedback;
        Status();
        Play(roundRight, .85f);
        yield return new WaitForSeconds(.35f);
        foreach (var t in trees) t.flash = 1;
        pattern.Add(Next(pattern[^1]));
        Caption("RIGHT!", $"Now {pattern.Count} lights. Back onto the ring to see the new pattern.", 2.4f);
        yield return new WaitForSeconds(.9f);
        state = State.Waiting;
        Status();
    }

    private IEnumerator Wrong(int tree)
    {
        state = State.Feedback;
        Status();
        yield return new WaitForSeconds(.25f);
        Play(wrong, .9f);
        // the lights fizzle and stutter out
        for (int k = 0; k < 6; k++)
        {
            foreach (var t in trees) t.flash = k % 2 == 0 ? .7f : 0;
            yield return new WaitForSeconds(.11f);
        }
        foreach (var t in trees) t.flash = 0;
        NewPattern();
        Caption("WRONG TREE!", $"That was the {TreeName[tree]} one. G.'s lights fizzle out... back to {StartLength}, with a brand new pattern.", 3f);
        yield return new WaitForSeconds(1f);
        state = State.Waiting;
        Status();
    }

    private IEnumerator Win()
    {
        state = State.Feedback;
        Busy = true;
        Play(allLit, 1f);
        GameProgress.Reach(Milestone.TreesLit, walker.transform.position, walker.transform.eulerAngles.y);
        // a ripple round the trees, then everything blazes
        for (int k = 0; k < 8; k++)
        {
            Blink(k % 4, .5f);
            yield return new WaitForSeconds(.12f);
        }
        state = State.Done;
        Status();
        for (float t = 0; t < 1; t += Time.deltaTime / .6f) { steady = t; yield return null; }
        steady = 1;
        SetToppers(true);
        Caption("ALL LIT!", "Six in a row! The stars on the trees blaze up... and G.'s gate creaks open.", 4f);
        yield return new WaitForSeconds(1.2f);
        Play(gateOpen, .9f);
        for (float t = 0; t < 1; t += Time.deltaTime / 1.8f) { SetGate(Mathf.SmoothStep(0, 1, t)); yield return null; }
        SetGate(1);
        Busy = false;
    }

    private void SetToppers(bool lit)
    {
        foreach (var t in trees)
            if (t.topper != null && topperOn != null) t.topper.sharedMaterial = lit ? topperOn : topperOff;
    }

    // ---------- state ----------

    public void Restore()
    {
        StopAllCoroutines();
        captionRun = null;
        Release();
        Busy = false;
        caption.alpha = 0;
        bool done = GameProgress.Has(Milestone.TreesLit);
        state = done ? State.Done : State.Waiting;
        steady = done ? 1 : 0;
        SetToppers(done);
        SetGate(done ? 1 : 0);
        foreach (var t in trees) { t.flash = 0; t.armed = true; }
        NewPattern();
        greeted = done;
        Status();
    }

    private bool InGlade(Vector3 p) => p.x > FenceX0 - 1f && p.x < FenceX1 + 1f && p.z > 77f && p.z < GateZ + 1f && p.y > -1f && p.y < 12f;

    private void Update()
    {
        if (walker == null || Time.timeScale == 0) return;
        Vector3 p = walker.transform.position;
        bool here = GameProgress.Has(Milestone.FloesCrossed) && InGlade(p);

        // the lights: a soft glow of each tree's colour, full on while blinking (or after the win)
        float pulse = .5f + .5f * Mathf.Sin(Time.time * 2.2f);
        for (int i = 0; i < 4; i++)
        {
            var t = trees[i];
            t.flash = Mathf.MoveTowards(t.flash, 0, Time.deltaTime / .55f);
            float lit = Mathf.Max(t.flash > 0 ? Mathf.Lerp(.25f, 1f, Mathf.Clamp01(t.flash * 2.2f)) : 0, steady * (.85f + .15f * Mathf.Sin(Time.time * 3f + i)));
            float level = Mathf.Max(.15f, lit);
            t.bulbs.SetColor("_Glow", Color.Lerp(Bulb[i] * .3f, Color.Lerp(Bulb[i], Color.white, .35f) * 1.3f, level));
            t.glow.intensity = lit * 5f;
            if (t.foliage != null)
            {
                float flush = Mathf.Max(t.flash > 0 ? Mathf.Clamp01(t.flash * 2.2f) : 0, steady * .25f);
                t.block.SetColor(BaseColorId, Color.Lerp(t.foliageColor, Color.Lerp(t.foliageColor, Bulb[i], .55f) * 1.35f, flush));
                t.foliage.SetPropertyBlock(t.block);
            }
        }
        bool waiting = state == State.Waiting && here;
        ringMat.SetColor("_Glow", Color.Lerp(new Color(.55f, .62f, .7f), new Color(1f, .86f, .45f), waiting ? pulse : state == State.Done ? 1 : .15f));
        status.alpha = Mathf.MoveTowards(status.alpha, here && state != State.Done ? 1 : 0, Time.deltaTime * 3f);

        if (!here || !walker.enabled || Busy) return;
        if (!greeted)
        {
            greeted = true;
            Status();
        }
        var flat = new Vector2(p.x, p.z);
        if (state == State.Waiting && (flat - RingXZ).magnitude < RingRadius - .1f)
        {
            StartCoroutine(Show());
            return;
        }
        for (int i = 0; i < 4; i++)
        {
            float d = (flat - trees[i].xz).magnitude;
            if (d > Rearm) trees[i].armed = true;
            else if (d < TouchReach && trees[i].armed)
            {
                trees[i].armed = false;
                if (state == State.Playing) Touch(i);
            }
        }
    }

    private void OnDestroy() => Busy = false;
}
