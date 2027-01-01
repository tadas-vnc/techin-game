using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

// The Firwood Trail gate out of the courtyard is chained shut. G. snapped its brass key into three
// pieces and scattered them inside the walls. Each piece can be picked up at any time; once all three
// are found the key is mended (the glowing stitches) and E at the gate unlocks it and swings it open.
internal sealed class FirwoodGateQuest : MonoBehaviour
{
    public const int FragmentCount = 3;
    public static bool Busy { get; private set; } // true while the unlock sequence owns the camera

    private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
    private static readonly Color Glow = new(1f, .76f, .34f);

    private static readonly (string mesh, Vector3 spot)[] Spots =
    {
        ("Key fragment - bow", new Vector3(-7.1f, 1.38f, -5.0f)),   // on top of the woodpile: needs a jump
        ("Key fragment - shaft", new Vector3(-2.0f, .95f, -10.3f)), // in the gap behind the workshop
        ("Key fragment - bit", new Vector3(6.6f, .95f, 6.6f)),      // among the rocks by the north-east wall
    };

    private static readonly string[] GateLeaf =
    {
        "Firwood gate rail", "Firwood gate rail.001", "Snow on gate rail", "Snow on gate rail.001", "Gate picket",
        "Gate picket.001", "Gate picket.002", "Gate picket.003", "Gate picket.004", "Gate picket.005", "Gate picket.006",
    };

    private static readonly Vector3 HingePoint = new(-13f, 0f, -.9f);
    // The chain loops the latch picket and the right gatepost, binding the gate shut; the padlock's
    // shackle closes the gap in the chain on the courtyard side.
    private static readonly Vector3 ChainCenter = new(-12.97f, .82f, 1.87f);
    private static readonly Quaternion ChainUpright = Quaternion.identity;
    private static readonly Vector3 ChainScale = Vector3.one;
    private static readonly Vector3 HangOffset = new(.24f, -.06f, 0);         // chain-local point the padlock hangs from
    private static readonly Vector3 ChainGroundSpot = new(-12.97f, .045f, 1.87f);
    private static readonly Vector3 LockGroundSpot = new(-12.42f, .035f, 1.5f);
    private static readonly Vector3 GateFront = new(-12.75f, 1.0f, .6f);
    private static readonly Vector3 TrailMark = new(-24f, 1.2f, -1.8f);
    private const float OpenAngle = -100f; // swings outwards, onto the trail
    private const float UseRange = 2.8f;
    private const float PickupRange = .8f;
    private const float FragmentScale = 1.7f;
    private const float KeyInLockScale = .4f;

    private sealed class Fragment
    {
        public Transform body;
        public Renderer[] renderers;
        public Light light;
        public Vector3 spot;
        public float phase;
        public bool taken;
    }

    private WorkshopTutorial tutorial;
    private WorkshopWalker walker;
    private Camera eyes;
    private AudioSource sfx;
    private AudioClip pickupClip, deniedClip, openClip, unlockClip, restoredClip;
    private Transform hinge, chain, padlock, shackle, key;
    private Vector3 shackleHome;
    private Quaternion shackleHomeRotation;
    private Collider gateCollider;
    private BoxCollider leafCollider;
    private MaterialPropertyBlock glow;
    private readonly Fragment[] fragments = new Fragment[FragmentCount];
    private int found;
    private bool gateOpen, triedGate, nearGate;
    private Coroutine mendedKeyShow;
    private Renderer[] keyRenderers;

