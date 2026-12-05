using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using SurvivalEnvironment;

// Простой временный интерфейс без Canvas: прицел, подсказка, уведомления о добыче
// и список инвентаря по клавише Tab. Вешается на Capsule (объект игрока).
// Позже его можно заменить нормальным интерфейсом на uGUI/UI Toolkit.
public class SurvivalHUD : MonoBehaviour
{
    public Inventory inventory;
    public PlayerInteractor interactor;
    public Key inventoryKey = Key.Tab;
    [Tooltip("Старый текстовый список инвентаря по Tab. Выключается сам, если на игроке есть InventoryUI.")]
    public bool showInventoryList = true;

    [Header("Время и погода (находятся сами, если есть в сцене)")]
    public bool showEnvironmentInfo = true;
    public DayNightCycle dayNight;
    public WeatherController weather;

    class Note
    {
        public string text;
        public float time;
    }

    readonly List<Note> notes = new List<Note>();
    bool inventoryOpen;
    GUIStyle label, centered, box;
    int styleScreenHeight;

    void Awake()
    {
        if (inventory == null) inventory = GetComponent<Inventory>();
        if (interactor == null) interactor = GetComponent<PlayerInteractor>();
    }

    void Start()
    {
        if (dayNight == null) dayNight = FindFirstObjectByType<DayNightCycle>();
        if (weather == null) weather = FindFirstObjectByType<WeatherController>();
    }

    static string WeatherName(WeatherType type)
    {
        switch (type)
        {
            case WeatherType.Cloudy: return "Облачно";
            case WeatherType.Fog: return "Туман";
            case WeatherType.Rain: return "Дождь";
            default: return "Ясно";
        }
    }

    void OnEnable()
    {
        if (inventory != null) inventory.ItemAdded += OnItemAdded;
        if (interactor != null) interactor.MessageRaised += AddNote;
    }

    void OnDisable()
    {
        if (inventory != null) inventory.ItemAdded -= OnItemAdded;
        if (interactor != null) interactor.MessageRaised -= AddNote;
    }

    void Update()
    {
        var keyboard = Keyboard.current;
        if (showInventoryList && keyboard != null && keyboard[inventoryKey].wasPressedThisFrame)
            inventoryOpen = !inventoryOpen;
    }

    void OnItemAdded(ItemData item, int amount)
    {
        AddNote("+" + amount + " " + item.displayName);
    }

    void AddNote(string text)
    {
        notes.Add(new Note { text = text, time = Time.time });
    }

    void BuildStyles()
    {
        styleScreenHeight = Screen.height;
        int size = Mathf.Max(14, Screen.height / 40);

        label = new GUIStyle(GUI.skin.label) { fontSize = size, wordWrap = false };
        centered = new GUIStyle(label) { alignment = TextAnchor.UpperCenter };
        box = new GUIStyle(GUI.skin.box)
        {
            fontSize = size,
            alignment = TextAnchor.UpperLeft,
            padding = new RectOffset(14, 14, 12, 12)
        };
    }

    void ShadowLabel(Rect r, string text, GUIStyle style)
    {
        Color old = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, old.a * 0.8f);
        GUI.Label(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), text, style);
        GUI.color = old;
        GUI.Label(r, text, style);
    }

    void OnGUI()
    {
        if (label == null || styleScreenHeight != Screen.height) BuildStyles();

        float w = Screen.width;
        float h = Screen.height;
        float line = label.fontSize * 1.5f;

        // Прицел
        GUI.color = Color.white;
        GUI.DrawTexture(new Rect(w / 2f - 2f, h / 2f - 2f, 4f, 4f), Texture2D.whiteTexture);

        // Время суток и погода в левом верхнем углу
        if (showEnvironmentInfo && dayNight != null)
        {
            string info = dayNight.TimeString;
            if (weather != null) info += "   " + WeatherName(weather.ActiveWeather);
            ShadowLabel(new Rect(24f, 16f, 420f, line), info, label);
        }

        // Подсказка по центру под прицелом
        if (interactor != null && !string.IsNullOrEmpty(interactor.CurrentPrompt))
            ShadowLabel(new Rect(0f, h / 2f + 24f, w, line * 3f), interactor.CurrentPrompt, centered);

        // Уведомления в левом нижнем углу (исчезают через 3 секунды)
        float y = h - 40f;
        for (int i = notes.Count - 1; i >= 0; i--)
        {
            float age = Time.time - notes[i].time;
            if (age > 3f) { notes.RemoveAt(i); continue; }

            GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01(3f - age));
            y -= line;
            ShadowLabel(new Rect(24f, y, 420f, line), notes[i].text, label);
        }
        GUI.color = Color.white;

        if (showInventoryList && inventoryOpen && inventory != null)
            DrawInventory(w, h);
    }

    void DrawInventory(float w, float h)
    {
        GUILayout.BeginArea(new Rect(w - 400f, 40f, 360f, h - 80f));
        GUILayout.BeginVertical(box);

        GUILayout.Label("Инвентарь  " + inventory.stacks.Count + "/" + inventory.slotCount, label);
        GUILayout.Space(6f);

        if (inventory.stacks.Count == 0)
            GUILayout.Label("Пусто", label);

        foreach (var s in inventory.stacks)
            GUILayout.Label(s.item.displayName + "  ×" + s.count, label);

        GUILayout.EndVertical();
        GUILayout.EndArea();
    }
}
