// Assets/Scripts/Player/PlayerActionAnimator.cs
//
// Анимации действий игрока: добыча киркой и подбирание предметов.
// Вешается на Capsule (объект игрока). Всё управляется из кода, переходы в Animator не нужны.
//
// Как работает:
//   - в Animator Controller есть слой "Actions" с маской верхней части тела (его создаёт инструмент
//     Survival -> Анимации -> Прыжок, добыча и подбор). Ноги продолжают играть ходьбу, руки и корпус
//     играют действие;
//   - PlayMining / PlayPickup запускают состояние слоя через CrossFade и в нужный момент анимации
//     вызывают переданное действие (удар по ресурсу попадает ровно в момент удара киркой,
//     предметы попадают в инвентарь в момент, когда рука берёт предмет);
//   - если слоя или клипов нет (инструмент не запускали), методы возвращают false, а вызывающий код
//     выполняет действие сразу, как раньше. Игра не ломается.
//
// Если момент удара или подбора не совпадает с картинкой, поменяйте Mining Impact Time
// и Pickup Grab Time (доля длительности анимации, от 0 до 1) прямо в Inspector.

using System;
using UnityEngine;

public class PlayerActionAnimator : MonoBehaviour
{
    [Header("Ссылки (если пусто — найдутся сами)")]
    public Animator animator;
    public PlayerStats stats;

    [Header("Клипы (заполняет инструмент настройки)")]
    [Tooltip("Нужны только для расчёта длительности. Сами клипы лежат в слое Actions контроллера.")]
    public AnimationClip miningClip;
    public AnimationClip pickupClip;

    [Header("Добыча киркой")]
    [Tooltip("Сколько секунд занимает один замах. Скорость анимации подгоняется под это значение.")]
    [Min(0.2f)] public float miningSwingTime = 0.9f;
    [Tooltip("В какой момент замаха ресурс получает удар: 0.5 = на середине анимации.")]
    [Range(0.1f, 0.95f)] public float miningImpactTime = 0.5f;

    [Header("Подбирание")]
    [Tooltip("Сколько секунд занимает подбирание. Скорость анимации подгоняется под это значение.")]
    [Min(0.2f)] public float pickupTime = 1.1f;
    [Tooltip("В какой момент рука берёт предмет и он попадает в инвентарь: 0.5 = на середине анимации.")]
    [Range(0.1f, 0.95f)] public float pickupGrabTime = 0.5f;

    [Header("Плавность")]
    [Min(0f)] public float blendIn = 0.1f;
    [Min(0f)] public float blendOut = 0.2f;
    [Tooltip("Если следующий замах начался в течение этого времени после конца предыдущего, руки не опускаются.")]
    [Min(0f)] public float chainGrace = 0.15f;
    [Tooltip("Если игрок оторвался от земли (прыжок, падение) дольше этого времени, действие отменяется.")]
    [Min(0f)] public float cancelAirTime = 0.2f;

    [Header("Имена в Animator (их создаёт инструмент настройки)")]
    public string layerName = "Actions";
    public string emptyState = "Empty";
    public string miningState = "Mine";
    public string pickupState = "Pickup";
    public string speedParameter = "ActionSpeed";

    enum Kind { None, Mining, Pickup }

    Kind current = Kind.None;
    float startTime;
    float duration;
    float actionAt;          // момент (в секундах от начала), когда срабатывает действие
    bool actionDone;
    Action pending;

    CharacterController controller;
    int layer = -1;
    int emptyHash, miningHash, pickupHash, speedHash;
    bool hasSpeedParameter;
    float airTime;

    /// <summary>Слой и состояния найдены, анимации можно играть.</summary>
    public bool IsReady { get { return layer >= 0; } }

    /// <summary>Сейчас играет добыча или подбор.</summary>
    public bool IsBusy { get { return current != Kind.None; } }

    void Awake()
    {
        if (animator == null) animator = GetComponentInChildren<Animator>();
        if (stats == null) stats = GetComponent<PlayerStats>();
        controller = GetComponent<CharacterController>();

        if (animator == null)
        {
            Debug.LogWarning("[PlayerActionAnimator] Animator не найден: анимации действий отключены.", this);
            return;
        }

        layer = animator.GetLayerIndex(layerName);
        if (layer < 0)
        {
            Debug.LogWarning("[PlayerActionAnimator] В Animator нет слоя \"" + layerName + "\". " +
                             "Запустите Survival -> Анимации -> Прыжок, добыча и подбор. " +
                             "Пока что добыча и подбор работают без анимации.", this);
            return;
        }

        emptyHash = Animator.StringToHash(emptyState);
        miningHash = Animator.StringToHash(miningState);
        pickupHash = Animator.StringToHash(pickupState);
        speedHash = Animator.StringToHash(speedParameter);

        if (!animator.HasState(layer, miningHash) || !animator.HasState(layer, pickupHash) ||
            !animator.HasState(layer, emptyHash))
        {
            Debug.LogWarning("[PlayerActionAnimator] В слое \"" + layerName + "\" нет состояний \"" + emptyState +
                             "\", \"" + miningState + "\" или \"" + pickupState + "\". " +
                             "Запустите инструмент настройки ещё раз.", this);
            layer = -1;
            return;
        }

        foreach (var p in animator.parameters)
            if (p.name == speedParameter && p.type == AnimatorControllerParameterType.Float)
                hasSpeedParameter = true;

        animator.SetLayerWeight(layer, 1f);
    }