    private void KeyShadows(bool on)
    {
        foreach (var r in keyRenderers)
            r.shadowCastingMode = on ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    public int FoundMask => found;
    public bool GateOpen => gateOpen;

    private int FoundCount
    {
        get
        {
            int n = 0;
            for (int i = 0; i < FragmentCount; i++)
                if ((found & (1 << i)) != 0) n++;
            return n;
        }
    }

    public static FirwoodGateQuest Begin(WorkshopTutorial tutorial, WorkshopWalker walker, Camera eyes)
    {
        var quest = new GameObject("Firwood Gate Quest").AddComponent<FirwoodGateQuest>();
        quest.tutorial = tutorial;
        quest.walker = walker;
        quest.eyes = eyes;
        quest.Build();
        tutorial.Objective = quest.Objective;
        GameProgress.Changed += quest.OnProgress;
        return quest;
    }

    public (string label, string text, float progress) Objective()
    {
        const string throughGate = "Go through the gate to find the first shard";
        int n = FoundCount;
        if (gateOpen)
        {
            int shards = GameProgress.Shards;
            string count = $"STAR SHARDS  ·  {shards} / {GameProgress.ShardTotal}";
            float share = shards / (float)GameProgress.ShardTotal;
            if (GameProgress.Has(Milestone.ChristmasSaved)) return (count, "Christmas is saved!", share);
            if (GameProgress.Has(Milestone.TwelfthShard)) return (count, "Find out what's in the old box", share);
            if (GameProgress.Has(Milestone.EleventhShard)) return (count, "Get close to G. and show him the old photo", share);
            if (GameProgress.Has(Milestone.LairEntered)) return (count, "Get through G.'s machine to the star shard", share);
            if (GameProgress.Has(Milestone.GateMelted)) return (count, "G.'s door is open - step inside", share);
            if (GameProgress.Has(Milestone.SticksFound)) return (count, "Take the sticks back and light a fire by G.'s door", share);
            if (GameProgress.Has(Milestone.TenthShard)) return (count, "Follow the ledge to the end - find something to melt G.'s door", share);
            if (GameProgress.Has(Milestone.NinthShard)) return (count, "G.'s door is frozen shut - follow the arrow in the snow", share);
            if (GameProgress.Has(Milestone.SlopeClimbed) && HowlingLedge.ShardOut) return (count, "Pick up the shard G. dropped by his door", share);
            if (GameProgress.Has(Milestone.SlopeStarted)) return (count, "Climb to G.'s cave - dodge the baubles and his laughter", share);
            if (GameProgress.Has(Milestone.MountainReached)) return (count, "Head up Icy Mountain to G.'s cave", share);
            if (GameProgress.Has(Milestone.EighthShard)) return (count, "Ride the old lift up to daylight", share);
            if (GameProgress.Has(Milestone.ShardStolen)) return (count, "Catch the thief!", share);
            if (GameProgress.Has(Milestone.StationReached))
                return (count, Undertunnels.Instance != null && Undertunnels.Instance.AtLastStop ? "Take the star shard at the last stop" : "Ride G.'s Express to the end of the line", share);
            if (GameProgress.Has(Milestone.PhotoFound)) return (count, "Follow the tunnel out of the hollow", share);
            if (GameProgress.Has(Milestone.ClockFixed)) return (count, "See what's in the clock's drawer", share);
            if (GameProgress.Has(Milestone.SeventhShard)) return (count, "Stop G.'s cursed clock at midnight", share);
            if (GameProgress.Has(Milestone.HollowEntered)) return (count, "Sneak the shard out of Mumbles' lap", share);
            if (GameProgress.Has(Milestone.SixthShard)) return (count, "Follow the frozen tunnel - mind the icicles", share);
            if (GameProgress.Has(Milestone.GrottoLit)) return (count, "Take the star shard behind G.'s ice door", share);
            if (GameProgress.Has(Milestone.GrottoEntered)) return (count, "Turn the crystal mirrors to lead the light to G.'s ice door", share);
            if (GameProgress.Has(Milestone.TunnelsEntered)) return (count, "Follow G.'s old tunnels", share);
            if (GameProgress.Has(Milestone.FifthShard)) return (count, "Climb down the hatch the shard was sitting on", share);
            if (GameProgress.Has(Milestone.PresentsGiven)) return (count, "Take the star shard from the penguins' pen", share);
            if (GameProgress.Has(Milestone.PostEntered))
                return (count, PenguinPost.Instance != null && PenguinPost.Instance.Carrying
                    ? "Get the presents to the penguins, quick!"
                    : "Fetch G.'s presents from across Tinsel Creek", share);
            if (GameProgress.Has(Milestone.TreesLit)) return (count, "Go through G.'s open gate", share);
            if (GameProgress.Has(Milestone.FloesCrossed)) return (count, "Light G.'s Christmas trees in the right order", share);
            if (GameProgress.Has(Milestone.FourthShard)) return (count, "Ride the drifting floes up Shatterwater to its north shore", share);
            if (GameProgress.Has(Milestone.ForestEntered)) return (count, "Find the way through Needlewood without waking the trees", share);
            if (GameProgress.Has(Milestone.SmokeCleared)) return (count, "Head on into the spruce wood", share);
            if (GameProgress.Has(Milestone.SmokeEntered)) return (count, "Climb the crates before the green smoke hits", share);
            if (GameProgress.Has(Milestone.ThirdShard)) return (count, "Follow the path into the gully", share);
            if (GameProgress.Has(Milestone.PathCrossed)) return (count, "Grab the star shard at the end of the path", share);
            if (GameProgress.Has(Milestone.BlizzardHit)) return (count, "Follow Frostbite Path - don't touch the freezing snow", share);
            if (GameProgress.Has(Milestone.BatsCleared)) return (count, "Head out into the snow", share);
            if (GameProgress.Has(Milestone.BatsEntered)) return (count, "Get through Batwing Burrow before the torch burns out", share);
            if (GameProgress.Has(Milestone.FakeShard)) return (count, "Grab the torch in the passage on the right", share);
            if (GameProgress.Has(Milestone.ClimbTopped)) return (count, "Grab the star shard by the cave mouth", share);
            if (GameProgress.Has(Milestone.ClimbStarted)) return (count, "Climb the Gauntlet up to daylight", share);
            if (GameProgress.Has(Milestone.MazeSolved)) return (count, "Follow the tunnel up out of the caves", share);
            if (GameProgress.Has(Milestone.MazeEntered)) return (count, "Find the way through the Muddle Maze", share);
            if (GameProgress.Has(Milestone.SecondShard)) return (count, "Head down into the depths", share);
            if (GameProgress.Has(Milestone.CaveCrossed)) return (count, "Grab the star shard at the end of the cave", share);
            if (GameProgress.Has(Milestone.CaveEntered)) return (count, "Leap the ledges across the cave chasm", share);
            if (GameProgress.Has(Milestone.LakeCrossed)) return (count, "Follow the trail into the cave", share);
            if (GameProgress.Has(Milestone.FirstShard)) return (count, "Cross the frozen lake", share);
            if (GameProgress.Has(Milestone.LogsCleared)) return ("FIRWOOD TRAIL", "Grab the star shard in the rocky pass", -1);
            return ("FIRWOOD TRAIL", "Follow the trail and get past the fallen logs", -1);
        }
        if (n == FragmentCount) return ("FIRWOOD KEY RESTORED", "Unlock the gate with the mended key", -1);
        if (n > 0 || triedGate)
            return ($"KEY FRAGMENTS  ·  {n} / {FragmentCount}", $"Find all {FragmentCount} key fragments to unlock the gate", n / (float)FragmentCount);
        return ("OBJECTIVE", throughGate, -1);
    }

    // ---------- setup ----------

    private void Build()
    {
        glow = new MaterialPropertyBlock();
        sfx = gameObject.AddComponent<AudioSource>();
        sfx.playOnAwake = false;
        sfx.spatialBlend = 0;
        pickupClip = Resources.Load<AudioClip>("Gate/FragmentPickup");
        deniedClip = Resources.Load<AudioClip>("Gate/GateDenied");
        openClip = Resources.Load<AudioClip>("Gate/GateOpen");
        unlockClip = Resources.Load<AudioClip>("Gate/PadlockUnlock");
        restoredClip = Resources.Load<AudioClip>("Gate/KeyRestored");

        // The trail beyond the gate walks on the surrounding snowfield.
        var snowfield = GameObject.Find("Surroundings | Snowfield");
        if (snowfield != null && !snowfield.TryGetComponent<Collider>(out _))
            snowfield.AddComponent<MeshCollider>();

        hinge = new GameObject("Firwood gate hinge").transform;
        hinge.SetParent(transform, false);
        hinge.position = HingePoint;
        foreach (var part in GateLeaf)
            if (GameObject.Find(part) is GameObject piece)
                piece.transform.SetParent(hinge, true);
        if (GameObject.Find("COL_FirwoodGate") is GameObject blocker)
            gateCollider = blocker.GetComponent<Collider>();
        // The gateway blocker also covers both posts; give them their own collision for when it's gone.
        AddPostCollider("Gatepost");
        AddPostCollider("Gatepost.001");
        leafCollider = hinge.gameObject.AddComponent<BoxCollider>();
        leafCollider.center = new Vector3(0, .8f, 1.42f);
        leafCollider.size = new Vector3(.22f, 1.6f, 2.84f);

        var kit = Resources.Load<GameObject>("Props/FirwoodGateKey");
        chain = Take(kit, "Gate chain");
        padlock = Take(kit, "Padlock");
        shackle = padlock.Find("Padlock shackle");
        shackleHome = shackle.localPosition;
        shackleHomeRotation = shackle.localRotation;
        key = Take(kit, "Firwood key");
        keyRenderers = key.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < FragmentCount; i++)
        {
            var body = Take(kit, Spots[i].mesh);
            var light = new GameObject("Glint", typeof(Light)).GetComponent<Light>();
            light.transform.SetParent(body, false);
            light.type = LightType.Point;
            light.color = Glow;
            light.range = 1.8f;
            light.shadows = LightShadows.None;
            fragments[i] = new Fragment
            {
                body = body, renderers = body.GetComponentsInChildren<Renderer>(), light = light,
                spot = Spots[i].spot, phase = i * 2.1f
            };
        }
    }

