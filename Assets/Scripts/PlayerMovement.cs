
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(CharacterController))]
public class PlayerMovement : MonoBehaviour
{
    [Header("Movement")]
    public float walkSpeed = 5f;
    public float runSpeed = 8f;
    public float crouchSpeed = 2.5f;
    public float jumpHeight = 1.5f;
    public float gravity = -20f;

    [Header("Camera")]
    public Transform cameraTransform;
    public float mouseSensitivity = 0.15f;
    public float maxLookAngle = 85f;

    [Header("Crouch")]
    public float crouchHeight = 1f;

    private CharacterController controller;
    private Animator animator;

    private float verticalVelocity;
    private float cameraPitch;
    private float standingHeight;
    private Vector3 standingCenter;
    private Vector3 cameraStartPosition;

    private bool isCrouching;
    private bool isJumping;

    private void Awake()
    {
        controller = GetComponent<CharacterController>();

        animator = GetComponentInChildren<Animator>();

        standingHeight = controller.height;
        standingCenter = controller.center;

        if (cameraTransform == null && Camera.main != null)
            cameraTransform = Camera.main.transform;

        if (cameraTransform != null)
        {
            cameraStartPosition = cameraTransform.localPosition;
            cameraPitch = cameraTransform.localEulerAngles.x;

            if (cameraPitch > 180f)
                cameraPitch -= 360f;
        }

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        if (animator == null)
            Debug.LogError("Не найден Animator на персонаже!");
    }

    private void Update()
    {
        HandleCursor();

        if (Cursor.lockState == CursorLockMode.Locked)
            HandleMouseLook();

        HandleMovement();
    }

    private void HandleMovement()
    {
        if (Keyboard.current == null)
            return;

        Vector2 input = Vector2.zero;

        if (Keyboard.current.wKey.isPressed) input.y += 1;
        if (Keyboard.current.sKey.isPressed) input.y -= 1;
        if (Keyboard.current.aKey.isPressed) input.x -= 1;
        if (Keyboard.current.dKey.isPressed) input.x += 1;

        input = Vector2.ClampMagnitude(input, 1f);

        bool wantsCrouch = Keyboard.current.leftCtrlKey.isPressed ||
                           Keyboard.current.rightCtrlKey.isPressed;

        bool wantsRun = Keyboard.current.leftShiftKey.isPressed ||
                        Keyboard.current.rightShiftKey.isPressed;

        HandleCrouch(wantsCrouch);

        Vector3 forward = cameraTransform != null
            ? cameraTransform.forward
            : transform.forward;

        Vector3 right = cameraTransform != null
            ? cameraTransform.right
            : transform.right;

        forward.y = 0;
        right.y = 0;

        Vector3 direction =
            forward.normalized * input.y +
            right.normalized * input.x;

        direction = Vector3.ClampMagnitude(direction, 1f);

        float currentSpeed = walkSpeed;

        if (isCrouching)
            currentSpeed = crouchSpeed;
        else if (wantsRun)
            currentSpeed = runSpeed;

        if (controller.isGrounded && verticalVelocity < 0)
            verticalVelocity = -2f;

        if (controller.isGrounded &&
            Keyboard.current.spaceKey.wasPressedThisFrame &&
            !isCrouching)
        {
            verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
            isJumping = true;
        }

        verticalVelocity += gravity * Time.deltaTime;

        Vector3 movement = direction * currentSpeed;
        movement.y = verticalVelocity;

        controller.Move(movement * Time.deltaTime);

        UpdateAnimation(input, wantsRun);
    }

    private void HandleCrouch(bool crouch)
    {
        isCrouching = crouch;

        if (isCrouching)
        {
            controller.height = crouchHeight;
            controller.center = new Vector3(
                standingCenter.x,
                crouchHeight / 2f,
                standingCenter.z
            );
        }
        else
        {
            controller.height = standingHeight;
            controller.center = standingCenter;
        }

        if (cameraTransform != null)
        {
            Vector3 position = cameraStartPosition;
            if (isCrouching)
                position.y -= standingHeight - crouchHeight;

            cameraTransform.localPosition = position;
        }
    }

    private void HandleMouseLook()
    {
        if (Mouse.current == null || cameraTransform == null)
            return;

        Vector2 mouseDelta = Mouse.current.delta.ReadValue();

        transform.Rotate(
            Vector3.up,
            mouseDelta.x * mouseSensitivity
        );

        cameraPitch -= mouseDelta.y * mouseSensitivity;
        cameraPitch = Mathf.Clamp(
            cameraPitch,
            -maxLookAngle,
            maxLookAngle
        );

        cameraTransform.localRotation =
            Quaternion.Euler(cameraPitch, 0, 0);
    }

    private void HandleCursor()
    {
        if (Keyboard.current == null)
            return;

        if (Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        if (Mouse.current != null &&
            Mouse.current.leftButton.wasPressedThisFrame &&
            Cursor.lockState != CursorLockMode.Locked)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    private void UpdateAnimation(Vector2 input, bool wantsRun)
    {
        if (animator == null)
            return;

        float movementAmount = input.magnitude;

        float speedValue = 0f;

        if (movementAmount > 0.1f)
        {
            speedValue = wantsRun && !isCrouching ? 2f : 1f;

            if (isCrouching)
                speedValue = 0.5f;
        }

        SetFloatParameter("Speed", speedValue);
        SetFloatParameter("MotionSpeed", movementAmount);

        bool grounded = controller.isGrounded;

        SetBoolParameter("Grounded", grounded);
        SetBoolParameter("Jump", isJumping);
        SetBoolParameter("FreeFall", !grounded && verticalVelocity < -0.1f);

        if (grounded)
            isJumping = false;
    }

    private void SetFloatParameter(string name, float value)
    {
        foreach (AnimatorControllerParameter parameter in animator.parameters)
        {
            if (parameter.name == name ||
                parameter.name == "Motion Speed" && name == "MotionSpeed")
            {
                if (parameter.type == AnimatorControllerParameterType.Float)
                    animator.SetFloat(parameter.name, value);

                return;
            }
        }
    }

    private void SetBoolParameter(string name, bool value)
    {
        foreach (AnimatorControllerParameter parameter in animator.parameters)
        {
            if (parameter.name == name)
            {
                if (parameter.type == AnimatorControllerParameterType.Bool)
                    animator.SetBool(parameter.name, value);

                return;
            }
        }
    }
}
