using System;
using System.Collections.Generic;
using UnityEngine;

// Max, G.'s dog. He pops up out of the snow on the Howling Ledge (and on G.'s doorstep) and wants to play: stand still
// and he creeps closer, move and he freezes, walk at him and he hops back. If he gets right next to you he pulls one of
// your boots off, runs off along the ledge with it, drops it and dives back into the snow. HowlingLedge.cs runs the rules
// around him; places are LedgePath's (s, u).
internal sealed class LedgeDog : MonoBehaviour
{
    private enum State { Away, Rising, Stalking, Backing, Snatching, Running, Diving, Cosy }

    private const float SneakSpeed = 2.2f, RunSpeed = 7.4f, Reach = 1.05f, Lying = 3.05f;

    public Action<LedgeDog> Appeared, Stolen, Dropped, Dived, Shooed;
    public bool Out => state != State.Away;
    public bool Creeping { get; private set; }
    public bool Carrying => state == State.Running;
    public bool Resting => state == State.Cosy;
    public float S => s;
    public float Limit = LedgePath.Length;  // he doesn't go further along than this (nor does the boot)
    public Transform Mouth { get; private set; }

    private State state;
    private float s, u, yaw, wait, clock, age, moved, stride, crouch, hidden = 1, toS, toU, speed;
    private int shoos;
    private Transform body, head, jaw, tail, earL, earR;
    private readonly Transform[] legs = new Transform[4]; // front left, front right, back left, back right

    public static LedgeDog Create(Transform parent, Func<string, Transform, Transform> piece)
    {
        var dog = new GameObject("Max (G.'s dog)").AddComponent<LedgeDog>();
        dog.transform.SetParent(parent, false);
        dog.body = new GameObject("Dog").transform;
        dog.body.SetParent(dog.transform, false);
        Transform P(string name) => piece(name, dog.body);
        P("Dog body");
        dog.head = P("Dog head");
        dog.jaw = P("Dog jaw");
        dog.earL = P("Dog ear L");
        dog.earR = P("Dog ear R");
        dog.tail = P("Dog tail");
        string[] names = { "FL", "FR", "BL", "BR" };
        for (int i = 0; i < 4; i++) dog.legs[i] = P("Dog leg " + names[i]);
        foreach (var t in new[] { dog.jaw, dog.earL, dog.earR }) t.SetParent(dog.head, true);
        dog.Mouth = new GameObject("Mouth").transform;
        dog.Mouth.SetParent(dog.head, false);
        dog.Mouth.position = dog.body.TransformPoint(new Vector3(0, .53f, .58f));
        dog.Vanish(9f);
        return dog;
    }

    // Gone, and not back for a while.
    public void Vanish(float seconds)
    {
        state = State.Away;
        Creeping = false;
        wait = seconds;
        shoos = 0;
        hidden = 1;
        body.gameObject.SetActive(false);
    }

    public void ComeBackIn(float seconds) { if (state == State.Away) wait = seconds; }

    // After it's all over he lies down by the fire.
    public void Settle(float atS, float atU, Vector3 facing)
    {
        s = atS;
        u = atU;
        yaw = Mathf.Atan2(facing.x, facing.z) * Mathf.Rad2Deg;
        state = State.Cosy;
        Creeping = false;
        hidden = speed = 0;
        crouch = Lying;
        body.gameObject.SetActive(true);
        Pose(0); // (nobody ticks him until you're near)
    }

    private static float KeepU(float s, float u)
    {
        if (LedgePath.OnBridge(s, .8f)) return Mathf.Clamp(u, -.45f, .45f);
        if (s < 1f) return Mathf.Clamp(u, -5.5f, 4.2f);
        float half = LedgePath.Half(s) - .55f;
        return Mathf.Clamp(u, -half, half);
    }

    private float KeepS(float s) => Mathf.Clamp(s, -20f, Mathf.Min(LedgePath.Length - 3f, Limit));

