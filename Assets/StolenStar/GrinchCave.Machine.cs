using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// G.'s Unwrapping Machine: conveyor belts over a furnace, and presses that turn presents into coal (and elves into
// pancakes). First a belt running against you, then four running sideways, then three running on into the presses.
// The eleventh shard sits in the machine's heart and drives it all: take it, and everything stops.
internal sealed partial class GrinchCave
{
    private sealed class Belt
    {
        public float s0, s1, half, speed; // along s, or across (half = half its width, or half its length)
        public bool across;
        public Transform slats;
        public float run;
        public readonly List<Parcel> parcels = new();
    }

    private sealed class Parcel
    {
        public Transform t;
        public GameObject present, coal;
        public BoxCollider solid;
        public float at, side, drop, fall, age;
    }

    private sealed class Press
    {
        public float s, clock, height;
        public Transform head;
        public Renderer lamp;
        public bool down;
    }

    private const float PressUp = 3.1f, PressPeriod = 3.5f, PressWarn = .65f, PressHold = .5f;
    private const float Pitch = 1f; // a belt's pattern repeats every metre

    private readonly List<Belt> belts = new();
    private readonly List<Press> presses = new();
    private bool machineOn;
    private float machineSpeed, safe = 2.2f;
    private bool hallSeen;
    private AudioSource rumble;
    private ParticleSystem soot;
    private Transform heart;
    private Light heartLight;
    private Material lampRed, lampDull;

    private void BuildMachine()
    {
        soot = Burst("Soot", .5f, .15f, .6f);
        lampRed = StageKit.Glow("Press lamp on", new Color(1.8f, .15f, .08f));
        lampDull = Paint("Press lamp off", new Color(.35f, .08f, .07f), .3f);
        AddBelt(18.3f, 36f, 1.9f, -1.7f, false, 4);
        for (int i = 0; i < 4; i++) AddBelt(40.25f + i * 3.75f, 43.65f + i * 3.75f, 5.3f, i % 2 == 0 ? 2.5f : -2.5f, true, 3);
        AddBelt(59f, 63f, 1.9f, 1.6f, false, 0);
        AddBelt(64.6f, 69.6f, 1.9f, 1.6f, false, 0);
        AddBelt(71.2f, 76.2f, 1.9f, 1.6f, false, 0);
        float[] at = { 22.5f, 27f, 31.5f, 61.2f, 67.3f, 73.9f };
        for (int i = 0; i < at.Length; i++) AddPress(at[i], i * 1.25f);

        heart = Put("Machine heart", HeartS, 0, 0, 0);
        var c = heart.gameObject.AddComponent<CapsuleCollider>();
        c.center = Vector3.up * 1.2f;
        c.radius = .95f;
        c.height = 4f;
        heartLight = Lamp(At(HeartS - 1.6f, 0, 2.4f), new Color(1f, .8f, .45f), 9f, 5f);
        shard = StarShard.Create(transform, "Star shard 11", At(HeartS, 0, 1.5f), puff);

        rumble = gameObject.AddComponent<AudioSource>();
        rumble.clip = Undertunnels.Seamless("Undertunnels/CartRumble");
        rumble.loop = true;
        rumble.playOnAwake = false;
        rumble.pitch = .7f;
    }

    private void AddBelt(float s0, float s1, float half, float speed, bool across, int parcels)
    {
        var belt = new Belt { s0 = s0, s1 = s1, half = half, speed = speed, across = across };
        float mid = (s0 + s1) / 2, lengthS = s1 - s0;
        var frame = Paint("Belt frame", new Color(.3f, .33f, .4f));
        var dark = Paint("Belt dark", new Color(.13f, .13f, .15f));
        Slab("Belt bed", mid, 0, -.25f, new Vector3(half * 2 - .1f, .34f, lengthS - .1f), dark);
        SolidBox("Belt (solid)", At(mid, 0, -.3f), new Vector3(half * 2, .6f, lengthS));
        // its rails, rollers and legs
        float along = across ? half * 2 : lengthS, wide = across ? lengthS : half * 2;
        Transform Bar(float a, float w, float v, Vector3 size) // (a: along the belt, w: across it)
        {
            var t = across ? Slab("Belt frame", mid + w, a, v, new Vector3(size.z, size.y, size.x), frame) : Slab("Belt frame", mid + a, w, v, size, frame);
            return t;
        }
        foreach (int k in new[] { -1, 1 })
        {
            Bar(0, k * (wide / 2 - .03f), -.2f, new Vector3(.1f, .32f, along));
            var roller = StageKit.Prim(PrimitiveType.Cylinder, transform, "Belt roller", across ? At(mid, k * half, -.2f) : At(mid + k * lengthS / 2, 0, -.2f),
                new Vector3(.36f, wide / 2 - .06f, .36f), dark, across ? Quaternion.Euler(90, 0, 0) : Quaternion.Euler(0, 0, 90));
            roller.name = "Belt roller";
            foreach (float a in new[] { -.36f, .36f }) Bar(a * along, k * (wide / 2 - .2f), -3.9f, new Vector3(.2f, 7.2f, .2f));
        }
        // the slats: two shades, turn about, and it only ever has to slide one metre along before it looks the same
        belt.slats = new GameObject("Belt slats").transform;
        belt.slats.SetParent(transform, false);
        belt.slats.position = At(mid, 0);
        MeshMaker light = new(), deep = new();
        for (float a = -along / 2 + .25f; a < along / 2 - Pitch + .01f; a += .5f)
        {
            var m = Mathf.RoundToInt((a + along / 2 - .25f) / .5f) % 2 == 0 ? light : deep;
            m.Box(across ? new Vector3(-a, -.03f, 0) : new Vector3(0, -.03f, -a), across ? new Vector3(.45f, .06f, wide - .16f) : new Vector3(wide - .16f, .06f, .45f));
        }
        Show("Slats", light.Done("Slats"), Paint("Belt slat", new Color(.5f, .42f, .36f)), false, belt.slats);
        Show("Slats", deep.Done("Slats"), Paint("Belt slat dark", new Color(.33f, .27f, .24f)), false, belt.slats);
        for (int i = 0; i < parcels; i++) belt.parcels.Add(MakeParcel(belt, i, parcels));
        belts.Add(belt);
    }

