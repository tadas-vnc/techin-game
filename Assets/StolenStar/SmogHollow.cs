using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Smog Hollow: the gully after Frostbite Path. G.'s smoke machines
// stand at the far end and send green smoke rolling down the gully in waves. The smoke hugs the
// ground: climb a stack of crates before a wave gets there, let it roll by underneath, then drop down and
// run for the next stack. One whiff and you're back at the start. Walk between the two big machines at the
// far end and they cough themselves out.
// Geometry is the "Smoke | ..." part of ArtSource/IcicleCave.blend (text blocks smoke_defs / smoke_build).
internal sealed class SmogHollow : MonoBehaviour
{
    public static bool Busy { get; private set; } // choking on the smoke

    // The gully runs along +x. s = metres from its start, u = metres left (+z) of its centre line.
    private const float X0 = -232.5f;
    private const float Yaw = 90f;
    private const float StartAt = 1.2f;       // where you begin, and come back to
    private const float SourceS = 51.3f;      // the big machines' horns
    private const float PastS = 55f;          // beyond the machines: made it
    private const float FadeS = 7f;           // the smoke thins out and dies here, short of the start
    private const float WaveSpeed = 6.5f;
    private const float WaveLength = 7f;
    private const float Period = 8.5f;        // from one wave to the next (longer than a wave's whole trip)
    private const float Warning = 1.3f;       // the machines rattle this long before they blow
    private const float SmokeHeight = 1.75f;  // feet lower than this above the gully floor are in the smoke
    private static readonly Color Smog = new(.1f, .25f, .08f, 1f);
    private static readonly Color SmokeDark = new(.25f, .58f, .16f), SmokeLight = new(.58f, .9f, .32f);

    // Centre line (z) and floor height of the gully, one value per metre of s.
    private static readonly float[] MidZ =
    {
        11.70f, 11.70f, 11.70f, 11.70f, 11.71f, 11.73f, 11.74f, 11.75f, 11.79f, 11.87f, 11.99f, 12.14f, 12.31f, 12.48f, 12.64f, 12.79f,
        12.94f, 13.08f, 13.20f, 13.31f, 13.41f, 13.48f, 13.54f, 13.57f, 13.58f, 13.57f, 13.53f, 13.49f, 13.44f, 13.38f, 13.31f, 13.24f,
        13.16f, 13.07f, 12.99f, 12.90f, 12.81f, 12.73f, 12.64f, 12.56f, 12.49f, 12.42f, 12.36f, 12.31f, 12.27f, 12.23f, 12.21f, 12.20f,
        12.20f, 12.24f, 12.34f, 12.47f, 12.60f, 12.73f, 12.83f, 12.88f, 12.90f, 12.90f, 12.90f, 12.90f, 12.90f, 12.90f,
    };
    private static readonly float[] FloorY =
    {
        0.98f, 0.98f, 0.98f, 0.98f, 0.99f, 0.99f, 1.00f, 1.00f, 1.01f, 1.01f, 1.02f, 1.02f, 1.03f, 1.03f, 1.04f, 1.04f,
        1.05f, 1.06f, 1.09f, 1.11f, 1.14f, 1.17f, 1.20f, 1.23f, 1.27f, 1.30f, 1.33f, 1.36f, 1.39f, 1.42f, 1.46f, 1.50f,
        1.54f, 1.58f, 1.62f, 1.67f, 1.71f, 1.76f, 1.81f, 1.87f, 1.94f, 2.01f, 2.08f, 2.14f, 2.21f, 2.29f, 2.37f, 2.46f,
        2.57f, 2.67f, 2.78f, 2.90f, 3.03f, 3.17f, 3.33f, 3.49f, 3.66f, 3.83f, 4.00f, 4.16f, 4.30f, 4.39f,
    };

    private sealed class Machine
    {
        public Transform body;
        public Vector3 home, horn, chimney;
        public float s, size, rattle;  // rattle: seconds of shaking left
        public bool big, blown;        // blown: already belched for the current wave
        public Light glow;
    }

