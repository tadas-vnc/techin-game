using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// G.'s Express: the old mine line G. rode to the workshop every winter, from the station past Snore Hollow all the
// way to the last stop under Icy Mountain, on trestles over a chasm. Climb into the cart and it rolls; W / S lean
// on it (faster, slower), SPACE hops it. On the way:
//   gaps in the rails - jump them or drop into the dark,
//   coal heaps on the line - jump them,
//   low beams - DON'T jump under them,
//   coal chutes that dump onto the line every few seconds - time it with W / S,
//   two junctions - A / D sets the points; one way goes on, the other way the bridge is out (or the roof's in).
// Any of it goes wrong and it's back to the station, cart and all. At the last stop: the eighth shard (or so you'd
// think: Undertunnels.Chase.cs), and past that an old lift up through the rock to daylight beside the mountain.
internal sealed partial class Undertunnels
{
    private const float CartHome = 236f, LastStop = 527.4f, LiftS = 937.4f;
    private const float Gauge = .84f, RailTop = .1f;
    private const float RideSpeed = 7.5f, FastSpeed = 10.5f, SlowSpeed = 4.4f;

    private sealed class Junction
    {
        public float from, to, wrongEnd;
        public int correct;      // -1 left, +1 right
        public string wrongWhy;
        public int points = -1;  // as set (A / D)
        public int taken;        // locked in on the way through (0 = not reached yet)
    }

    private static readonly Junction[] Junctions =
    {
        new() { from = 326, to = 356, wrongEnd = 344, correct = -1, wrongWhy = "The bridge was out. Straight down into the dark..." },
        new() { from = 436, to = 466, wrongEnd = 455, correct = 1, wrongWhy = "That line's caved in. Right into the rocks..." },
    };
    private const float Spread = 2.6f, Swing = 9f;

    private enum Thing { Gap, Coal, Beam, Chute }

    // (what, s, how long (gaps), which branch it's on: 0 the main line, else the side of a junction)
    private static readonly (Thing what, float s, float len, int branch)[] Line_ =
    {
        (Thing.Beam, 256f, 0, 0),
        (Thing.Gap, 278f, 2.4f, 0),
        (Thing.Coal, 290f, 0, 0),
        (Thing.Gap, 304f, 2.8f, 0),
        (Thing.Chute, 315f, 0, 0),
        (Thing.Coal, 341f, 0, -1),
        (Thing.Beam, 372f, 0, 0),
        (Thing.Gap, 377.5f, 2.6f, 0),
        (Thing.Coal, 395f, 0, 0),
        (Thing.Gap, 401f, 3.0f, 0),
        (Thing.Chute, 419f, 0, 0),
        (Thing.Gap, 450f, 2.6f, 1),
        (Thing.Gap, 480f, 3.2f, 0),
        (Thing.Beam, 489f, 0, 0),
        (Thing.Coal, 495f, 0, 0),
        (Thing.Gap, 506f, 2.6f, 0),
    };
    private const float ChutePeriod = 3.4f, ChuteDump = 1.2f;

    // Where track b runs at s (0 = the main line; at a junction -1 / +1 = its left / right side).
    private static float TrackU(float s, int side)
    {
        foreach (var j in Junctions)
        {
            if (s < j.from || s > j.to || side == 0) continue;
            float k = Mathf.SmoothStep(0, 1, (s - j.from) / Swing);
            if (side == j.correct) k = Mathf.Min(k, Mathf.SmoothStep(0, 1, (j.to - s) / Swing));
            return side * Spread * k;
        }
        return 0;
    }

    // The side the cart is on at s, given the points.
    private static int SideAt(float s)
    {
        foreach (var j in Junctions)
            if (s >= j.from && s <= j.to) return j.taken != 0 ? j.taken : j.points;
        return 0;
    }

    private static bool OnBranch(float s, int branch, int side)
    {
        if (branch == 0) return true;
        foreach (var j in Junctions) if (s >= j.from && s <= j.to) return side == branch;
        return false;
    }

    private bool riding, crashing;

    // (for the controls on a touch screen)
    public static TouchControls.Mode? TouchMode => Instance == null ? null
        : Instance.chasing ? TouchControls.Mode.Run : Instance.riding ? TouchControls.Mode.Ride : Instance.fixing ? TouchControls.Mode.Clock : null;

    // Off the cart at the end of the line (the objective changes to the shard).
    public bool AtLastStop => walker != null && PlayerInside && !riding && Along(walker.transform.position, out _, out _) > LastStop - 2f;
    private float rideS, rideV, hop, hopV, lookYaw, lookPitch, clackLeft;
    private Transform cart;
    private Light headlamp;
    private CanvasGroup rideHud;
    private Text pointsText, rideHint;
    private AudioSource rumble;
    private AudioClip clackClip, crashClip;
    private readonly List<(float s, ParticleSystem coal, Transform lumps, AudioSource rattle)> chutes = new();
    private StarShard shardMine;
    private Transform liftCage;

    // ---------- building ----------

    // Lots of boxes in one mesh (rails, sleepers, trestles).
    private sealed class Bag
    {
        public readonly List<Vector3> v = new();
        public readonly List<int> t = new();
        public readonly List<Color> down = new(); // how far down the pit each corner is (see Bottomless)
        public float floor, fade = 1;

        public void Box(Vector3 c, Vector3 size, Quaternion r)
        {
            var h = size / 2;
            Vector3 P(float x, float y, float z) => c + r * new Vector3(x * h.x, y * h.y, z * h.z);
            var p = new[] { P(-1, -1, -1), P(1, -1, -1), P(1, 1, -1), P(-1, 1, -1), P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1) };
            int[][] faces = { new[] { 0, 3, 2, 1 }, new[] { 4, 5, 6, 7 }, new[] { 0, 1, 5, 4 }, new[] { 3, 7, 6, 2 }, new[] { 0, 4, 7, 3 }, new[] { 1, 2, 6, 5 } };
            foreach (var f in faces)
            {
                int b = v.Count;
                foreach (int i in f) { v.Add(p[i]); down.Add(new Color((floor - p[i].y) / fade, 0, 0, 1)); }
                t.Add(b); t.Add(b + 1); t.Add(b + 2); t.Add(b); t.Add(b + 2); t.Add(b + 3);
            }
        }

