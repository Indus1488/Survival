// Assets/Scripts/Combat/Damageable.cs
//
// Универсальная цель для ударов: здоровье, реакция на попадание (тряска и красная вспышка),
// полоска здоровья над объектом, смерть (падение / уменьшение) и необязательное возрождение.
// Подходит для тестового манекена; настоящие враги и животные потом смогут использовать его же
// или реализовать IDamageable по-своему.
//
// Дополнительно: лечение (Heal), мгновенное убийство (Kill), событие HealthChanged,
// неуязвимость и добыча при смерти (мясо, шкура и т.п. сразу падает в Inventory убийцы).

using System;
using System.Collections;
using UnityEngine;

public enum DeathStyle
{
    Fall,       // падает (как манекен или дерево)
    Shrink,     // уменьшается и исчезает
    Disappear   // исчезает сразу
}

// Одна строка добычи, которая выдаётся убийце при смерти цели
[Serializable]
public class DamageableLoot
{
    public ItemData item;
    [Min(0)] public int min = 1;
    [Min(0)] public int max = 1;
    [Range(0f, 1f)] public float chance = 1f;
}

public class Damageable : MonoBehaviour, IDamageable
{
    [Header("Описание")]
    public string displayName = "Цель";

    [Header("Здоровье")]
    [Min(1f)] public float maxHealth = 100f;
    [Tooltip("Если включено, урон не проходит (например, на время кат-сцены).")]
    public bool invulnerable = false;

    [Header("Реакция на удар")]
    public bool shakeOnHit = true;
    public Color hitFlashColor = new Color(1f, 0.25f, 0.2f);

    [Header("Полоска здоровья над объектом")]
    public bool showHealthBar = true;
    [Min(0.5f)] public float healthBarSeconds = 3f;
    [Tooltip("Насколько выше верхней точки объекта рисовать полоску, метры.")]
    public float healthBarExtraHeight = 0.35f;

    [Header("Смерть")]
    public DeathStyle deathStyle = DeathStyle.Fall;
    [Tooltip("Сколько секунд тело остаётся после смерти.")]
    [Min(0f)] public float removeDelay = 2f;
    [Tooltip("Через сколько секунд после исчезновения цель возрождается. 0 = не возрождать, объект удаляется.")]
    [Min(0f)] public float respawnSeconds = 0f;

    [Header("Добыча при смерти (необязательно)")]
    [Tooltip("Предметы, которые получает убийца, если у него есть Inventory.")]
    public DamageableLoot[] loot = new DamageableLoot[0];

    public float Health { get; private set; }
    public bool IsAlive { get { return Health > 0f; } }
    /// <summary>Здоровье от 0 до 1.</summary>
    public float Health01 { get { return maxHealth > 0f ? Mathf.Clamp01(Health / maxHealth) : 0f; } }

    /// <summary>Получен урон: (сколько, кто бил).</summary>
    public event Action<float, GameObject> Damaged;
    /// <summary>Цель погибла: (кто убил).</summary>
    public event Action<GameObject> Died;
    /// <summary>Здоровье изменилось (урон, лечение, возрождение): (текущее, максимум).</summary>
    public event Action<float, float> HealthChanged;
    /// <summary>Цель возродилась.</summary>
    public event Action Revived;

    Renderer[] renderers;
    string[] colorProperty;
    Color[] baseColors;
    MaterialPropertyBlock block;

    Collider[] colliders;
    bool[] colliderStates;

    Vector3 startPosition;
    Quaternion startRotation;
    Vector3 startScale;

    Quaternion baseRotation;
    Coroutine reaction;
    float lastHitTime = -100f;
    float barHeight;

    // Общий стиль подписи для всех полосок, чтобы не создавать его каждый кадр
    static GUIStyle barLabelStyle;