    private WorkshopWalker walker;
    private Font font;
    private ScreenWipe wipe;
    private AudioSource voice, roll;
    private AudioClip blast, cough;
    private Material puff;
    private ParticleSystem smoke;
    private Image haze;
    private BoxCollider barrier;
    private readonly List<Machine> machines = new();
    private bool here, rolling;
    private float clock, front;   // front: s of the leading edge of the wave
    private float emit, wisps;

    public static SmogHollow Begin(WorkshopWalker walker, Font font)
    {
        var root = GameObject.Find("Icicle Cave");
        if (root == null) return null;
        var stage = new GameObject("Smog Hollow Logic").AddComponent<SmogHollow>();
        stage.walker = walker;
        stage.font = font;
        stage.Build(root.transform);
        return stage;
    }

    // ---------- the lie of the gully ----------

    private static float At(float[] line, float s)
    {
        float k = Mathf.Clamp(s, 0, line.Length - 1.001f);
        int i = (int)k;
        return Mathf.Lerp(line[i], line[i + 1], k - i);
    }

    private static float HalfWidth(float s) => 1.7f + 1.6f * Mathf.SmoothStep(0, 1, s / 3.5f);
    private static Vector3 Spot(float s, float u, float up) => new(X0 + s, At(FloorY, s) + up, At(MidZ, s) + u);
    private static Vector3 StartSpot => Spot(StartAt, 0, .06f);

    private static bool Inside(Vector3 p)
    {
        float s = p.x - X0;
        return s > -3f && s < 64f && Mathf.Abs(p.z - At(MidZ, s)) < 9f && p.y > 0;
    }

    // ---------- setup ----------

    private void Build(Transform root)
    {
        voice = gameObject.AddComponent<AudioSource>();
        voice.playOnAwake = false;
        voice.spatialBlend = 0;
        roll = gameObject.AddComponent<AudioSource>();
        roll.playOnAwake = false;
        roll.spatialBlend = 0;
        roll.loop = true;
        roll.volume = 0;
        roll.clip = Resources.Load<AudioClip>("Smoke/Roll");
        blast = Resources.Load<AudioClip>("Smoke/Blast");
        cough = Resources.Load<AudioClip>("Smoke/Cough");
        puff = Resources.Load<Material>("Materials/PowderPuff");

        foreach (Transform child in root)
        {
            string n = child.name;
            if (!n.StartsWith("Smoke |")) continue;
            if (n == "Smoke | Gully" || n.StartsWith("Smoke | Crates") || n == "Smoke | Note stake")
                child.gameObject.AddComponent<MeshCollider>();
            else if (n.StartsWith("Smoke | Machine")) AddMachine(child);
            else if (n == "Smoke | Grinch note") AddNoteText(child);
        }
        BuildWalls();
        smoke = MakeSmoke();
        BuildHaze();
        wipe = ScreenWipe.Create(transform, font);
        Restore();
    }

    private void AddMachine(Transform t)
    {
        var b = t.GetComponent<Renderer>().bounds;
        float size = b.size.y / 2.75f; // the model stands about 2.75 m tall at full size
        var m = new Machine { body = t, home = t.position, s = t.position.x - X0, size = size, big = size > 1f };
        // Horns point back down the gully (-x).
        m.horn = new Vector3(b.min.x - .1f, t.position.y + .78f * size, b.center.z);
        m.chimney = new Vector3(t.position.x + .38f * size, b.max.y, t.position.z - .32f * size);
        var box = new GameObject(t.name + " block").AddComponent<BoxCollider>();
        box.transform.SetParent(transform, false);
        box.transform.position = b.center;
        box.size = new Vector3(b.size.x * .92f, b.size.y, b.size.z * .92f);
        m.glow = new GameObject(t.name + " light").AddComponent<Light>();
        m.glow.transform.SetParent(transform, false);
        m.glow.transform.position = m.horn + new Vector3(-.4f, .2f, 0);
        m.glow.type = LightType.Point;
        m.glow.color = new Color(.5f, 1f, .3f);
        m.glow.range = m.big ? 6f : 4f;
        m.glow.shadows = LightShadows.None;
        machines.Add(m);
    }

