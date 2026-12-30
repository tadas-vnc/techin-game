using System.Collections.Generic;
using UnityEngine;

// The shadow that snatches the eighth shard: a small figure in a dark cloak, nothing under the hood but two pale eyes.
// It's one of Santa's own elves (see Undertunnels.Chase.cs). While he's hooded everything but the eyes is painted
// black; Unmask() puts his real colours back and takes the hood down.
// The model is Resources/Props/ThiefElf.fbx (ArtSource/ThiefElf.blend: Body, Cloak, Head, Hood, Hood down, arms, legs).
internal sealed class ThiefElf : MonoBehaviour
{
    private Transform model, cloak, head, hood, hoodDown, armL, armR, legL, legR;
    private readonly Dictionary<Transform, Quaternion> rest = new();
    private readonly List<(Renderer r, Material[] real, Material[] shadow)> looks = new();
    private float phase;
    private bool tumbling;

    // What he's doing: Run 0..1 (how hard he's running), Crouch 0..1 (sliding under something), Air 0..1 (mid-leap),
    // HoldUp 0..1 (the shard held high in his right hand), Unhood 0..1 (both hands up at his hood),
    // Sorry 0..1 (head hanging), LookYaw (head turned, degrees).
    public float Run, Crouch, Air, HoldUp, Unhood, Sorry, LookYaw, Speed = 9f;
    public bool Masked { get; private set; } = true;

    // Where something in his right hand is.
    public Vector3 Hand => armR.position + armR.rotation * Quaternion.Inverse(rest[armR]) * new Vector3(.05f, -.5f, .05f);

    public static ThiefElf Create(Transform parent, System.Func<Material, Material> paint, Material shadow)
    {
        var prefab = Resources.Load<GameObject>("Props/ThiefElf");
        if (prefab == null) return null;
        var t = new GameObject("The thief").AddComponent<ThiefElf>();
        t.transform.SetParent(parent, false);
        // (a pivot of its own: the imported model comes with a turn on its root that has to stay)
        t.model = new GameObject("Pivot").transform;
        t.model.SetParent(t.transform, false);
        var body = Instantiate(prefab, t.model).transform;
        Transform Part(string n) { var p = body.Find(n); t.rest[p] = Quaternion.Inverse(t.model.rotation) * p.rotation; return p; }
        t.cloak = Part("Cloak");
        t.head = Part("Head");
        t.hood = Part("Hood");
        t.hoodDown = Part("Hood down");
        t.armL = Part("Arm L");
        t.armR = Part("Arm R");
        t.legL = Part("Leg L");
        t.legR = Part("Leg R");
        foreach (var r in t.model.GetComponentsInChildren<Renderer>())
        {
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var real = r.sharedMaterials;
            var dark = new Material[real.Length];
            for (int i = 0; i < real.Length; i++)
            {
                bool eyes = real[i].name.StartsWith("Thief glint");
                real[i] = paint(real[i]);
                dark[i] = eyes ? real[i] : shadow;
            }
            t.looks.Add((r, real, dark));
        }
        t.Mask(true);
        return t;
    }

    public void Mask(bool on)
    {
        Masked = on;
        foreach (var (r, real, shadow) in looks) r.sharedMaterials = on ? shadow : real;
        head.gameObject.SetActive(!on);
        hood.gameObject.SetActive(on);
        hoodDown.gameObject.SetActive(!on);
    }

    public void Still()
    {
        Run = Crouch = Air = HoldUp = Unhood = Sorry = LookYaw = 0;
        tumbling = false;
        model.localPosition = Vector3.zero;
        model.localRotation = Quaternion.identity;
        Pose();
    }

    // Tumbles him head over heels (turns: 0..1 = once round), about his middle.
    public void Tumble(float turns)
    {
        tumbling = turns > 0;
        var q = Quaternion.Euler(turns * 360f, 0, 0);
        var middle = new Vector3(0, .6f, 0);
        model.localRotation = q;
        model.localPosition = middle - q * middle;
    }

    private static Quaternion X(float a) => Quaternion.Euler(a, 0, 0);

    // Turns a part in the pivot's space: about his own right (+x), up, forward.
    private void Turn(Transform part, Quaternion q) => part.rotation = model.rotation * q * rest[part];

    private void Pose()
    {
        float swing = Mathf.Sin(phase) * 52f * Run * (1 - Air), t = Time.time;
        Turn(legL, X(Mathf.Lerp(swing, 48f, Mathf.Max(Air, Crouch))));
        Turn(legR, X(Mathf.Lerp(-swing, -62f, Mathf.Max(Air, Crouch))));
        // the left arm pumps; the right one holds the shard up high; both go up to the hood to take it down
        var armUp = Quaternion.Euler(-150f, 0, 0);
        Turn(armL, Quaternion.Slerp(X(-swing * .9f), Quaternion.Euler(-158f, 0, -14f), Unhood));
        Turn(armR, Quaternion.Slerp(Quaternion.Slerp(X(swing * .9f), armUp * Quaternion.Euler(Mathf.Sin(phase * 2) * 8f * Run, 0, 0), HoldUp), Quaternion.Euler(-158f, 0, 14f), Unhood));
        // the cloak streams out behind
        float stream = Run * (24f + 7f * Mathf.Sin(t * 13f)) + Air * 16f;
        Turn(cloak, Quaternion.Euler(stream, Mathf.Sin(t * 7f) * 4f * Run, Mathf.Sin(t * 9f + 1) * 4f * Run));
        var look = Quaternion.Euler(Sorry * 24f + Run * 6f + Mathf.Sin(t * 1.7f) * 1.5f, LookYaw, 0);
        Turn(head, look);
        Turn(hood, look);
        if (!tumbling)
        {
            // lean into it, bounce with each stride, and duck right down under the beams
            model.localRotation = X(Run * 14f - Crouch * 62f);
            model.localPosition = new Vector3(0, Mathf.Abs(Mathf.Cos(phase)) * .09f * Run * (1 - Crouch) + Crouch * .12f, 0);
        }
    }

    private void LateUpdate()
    {
        if (Time.timeScale == 0) return;
        phase += Time.deltaTime * Speed * 1.75f * Run;
        Pose();
    }
}