    private Transform Take(GameObject kit, string name)
    {
        var copy = Instantiate(kit.transform.Find(name).gameObject, transform).transform;
        copy.name = name;
        return copy;
    }

    private void AddPostCollider(string post)
    {
        if (!(GameObject.Find(post) is GameObject go) || !go.TryGetComponent(out Renderer r)) return;
        var box = new GameObject(post + " collision").AddComponent<BoxCollider>();
        box.transform.SetParent(transform, false);
        box.transform.position = r.bounds.center;
        box.size = r.bounds.size;
    }

    // Puts everything into the state a save describes (also used for a fresh game).
    public void Restore(int mask, bool open)
    {
        StopAllCoroutines();
        Busy = false;
        found = mask & ((1 << FragmentCount) - 1);
        triedGate = false;
        gateOpen = open;
        for (int i = 0; i < FragmentCount; i++)
        {
            var f = fragments[i];
            f.taken = (found & (1 << i)) != 0;
            f.body.gameObject.SetActive(!f.taken);
            f.body.localScale = Vector3.one * FragmentScale;
            f.light.intensity = 1.1f;
        }

        ResetLock();
        hinge.localRotation = open ? Quaternion.Euler(0, OpenAngle, 0) : Quaternion.identity;
        if (gateCollider != null) gateCollider.enabled = !open;
        leafCollider.enabled = open;
        if (open)
        {
            PlaceDropped(1);
            padlock.gameObject.SetActive(true);
            tutorial.Skip();
        }
        tutorial.RefreshObjective();
    }

