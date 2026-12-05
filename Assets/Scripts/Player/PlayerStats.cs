// Assets/Scripts/Player/PlayerStats.cs
//
// Характеристики игрока: здоровье, голод, жажда. Урон от голода/жажды и падения,
// восстановление здоровья, смерть и возрождение.
// Вешается на Capsule (объект игрока). Ничего в других скриптах не меняет:
// на время смерти просто отключает PlayerMovement, PlayerInteractor и EquipmentInput.
//
// Для других систем (еда, вода, оружие, враги) есть простой интерфейс:
//   stats.TakeDamage(20f, "Причина");
//   stats.Heal(10f);
//   stats.AddFood(25f);
//   stats.AddWater(25f);
// и события Damaged / Died / Respawned.

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(CharacterController))]
public class PlayerStats : MonoBehaviour
{
    [Header("Максимумы")]
    [Min(1f)] public float maxHealth = 100f;
    [Min(1f)] public float maxHunger = 100f;   // «калории»
    [Min(1f)] public float maxThirst = 100f;   // «вода»

    [Header("Стартовые значения")]
    public float startHealth = 100f;
    public float startHunger = 100f;
    public float startThirst = 100f;

    [Header("Расход (единиц в минуту)")]
    [Min(0f)] public float hungerPerMinute = 2f;
    [Min(0f)] public float thirstPerMinute = 3f;
    [Tooltip("Во сколько раз быстрее расход при беге.")]
    [Min(1f)] public float sprintDrainMultiplier = 1.6f;
    [Tooltip("Горизонтальная скорость (м/с), выше которой считается, что игрок бежит.")]
    public float sprintSpeedThreshold = 6.5f;

    [Header("Урон от голода и жажды (в секунду)")]
    [Min(0f)] public float starvationDamagePerSecond = 0.6f;
    [Min(0f)] public float dehydrationDamagePerSecond = 1f;

    [Header("Восстановление здоровья")]
    public bool regenerate = true;
    [Tooltip("Здоровье восстанавливается, только если голод и жажда не ниже этой доли от максимума.")]
    [Range(0f, 1f)] public float regenRequiresFill = 0.5f;
    [Min(0f)] public float regenPerSecond = 0.8f;
    [Tooltip("Сколько секунд после урона здоровье не восстанавливается.")]
    [Min(0f)] public float regenDelayAfterDamage = 8f;

    [Header("Урон от падения")]
    public bool fallDamage = true;
    [Tooltip("Скорость падения (м/с), до которой урона нет. 11 м/с = падение примерно с 3 метров.")]
    public float safeFallSpeed = 11f;
    [Tooltip("Сколько урона за каждый м/с сверх безопасной скорости.")]
    [Min(0f)] public float fallDamagePerSpeed = 8f;

    [Header("Смерть и возрождение")]
    [Tooltip("Где возрождаться. Пусто = объект PlayerSpawn из сцены, иначе стартовая позиция игрока.")]
    public Transform respawnPoint;
    [Tooltip("Что отключать на время смерти. Пусто = PlayerMovement, PlayerInteractor, EquipmentInput.")]
    public MonoBehaviour[] disableOnDeath;

    [Header("Отладка")]
    public bool godMode = false;
    [Tooltip("F9: -25 здоровья, F10: -30 голода, F11: -30 жажды, F12: восстановить всё. Только в редакторе.")]
    public bool debugKeys = true;

    // ---------- Состояние ----------
    public float Health { get; private set; }
    public float Hunger { get; private set; }
    public float Thirst { get; private set; }
    public bool IsDead { get; private set; }
    public string DeathCause { get; private set; }
    public float DeathTime { get; private set; }

    public float HealthNormalized { get { return Health / maxHealth; } }
    public float HungerNormalized { get { return Hunger / maxHunger; } }
    public float ThirstNormalized { get { return Thirst / maxThirst; } }

