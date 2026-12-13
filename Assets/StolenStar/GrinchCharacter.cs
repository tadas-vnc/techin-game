using System;
using System.Collections;
using UnityEngine;

// G. himself: a lanky green creature with long clawed feet (the footprints the elves found in the snow) and a
// sack of coal in his left fist. He leaps about, watches the player, laughs, and lobs coal overhand.
// The model is Resources/Props/Grinch.fbx (ArtSource/Needlewood.blend: Body, Head, Arm L, Arm R, Coal sack).
internal sealed class GrinchCharacter : MonoBehaviour
{
    public const float Scale = 1.3f;

    private Transform model, head, armL, armR, sack;
    private Quaternion headRest, armLRest, armRRest;
    private Material puff;
    private Vector3 sackOffset;
    private Quaternion sackTurn;
    private float laugh, raise, throwAngle;
    private bool throwing;

    public float Talk { get; set; }     // from his dialogue box: nods his head along
    public bool Busy { get; private set; } // leaping or throwing

    // His right hand, in the world (where a lump of coal sits before it's thrown).
    public Vector3 Hand => armR != null ? armR.TransformPoint(new Vector3(.17f, -.8f, .03f)) : transform.position + Vector3.up * 2f;

    public static GrinchCharacter Create(Transform parent, Material puff)
    {
        var prefab = Resources.Load<GameObject>("Props/Grinch");
        if (prefab == null) return null;
        var g = new GameObject("The Grinch").AddComponent<GrinchCharacter>();
        g.transform.SetParent(parent, false);
        g.puff = puff;
        g.model = Instantiate(prefab, g.transform).transform;
        g.model.localScale = Vector3.one * Scale;
        g.head = g.model.Find("Head");
        g.armL = g.model.Find("Arm L");
        g.armR = g.model.Find("Arm R");
        g.sack = g.model.Find("Coal sack");
        g.headRest = g.head.localRotation;
        g.armLRest = g.armL.localRotation;
        g.armRRest = g.armR.localRotation;
        // The sack is a separate part: it follows the left fist around.
        g.sackOffset = Quaternion.Inverse(g.armL.localRotation) * (g.sack.localPosition - g.armL.localPosition);
        g.sackTurn = Quaternion.Inverse(g.armL.localRotation) * g.sack.localRotation;
        foreach (var r in g.model.GetComponentsInChildren<Renderer>())
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        return g;
    }

    public void Show(bool on) => gameObject.SetActive(on);

    public void Stand(Vector3 at, Vector3 facing)
    {
        StopAllCoroutines();
        Busy = throwing = false;
        laugh = raise = throwAngle = 0;
        facing.y = 0;
        transform.SetPositionAndRotation(at, Quaternion.LookRotation(facing.sqrMagnitude > .001f ? facing : Vector3.forward));
        model.localScale = Vector3.one * Scale;
    }

    // Crouch, spring along an arc to `to` and land with a puff of snow. `turnTo`: where he faces on landing.
    public IEnumerator Leap(Vector3 to, float height, float time, Vector3 turnTo, Action landed = null)
    {
        Busy = true;
        Vector3 from = transform.position;
        Quaternion r0 = transform.rotation;
        Vector3 face = turnTo - to;
        face.y = 0;
        Quaternion r1 = face.sqrMagnitude > .01f ? Quaternion.LookRotation(face) : r0;
        for (float t = 0; t < 1; t += Time.deltaTime / .16f) { Squash(1 - .2f * Mathf.Sin(t * Mathf.PI * .5f)); yield return null; }
        for (float t = 0; t < 1; t += Time.deltaTime / time)
        {
            float k = Mathf.SmoothStep(0, 1, t) * .3f + t * .7f;
            transform.position = Vector3.Lerp(from, to, k) + Vector3.up * (4 * height * t * (1 - t));
            transform.rotation = Quaternion.Slerp(r0, r1, Mathf.SmoothStep(0, 1, t));
            Squash(.8f + .35f * Mathf.Sin(t * Mathf.PI));
            raise = Mathf.Sin(t * Mathf.PI) * .7f; // arms fly up mid-leap
            yield return null;
        }
        transform.SetPositionAndRotation(to, r1);
        raise = 0;
        Puff(to + Vector3.up * .15f, 26, .6f);
        landed?.Invoke();
        for (float t = 0; t < 1; t += Time.deltaTime / .18f) { Squash(Mathf.Lerp(.75f, 1f, t)); yield return null; }
        Squash(1);
        Busy = false;
    }

