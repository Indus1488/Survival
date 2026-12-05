// Assets/Scripts/Environment/HazardZone.cs
//
// Опасная зона в мире: источник жары и/или радиации. Круг на земле заданного радиуса,
// сила максимальна в центре и плавно спадает к краю. Высота не учитывается.
// Создать зону можно из меню: Survival -> Создать зону радиации / Создать источник жары.
// Или повесить компонент на любой пустой объект и задать числа вручную.
//
// Читает эти зоны PlayerEnvironmentStats. Сам по себе компонент ничего не рисует,
// в окне Scene виден цветной круг (красный = жара, зелёный = радиация).

using System.Collections.Generic;
using UnityEngine;

public class HazardZone : MonoBehaviour
{
    public string displayName = "Опасная зона";

    [Min(0.5f)] public float radius = 10f;

    [Header("Жара")]
    [Tooltip("На сколько градусов нагревает воздух в центре зоны (можно отрицательное для холода).")]
    public float temperatureOffset = 0f;

    [Header("Радиация")]
    [Tooltip("Сколько единиц радиации в секунду набирается в центре зоны.")]
    [Min(0f)] public float radiationPerSecond = 0f;

    static readonly List<HazardZone> all = new List<HazardZone>();

    void OnEnable() { all.Add(this); }
    void OnDisable() { all.Remove(this); }

    // 0 за пределами зоны, 1 в центре
    float Weight(Vector3 point)
    {
        Vector2 a = new Vector2(point.x, point.z);
        Vector2 b = new Vector2(transform.position.x, transform.position.z);
        float d = Vector2.Distance(a, b);
        if (d >= radius) return 0f;
        return Mathf.SmoothStep(0f, 1f, 1f - d / radius);
    }

    /// <summary>Добавка к температуре воздуха от всех зон в этой точке.</summary>
    public static float TemperatureAt(Vector3 point)
    {
        float sum = 0f;
        foreach (var z in all)
            if (z.temperatureOffset != 0f) sum += z.temperatureOffset * z.Weight(point);
        return sum;
    }

    /// <summary>Радиация в секунду от всех зон в этой точке.</summary>
    public static float RadiationAt(Vector3 point)
    {
        float sum = 0f;
        foreach (var z in all)
            if (z.radiationPerSecond > 0f) sum += z.radiationPerSecond * z.Weight(point);
        return sum;
    }

    void OnValidate()
    {
        if (radius < 0.5f) radius = 0.5f;
        if (radiationPerSecond < 0f) radiationPerSecond = 0f;
    }

    void OnDrawGizmos()
    {
        bool rad = radiationPerSecond > 0f;
        bool heat = temperatureOffset != 0f;
        Color c = rad && !heat ? new Color(0.2f, 1f, 0.2f)
                : heat && !rad ? (temperatureOffset > 0f ? new Color(1f, 0.4f, 0.1f) : new Color(0.3f, 0.6f, 1f))
                : new Color(1f, 0.9f, 0.1f);

        Gizmos.color = new Color(c.r, c.g, c.b, 0.9f);
        Vector3 center = transform.position;
        const int steps = 48;
        Vector3 prev = center + new Vector3(radius, 0.1f, 0f);
        for (int i = 1; i <= steps; i++)
        {
            float a = i * Mathf.PI * 2f / steps;
            Vector3 next = center + new Vector3(Mathf.Cos(a) * radius, 0.1f, Mathf.Sin(a) * radius);
            Gizmos.DrawLine(prev, next);
            prev = next;
        }
        Gizmos.color = new Color(c.r, c.g, c.b, 0.25f);
        Gizmos.DrawSphere(center + Vector3.up * 0.1f, 0.4f);
    }
}