    // One frame. (ps, pu) is where you are, still whether you're standing still, free whether he may come out now.
    public void Tick(float dt, float ps, float pu, bool still, bool free, float[] rocks, float rockU)
    {
        clock += dt;
        age += dt;
        Creeping = false;
        float ds = ps - s, du = pu - u, far = new Vector2(ds, du).magnitude, was = speed;
        speed = 0;
        switch (state)
        {
            case State.Away:
                if (!free) return;
                wait -= dt;
                if (wait > 0) return;
                // up out of the snow, usually behind you
                float side = UnityEngine.Random.value < .7f ? -1 : 1, gap = UnityEngine.Random.Range(8.5f, 11f);
                float at = ps + side * gap;
                if (at < -17f || at > Mathf.Min(LedgePath.Length - 4f, Limit)) at = ps - side * gap;
                while (LedgePath.OnBridge(at, 1.5f)) at += side;
                s = KeepS(at);
                u = KeepU(s, UnityEngine.Random.Range(-1.6f, 1.6f));
                yaw = YawTo(ps - s, pu - u);
                state = State.Rising;
                age = 0;
                shoos = 0;
                body.gameObject.SetActive(true);
                Appeared?.Invoke(this);
                break;

            case State.Rising:
                hidden = Mathf.Clamp01(1 - age / .45f);
                if (age > .8f) { state = State.Stalking; age = 0; }
                break;

            case State.Stalking:
                if (!free || age > 34f || far > 26f) { Dive(); break; }
                Turn(YawTo(ds, du), dt, 7f);
                if (still)
                {
                    moved = 0;
                    Creeping = true;
                    Go(ds, du, SneakSpeed * Mathf.Clamp01(age * 2f), dt, rocks, rockU);
                    if (far < Reach) { state = State.Snatching; age = 0; }
                }
                else
                {
                    moved += dt;
                    if (far < 2.6f && moved > .15f)
                    {
                        // too close for comfort: hop back a bit
                        if (++shoos >= 3) { Shooed?.Invoke(this); Dive(); break; }
                        state = State.Backing;
                        age = 0;
                        toS = KeepS(s - Mathf.Sign(ds == 0 ? 1 : ds) * 5.5f);
                        toU = 0;
                        Shooed?.Invoke(this);
                    }
                    else if (far > 9.5f && moved > .4f) Go(ds, du, 4.6f, dt, rocks, rockU); // keeps up from a distance
                }
                break;

            case State.Backing:
                Go(toS - s, toU - u, 6f, dt, rocks, rockU);
                Turn(YawTo(toS - s, toU - u), dt, 12f);
                if (Mathf.Abs(toS - s) < .5f || age > 1.3f) { state = State.Stalking; age = Mathf.Min(age, 1f); moved = 0; }
                break;

            case State.Snatching:
                Turn(YawTo(ds, du), dt, 14f);
                if (age < .4f) break;
                if (far > 1.9f || !free) { state = State.Stalking; age = 1; break; } // you hopped away just in time
                // he's got it! Off with it, to somewhere further along (never onto a bridge)
                float way = UnityEngine.Random.value < .5f ? -1 : 1, run = UnityEngine.Random.Range(13f, 19f);
                bool on = ps > 1f;
                float low = on ? 5f : -16f, high = on ? Mathf.Min(LedgePath.Length - 5f, Limit) : 16f;
                if (ps + way * run < low || ps + way * run > high) way = -way;
                toS = Mathf.Clamp(ps + way * run, low, high);
                while (LedgePath.OnBridge(toS, 2f)) toS += way;
                toU = KeepU(toS, UnityEngine.Random.Range(-.6f, .9f));
                state = State.Running;
                age = 0;
                Stolen?.Invoke(this);
                break;

            case State.Running:
                Go(toS - s, toU - u, RunSpeed, dt, rocks, rockU);
                Turn(YawTo(toS - s, toU - u), dt, 14f);
                if (Mathf.Abs(toS - s) < .35f || age > 6f) { Dropped?.Invoke(this); Dive(); }
                break;

            case State.Diving:
                hidden = Mathf.Clamp01((age - .15f) / .4f);
                if (age > .6f) { Vanish(UnityEngine.Random.Range(9f, 14f)); return; }
                break;
        }
        if (speed == 0) speed = Mathf.Lerp(was, 0, dt * 14f);
        Pose(dt);
    }

