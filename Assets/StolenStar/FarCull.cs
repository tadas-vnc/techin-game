using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// The whole journey is one place, so from most spots a dozen other stages are in the line of sight, behind hills and
// walls. Windows draws them all without noticing; a browser can't. There, this leaves out what couldn't be seen anyway:
// whatever is only a few pixels big, and everything above ground while you're below it (and the other way round).
internal sealed class FarCull : MonoBehaviour
{
    private const float Tiny = .005f, Back = .0056f;    // size over distance: gone below the first, back above the second
    private const float Near = 45f;                     // (shafts and hatches: this close, both levels are drawn)
    private const int PerFrame = 500;
    public static float Coarse = 1;                     // (on a slow phone, more goes: see EaseOff)

    private Camera eyes;
    private MeshRenderer[] all = { };
    private int next;
    private float lookAgain;
    private Vector3 last;

    public static void Begin(Camera eyes)
    {
        if (Application.platform != RuntimePlatform.WebGLPlayer) return;
        eyes.gameObject.AddComponent<FarCull>().eyes = eyes;
        Merged.Begin(eyes);
        eyes.gameObject.AddComponent<LampLimit>();
        eyes.gameObject.AddComponent<EaseOff>();
    }

    private void LateUpdate()
    {
        var at = eyes.transform.position;
        lookAgain -= Time.unscaledDeltaTime;
        if (lookAgain <= 0)
        {
            all = FindObjectsByType<MeshRenderer>(); // (stages keep making things)
            lookAgain = 4f;
        }
        bool jumped = (at - last).sqrMagnitude > 64f; // somewhere else altogether: see to everything at once
        last = at;
        int count = jumped ? all.Length : Mathf.Min(PerFrame, all.Length);
        for (int i = 0; i < count; i++)
        {
            if (++next >= all.Length) next = 0;
            var r = all[next];
            if (r == null || Merged.Has(r)) continue;
            bool off = r.forceRenderingOff, hide = Hide(r.bounds, at, off);
            if (hide != off) r.forceRenderingOff = hide;
        }
    }

    private static bool Hide(Bounds b, Vector3 at, bool hidden) => Hide(b, b.extents.sqrMagnitude, at, hidden);

    public static bool Hide(Bounds b, float size, Vector3 at, bool hidden)
    {
        float away = b.SqrDistance(at);
        if (at.y < -25f ? b.min.y > -15f : b.max.y < -25f)
        {
            float dx = Mathf.Max(0, Mathf.Abs(b.center.x - at.x) - b.extents.x), dz = Mathf.Max(0, Mathf.Abs(b.center.z - at.z) - b.extents.z);
            if (dx * dx + dz * dz > Near * Near) return true;
        }
        float least = (hidden ? Back : Tiny) * Coarse;
        return size < least * least * away;
    }
}

// A browser can light a picture with 32 lamps at most. With more in view (G.'s cave), it would use whichever are brightest
// at that moment, and as they all waver like flames, they'd keep going on and off. This keeps the nearest ones instead, and
// fades a lamp in or out when that changes. The lamps are only changed while the picture is drawn, so nobody else notices.
internal sealed class LampLimit : MonoBehaviour
{
    private const int Most = 30;
    private const float Keep = 2f, FadeTime = .6f;      // (metres in favour of a lamp that's already lit)

    private sealed class Lamp
    {
        public Light light;
        public float share = 1, far, was;
        public bool lit = true, seen, changed;
    }

    private readonly List<Lamp> lamps = new(), inView = new();
    private readonly Plane[] view = new Plane[6];
    private Camera eyes;
    private float lookAgain;
    private Vector3 last;

    private void OnEnable()
    {
        eyes = GetComponent<Camera>();
        RenderPipelineManager.beginCameraRendering += Before;
        RenderPipelineManager.endCameraRendering += After;
    }

    private void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= Before;
        RenderPipelineManager.endCameraRendering -= After;
    }

    private void LateUpdate()
    {
        var at = eyes.transform.position;
        lookAgain -= Time.unscaledDeltaTime;
        bool jumped = (at - last).sqrMagnitude > 9f;
        last = at;
        if (lookAgain <= 0 || jumped)
        {
            lookAgain = 2f;
            lamps.RemoveAll(l => l.light == null);
            foreach (var light in FindObjectsByType<Light>())
                if (light.type == LightType.Point && !lamps.Exists(l => l.light == light)) lamps.Add(new Lamp { light = light });
        }
        GeometryUtility.CalculateFrustumPlanes(eyes, view);
        inView.Clear();
        foreach (var l in lamps)
        {
            bool before = l.seen;
            l.seen = l.light != null && l.light.isActiveAndEnabled && l.light.intensity > 0 && InView(l.light.transform.position, l.light.range);
            if (!l.seen) continue;
            if (!before) l.lit = false;
            l.far = Vector3.Distance(at, l.light.transform.position) - l.light.range - (l.lit ? Keep : 0);
            l.changed = !before;
            inView.Add(l);
        }
        if (inView.Count > Most) inView.Sort((a, b) => a.far.CompareTo(b.far));
        float step = Time.unscaledDeltaTime / FadeTime;
        for (int i = 0; i < inView.Count; i++)
        {
            var l = inView[i];
            l.lit = i < Most;
            // (one that has only just come into view needs no fading: it's at the very edge of the picture)
            l.share = jumped || l.changed ? l.lit ? 1 : 0 : Mathf.MoveTowards(l.share, l.lit ? 1 : 0, l.lit ? step : step * 4);
        }
    }

    private bool InView(Vector3 p, float range)
    {
        foreach (var plane in view) if (plane.GetDistanceToPoint(p) < -range) return false;
        return true;
    }

    private void Before(ScriptableRenderContext context, Camera camera)
    {
        if (camera != eyes) return;
        foreach (var l in inView)
        {
            l.changed = l.light != null && l.share < 1;
            if (!l.changed) continue;
            l.was = l.light.intensity;
            if (l.share > 0) l.light.intensity = l.was * l.share;
            else l.light.enabled = false;
        }
    }

    private void After(ScriptableRenderContext context, Camera camera)
    {
        if (camera != eyes) return;
        foreach (var l in inView)
        {
            if (!l.changed || l.light == null) continue;
            l.light.intensity = l.was;
            l.light.enabled = true;
            l.changed = false;
        }
    }
}

// For phones, which are anything from nearly as quick as a computer to ten times slower: while the picture comes too slowly,
// take a bit of it away, in steps. Small things vanish sooner, shadows end nearer and then go, and the picture gets coarser.
internal sealed class EaseOff : MonoBehaviour
{
    private const float Enough = 30f, Look = 4f;        // pictures a second; seconds to judge by

    private UniversalRenderPipelineAsset look;
    private float time, scale;
    private int frames, step;

    private void Start()
    {
        look = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (look == null) { enabled = false; return; }
        scale = look.renderScale;
        look.shadowDistance = Mathf.Min(look.shadowDistance, 32f);
    }

    private void Update()
    {
        if (!TouchControls.On || Time.timeScale == 0 || Time.unscaledDeltaTime > .5f) { time = frames = 0; return; } // (a pause, or something loading)
        time += Time.unscaledDeltaTime;
        frames++;
        if (time < Look) return;
        bool slow = frames / time < Enough;
        time = frames = 0;
        if (!slow || step >= 4) return;
        step++;
        FarCull.Coarse = 1 + .6f * step;
        if (step == 2) look.shadowDistance = 16f;
        if (step == 3) look.shadowDistance = 0;
        if (step >= 2) look.renderScale = scale * (1 - .1f * (step - 1));
    }
}