    private static readonly Color[] Wrap = { new(.78f, .16f, .2f), new(.16f, .42f, .7f), new(.2f, .52f, .28f), new(.72f, .45f, .75f) };
    private int parcelCount;

    private Parcel MakeParcel(Belt belt, int i, int of)
    {
        var p = new Parcel { t = new GameObject("Parcel").transform };
        p.t.SetParent(transform, false);
        int k = parcelCount++;
        p.present = new GameObject("Present");
        p.present.transform.SetParent(p.t, false);
        float size = .78f;
        var paper = Paint("Wrapping " + k % 4, Wrap[k % 4], .18f);
        var ribbon = Paint("Ribbon", new Color(.95f, .8f, .4f), .25f);
        StageKit.Part(PrimitiveType.Cube, p.present.transform, "Box", new Vector3(0, size / 2, 0), new Vector3(size, size, size), paper);
        StageKit.Part(PrimitiveType.Cube, p.present.transform, "Ribbon", new Vector3(0, size / 2, 0), new Vector3(.13f, size + .03f, size + .03f), ribbon);
        StageKit.Part(PrimitiveType.Cube, p.present.transform, "Ribbon", new Vector3(0, size / 2, 0), new Vector3(size + .03f, size + .03f, .13f), ribbon);
        foreach (int b in new[] { -1, 1 }) StageKit.Part(PrimitiveType.Sphere, p.present.transform, "Bow", new Vector3(b * .11f, size + .07f, 0), new Vector3(.22f, .12f, .12f), ribbon, new Vector3(0, 0, b * 25));
        p.coal = new GameObject("Coal");
        p.coal.transform.SetParent(p.t, false);
        for (int c = 0; c < 4; c++) Coal(p.coal.transform, new Vector3(c % 2 * .36f - .18f, .16f + (c == 3 ? .2f : 0), c / 2 * .34f - .17f), .5f, c * 77);
        p.solid = p.t.gameObject.AddComponent<BoxCollider>();
        p.solid.center = new Vector3(0, size / 2, 0);
        p.solid.size = Vector3.one * size;
        float along = belt.across ? belt.half * 2 : belt.s1 - belt.s0;
        p.at = -along / 2 + along * (i + .5f) / of;
        p.side = belt.across ? (i * 7 + k) % 3 * .6f - .6f : (i % 2 == 0 ? 1 : -1) * 1f;
        return p;
    }

    private GameObject needleKit;

    // One of the lumps G. throws in Needlewood.
    private Transform Coal(Transform parent, Vector3 local, float size, float yaw)
    {
        if (needleKit == null) needleKit = Resources.Load<GameObject>("Props/Needlewood");
        var t = Piece(needleKit, "Coal lump", parent);
        t.localPosition = local;
        t.localRotation = Quaternion.Euler(yaw, yaw * 2, 0);
        t.localScale = Vector3.one * size;
        return t;
    }

