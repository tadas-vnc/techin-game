using UnityEngine;
using UnityEngine.InputSystem;

internal sealed class WorkshopWalker : MonoBehaviour
{
    private CharacterController body;
    private Camera eyes;
    private float verticalSpeed;
    private AudioSource feet;
    private AudioClip[] steps;
    private float strideLeft = StepLength * .5f;
    private AudioClip[] jumps;
    private int lastStep = -1;
    private int lastJump = -1;
    private const float JumpVolume = .3f; // jump takes are ~2-3x hotter than the footstep takes
    // Off the ground for less than this doesn't count as a fall: you can still jump, and touching down is silent.
    private const float AirGrace = .12f;
    private float airTime;
    private bool jumping;
    private const float StepLength = 1.15f;
    private const float StepVolume = .6f;
    public float Pitch { get; private set; }
    public float SpeedMultiplier { get; set; } = 1f; // e.g. 0.5 while wading through powder snow
    public float Hobble { get; set; } = 1f; // another one on top of that: hopping along without one of your boots
    public bool IsMoving { get; private set; }
    public bool Confused { get; set; }  // mouse look and WASD flipped (the Muddle Maze signs)
    public float Roll { get; set; }     // camera tilt in degrees, for woozy effects

    // Sprinting: hold Shift while moving. Stamina drains while sprinting and refills after a short rest;
    // run it dry and you have to get some back before you can sprint again.
    private const float SprintMultiplier = 1.65f;
    private const float StaminaDrain = 1f / 4.5f;   // a full bar lasts 4.5 s of sprinting
    private const float StaminaRefill = 1f / 3f;    // and refills in 3 s
    private const float RefillDelay = .7f;
    private const float RecoverAt = .35f;           // after running dry, sprinting comes back at this much
    private float restTimer;
    public float Stamina { get; private set; } = 1f;
    public bool Exhausted { get; private set; }
    public bool IsSprinting { get; private set; }

    public void Initialize(Camera camera)
    {
        eyes = camera;
        body = gameObject.AddComponent<CharacterController>();
        body.height = 1.48f;
        body.radius = .25f;
        body.center = Vector3.up * .74f;
        body.stepOffset = .22f;
        body.skinWidth = .035f;
        eyes.nearClipPlane = .05f;
        eyes.orthographic = false;

        steps = Resources.LoadAll<AudioClip>("Footsteps");
        jumps = Resources.LoadAll<AudioClip>("Jump");
        woodSteps = Resources.LoadAll<AudioClip>("Wood/Steps");
        woodJumps = Resources.LoadAll<AudioClip>("Wood/Jump");
        woodLandings = Resources.LoadAll<AudioClip>("Wood/Land");
        feet = gameObject.AddComponent<AudioSource>();
        feet.playOnAwake = false;
        feet.spatialBlend = 0;
        StaminaBar.Create(this);
    }

    // Replaces the snowy footsteps while set (e.g. boots on bare rock inside the cave).
    public AudioClip[] StepOverride { get; set; }
    public float StepOverrideVolume { get; set; } = 1f;
    // Same for the jump take-off and the landing (null = snow jump / a louder footstep).
    public AudioClip[] JumpOverride { get; set; }
    public float JumpOverrideVolume { get; set; } = 1f;
    public AudioClip[] LandOverride { get; set; }
    public float LandOverrideVolume { get; set; } = 1f;
    private int lastLand = -1;

    // Boots on wood: G.'s crates in Smog Hollow. Looked up whenever a sound is due, so it always matches
    // what's underfoot at that moment, even when hopping from snow to crate and back.
    private const float WoodStepVolume = .5f, WoodJumpVolume = .3f, WoodLandVolume = .4f;
    private AudioClip[] woodSteps, woodJumps, woodLandings;

    private bool OnWood() =>
        Physics.SphereCast(transform.position + Vector3.up * .35f, .24f, Vector3.down, out var hit, .4f, ~0, QueryTriggerInteraction.Ignore)
        && hit.collider.name.StartsWith("Smoke | Crates");

    private void PlayStep(float loudness = 1)
    {
        if (OnWood()) PlayVaried(woodSteps, ref lastStep, StepVolume * loudness * WoodStepVolume);
        else if (StepOverride != null && StepOverride.Length > 0) PlayVaried(StepOverride, ref lastStep, StepVolume * loudness * StepOverrideVolume);
        else PlayVaried(steps, ref lastStep, StepVolume * loudness);
    }

    // Never repeats the previous clip back to back, with a little pitch and volume drift so takes don't sound canned.
    private void PlayVaried(AudioClip[] clips, ref int last, float volume)
    {
        if (clips.Length == 0) return;
        int pick = Random.Range(0, clips.Length);
        if (clips.Length > 1 && pick == last) pick = (pick + 1 + Random.Range(0, clips.Length - 1)) % clips.Length;
        last = pick;
        feet.pitch = Random.Range(.9f, 1.1f);
        feet.PlayOneShot(clips[pick], volume * Random.Range(.85f, 1f) * WorkshopTitleMenu.SfxVolume);
    }

    public void Place(Vector3 position, Quaternion rotation, float pitch)
    {
        body.enabled = false;
        transform.SetPositionAndRotation(position, Quaternion.Euler(0, rotation.eulerAngles.y, 0));
        body.enabled = true;
        Pitch = Mathf.Clamp(pitch, -85, 85);
        verticalSpeed = 0;
        airTime = 0;
        jumping = false;
        Aim();
    }

