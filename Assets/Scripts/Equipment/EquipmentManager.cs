using System;
using System.Collections.Generic;
using UnityEngine;

// Логика экипировки. Вешается на Capsule (объект игрока) рядом с Inventory.
// Не знает ни про интерфейс, ни про клавиши, ни про модели: этим занимаются
// EquipmentWindow, EquipmentInput и EquippedItemView, которые лишь вызывают методы отсюда.
//
// Правило: экипированный предмет ПЕРЕНОСИТСЯ из Inventory в слот (количество в инвентаре
// уменьшается на 1), а при снятии возвращается обратно. Дублей не возникает.
public class EquipmentManager : MonoBehaviour
{
    [Header("Ссылки (если пусто — найдутся на этом же объекте)")]
    public Inventory inventory;
    [Tooltip("Через него сообщения показываются в HUD (уведомления слева внизу). Необязательно.")]
    public PlayerInteractor notifier;

    [Header("Настройки")]
    [Tooltip("После экипировки предмет, который можно держать в руках, сразу берётся в руки.")]
    public bool autoActivateOnEquip = true;

    // Слоты не сериализуются намеренно: состояние экипировки создаётся только в игре,
    // иначе предмет, назначенный в Inspector, появился бы без списания из инвентаря
    readonly List<EquipmentSlot> slots = new List<EquipmentSlot>();

    bool hasActive;
    EquipmentSlotType activeType;
    ItemData reportedActive;

    /// <summary>Любое изменение экипировки.</summary>
    public event Action Changed;
    /// <summary>Предмет в руках изменился (null = руки пусты).</summary>
    public event Action<ItemData> ActiveItemChanged;
    /// <summary>Сообщение для игрока: текст и признак успеха.</summary>
    public event Action<string, bool> MessageRaised;

    public IReadOnlyList<EquipmentSlot> Slots
    {
        get { EnsureSlots(); return slots; }
    }

    public bool HasActive { get { return hasActive; } }
    public EquipmentSlotType ActiveType { get { return activeType; } }

    /// <summary>Предмет, который сейчас в руках (или null). Основа для будущих инструментов и оружия.</summary>
    public ItemData ActiveItem
    {
        get
        {
            if (!hasActive) return null;
            var slot = GetSlot(activeType);
            return (slot != null && slot.item != null && slot.item.IsHeldInHands) ? slot.item : null;
        }
    }

    void Awake()
    {
        if (inventory == null) inventory = GetComponent<Inventory>();
        if (notifier == null) notifier = GetComponent<PlayerInteractor>();
        EnsureSlots();
    }

    // Слоты создаются по списку EquipmentSlotType: новый слот в enum появляется здесь сам
    void EnsureSlots()
    {
        if (slots.Count > 0) return;
        foreach (EquipmentSlotType type in Enum.GetValues(typeof(EquipmentSlotType)))
            slots.Add(new EquipmentSlot(type));
    }

    public EquipmentSlot GetSlot(EquipmentSlotType type)
    {
        EnsureSlots();
        foreach (var s in slots)
            if (s.type == type) return s;
        return null;
    }

    public int InventoryCount(ItemData item)
    {
        return inventory != null ? inventory.Count(item) : 0;
    }

    // ================== ЭКИПИРОВКА ==================

    public bool CanEquip(ItemData item, out string reason)
    {
        reason = "";
        if (item == null) { reason = "Предмет не выбран"; return false; }
        if (inventory == null) { reason = "Не найден Inventory"; return false; }
        if (!item.equippable) { reason = item.displayName + ": нельзя экипировать"; return false; }
        if (inventory.Count(item) < 1) { reason = "Предмета нет в инвентаре"; return false; }

        var slot = GetSlot(item.equipSlot);
        if (slot == null) { reason = "Нет слота: " + item.equipSlot; return false; }
        if (slot.item == item) { reason = "Уже экипировано: " + item.displayName; return false; }
        return true;
    }