    private void AddPress(float s, float phase)
    {
        Put("Press frame", s, 0, 0, 0);
        var p = new Press { s = s, clock = phase % PressPeriod, height = PressUp, head = Put("Press head", s, 0, PressUp, 0) };
        var c = p.head.gameObject.AddComponent<BoxCollider>();
        c.center = new Vector3(0, .5f, 0);
        c.size = new Vector3(3.4f, 1f, 2f);
        foreach (int side in new[] { -1, 1 })
        {
            SolidBox("Press post", At(s, side * 2.15f, 2f), new Vector3(.34f, 5f, .5f));
            var lamp = StageKit.Prim(PrimitiveType.Sphere, transform, "Press lamp", At(s - .35f, side * 2.1f, 2.5f), Vector3.one * .3f, lampDull, Quaternion.identity);
            if (side < 0) p.lamp = lamp.GetComponent<Renderer>();
            else twins.Add((p, lamp.GetComponent<Renderer>()));
        }
        presses.Add(p);
    }

    private readonly List<(Press press, Renderer lamp)> twins = new();

    private void RestoreMachine()
    {
        bool taken = GameProgress.Has(Milestone.EleventhShard);
        machineOn = !taken;
        machineSpeed = machineOn ? 1 : 0;
        shard.Restore(taken);
        hallSeen = taken;
        safe = 2.2f;
        foreach (var p in presses)
        {
            p.down = false;
            p.height = PressUp;
            p.head.position = At(p.s, 0, PressUp);
        }
        SetFurnace(machineSpeed);
        rumble.Stop();
    }

    private void SetFurnace(float k)
    {
        furnace.SetColor("_Glow", Color.Lerp(new Color(.16f, .05f, .03f), new Color(1.3f, .36f, .06f), k));
        foreach (var (light, full) in furnaceLights) light.intensity = full * Mathf.Lerp(.25f, 1f, k);
        heartLight.intensity = 5f * k;
    }

    private void AnimateMachine(float dt, float s, float u, float v)
    {
        machineSpeed = Mathf.MoveTowards(machineSpeed, machineOn ? 1 : 0, dt / 1.6f);
        if (s > GateS + 4f) { if (rumble.isPlaying) rumble.Stop(); return; }
        float near = s < HallFrom ? Mathf.InverseLerp(0, HallFrom, s) : Mathf.InverseLerp(GateS + 3, HallTo, s);
        rumble.volume = .38f * machineSpeed * near * WorkshopTitleMenu.SfxVolume;
        rumble.pitch = .45f + .25f * machineSpeed;
        if (!rumble.isPlaying && machineSpeed > 0) rumble.Play();
        if (!machineOn || machineSpeed < 1) SetFurnace(machineSpeed);
        else furnace.SetColor("_Glow", new Color(1.3f, .36f, .06f) * (1 + .09f * Mathf.Sin(Time.time * 1.9f) + .05f * Mathf.Sin(Time.time * 7.3f)));
        if (machineSpeed > 0) MovePresses(dt, s, u, v);
        bool free = !Busy && walker.enabled;
        // what you're standing on (with a parcel between, maybe)
        bool standing = free && machineSpeed > 0 && v > -.3f && v < 1.3f
            && Physics.Raycast(walker.transform.position + Vector3.up * .12f, Vector3.down, .32f, ~0, QueryTriggerInteraction.Ignore);
        foreach (var b in belts)
        {
            float step = b.speed * machineSpeed * dt;
            b.run = Mathf.Repeat(b.run + step, Pitch);
            var dir = b.across ? Side : Ahead;
            b.slats.position = At((b.s0 + b.s1) / 2, 0) + dir * b.run;
            MoveParcels(b, step, dt);
            bool on = s > b.s0 - .1f && s < b.s1 + .1f && Mathf.Abs(u) < b.half + .15f;
            if (on && standing) walker.Carry(dir * step);
        }
    }

    private void MoveParcels(Belt b, float step, float dt)
    {
        float end = (b.across ? b.half : (b.s1 - b.s0) / 2) + .1f, way = Mathf.Sign(b.speed), mid = (b.s0 + b.s1) / 2;
        foreach (var p in b.parcels)
        {
            p.at += step;
            p.age += dt;
            if (p.at * way > end)
            {
                // over the end and down into the furnace
                p.drop += 12f * dt;
                p.fall -= p.drop * dt;
                p.solid.enabled = false;
                if (p.fall < -7f)
                {
                    p.at = -end * way + .5f * way;
                    p.drop = p.fall = p.age = 0;
                    p.present.SetActive(true);
                    p.coal.SetActive(false);
                }
            }
            else
            {
                // (a new one swells up out of nothing, and only gets solid once it's whole)
                p.solid.enabled = p.age > .5f;
                if (p.age == 0 || !p.present.activeSelf && !p.coal.activeSelf) p.present.SetActive(true);
            }
            if (p.present.activeSelf && p.coal.activeSelf) p.coal.SetActive(false);
            p.t.position = b.across ? At(mid + p.side, p.at, p.fall) : At(mid + p.at, p.side, p.fall);
            p.t.localScale = Vector3.one * Mathf.Clamp01(.05f + p.age / .45f);
        }
    }

