using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Past the fallen logs the trail squeezes through a rocky pass, where the first star shard blocks the
// way, and comes out on a frozen lake. The ice is only strong along the route the Grinch walked (his
// green footprints show it); step anywhere else and it cracks, and three stretches of his route are open
// water you have to jump. Falling in sends you back to the shore; the broken ice doesn't stay broken.
// Geometry comes from ArtSource/FrozenLake.blend ("Frozen Lake" in the scene).
internal sealed class FrozenLakeStage : MonoBehaviour
{
    public static bool Busy { get; private set; } // true while you're going under

    private static readonly Vector3 ShardSpot = new(-87.5f, 0, -6f);
    private static readonly Vector3 LakeStart = new(-89.9f, 0, -6f);
    private static readonly Vector3 FarShore = new(-129.5f, 0, -6f);
    private const float Yaw = -90f;            // facing west, across the lake
    private const float CrossedX = -127.6f;
    private const float IceTop = 0f;
    private const float SafeHalfWidth = .9f;   // how far from G.'s route the ice still holds
    private const float FootSpacing = .8f;
    private const float PickupRange = 1.05f;
    private static readonly Color Underwater = new(.03f, .11f, .19f, 1f);
    private static readonly Color Gold = new(1f, .8f, .45f);

    private WorkshopWalker walker;
    private Camera eyes;
    private Font font;
    private ScreenWipe wipe;
    private AudioSource voice;
    private AudioClip iceBreak, splash, shardClip;
    private Collider ice;
    private readonly List<Vector3> route = new();
    private Material puff;
    private ParticleSystem splashFx;
    private GameObject brokenIcePrefab, broken;
    private Transform shard;
    private Light shardLight;
    private ParticleSystem shardSparkle;
    private BoxCollider barrier;
    private Vector3 shardHome;
    private bool shardTaken;
    private Coroutine shardShow;

    public static FrozenLakeStage Begin(WorkshopWalker walker, Camera eyes, Font font)
    {
        var root = GameObject.Find("Frozen Lake");
        if (root == null) return null;
        var stage = new GameObject("Frozen Lake Logic").AddComponent<FrozenLakeStage>();
        stage.walker = walker;
        stage.eyes = eyes;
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
        iceBreak = Resources.Load<AudioClip>("Trail/IceBreak");
        splash = Resources.Load<AudioClip>("Trail/Splash");
        shardClip = Resources.Load<AudioClip>("Gate/KeyRestored");
        puff = Resources.Load<Material>("Materials/PowderPuff");
        brokenIcePrefab = Resources.Load<GameObject>("Props/BrokenIce");

        Transform note = null;
        var routeMarkers = new List<Transform>();
        foreach (Transform child in root)
        {
            string n = child.name;
            if (n.StartsWith("Lake | Wall"))
            {
                AddWallBoxes(child);
                if (child.TryGetComponent<Renderer>(out var r)) r.enabled = false;
            }
            else if (n == "Lake | Basin") child.gameObject.AddComponent<MeshCollider>();
            else if (n.StartsWith("Lake | Pass rock") && !n.Contains("snow")) AddRockBlock(child);
            else if (n == "Lake | Ice") ice = child.gameObject.AddComponent<MeshCollider>();
            else if (n.StartsWith("Lake | Route")) routeMarkers.Add(child);
            else if (n == "Lake | Grinch note") note = child;
        }
        routeMarkers.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
        foreach (var m in routeMarkers) route.Add(m.position);
        Physics.SyncTransforms();

        LayFootprints();
        if (note != null) AddNoteText(note);
        BuildShard();
        splashFx = MakeSplash();
        wipe = ScreenWipe.Create(transform, font);
        Restore();
    }