    void OnDisable()
    {
        Cancel();
    }

    // ================== ДОБЫЧА ==================

    /// <summary>
    /// Запускает замах киркой. onImpact вызывается в момент удара (Mining Impact Time).
    /// Возвращает false, если анимацию сейчас сыграть нельзя. Если при этом IsReady == false (слоя нет),
    /// вызывающий код бьёт сразу, как раньше; если IsReady == true, удар просто пропускается до следующего кадра.
    /// swingDuration - сколько секунд длится замах (для паузы между ударами).
    /// </summary>
    public bool PlayMining(Action onImpact, out float swingDuration)
    {
        swingDuration = 0f;
        if (!CanStart(Kind.Mining)) return false;

        float length = miningClip != null ? miningClip.length : miningSwingTime;
        Begin(Kind.Mining, miningHash, length, miningSwingTime, miningImpactTime, onImpact);
        swingDuration = miningSwingTime;
        return true;
    }

    // ================== ПОДБИРАНИЕ ==================

    /// <summary>
    /// Запускает подбирание. onGrab вызывается ровно один раз: в момент, когда рука берёт предмет
    /// (Pickup Grab Time), либо сразу, если подбирание прервали (предмет не теряется).
    /// Возвращает false, если анимацию сейчас сыграть нельзя. Если при этом IsReady == false (слоя нет),
    /// вызывающий код подбирает сразу, как раньше; если IsReady == true, нажатие E пропускается.
    /// </summary>
    public bool PlayPickup(Action onGrab)
    {
        if (!CanStart(Kind.Pickup)) return false;

        float length = pickupClip != null ? pickupClip.length : pickupTime;
        Begin(Kind.Pickup, pickupHash, length, pickupTime, pickupGrabTime, onGrab);
        return true;
    }

    // ================== ОБЩЕЕ ==================

    bool CanStart(Kind kind)
    {
        if (!IsReady) return false;
        if (stats != null && stats.IsDead) return false;
        if (controller != null && !controller.isGrounded) return false;

        if (current == Kind.None) return true;

        // Серию ударов можно продолжать сразу после конца предыдущего замаха
        return current == Kind.Mining && kind == Kind.Mining && Time.time >= startTime + duration - 0.02f;
    }

    void Begin(Kind kind, int stateHash, float clipLength, float wantedTime, float moment, Action action)
    {
        // Предыдущее незавершённое действие не теряем (подбирание прерывается и отдаёт предмет)
        if (pending != null && current == Kind.Pickup) FireAction();

        if (hasSpeedParameter)
            animator.SetFloat(speedHash, Mathf.Clamp(clipLength / Mathf.Max(0.1f, wantedTime), 0.3f, 3f));

        animator.CrossFadeInFixedTime(stateHash, blendIn, layer, 0f);

        current = kind;
        startTime = Time.time;
        duration = wantedTime;
        actionAt = wantedTime * moment;
        actionDone = false;
        pending = action;
    }

    void Update()
    {
        if (current == Kind.None) return;

        if (stats != null && stats.IsDead)
        {
            Cancel();
            return;
        }

        // Прыжок или падение отменяют действие
        bool grounded = controller == null || controller.isGrounded;
        airTime = grounded ? 0f : airTime + Time.deltaTime;
        if (airTime > cancelAirTime)
        {
            Cancel();
            return;
        }

        float t = Time.time - startTime;

        if (!actionDone && t >= actionAt)
            FireAction();

        if (t >= duration + chainGrace)
            Stop();
    }

    void FireAction()
    {
        actionDone = true;
        var action = pending;
        pending = null;
        if (action != null) action();
    }

    void Stop()
    {
        current = Kind.None;
        pending = null;
        if (animator != null && IsReady && animator.isActiveAndEnabled)
            animator.CrossFadeInFixedTime(emptyHash, blendOut, layer);
    }

    /// <summary>Прервать текущее действие. Недобытый ресурс не получает удар, а подбираемый предмет отдаётся сразу.</summary>
    public void Cancel()
    {
        if (current == Kind.None) return;

        if (current == Kind.Pickup && pending != null) FireAction();
        Stop();
    }
}