    private Vector3 HangPoint => ChainCenter + ChainUpright * Vector3.Scale(ChainScale, HangOffset);

    private void ResetLock()
    {
        chain.gameObject.SetActive(true);
        chain.SetPositionAndRotation(ChainCenter, ChainUpright);
        chain.localScale = ChainScale;
        padlock.gameObject.SetActive(true);
        padlock.SetPositionAndRotation(HangPoint, Quaternion.Euler(0, 90, 0)); // keyhole faces the courtyard
        shackle.localPosition = shackleHome;
        shackle.localRotation = shackleHomeRotation;
        key.SetParent(transform, false);
        key.localScale = Vector3.one;
        key.gameObject.SetActive(false);
    }

    // Unlocked: the chain slips off the rails into a heap in the snow; the padlock lies beside it, key still in it.
    private static readonly Quaternion LockOnGround = Quaternion.LookRotation(Vector3.up, Vector3.right);

    private void PlaceDropped(float k)
    {
        chain.SetPositionAndRotation(Vector3.Lerp(ChainCenter, ChainGroundSpot, k), Quaternion.Slerp(ChainUpright, Quaternion.identity, k));
        chain.localScale = Vector3.Lerp(ChainScale, new Vector3(1, .35f, 1), k);
        padlock.SetPositionAndRotation(Vector3.Lerp(HangPoint, LockGroundSpot, k),
            Quaternion.Slerp(Quaternion.Euler(0, 90, 0), LockOnGround, k));
    }