    // Each invisible wall in the model is a tall ribbon along a fence line or the shore. A thin mesh
    // collider only blocks the character from one side, so the ribbon is rebuilt as solid box segments.
    private void AddWallBoxes(Transform wall)
    {
        var mesh = wall.GetComponent<MeshFilter>().sharedMesh;
        if (mesh == null || !mesh.isReadable) { wall.gameObject.AddComponent<MeshCollider>(); return; }
        var verts = mesh.vertices;
        var tris = mesh.triangles;
        var done = new HashSet<(int, int, int, int)>();
        for (int i = 0; i < tris.Length; i += 3)
        {
            // A ribbon triangle spans two ground positions (a bottom and a top vertex share each one).
            Vector3 a = wall.TransformPoint(verts[tris[i]]), b = a;
            float low = a.y, high = a.y;
            bool spans = false;
            for (int j = 1; j < 3; j++)
            {
                var p = wall.TransformPoint(verts[tris[i + j]]);
                low = Mathf.Min(low, p.y);
                high = Mathf.Max(high, p.y);
                if (!spans && Flat(p - a).sqrMagnitude > .0004f) { b = p; spans = true; }
            }
            if (!spans) continue;
            (int, int) ka = (Mathf.RoundToInt(a.x * 50), Mathf.RoundToInt(a.z * 50)), kb = (Mathf.RoundToInt(b.x * 50), Mathf.RoundToInt(b.z * 50));
            var key = ka.CompareTo(kb) < 0 ? (ka.Item1, ka.Item2, kb.Item1, kb.Item2) : (kb.Item1, kb.Item2, ka.Item1, ka.Item2);
            if (!done.Add(key)) continue;

            var along = Flat(b - a);
            var box = new GameObject(wall.name + " block").AddComponent<BoxCollider>();
            box.transform.SetParent(transform, false);
            box.transform.SetPositionAndRotation(new Vector3((a.x + b.x) / 2, (low + high) / 2, (a.z + b.z) / 2), Quaternion.LookRotation(along));
            box.size = new Vector3(.4f, high - low, along.magnitude + .4f); // overlapping ends leave no gaps at the corners
        }
    }

    // The pass rocks are solid, sheer blocks for collision (as tall as the trail walls), so there's no
    // scrambling up their gentle slopes and over the fence line.
    private void AddRockBlock(Transform rock)
    {
        var b = rock.GetComponent<Renderer>().bounds;
        var block = new GameObject(rock.name + " block").AddComponent<BoxCollider>();
        block.transform.SetParent(transform, false);
        block.transform.position = new Vector3(b.center.x, b.min.y + 2.5f, b.center.z);
        block.size = new Vector3(b.size.x, 7f, b.size.z);
    }

    private static float Ground(Vector3 p)
    {
        return Physics.Raycast(new Vector3(p.x, 20, p.z), Vector3.down, out var hit, 40, ~0, QueryTriggerInteraction.Ignore)
            ? hit.point.y : p.y;
    }

    private static Vector3 Grounded(Vector3 p) => new(p.x, Ground(p) + .05f, p.z);

    // Is there solid footing (ice or snow, not open water) right under this point?
    private static bool Solid(Vector3 p, out float y)
    {
        y = 0;
        if (!Physics.Raycast(new Vector3(p.x, 3, p.z), Vector3.down, out var hit, 6, ~0, QueryTriggerInteraction.Ignore)) return false;
        y = hit.point.y;
        return y > IceTop - .06f;
    }

