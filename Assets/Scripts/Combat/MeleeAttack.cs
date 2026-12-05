// Assets/Scripts/Combat/MeleeAttack.cs
//
// Ближний бой. Вешается на Capsule (объект игрока).
//   ЛКМ (можно удерживать) - замах и удар предметом из рук.
// Урон, дальность и скорость берутся из ItemData предмета в руках (блок «Оружие ближнего боя»).
// Если в руках ничего нет, бьют кулаки. Если в руках предмет без оружейных настроек
// (например, фонарь), удара нет.
//
// Что умеет:
//   - находит цель перед камерой (IDamageable) и наносит урон; через стены и деревья не бьёт;
//   - лёгкий наклон камеры при ударе и взмах модели в руках (если у предмета есть модель);
//   - маркер попадания (белый крестик, красный при убийстве) по центру экрана.
// Сбор ресурсов (удар по дереву или камню) остаётся в PlayerInteractor и работает как раньше.
// Во время смерти (PlayerStats), на паузе и при открытых окнах (курсор свободен) удара нет.
// Если предмет в руках сменили во время замаха, удар отменяется.

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public class MeleeAttack : MonoBehaviour
{
    [Header("Ссылки (если пусто — найдутся сами)")]
    public EquipmentManager equipment;
    public EquippedItemView itemView;
    public Camera playerCamera;
    public PlayerStats stats;

    [Header("Кулаки (когда в руках ничего нет)")]
    public bool allowFists = true;
    [Min(0f)] public float fistDamage = 5f;
    [Min(0.5f)] public float fistRange = 1.8f;
    [Min(0.1f)] public float fistCooldown = 0.6f;
    [Min(0.05f)] public float fistRadius = 0.3f;

    [Header("Удар")]
    [Tooltip("В какой момент замаха наносится урон: 0.4 = на 40% длительности замаха.")]
    [Range(0.1f, 0.9f)] public float hitMoment = 0.4f;
    [Tooltip("Какие слои можно бить. По умолчанию все.")]
    public LayerMask hitMask = ~0;

    [Header("Эффекты")]
    public bool cameraKick = true;
    [Range(0f, 8f)] public float cameraKickDegrees = 2.5f;
    [Tooltip("Взмах модели предмета в руках (работает, когда у предмета назначен Held Prefab).")]
    public bool swingHeldModel = true;
    public Vector3 modelSwingRotation = new Vector3(55f, 0f, -18f);
    public Vector3 modelSwingMove = new Vector3(0f, -0.06f, 0.2f);
    public bool showHitMarker = true;

    /// <summary>Замах начался.</summary>
    public event Action Swung;
    /// <summary>Удар попал в цель: (цель, нанесённый урон).</summary>
    public event Action<IDamageable, float> Hit;
    /// <summary>Удар убил цель: (цель).</summary>
    public event Action<IDamageable> Killed;

    public bool IsSwinging { get { return swinging; } }

    // Буфер для SphereCastNonAlloc, чтобы удар не создавал мусор каждый раз
    readonly RaycastHit[] hitBuffer = new RaycastHit[24];
    static readonly IComparer<RaycastHit> byDistance = new DistanceComparer();

    class DistanceComparer : IComparer<RaycastHit>
    {
        public int Compare(RaycastHit a, RaycastHit b) { return a.distance.CompareTo(b.distance); }
    }

    bool swinging;
    bool hitResolved;
    float swingStart;
    float swingDuration;
    float nextAttackTime;

    float currentDamage;
    float currentRange;
    float currentRadius;
    ItemData currentItem;

    Transform swingModel;
    Vector3 modelBasePosition;
    Quaternion modelBaseRotation;

    Quaternion appliedKick = Quaternion.identity;
    Quaternion lastWrittenRotation = Quaternion.identity;

    float hitMarkerTime = -10f;
    bool hitMarkerKill;

    void Awake()
    {
        if (equipment == null) equipment = GetComponent<EquipmentManager>();
        if (itemView == null) itemView = GetComponent<EquippedItemView>();
        if (stats == null) stats = GetComponent<PlayerStats>();
        if (playerCamera == null) playerCamera = GetComponentInChildren<Camera>();
        if (playerCamera == null) playerCamera = Camera.main;
    }

    void OnDisable()
    {
        EndSwing();
    }

    void Update()
    {
        if (playerCamera == null) return;

        if (stats != null && stats.IsDead)
        {
            if (swinging) EndSwing();
            return;
        }

        // Пауза: ничего не делаем и не копим удары
        if (Time.timeScale <= 0f) return;

        // Предмет в руках сменили посреди замаха: удар отменяется
        if (swinging && equipment != null && equipment.ActiveItem != currentItem)
            EndSwing();

        var mouse = Mouse.current;
        if (!swinging && mouse != null && mouse.leftButton.isPressed &&
            Cursor.lockState == CursorLockMode.Locked && Time.time >= nextAttackTime)
        {
            TryStartSwing();
        }

        if (swinging)
        {
            float t = Time.time - swingStart;

            if (!hitResolved && t >= swingDuration * hitMoment)
            {
                hitResolved = true;
                ResolveHit();
            }

            if (t >= swingDuration) EndSwing();
        }
    }

    // ================== ЗАМАХ ==================
    void TryStartSwing()
    {
        ItemData item = equipment != null ? equipment.ActiveItem : null;

        float damage, range, cooldown, radius;
        if (item != null && item.isMeleeWeapon)
        {
            damage = item.meleeDamage;
            range = item.meleeRange;
            cooldown = item.meleeCooldown;
            radius = item.meleeRadius;
        }
        else if (item == null && allowFists)
        {
            damage = fistDamage;
            range = fistRange;
            cooldown = fistCooldown;
            radius = fistRadius;
        }
        else
        {
            return;   // в руках предмет, которым не бьют
        }

        currentItem = item;
        currentDamage = damage;
        currentRange = Mathf.Max(0.3f, range);
        currentRadius = Mathf.Max(0.05f, radius);

        cooldown = Mathf.Max(0.1f, cooldown);
        nextAttackTime = Time.time + cooldown;
        swingDuration = Mathf.Clamp(cooldown * 0.8f, 0.25f, 0.6f);
        swingStart = Time.time;
        swinging = true;
        hitResolved = false;

        // Модель в руках запоминаем, чтобы вернуть на место после взмаха
        swingModel = null;
        if (swingHeldModel && itemView != null && itemView.CurrentModel != null)
        {
            swingModel = itemView.CurrentModel.transform;
            modelBasePosition = swingModel.localPosition;
            modelBaseRotation = swingModel.localRotation;
        }

        if (Swung != null) Swung();
    }

    void EndSwing()
    {
        if (swingModel != null)
        {
            swingModel.localPosition = modelBasePosition;
            swingModel.localRotation = modelBaseRotation;
        }
        swingModel = null;
        swinging = false;
    }

    // ================== ПОПАДАНИЕ ==================
    void ResolveHit()
    {
        Transform cam = playerCamera.transform;
        Vector3 origin = cam.position;

        int count = Physics.SphereCastNonAlloc(origin, currentRadius, cam.forward, hitBuffer, currentRange,
                                               hitMask, QueryTriggerInteraction.Ignore);
        if (count <= 0) return;
        Array.Sort(hitBuffer, 0, count, byDistance);

        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = hitBuffer[i];
            if (hit.collider.transform.IsChildOf(transform)) continue;   // сам игрок и его модель

            var target = hit.collider.GetComponentInParent<IDamageable>();
            if (target != null)
            {
                if (!target.IsAlive) continue;   // по мёртвым не бьём, ищем дальше

                Vector3 point = hit.distance <= 0f ? SafeClosestPoint(hit.collider, origin) : hit.point;
                target.TakeDamage(currentDamage, gameObject, point);

                hitMarkerTime = Time.time;
                hitMarkerKill = !target.IsAlive;
                if (Hit != null) Hit(target, currentDamage);
                if (hitMarkerKill && Killed != null) Killed(target);
                return;
            }

            return;   // ближайшее препятствие (стена, земля, дерево) закрывает цель
        }
    }

    // Collider.ClosestPoint не работает у невыпуклых MeshCollider: для них берём центр
    static Vector3 SafeClosestPoint(Collider c, Vector3 from)
    {
        var mesh = c as MeshCollider;
        if (mesh != null && !mesh.convex) return c.bounds.center;
        return c.ClosestPoint(from);
    }

    // ================== ЭФФЕКТЫ ==================
    void LateUpdate()
    {
        float k = 0f;
        if (swinging) k = Mathf.Sin(Mathf.Clamp01((Time.time - swingStart) / swingDuration) * Mathf.PI);

        // Взмах модели в руках
        if (swinging && swingModel != null)
        {
            swingModel.localRotation = modelBaseRotation * Quaternion.Euler(modelSwingRotation * k);
            swingModel.localPosition = modelBasePosition + modelSwingMove * k;
        }

        ApplyCameraKick(k);
    }

    void ApplyCameraKick(float k)
    {
        if (playerCamera == null) return;
        Transform cam = playerCamera.transform;

        // PlayerMovement каждый кадр заново задаёт поворот камеры. Если он это сделал, наш прошлый наклон
        // уже стёрт и убирать его не нужно. Если нет (например, курсор свободен), убираем сами.
        bool overwritten = Quaternion.Angle(cam.localRotation, lastWrittenRotation) > 0.001f;
        if (!overwritten) cam.localRotation = cam.localRotation * Quaternion.Inverse(appliedKick);

        Quaternion kick = Quaternion.identity;
        if (cameraKick && swinging && cameraKickDegrees > 0f)
            kick = Quaternion.Euler(cameraKickDegrees * k, 0f, -cameraKickDegrees * 0.4f * k);

        cam.localRotation = cam.localRotation * kick;
        appliedKick = kick;
        lastWrittenRotation = cam.localRotation;
    }

    void OnGUI()
    {
        if (!showHitMarker || Event.current.type != EventType.Repaint) return;

        float age = Time.time - hitMarkerTime;
        const float duration = 0.22f;
        if (age > duration) return;

        float s = Screen.height / 1080f;
        float alpha = 1f - age / duration;
        float length = (hitMarkerKill ? 18f : 13f) * s;
        float thickness = 3f * s;
        float gap = 7f * s;

        Vector2 center = new Vector2(Screen.width / 2f, Screen.height / 2f);
        Color color = hitMarkerKill ? new Color(1f, 0.25f, 0.2f, alpha) : new Color(1f, 1f, 1f, alpha);

        Matrix4x4 old = GUI.matrix;
        GUI.color = color;
        for (int i = 0; i < 4; i++)
        {
            GUI.matrix = old;
            GUIUtility.RotateAroundPivot(45f + 90f * i, center);
            GUI.DrawTexture(new Rect(center.x + gap, center.y - thickness / 2f, length, thickness), Texture2D.whiteTexture);
        }
        GUI.matrix = old;
        GUI.color = Color.white;
    }
}