    // ---------- per frame ----------

    private void Update()
    {
        if (Time.timeScale == 0 || WorkshopTutorial.LetterOpen) return;
        AnimateFragments();
        if (Busy) return;
        bool control = walker != null && walker.enabled;
        if (control) CheckPickups();
        UpdateGate(control);
        Guide(control);
    }

    private void AnimateFragments()
    {
        float t = Time.time;
        foreach (var f in fragments)
        {
            if (f.taken) continue;
            f.body.position = f.spot + Vector3.up * (Mathf.Sin(t * 2f + f.phase) * .07f);
            f.body.rotation = Quaternion.Euler(Mathf.Sin(t * 1.3f + f.phase) * 18f, t * 70f + f.phase * 40f, 0);
            float pulse = .24f + .12f * Mathf.Sin(t * 3f + f.phase);
            foreach (var r in f.renderers)
            {
                r.GetPropertyBlock(glow);
                glow.SetColor(EmissionColor, Glow * pulse);
                r.SetPropertyBlock(glow);
            }
        }
    }

    private void CheckPickups()
    {
        Vector3 chest = walker.transform.position + Vector3.up * .9f;
        for (int i = 0; i < FragmentCount; i++)
        {
            var f = fragments[i];
            if (f.taken || (chest - f.body.position).sqrMagnitude > PickupRange * PickupRange) continue;
            f.taken = true;
            found |= 1 << i;
            Play(pickupClip, .8f);
            StartCoroutine(FlyToPlayer(f));
            if (FoundCount == FragmentCount) mendedKeyShow = StartCoroutine(ShowMendedKey());
            tutorial.RefreshObjective();
        }
    }

    private void UpdateGate(bool control)
    {
        nearGate = false;
        if (gateOpen || !control) return;
        Vector3 eye = eyes.transform.position;
        Vector3 toGate = GateFront - eye;
        nearGate = toGate.magnitude < UseRange && eye.x > GateFront.x - .3f &&
                   Vector3.Dot(eyes.transform.forward, toGate.normalized) > .45f;
        if (!nearGate) return;
        bool ready = FoundCount == FragmentCount;
        tutorial.OfferPrompt(ready ? "Unlock the gate" : "Open the gate");
        if (Keyboard.current?.eKey.wasPressedThisFrame != true) return;
        if (ready) StartCoroutine(Unlock());
        else Deny();
    }

