using UnityEngine;
using UnityEngine.InputSystem;

// Быстрая смена предметов в руках (Unity Input System). Вешается на Capsule (объект игрока).
//   1, 2, 3, 4   - взять в руки предмет из слота по порядку (Основной, Вторичный, Инструмент, Дополнительный).
//                  Повторное нажатие убирает предмет из рук.
//   H            - убрать предмет из рук.
//   Колесо мыши  - следующий/предыдущий экипированный предмет.
// Существующие клавиши (WASD, Shift, Ctrl, Space, E, Tab, ЛКМ) не затрагиваются.
// Пока открыто любое окно с освобождённым курсором (экипировка, крафт), быстрые клавиши не работают.
public class EquipmentInput : MonoBehaviour
{
    public EquipmentManager equipment;
    public EquipmentWindow window;

    [Tooltip("Клавиша №i относится к i-му слоту. Для новых слотов добавьте клавиши в конец списка.")]
    public Key[] slotKeys = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4 };
    public Key holsterKey = Key.H;
    public bool useMouseWheel = true;

    void Awake()
    {
        if (equipment == null) equipment = GetComponent<EquipmentManager>();
        if (window == null) window = GetComponent<EquipmentWindow>();
    }

    void Update()
    {
        if (equipment == null) return;
        if (window != null && window.IsOpen) return;
        if (Cursor.lockState != CursorLockMode.Locked) return;

        var keyboard = Keyboard.current;
        if (keyboard != null)
        {
            var slots = equipment.Slots;
            for (int i = 0; i < slotKeys.Length && i < slots.Count; i++)
            {
                if (keyboard[slotKeys[i]].wasPressedThisFrame)
                    equipment.ToggleActive(slots[i].type);
            }

            if (keyboard[holsterKey].wasPressedThisFrame)
                equipment.Holster();
        }

        if (useMouseWheel && Mouse.current != null)
        {
            float scroll = Mouse.current.scroll.ReadValue().y;
            if (scroll > 0.1f) equipment.CycleActive(-1);
            else if (scroll < -0.1f) equipment.CycleActive(1);
        }
    }
}