    // Invisible walls at the foot of the banks, so nobody scrambles out over the rim and skips the smoke.
    private void BuildWalls()
    {
        var walls = new GameObject("Gully walls").transform;
        walls.SetParent(transform, false);
        for (int side = -1; side <= 1; side += 2)
        for (float s = -1.2f; s < 60f; s += 3f)
        {
            float e = Mathf.Min(s + 3f, 60.4f);
            Vector3 a = Spot(s, side * (HalfWidth(s) + 1.2f), 0), b = Spot(e, side * (HalfWidth(e) + 1.2f), 0);
            a.x = X0 + s;
            var wall = new GameObject("Gully wall").AddComponent<BoxCollider>();
            wall.transform.SetParent(walls, false);
            wall.transform.SetPositionAndRotation((a + b) / 2 + Vector3.up * 4f, Quaternion.LookRotation(new Vector3(b.x - a.x, 0, b.z - a.z)));
            wall.size = new Vector3(.4f, 11f, (b - a).magnitude + .3f);
        }
        // Shut until the shard at the end of Frostbite Path has been picked up.
        barrier = new GameObject("Shard barrier").AddComponent<BoxCollider>();
        barrier.transform.SetParent(transform, false);
        barrier.transform.position = Spot(.8f, 0, 2.5f);
        barrier.size = new Vector3(.4f, 7f, 8f);
    }

