using System.Collections;
using UnityEngine;

// Below the Icicle Cave lies G.'s Muddle Maze. The elves' signs at its junctions all point exactly the
// wrong way (he turned them around), so going against the arrow is the way out. Each sign is also
// enchanted (HexSigns): walk up to one that's still glowing green and you're confused for a few seconds.
// A sign only does that once, until you fall down one of the holes and start the maze over, which
// re-arms every sign. Geometry is the "Maze | ..." part of ArtSource/IcicleCave.blend.
internal sealed class MuddleMazeStage : MonoBehaviour
{
    public static bool Busy { get; private set; }

    private const float FloorY = -5f;
    private static readonly Vector3 MazeStart = new(-206.6f, FloorY, -6f);
    private static readonly Vector3 ExitSave = new(-234.6f, FloorY, -15f);
    private const float Yaw = -90f;
    private const float EnteredX = -205.8f;
    private const float SolvedX = -232.6f;
    private const float MazeFromX = -205.2f, MazeToX = -238f;
    private const float FallY = FloorY - .6f;
    private static readonly Color HoleTint = new(.03f, .05f, .04f, 1f);
    private static readonly Color CrystalLight = new(.5f, .78f, 1f);

    private WorkshopWalker walker;
    private Font font;
    private ScreenWipe wipe;
    private AudioSource voice;
    private AudioClip fall;
    private HexSigns signs;

    public static MuddleMazeStage Begin(WorkshopWalker walker, Camera eyes, Font font)
    {
        var root = GameObject.Find("Icicle Cave");
        if (root == null) return null;
        var stage = new GameObject("Muddle Maze Logic").AddComponent<MuddleMazeStage>();
        stage.walker = walker;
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
        fall = Resources.Load<AudioClip>("Cave/Fall");
        signs = new HexSigns(transform, walker, font, Resources.Load<Material>("Materials/PowderPuff"));

        Transform note = null;
        foreach (Transform child in root)
        {
            string n = child.name;
            if (!n.StartsWith("Maze |")) continue;
            if (n == "Maze | Walls" || n == "Maze | Floor" || n == "Maze | Ceiling")
                child.gameObject.AddComponent<MeshCollider>();
            else if (n.StartsWith("Maze | Sign")) signs.Add(child);
            else if (n.StartsWith("Maze | Glow crystals")) AddCrystalLight(child);
            else if (n == "Maze | Grinch note") note = child;
            if (child.TryGetComponent<Renderer>(out var r)) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        if (note != null) AddNoteText(note);
        wipe = ScreenWipe.Create(transform, font);
        Restore();
    }

    private void AddCrystalLight(Transform crystals)
    {
        var b = crystals.GetComponent<Renderer>().bounds;
        var light = new GameObject(crystals.name + " light").AddComponent<Light>();
        light.transform.SetParent(transform, false);
        light.transform.position = b.center + Vector3.up * .2f;
        light.type = LightType.Point;
        light.color = CrystalLight;
        light.range = 7f;
        light.intensity = 2.2f;
        light.shadows = LightShadows.None;
    }

    // G.'s note at the bottom of the descent.
    private void AddNoteText(Transform paper)
    {
        var rect = GrinchHandwriting.NoteCanvas(paper, new Vector3(-203.6f, -3.84f, -4.25f), new Vector3(.849f, 0, -.529f).normalized, .95f, .72f);
        var hand = GrinchHandwriting.Font(font);
        var rng = new System.Random(1226);
        GrinchHandwriting.Line(rect, hand, "Welcome to my Muddle Maze!", 34, 52, 0, rng);
        GrinchHandwriting.Line(rect, hand, "Those soppy elves put up signs to", 106, 42, -8, rng);
        GrinchHandwriting.Line(rect, hand, "show the way out... so I turned", 162, 42, 6, rng);
        GrinchHandwriting.Line(rect, hand, "every last one of them AROUND!", 218, 42, -4, rng);
        GrinchHandwriting.Line(rect, hand, "And get too close to one and you", 274, 42, 4, rng);
        GrinchHandwriting.Line(rect, hand, "won't know your up from your down.", 330, 42, -6, rng);
        GrinchHandwriting.Line(rect, hand, "Try not to get too confused! Heh!", 396, 46, 6, rng);
        GrinchHandwriting.Line(rect, hand, "(Mind the holes.)   - G.", 466, 50, 60, rng);
    }

    // ---------- falling ----------

    private IEnumerator SendBack()
    {
        Busy = true;
        walker.enabled = false;
        walker.SpeedMultiplier = 1;
        signs.ClearConfusion();
        Vector3 p = walker.transform.position;
        var facing = walker.transform.rotation;
        float pitch = walker.Pitch;
        if (fall != null) voice.PlayOneShot(fall, .9f * WorkshopTitleMenu.SfxVolume);
        float v = 3f;
        for (float t = 0; t < .3f; t += Time.deltaTime)
        {
            v += 17f * Time.deltaTime;
            p.y -= v * Time.deltaTime;
            pitch = Mathf.Lerp(pitch, -40f, Time.deltaTime * 5f);
            walker.Place(p, facing, pitch);
            yield return null;
        }
        float startY = p.y, startPitch = walker.Pitch;
        yield return wipe.Run("WHOOPS! Down a hole.", "Back to the start of the Muddle Maze", HoleTint,
            t => walker.Place(new Vector3(p.x, startY - 6f * t * t, p.z), facing, Mathf.Lerp(startPitch, -55f, t)),
            () =>
            {
                signs.ArmAll(); // every sign is enchanted again
                walker.Place(new Vector3(MazeStart.x, FloorY + .05f, MazeStart.z), Quaternion.Euler(0, Yaw, 0), 2f);
            },
            coverTime: .26f, hold: .3f, revealTime: .22f);
        walker.enabled = true;
        Busy = false;
    }

    // ---------- state ----------

    public void Restore()
    {
        StopAllCoroutines();
        Busy = false;
        signs.ClearConfusion();
        signs.ArmAll();
    }

    private void Update()
    {
        if (walker == null) return;
        if (Time.timeScale == 0) return;
        signs.Tick();
        if (Busy || !walker.enabled) return;
        Vector3 p = walker.transform.position;

        if (GameProgress.Has(Milestone.SecondShard) && p.x < EnteredX)
            GameProgress.Reach(Milestone.MazeEntered, new Vector3(MazeStart.x, FloorY + .05f, MazeStart.z), Yaw);
        if (GameProgress.Has(Milestone.MazeEntered) && p.x < SolvedX)
            GameProgress.Reach(Milestone.MazeSolved, new Vector3(ExitSave.x, FloorY + .05f, ExitSave.z), Yaw);

        if (p.x > MazeFromX || p.x < MazeToX || p.y > 0) return; // (Smog Hollow passes by up above)
        if (p.y < FallY)
        {
            StartCoroutine(SendBack());
            return;
        }
        signs.Check(p);
    }

    private void OnDestroy()
    {
        Busy = false;
        if (walker != null) { walker.Confused = false; walker.Roll = 0; }
    }
}
