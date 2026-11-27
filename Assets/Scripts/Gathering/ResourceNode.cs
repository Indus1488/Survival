using System.Collections;
using UnityEngine;

public enum DepleteStyle
{
    Fall,    // падает (деревья)
    Shrink   // уменьшается и исчезает (камни)
}

// Добываемый объект: дерево, камень и любой другой ресурс.
// Разные ресурсы отличаются только настройками в Inspector.
// Каждый удар даёт случайное число предметов сразу в инвентарь;
// после нужного числа ударов объект исчезает.
public class ResourceNode : MonoBehaviour, IHittable
{
    [Header("Описание")]
    public string displayName = "Дерево";
    public string hitVerb = "Рубить";

    [Header("Добыча")]
    public ItemData drop;
    public int hitsToDeplete = 6;
    public int minPerHit = 2;
    public int maxPerHit = 4;

    [Header("Когда ресурс выработан")]
    public DepleteStyle depleteStyle = DepleteStyle.Fall;

    int hitsLeft;
    bool depleted;
    Quaternion baseRotation;
    Coroutine shakeRoutine;

    public string HitPrompt
    {
        get { return depleted ? "" : "ЛКМ — " + hitVerb + ": " + displayName; }
    }

    // Используется Editor-генератором локации
    public void Setup(string name, string verb, ItemData item, int hits, int minAmount, int maxAmount, DepleteStyle style)
    {
        displayName = name;
        hitVerb = verb;
        drop = item;
        hitsToDeplete = hits;
        minPerHit = minAmount;
        maxPerHit = maxAmount;
        depleteStyle = style;
    }

    void Awake()
    {
        hitsLeft = Mathf.Max(1, hitsToDeplete);
        baseRotation = transform.localRotation;
    }

    public bool Hit(PlayerInteractor who)
    {
        if (depleted) return false;

        if (drop == null)
        {
            Debug.LogWarning("[ResourceNode] У объекта '" + name + "' не назначен предмет (Drop).", this);
            return false;
        }

        int amount = Random.Range(minPerHit, maxPerHit + 1);

        if (who.inventory == null || !who.inventory.CanAdd(drop, amount))
        {
            who.Say("Инвентарь полон");
            return false;
        }

        who.inventory.Add(drop, amount);
        hitsLeft--;

        if (shakeRoutine != null) StopCoroutine(shakeRoutine);
        transform.localRotation = baseRotation;

        if (hitsLeft <= 0)
        {
            depleted = true;
            StartCoroutine(Deplete(who.transform.position));
        }
        else
        {
            shakeRoutine = StartCoroutine(Shake());
        }
        return true;
    }

    IEnumerator Shake()
    {
        const float duration = 0.25f;
        float t = 0f;
        while (t < duration)
        {
            t += Time.deltaTime;
            float k = 1f - t / duration;
            float a = Mathf.Sin(t * 60f) * 3f * k;
            transform.localRotation = baseRotation * Quaternion.Euler(a, 0f, a);
            yield return null;
        }
        transform.localRotation = baseRotation;
    }

    IEnumerator Deplete(Vector3 playerPosition)
    {
        // Чтобы падающий или исчезающий объект не мешал проходить
        foreach (var c in GetComponentsInChildren<Collider>())
            c.enabled = false;

        if (depleteStyle == DepleteStyle.Fall)
        {
            Vector3 away = transform.position - playerPosition;
            away.y = 0f;
            if (away.sqrMagnitude < 0.001f) away = transform.forward;
            away.Normalize();

            Quaternion start = transform.rotation;
            Vector3 axis = Vector3.Cross(Vector3.up, away);

            const float duration = 1.1f;
            float t = 0f;
            while (t < duration)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / duration);
                k *= k;   // падает всё быстрее
                transform.rotation = Quaternion.AngleAxis(88f * k, axis) * start;
                yield return null;
            }
            yield return new WaitForSeconds(2f);
        }
        else
        {
            Vector3 startScale = transform.localScale;
            const float duration = 0.4f;
            float t = 0f;
            while (t < duration)
            {
                t += Time.deltaTime;
                transform.localScale = Vector3.Lerp(startScale, Vector3.zero, t / duration);
                yield return null;
            }
        }

        Destroy(gameObject);
    }
}