    // G.'s green prints along his route, left-right-left, skipping the stretches he jumped.
    private void LayFootprints()
    {
        if (route.Count < 2) return;
        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var tris = new List<int>();
        float total = 0;
        for (int i = 0; i < route.Count - 1; i++) total += Flat(route[i + 1] - route[i]).magnitude;
        int step = 0;
        for (float s = .5f; s < total - .3f; s += FootSpacing, step++)
        {
            var (p, d) = Along(s);
            var right = Vector3.Cross(Vector3.up, d);
            float side = step % 2 == 0 ? -1 : 1;
            var c = p + right * side * .17f;
            var toe = Quaternion.AngleAxis(side * 7f, Vector3.up) * d; // a little toe-out
            if (!Solid(c, out float y) || !Solid(c + toe * .26f, out _) || !Solid(c - toe * .26f, out _)) continue;
            var r = Vector3.Cross(Vector3.up, toe);
            c.y = y + .012f;
            int b = verts.Count;
            verts.Add(c - toe * .27f - r * .13f); uvs.Add(new Vector2(0, 0));
            verts.Add(c + toe * .27f - r * .13f); uvs.Add(new Vector2(0, 1));
            verts.Add(c + toe * .27f + r * .13f); uvs.Add(new Vector2(1, 1));
            verts.Add(c - toe * .27f + r * .13f); uvs.Add(new Vector2(1, 0));
            tris.AddRange(new[] { b, b + 1, b + 2, b, b + 2, b + 3 });
        }
        var mesh = new Mesh { name = "Grinch footprints" };
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        var go = new GameObject("Grinch footprints");
        go.transform.SetParent(transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = Resources.Load<Material>("Materials/GrinchFootprint");
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
    }

    private static Vector3 Flat(Vector3 v) => new(v.x, 0, v.z);

    // Point and walking direction at distance s along the route.
    private (Vector3, Vector3) Along(float s)
    {
        for (int i = 0; i < route.Count - 1; i++)
        {
            var seg = Flat(route[i + 1] - route[i]);
            float len = seg.magnitude;
            if (s <= len || i == route.Count - 2) return (route[i] + seg * Mathf.Clamp01(s / len), seg / len);
            s -= len;
        }
        return (route[^1], Vector3.forward);
    }

    private float DistanceToRoute(Vector3 p)
    {
        float best = float.MaxValue;
        var q = new Vector2(p.x, p.z);
        for (int i = 0; i < route.Count - 1; i++)
        {
            var a = new Vector2(route[i].x, route[i].z);
            var ab = new Vector2(route[i + 1].x, route[i + 1].z) - a;
            float t = Mathf.Clamp01(Vector2.Dot(q - a, ab) / ab.sqrMagnitude);
            best = Mathf.Min(best, (a + ab * t - q).magnitude);
        }
        return best;
    }

    // The note G. nailed to a stake at the water's edge.
    private void AddNoteText(Transform paper)
    {
        // Where the paper hangs (from FrozenLake.blend), used if the mesh can't be read.
        Vector3 center = new(-90.6f, 1.30f, -4.25f), normal = new Vector3(.849f, 0, -.529f).normalized, up = Vector3.up;
        float width = .95f, height = .72f;
        var mesh = paper.GetComponent<MeshFilter>().sharedMesh;
        if (mesh != null && mesh.isReadable && mesh.vertexCount >= 4)
        {
            var corners = new List<Vector3>();
            foreach (var v in mesh.vertices) corners.Add(paper.TransformPoint(v));
            corners.Sort((a, b) => a.y.CompareTo(b.y));
            Vector3 bottom = (corners[0] + corners[1]) / 2, top = (corners[^2] + corners[^1]) / 2;
            up = (top - bottom).normalized;
            normal = paper.TransformDirection(mesh.normals[0]).normalized;
            center = (bottom + top) / 2;
            width = Vector3.Distance(corners[^2], corners[^1]);
            height = Vector3.Distance(bottom, top);
        }

        var canvasGo = new GameObject("Grinch note text", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        var rect = (RectTransform)canvasGo.transform;
        rect.SetParent(paper, true);
        rect.SetPositionAndRotation(center + normal * .004f, Quaternion.LookRotation(-normal, up)); // a UI canvas faces -forward
        rect.localScale = Vector3.one * .001f / paper.lossyScale.x;
        rect.sizeDelta = new Vector2(width, height) * 1000f;
        canvasGo.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        canvasGo.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 3;

        var hand = GrinchHandwriting.Font(font);
        var rng = new System.Random(1224);
        GrinchHandwriting.Line(rect, hand, "Good luck getting across, slowpoke!", 0, 54, 0, rng);
        GrinchHandwriting.Line(rect, hand, "Only I know where the ice is strong", 95, 46, -10, rng);
        GrinchHandwriting.Line(rect, hand, "enough to hold. And don't you DARE", 162, 46, 6, rng);
        GrinchHandwriting.Line(rect, hand, "follow my big green footprints!", 229, 46, -4, rng);
        GrinchHandwriting.Line(rect, hand, "One wrong step... CRACK! SPLASH!", 315, 52, 8, rng);
        GrinchHandwriting.Line(rect, hand, "Enjoy your swim. Heh heh heh.", 400, 46, -6, rng);
        GrinchHandwriting.Line(rect, hand, "- G.", 485, 66, 260, rng);
    }

    // ---------- the first star shard ----------

    private void BuildShard()
    {
        var prefab = Resources.Load<GameObject>("Props/StarShard");
        if (prefab == null) return;
        shardHome = ShardSpot;
        shardHome.y = Ground(ShardSpot) + 1.15f;
        shard = Instantiate(prefab, shardHome, Quaternion.identity, transform).transform;
        shard.name = "Star shard";
        foreach (var r in shard.GetComponentsInChildren<Renderer>())
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        shardLight = new GameObject("Shard light").AddComponent<Light>();
        shardLight.transform.SetParent(shard, false);
        shardLight.type = LightType.Point;
        shardLight.color = Gold;
        shardLight.range = 3.5f;
        shardLight.intensity = 2.2f;
        shardLight.shadows = LightShadows.None;

        shardSparkle = new GameObject("Shard sparkle").AddComponent<ParticleSystem>();
        shardSparkle.transform.SetParent(transform, false);
        shardSparkle.transform.position = shardHome;
        shardSparkle.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = shardSparkle.main;
        main.loop = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(.8f, 1.6f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(.05f, .25f);
        main.startSize = new ParticleSystem.MinMaxCurve(.03f, .07f);
        main.startColor = new Color(1f, .88f, .55f, 1f);
        main.gravityModifier = -.03f;
        var emission = shardSparkle.emission;
        emission.rateOverTime = 14;
        var shape = shardSparkle.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = .35f;
        Fade(shardSparkle);
        var pr = shardSparkle.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = puff;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        // Until the shard is taken, it seals the pass: there's no going around it.
        barrier = new GameObject("Shard pass barrier").AddComponent<BoxCollider>();
        barrier.transform.SetParent(transform, false);
        barrier.transform.position = new Vector3(ShardSpot.x, Ground(ShardSpot) + 2.2f, ShardSpot.z);
        barrier.size = new Vector3(.4f, 4.6f, 2.6f);
    }

    private IEnumerator TakeShard()
    {
        shardTaken = true;
        if (barrier != null) barrier.enabled = false;
        if (shardSparkle != null) shardSparkle.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        Play(shardClip, .9f);
        GameProgress.Reach(Milestone.FirstShard, Grounded(LakeStart), Yaw);

        // It flies to you and turns in front of your eyes, glowing, before you tuck it away.
        Vector3 from = shard.position;
        for (float t = 0; t < 1; t += Time.deltaTime / .5f)
        {
            float k = Mathf.SmoothStep(0, 1, t);
            shard.position = Vector3.Lerp(from, eyes.transform.position + eyes.transform.forward * .75f - eyes.transform.up * .04f, k);
            shard.Rotate(0, 300 * Time.deltaTime, 0, Space.World);
            shard.localScale = Vector3.one * Mathf.Lerp(1f, .8f, k);
            shardLight.intensity = Mathf.Lerp(2.2f, 1.2f, k);
            yield return null;
        }
        for (float t = 0; t < 1.4f; t += Time.deltaTime)
        {
            shard.position = eyes.transform.position + eyes.transform.forward * .75f - eyes.transform.up * .04f;
            shard.Rotate(0, 120 * Time.deltaTime, 0, Space.World);
            yield return null;
        }
        for (float t = 0; t < 1; t += Time.deltaTime / .35f)
        {
            shard.position = eyes.transform.position + eyes.transform.forward * .75f - eyes.transform.up * (.04f + t * .25f);
            shard.localScale = Vector3.one * .8f * (1 - t);
            yield return null;
        }
        shard.gameObject.SetActive(false);
        shardShow = null;
    }

    // ---------- falling through ----------

    private ParticleSystem MakeSplash()
    {
        var ps = new GameObject("Lake splash").AddComponent<ParticleSystem>();
        ps.transform.SetParent(transform, false);
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(.5f, .9f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(2f, 4.2f);
        main.startSize = new ParticleSystem.MinMaxCurve(.07f, .2f);
        main.startColor = new Color(.85f, .95f, 1f, .95f);
        main.gravityModifier = 1.1f;
        main.maxParticles = 120;
        var emission = ps.emission;
        emission.rateOverTime = 0;
        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 28;
        shape.radius = .35f;
        shape.rotation = new Vector3(-90, 0, 0);
        Fade(ps);
        var pr = ps.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = puff;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return ps;
    }

    private static void Fade(ParticleSystem ps)
    {
        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
            new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .15f), new GradientAlphaKey(1, .6f), new GradientAlphaKey(0, 1) });
        fade.color = g;
    }

    private IEnumerator GoUnder(bool iceBroke)
    {
        Busy = true;
        walker.enabled = false;
        walker.SpeedMultiplier = 1;
        Vector3 p = walker.transform.position;
        var facing = walker.transform.rotation;
        float pitch = walker.Pitch;
        Vector3 hole = new(p.x, IceTop, p.z);

        if (iceBroke)
        {
            Play(iceBreak, .95f);
            if (brokenIcePrefab != null)
            {
                broken = Instantiate(brokenIcePrefab, hole, Quaternion.Euler(0, Random.Range(0f, 360f), 0), transform);
                foreach (var r in broken.GetComponentsInChildren<Renderer>())
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            // A heartbeat of cracking and wobbling before it gives way.
            for (float t = 0; t < .16f; t += Time.deltaTime)
            {
                var shake = new Vector3(Random.Range(-1f, 1f), 0, Random.Range(-1f, 1f)) * .025f;
                walker.Place(p + shake, facing, pitch + Mathf.Sin(t * 70) * 1.2f);
                yield return null;
            }
        }
        else Play(splash, .95f);

        splashFx.transform.position = hole + Vector3.up * .05f;
        splashFx.Emit(iceBroke ? 45 : 35);
        float startY = p.y;
        yield return wipe.Run(iceBroke ? "CRACK! The ice gave way." : "SPLASH! Into the icy water.",
            "Back to the shore of the frozen lake", Underwater,
            t => walker.Place(new Vector3(p.x, Mathf.Lerp(startY, IceTop - 1.3f, t * t), p.z), facing, Mathf.Lerp(pitch, -20f, t)),
            () =>
            {
                if (broken != null) Destroy(broken); // the lake freezes over again
                walker.Place(Grounded(LakeStart), Quaternion.Euler(0, Yaw, 0), 4f);
            },
            coverTime: .24f, hold: .25f, revealTime: .2f);
        walker.enabled = true;
        Busy = false;
    }

    // ---------- state ----------

    // Matches the shard and barrier to the loaded progress.
    public void Restore()
    {
        if (shardShow != null) { StopCoroutine(shardShow); shardShow = null; }
        if (broken != null) Destroy(broken);
        Busy = false;
        shardTaken = GameProgress.Has(Milestone.FirstShard);
        if (shard != null)
        {
            shard.gameObject.SetActive(!shardTaken);
            shard.position = shardHome;
            shard.localScale = Vector3.one;
            shardLight.intensity = 2.2f;
        }
        if (shardSparkle != null)
        {
            if (shardTaken) shardSparkle.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            else shardSparkle.Play();
        }
        if (barrier != null) barrier.enabled = !shardTaken;
    }

    private void Play(AudioClip clip, float volume)
    {
        if (clip != null) voice.PlayOneShot(clip, volume * WorkshopTitleMenu.SfxVolume);
    }

    private void Update()
    {
        if (shard != null && !shardTaken)
        {
            shard.position = shardHome + Vector3.up * Mathf.Sin(Time.time * 1.8f) * .08f;
            shard.Rotate(0, 70 * Time.deltaTime, 0, Space.World);
        }
        if (walker == null || Busy || Time.timeScale == 0 || !walker.enabled) return;
        Vector3 p = walker.transform.position;

        if (shard != null && !shardTaken && Flat(p - shardHome).magnitude < PickupRange)
        {
            shardShow = StartCoroutine(TakeShard());
            return;
        }
        if (GameProgress.Has(Milestone.FirstShard) && p.x < CrossedX)
            GameProgress.Reach(Milestone.LakeCrossed, Grounded(FarShore), Yaw);

        if (p.x > -89.5f || p.x < -127.5f) return; // not out on the lake
        if (p.y < IceTop - .35f) { StartCoroutine(GoUnder(false)); return; }
        if (Physics.Raycast(p + Vector3.up * .3f, Vector3.down, out var hit, .5f, ~0, QueryTriggerInteraction.Ignore)
            && hit.collider == ice && DistanceToRoute(p) > SafeHalfWidth)
            StartCoroutine(GoUnder(true));
    }

    private void OnDestroy() => Busy = false;
}