    void Awake()
    {
        startPosition = transform.position;
        startRotation = transform.rotation;
        startScale = transform.localScale;
        baseRotation = transform.localRotation;

        renderers = GetComponentsInChildren<Renderer>();
        colorProperty = new string[renderers.Length];
        baseColors = new Color[renderers.Length];
        block = new MaterialPropertyBlock();

        Bounds bounds = new Bounds(transform.position, Vector3.zero);
        for (int i = 0; i < renderers.Length; i++)
        {
            var material = renderers[i].sharedMaterial;
            if (material != null)
            {
                if (material.HasProperty("_BaseColor")) colorProperty[i] = "_BaseColor";
                else if (material.HasProperty("_Color")) colorProperty[i] = "_Color";
                if (colorProperty[i] != null) baseColors[i] = material.GetColor(colorProperty[i]);
            }
            bounds.Encapsulate(renderers[i].bounds);
        }
        barHeight = bounds.max.y - transform.position.y + healthBarExtraHeight;

        colliders = GetComponentsInChildren<Collider>();
        colliderStates = new bool[colliders.Length];
        for (int i = 0; i < colliders.Length; i++) colliderStates[i] = colliders[i].enabled;

        Health = maxHealth;
    }

    // ================== УРОН И ЛЕЧЕНИЕ ==================
    public void TakeDamage(float amount, GameObject source, Vector3 hitPoint)
    {
        if (!IsAlive || invulnerable || amount <= 0f) return;

        Health = Mathf.Max(0f, Health - amount);
        lastHitTime = Time.time;

        if (Damaged != null) Damaged(amount, source);
        if (HealthChanged != null) HealthChanged(Health, maxHealth);

        // Объект может быть выключен (например, выключили скриптом): корутины тогда не запустить
        bool canAnimate = isActiveAndEnabled;

        if (Health <= 0f)
        {
            if (reaction != null) StopCoroutine(reaction);
            reaction = null;
            SetTint(0f);
            transform.localRotation = baseRotation;

            GiveLoot(source);
            if (Died != null) Died(source);

            if (canAnimate) StartCoroutine(Death(source));
            else FinishDeathImmediately();
        }
        else if (canAnimate)
        {
            if (reaction != null) StopCoroutine(reaction);
            reaction = StartCoroutine(HitReaction());
        }
    }

    /// <summary>Лечит цель, но не выше максимума. Мёртвых не лечит (для этого есть Revive).</summary>
    public void Heal(float amount)
    {
        if (!IsAlive || amount <= 0f) return;
        float before = Health;
        Health = Mathf.Min(maxHealth, Health + amount);
        if (Health != before && HealthChanged != null) HealthChanged(Health, maxHealth);
    }

    /// <summary>Мгновенно убивает цель.</summary>
    public void Kill(GameObject source = null)
    {
        if (!IsAlive) return;
        bool wasInvulnerable = invulnerable;
        invulnerable = false;
        TakeDamage(Health, source, transform.position);
        invulnerable = wasInvulnerable;
    }

    void GiveLoot(GameObject source)
    {
        if (loot == null || loot.Length == 0 || source == null) return;

        var inventory = source.GetComponentInParent<Inventory>();
        if (inventory == null) return;

        foreach (var entry in loot)
        {
            if (entry == null || entry.item == null) continue;
            if (UnityEngine.Random.value > entry.chance) continue;

            int lo = Mathf.Max(0, Mathf.Min(entry.min, entry.max));
            int hi = Mathf.Max(0, Mathf.Max(entry.min, entry.max));
            int count = UnityEngine.Random.Range(lo, hi + 1);
            if (count > 0) inventory.Add(entry.item, count);
        }
    }

    IEnumerator HitReaction()
    {
        const float duration = 0.25f;
        float t = 0f;
        while (t < duration)
        {
            t += Time.deltaTime;
            float k = 1f - Mathf.Clamp01(t / duration);

            if (shakeOnHit)
            {
                float a = Mathf.Sin(t * 60f) * 4f * k;
                transform.localRotation = baseRotation * Quaternion.Euler(a, 0f, a);
            }
            SetTint(k);
            yield return null;
        }

        transform.localRotation = baseRotation;
        SetTint(0f);
        reaction = null;
    }