    /// <summary>Получен урон: (сколько, причина).</summary>
    public event Action<float, string> Damaged;
    /// <summary>Игрок умер: (причина).</summary>
    public event Action<string> Died;
    public event Action Respawned;

    CharacterController controller;
    readonly List<MonoBehaviour> disabledByUs = new List<MonoBehaviour>();
    Vector3 startPosition;
    Quaternion startRotation;
    float spawnLift;
    float lastDamageTime = -100f;
    float peakFallSpeed;
    bool airborne;
    float ignoreFallUntil;

    void Awake()
    {
        controller = GetComponent<CharacterController>();
        startPosition = transform.position;
        startRotation = transform.rotation;
        // На сколько поднять капсулу над точкой на земле, чтобы ноги стояли на земле
        spawnLift = controller.height * 0.5f - controller.center.y + 0.1f;

        ResetStats();
        ignoreFallUntil = Time.time + 1.5f;
    }

    void ResetStats()
    {
        Health = Mathf.Clamp(startHealth, 1f, maxHealth);
        Hunger = Mathf.Clamp(startHunger, 0f, maxHunger);
        Thirst = Mathf.Clamp(startThirst, 0f, maxThirst);
        lastDamageTime = -100f;
        peakFallSpeed = 0f;
        airborne = false;
    }

    // ================== ОБНОВЛЕНИЕ ==================
    void Update()
    {
        HandleDebugKeys();
        if (IsDead) return;

        float dt = Time.deltaTime;

        // Расход голода и жажды (на бегу быстрее)
        Vector3 v = controller.velocity;
        float horizontalSpeed = new Vector2(v.x, v.z).magnitude;
        float multiplier = horizontalSpeed > sprintSpeedThreshold ? sprintDrainMultiplier : 1f;

        Hunger = Mathf.Max(0f, Hunger - hungerPerMinute / 60f * dt * multiplier);
        Thirst = Mathf.Max(0f, Thirst - thirstPerMinute / 60f * dt * multiplier);

        // Урон, если совсем нет еды или воды
        bool starving = Hunger <= 0f;
        bool dehydrated = Thirst <= 0f;
        if (starving || dehydrated)
        {
            float damage = 0f;
            if (starving) damage += starvationDamagePerSecond;
            if (dehydrated) damage += dehydrationDamagePerSecond;

            string cause = starving && dehydrated ? "Голод и жажда" : (starving ? "Голод" : "Жажда");
            ApplyDamage(damage * dt, cause, false);
            if (IsDead) return;
        }

        // Восстановление здоровья, пока сыт и напоен
        if (regenerate && Health < maxHealth &&
            Time.time - lastDamageTime >= regenDelayAfterDamage &&
            Hunger >= regenRequiresFill * maxHunger &&
            Thirst >= regenRequiresFill * maxThirst)
        {
            Health = Mathf.Min(maxHealth, Health + regenPerSecond * dt);
        }
    }

    void LateUpdate()
    {
        if (IsDead || !fallDamage) return;

        // Сразу после старта или возрождения падение не считаем
        if (Time.time < ignoreFallUntil)
        {
            airborne = false;
            peakFallSpeed = 0f;
            return;
        }

        if (controller.isGrounded)
        {
            if (airborne && peakFallSpeed > safeFallSpeed)
                TakeDamage((peakFallSpeed - safeFallSpeed) * fallDamagePerSpeed, "Падение");

            airborne = false;
            peakFallSpeed = 0f;
        }
        else
        {
            airborne = true;
            peakFallSpeed = Mathf.Max(peakFallSpeed, -controller.velocity.y);
        }
    }

    // ================== ПУБЛИЧНЫЙ ИНТЕРФЕЙС ==================
    public void TakeDamage(float amount, string cause = "Неизвестно")
    {
        ApplyDamage(amount, cause, true);
    }

    public void Heal(float amount)
    {
        if (IsDead || amount <= 0f) return;
        Health = Mathf.Min(maxHealth, Health + amount);
    }

