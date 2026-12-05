// Assets/Scripts/CameraLeanFollow.cs
//
// Когда персонаж бежит, анимация наклоняет туловище вперёд, а камера стоит на месте.
// Этот необязательный скрипт сдвигает камеру вслед за костью головы (только на величину наклона),
// поэтому голова и тело двигаются согласованно. Поворот камеры (мышь) не меняется.
// Повесьте на Capsule. Не нравится эффект: поставьте Strength = 0 или удалите компонент.

using UnityEngine;

public class CameraLeanFollow : MonoBehaviour
{
    [Tooltip("Animator персонажа. Пусто = найти внутри этого объекта.")]
    public Animator animator;

    [Tooltip("Камера игрока. Пусто = Main Camera.")]
    public Transform cameraTransform;

    [Tooltip("Насколько камера следует за наклоном головы по горизонтали: 0 = выкл, 1 = полностью.")]
    [Range(0f, 1f)] public float strength = 0.8f;

    [Tooltip("Насколько камера следует за подъёмом и опусканием головы (раскачка при беге). Обычно 0.")]
    [Range(0f, 1f)] public float verticalStrength = 0f;

    [Tooltip("Скорость сглаживания, больше = резче.")]
    [Min(1f)] public float smoothing = 14f;

    Transform head;
    Vector3 baseline;
    Vector3 smoothedOffset;
    Vector3 lastPosition;
    bool hasBaseline;

    // Что мы записали в камеру в прошлом кадре: нужно, чтобы убрать свой сдвиг, если PlayerMovement
    // не сбросил положение камеры (он отключается, пока открыт инвентарь или крафт)
    Vector3 lastBaseLocal;
    Vector3 lastWrittenLocal;
    bool hasWritten;

    void Start()
    {
        if (animator == null) animator = GetComponentInChildren<Animator>();
        if (cameraTransform == null && Camera.main != null) cameraTransform = Camera.main.transform;

        if (animator != null && animator.isHuman)
            head = animator.GetBoneTransform(HumanBodyBones.Head);

        if (head == null || cameraTransform == null)
        {
            Debug.LogWarning("[CameraLeanFollow] Не найдена кость головы или камера. Скрипт отключён.");
            enabled = false;
            return;
        }

        lastPosition = transform.position;
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        // Положение головы в системе координат капсулы
        Vector3 local = transform.InverseTransformPoint(head.position);

        float speed = (transform.position - lastPosition).magnitude / dt;
        lastPosition = transform.position;

        // Когда персонаж стоит, запоминаем «спокойное» положение головы. Наклон - это отклонение от него.
        if (!hasBaseline || speed < 0.1f)
        {
            baseline = hasBaseline ? Vector3.Lerp(baseline, local, 1f - Mathf.Exp(-8f * dt)) : local;
            hasBaseline = true;
        }

        Vector3 offset = local - baseline;
        offset.x *= strength;
        offset.z *= strength;
        offset.y *= verticalStrength;

        smoothedOffset = Vector3.Lerp(smoothedOffset, offset, 1f - Mathf.Exp(-smoothing * dt));

        // Обычно PlayerMovement каждый кадр заново ставит localPosition камеры, и сдвиг не накапливается.
        // Если он отключён, положение камеры осталось нашим с прошлого кадра: сначала убираем старый сдвиг.
        if (hasWritten && (cameraTransform.localPosition - lastWrittenLocal).sqrMagnitude < 1e-10f)
            cameraTransform.localPosition = lastBaseLocal;

        lastBaseLocal = cameraTransform.localPosition;
        cameraTransform.position += transform.TransformDirection(smoothedOffset);
        lastWrittenLocal = cameraTransform.localPosition;
        hasWritten = true;
    }
}
