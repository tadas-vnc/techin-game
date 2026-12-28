using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Crystal Grotto: a tall cavern glittering with crystals. A great heart crystal in its left wall shines one beam of
// light straight across it. Six crystal mirrors stand about on pedestals; E turns one a quarter turn, from / to \
// and back, and the beam bounces off it at right angles. Lead it through the right mirrors to the lock crystal in
// front of G.'s ice door at the far end and the door bursts: the sixth shard is behind it. A chasm splits the grotto
// half way; crystal pillars stand up out of it to hop across (fall in and it's back to the near side, mirrors as you
// left them).
internal sealed partial class Undertunnels
{
    public const float ChasmFrom = 67f, ChasmTo = 75f, DoorS = 95f;
    private const float BeamV = 1.25f;
    private const float LockU = -1f;
    private static readonly Vector2 Source = new(56f, -11.4f);   // (s, u) of the heart crystal; it shines along +u
    private const float ShardGrottoS = 98.5f;

    // (s, u), the solution (true = /), and how it starts. The beam: heart -> 1 -> 2 -> 3 -> (over the chasm) 4 -> 5 -> lock.
    private static readonly (Vector2 at, bool slash, bool start)[] MirrorSpots =
    {
        (new(56f, -5f), true, false),
        (new(64f, -5f), true, false),
        (new(64f, 7f), true, false),
        (new(82f, 7f), false, true),
        (new(82f, -1f), false, true),
        (new(56f, 7f), true, false),   // (no use at all, but it doesn't look it)
    };

    // The stepping-stone pillars across the chasm: (s, u, top above the floor).
    private static readonly Vector3[] Pillars = { new(68.4f, -.8f, .15f), new(70.5f, .9f, .45f), new(72.5f, -.4f, .75f), new(74.3f, 1.1f, .35f) };

    private sealed class Mirror
    {
        public Vector2 at;
        public bool slash, solution, start;
        public Transform turn;
        public float angle, target;
        public Renderer face;
        public float lit;
    }

    private readonly List<Mirror> mirrors = new();
    private Transform door, lockCrystal;
    private Renderer lockLook;
    private Light lockLight;
    private float lockCharge;
    private bool doorOpen;
    private StarShard shardGrotto;
    private readonly List<Transform> beamBits = new();
    private readonly List<Light> beamLights = new();
    private Material beamGlow;
    private AudioSource beamHum;
    private readonly List<(Renderer r, float phase, Color c)> sparkles = new();
    private static Mesh crystalMesh;
    private ParticleSystem iceBurst;

    private static Vector3 GrottoPoint(Vector2 su, float v) => At(su.x, su.y, v);

    // ---------- building ----------

    // A six-sided crystal with a pointed tip, 1 m tall and 1 m across, standing on its base.
    private static Mesh CrystalMesh()
    {
        if (crystalMesh != null) return crystalMesh;
        var v = new List<Vector3>();
        var t = new List<int>();
        void Tri(Vector3 a, Vector3 b, Vector3 c) { int i = v.Count; v.Add(a); v.Add(b); v.Add(c); t.Add(i); t.Add(i + 1); t.Add(i + 2); }
        var ring = new Vector3[6];
        for (int k = 0; k < 6; k++) { float a = k * Mathf.PI / 3; ring[k] = new Vector3(Mathf.Cos(a) * .5f, 0, Mathf.Sin(a) * .5f); }
        var tip = new Vector3(0, 1, 0);
        for (int k = 0; k < 6; k++)
        {
            var a = ring[k]; var b = ring[(k + 1) % 6];
            var a2 = a + Vector3.up * .72f; var b2 = b + Vector3.up * .72f;
            Tri(a, a2, b2); Tri(a, b2, b);
            Tri(a2, tip, b2);
            Tri(Vector3.zero, a, b);
        }
        crystalMesh = new Mesh { name = "Crystal" };
        crystalMesh.SetVertices(v);
        crystalMesh.SetTriangles(t, 0);
        crystalMesh.RecalculateNormals();
        crystalMesh.RecalculateBounds();
        return crystalMesh;
    }