    public void AddFood(float amount)
    {
        if (IsDead) return;
        Hunger = Mathf.Clamp(Hunger + amount, 0f, maxHunger);
    }

    public void AddWater(float amount)
    {
        if (IsDead) return;
        Thirst = Mathf.Clamp(Thirst + amount, 0f, maxThirst);
    }

    public void Kill(string cause = "Неизвестно")
    {
        Die(cause);
    }

    void ApplyDamage(float amount, string cause, bool raiseEvent)
    {
        if (IsDead || amount <= 0f || godMode) return;

        Health -= amount;
        lastDamageTime = Time.time;

        if (raiseEvent && Damaged != null) Damaged(amount, cause);

        if (Health <= 0f) Die(cause);
    }

    // ================== СМЕРТЬ И ВОЗРОЖДЕНИЕ ==================
    void Die(string cause)
    {
        if (IsDead) return;

        IsDead = true;
        Health = 0f;
        DeathCause = cause;
        DeathTime = Time.time;

        // Отключаем управление, запоминая, что именно отключили
        disabledByUs.Clear();
        foreach (var behaviour in GetControlScripts())
        {
            if (behaviour != null && behaviour.enabled)
            {
                behaviour.enabled = false;
                disabledByUs.Add(behaviour);
            }
        }

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (Died != null) Died(cause);
    }

    IEnumerable<MonoBehaviour> GetControlScripts()
    {
        if (disableOnDeath != null && disableOnDeath.Length > 0)
        {
            foreach (var b in disableOnDeath) yield return b;
            yield break;
        }

        yield return GetComponent<PlayerMovement>();
        yield return GetComponent<PlayerInteractor>();
        yield return GetComponent<EquipmentInput>();
    }

    public void Respawn()
    {
        if (!IsDead) return;

        Vector3 position;
        Quaternion rotation;

        Transform point = respawnPoint;
        if (point == null)
        {
            var found = GameObject.Find("PlayerSpawn");
            if (found != null) point = found.transform;
        }

        if (point != null)
        {
            position = point.position + Vector3.up * spawnLift;
            rotation = Quaternion.Euler(0f, point.eulerAngles.y, 0f);
        }
        else
        {
            position = startPosition;
            rotation = startRotation;
        }

        // CharacterController нельзя телепортировать, пока он включён
        controller.enabled = false;
        transform.SetPositionAndRotation(position, rotation);
        controller.enabled = true;

        ResetStats();
        IsDead = false;
        DeathCause = null;
        ignoreFallUntil = Time.time + 1.5f;

        foreach (var behaviour in disabledByUs)
            if (behaviour != null) behaviour.enabled = true;
        disabledByUs.Clear();

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        if (Respawned != null) Respawned();
    }

    // ================== ОТЛАДКА ==================
    void HandleDebugKeys()
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (!debugKeys || Keyboard.current == null) return;

        if (Keyboard.current[Key.F9].wasPressedThisFrame) TakeDamage(25f, "Отладка");
        if (Keyboard.current[Key.F10].wasPressedThisFrame) Hunger = Mathf.Max(0f, Hunger - 30f);
        if (Keyboard.current[Key.F11].wasPressedThisFrame) Thirst = Mathf.Max(0f, Thirst - 30f);
        if (Keyboard.current[Key.F12].wasPressedThisFrame && !IsDead)
        {
            Health = maxHealth;
            Hunger = maxHunger;
            Thirst = maxThirst;
        }
#endif
    }

    void OnValidate()
    {
        startHealth = Mathf.Clamp(startHealth, 1f, Mathf.Max(1f, maxHealth));
        startHunger = Mathf.Clamp(startHunger, 0f, Mathf.Max(1f, maxHunger));
        startThirst = Mathf.Clamp(startThirst, 0f, Mathf.Max(1f, maxThirst));
    }
}
