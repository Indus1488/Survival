// Assets/Scripts/LocomotionDirectionDriver.cs
//
// Считает, куда персонаж движется относительно того, КУДА ОН СМОТРИТ (вперёд, назад, влево, вправо
// и диагонали), и передаёт это в параметры Animator MoveX / MoveY. Эти параметры управляют
// 8-направленным Blend Tree (создаётся инструментом Survival -> 8-направленное движение).
//
// Скрипт только читает движение (по смещению объекта) и пишет в Animator.
// PlayerMovement, камера и инвентарь не затрагиваются.
// Повесьте на тот же объект, что и Animator, или на родителя (например, Capsule).

using UnityEngine;

public class LocomotionDirectionDriver : MonoBehaviour
{
    [Tooltip("Animator персонажа. Пусто = найти внутри этого объекта.")]
    public Animator animator;

    [Tooltip("Объект, который реально двигается (обычно Capsule с CharacterController). Пусто = найти автоматически.")]
    public Transform movementRoot;

    [Tooltip("Относительно чего считать «вперёд». Пусто = трансформ модели с Animator.")]
    public Transform facing;

    public string paramX = "MoveX";
    public string paramY = "MoveY";

    [Tooltip("Сглаживание переходов между направлениями, секунды.")]
    [Min(0f)] public float dampTime = 0.08f;

    [Tooltip("Скорость выше этого значения считается рывком/телепортом и игнорируется.")]
    [Min(1f)] public float maxSpeed = 15f;

    [Header("Для настройки (только чтение во время игры)")]
    [Tooltip("Текущая горизонтальная скорость, м/с. Посмотрите значения при ходьбе и беге: их нужно ввести в инструменте.")]
    public float measuredSpeed;

    int hashX, hashY;
    bool hasParams;
    Vector3 lastPos;
    Vector2 current;
    Vector2 currentVelocity;

    void Awake()
    {
        if (animator == null) animator = GetComponentInChildren<Animator>();
        if (animator == null)
        {
            Debug.LogWarning("[LocomotionDirectionDriver] Animator не найден.");
            enabled = false;
            return;
        }

        if (movementRoot == null)
        {
            var cc = GetComponentInParent<CharacterController>();
            movementRoot = cc != null ? cc.transform : transform;
        }
        if (facing == null) facing = animator.transform;

        hashX = Animator.StringToHash(paramX);
        hashY = Animator.StringToHash(paramY);

        foreach (var p in animator.parameters)
            if (p.name == paramX) hasParams = true;

        if (!hasParams)
            Debug.LogWarning("[LocomotionDirectionDriver] В Animator нет параметра \"" + paramX + "\". " +
                             "Сначала примените инструмент Survival -> 8-направленное движение.");

        lastPos = movementRoot.position;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        Vector3 velocity = (movementRoot.position - lastPos) / dt;
        lastPos = movementRoot.position;
        velocity.y = 0f;

        if (velocity.magnitude > maxSpeed) velocity = Vector3.zero;
        measuredSpeed = velocity.magnitude;

        // Скорость в системе координат персонажа: x = вправо, z = вперёд
        Vector3 local = facing.InverseTransformDirection(velocity);
        Vector2 target = new Vector2(local.x, local.z);
        if (target.magnitude < 0.05f) target = Vector2.zero;

        current = dampTime > 0f
            ? Vector2.SmoothDamp(current, target, ref currentVelocity, dampTime)
            : target;

        if (!hasParams) return;
        animator.SetFloat(hashX, current.x);
        animator.SetFloat(hashY, current.y);
    }
}