    // Экипирует предмет из инвентаря. Если слот занят, прежний предмет возвращается в инвентарь.
    // При любой неудаче (нет предмета, нет места для прежнего предмета) ничего не меняется.
    public bool Equip(ItemData item)
    {
        string reason;
        if (!CanEquip(item, out reason))
        {
            Raise(reason, false);
            return false;
        }

        var slot = GetSlot(item.equipSlot);
        ItemData old = slot.item;

        if (!inventory.Remove(item, 1))
        {
            Raise("Предмета нет в инвентаре", false);
            return false;
        }

        if (old != null)
        {
            // Место под прежний предмет проверяем уже после изъятия нового: слот мог освободиться
            if (!inventory.CanAdd(old, 1))
            {
                inventory.Add(item, 1);   // откат: возвращаем взятый предмет на место
                Raise("Инвентарь полон: нет места для " + old.displayName, false);
                return false;
            }
            inventory.Add(old, 1);
        }

        slot.item = item;

        // Активный слот: берём предмет в руки или убираем, если он для рук не предназначен
        if (item.IsHeldInHands)
        {
            if (autoActivateOnEquip || (hasActive && activeType == slot.type))
            {
                hasActive = true;
                activeType = slot.type;
            }
        }
        else if (hasActive && activeType == slot.type)
        {
            hasActive = false;
        }

        Raise("Экипировано: " + item.displayName, true);
        NotifyChanged();
        return true;
    }

    // Снимает предмет из слота и возвращает его в инвентарь
    public bool Unequip(EquipmentSlotType type)
    {
        var slot = GetSlot(type);
        if (slot == null || slot.item == null)
        {
            Raise("Слот пуст", false);
            return false;
        }

        if (inventory == null || !inventory.CanAdd(slot.item, 1))
        {
            Raise("Инвентарь полон: нет места для " + slot.item.displayName, false);
            return false;
        }

        ItemData item = slot.item;
        inventory.Add(item, 1);
        slot.item = null;

        if (hasActive && activeType == type) hasActive = false;

        Raise("Снято: " + item.displayName, true);
        NotifyChanged();
        return true;
    }

    // ================== ПРЕДМЕТ В РУКАХ ==================

    // Берёт в руки предмет из слота. Возвращает false, если слот пуст или предмет нельзя держать в руках.
    public bool SetActive(EquipmentSlotType type)
    {
        var slot = GetSlot(type);
        if (slot == null || slot.item == null || !slot.item.IsHeldInHands) return false;

        hasActive = true;
        activeType = type;
        NotifyChanged();
        return true;
    }

    // Та же клавиша повторно убирает предмет из рук
    public void ToggleActive(EquipmentSlotType type)
    {
        if (hasActive && activeType == type) Holster();
        else SetActive(type);
    }

    // Убрать предмет из рук (он остаётся экипированным в слоте)
    public void Holster()
    {
        if (!hasActive) return;
        hasActive = false;
        NotifyChanged();
    }

    // Быстрая смена: следующий (+1) или предыдущий (-1) слот с предметом для рук
    public void CycleActive(int direction)
    {
        EnsureSlots();

        var held = new List<EquipmentSlotType>();
        foreach (var s in slots)
            if (s.item != null && s.item.IsHeldInHands) held.Add(s.type);
        if (held.Count == 0) return;

        int index = hasActive ? held.IndexOf(activeType) : -1;
        int next;
        if (index < 0) next = direction >= 0 ? 0 : held.Count - 1;
        else next = (index + (direction >= 0 ? 1 : -1) + held.Count) % held.Count;

        SetActive(held[next]);
    }

    // ================== СОБЫТИЯ ==================

    void NotifyChanged()
    {
        var now = ActiveItem;
        if (now != reportedActive)
        {
            reportedActive = now;
            if (ActiveItemChanged != null) ActiveItemChanged(now);
        }
        if (Changed != null) Changed();
    }

    void Raise(string text, bool success)
    {
        if (MessageRaised != null) MessageRaised(text, success);
        if (notifier != null) notifier.Say(text);
    }
}
