using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Интерфейс инвентаря в стиле Rust, без лишнего текста (временный, на IMGUI).
// Вешается на Capsule (объект игрока). Заменяет старые окна: список инвентаря по Tab (SurvivalHUD),
// окно экипировки (EquipmentWindow, клавиша I) и ввод 1-4 (EquipmentInput); они отключаются сами.
// Окно крафта (C) работает как раньше.
//
// ХОТБАР: 6 полупрозрачных квадратов внизу экрана, клавиши 1-6 и колесо мыши.
//   Снаряжение берётся в руки (повторное нажатие убирает), еда/вода/лекарства используются.
//   Новые предметы (подобранные или созданные) сами встают в свободный слот.
//
// ИНВЕНТАРЬ (Tab, Esc закрывает): сетка слотов с иконками и слоты экипировки слева.
//   Клик по предмету: справа появляются название, описание и кнопки.
//   Двойной клик или правая кнопка: использовать / экипировать / снять.
//   Перетаскивание: инвентарь -> хотбар (назначить), хотбар <-> хотбар (поменять),
//   инвентарь -> слот экипировки (надеть), слот экипировки -> инвентарь (снять),
//   хотбар -> за пределы слотов (очистить слот хотбара).
//
// Иконки: ItemData.icon, а если пусто, рисуются заглушки (ItemIcons).
[RequireComponent(typeof(Inventory))]
[RequireComponent(typeof(EquipmentManager))]
[RequireComponent(typeof(ConsumableUser))]
public class InventoryUI : MonoBehaviour
{
    [Header("Ссылки (если пусто, берутся с этого же объекта)")]
    public Inventory inventory;
    public EquipmentManager equipment;
    public ConsumableUser consumables;
    public PlayerStats stats;

    [Header("Клавиши")]
    public Key inventoryKey = Key.Tab;
    public Key holsterKey = Key.H;
    public Key[] hotbarKeys =
    {
        Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6
    };
    public bool useMouseWheel = true;

    [Header("Вид")]
    [Tooltip("Маленькие цифры 1-6 в углу слотов хотбара.")]
    public bool showSlotNumbers = true;
    [Tooltip("Сколько слотов в ряду сетки инвентаря.")]
    [Range(3, 8)] public int inventoryColumns = 5;
    [Tooltip("Размер слота в долях высоты экрана.")]
    [Range(0.04f, 0.12f)] public float slotSize = 0.07f;

    [Header("Поведение")]
    [Tooltip("Новые расходники и снаряжение сами встают в свободный слот хотбара.")]
    public bool autoFillHotbar = true;
    [Tooltip("Что отключается, пока открыт инвентарь. Если пусто: PlayerMovement и PlayerInteractor.")]
    public MonoBehaviour[] disableWhileOpen;

    public bool IsOpen { get; private set; }

    const int HotbarSize = 6;

    // ---------- данные ----------
    readonly ItemData[] hotbar = new ItemData[HotbarSize];

    enum Kind { None, Inv, Hot, Eq }

    struct Slot
    {
        public Kind kind;
        public int index;
        public Slot(Kind k, int i) { kind = k; index = i; }
        public bool IsNone { get { return kind == Kind.None; } }
        public bool Same(Slot o) { return kind == o.kind && index == o.index; }
    }

    struct SlotRect
    {
        public Slot slot;
        public Rect rect;
    }

    readonly List<SlotRect> layout = new List<SlotRect>();
    Rect panelRect, detailsRect, hotbarRect;
    float u, gap;

    Slot selected;
    Slot pressed;
    Vector2 pressPos;
    bool dragging;

    readonly List<Behaviour> disabledByUs = new List<Behaviour>();
    CursorLockMode prevLock;
    bool prevVisible;

    GUIStyle nameStyle, descStyle, smallStyle, countStyle, numberStyle, buttonStyle;
    int styleScreenHeight;
    float styleSize;

