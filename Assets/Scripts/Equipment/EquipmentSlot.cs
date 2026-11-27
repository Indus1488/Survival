using System;

// Один слот экипировки: тип слота и предмет, который в нём лежит (или null).
// Предмет в слоте уже убран из Inventory, поэтому он существует только в одном месте.
[Serializable]
public class EquipmentSlot
{
    public EquipmentSlotType type;
    public ItemData item;

    public EquipmentSlot() { }

    public EquipmentSlot(EquipmentSlotType type)
    {
        this.type = type;
    }

    public bool IsEmpty
    {
        get { return item == null; }
    }

    public string DisplayName
    {
        get { return GetDisplayName(type); }
    }

    // Названия слотов для интерфейса. Для нового слота без названия показывается имя значения enum.
    public static string GetDisplayName(EquipmentSlotType type)
    {
        switch (type)
        {
            case EquipmentSlotType.Primary: return "Основной";
            case EquipmentSlotType.Secondary: return "Вторичный";
            case EquipmentSlotType.Tool: return "Инструмент";
            case EquipmentSlotType.Utility: return "Дополнительный";
            default: return type.ToString();
        }
    }
}