    private void MovePresses(float dt, float s, float u, float v)
    {
        foreach (var p in presses)
        {
            float before = p.clock;
            p.clock = Mathf.Repeat(p.clock + dt * machineSpeed, PressPeriod);
            float t = p.clock, slam = PressPeriod - 1.75f, warn = slam - PressWarn;
            float h = PressUp;
            bool warning = t > warn && t < slam + .12f;
            if (t > warn && t < slam) h += .07f * Mathf.Sin(t * 70f);
            else if (t >= slam && t < slam + .12f) h = Mathf.Lerp(PressUp, .03f, (t - slam) / .12f);
            else if (t >= slam + .12f && t < slam + .12f + PressHold) h = .03f;
            else if (t >= slam + .12f + PressHold) h = Mathf.SmoothStep(.03f, PressUp, (t - slam - .12f - PressHold) / (PressPeriod - slam - .12f - PressHold));
            p.height = h;
            p.head.position = At(p.s, 0, h);
            var look = warning && Mathf.Repeat(t * 9f, 1) < .6f || t >= slam && t < slam + .5f ? lampRed : lampDull;
            if (p.lamp.sharedMaterial != look)
            {
                p.lamp.sharedMaterial = look;
                foreach (var (press, lamp) in twins) if (press == p) lamp.sharedMaterial = look;
            }
            if (before < slam + .1f && t >= slam + .1f)
            {
                Play("Slope/WordSlam", .55f, Random.Range(.95f, 1.1f), p.head.position);
                Emit(soot, At(p.s, 0, .15f), 14, new Color(.25f, .22f, .22f, .7f));
                if (Mathf.Abs(s - p.s) < 7f) shake = Mathf.Max(shake, .22f);
                foreach (var parcel in belts[0].parcels)
                    if (Mathf.Abs((belts[0].s0 + belts[0].s1) / 2 + parcel.at - p.s) < 1.3f) { parcel.present.SetActive(false); parcel.coal.SetActive(true); }
            }
            bool falling = t >= slam && t < slam + .14f;
            if (falling && !Busy && walker.enabled && Mathf.Abs(s - p.s) < 1.2f && Mathf.Abs(u) < 1.9f && v > -.4f && v < 2.4f && h < v + 1.5f)
            {
                Play("Slope/Hit", 1f, .8f);
                scene = StartCoroutine(Mishap("FLATTENED!", "You peel yourself off G.'s belt. Watch for the red lamps!"));
            }
        }
    }

    private void MachineUpdate(float s)
    {
        foreach (var p in Platforms)
            if (s > p.x + .3f && s < p.y - .3f && walker.transform.position.y > Origin.y - .2f) safe = s < HallFrom ? Mathf.Clamp(s, 2.2f, 15.4f) : SafeBefore(s);
        if (!hallSeen && s > 12.5f)
        {
            hallSeen = true;
            caption.Show("G.'S UNWRAPPING MACHINE", "The belts carry you along. Get past the presses while they're up - a red lamp means DUCK OUT!", 5f);
        }
        if (GameProgress.Has(Milestone.EleventhShard)) return;
        if (s < 30f || s > 60f) tutorial?.OfferMarker(At(HeartS, 0, 2.6f), "Star shard");
        if (!shard.InReach(walker.transform.position, 2.1f)) return;
        tutorial?.OfferPrompt("Pull out the star shard");
        if (Keyboard.current?.eKey.wasPressedThisFrame == true) scene = StartCoroutine(TakeEleventh());
    }

    private IEnumerator TakeEleventh()
    {
        Busy = true;
        walker.enabled = false;
        Play("Lights/AllLit", .8f);
        machineOn = false;
        StartCoroutine(Stopping());
        yield return shard.Take(eyes);
        GameProgress.Reach(Milestone.EleventhShard, Spawn(Milestone.EleventhShard), SpawnYaw);
        caption.Show("THE ELEVENTH SHARD!", "The machine has stopped. Eleven of twelve... and behind that gate, somebody's pacing up and down.", 5f);
        yield return MoveGate(1);
        walker.enabled = true;
        Busy = false;
        scene = null;
    }

    private IEnumerator Stopping()
    {
        Play("Undertunnels/CaveIn", .5f, 1.2f);
        for (float t = 0; t < 1.6f; t += Time.deltaTime) { shake = .3f * (1 - t / 1.6f); yield return null; }
        for (float t = 0; t < 1; t += Time.deltaTime / .8f)
        {
            foreach (var p in presses) p.head.position = At(p.s, 0, Mathf.Lerp(p.height, PressUp, t));
            yield return null;
        }
        foreach (var p in presses) p.lamp.sharedMaterial = lampDull;
        foreach (var (_, lamp) in twins) lamp.sharedMaterial = lampDull;
    }
}