    private Transform Crystal(Vector3 at, Vector3 size, Quaternion rot, Material m, bool solid = false)
    {
        var go = new GameObject("Crystal", typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(transform, false);
        go.transform.SetPositionAndRotation(at, rot);
        go.transform.localScale = size;
        go.GetComponent<MeshFilter>().sharedMesh = CrystalMesh();
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        if (solid) { var c = go.AddComponent<MeshCollider>(); c.sharedMesh = CrystalMesh(); c.convex = true; }
        return go.transform;
    }

    private void BuildGrotto()
    {
        var rng = new System.Random(606);
        float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        Color[] tints = { new(.45f, .85f, 1f), new(.7f, .55f, 1f), new(.5f, 1f, .9f), new(.85f, .6f, 1f) };

        // crystals growing out of the walls and the floor's edges, a few of them glowing properly
        for (int i = 0; i < 46; i++)
        {
            float s = R(GrottoFrom + 6, DoorS - 3);
            if (s > ChasmFrom - 1 && s < ChasmTo + 1 && rng.NextDouble() < .6) continue;
            float side = rng.NextDouble() < .5 ? -1 : 1;
            float v = rng.NextDouble() < .45 ? 0 : R(1.5f, Height(s) * .7f);
            var tint = tints[rng.Next(tints.Length)];
            var m = Glowing("Grotto crystal " + i % 4, tint * .6f, tint * .55f, .2f);
            Vector3 at, up;
            if (v <= 0)
            {
                float u = side * (HalfWidth(s) - R(.4f, 1.6f));
                at = At(s, u, -.1f);
                up = (Vector3.up + Right(s) * -side * R(.1f, .5f)).normalized;
            }
            else
            {
                at = WallPoint(s, side, v, out var inward) - inward * .1f;
                up = (inward + Vector3.up * R(-.2f, .6f)).normalized;
            }
            float size = R(.9f, 2.2f);
            for (int k = 0; k < 4; k++)
            {
                var tilt = Quaternion.FromToRotation(Vector3.up, (up + Random.insideUnitSphere * .45f).normalized);
                var c = Crystal(at + Random.insideUnitSphere * .3f * size, new Vector3(.5f, 1.2f, .5f) * size * (k == 0 ? 1 : R(.4f, .75f)), tilt, m);
                if (k == 0) sparkles.Add((c.GetComponent<Renderer>(), R(0, 10), tint));
            }
            if (i % 6 == 0)
            {
                var light = new GameObject("Crystal light").AddComponent<Light>();
                light.transform.SetParent(transform, false);
                light.transform.position = at + up * .8f;
                light.type = LightType.Point;
                light.color = tint;
                light.range = 9f;
                light.intensity = 3.5f;
                light.shadows = LightShadows.None;
            }
        }

        // the heart crystal, and the beam's own light
        var heartGlow = Glowing("Heart crystal", new Color(1f, .95f, .8f), new Color(2.2f, 1.9f, 1.2f), .2f);
        var heartAt = GrottoPoint(Source, BeamV - .9f);
        var toward = Right(Source.x);
        Crystal(heartAt, new Vector3(.9f, 2.4f, .9f), Quaternion.FromToRotation(Vector3.up, (Vector3.up * .5f + toward).normalized), heartGlow);
        Crystal(heartAt + Forward(Source.x) * .6f, new Vector3(.5f, 1.4f, .5f), Quaternion.FromToRotation(Vector3.up, (Vector3.up + toward * .3f + Forward(Source.x) * .3f).normalized), heartGlow);
        Crystal(heartAt - Forward(Source.x) * .5f, new Vector3(.45f, 1.2f, .45f), Quaternion.FromToRotation(Vector3.up, (Vector3.up + toward * .4f - Forward(Source.x) * .3f).normalized), heartGlow);
        var heartLight = new GameObject("Heart light").AddComponent<Light>();
        heartLight.transform.SetParent(transform, false);
        heartLight.transform.position = GrottoPoint(Source, BeamV) + toward * .6f;
        heartLight.type = LightType.Point;
        heartLight.color = new Color(1f, .92f, .75f);
        heartLight.range = 11f;
        heartLight.intensity = 6f;
        heartLight.shadows = LightShadows.None;

        // the mirrors
        var stone = Paint("Pedestal stone", new Color(.5f, .52f, .66f));
        var frame = Paint("Mirror frame", new Color(.75f, .72f, .9f), .2f, .6f);
        foreach (var spot in MirrorSpots)
        {
            var mir = new Mirror { at = spot.at, solution = spot.slash, start = spot.start };
            var foot = GrottoPoint(spot.at, 0);
            StageKit.Prim(PrimitiveType.Cylinder, transform, "Mirror pedestal", foot + Vector3.up * .35f, new Vector3(.55f, .35f, .55f), stone, Quaternion.identity, true);
            StageKit.Prim(PrimitiveType.Cylinder, transform, "Pedestal cap", foot + Vector3.up * .72f, new Vector3(.7f, .04f, .7f), stone, Quaternion.identity);
            mir.turn = new GameObject("Crystal mirror").transform;
            mir.turn.SetParent(transform, false);
            mir.turn.position = foot + Vector3.up * BeamV;
            var face = StageKit.Part(PrimitiveType.Cube, mir.turn, "Mirror", Vector3.zero, new Vector3(1.0f, .85f, .07f), Glowing("Mirror face", new Color(.75f, .9f, 1f), new Color(.15f, .25f, .35f), .3f));
            face.GetComponent<Renderer>().material = new Material(face.GetComponent<Renderer>().sharedMaterial); // (each glows on its own)
            mir.face = face.GetComponent<Renderer>();
            StageKit.Part(PrimitiveType.Cube, mir.turn, "Frame", new Vector3(0, .46f, 0), new Vector3(1.1f, .07f, .12f), frame);
            StageKit.Part(PrimitiveType.Cube, mir.turn, "Frame", new Vector3(0, -.46f, 0), new Vector3(1.1f, .07f, .12f), frame);
            StageKit.Part(PrimitiveType.Cube, mir.turn, "Frame", new Vector3(-.53f, 0, 0), new Vector3(.07f, .95f, .12f), frame);
            StageKit.Part(PrimitiveType.Cube, mir.turn, "Frame", new Vector3(.53f, 0, 0), new Vector3(.07f, .95f, .12f), frame);
            StageKit.Part(PrimitiveType.Cube, mir.turn, "Stem", new Vector3(0, -.5f, 0), new Vector3(.12f, .12f, .12f), frame);
            mirrors.Add(mir);
        }

        // the chasm's stepping stones: crystal pillars from the depths
        var pillar = Bottomless(Glowing("Pillar crystal", new Color(.42f, .5f, .8f), new Color(.1f, .14f, .3f)));
        var cap = Glowing("Pillar top", new Color(.6f, .75f, 1f), new Color(.12f, .2f, .35f), .25f);
        foreach (var p in Pillars)
        {
            float s = p.x, bottom = -Depth(s);
            var at = At(s, p.y, (bottom + p.z) / 2);
            var col = StageKit.Prim(PrimitiveType.Cylinder, transform, "Chasm pillar", at, new Vector3(1.25f, (p.z - bottom) / 2, 1.25f), pillar, Quaternion.Euler(0, s * 40, 0));
            var mc = col.gameObject.AddComponent<MeshCollider>();
            mc.sharedMesh = col.GetComponent<MeshFilter>().sharedMesh;
            mc.convex = true;
            MarkDepth(col.gameObject, FloorY(s), FadeDepth(s));
            StageKit.Prim(PrimitiveType.Cylinder, transform, "Pillar top", At(s, p.y, p.z + .005f), new Vector3(1.28f, .03f, 1.28f), cap, Quaternion.identity);
            Crystal(At(s, p.y + .45f, p.z - .2f), new Vector3(.25f, .7f, .25f), Quaternion.Euler(0, 0, -20), cap);
        }

        // G.'s ice door, and the lock crystal standing in front of it
        float dh = Height(DoorS), dw = HalfWidth(DoorS);
        var ice = Paint("Door ice", new Color(.6f, .85f, .95f), .3f, .7f);
        door = StageKit.Box(transform, "G.'s ice door", At(DoorS, 0, (dh - .6f) / 2), new Vector3(dw * 2 + 2f, dh + 1.4f, .7f), ice, YawAt(DoorS), true);
        for (int i = 0; i < 7; i++)
        {
            var crack = StageKit.Box(door, "Frost line", Vector3.zero, Vector3.one, Paint("Door frost", new Color(.92f, .97f, 1f), .35f), 0);
            crack.localPosition = new Vector3(-.4f + i * .13f, -.3f + (i % 3) * .2f, -.52f);
            crack.localScale = new Vector3(.25f / (dw * 2 + 2f), .012f, .02f);
            crack.localRotation = Quaternion.Euler(0, 0, i * 37 % 80 - 40);
        }
        StageKit.Sign(door, font, "G.", At(DoorS - .37f, 0, 2.4f), -Forward(DoorS), 1.2f, .7f, 60, new Color(.4f, .75f, .3f, .9f));
        var lockAt = At(DoorS - .9f, LockU, 0);
        StageKit.Prim(PrimitiveType.Cylinder, transform, "Lock stand", lockAt + Vector3.up * .45f, new Vector3(.4f, .45f, .4f), stone, Quaternion.identity, true);
        lockCrystal = Crystal(lockAt + Vector3.up * .85f, new Vector3(.45f, .9f, .45f), Quaternion.identity, Glowing("Lock crystal", new Color(.35f, .5f, .7f), new Color(.05f, .08f, .12f), .3f));
        lockLook = lockCrystal.GetComponent<Renderer>();
        lockLook.material = new Material(lockLook.sharedMaterial);
        lockLight = new GameObject("Lock light").AddComponent<Light>();
        lockLight.transform.SetParent(transform, false);
        lockLight.transform.position = lockAt + Vector3.up * 1.4f;
        lockLight.type = LightType.Point;
        lockLight.color = new Color(1f, .92f, .7f);
        lockLight.range = 6;
        lockLight.intensity = 0;
        lockLight.shadows = LightShadows.None;
        iceBurst = MakeBurst("Ice door burst", new Color(.85f, .95f, 1f));

        // the sixth shard on a little plinth of ice behind it
        StageKit.Prim(PrimitiveType.Cylinder, transform, "Shard plinth", At(ShardGrottoS, 0, .3f), new Vector3(.6f, .3f, .6f), ice, Quaternion.identity, true);
        shardGrotto = StarShard.Create(transform, "Star shard 6", At(ShardGrottoS, 0, 1.15f), puff);

        // the beam
        beamGlow = StageKit.Glow("Light beam", new Color(1f, .93f, .72f));
        beamHum = gameObject.AddComponent<AudioSource>();
        beamHum.clip = Seamless("Undertunnels/BeamHum");
        beamHum.loop = true;
        beamHum.spatialBlend = 0;
        beamHum.volume = 0;
    }

    private ParticleSystem MakeBurst(string name, Color c)
    {
        var ps = new GameObject(name).AddComponent<ParticleSystem>();
        ps.transform.SetParent(transform, false);
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(.6f, 1.4f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(2f, 6f);
        main.startSize = new ParticleSystem.MinMaxCurve(.06f, .22f);
        main.startColor = c;
        main.gravityModifier = 1.2f;
        main.maxParticles = 400;
        var emission = ps.emission;
        emission.rateOverTime = 0;
        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(3, 3, .4f);
        var pr = ps.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = puff;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return ps;
    }

    private void RestoreGrotto()
    {
        bool lit = GameProgress.Has(Milestone.GrottoLit);
        foreach (var m in mirrors)
        {
            m.slash = lit ? m.solution : m.start;
            m.target = m.angle = Angle(m);
            m.turn.rotation = MirrorRotation(m, m.angle);
        }
        doorOpen = lit;
        door.gameObject.SetActive(!lit);
        lockCharge = lit ? 1 : 0;
        shardGrotto.Restore(GameProgress.Has(Milestone.SixthShard));
    }

    // '/' runs from back-left to front-right (in s, u); its face is turned 45 degrees off the line.
    private static float Angle(Mirror m) => m.slash ? 45f : -45f;
    private static Quaternion MirrorRotation(Mirror m, float angle) => Quaternion.Euler(0, YawAt(m.at.x) + 90f + angle, 0);

    // ---------- the beam ----------

    private struct Hit { public Vector2 from, to; public bool locked; }
    private readonly List<Hit> path = new();

    // Traces the beam in (s, u): straight lines that turn at right angles off the mirrors.
    private void Trace()
    {
        path.Clear();
        foreach (var m in mirrors) m.lit = Mathf.MoveTowards(m.lit, 0, Time.deltaTime * 4f);
        Vector2 at = Source + new Vector2(0, .6f), dir = new(0, 1); // (dir = (ds, du))
        Mirror last = null;
        for (int bounce = 0; bounce < 14; bounce++)
        {
            // the nearest mirror straight ahead
            Mirror next = null;
            float best = float.MaxValue;
            foreach (var m in mirrors)
            {
                if (m == last) continue;
                var d = m.at - at;
                float ahead = Vector2.Dot(d, dir);
                float across = Mathf.Abs(d.x * dir.y - d.y * dir.x);
                if (ahead > .2f && across < .25f && ahead < best) { best = ahead; next = m; }
            }
            // where it runs into rock (or the door) first
            float wall = 0;
            bool locked = false;
            for (float t = .25f; t < 80f; t += .25f)
            {
                var q = at + dir * t;
                if (q.x < GrottoFrom + 2 || q.x > DoorS - .6f || Mathf.Abs(q.y) > HalfWidth(q.x) - .5f)
                {
                    wall = t;
                    if (dir.x > .5f && q.x > DoorS - .6f - .3f && Mathf.Abs(q.y - LockU) < .35f) { locked = true; wall = DoorS - .9f - at.x; }
                    break;
                }
            }
            if (next != null && best < wall)
            {
                path.Add(new Hit { from = at, to = next.at });
                next.lit = 1;
                at = next.at;
                dir = next.slash ? new Vector2(dir.y, dir.x) : new Vector2(-dir.y, -dir.x);
                // (a mirror still turning doesn't send the light anywhere yet)
                if (Mathf.Abs(Mathf.DeltaAngle(next.angle, next.target)) > 2f) break;
                last = next;
                continue;
            }
            path.Add(new Hit { from = at, to = at + dir * wall, locked = locked });
            break;
        }
    }

    private void DrawBeam()
    {
        int i = 0;
        foreach (var h in path)
        {
            if (beamBits.Count <= i)
            {
                var core = StageKit.Prim(PrimitiveType.Cylinder, transform, "Beam", Vector3.zero, Vector3.one, beamGlow, Quaternion.identity);
                core.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                beamBits.Add(core);
                var l = new GameObject("Beam light").AddComponent<Light>();
                l.transform.SetParent(transform, false);
                l.type = LightType.Point;
                l.color = new Color(1f, .9f, .7f);
                l.shadows = LightShadows.None;
                beamLights.Add(l);
            }
            var a = GrottoPoint(h.from, BeamV);
            var b = GrottoPoint(h.to, BeamV);
            var bit = beamBits[i];
            bit.gameObject.SetActive(true);
            bit.position = (a + b) / 2;
            bit.rotation = Quaternion.FromToRotation(Vector3.up, b - a);
            float pulse = .075f + .012f * Mathf.Sin(Time.time * 7f + i);
            bit.localScale = new Vector3(pulse, (b - a).magnitude / 2, pulse);
            var light = beamLights[i];
            light.enabled = true;
            light.transform.position = b - (b - a).normalized * .4f;
            light.range = 4.5f;
            light.intensity = 3.2f;
            i++;
        }
        for (; i < beamBits.Count; i++) { beamBits[i].gameObject.SetActive(false); beamLights[i].enabled = false; }
    }

    private void AnimateGrotto()
    {
        if (door == null) return;
        float t = Time.time;
        foreach (var (r, phase, c) in sparkles)
            r.material.SetColor("_EmissionColor", c * (.4f + .25f * Mathf.Sin(t * 1.3f + phase)));
        bool near = walker != null && PlayerInside && Along(walker.transform.position, out _, out _) is float s && s > GrottoFrom - 8 && s < GrottoTo + 2;
        foreach (var bit in beamBits) bit.gameObject.SetActive(bit.gameObject.activeSelf && near);
        if (!near)
        {
            beamHum.volume = 0;
            if (beamHum.isPlaying) beamHum.Stop();
            return;
        }
        if (!beamHum.isPlaying) beamHum.Play();
        beamHum.volume = .12f * WorkshopTitleMenu.SfxVolume;
        foreach (var m in mirrors)
        {
            m.angle = Mathf.MoveTowardsAngle(m.angle, m.target, Time.deltaTime * 260f);
            m.turn.rotation = MirrorRotation(m, m.angle);
            m.face.material.SetColor("_EmissionColor", Color.Lerp(new Color(.15f, .25f, .35f), new Color(1.3f, 1.15f, .8f), m.lit));
        }
        Trace();
        DrawBeam();
        bool locked = path.Count > 0 && path[^1].locked;
        lockCharge = doorOpen ? 1 : Mathf.MoveTowards(lockCharge, locked ? 1 : 0, Time.deltaTime * (locked ? .8f : 2f));
        lockLook.material.SetColor("_EmissionColor", Color.Lerp(new Color(.05f, .08f, .12f), new Color(2f, 1.7f, 1f), lockCharge));
        lockLight.intensity = lockCharge * 5f;
        if (!doorOpen && lockCharge >= 1 && Time.timeScale > 0 && !Busy && walker.enabled) scene = StartCoroutine(OpenDoor());
    }

    // ---------- playing it ----------

    private void GrottoUpdate(Vector3 p, float s, float u)
    {
        if (!GameProgress.Has(Milestone.GrottoEntered) && s > GrottoFrom + 4.5f)
        {
            GameProgress.Reach(Milestone.GrottoEntered, SpawnAt(51f), YawAt(51f));
            caption.Show("CRYSTAL GROTTO", "One beam of light, six crystal mirrors and G.'s ice door. E turns a mirror.", 5f);
        }
        if (NoteUpdate(s, u)) return;
        // the nearest mirror within reach
        Mirror near = null;
        float best = 1.9f;
        foreach (var m in mirrors)
        {
            var d = GrottoPoint(m.at, 0) - p;
            d.y = 0;
            if (d.magnitude < best && Mathf.Abs(p.y - GrottoPoint(m.at, 0).y) < 1.5f) { best = d.magnitude; near = m; }
        }
        if (near != null && !doorOpen)
        {
            tutorial?.OfferPrompt("Turn the crystal mirror");
            if (Keyboard.current?.eKey.wasPressedThisFrame == true)
            {
                near.slash = !near.slash;
                near.target = Angle(near);
                PlayClip("Lights/Chime", .45f, near.slash ? 1.12f : .94f);
            }
            return;
        }
        if (!doorOpen) return;
        if (!GameProgress.Has(Milestone.SixthShard))
        {
            tutorial?.OfferMarker(shardGrotto.Home + Vector3.up * .5f, "Star shard");
            if (shardGrotto.InReach(p, 1.3f)) scene = StartCoroutine(TakeShard(shardGrotto, Milestone.SixthShard, "THE SIXTH SHARD!", "Six of twelve: half a star. Its light shattered the ice ahead: the tunnel runs on into the cold.", ShatterIceWall));
        }
    }

    private IEnumerator OpenDoor()
    {
        Busy = true;
        walker.enabled = false;
        doorOpen = true;
        PlayClip("Lights/AllLit", .7f);
        PlayClip("Shatterwater/GateCrack", .9f);
        var home = door.position;
        for (float t = 0; t < 1.2f; t += Time.deltaTime)
        {
            door.position = home + Random.insideUnitSphere * .04f * t;
            yield return null;
        }
        PlayClip("Shatterwater/GateShatter", 1f);
        iceBurst.transform.SetPositionAndRotation(home, door.rotation);
        iceBurst.Emit(260);
        door.gameObject.SetActive(false);
        door.position = home;
        GameProgress.Reach(Milestone.GrottoLit, walker.transform.position, walker.transform.eulerAngles.y);
        caption.Show("THE DOOR'S OPEN!", "The light burst G.'s ice door to pieces. Something's glowing behind it...", 4f);
        yield return new WaitForSeconds(.4f);
        walker.enabled = true;
        Busy = false;
        scene = null;
    }

    private IEnumerator TakeShard(StarShard shard, Milestone m, string heading, string line, System.Action then = null)
    {
        Busy = true;
        walker.enabled = false;
        PlayClip("PenguinPost/Golden", .5f);
        PlayClip("Gate/KeyRestored", .8f);
        GameProgress.Reach(m, walker.transform.position, walker.transform.eulerAngles.y);
        yield return shard.Take(eyes);
        then?.Invoke();
        caption.Show(heading, line, 4.5f);
        walker.enabled = true;
        Busy = false;
        scene = null;
    }

    private readonly Dictionary<string, AudioClip> loaded = new();

    private void PlayClip(string name, float volume, float pitch = 1f, Vector3? at = null)
    {
        if (!loaded.TryGetValue(name, out var clip)) loaded[name] = clip = Resources.Load<AudioClip>(name);
        PlayClip(clip, volume, pitch, at);
    }

    private void PlayClip(AudioClip clip, float volume, float pitch = 1f, Vector3? at = null)
    {
        if (clip == null || volume * WorkshopTitleMenu.SfxVolume < .005f) return;
        var go = new GameObject("Tunnel sound");
        go.transform.SetParent(transform, false);
        var s = go.AddComponent<AudioSource>();
        if (at.HasValue)
        {
            go.transform.position = at.Value;
            s.spatialBlend = 1;
            s.minDistance = 4;
            s.maxDistance = 40;
            s.rolloffMode = AudioRolloffMode.Linear;
        }
        s.pitch = pitch;
        s.PlayOneShot(clip, volume * WorkshopTitleMenu.SfxVolume);
        Destroy(go, clip.length / Mathf.Max(.1f, pitch) + .2f);
    }
}