    private ParticleSystem MakeSmoke()
    {
        var ps = new GameObject("Green smoke").AddComponent<ParticleSystem>();
        ps.transform.SetParent(transform, false);
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startSpeed = 0;
        main.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
        main.maxParticles = 2000;
        var emission = ps.emission;
        emission.rateOverTime = 0;
        var shape = ps.shape;
        shape.enabled = false;
        var noise = ps.noise;
        noise.enabled = true;
        noise.strength = .35f;
        noise.frequency = .5f;
        var spin = ps.rotationOverLifetime;
        spin.enabled = true;
        spin.z = new ParticleSystem.MinMaxCurve(-.9f, .9f);
        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.EaseInOut(0, .55f, 1, 1.15f));
        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
            new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .15f), new GradientAlphaKey(.9f, .65f), new GradientAlphaKey(0, 1) });
        fade.color = g;
        var pr = ps.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = puff;
        pr.sortMode = ParticleSystemSortMode.Distance;
        pr.maxParticleSize = 3f;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ps.Play();
        return ps;
    }

    private void BuildHaze()
    {
        var go = new GameObject("Smoke overlay", typeof(RectTransform), typeof(Canvas));
        go.transform.SetParent(transform, false);
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 30;
        haze = new GameObject("Haze", typeof(RectTransform)).AddComponent<Image>();
        haze.rectTransform.SetParent(go.transform, false);
        haze.rectTransform.anchorMin = Vector2.zero;
        haze.rectTransform.anchorMax = Vector2.one;
        haze.rectTransform.offsetMin = haze.rectTransform.offsetMax = Vector2.zero;
        haze.color = Color.clear;
        haze.raycastTarget = false;
    }

    // G.'s note on a stake at the start of the gully.
    private void AddNoteText(Transform paper)
    {
        var rect = GrinchHandwriting.NoteCanvas(paper, new Vector3(-229.8f, 2.28f, 9.95f), new Vector3(-.894f, 0, .447f), .95f, .72f);
        var hand = GrinchHandwriting.Font(font);
        var rng = new System.Random(1228);
        GrinchHandwriting.Line(rect, hand, "THREE shards?! Give those back!", 98, 50, 0, rng);
        GrinchHandwriting.Line(rect, hand, "You are getting on my nerves, so I", 172, 42, -6, rng);
        GrinchHandwriting.Line(rect, hand, "brought out my smoke machines. Built", 230, 42, 6, rng);
        GrinchHandwriting.Line(rect, hand, "them myself! They are loud, they are", 288, 42, -4, rng);
        GrinchHandwriting.Line(rect, hand, "green and they smell like old socks.", 346, 42, 4, rng);
        GrinchHandwriting.Line(rect, hand, "One whiff and back you go! And the", 416, 42, -6, rng);
        GrinchHandwriting.Line(rect, hand, "smoke stays LOW, so do NOT climb", 474, 42, 4, rng);
        GrinchHandwriting.Line(rect, hand, "on my crates. I mean it!", 532, 42, -20, rng);
        GrinchHandwriting.Line(rect, hand, "- G.", 592, 56, 290, rng);
    }

    // ---------- the waves ----------

    private void Puff(Vector3 at, Vector3 velocity, float size, float life, float alpha)
    {
        var c = Color.Lerp(SmokeDark, SmokeLight, Random.value);
        c.a = alpha;
        smoke.Emit(new ParticleSystem.EmitParams
        {
            position = at, velocity = velocity, startSize = size, startLifetime = life, startColor = c,
            rotation = Random.Range(0f, 360f), applyShapeToPosition = false,
        }, 1);
    }

    private void Belch(Machine m)
    {
        m.blown = true;
        m.rattle = Mathf.Max(m.rattle, .7f);
        for (int i = 0; i < (m.big ? 40 : 18); i++)
            Puff(m.horn + Random.insideUnitSphere * .25f * m.size,
                new Vector3(-Random.Range(2f, 7.5f), Random.Range(-.6f, .5f), Random.Range(-1.3f, 1.3f)), Random.Range(.6f, 1.5f) * m.size, Random.Range(.6f, 1.2f), .8f);
    }

    private void StartWave()
    {
        rolling = true;
        clock = 0;
        front = SourceS;
        foreach (var m in machines)
        {
            m.blown = false;
            if (m.big) Belch(m);
        }
        Play(blast, Mathf.Lerp(1f, .5f, Mathf.Abs(walker.transform.position.x - X0 - SourceS) / 50f));
    }

    private void RunWaves(float at)
    {
        clock += Time.deltaTime;
        if (!rolling && clock > Period - Warning)
            foreach (var m in machines)
                if (m.big) m.rattle = Mathf.Max(m.rattle, .1f);
        if (clock >= Period) StartWave();
        if (!rolling) return;

        front -= WaveSpeed * Time.deltaTime;
        float from = Mathf.Max(front, FadeS), to = Mathf.Min(front + WaveLength, SourceS);
        if (to <= from) { rolling = false; return; }
        // The little machines along the way each add a puff as the wave goes by.
        foreach (var m in machines)
            if (!m.blown && front < m.s)
            {
                Belch(m);
                Play(blast, .35f * Mathf.Clamp01(1 - Mathf.Abs(at - m.s) / 16f));
            }

        emit += Time.deltaTime * 75f * (to - from);
        for (; emit >= 1; emit--)
        {
            float s = Random.Range(from, to), speed = WaveSpeed * Random.Range(.9f, 1.04f);
            float slopeY = At(FloorY, s + .5f) - At(FloorY, s - .5f), slopeZ = At(MidZ, s + .5f) - At(MidZ, s - .5f);
            float thin = Mathf.SmoothStep(0, 1, (s - FadeS) / 4f);
            float life = Mathf.Min(Random.Range(.7f, 1.2f), (s - FadeS + 1.2f) / speed);
            Puff(Spot(s, Random.Range(-1f, 1f) * HalfWidth(s), Random.Range(.15f, 1.2f)),
                new Vector3(-speed, -slopeY * speed, -slopeZ * speed), Random.Range(1.2f, 2.1f), life, .3f + .5f * thin);
        }
    }

    private bool InSmoke(Vector3 feet)
    {
        if (!rolling) return false;
        float s = feet.x - X0;
        return s > Mathf.Max(front + .5f, FadeS + 1f) && s < Mathf.Min(front + WaveLength - .5f, SourceS)
            && feet.y < At(FloorY, s) + SmokeHeight;
    }

    private void ResetWaves(float firstIn)
    {
        rolling = false;
        clock = Period - firstIn;
        smoke.Clear();
        foreach (var m in machines) { m.rattle = 0; m.blown = true; m.body.position = m.home; }
    }

    private IEnumerator Choke()
    {
        Busy = true;
        walker.enabled = false;
        walker.SpeedMultiplier = 1;
        Play(cough, 1f);
        Vector3 p = walker.transform.position;
        var facing = walker.transform.rotation;
        float pitch = walker.Pitch;
        for (float t = 0; t < 1; t += Time.deltaTime / .3f)
        {
            walker.Place(p, facing, pitch + Mathf.Abs(Mathf.Sin(t * 9f)) * 9f);
            haze.color = new Color(.3f, .6f, .18f, .7f * Mathf.SmoothStep(0, 1, t));
            yield return null;
        }
        yield return wipe.Run("SMOKED OUT!", "Back to the start of Smog Hollow", Smog, null,
            () =>
            {
                haze.color = Color.clear;
                ResetWaves(2f);
                walker.Place(StartSpot, Quaternion.Euler(0, Yaw, 0), 2f);
            },
            coverTime: .16f, hold: .2f, revealTime: .2f);
        walker.enabled = true;
        Busy = false;
    }

    private void Play(AudioClip clip, float volume)
    {
        if (clip != null && volume > .01f) voice.PlayOneShot(clip, volume * WorkshopTitleMenu.SfxVolume);
    }

    // ---------- state ----------

    public void Restore()
    {
        StopAllCoroutines();
        Busy = false;
        here = false;
        haze.color = Color.clear;
        barrier.enabled = !GameProgress.Has(Milestone.ThirdShard);
        ResetWaves(4f);
    }

    private void Update()
    {
        if (walker == null) return;
        if (Time.timeScale == 0) { roll.volume = 0; return; }
        Vector3 p = walker.transform.position;
        float at = p.x - X0;
        bool off = GameProgress.Has(Milestone.SmokeCleared);
        barrier.enabled = !GameProgress.Has(Milestone.ThirdShard);

        bool now = Inside(p);
        if (now && !here && !Busy) ResetWaves(4f);
        here = now;
        if (here && !off) RunWaves(at);
        else rolling = false;

        // The hiss swells as the wave comes closer.
        float gap = rolling ? Mathf.Max(0, Mathf.Max(front - at, at - front - WaveLength)) : 99f;
        roll.volume = Mathf.MoveTowards(roll.volume, Mathf.Clamp01(1 - gap / 26f) * .85f * WorkshopTitleMenu.SfxVolume, Time.deltaTime * 2.5f);
        if (roll.volume > 0 && !roll.isPlaying && roll.clip != null) roll.Play();
        else if (roll.volume <= 0 && roll.isPlaying) roll.Stop();

        foreach (var m in machines)
        {
            m.rattle = Mathf.Max(0, m.rattle - Time.deltaTime);
            bool shaking = m.rattle > 0;
            m.body.position = shaking ? m.home + new Vector3(Random.Range(-1f, 1f), Random.Range(0, 1f), Random.Range(-1f, 1f)) * .022f : m.home;
            m.glow.intensity = Mathf.MoveTowards(m.glow.intensity, off ? 0 : shaking ? 4.5f : 1.4f, Time.deltaTime * 12f);
        }
        if (here && !off)
        {
            wisps += Time.deltaTime * 9f;
            for (; wisps >= 1; wisps--)
            {
                var m = machines[Random.Range(0, machines.Count)];
                Puff(m.chimney, new Vector3(Random.Range(-.3f, .2f), Random.Range(.6f, 1.1f), Random.Range(-.2f, .2f)), Random.Range(.3f, .6f) * m.size, Random.Range(1.2f, 2f), .5f);
            }
        }

        if (!here || Busy || !walker.enabled || !GameProgress.Has(Milestone.ThirdShard)) return;
        if (at > StartAt) GameProgress.Reach(Milestone.SmokeEntered, StartSpot, Yaw);
        if (off) return;
        if (at > PastS)
        {
            // Out past the machines: one last wheeze and they die.
            GameProgress.Reach(Milestone.SmokeCleared, Spot(PastS + .5f, 0, .06f), Yaw);
            foreach (var m in machines) if (m.big) Belch(m);
            Play(blast, .6f);
            return;
        }
        if (InSmoke(p)) StartCoroutine(Choke());
    }

    private void OnDestroy() => Busy = false;
}