    // Moved along by whatever you're standing on (a drifting ice floe). Pressed down onto it too, so you
    // stay grounded and can still jump off it.
    public void Carry(Vector3 delta)
    {
        if (!enabled || body == null || !body.enabled) return;
        body.Move(delta + Vector3.down * .02f);
        Aim();
    }

    private void Aim() => eyes.transform.SetPositionAndRotation(transform.position + Vector3.up * 1.24f,
        transform.rotation * Quaternion.Euler(Pitch, 0, Roll));

    public void SetControl(bool active)
    {
        enabled = active;
        MouseGrab.Set(active);
    }

    private void Update()
    {
        if (Time.timeScale == 0 || Keyboard.current == null) return;
        var keys = Keyboard.current;
        var delta = Mouse.current?.delta.ReadValue() ?? Vector2.zero;
        float flip = Confused ? -1f : 1f;
        delta *= flip;
        transform.Rotate(0, delta.x * .10f, 0);
        Pitch = Mathf.Clamp(Pitch - delta.y * .10f, -85, 85);
        var movement = Vector3.ClampMagnitude(transform.right * ((keys.dKey.isPressed ? 1 : 0) - (keys.aKey.isPressed ? 1 : 0))
            + transform.forward * ((keys.wKey.isPressed ? 1 : 0) - (keys.sKey.isPressed ? 1 : 0)), 1) * flip;
        bool standing = body.isGrounded && verticalSpeed <= 0;
        if (standing) verticalSpeed = -2f;
        if (keys.spaceKey.wasPressedThisFrame && (standing || !jumping && airTime < AirGrace))
        {
            verticalSpeed = 5.2f;
            jumping = true;
            if (OnWood()) PlayVaried(woodJumps, ref lastJump, WoodJumpVolume);
            else if (JumpOverride != null && JumpOverride.Length > 0) PlayVaried(JumpOverride, ref lastJump, JumpOverrideVolume);
            else PlayVaried(jumps, ref lastJump, JumpVolume);
        }
        if (TouchControls.On && TouchControls.Stick != Vector2.zero)
            movement = (transform.right * TouchControls.Stick.x + transform.forward * TouchControls.Stick.y) * flip;
        verticalSpeed -= 17f * Time.deltaTime;
        var before = transform.position;
        IsMoving = movement.sqrMagnitude > .01f;
        UpdateStamina(IsMoving && keys.leftShiftKey.isPressed || IsMoving && keys.rightShiftKey.isPressed);
        float speed = 3.3f * SpeedMultiplier * Hobble * (IsSprinting ? SprintMultiplier : 1f);
        var hit = body.Move((movement * speed + Vector3.up * verticalSpeed) * Time.deltaTime);
        if ((hit & CollisionFlags.Above) != 0 && verticalSpeed > 0) verticalSpeed = 0;
        if (standing && !jumping && !body.isGrounded) StickToSlope(before);
        Footsteps(before);
        Aim();
    }

    // Walking down a steep slope outruns the fall and leaves the boots skipping along in the air.
    // Pull them back down, but only as far as a walkable slope could have dropped, so ledges still drop you.
    private void StickToSlope(Vector3 before)
    {
        var moved = transform.position - before;
        moved.y = 0;
        const float lift = .35f, radius = .24f;
        float reach = moved.magnitude * 1.2f + .06f;
        if (Physics.SphereCast(transform.position + Vector3.up * lift, radius, Vector3.down, out var hit, lift - radius + reach, ~0, QueryTriggerInteraction.Ignore)
            && hit.normal.y > .6f)
            body.Move(Vector3.down * reach);
    }

    private void UpdateStamina(bool wantsSprint)
    {
        IsSprinting = wantsSprint && !Exhausted && Stamina > 0;
        if (IsSprinting)
        {
            Stamina = Mathf.Max(0, Stamina - StaminaDrain * Time.deltaTime);
            restTimer = RefillDelay;
            if (Stamina <= 0) { Exhausted = true; IsSprinting = false; }
            return;
        }
        restTimer -= Time.deltaTime;
        if (restTimer <= 0) Stamina = Mathf.Min(1, Stamina + StaminaRefill * Time.deltaTime);
        if (Exhausted && Stamina >= RecoverAt) Exhausted = false;
    }

    private void OnDisable() => IsSprinting = false;

    private void Footsteps(Vector3 before)
    {
        bool grounded = body.isGrounded;
        if (grounded && (jumping && verticalSpeed <= 0 || airTime >= AirGrace))
        {
            if (OnWood()) PlayVaried(woodLandings, ref lastLand, WoodLandVolume);
            else if (LandOverride != null && LandOverride.Length > 0) PlayVaried(LandOverride, ref lastLand, LandOverrideVolume);
            else PlayStep(1.2f); // landing from a jump
            strideLeft = StepLength;
        }
        else if (grounded || !jumping && airTime < AirGrace)
        {
            var moved = transform.position - before;
            moved.y = 0;
            strideLeft -= moved.magnitude;
            if (strideLeft <= 0)
            {
                PlayStep();
                strideLeft += StepLength;
            }
            // Standing still: the next step lands soon after moving again, not a full stride later.
            if (moved.sqrMagnitude < 1e-8f) strideLeft = Mathf.Min(strideLeft, StepLength * .35f);
        }
        if (grounded)
        {
            airTime = 0;
            if (verticalSpeed <= 0) jumping = false;
        }
        else airTime += Time.deltaTime;
    }
}
