using UnityEngine;
using UnityEngine.InputSystem;

internal sealed class WorkshopWalker : MonoBehaviour
{
    private CharacterController body;
    private Camera eyes;
    private float verticalSpeed;
    public float Pitch { get; private set; }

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
            verticalSpeed = keys.spaceKey.wasPressedThisFrame ? 5.2f : -2f;
        verticalSpeed -= 17f * Time.deltaTime;
        var hit = body.Move((movement * 3.3f + Vector3.up * verticalSpeed) * Time.deltaTime);
        if ((hit & CollisionFlags.Above) != 0 && verticalSpeed > 0) verticalSpeed = 0;
        Aim();
    }
}
