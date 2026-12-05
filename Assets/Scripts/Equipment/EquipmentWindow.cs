using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Окно экипировки (временное, на IMGUI, в одном стиле с SurvivalHUD и окном крафта).
// Вешается на Capsule (объект игрока).
//
//   I            - открыть/закрыть окно (Esc тоже закрывает)
//   Стрелки      - выбор предмета в списке инвентаря
//   Enter        - экипировать выбранный предмет (расходник — использовать)
//   Мышь         - кнопки "Экипировать", "Снять", "В руки / Убрать"
//
// Слева: слоты экипировки. Справа: предметы из существующего Inventory.
// Пока окно открыто, отключаются PlayerMovement и PlayerInteractor, показывается курсор.
// Когда окно закрыто, внизу экрана рисуется компактная панель слотов (можно выключить).
public class EquipmentWindow : MonoBehaviour
{
    public EquipmentManager equipment;
    public Inventory inventory;
    [Tooltip("Использование еды, воды и лекарств. Если пусто, берётся с этого же объекта; без него кнопка \"Использовать\" неактивна.")]
    public ConsumableUser consumables;
    public Key toggleKey = Key.I;

    [Tooltip("Что отключать, пока окно открыто. Если пусто, найдутся PlayerMovement и PlayerInteractor. " +
             "Если камерой управляет другой скрипт, добавьте его сюда.")]
    public MonoBehaviour[] disableWhileOpen;

    [Tooltip("Показывать панель слотов внизу экрана, когда окно закрыто.")]
    public bool showQuickBar = true;

    public bool IsOpen { get; private set; }

    struct Row
    {
        public ItemData item;
        public int count;
    }

    readonly List<Row> rows = new List<Row>();
    readonly List<Behaviour> disabledByUs = new List<Behaviour>();

    ItemData selected;
    Vector2 scroll;
    string status = "";
    bool statusOk;

    // Действия из кнопок выполняются в Update, а не прямо в OnGUI:
    // иначе список элементов интерфейса меняется посреди отрисовки и IMGUI выдаёт ошибки
    Action pending;

    CursorLockMode prevLock;
    bool prevVisible;

    GUIStyle label, small, title, wrapped, button, rowButton, bigButton;
    int styleScreenHeight;

    void Awake()
    {
        if (equipment == null) equipment = GetComponent<EquipmentManager>();
        if (inventory == null) inventory = GetComponent<Inventory>();
        if (consumables == null) consumables = GetComponent<ConsumableUser>();

        if (disableWhileOpen == null || disableWhileOpen.Length == 0)
        {
            var list = new List<MonoBehaviour>();
            foreach (var mb in GetComponents<MonoBehaviour>())
            {
                if (mb == null) continue;
                if (mb.GetType().Name == "PlayerMovement" || mb is PlayerInteractor)
                    list.Add(mb);
            }
            disableWhileOpen = list.ToArray();
        }
    }

    void OnEnable()
    {
        if (equipment == null) equipment = GetComponent<EquipmentManager>();
        if (equipment != null) equipment.MessageRaised += OnMessage;
    }

    void OnDisable()
    {
        if (equipment != null) equipment.MessageRaised -= OnMessage;
        if (IsOpen) Close(true);
    }

    void OnMessage(string text, bool success)
    {
        status = text;
        statusOk = success;
    }