    // Overhand throw with the right arm: wind back and up, whip over the top, and let go (release(hand)) on the way
    // down. `lump` rides in the hand until then.
    public IEnumerator Throw(Transform lump, Action<Vector3> release)
    {
        Busy = throwing = true;
        for (float t = 0; t < 1; t += Time.deltaTime / .32f)
        {
            throwAngle = Mathf.Lerp(0, 140, Mathf.SmoothStep(0, 1, t));
            Pose();
            if (lump != null) lump.position = Hand;
            yield return null;
        }
        bool gone = false;
        for (float t = 0; t < 1; t += Time.deltaTime / .14f)
        {
            throwAngle = Mathf.Lerp(140, 265, t);
            Pose();
            if (!gone && throwAngle > 228)
            {
                gone = true;
                release(Hand);
            }
            else if (!gone && lump != null) lump.position = Hand;
            yield return null;
        }
        if (!gone) release(Hand);
        for (float t = 0; t < 1; t += Time.deltaTime / .28f)
        {
            throwAngle = Mathf.Lerp(265, 360, Mathf.SmoothStep(0, 1, t));
            Pose();
            yield return null;
        }
        throwAngle = 0;
        Busy = throwing = false;
    }

    public void Laugh(float seconds) => laugh = Mathf.Max(laugh, seconds);

    // Holds the coal sack up for everyone to see (0 = hanging, 1 = up high).
    public float RaiseSack { get; set; }

    // Turns to face the player and fidgets: called every frame while he's about.
    public void Watch(Vector3 player, float dt)
    {
        if (!gameObject.activeSelf) return;
        if (!Busy)
        {
            Vector3 to = player - transform.position;
            to.y = 0;
            if (to.sqrMagnitude > .01f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(to), dt * 4f);
        }
        laugh = Mathf.Max(0, laugh - dt);
        Pose();
    }

    private void Pose()
    {
        float time = Time.time;
        float shake = laugh > 0 ? Mathf.Min(1, laugh * 2) : 0;
        if (head != null)
            head.localRotation = headRest * Quaternion.Euler(-8f * Talk + 3f * Mathf.Sin(time * 1.4f) - 14f * shake * Mathf.Abs(Mathf.Sin(time * 14f)),
                6f * Mathf.Sin(time * .7f), 5f * Talk * Mathf.Sin(time * 19f));
        // left arm: holds the sack, lifts it up to show it off
        float lift = Mathf.Max(RaiseSack, raise);
        armL.localRotation = armLRest * Quaternion.Euler(-35f * RaiseSack, 0, -(10f + 95f * lift + 4f * Mathf.Sin(time * 1.3f) + 8f * shake * Mathf.Sin(time * 16f)));
        sack.localPosition = armL.localPosition + armL.localRotation * sackOffset;
        sack.localRotation = armL.localRotation * sackTurn;
        // right arm: throws, or hangs and sways (and waves about when he laughs)
        if (throwing || throwAngle > 0)
            armR.localRotation = armRRest * Quaternion.Euler(throwAngle, 0, 12f);
        else
            armR.localRotation = armRRest * Quaternion.Euler(10f * Talk * Mathf.Sin(time * 6f), 0, 10f + 60f * raise + 4f * Mathf.Sin(time * 1.2f + 1f) + 30f * shake);
        if (!Busy)
        {
            float breathe = 1f + .015f * Mathf.Sin(time * 2.2f) + .04f * shake * Mathf.Abs(Mathf.Sin(time * 14f));
            model.localScale = new Vector3(Scale, Scale * breathe, Scale);
        }
    }

    private void Squash(float k) => model.localScale = new Vector3(Scale / Mathf.Sqrt(k), Scale * k, Scale / Mathf.Sqrt(k));

    private void Puff(Vector3 at, int count, float size)
    {
        if (puff == null) return;
        var ps = new GameObject("Snow puff").AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ps.transform.position = at;
        var main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.duration = .2f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(.5f, 1f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(.8f, 2.6f);
        main.startSize = new ParticleSystem.MinMaxCurve(size * .5f, size);
        main.startColor = new Color(.95f, .97f, 1f, .9f);
        main.gravityModifier = .3f;
        main.stopAction = ParticleSystemStopAction.Destroy;
        var emission = ps.emission;
        emission.rateOverTime = 0;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0, (short)count) });
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Hemisphere;
        shape.radius = .4f;
        shape.rotation = new Vector3(-90, 0, 0);
        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
            new[] { new GradientAlphaKey(.9f, 0), new GradientAlphaKey(0, 1) });
        fade.color = g;
        var pr = ps.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = puff;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ps.Play();
    }
}