    private void Guide(bool control)
    {
        if (!control || !tutorial.Finished) return;
        if (gateOpen)
        {
            if (walker.transform.position.x > -21f && !GameProgress.Has(Milestone.TunnelsEntered)) tutorial.OfferMarker(TrailMark, "Firwood Trail");
            return;
        }
        bool headForGate = FoundCount == FragmentCount || (FoundCount == 0 && !triedGate);
        if (headForGate && !nearGate) tutorial.OfferMarker(GateFront + Vector3.up * .7f, "Gate");
    }

    private void Play(AudioClip clip, float volume)
    {
        if (clip != null) sfx.PlayOneShot(clip, volume * WorkshopTitleMenu.SfxVolume);
    }

    // ---------- moments ----------

    private void Deny()
    {
        Play(deniedClip, .7f);
        bool first = !triedGate;
        triedGate = true;
        if (first) tutorial.RefreshObjective();
        StartCoroutine(Rattle());
    }

    private IEnumerator Rattle()
    {
        var home = Quaternion.Euler(0, 90, 0);
        for (float t = 0; t < 1; t += Time.deltaTime / .45f)
        {
            float shake = Mathf.Sin(t * 40f) * (1 - t);
            padlock.rotation = home * Quaternion.Euler(0, 0, shake * 14f);
            hinge.localRotation = Quaternion.Euler(0, shake * 1.4f, 0);
            yield return null;
        }
        padlock.rotation = home;
        hinge.localRotation = Quaternion.identity;
    }

    private IEnumerator FlyToPlayer(Fragment f)
    {
        Vector3 from = f.body.position;
        float light = f.light.intensity;
        for (float t = 0; t < 1; t += Time.deltaTime / .35f)
        {
            float k = t * t;
            Vector3 to = eyes.transform.position + eyes.transform.forward * .35f - Vector3.up * .25f;
            f.body.position = Vector3.Lerp(from, to, k);
            f.body.localScale = Vector3.one * FragmentScale * (1 - k);
            f.light.intensity = light * (1 - k);
            yield return null;
        }
        f.body.gameObject.SetActive(false);
    }

    // The third piece clicks into place: the mended key is held up in front of the camera for a moment.
    private IEnumerator ShowMendedKey()
    {
        yield return new WaitForSeconds(.45f);
        key.SetParent(eyes.transform, false);
        KeyShadows(false); // it's held up to the camera, not in the world
        key.gameObject.SetActive(true);
        Play(restoredClip, .8f);
        key.localRotation = Quaternion.identity;
        var center = new Vector3(.3f, -.03f, .95f); // the key's tip is its origin; this centres it in view
        for (float t = 0; t < 1; t += Time.deltaTime / .35f)
        {
            float k = 1 + 2.7f * Mathf.Pow(t - 1, 3) + 1.7f * Mathf.Pow(t - 1, 2); // ease-out with a little overshoot
            key.localScale = Vector3.one * k;
            key.localPosition = center;
            yield return null;
        }
        for (float t = 0; t < 1.6f; t += Time.deltaTime)
        {
            key.localScale = Vector3.one;
            key.localRotation = Quaternion.Euler(0, Mathf.Sin(t * 2.4f) * 14f, Mathf.Sin(t * 1.7f) * 4f);
            yield return null;
        }
        Vector3 start = key.localPosition;
        for (float t = 0; t < 1; t += Time.deltaTime / .4f)
        {
            key.localScale = Vector3.one * (1 - t * t);
            key.localPosition = start + new Vector3(0, -.35f * t * t, 0);
            yield return null;
        }
        key.SetParent(transform, false);
        key.gameObject.SetActive(false);
    }