    // ================== ОБНОВЛЕНИЕ ==================
    void Update()
    {
        if (pending != null)
        {
            var action = pending;
            pending = null;
            action();
        }

        var keyboard = Keyboard.current;
        if (keyboard == null) return;

        if (keyboard[toggleKey].wasPressedThisFrame)
        {
            if (IsOpen) Close(false); else Open();
            return;
        }

        if (!IsOpen) return;

        if (keyboard.escapeKey.wasPressedThisFrame) { Close(false); return; }

        RefreshRows();

        if (rows.Count > 0)
        {
            int index = IndexOfSelected();
            if (keyboard.downArrowKey.wasPressedThisFrame) selected = rows[(index + 1) % rows.Count].item;
            if (keyboard.upArrowKey.wasPressedThisFrame) selected = rows[(index - 1 + rows.Count) % rows.Count].item;
            if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame) ActivateSelected();
        }
    }

    public void Open()
    {
        if (IsOpen || equipment == null) return;

        // Если нужные компоненты уже отключены, другое окно (например, крафт) владеет управлением
        foreach (var b in disableWhileOpen)
            if (b != null && !b.enabled) return;

        RefreshRows();
        status = "";
        IsOpen = true;

        prevLock = Cursor.lockState;
        prevVisible = Cursor.visible;

        disabledByUs.Clear();
        foreach (var b in disableWhileOpen)
        {
            if (b == null) continue;
            b.enabled = false;
            disabledByUs.Add(b);
        }

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    public void Close(bool immediate)
    {
        if (!IsOpen) return;
        IsOpen = false;

        Cursor.lockState = prevLock;
        Cursor.visible = prevVisible;

        var toEnable = new List<Behaviour>(disabledByUs);
        disabledByUs.Clear();

        // Управление возвращаем со следующего кадра: иначе нажатие Esc, закрывшее окно,
        // тут же попало бы в PlayerMovement и снова освободило курсор
        if (immediate || !isActiveAndEnabled)
            Enable(toEnable);
        else
            StartCoroutine(EnableNextFrame(toEnable));
    }

    IEnumerator EnableNextFrame(List<Behaviour> list)
    {
        yield return null;
        Enable(list);
    }

    static void Enable(List<Behaviour> list)
    {
        foreach (var b in list)
            if (b != null) b.enabled = true;
    }

    // Список предметов инвентаря: одинаковые предметы из разных стопок складываются в одну строку
    void RefreshRows()
    {
        rows.Clear();
        if (inventory != null)
        {
            foreach (var stack in inventory.stacks)
            {
                if (stack == null || stack.item == null || stack.count <= 0) continue;

                int found = -1;
                for (int i = 0; i < rows.Count; i++)
                    if (rows[i].item == stack.item) { found = i; break; }

                if (found >= 0)
                {
                    var row = rows[found];
                    row.count += stack.count;
                    rows[found] = row;
                }
                else
                {
                    rows.Add(new Row { item = stack.item, count = stack.count });
                }
            }
        }

        if (IndexOfSelected() < 0)
            selected = rows.Count > 0 ? rows[0].item : null;
    }

    int IndexOfSelected()
    {
        for (int i = 0; i < rows.Count; i++)
            if (rows[i].item == selected) return i;
        return -1;
    }

    void EquipSelected()
    {
        if (selected != null) equipment.Equip(selected);
    }

    void UseSelected()
    {
        if (selected != null && consumables != null) consumables.TryUse(selected);
    }

    // Enter: расходник используем, всё остальное экипируем
    void ActivateSelected()
    {
        if (selected != null && selected.IsConsumable && !selected.equippable) UseSelected();
        else EquipSelected();
    }

    // ================== ОТРИСОВКА ==================
    void BuildStyles()
    {
        styleScreenHeight = Screen.height;
        int size = Mathf.Max(14, Screen.height / 40);

        label = new GUIStyle(GUI.skin.label) { fontSize = size, wordWrap = false, clipping = TextClipping.Clip };
        small = new GUIStyle(label) { fontSize = Mathf.Max(11, Mathf.RoundToInt(size * 0.8f)) };
        title = new GUIStyle(label) { fontSize = Mathf.RoundToInt(size * 1.3f), fontStyle = FontStyle.Bold };
        wrapped = new GUIStyle(label) { wordWrap = true };
        button = new GUIStyle(GUI.skin.button) { fontSize = size };
        rowButton = new GUIStyle(GUI.skin.button)
        {
            fontSize = size,
            alignment = TextAnchor.MiddleLeft,
            padding = new RectOffset(12, 12, 8, 8)
        };
        bigButton = new GUIStyle(GUI.skin.button) { fontSize = size, fontStyle = FontStyle.Bold };
    }

    void OnGUI()
    {
        if (equipment == null) return;
        if (label == null || styleScreenHeight != Screen.height) BuildStyles();

        if (!IsOpen)
        {
            if (showQuickBar) DrawQuickBar();
            return;
        }

        DrawWindow();
    }

    // Компактная панель слотов внизу экрана: номер клавиши, слот, предмет; подсвечен предмет в руках
    void DrawQuickBar()
    {
        var slots = equipment.Slots;
        int n = slots.Count;
        if (n == 0) return;

        float w = Screen.width, h = Screen.height;
        float cellW = Mathf.Min(label.fontSize * 9f, (w - 40f) / n);
        float cellH = label.fontSize * 2.9f;
        float x0 = (w - cellW * n) / 2f;
        float y = h - cellH - 14f;
        float line = small.fontSize * 1.6f;

        Color old = GUI.color;
        for (int i = 0; i < n; i++)
        {
            var slot = slots[i];
            bool active = equipment.HasActive && equipment.ActiveType == slot.type
                          && slot.item != null && slot.item.IsHeldInHands;

            var r = new Rect(x0 + i * cellW, y, cellW - 4f, cellH);

            GUI.color = active ? new Color(0.45f, 1f, 0.45f, 0.95f) : new Color(1f, 1f, 1f, 0.7f);
            GUI.Box(r, GUIContent.none);

            GUI.color = slot.IsEmpty ? new Color(1f, 1f, 1f, 0.5f) : Color.white;
            GUI.Label(new Rect(r.x + 8f, r.y + 4f, r.width - 16f, line), "[" + (i + 1) + "] " + slot.DisplayName, small);
            GUI.Label(new Rect(r.x + 8f, r.y + 4f + small.fontSize * 1.5f, r.width - 16f, line),
                      slot.IsEmpty ? "—" : slot.item.displayName, small);
        }
        GUI.color = old;
    }

    void DrawWindow()
    {
        float size = label.fontSize;
        float w = Mathf.Min(Screen.width * 0.94f, size * 46f);
        float h = Mathf.Min(Screen.height * 0.9f, size * 28f);
        var rect = new Rect((Screen.width - w) / 2f, (Screen.height - h) / 2f, w, h);

        GUI.color = new Color(0f, 0f, 0f, 0.88f);
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = Color.white;

        GUILayout.BeginArea(new Rect(rect.x + 16f, rect.y + 12f, rect.width - 32f, rect.height - 24f));

        GUILayout.Label("Экипировка", title);
        GUILayout.Label("I или Esc — закрыть    Стрелки — выбор    Enter — экипировать/использовать    1–4 в игре — предмет в руки", small);
        GUILayout.Space(8f);

        GUILayout.BeginHorizontal();
        DrawSlots(rect.width * 0.46f);
        GUILayout.Space(16f);
        DrawInventoryPanel();
        GUILayout.EndHorizontal();

        GUILayout.EndArea();
    }

    // Левая часть: слоты экипировки
    void DrawSlots(float width)
    {
        GUILayout.BeginVertical(GUILayout.Width(width));
        GUILayout.Label("Слоты", title);

        foreach (var slot in equipment.Slots)
        {
            var type = slot.type;
            bool active = equipment.HasActive && equipment.ActiveType == type
                          && slot.item != null && slot.item.IsHeldInHands;

            GUILayout.BeginHorizontal();
            GUILayout.Label(slot.DisplayName + ":", label, GUILayout.Width(label.fontSize * 7f));

            string text = slot.IsEmpty ? "— пусто —" : slot.item.displayName + (active ? "  (в руках)" : "");
            GUILayout.Label(text, label, GUILayout.ExpandWidth(true));

            bool canHold = !slot.IsEmpty && slot.item.IsHeldInHands;
            GUI.enabled = canHold;
            if (GUILayout.Button(active ? "Убрать" : "В руки", button, GUILayout.Width(label.fontSize * 5.5f)))
                pending = () => equipment.ToggleActive(type);

            GUI.enabled = !slot.IsEmpty;
            if (GUILayout.Button("Снять", button, GUILayout.Width(label.fontSize * 4.5f)))
                pending = () => equipment.Unequip(type);
            GUI.enabled = true;

            GUILayout.EndHorizontal();
            GUILayout.Space(4f);
        }

        GUILayout.EndVertical();
    }

    // Правая часть: предметы из инвентаря и сведения о выбранном
    void DrawInventoryPanel()
    {
        GUILayout.BeginVertical();

        int slotCount = inventory != null ? inventory.slotCount : 0;
        int used = inventory != null ? inventory.stacks.Count : 0;
        GUILayout.Label("Инвентарь  " + used + "/" + slotCount, title);

        scroll = GUILayout.BeginScrollView(scroll);
        if (rows.Count == 0)
            GUILayout.Label("Пусто", label);

        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            bool can = row.item.equippable;
            bool usable = row.item.IsConsumable;

            GUI.backgroundColor = row.item == selected ? new Color(0.45f, 0.8f, 0.45f) : Color.white;
            GUI.contentColor = (can || usable) ? Color.white : new Color(1f, 1f, 1f, 0.5f);

            string text = row.item.displayName + "  ×" + row.count;
            if (can) text += "   [" + EquipmentSlot.GetDisplayName(row.item.equipSlot) + "]";
            else if (usable) text += "   [Расходник]";

            if (GUILayout.Button(text, rowButton))
            {
                var item = row.item;
                pending = () => selected = item;
            }
        }
        GUI.backgroundColor = Color.white;
        GUI.contentColor = Color.white;
        GUILayout.EndScrollView();

        DrawDetails();

        GUILayout.EndVertical();
    }

    static string DescribeEffect(ItemData item)
    {
        string s = "";
        if (item.healthRestore > 0f) s += "здоровье +" + item.healthRestore.ToString("0.#") + "  ";
        if (item.hungerRestore > 0f) s += "еда +" + item.hungerRestore.ToString("0.#") + "  ";
        if (item.thirstRestore > 0f) s += "вода +" + item.thirstRestore.ToString("0.#") + "  ";
        return s.TrimEnd();
    }

    void DrawDetails()
    {
        GUILayout.Space(6f);

        if (selected != null)
        {
            GUILayout.Label(selected.displayName, title);
            GUILayout.Label("Количество в инвентаре: " + equipment.InventoryCount(selected), label);

            if (selected.equippable)
            {
                GUILayout.Label("Слот: " + EquipmentSlot.GetDisplayName(selected.equipSlot)
                                + (selected.usableInHands ? "   •   можно держать в руках" : "   •   только в слот"), label);
                if (selected.usableInHands && selected.heldPrefab == null)
                    GUILayout.Label("Модель для рук не назначена (предмет экипируется без неё)", small);
            }
            else if (!selected.IsConsumable)
            {
                GUILayout.Label("Этот предмет нельзя экипировать", label);
            }

            if (selected.IsConsumable)
            {
                GUILayout.Label("Эффект: " + DescribeEffect(selected) + "   •   " + selected.useSeconds.ToString("0.#") + " с", label);
            }
        }

        GUILayout.FlexibleSpace();

        // Статус рисуется всегда (даже пустой), чтобы число элементов не менялось между событиями IMGUI
        GUI.contentColor = statusOk ? new Color(0.6f, 1f, 0.6f) : new Color(1f, 0.5f, 0.45f);
        GUILayout.Label(status, wrapped, GUILayout.Height(label.fontSize * 2.4f));
        GUI.contentColor = Color.white;

        bool canUse = selected != null && selected.IsConsumable && consumables != null;
        GUI.enabled = canUse;
        if (GUILayout.Button("Использовать (Enter)", bigButton, GUILayout.Height(label.fontSize * 2.4f)))
            pending = UseSelected;

        GUI.enabled = selected != null && selected.equippable;
        if (GUILayout.Button("Экипировать (Enter)", bigButton, GUILayout.Height(label.fontSize * 2.4f)))
            pending = EquipSelected;
        GUI.enabled = true;
    }
}
