// Assets/Scripts/Combat/IDamageable.cs
//
// Интерфейс для всего, что может получать урон: манекен, животное, враг, разрушаемый объект.
// Любой объект с компонентом, реализующим его (в самом объекте или в родителе),
// автоматически подхватывается MeleeAttack. Будущему оружию дальнего боя достаточно
// найти тот же интерфейс.

using UnityEngine;

public interface IDamageable
{
    /// <summary>Жив ли объект (по мёртвым ударов нет).</summary>
    bool IsAlive { get; }

    /// <param name="amount">Сколько урона.</param>
    /// <param name="source">Кто бьёт (например, игрок).</param>
    /// <param name="hitPoint">Точка попадания в мире.</param>
    void TakeDamage(float amount, GameObject source, Vector3 hitPoint);
}