    private IEnumerator Unlock()
    {
        Busy = true;
        walker.enabled = false; // freeze movement but keep the cursor locked
        if (mendedKeyShow != null) StopCoroutine(mendedKeyShow); // the mended-key flourish may still be playing

        Vector3 keyhole = padlock.TransformPoint(new Vector3(0, -.16f, .036f));
        yield return TurnToward(keyhole, .45f);

        // Key slides in...
        KeyShadows(true);
        key.gameObject.SetActive(true);
        key.SetParent(transform, false);
        var facing = Quaternion.Euler(0, 180, 0); // tip toward the lock, bow toward the player
        Vector3 inside = keyhole + new Vector3(-.03f, 0, 0);
        Vector3 approach = keyhole + new Vector3(.45f, .06f, 0);
        for (float t = 0; t < 1; t += Time.deltaTime / .55f)
        {
            float k = 1 - Mathf.Pow(1 - t, 3);
            key.SetPositionAndRotation(Vector3.Lerp(approach, inside, k), facing);
            key.localScale = Vector3.one * KeyInLockScale * Mathf.Min(1, t * 4);
            yield return null;
        }
        key.SetPositionAndRotation(inside, facing);
        key.localScale = Vector3.one * KeyInLockScale;
        // ...turns...
        for (float t = 0; t < 1; t += Time.deltaTime / .3f)
        {
            key.rotation = Quaternion.AngleAxis(Mathf.SmoothStep(0, 90, t), Vector3.right) * facing;
            yield return null;
        }
        key.rotation = Quaternion.AngleAxis(90, Vector3.right) * facing;
        key.SetParent(padlock, true);
        Play(unlockClip, .9f);
        // ...and the shackle springs open.
        for (float t = 0; t < 1; t += Time.deltaTime / .25f)
        {
            float k = 1 - Mathf.Pow(1 - t, 2);
            shackle.localPosition = shackleHome + Vector3.up * (.035f * k);
            shackle.localRotation = shackleHomeRotation * Quaternion.Euler(0, 130f * k, 0);
            yield return null;
        }
        yield return new WaitForSeconds(.2f);

        // Lock and chain drop into the snow.
        for (float t = 0; t < 1; t += Time.deltaTime / .42f)
        {
            PlaceDropped(t * t);
            yield return null;
        }
        PlaceDropped(1);
        yield return new WaitForSeconds(.25f);

        // The gate swings out onto the Firwood Trail.
        Play(openClip, .9f);
        if (gateCollider != null) gateCollider.enabled = false;
        for (float t = 0; t < 1; t += Time.deltaTime / 1.5f)
        {
            float k = 1 - Mathf.Pow(1 - t, 3);
            float settle = Mathf.Sin(t * Mathf.PI * 2.5f) * (1 - t) * .04f; // soft wobble as it comes to rest
            hinge.localRotation = Quaternion.Euler(0, OpenAngle * (k + settle * t), 0);
            yield return null;
        }
        hinge.localRotation = Quaternion.Euler(0, OpenAngle, 0);
        leafCollider.enabled = true;

        gateOpen = true;
        Busy = false;
        walker.enabled = true;
        tutorial.Skip(); // gate open before the tutorial's done: the objective moves on anyway
        tutorial.RefreshObjective();
        GameProgress.Reach(Milestone.GateOpen, walker.transform.position, walker.transform.eulerAngles.y);
    }

    private IEnumerator TurnToward(Vector3 target, float duration)
    {
        Vector3 eye = eyes.transform.position;
        Vector3 dir = (target - eye).normalized;
        float yawTo = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
        float pitchTo = Mathf.Asin(-dir.y) * Mathf.Rad2Deg;
        float yawFrom = walker.transform.eulerAngles.y, pitchFrom = walker.Pitch;
        for (float t = 0; t < 1; t += Time.deltaTime / duration)
        {
            float k = Mathf.SmoothStep(0, 1, t);
            walker.Place(walker.transform.position, Quaternion.Euler(0, Mathf.LerpAngle(yawFrom, yawTo, k), 0),
                Mathf.Lerp(pitchFrom, pitchTo, k));
            yield return null;
        }
        walker.Place(walker.transform.position, Quaternion.Euler(0, yawTo, 0), pitchTo);
    }

    private void OnProgress() => tutorial.RefreshObjective();

    private void OnDestroy()
    {
        Busy = false;
        GameProgress.Changed -= OnProgress;
    }
}