    // ================== ЖИЗНЕННЫЙ ЦИКЛ ==================
    void Awake()
    {
        if (inventory == null) inventory = GetComponent<Inventory>();
        if (equipment == null) equipment = GetComponent<EquipmentManager>();
        if (consumables == null) consumables = GetComponent<ConsumableUser>();
        if (stats == null) stats = GetComponent<PlayerStats>();

        // Старый интерфейс отключаем, чтобы окна не накладывались друг на друга
        var oldWindow = GetComponent<EquipmentWindow>();
        if (oldWindow != null) oldWindow.enabled = false;
        var oldInput = GetComponent<EquipmentInput>();
        if (oldInput != null) oldInput.enabled = false;
        var oldHud = GetComponent<SurvivalHUD>();
        if (oldHud != null) oldHud.showInventoryList = false;

        if (disableWhileOpen == null || disableWhileOpen.Length == 0)
        {
            var list = new List<MonoBehaviour>();
            foreach (var mb in GetComponents<MonoBehaviour>())
            {
                if (mb == null) continue;
                if (mb.GetType().Name == "PlayerMovement" || mb is PlayerInteractor) list.Add(mb);
            }
            disableWhileOpen = list.ToArray();
        }
    }

    void OnEnable()
    {
        if (inventory != null) inventory.ItemAdded += OnItemAdded;
        if (stats != null) stats.Died += OnDied;
    }

    void OnDisable()
    {
        if (inventory != null) inventory.ItemAdded -= OnItemAdded;
        if (stats != null) stats.Died -= OnDied;
        if (IsOpen) Close();
    }

    void Start()
    {
        // Предметы, которые уже лежат в инвентаре на старте, тоже раскладываем по хотбару
        if (inventory != null)
            foreach (var s in new List<ItemStack>(inventory.stacks))
                if (s.item != null) AutoFill(s.item);
    }

    void OnDied(string cause) { Close(); }

    void OnItemAdded(ItemData item, int amount) { AutoFill(item); }

    void AutoFill(ItemData item)
    {
        if (!autoFillHotbar || item == null) return;
        if (!item.equippable && !item.IsConsumable) return;
        if (IndexInHotbar(item) >= 0) return;

        for (int i = 0; i < HotbarSize; i++)
        {
            if (hotbar[i] == null) { hotbar[i] = item; return; }
        }
    }

    int IndexInHotbar(ItemData item)
    {
        for (int i = 0; i < HotbarSize; i++)
            if (hotbar[i] == item) return i;
        return -1;
    }

    bool IsEquipped(ItemData item)
    {
        if (equipment == null || item == null) return false;
        foreach (var s in equipment.Slots)
            if (s.item == item) return true;
        return false;
    }

    // Предмет в хотбаре есть, пока он лежит в инвентаре или надет
    bool Available(ItemData item)
    {
        return item != null && (inventory.Count(item) > 0 || IsEquipped(item));
    }

