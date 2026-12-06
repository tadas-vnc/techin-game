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
    }

    private void PlayStep(float loudness = 1) => PlayVaried(steps, ref lastStep, StepVolume * loudness);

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
        transform.rotation * Quaternion.Euler(Pitch, 0, 0));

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
        transform.Rotate(0, delta.x * .10f, 0);
        Pitch = Mathf.Clamp(Pitch - delta.y * .10f, -85, 85);
        var movement = Vector3.ClampMagnitude(transform.right * ((keys.dKey.isPressed ? 1 : 0) - (keys.aKey.isPressed ? 1 : 0))
            + transform.forward * ((keys.wKey.isPressed ? 1 : 0) - (keys.sKey.isPressed ? 1 : 0)), 1);
        if (body.isGrounded && verticalSpeed <= 0)
        {
            verticalSpeed = -2f;
            if (keys.spaceKey.wasPressedThisFrame)
            {
                verticalSpeed = 5.2f;
                PlayVaried(jumps, ref lastJump, JumpVolume);
            }
        }
        verticalSpeed -= 17f * Time.deltaTime;
        var before = transform.position;
        IsMoving = movement.sqrMagnitude > .01f;
        var hit = body.Move((movement * 3.3f * SpeedMultiplier + Vector3.up * verticalSpeed) * Time.deltaTime);
        if ((hit & CollisionFlags.Above) != 0 && verticalSpeed > 0) verticalSpeed = 0;
        Footsteps(before);
        Aim();
    }

    private void Footsteps(Vector3 before)
    {
        bool grounded = body.isGrounded;
        if (grounded && !wasGrounded)
        {
            PlayStep(1.2f); // landing from a jump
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
