using UnityEngine;
using UnityEngine.InputSystem;

// Использование расходников: еда, вода, лекарства (Unity Input System).
// Вешается на Capsule (объект игрока) рядом с Inventory и PlayerStats.
//
//   F  - быстро использовать самый полезный сейчас расходник из инвентаря
//        (то, что сильнее всего восполнит недостающее здоровье/голод/жажду).
//   Кнопка "Использовать" в окне экипировки (I) использует выбранный предмет.
//
// Использование занимает ItemData.useSeconds секунд, внизу экрана рисуется полоска.
// Использование прерывается при получении урона, смерти, смене предмета в окне и повторном нажатии F.
// Предмет списывается из инвентаря только в конце, поэтому прерванное использование ничего не тратит.
// Эффект применяется через существующие PlayerStats.Heal / AddFood / AddWater.
public class ConsumableUser : MonoBehaviour
{
    public Inventory inventory;
    public PlayerStats stats;
    public PlayerInteractor notifier;

    [Header("Управление")]
    public Key quickUseKey = Key.F;

    [Header("Отладка")]
    [Tooltip("Расходники, которые выдаются по клавише отладки (удобно для проверки).")]
    public ItemData[] debugItems;
    public Key debugGiveKey = Key.F5;

    public bool IsUsing { get { return current != null; } }
    public ItemData CurrentItem { get { return current; } }
    public float Progress
    {
        get { return current == null ? 0f : Mathf.Clamp01((Time.time - startTime) / duration); }
    }

    ItemData current;
    float startTime;
    float duration;

    GUIStyle labelStyle;
    int styleScreenHeight;

    void Awake()
    {
        if (inventory == null) inventory = GetComponent<Inventory>();
        if (stats == null) stats = GetComponent<PlayerStats>();
        if (notifier == null) notifier = GetComponent<PlayerInteractor>();
    }

    void OnEnable()
    {
        if (stats != null)
        {
            stats.Damaged += OnDamaged;
            stats.Died += OnDied;
        }
    }

    void OnDisable()
    {
        if (stats != null)
        {
            stats.Damaged -= OnDamaged;
            stats.Died -= OnDied;
        }
        current = null;
    }

    void OnDamaged(float amount, string cause) { Cancel("Использование прервано"); }
    void OnDied(string cause) { Cancel(null); }

    void Update()
    {
        if (inventory == null || stats == null) return;

        // Пауза: время использования не идёт
        if (Time.timeScale <= 0f) return;

        var keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard[debugGiveKey].wasPressedThisFrame) GiveDebugItems();

            if (keyboard[quickUseKey].wasPressedThisFrame && Cursor.lockState == CursorLockMode.Locked)
            {
                if (IsUsing) Cancel("Использование отменено");
                else QuickUse();
            }
        }

        if (current == null) return;

        // Предмет пропал из инвентаря (выбросили, скрафтили и т.п.)
        if (inventory.Count(current) <= 0) { Cancel("Использование прервано"); return; }

        if (Time.time - startTime >= duration) Finish();
    }

    // ================== ПУБЛИЧНЫЙ ИНТЕРФЕЙС ==================

    // Есть ли смысл использовать предмет прямо сейчас (хоть что-то восполнится)
    public bool CanUse(ItemData item, out string reason)
    {
        reason = null;
        if (item == null || !item.IsConsumable) { reason = "Этот предмет нельзя использовать"; return false; }
        if (stats == null || stats.IsDead) { reason = "Сейчас нельзя"; return false; }
        if (inventory == null || inventory.Count(item) <= 0) { reason = "Предмета нет в инвентаре"; return false; }
        if (IsUsing) { reason = "Уже используется: " + current.displayName; return false; }
        if (Benefit(item) <= 0f) { reason = "Сейчас это не нужно"; return false; }
        return true;
    }

    public bool TryUse(ItemData item)
    {
        string reason;
        if (!CanUse(item, out reason))
        {
            if (!string.IsNullOrEmpty(reason)) Say(reason);
            return false;
        }

        current = item;
        startTime = Time.time;
        duration = Mathf.Max(0.1f, item.useSeconds);
        return true;
    }

    public void Cancel(string message)
    {
        if (current == null) return;
        current = null;
        if (!string.IsNullOrEmpty(message)) Say(message);
    }

    // ================== ВНУТРЕННЕЕ ==================

    // Сколько единиц здоровья/голода/жажды реально восполнится (с учётом максимума)
    float Benefit(ItemData item)
    {
        float b = 0f;
        b += Mathf.Min(item.healthRestore, stats.maxHealth - stats.Health);
        b += Mathf.Min(item.hungerRestore, stats.maxHunger - stats.Hunger);
        b += Mathf.Min(item.thirstRestore, stats.maxThirst - stats.Thirst);
        return Mathf.Max(0f, b);
    }

    void QuickUse()
    {
        ItemData best = null;
        float bestBenefit = 0f;

        foreach (var s in inventory.stacks)
        {
            if (s.item == null || !s.item.IsConsumable || s.count <= 0) continue;
            float b = Benefit(s.item);
            if (b > bestBenefit) { bestBenefit = b; best = s.item; }
        }

        if (best == null) { Say("Нет подходящих расходников"); return; }
        TryUse(best);
    }

    void Finish()
    {
        var item = current;
        current = null;

        if (stats.IsDead || !inventory.Remove(item, 1)) return;

        if (item.healthRestore > 0f) stats.Heal(item.healthRestore);
        if (item.hungerRestore > 0f) stats.AddFood(item.hungerRestore);
        if (item.thirstRestore > 0f) stats.AddWater(item.thirstRestore);

        Say("Использовано: " + item.displayName);
    }

    void GiveDebugItems()
    {
        if (debugItems == null) return;
        foreach (var item in debugItems)
            if (item != null) inventory.Add(item, 1);
        Say("Выданы тестовые расходники");
    }

    void Say(string text)
    {
        if (notifier != null) notifier.Say(text);
        else Debug.Log("[Survival] " + text);
    }

    // ================== ПОЛОСКА ИСПОЛЬЗОВАНИЯ ==================
    void OnGUI()
    {
        if (current == null) return;

        if (labelStyle == null || styleScreenHeight != Screen.height)
        {
            styleScreenHeight = Screen.height;
            labelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.Max(14, Screen.height / 45),
                alignment = TextAnchor.MiddleCenter
            };
        }

        float w = Screen.width * 0.22f;
        float h = Mathf.Max(10f, Screen.height * 0.014f);
        float x = (Screen.width - w) * 0.5f;
        float y = Screen.height * 0.72f;

        GUI.Label(new Rect(x - 40f, y - h * 3.2f, w + 80f, h * 3f), current.displayName, labelStyle);

        Color old = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.6f);
        GUI.DrawTexture(new Rect(x - 2f, y - 2f, w + 4f, h + 4f), Texture2D.whiteTexture);
        GUI.color = new Color(0.55f, 0.85f, 0.45f, 0.95f);
        GUI.DrawTexture(new Rect(x, y, w * Progress, h), Texture2D.whiteTexture);
        GUI.color = old;
    }
}