    // ================== ВВОД ==================
    void Update()
    {
        if (inventory == null || equipment == null) return;

        for (int i = 0; i < HotbarSize; i++)
            if (hotbar[i] != null && !Available(hotbar[i])) hotbar[i] = null;

        var keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard[inventoryKey].wasPressedThisFrame)
            {
                if (IsOpen) Close(); else Open();
            }
            else if (IsOpen && keyboard.escapeKey.wasPressedThisFrame)
            {
                Close();
            }
        }

        if (IsOpen) return;
        if (Cursor.lockState != CursorLockMode.Locked || Time.timeScale <= 0f) return;
        if (stats != null && stats.IsDead) return;

        if (keyboard != null)
        {
            for (int i = 0; i < hotbarKeys.Length && i < HotbarSize; i++)
                if (keyboard[hotbarKeys[i]].wasPressedThisFrame) ActivateHotbar(i);

            if (keyboard[holsterKey].wasPressedThisFrame) equipment.Holster();
        }

        if (useMouseWheel && Mouse.current != null)
        {
            float scroll = Mouse.current.scroll.ReadValue().y;
            if (scroll > 0.1f) CycleHotbar(-1);
            else if (scroll < -0.1f) CycleHotbar(1);
        }
    }

    // Клавиша слота: снаряжение берём в руки (повторно убираем), расходник используем
    void ActivateHotbar(int i)
    {
        var item = hotbar[i];
        if (item == null) return;

        if (item.equippable)
        {
            var slot = equipment.GetSlot(item.equipSlot);
            if (slot != null && slot.item == item)
            {
                if (item.IsHeldInHands) equipment.ToggleActive(item.equipSlot);
            }
            else if (equipment.Equip(item))
            {
                bool inHands = equipment.HasActive && equipment.ActiveType == item.equipSlot;
                if (item.IsHeldInHands && !inHands) equipment.SetActive(item.equipSlot);
            }
        }
        else if (item.IsConsumable)
        {
            consumables.TryUse(item);
        }
    }

    // Колесо: перебор слотов хотбара, в которых лежит предмет для рук
    void CycleHotbar(int dir)
    {
        int current = -1;
        var active = equipment.ActiveItem;
        if (active != null) current = IndexInHotbar(active);

        for (int step = 1; step <= HotbarSize; step++)
        {
            int i = ((current < 0 ? (dir > 0 ? -1 : 0) : current) + dir * step + HotbarSize * 2) % HotbarSize;
            var it = hotbar[i];
            if (it != null && it.IsHeldInHands)
            {
                ActivateHotbar(i);
                return;
            }
        }
    }

    // ================== ОТКРЫТЬ / ЗАКРЫТЬ ==================
    void Open()
    {
        if (IsOpen) return;
        if (stats != null && stats.IsDead) return;

        // Если нужные компоненты уже отключены, другое окно (например, крафт) владеет управлением
        foreach (var b in disableWhileOpen)
            if (b != null && !b.enabled) return;

        IsOpen = true;
        selected = new Slot(Kind.None, 0);
        pressed = selected;
        dragging = false;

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

    void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        dragging = false;

        Cursor.lockState = prevLock == CursorLockMode.None ? CursorLockMode.Locked : prevLock;
        Cursor.visible = prevLock == CursorLockMode.None ? false : prevVisible;

        foreach (var b in disabledByUs)
            if (b != null) b.enabled = true;
        disabledByUs.Clear();
    }

    // ================== ДОСТУП К СЛОТАМ ==================
    ItemData ItemAt(Slot s)
    {
        switch (s.kind)
        {
            case Kind.Inv:
                return s.index >= 0 && s.index < inventory.stacks.Count ? inventory.stacks[s.index].item : null;
            case Kind.Hot:
                return s.index >= 0 && s.index < HotbarSize ? hotbar[s.index] : null;
            case Kind.Eq:
                return s.index >= 0 && s.index < equipment.Slots.Count ? equipment.Slots[s.index].item : null;
        }
        return null;
    }

    int CountAt(Slot s)
    {
        var item = ItemAt(s);
        if (item == null) return 0;
        if (s.kind == Kind.Inv) return inventory.stacks[s.index].count;
        if (s.kind == Kind.Hot) return inventory.Count(item);
        return 1;
    }

    // ================== ДЕЙСТВИЯ НАД ПРЕДМЕТОМ ==================
    // Двойной клик / правая кнопка: основное действие для предмета в слоте
    void PrimaryAction(Slot s)
    {
        var item = ItemAt(s);
        if (item == null) return;

        if (s.kind == Kind.Eq) { equipment.Unequip(equipment.Slots[s.index].type); return; }
        if (s.kind == Kind.Hot) { ActivateHotbar(s.index); return; }

        if (item.IsConsumable) consumables.TryUse(item);
        else if (item.equippable) equipment.Equip(item);
    }

    void ClearFromHotbar(ItemData item)
    {
        for (int i = 0; i < HotbarSize; i++)
            if (hotbar[i] == item) hotbar[i] = null;
    }

    void Drop(Slot src, Slot dst)
    {
        var item = ItemAt(src);
        if (item == null || src.Same(dst)) return;

        switch (dst.kind)
        {
            case Kind.None:
                if (src.kind == Kind.Hot) hotbar[src.index] = null;
                else if (src.kind == Kind.Eq) equipment.Unequip(equipment.Slots[src.index].type);
                break;

            case Kind.Hot:
                if (src.kind == Kind.Hot)
                {
                    var tmp = hotbar[dst.index];
                    hotbar[dst.index] = hotbar[src.index];
                    hotbar[src.index] = tmp;
                }
                else
                {
                    ClearFromHotbar(item);
                    hotbar[dst.index] = item;
                }
                break;

            case Kind.Inv:
                if (src.kind == Kind.Inv) inventory.Swap(src.index, dst.index);
                else if (src.kind == Kind.Eq) equipment.Unequip(equipment.Slots[src.index].type);
                break;

            case Kind.Eq:
                if (src.kind == Kind.Eq) break;
                if (item.equippable && equipment.Slots[dst.index].type == item.equipSlot) equipment.Equip(item);
                else if (consumables != null && consumables.notifier != null) consumables.notifier.Say("Сюда не подходит");
                break;
        }
    }

    // ================== ОТРИСОВКА ==================
    void EnsureStyles()
    {
        if (nameStyle != null && styleScreenHeight == Screen.height) return;
        styleScreenHeight = Screen.height;

        u = Mathf.Clamp(Screen.height * slotSize, 40f, 96f);
        // Влезть по ширине: слоты экипировки + сетка + панель описания + отступы
        float maxByWidth = Screen.width * 0.95f / (inventoryColumns + 1f + 4.6f + 1.4f);
        u = Mathf.Min(u, maxByWidth);
        gap = Mathf.Max(3f, u * 0.07f);
        styleSize = u;

        nameStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(u * 0.30f), fontStyle = FontStyle.Bold, wordWrap = true,
            normal = { textColor = Color.white }
        };
        descStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(u * 0.23f), wordWrap = true,
            normal = { textColor = new Color(0.82f, 0.84f, 0.86f) }
        };
        smallStyle = new GUIStyle(descStyle)
        {
            fontSize = Mathf.RoundToInt(u * 0.2f),
            normal = { textColor = new Color(0.65f, 0.85f, 0.6f) }
        };
        countStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(u * 0.24f), fontStyle = FontStyle.Bold,
            alignment = TextAnchor.LowerRight, normal = { textColor = Color.white }
        };
        numberStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(u * 0.2f), alignment = TextAnchor.UpperLeft,
            normal = { textColor = new Color(1f, 1f, 1f, 0.55f) }
        };
        buttonStyle = new GUIStyle(GUI.skin.button) { fontSize = Mathf.RoundToInt(u * 0.25f) };
    }

    // Считает прямоугольники всех слотов. Вызывается на каждое событие OnGUI.
    void BuildLayout()
    {
        layout.Clear();

        // Хотбар: всегда внизу по центру
        float hbW = HotbarSize * u + (HotbarSize - 1) * gap;
        float hbX = (Screen.width - hbW) * 0.5f;
        float hbY = Screen.height - u - Screen.height * 0.025f;
        hotbarRect = new Rect(hbX, hbY, hbW, u);
        for (int i = 0; i < HotbarSize; i++)
            layout.Add(new SlotRect { slot = new Slot(Kind.Hot, i), rect = new Rect(hbX + i * (u + gap), hbY, u, u) });

        if (!IsOpen) return;

        int cols = inventoryColumns;
        int rows = Mathf.Max(1, Mathf.CeilToInt(inventory.slotCount / (float)cols));
        int eqCount = equipment.Slots.Count;

        float pad = u * 0.35f;
        float gridW = cols * u + (cols - 1) * gap;
        float gridH = rows * u + (rows - 1) * gap;
        float eqH = eqCount * u + (eqCount - 1) * gap;
        float contentH = Mathf.Max(Mathf.Max(gridH, eqH), u * 5.4f);
        float detailsW = u * 4.6f;

        float totalW = pad + u + pad + gridW + pad + detailsW + pad;
        float totalH = contentH + pad * 2f;
        float px = (Screen.width - totalW) * 0.5f;
        float py = Mathf.Max(8f, Mathf.Min((Screen.height - totalH) * 0.5f, hbY - gap * 3f - totalH));
        panelRect = new Rect(px, py, totalW, totalH);

        float eqX = px + pad, gridX = eqX + u + pad;
        float top = py + pad;

        for (int i = 0; i < eqCount; i++)
            layout.Add(new SlotRect { slot = new Slot(Kind.Eq, i), rect = new Rect(eqX, top + i * (u + gap), u, u) });

        for (int i = 0; i < inventory.slotCount; i++)
        {
            int cx = i % cols, cy = i / cols;
            layout.Add(new SlotRect
            {
                slot = new Slot(Kind.Inv, i),
                rect = new Rect(gridX + cx * (u + gap), top + cy * (u + gap), u, u)
            });
        }

        detailsRect = new Rect(gridX + gridW + pad, top, detailsW, contentH);
    }

    Slot HitTest(Vector2 pos)
    {
        foreach (var sr in layout)
            if (sr.rect.Contains(pos)) return sr.slot;
        return new Slot(Kind.None, 0);
    }

    Rect RectOf(Slot s)
    {
        foreach (var sr in layout)
            if (sr.slot.Same(s)) return sr.rect;
        return new Rect();
    }

    void OnGUI()
    {
        if (inventory == null || equipment == null) return;
        if (stats != null && stats.IsDead) return;

        EnsureStyles();
        BuildLayout();

        var e = Event.current;
        if (IsOpen) HandleMouse(e);

        if (e.type == EventType.Repaint) DrawAll();

        if (IsOpen) DrawDetails();

        if (e.type == EventType.Repaint && IsOpen && dragging) DrawGhost();
    }

    void HandleMouse(Event e)
    {
        if (e.type == EventType.MouseDown)
        {
            var hit = HitTest(e.mousePosition);
            if (hit.IsNone || ItemAt(hit) == null)
            {
                if (!hit.IsNone && e.button == 0) selected = new Slot(Kind.None, 0);
                return;
            }

            if (e.button == 1)
            {
                selected = hit;
                PrimaryAction(hit);
                e.Use();
                return;
            }

            if (e.button == 0)
            {
                selected = hit;
                if (e.clickCount >= 2)
                {
                    PrimaryAction(hit);
                    pressed = new Slot(Kind.None, 0);
                }
                else
                {
                    pressed = hit;
                    pressPos = e.mousePosition;
                    dragging = false;
                }
                e.Use();
            }
        }
        else if (e.type == EventType.MouseDrag)
        {
            if (!pressed.IsNone && !dragging && (e.mousePosition - pressPos).sqrMagnitude > 36f)
                dragging = true;
            if (!pressed.IsNone) e.Use();
        }
        else if (e.type == EventType.MouseUp && e.button == 0)
        {
            if (!pressed.IsNone && dragging)
            {
                Drop(pressed, HitTest(e.mousePosition));
                e.Use();
            }
            pressed = new Slot(Kind.None, 0);
            dragging = false;
        }
    }

    // ---------- рисование ----------
    static void Fill(Rect r, Color c)
    {
        Color old = GUI.color;
        GUI.color = c;
        GUI.DrawTexture(r, Texture2D.whiteTexture);
        GUI.color = old;
    }

    static void Border(Rect r, float t, Color c)
    {
        Fill(new Rect(r.x, r.y, r.width, t), c);
        Fill(new Rect(r.x, r.yMax - t, r.width, t), c);
        Fill(new Rect(r.x, r.y + t, t, r.height - t * 2f), c);
        Fill(new Rect(r.xMax - t, r.y + t, t, r.height - t * 2f), c);
    }

    static void DrawIcon(Rect r, Texture tex, Rect uv, float alpha)
    {
        if (tex == null) return;
        Color old = GUI.color;
        GUI.color = new Color(1f, 1f, 1f, alpha);
        GUI.DrawTextureWithTexCoords(r, tex, uv);
        GUI.color = old;
    }

    void ShadowLabel(Rect r, string text, GUIStyle style)
    {
        Color old = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.85f);
        GUI.Label(new Rect(r.x + 1.2f, r.y + 1.2f, r.width, r.height), text, style);
        GUI.color = old;
        GUI.Label(r, text, style);
    }

    void DrawAll()
    {
        if (IsOpen)
        {
            Fill(new Rect(0f, 0f, Screen.width, Screen.height), new Color(0f, 0f, 0f, 0.35f));
            Fill(panelRect, new Color(0.05f, 0.055f, 0.06f, 0.72f));
            Fill(detailsRect, new Color(0f, 0f, 0f, 0.3f));
        }

        var active = equipment.ActiveItem;

        foreach (var sr in layout)
        {
            var s = sr.slot;
            var item = ItemAt(s);
            bool isSource = dragging && !pressed.IsNone && pressed.Same(s);

            bool inHands = false;
            if (item != null)
            {
                if (s.kind == Kind.Eq) inHands = equipment.HasActive && equipment.ActiveType == equipment.Slots[s.index].type && active == item;
                else if (s.kind == Kind.Hot) inHands = active != null && active == item;
            }

            Fill(sr.rect, inHands ? new Color(1f, 1f, 1f, 0.28f) : new Color(0f, 0f, 0f, 0.45f));

            Color border = new Color(1f, 1f, 1f, 0.16f);
            float bt = 1f;
            if (inHands) { border = new Color(1f, 1f, 1f, 0.95f); bt = 2f; }
            if (IsOpen && selected.Same(s) && item != null) { border = new Color(0.55f, 0.8f, 1f, 0.95f); bt = 2f; }
            Border(sr.rect, bt, border);

            float ip = u * 0.1f;
            var iconRect = new Rect(sr.rect.x + ip, sr.rect.y + ip, sr.rect.width - ip * 2f, sr.rect.height - ip * 2f);

            if (item != null)
            {
                Rect uv;
                var tex = ItemIcons.GetTexture(item, out uv);
                DrawIcon(iconRect, tex, uv, isSource ? 0.3f : 1f);

                int count = CountAt(s);
                if (count > 1)
                    ShadowLabel(new Rect(sr.rect.x, sr.rect.y, sr.rect.width - 4f, sr.rect.height - 2f), count.ToString(), countStyle);

                // Идёт использование расходника: слот заполняется снизу вверх
                if (s.kind == Kind.Hot && consumables != null && consumables.IsUsing && consumables.CurrentItem == item)
                {
                    float f = consumables.Progress;
                    Fill(new Rect(sr.rect.x, sr.rect.yMax - sr.rect.height * f, sr.rect.width, sr.rect.height * f),
                         new Color(0.6f, 0.95f, 0.5f, 0.35f));
                }
            }
            else if (s.kind == Kind.Eq)
            {
                // Пустой слот экипировки: бледный силуэт того, что сюда ставится
                var tex = ItemIcons.GetSlotGlyph(equipment.Slots[s.index].type);
                DrawIcon(iconRect, tex, new Rect(0f, 0f, 1f, 1f), 0.16f);
            }

            if (s.kind == Kind.Hot && showSlotNumbers)
                GUI.Label(new Rect(sr.rect.x + 4f, sr.rect.y + 2f, sr.rect.width, sr.rect.height), (s.index + 1).ToString(), numberStyle);
        }
    }

    void DrawGhost()
    {
        var item = ItemAt(pressed);
        if (item == null) return;

        Rect uv;
        var tex = ItemIcons.GetTexture(item, out uv);
        Vector2 m = Event.current.mousePosition;
        float size = u * 0.9f;
        DrawIcon(new Rect(m.x - size * 0.5f, m.y - size * 0.5f, size, size), tex, uv, 0.9f);
    }

    // Панель справа: иконка, название, описание, кнопки. Единственное место, где есть текст.
    void DrawDetails()
    {
        var item = ItemAt(selected);
        if (item == null) return;

        float pad = u * 0.25f;
        float x = detailsRect.x + pad;
        float w = detailsRect.width - pad * 2f;
        float y = detailsRect.y + pad;

        var iconBox = new Rect(x, y, u * 1.3f, u * 1.3f);
        if (Event.current.type == EventType.Repaint)
        {
            Fill(iconBox, new Color(0f, 0f, 0f, 0.4f));
            Border(iconBox, 1f, new Color(1f, 1f, 1f, 0.16f));
            Rect uv;
            var tex = ItemIcons.GetTexture(item, out uv);
            float ip = u * 0.1f;
            DrawIcon(new Rect(iconBox.x + ip, iconBox.y + ip, iconBox.width - ip * 2f, iconBox.height - ip * 2f), tex, uv, 1f);
        }
        y = iconBox.yMax + pad * 0.6f;

        GUI.Label(new Rect(x, y, w, u * 0.9f), item.displayName, nameStyle);
        y += nameStyle.CalcHeight(new GUIContent(item.displayName), w) + 2f;

        string desc = string.IsNullOrEmpty(item.description) ? "Описание пока не добавлено." : item.description;
        float dh = descStyle.CalcHeight(new GUIContent(desc), w);
        GUI.Label(new Rect(x, y, w, dh), desc, descStyle);
        y += dh + 4f;

        string stat = StatLine(item);
        if (stat.Length > 0)
        {
            float sh = smallStyle.CalcHeight(new GUIContent(stat), w);
            GUI.Label(new Rect(x, y, w, sh), stat, smallStyle);
        }

        // Кнопки внизу панели
        float bh = u * 0.62f;
        float by = detailsRect.yMax - pad - bh;
        bool equippedNow = selected.kind == Kind.Eq;

        if (item.equippable)
        {
            if (GUI.Button(new Rect(x, by, w, bh), equippedNow ? "Снять" : "Экипировать", buttonStyle))
            {
                if (equippedNow) equipment.Unequip(equipment.Slots[selected.index].type);
                else equipment.Equip(item);
            }
            by -= bh + gap;
        }

        if (item.IsConsumable)
        {
            if (GUI.Button(new Rect(x, by, w, bh), "Использовать", buttonStyle))
                consumables.TryUse(item);
        }
    }

    static string StatLine(ItemData item)
    {
        var parts = new List<string>();
        if (item.isMeleeWeapon) parts.Add("Урон " + item.meleeDamage.ToString("0.#"));
        if (item.healthRestore > 0f) parts.Add("Здоровье +" + item.healthRestore.ToString("0.#"));
        if (item.hungerRestore > 0f) parts.Add("Еда +" + item.hungerRestore.ToString("0.#"));
        if (item.thirstRestore > 0f) parts.Add("Вода +" + item.thirstRestore.ToString("0.#"));
        return string.Join("   ", parts);
    }
}