    void SetTint(float amount)
    {
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] == null || colorProperty[i] == null) continue;

            renderers[i].GetPropertyBlock(block);
            block.SetColor(colorProperty[i], Color.Lerp(baseColors[i], hitFlashColor, amount));
            renderers[i].SetPropertyBlock(block);
        }
    }

    // ================== СМЕРТЬ ==================
    IEnumerator Death(GameObject source)
    {
        // Чтобы падающая или исчезающая цель не мешала проходить и не принимала удары
        foreach (var c in colliders)
            if (c != null) c.enabled = false;

        if (deathStyle == DeathStyle.Fall)
        {
            Vector3 away = source != null ? transform.position - source.transform.position : transform.forward;
            away.y = 0f;
            if (away.sqrMagnitude < 0.001f) away = transform.forward;
            away.Normalize();

            Quaternion start = transform.rotation;
            Vector3 axis = Vector3.Cross(Vector3.up, away);

            const float duration = 0.7f;
            float t = 0f;
            while (t < duration)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / duration);
                k *= k;
                transform.rotation = Quaternion.AngleAxis(88f * k, axis) * start;
                yield return null;
            }
        }
        else if (deathStyle == DeathStyle.Shrink)
        {
            Vector3 from = transform.localScale;
            const float duration = 0.4f;
            float t = 0f;
            while (t < duration)
            {
                t += Time.deltaTime;
                transform.localScale = Vector3.Lerp(from, Vector3.zero, t / duration);
                yield return null;
            }
        }
        else
        {
            SetVisible(false);
        }

        yield return new WaitForSeconds(removeDelay);

        if (respawnSeconds <= 0f)
        {
            Destroy(gameObject);
            yield break;
        }

        SetVisible(false);
        yield return new WaitForSeconds(respawnSeconds);
        Revive();
    }

    // Если объект выключен, анимацию смерти не показать: сразу убираем или прячем
    void FinishDeathImmediately()
    {
        foreach (var c in colliders)
            if (c != null) c.enabled = false;

        if (respawnSeconds <= 0f) Destroy(gameObject);
        else SetVisible(false);
    }

    /// <summary>Возвращает цель на стартовое место с полным здоровьем.</summary>
    public void Revive()
    {
        StopAllCoroutines();
        reaction = null;

        transform.SetPositionAndRotation(startPosition, startRotation);
        transform.localScale = startScale;
        baseRotation = transform.localRotation;

        for (int i = 0; i < colliders.Length; i++)
            if (colliders[i] != null) colliders[i].enabled = colliderStates[i];

        SetVisible(true);
        SetTint(0f);
        Health = maxHealth;
        lastHitTime = -100f;

        if (HealthChanged != null) HealthChanged(Health, maxHealth);
        if (Revived != null) Revived();
    }

    void SetVisible(bool visible)
    {
        foreach (var r in renderers)
            if (r != null) r.enabled = visible;
    }

    // ================== ПОЛОСКА ЗДОРОВЬЯ ==================
    void OnGUI()
    {
        if (!showHealthBar || !IsAlive || Event.current.type != EventType.Repaint) return;

        float age = Time.time - lastHitTime;
        if (age > healthBarSeconds) return;

        Camera cam = Camera.main;
        if (cam == null) return;

        Vector3 screen = cam.WorldToScreenPoint(transform.position + Vector3.up * barHeight);
        if (screen.z <= 0f) return;

        float s = Screen.height / 1080f;
        float w = 150f * s;
        float h = 14f * s;
        float x = screen.x - w / 2f;
        float y = Screen.height - screen.y - h / 2f;
        float alpha = Mathf.Clamp01((healthBarSeconds - age) / 0.5f);

        GUI.color = new Color(0f, 0f, 0f, 0.7f * alpha);
        GUI.DrawTexture(new Rect(x - 2f * s, y - 2f * s, w + 4f * s, h + 4f * s), Texture2D.whiteTexture);

        GUI.color = new Color(0.8f, 0.27f, 0.2f, alpha);
        GUI.DrawTexture(new Rect(x, y, w * Health01, h), Texture2D.whiteTexture);

        if (barLabelStyle == null)
        {
            barLabelStyle = new GUIStyle(GUI.skin.label)
            {
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
        }
        barLabelStyle.fontSize = Mathf.RoundToInt(16f * s);
        barLabelStyle.normal.textColor = new Color(1f, 1f, 1f, alpha);

        GUI.Label(new Rect(x, y - 24f * s, w, 22f * s),
                  displayName + "  " + Mathf.CeilToInt(Health) + "/" + Mathf.CeilToInt(maxHealth), barLabelStyle);
        GUI.color = Color.white;
    }
}