        // a beam from a to b, `w` wide and `h` deep, its width kept level
        public void Beam(Vector3 a, Vector3 b, float w, float h)
        {
            var d = b - a;
            if (d.sqrMagnitude < 1e-6f) return;
            var up = Mathf.Abs(Vector3.Dot(d.normalized, Vector3.up)) > .95f ? Vector3.forward : Vector3.up;
            Box((a + b) / 2, new Vector3(w, h, d.magnitude), Quaternion.LookRotation(d, up));
        }
    }

    private void Emit(Bag bag, string name, Material m)
    {
        if (bag.v.Count == 0) return;
        var mesh = new Mesh { name = name, indexFormat = bag.v.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
        mesh.SetVertices(bag.v);
        mesh.SetTriangles(bag.t, 0);
        mesh.SetColors(bag.down);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        Solid(name, mesh, m, false);
    }

    private static bool InGap(float s, int side, float margin = 0)
    {
        foreach (var x in Line_)
            if (x.what == Thing.Gap && OnBranch(x.s, x.branch, side) && s > x.s - x.len / 2 + margin && s < x.s + x.len / 2 - margin) return true;
        return false;
    }

    private static Vector3 TrackPoint(float s, int side, float v = 0) => At(s, TrackU(s, side), v);

    private static Vector3 TrackDir(float s, int side) => (TrackPoint(s + .4f, side) - TrackPoint(s - .4f, side)).normalized;

    private void BuildMine()
    {
        var iron = Paint("Rail iron", new Color(.36f, .33f, .32f), .15f, .5f);
        var timber = Bottomless(Paint("Trestle timber", new Color(.4f, .27f, .16f), .12f));
        var rails = new Bag();
        var wood = new Bag();

        void Track(int side, float from, float to)
        {
            for (float s = from; s < to - .01f; s += 1f)
            {
                float e = Mathf.Min(to, s + 1f);
                for (int r = -1; r <= 1; r += 2)
                {
                    float a = s, b = e;
                    if (InGap(a + .5f, side)) continue;
                    var pa = TrackPoint(a, side) + Vector3.Cross(Vector3.up, TrackDir(a, side)) * (r * Gauge / 2) + Vector3.up * RailTop / 2;
                    var pb = TrackPoint(b, side) + Vector3.Cross(Vector3.up, TrackDir(b, side)) * (r * Gauge / 2) + Vector3.up * RailTop / 2;
                    rails.Beam(pa, pb, .07f, RailTop);
                }
            }
            bool overChasm(float s) => s > RideFrom + .5f && s < RideTo - .5f;
            for (float s = from + .3f; s < to; s += .75f)
            {
                if (InGap(s, side, -.2f)) continue;
                var c = TrackPoint(s, side, .005f);
                wood.floor = FloorY(s);
                wood.fade = FadeDepth(s);
                wood.Box(c, new Vector3(1.3f, .07f, .22f), Quaternion.LookRotation(TrackDir(s, side)));
            }
            for (float s = from + 1.5f; s < to; s += 3.5f)
            {
                if (!overChasm(s) || InGap(s, side, -.6f)) continue;
                var dir = TrackDir(s, side);
                var across = Vector3.Cross(Vector3.up, dir);
                var top = TrackPoint(s, side, -.18f);
                wood.floor = FloorY(s);
                wood.fade = FadeDepth(s);
                float bottom = FloorY(s) - Depth(s) - .5f;
                foreach (int r in new[] { -1, 1 })
                {
                    var a = top + across * (r * .55f);
                    var b = new Vector3(a.x, bottom, a.z) + across * (r * 1.1f);
                    wood.Beam(a, b, .2f, .2f);
                }
                // cross bracing
                var l1 = top + across * -.55f; var r1 = top + across * .55f;
                var l2 = new Vector3(l1.x, top.y - 3.5f, l1.z) - across * .25f; var r2 = new Vector3(r1.x, top.y - 3.5f, r1.z) + across * .25f;
                wood.Beam(l1, r2, .1f, .1f);
                wood.Beam(r1, l2, .1f, .1f);
                wood.Beam(l1 + Vector3.down * .3f, r1 + Vector3.down * .3f, .14f, .14f);
            }
        }

        // the main line, broken into pieces round the junctions; each junction has both its sides
        float at = 230f;
        foreach (var j in Junctions)
        {
            Track(0, at, j.from);
            Track(j.correct, j.from, j.to);
            Track(-j.correct, j.from, j.wrongEnd);
            at = j.to;
        }
        Track(0, at, LastStop + 1.5f);
        Emit(rails, "Rails", iron);
        Emit(wood, "Sleepers and trestles", timber);

        // the gaps: bent rail ends sticking out over them
        var bent = new Bag();
        foreach (var x in Line_)
        {
            if (x.what != Thing.Gap) continue;
            int side = x.branch;
            foreach (float end in new[] { x.s - x.len / 2, x.s + x.len / 2 })
                foreach (int r in new[] { -1, 1 })
                {
                    float way = end < x.s ? 1 : -1;
                    var p = TrackPoint(end, side) + Vector3.Cross(Vector3.up, TrackDir(end, side)) * (r * Gauge / 2) + Vector3.up * -.05f;
                    var tip = p + TrackDir(end, side) * (way * .35f) + Vector3.down * .25f + Vector3.Cross(Vector3.up, TrackDir(end, side)) * (r * .08f);
                    bent.Beam(p, tip, .06f, .08f);
                }
        }
        // the wrong sides' ends: broken off over the drop, or into a cave-in
        var rubble = Paint("Cave-in rock", new Color(.45f, .4f, .38f), .12f);
        foreach (var j in Junctions)
        {
            int side = -j.correct;
            var end = TrackPoint(j.wrongEnd, side);
            foreach (int r in new[] { -1, 1 })
            {
                var p = end + Vector3.Cross(Vector3.up, TrackDir(j.wrongEnd, side)) * (r * Gauge / 2) + Vector3.up * -.05f;
                bent.Beam(p, p + TrackDir(j.wrongEnd, side) * .4f + Vector3.down * .5f, .06f, .08f);
            }
            if (j.correct == 1)
            {
                // a cave-in right across the line to the workshop
                var rng = new System.Random(4411);
                for (int i = 0; i < 16; i++)
                {
                    var p = TrackPoint(j.wrongEnd + 1f + (float)rng.NextDouble() * 2f, side, (float)rng.NextDouble() * 2.2f) + Vector3.Cross(Vector3.up, TrackDir(j.wrongEnd, side)) * ((float)rng.NextDouble() * 3f - 1.5f);
                    float sz = .6f + (float)rng.NextDouble() * 1.1f;
                    StageKit.Prim(PrimitiveType.Sphere, transform, "Cave-in", p, new Vector3(sz, sz * .8f, sz), rubble, Quaternion.Euler(rng.Next(0, 90), rng.Next(0, 90), 0));
                }
            }
            HangSign(j.wrongEnd - 3.5f, side, "DANGER!", new Color(.95f, .3f, .25f), new Color(.15f, .05f, .04f));
        }
        Emit(bent, "Broken rail ends", iron);

        // what's on the line
        var coalMat = Paint("Coal", new Color(.08f, .08f, .09f), .15f, .6f);
        var black = Paint("Beam black", new Color(.08f, .07f, .06f), .12f);
        var yellow = Paint("Beam yellow", new Color(.95f, .78f, .2f), .2f);
        foreach (var x in Line_)
        {
            int side = x.branch;
            switch (x.what)
            {
                case Thing.Coal:
                    var rng = new System.Random((int)(x.s * 10));
                    for (int i = 0; i < 14; i++)
                    {
                        float sz = .22f + (float)rng.NextDouble() * .28f;
                        var p = TrackPoint(x.s + ((float)rng.NextDouble() - .5f) * .9f, side, .05f + (float)rng.NextDouble() * .3f * (1 - i / 14f))
                            + Vector3.Cross(Vector3.up, TrackDir(x.s, side)) * (((float)rng.NextDouble() - .5f) * 1.1f);
                        StageKit.Prim(PrimitiveType.Sphere, transform, "Coal", p, new Vector3(sz, sz * .8f, sz), coalMat, Quaternion.Euler(rng.Next(0, 90), rng.Next(0, 90), 0));
                    }
                    break;
                case Thing.Beam:
                    var dir = TrackDir(x.s, side);
                    var mid = TrackPoint(x.s, side, 2.05f);
                    float w = HalfWidth(x.s) * 2 + 1.5f;
                    StageKit.Box(transform, "Low beam", mid, new Vector3(w, .3f, .32f), black, YawAt(x.s));
                    for (int i = -3; i <= 3; i += 2)
                        StageKit.Box(transform, "Beam stripe", mid + Right(x.s) * (i * .35f) - dir * .17f, new Vector3(.35f, .31f, .02f), yellow, YawAt(x.s));
                    break;
                case Thing.Chute:
                    BuildChute(x.s);
                    break;
            }
        }

        // signs, hanging from the roof
        var warn = new Color(.95f, .82f, .35f);
        var board = new Color(.2f, .12f, .06f);
        HangSign(248f, 0, "LOW BEAMS: DON'T JUMP UNDER THEM", warn, board);
        HangSign(271f, 0, "GAP! SPACE TO JUMP", warn, board);
        HangSign(284.5f, 0, "COAL ON THE LINE: JUMP IT", warn, board);
        HangSign(307.5f, 0, "COAL CHUTE: W / S, TIME IT", warn, board);
        HangSign(318.5f, 0, "POINTS AHEAD: A / D", warn, board);
        HangSign(Junctions[0].from + 4f, -1, "ICY MOUNTAIN", new Color(.75f, .95f, .55f), new Color(.1f, .2f, .08f));
        HangSign(Junctions[0].from + 4f, 1, "BRIDGE OUT", new Color(.95f, .3f, .25f), board);
        HangSign(428.5f, 0, "POINTS AHEAD: A / D", warn, board);
        HangSign(Junctions[1].from + 4f, -1, "TO SANTA'S WORKSHOP\n(CLOSED  - G.)", new Color(.95f, .6f, .5f), board);
        HangSign(Junctions[1].from + 4f, 1, "ICY MOUNTAIN", new Color(.75f, .95f, .55f), new Color(.1f, .2f, .08f));

        // the station: a buffer behind the cart and a bench
        var paint = Paint("Station paint", new Color(.55f, .16f, .14f));
        StageKit.Box(transform, "Buffer beam", At(231f, 0, .45f), new Vector3(1.6f, .3f, .3f), paint, YawAt(231), true);
        StageKit.Box(transform, "Buffer post", At(230.8f, -.6f, .3f), new Vector3(.2f, .6f, .2f), Paint("Sleeper timber", new Color(.4f, .27f, .16f), .12f), YawAt(231));
        StageKit.Box(transform, "Buffer post", At(230.8f, .6f, .3f), new Vector3(.2f, .6f, .2f), Paint("Sleeper timber", new Color(.4f, .27f, .16f), .12f), YawAt(231));
        HangSign(StationFrom + 3.5f, 0, "G.'S EXPRESS  ·  TO ICY MOUNTAIN", new Color(.75f, .95f, .55f), new Color(.1f, .2f, .08f));

        // the last stop: buffers, crates with the shard on them, G.'s board and the lift
        StageKit.Box(transform, "Buffer beam", At(LastStop + 1.6f, 0, .45f), new Vector3(1.6f, .3f, .3f), paint, YawAt(LastStop), true);
        var crate = Paint("Crate", new Color(.5f, .34f, .18f));
        var crateAt = At(535.5f, 1.2f, 0);
        StageKit.Box(transform, "Crate", crateAt + Vector3.up * .4f, new Vector3(.9f, .8f, .9f), crate, YawAt(535) + 8, true);
        StageKit.Box(transform, "Crate", crateAt + Vector3.up * 1.15f + Right(535) * .05f, new Vector3(.7f, .7f, .7f), crate, YawAt(535) - 6, true);
        shardMine = StarShard.Create(transform, "Star shard 8", crateAt + Vector3.up * 2.05f, puff);
        HangSign(530.5f, 0, "LAST STOP.\nNobody ever came to visit.   - G.", new Color(.75f, .95f, .55f), new Color(.1f, .2f, .08f));
        liftCage = GrinchLift.Create(transform, "Lift cage", At(LiftS, 0), YawAt(LiftS) + 180f, true, m =>
            m.name.StartsWith("Lift glow") ? Glowing("Lift lamp", new Color(1f, .8f, .45f), new Color(1.5f, 1f, .45f)) : Paint(m.name, m.GetColor("_BaseColor"), .12f)).transform;
        var shaft = Paint("Lift shaft", new Color(.03f, .03f, .04f), 0, -1, false);
        StageKit.Prim(PrimitiveType.Cylinder, transform, "Lift shaft", At(LiftS, 0, Height(LiftS) - .1f), new Vector3(2.4f, .05f, 2.4f), shaft, Quaternion.identity);
        var cable = Paint("Cable", new Color(.2f, .2f, .22f));
        StageKit.Box(liftCage, "Cable", At(LiftS, 0, 4.4f), new Vector3(.05f, 2.6f, .05f), cable);
        HangSign(LiftS - 2.2f, 0, "LIFT  ·  UP TO DAYLIGHT", new Color(.75f, .95f, .55f), new Color(.1f, .2f, .08f));

        BuildCart();
        BuildRideHud();
        rumble = gameObject.AddComponent<AudioSource>();
        rumble.clip = Seamless("Undertunnels/CartRumble", .9f);
        rumble.loop = true;
        rumble.spatialBlend = 0;
        rumble.volume = 0;
        clackClip = Louder("Undertunnels/RailClack", .7f);
        crashClip = Resources.Load<AudioClip>("Smoke/Blast");
    }

    private void HangSign(float s, int side, string text, Color ink, Color board)
    {
        var dir = TrackDir(s, side);
        float u = TrackU(s, side) + side * .4f; // (a pair of them hang clear of each other)
        var at = At(s, u, Mathf.Min(3.25f, Height(s) - .9f));
        var m = Paint("Sign board " + board, board, .25f);
        float width = Mathf.Clamp(Loc.T(text).Split('\n')[0].Length * .13f, 1.6f, 3.6f);
        if (text.Contains("\n")) width = 3.2f;
        var t = StageKit.Box(transform, "Hanging sign", at, new Vector3(width, .62f, .06f), m, 0);
        t.rotation = Quaternion.LookRotation(dir);
        var chain = Paint("Cable", new Color(.2f, .2f, .22f));
        foreach (float x in new[] { -width * .4f, width * .4f })
        {
            var c = StageKit.Box(transform, "Sign chain", at + t.right * x + Vector3.up * 1.2f, new Vector3(.03f, 2f, .03f), chain, 0);
            c.rotation = t.rotation;
        }
        int longest = 0;
        foreach (var l in Loc.T(text).Split('\n')) longest = Mathf.Max(longest, l.Length);
        int lines = text.Split('\n').Length;
        int size = Mathf.Clamp(Mathf.FloorToInt((width - .2f) * 200f / (longest * .56f)), 18, lines > 1 ? 44 : 64);
        StageKit.Sign(transform, font, text, at - dir * .04f, -dir, width - .1f, .58f, size, ink);
    }

    private void BuildChute(float s)
    {
        var timber = Paint("Chute timber", new Color(.38f, .25f, .14f), .12f);
        var dir = Forward(s);
        var right = Right(s);
        // from up the left wall, down to just over the line
        var top = WallPoint(s, -1, Height(s) - .8f, out var inward) + inward * .2f;
        var mouth = At(s, -.2f, 2.6f);
        var chute = StageKit.Box(transform, "Coal chute", (top + mouth) / 2, new Vector3(1.1f, .5f, (mouth - top).magnitude), timber, 0);
        chute.rotation = Quaternion.LookRotation(mouth - top, Vector3.up);
        StageKit.Box(transform, "Chute lip", mouth, new Vector3(1.2f, .15f, .3f), timber, YawAt(s));
        var ps = new GameObject("Chute coal").AddComponent<ParticleSystem>();
        ps.transform.SetParent(transform, false);
        ps.transform.position = mouth + Vector3.down * .2f;
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = .7f;
        main.startSpeed = new ParticleSystem.MinMaxCurve(.5f, 1.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(.12f, .3f);
        main.startColor = new Color(.06f, .06f, .07f, 1);
        main.gravityModifier = 2.2f;
        main.maxParticles = 300;
        var emission = ps.emission;
        emission.rateOverTime = 0;
        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(1f, .1f, .5f);
        var pr = ps.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = puff;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        // a heap that lands on the line while it pours
        var lumps = new GameObject("Chute heap").transform;
        lumps.SetParent(transform, false);
        var coal = Paint("Coal", new Color(.08f, .08f, .09f), .15f, .6f);
        for (int i = 0; i < 10; i++)
            StageKit.Part(PrimitiveType.Sphere, lumps, "Coal", new Vector3(Random.Range(-.6f, .6f), Random.Range(.05f, .4f), Random.Range(-.5f, .5f)), Vector3.one * Random.Range(.25f, .45f), coal);
        lumps.SetPositionAndRotation(At(s, 0), Quaternion.Euler(0, YawAt(s), 0));
        lumps.gameObject.SetActive(false);
        var rattle = ps.gameObject.AddComponent<AudioSource>(); // (not on the heap: that's switched off until it lands)
        rattle.clip = Resources.Load<AudioClip>("Smoke/Roll");
        rattle.spatialBlend = 1;
        rattle.minDistance = 4;
        rattle.maxDistance = 30;
        rattle.rolloffMode = AudioRolloffMode.Linear;
        rattle.playOnAwake = false;
        chutes.Add((s, ps, lumps, rattle));
    }

    private static float ChuteClock(float s) => (Time.time + s * .37f) % ChutePeriod;
    private static bool Dumping(float s) => ChuteClock(s) > ChutePeriod - ChuteDump;

    private void BuildCart()
    {
        var body = Paint("Cart iron", new Color(.48f, .16f, .12f), .2f, .4f);
        var rim = Paint("Cart rim", new Color(.25f, .22f, .22f), .2f, .5f);
        var hollow = Paint("Cart inside", new Color(.08f, .06f, .06f), .1f);
        var wheel = Paint("Cart wheel", new Color(.18f, .17f, .17f), .2f, .5f);
        cart = new GameObject("G.'s Express cart").transform;
        cart.SetParent(transform, false);
        StageKit.Part(PrimitiveType.Cube, cart, "Bed", new Vector3(0, .32f, 0), new Vector3(1.2f, .12f, 1.6f), body);
        StageKit.Part(PrimitiveType.Cube, cart, "Side", new Vector3(-.62f, .65f, 0), new Vector3(.08f, .7f, 1.65f), body, new Vector3(0, 0, -6));
        StageKit.Part(PrimitiveType.Cube, cart, "Side", new Vector3(.62f, .65f, 0), new Vector3(.08f, .7f, 1.65f), body, new Vector3(0, 0, 6));
        StageKit.Part(PrimitiveType.Cube, cart, "End", new Vector3(0, .65f, .82f), new Vector3(1.3f, .7f, .08f), body, new Vector3(6, 0, 0));
        StageKit.Part(PrimitiveType.Cube, cart, "End", new Vector3(0, .65f, -.82f), new Vector3(1.3f, .7f, .08f), body, new Vector3(-6, 0, 0));
        StageKit.Part(PrimitiveType.Cube, cart, "Inside", new Vector3(0, .39f, 0), new Vector3(1.12f, .02f, 1.52f), hollow);
        StageKit.Part(PrimitiveType.Cube, cart, "Rim", new Vector3(-.66f, 1.01f, 0), new Vector3(.1f, .06f, 1.72f), rim);
        StageKit.Part(PrimitiveType.Cube, cart, "Rim", new Vector3(.66f, 1.01f, 0), new Vector3(.1f, .06f, 1.72f), rim);
        StageKit.Part(PrimitiveType.Cube, cart, "Rim", new Vector3(0, 1.01f, .86f), new Vector3(1.4f, .06f, .1f), rim);
        StageKit.Part(PrimitiveType.Cube, cart, "Rim", new Vector3(0, 1.01f, -.86f), new Vector3(1.4f, .06f, .1f), rim);
        foreach (float x in new[] { -.46f, .46f })
            foreach (float z in new[] { -.52f, .52f })
                StageKit.Part(PrimitiveType.Cylinder, cart, "Wheel", new Vector3(x, .19f, z), new Vector3(.38f, .05f, .38f), wheel, new Vector3(0, 0, 90));
        StageKit.Sign(cart, font, "G.", cart.TransformPoint(new Vector3(0, .65f, -.87f)), Vector3.back, .5f, .4f, 50, new Color(.75f, .95f, .55f));
        // the lamp on the front, lighting the line ahead
        var lampBox = StageKit.Part(PrimitiveType.Cube, cart, "Lamp", new Vector3(0, .72f, .9f), new Vector3(.2f, .16f, .08f), Glowing("Cart lamp", new Color(1f, .85f, .55f), new Color(1.8f, 1.3f, .6f)));
        lampBox.name = "Lamp";
        headlamp = new GameObject("Headlamp").AddComponent<Light>();
        headlamp.transform.SetParent(cart, false);
        headlamp.transform.localPosition = new Vector3(0, .9f, 1.0f);
        headlamp.transform.localRotation = Quaternion.Euler(6, 0, 0);
        headlamp.type = LightType.Spot;
        headlamp.spotAngle = 55;
        headlamp.range = 22;
        headlamp.intensity = 4.5f;
        headlamp.color = new Color(1f, .88f, .65f);
        headlamp.shadows = LightShadows.None;
        var glow = new GameObject("Cart glow").AddComponent<Light>();
        glow.transform.SetParent(cart, false);
        glow.transform.localPosition = new Vector3(0, 1.6f, .2f);
        glow.type = LightType.Point;
        glow.range = 4.5f;
        glow.intensity = 1.8f;
        glow.color = new Color(1f, .8f, .55f);
        glow.shadows = LightShadows.None;
        var solid = new GameObject("Cart (solid)").AddComponent<BoxCollider>();
        solid.transform.SetParent(cart, false);
        solid.center = new Vector3(0, .55f, 0);
        solid.size = new Vector3(1.35f, 1.1f, 1.75f);
    }

    private void BuildRideHud()
    {
        var canvas = StageKit.Overlay(transform, "Ride HUD", 24);
        canvas.GetComponent<GraphicRaycaster>().enabled = false;
        var rt = StageKit.Rect(canvas.transform, "Ride", new Vector2(.5f, 0), new Vector2(0, 40), new Vector2(900, 110));
        rideHud = rt.gameObject.AddComponent<CanvasGroup>();
        rideHud.alpha = 0;
        rideHud.blocksRaycasts = false;
        pointsText = StageKit.Label(rt, font, "", 34, StageKit.Gold, TextAnchor.MiddleCenter, new Vector2(.5f, 1), new Vector2(0, -6), new Vector2(880, 50));
        StageKit.Outlined(pointsText);
        StageKit.Fill(rt, "Back", new Vector2(.5f, 0), new Vector2(0, 0), new Vector2(760, 40), StageKit.Ink);
        rideHint = StageKit.Label(rt, font, "SPACE jump   ·   W / S faster / slower   ·   A / D points", 20, StageKit.Cream, TextAnchor.MiddleCenter, new Vector2(.5f, 0), new Vector2(0, 0), new Vector2(740, 40));
    }

    private void ResetCart()
    {
        rideS = CartHome;
        rideV = 0;
        hop = hopV = 0;
        foreach (var j in Junctions) { j.points = -1; j.taken = 0; }
        PlaceCart(CartHome, 0, 0);
    }

    private void PlaceCart(float s, int side, float lift)
    {
        var dir = TrackDir(s, side);
        float roll = 0;
        if (riding)
        {
            float turn = Mathf.DeltaAngle(YawAt(s - 1), YawAt(s + 1)) / 2f;
            roll = -turn * rideV * .9f;
        }
        cart.SetPositionAndRotation(TrackPoint(s, side, lift + RailTop - .01f), Quaternion.LookRotation(dir) * Quaternion.Euler(0, 0, Mathf.Clamp(roll, -10, 10)));
    }

    private void RestoreMine()
    {
        if (riding) { riding = false; walker.Roll = 0; }
        crashing = false;
        rideHud.alpha = 0;
        rumble.Stop();
        ResetCart();
        shardMine.Restore(GameProgress.Has(Milestone.EighthShard));
        liftCage.position = At(LiftS, 0);
        headlamp.enabled = false;
    }

    // ---------- every frame ----------

    private void AnimateMine()
    {
        if (cart == null) return;
        bool near = walker != null && PlayerInside && (riding || Along(walker.transform.position, out _, out _) > RideFrom - 25);
        foreach (var (s, coal, lumps, rattle) in chutes)
        {
            float t = ChuteClock(s);
            bool dumping = t > ChutePeriod - ChuteDump;
            var em = coal.emission;
            em.rateOverTime = dumping && near ? 140 : 0;
            if (dumping && near && !coal.isPlaying) coal.Play();
            if (rattle.isPlaying && !dumping && t < ChutePeriod - ChuteDump - .1f) rattle.Stop();
            lumps.gameObject.SetActive(dumping && t > ChutePeriod - ChuteDump + .15f);
            if (near && t > ChutePeriod - ChuteDump - .1f && t < ChutePeriod - ChuteDump && !rattle.isPlaying) { rattle.volume = .6f * WorkshopTitleMenu.SfxVolume; rattle.Play(); }
        }
    }

    private void StationUpdate(Vector3 p, float s, float u)
    {
        if (s < StationFrom) { tutorial?.OfferMarker(At(StationFrom + 4, 0, 1.6f), "Onwards"); return; }
        if (!GameProgress.Has(Milestone.StationReached) && s > StationFrom + 2.5f)
        {
            GameProgress.Reach(Milestone.StationReached, SpawnAt(231f), YawAt(231f));
            caption.Show("G.'S EXPRESS", "G.'s old mine cart, still on its rails. There's a note on the wall.", 4.5f);
        }
        if (NoteUpdate(s, u)) return;
        var d = cart.position - p;
        d.y = 0;
        tutorial?.OfferMarker(cart.position + Vector3.up * 1.6f, "G.'s Express");
        if (d.magnitude < 2.3f)
        {
            tutorial?.OfferPrompt("Climb into G.'s Express");
            if (Keyboard.current?.eKey.wasPressedThisFrame == true) scene = StartCoroutine(Board());
        }
    }

    private IEnumerator Board()
    {
        Busy = true;
        walker.enabled = false;
        caption.Hide();
        var from = walker.transform.position;
        var rot = walker.transform.rotation;
        var to = cart.position + Vector3.up * .38f;
        var face = Quaternion.LookRotation(TrackDir(CartHome, 0));
        float pitch = walker.Pitch;
        PlayClip("Wood/Land/WoodLand1", .6f);
        for (float t = 0; t < 1; t += Time.deltaTime / .55f)
        {
            float e = Mathf.SmoothStep(0, 1, t);
            walker.Place(Vector3.Lerp(from, to, e) + Vector3.up * Mathf.Sin(e * Mathf.PI) * .5f, Quaternion.Slerp(rot, face, e), Mathf.Lerp(pitch, 5f, e));
            yield return null;
        }
        riding = true;
        crashing = false;
        rideS = CartHome;
        rideV = 1.5f;
        hop = hopV = 0;
        lookYaw = 0;
        lookPitch = 5;
        clackLeft = 1;
        foreach (var j in Junctions) { j.points = -1; j.taken = 0; }
        rumble.volume = 0;
        rumble.Play();
        headlamp.enabled = true;
        Busy = false;
        scene = null;
    }

    private void RideUpdate()
    {
        if (crashing) return;
        float dt = Time.deltaTime;
        var keys = Keyboard.current;
        // look about
        var delta = Mouse.current?.delta.ReadValue() ?? Vector2.zero;
        lookYaw = Mathf.Clamp(lookYaw + delta.x * .1f, -115f, 115f);
        lookPitch = Mathf.Clamp(lookPitch - delta.y * .1f, -60f, 65f);
        // the points for the next junction ahead
        Junction next = null;
        foreach (var j in Junctions) if (j.taken == 0 && j.from > rideS - .5f) { next = j; break; }
        if (next != null && keys != null)
        {
            if (keys.aKey.wasPressedThisFrame && next.points != -1) { next.points = -1; PlayClip("Gate/PadlockUnlock", .5f, 1.3f); }
            if (keys.dKey.wasPressedThisFrame && next.points != 1) { next.points = 1; PlayClip("Gate/PadlockUnlock", .5f, 1.3f); }
        }
        foreach (var j in Junctions) if (j.taken == 0 && rideS >= j.from) j.taken = j.points;
        int side = SideAt(rideS);

        // speed
        bool fast = keys != null && keys.wKey.isPressed, slow = keys != null && keys.sKey.isPressed;
        float target = fast ? FastSpeed : slow ? SlowSpeed : RideSpeed;
        float slope = FloorY(rideS + .5f) - FloorY(rideS - .5f);
        rideV += (target - rideV) * Mathf.Clamp01(dt * (slow ? 2.2f : 1.1f));
        rideV -= 9.8f * slope * dt * .55f;
        if (rideS > LastStop - 14f) rideV = Mathf.Min(rideV, Mathf.Sqrt(2f * 2.6f * Mathf.Max(0, LastStop - rideS)) + .15f);
        rideV = Mathf.Clamp(rideV, rideS > LastStop - 14f ? 0 : 2.5f, 13.5f);
        float before = rideS;
        rideS += rideV * dt;

        // hopping
        if (keys != null && keys.spaceKey.wasPressedThisFrame && hop <= 0 && hopV <= 0)
        {
            hopV = 5.4f;
            PlayClip("Wood/Jump/WoodJump1", .5f, .8f);
        }
        if (hop > 0 || hopV > 0)
        {
            hopV -= 16f * dt;
            hop += hopV * dt;
            if (hop <= 0)
            {
                hop = 0;
                hopV = 0;
                PlayClip(clackClip, .9f, .7f);
                PlayClip("Wood/Land/WoodLand1", .5f, .7f);
            }
        }

        // the sounds of the line
        clackLeft -= rideS - before;
        if (clackLeft <= 0 && hop <= 0) { clackLeft += 2.4f; PlayClip(clackClip, .35f + rideV * .03f, Random.Range(.9f, 1.1f)); }
        rumble.volume = (hop > 0 ? .25f : .55f) * Mathf.Clamp01(rideV / 8f) * WorkshopTitleMenu.SfxVolume;
        rumble.pitch = .75f + rideV * .04f;

        // place the cart, and you in it
        PlaceCart(rideS, side, hop);
        var face = Quaternion.LookRotation(Vector3.ProjectOnPlane(TrackDir(rideS, side), Vector3.up));
        float cartPitch = -Mathf.Atan2(slope, 1f) * Mathf.Rad2Deg;
        walker.Roll = Mathf.Lerp(walker.Roll, cart.eulerAngles.z > 180 ? cart.eulerAngles.z - 360 : cart.eulerAngles.z, dt * 6f);
        walker.Place(cart.position + Vector3.up * .38f + Random.insideUnitSphere * .006f * rideV * (hop > 0 ? 0 : 1),
            face * Quaternion.Euler(0, lookYaw, 0), lookPitch + cartPitch);

        // the HUD
        rideHud.alpha = Mathf.MoveTowards(rideHud.alpha, rideS < LastStop - 2 ? 1 : 0, dt * 3f);
        if (next != null && next.from - rideS < 48f)
            pointsText.text = Loc.T(next.points < 0 ? "POINTS:  <<  LEFT" : "POINTS:  RIGHT  >>");
        else pointsText.text = "";

        // trouble
        if (hop <= 0 && InGap(rideS, side, .25f)) { scene = StartCoroutine(Crash("CRASH!", "The rails just... stopped. Down into the dark you went.", true)); return; }
        foreach (var x in Line_)
        {
            if (!OnBranch(x.s, x.branch, side)) continue;
            if (x.what == Thing.Coal && Mathf.Abs(rideS - x.s) < .6f && hop < .45f) { scene = StartCoroutine(Crash("CRUNCH!", "Straight into a heap of G.'s coal.", false)); return; }
            if (x.what == Thing.Beam && Mathf.Abs(rideS - x.s) < .5f && hop > .3f) { scene = StartCoroutine(Crash("BONK!", "Head first into the beam. Don't jump under them!", false)); return; }
            if (x.what == Thing.Chute && Mathf.Abs(rideS - x.s) < 1.1f && Dumping(x.s)) { scene = StartCoroutine(Crash("BURIED!", "A whole chute of coal, right on top of you.", false)); return; }
        }
        foreach (var j in Junctions)
            if (j.taken == -j.correct && rideS > j.wrongEnd - .2f) { scene = StartCoroutine(Crash("CRASH!", j.wrongWhy, j.correct == -1)); return; }
        if (rideS >= LastStop - .05f && rideV < .4f) scene = StartCoroutine(Arrive());
    }

    private IEnumerator Crash(string heading, string why, bool fall)
    {
        crashing = true;
        Busy = true;
        rumble.Stop();
        PlayClip(crashClip, .9f);
        PlayClip("Cave/Smash/Smash2", .7f);
        int side = SideAt(rideS);
        var p0 = cart.position;
        float pitch = walker.Pitch;
        if (fall)
        {
            PlayClip("Cave/Fall", .8f);
            for (float t = 0; t < .9f; t += Time.deltaTime)
            {
                rideS += rideV * Time.deltaTime * .6f;
                var p = TrackPoint(rideS, side) + Vector3.down * (8f * t * t);
                cart.position = p;
                cart.rotation *= Quaternion.Euler(Time.deltaTime * 80f, 0, Time.deltaTime * 30f);
                walker.Place(p + Vector3.up * .4f, walker.transform.rotation, Mathf.Lerp(pitch, 50f, t));
                yield return null;
            }
        }
        else
        {
            for (float t = 0; t < .5f; t += Time.deltaTime)
            {
                walker.Roll = Mathf.Sin(t * 60f) * 8f * (1 - t * 2);
                walker.Place(p0 + Vector3.up * .38f + Random.insideUnitSphere * .05f, walker.transform.rotation, pitch + Mathf.Sin(t * 50f) * 6f);
                yield return null;
            }
        }
        walker.Roll = 0;
        yield return wipe.Run(heading, why, default, null, () =>
        {
            riding = false;
            crashing = false;
            rideHud.alpha = 0;
            headlamp.enabled = false;
            ResetCart();
            var at = Spawn(Milestone.StationReached);
            walker.Place(at, Quaternion.Euler(0, YawAt(231f), 0), 0);
        });
        caption.Show("BACK AT THE STATION", "G.'s Express is waiting. Try again!", 2.5f);
        walker.enabled = true;
        Busy = false;
        scene = null;
    }

    private IEnumerator Arrive()
    {
        Busy = true;
        crashing = true;
        rumble.Stop();
        PlayClip(clackClip, .9f, .6f);
        PlayClip("Wood/Land/WoodLand1", .8f, .6f);
        var from = walker.transform.position;
        var to = SpawnAt(LastStop + .4f, -1.6f);
        var rot = walker.transform.rotation;
        var face = Quaternion.Euler(0, YawAt(LastStop), 0);
        float pitch = walker.Pitch;
        for (float t = 0; t < 1; t += Time.deltaTime / .6f)
        {
            float e = Mathf.SmoothStep(0, 1, t);
            walker.Roll = Mathf.Lerp(walker.Roll, 0, e);
            walker.Place(Vector3.Lerp(from, to, e) + Vector3.up * Mathf.Sin(e * Mathf.PI) * .5f, Quaternion.Slerp(rot, face, e), Mathf.Lerp(pitch, 0, e));
            yield return null;
        }
        walker.Roll = 0;
        riding = false;
        crashing = false;
        rideHud.alpha = 0;
        headlamp.enabled = false;
        tutorial?.RefreshObjective();
        caption.Show("THE LAST STOP", "The end of G.'s line, right under Icy Mountain. Something's glowing on those crates...", 4.5f);
        walker.enabled = true;
        Busy = false;
        scene = null;
    }

    // ---------- the last stop ----------

    private void TerminusUpdate(Vector3 p, float s, float u)
    {
        if (!GameProgress.Has(Milestone.EighthShard))
        {
            ThiefUpdate(p, s);
            return;
        }
        tutorial?.OfferMarker(At(LiftS, 0, 1.6f), "Lift");
        if (s > LiftS - 1.6f && Mathf.Abs(u) < 1.2f)
        {
            tutorial?.OfferPrompt("Ride the lift up to daylight");
            if (Keyboard.current?.eKey.wasPressedThisFrame == true) scene = StartCoroutine(Rise());
        }
    }

    private IEnumerator Rise()
    {
        Busy = true;
        walker.enabled = false;
        caption.Hide();
        PlayClip("Gate/PadlockUnlock", .8f, .8f);
        var from = walker.transform.position;
        var spot = At(LiftS, 0, .12f);
        var face = Quaternion.Euler(0, YawAt(LiftS) + 180f, 0);
        var rot = walker.transform.rotation;
        float pitch = walker.Pitch;
        for (float t = 0; t < 1; t += Time.deltaTime / .7f)
        {
            float e = Mathf.SmoothStep(0, 1, t);
            walker.Place(Vector3.Lerp(from, spot, e), Quaternion.Slerp(rot, face, e), Mathf.Lerp(pitch, -10f, e));
            yield return null;
        }
        PlayClip("Smoke/Roll", .8f, .7f);
        rumble.volume = .4f * WorkshopTitleMenu.SfxVolume;
        rumble.pitch = .6f;
        rumble.Play();
        var cage0 = liftCage.position;
        bool done = false;
        StartCoroutine(Lifting(cage0, spot, face, () => done));
        yield return new WaitForSeconds(1.6f);
        yield return wipe.Run("UP AND UP...", "The old lift rattles up through the roots of the mountain, towards daylight.", default, null, () =>
        {
            done = true;
            rumble.Stop();
            liftCage.position = cage0;
            walker.Place(YardSpawn, Quaternion.Euler(0, 180f, 0), 0);
            yardLift.RunOut();
        }, .45f, 1.6f, .6f);
        GameProgress.Reach(Milestone.MountainReached, YardSpawn, 180f);
        // and there it is: the mountain, and G.'s cave glowing green up on it
        float pitch0 = walker.Pitch;
        var me = walker.transform.position;
        var toCave = Quaternion.LookRotation(new Vector3(IcyMountain.X - me.x, 0, IcyMountain.CaveZ - me.z));
        for (float t = 0; t < 1; t += Time.deltaTime / 1.6f)
        {
            float e = Mathf.SmoothStep(0, 1, t);
            walker.Place(me, Quaternion.Slerp(walker.transform.rotation, toCave, e), Mathf.Lerp(pitch0, -17f, e));
            yield return null;
        }
        caption.Show("ICY MOUNTAIN", "Daylight! Eight shards of twelve... and up there, glowing green: G.'s cave.", 5f);
        yield return new WaitForSeconds(2.2f);
        walker.enabled = true;
        Busy = false;
        scene = null;
    }

    private IEnumerator Lifting(Vector3 cage0, Vector3 spot, Quaternion face, System.Func<bool> done)
    {
        for (float t = 0; !done(); t += Time.deltaTime)
        {
            float up = Mathf.Min(t * 1.6f, 3f);
            liftCage.position = cage0 + Vector3.up * up;
            walker.Place(spot + Vector3.up * up + Random.insideUnitSphere * .01f, face, -10f + Mathf.Sin(t * 3f) * 2f);
            yield return null;
        }
    }
}