    private void Dive()
    {
        state = State.Diving;
        age = 0;
        Creeping = false;
        Dived?.Invoke(this);
    }

    // The direction, in the world, of a step of (ds, du).
    private float YawTo(float ds, float du)
    {
        var d = LedgePath.Along(s) * ds - LedgePath.Out(s) * du;
        return d.sqrMagnitude < .0001f ? yaw : Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
    }

    private void Turn(float to, float dt, float quick) => yaw = Mathf.LerpAngle(yaw, to, 1 - Mathf.Exp(-quick * dt));

    private void Go(float ds, float du, float pace, float dt, float[] rocks, float rockU)
    {
        float far = new Vector2(ds, du).magnitude;
        if (far < .01f) return;
        speed = pace;
        float step = Mathf.Min(far, pace * dt);
        s = KeepS(s + ds / far * step);
        u += du / far * step;
        // round the rocks, on whichever side he's on
        foreach (float r in rocks)
            if (Mathf.Abs(s - r) < 1.9f && Mathf.Abs(u - rockU) < 1.45f)
                u = Mathf.MoveTowards(u, u < rockU ? rockU - 1.5f : rockU + 1.5f, dt * (pace + 3f));
        u = Mathf.MoveTowards(u, KeepU(s, u), dt * 9f);
    }

    private void Pose(float dt)
    {
        float t = Time.time;
        crouch = Mathf.MoveTowards(crouch, state == State.Cosy ? Lying : Creeping || state == State.Snatching ? 1f : state == State.Stalking ? .45f : 0, dt * 5f);
        stride += speed * dt * (speed > 5f ? 4.2f : 7f);
        float swing = Mathf.Clamp01(speed / 2f) * (speed > 5f ? 48f : 24f), hop = speed > 5f ? Mathf.Abs(Mathf.Sin(stride)) * .16f : 0;
        var at = LedgePath.At(s, u, .03f + hop - .11f * crouch - hidden * .95f);
        transform.SetPositionAndRotation(at, Quaternion.Euler(0, yaw, 0));
        transform.localScale = Vector3.one * 1.25f;
        body.localRotation = Quaternion.Euler(hidden > 0 && state == State.Diving ? 55f * hidden : -40f * hidden + (state == State.Cosy ? 0 : 4f * crouch) + (speed > 5f ? 9f * Mathf.Cos(stride) : 0), 0, 0);
        for (int i = 0; i < 4; i++)
        {
            // trotting it's diagonal pairs, running it's front and back
            float phase = speed > 5f ? (i < 2 ? 0 : 2.4f) + i % 2 * .35f : (i == 0 || i == 3 ? 0 : Mathf.PI);
            float bend = (i < 2 ? -1 : 1) * (state == State.Cosy ? 74f * Mathf.Min(1, crouch) : 26f * crouch);
            legs[i].localRotation = Quaternion.Euler(swing * Mathf.Sin(stride + phase) + bend, 0, 0);
        }
        bool tug = state == State.Snatching;
        head.localRotation = Quaternion.Euler(tug ? 24f + 10f * Mathf.Sin(t * 34f) : (state == State.Cosy ? 4f : 14f * Mathf.Min(1, crouch)) - (state == State.Running ? 14f : 0) + 3f * Mathf.Sin(t * 2.1f),
            tug ? 12f * Mathf.Sin(t * 27f) : 7f * Mathf.Sin(t * 1.3f), state == State.Stalking && !Creeping ? 13f * Mathf.Sin(t * .8f) : 0);
        jaw.localRotation = Quaternion.Euler(state == State.Running ? 20f : 7f + 5f * Mathf.Sin(t * 11f), 0, 0);
        float flap = speed > 5f ? 26f * Mathf.Sin(stride * 2) : 5f * Mathf.Sin(t * 3f);
        earL.localRotation = Quaternion.Euler(0, 0, flap);
        earR.localRotation = Quaternion.Euler(0, 0, -flap);
        float wag = state == State.Cosy ? 5f : Creeping ? 9f : 17f;
        tail.localRotation = Quaternion.Euler(Creeping ? -38f : 0, 0, 30f * Mathf.Sin(t * wag));
    }

    public void Rest(float dt) { speed = 0; Pose(dt); }
}
