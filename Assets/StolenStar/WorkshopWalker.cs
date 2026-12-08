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
    private bool wasGrounded = true;
    private const float StepLength = 1.15f;
    private const float StepVolume = .6f;
    public float Pitch { get; private set; }
    public float SpeedMultiplier { get; set; } = 1f; // e.g. 0.5 while wading through powder snow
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

    private void PlayStep(float loudness = 1)
    {
        if (StepOverride != null && StepOverride.Length > 0) PlayVaried(StepOverride, ref lastStep, StepVolume * loudness * StepOverrideVolume);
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
        Aim();
    }

    private void Aim() => eyes.transform.SetPositionAndRotation(transform.position + Vector3.up * 1.24f,
        transform.rotation * Quaternion.Euler(Pitch, 0, Roll));

    public void SetControl(bool active)
    {
        enabled = active;
        Cursor.lockState = active ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !active;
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
        if (body.isGrounded && verticalSpeed <= 0)
        {
            verticalSpeed = -2f;
            if (keys.spaceKey.wasPressedThisFrame)
            {
                verticalSpeed = 5.2f;
                if (JumpOverride != null && JumpOverride.Length > 0) PlayVaried(JumpOverride, ref lastJump, JumpOverrideVolume);
                else PlayVaried(jumps, ref lastJump, JumpVolume);
            }
        }
        verticalSpeed -= 17f * Time.deltaTime;
        var before = transform.position;
        IsMoving = movement.sqrMagnitude > .01f;
        UpdateStamina(IsMoving && keys.leftShiftKey.isPressed || IsMoving && keys.rightShiftKey.isPressed);
        float speed = 3.3f * SpeedMultiplier * (IsSprinting ? SprintMultiplier : 1f);
        var hit = body.Move((movement * speed + Vector3.up * verticalSpeed) * Time.deltaTime);
        if ((hit & CollisionFlags.Above) != 0 && verticalSpeed > 0) verticalSpeed = 0;
        Footsteps(before);
        Aim();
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
        if (grounded && !wasGrounded)
        {
            if (LandOverride != null && LandOverride.Length > 0) PlayVaried(LandOverride, ref lastLand, LandOverrideVolume);
            else PlayStep(1.2f); // landing from a jump
            strideLeft = StepLength;
        }
        else if (grounded)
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
        wasGrounded = grounded;
    }
}
