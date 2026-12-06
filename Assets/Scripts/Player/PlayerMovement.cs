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
    [Tooltip("Высота капсулы в приседе. Минимум 2 * Radius (1.0). Рекомендуется 1.2-1.3.")]
    public float crouchHeight = 1f;
    [Tooltip("Сколько секунд занимает присед/вставание.")]
    public float crouchTransitionTime = 0.12f;

    [Header("Анимация прыжка")]
    [Tooltip("Сколько секунд после потери земли ещё считаем, что игрок стоит. Убирает мерцание Grounded на неровностях и по краям террейна, из-за которого анимация прыжка срабатывала сама.")]
    [Min(0f)] public float groundedGrace = 0.1f;
    [Tooltip("Сколько секунд держать параметр Jump = true после нажатия пробела, чтобы Animator успел начать прыжок.")]
    [Min(0.05f)] public float jumpAnimWindow = 0.12f;

    [Header("Диагностика")]
    [Tooltip("Писать в Console моменты касания земли и отрыва (для поиска проблем с прыжком).")]
    public bool debugJump = false;

    private CharacterController controller;
    private Animator animator;

    private float verticalVelocity;
    private float cameraPitch;
    private float standingHeight;
    private Vector3 standingCenter;
    private Vector3 cameraStartPosition;
    private float feetLocalY;
    private float currentHeight;

    private bool isCrouching;
    private bool lastGrounded;
    private float lastGroundedTime = float.NegativeInfinity;
    private float jumpAnimUntil = float.NegativeInfinity;

    private void Awake()
    {
        controller = GetComponent<CharacterController>();

        animator = GetComponentInChildren<Animator>();

        standingHeight = controller.height;
        standingCenter = controller.center;
        feetLocalY = standingCenter.y - standingHeight / 2f;   // уровень ног (локально), он не должен меняться при приседании
        currentHeight = standingHeight;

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
            jumpAnimUntil = Time.time + jumpAnimWindow;
            lastGroundedTime = float.NegativeInfinity;   // в анимации сразу «в воздухе»
        }

        verticalVelocity += gravity * Time.deltaTime;

        Vector3 movement = direction * currentSpeed;
        movement.y = verticalVelocity;

        controller.Move(movement * Time.deltaTime);

        if (debugJump && controller.isGrounded != lastGrounded)
        {
            lastGrounded = controller.isGrounded;
            Debug.Log("[Jump debug] t=" + Time.time.ToString("0.00") +
                      " grounded=" + lastGrounded +
                      " vy=" + verticalVelocity.ToString("0.00") +
                      " y=" + transform.position.y.ToString("0.000"));
        }

        UpdateAnimation(input, wantsRun);
    }

    private void HandleCrouch(bool crouch)
    {
        // Встать можно только если над головой есть место
        if (crouch)
            isCrouching = true;
        else if (isCrouching && CanStandUp())
            isCrouching = false;

        float targetHeight = isCrouching ? crouchHeight : standingHeight;

        // Размер капсулы меняем только когда он действительно меняется (не каждый кадр)
        if (!Mathf.Approximately(currentHeight, targetHeight))
        {
            float speed = Mathf.Abs(standingHeight - crouchHeight) / Mathf.Max(0.01f, crouchTransitionTime);
            currentHeight = Mathf.MoveTowards(currentHeight, targetHeight, speed * Time.deltaTime);

            controller.height = currentHeight;
            // Ноги остаются на том же уровне: центр смещается вниз вместе с макушкой
            controller.center = new Vector3(
                standingCenter.x,
                feetLocalY + currentHeight / 2f,
                standingCenter.z
            );
        }

        if (cameraTransform != null)
        {
            Vector3 position = cameraStartPosition;
            position.y -= standingHeight - currentHeight;
            cameraTransform.localPosition = position;
        }
    }

    private bool CanStandUp()
    {
        float distance = standingHeight - currentHeight;
        if (distance <= 0.001f)
            return true;

        float radius = controller.radius * 0.95f;
        Vector3 origin = transform.TransformPoint(new Vector3(
            standingCenter.x,
            feetLocalY + currentHeight - controller.radius,
            standingCenter.z));

        RaycastHit[] hits = Physics.SphereCastAll(origin, radius, Vector3.up, distance, ~0, QueryTriggerInteraction.Ignore);
        foreach (RaycastHit hit in hits)
        {
            if (hit.collider.transform.IsChildOf(transform))
                continue;   // свои коллайдеры игнорируем

            return false;
        }

        return true;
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

        // Стабильное «стою на земле»: короткие потери контакта (неровности, края террейна) не считаем
        bool touching = controller.isGrounded;
        if (touching) lastGroundedTime = Time.time;
        bool grounded = touching || Time.time - lastGroundedTime < groundedGrace;

        SetBoolParameter("Grounded", grounded);
        SetBoolParameter("Crouching", isCrouching);
        SetBoolParameter("Jump", Time.time < jumpAnimUntil);
        SetBoolParameter("FreeFall", !grounded && verticalVelocity < -0.1f);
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
