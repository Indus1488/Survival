using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Окно крафта (временное, на IMGUI, как и SurvivalHUD). Вешается на Capsule.
// C — открыть/закрыть, Esc — закрыть, стрелки вверх/вниз — выбор рецепта,
// Enter или кнопка «Создать» — изготовить. Мышью тоже можно кликать.
//
// Пока окно открыто, отключаются PlayerMovement и PlayerInteractor
// (иначе камера крутилась бы за мышью, а клик по кнопке бил бы по дереву),
// и показывается курсор.
public class CraftingWindow : MonoBehaviour
{
    public CraftingSystem crafting;
    public Key toggleKey = Key.C;

    [Tooltip("Что отключать, пока окно открыто. Если пусто — найдутся PlayerMovement и PlayerInteractor. " +
             "Если мышью крутится камера из другого скрипта, добавьте его сюда.")]
    public MonoBehaviour[] disableWhileOpen;

    public bool IsOpen { get; private set; }

    readonly List<CraftingRecipe> visible = new List<CraftingRecipe>();
    readonly List<Behaviour> disabledByUs = new List<Behaviour>();

    int selected;
    int pendingSelected = -1;
    Vector2 scroll;
    string status = "";
    bool statusOk;

    CursorLockMode prevLock;
    bool prevVisible;

    GUIStyle label, title, button, bigButton;
    int styleScreenHeight;

    void Awake()
    {
        if (crafting == null) crafting = GetComponent<CraftingSystem>();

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
        if (crafting != null) crafting.MessageRaised += OnMessage;
    }

    void OnDisable()
    {
        if (crafting != null) crafting.MessageRaised -= OnMessage;
        if (IsOpen) Close();
    }

    void OnMessage(string text, bool success)
    {
        status = text;
        statusOk = success;
    }

    void Update()
    {
        var keyboard = Keyboard.current;
        if (keyboard == null) return;

        if (keyboard[toggleKey].wasPressedThisFrame)
        {
            if (IsOpen) Close(); else Open();
            return;
        }

        if (!IsOpen) return;

        if (keyboard.escapeKey.wasPressedThisFrame) { Close(); return; }

        if (visible.Count > 0)
        {
            if (keyboard.downArrowKey.wasPressedThisFrame) selected = (selected + 1) % visible.Count;
            if (keyboard.upArrowKey.wasPressedThisFrame) selected = (selected - 1 + visible.Count) % visible.Count;
            if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame) TryCraft();
        }
    }

    public void Open()
    {
        if (crafting == null || IsOpen) return;

        RefreshVisible();
        status = "";
        IsOpen = true;

        prevLock = Cursor.lockState;
        prevVisible = Cursor.visible;

        disabledByUs.Clear();
        foreach (var b in disableWhileOpen)
        {
            if (b != null && b.enabled)
            {
                b.enabled = false;
                disabledByUs.Add(b);
            }
        }

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;

        foreach (var b in disabledByUs)
            if (b != null) b.enabled = true;
        disabledByUs.Clear();

        Cursor.lockState = prevLock;
        Cursor.visible = prevVisible;
    }

    void RefreshVisible()
    {
        visible.Clear();
        foreach (var r in crafting.recipes)
        {
            if (r == null) continue;
            if (!crafting.IsValid(r))
            {
                Debug.LogWarning("[Crafting] Рецепт '" + r.name + "' заполнен неполно и скрыт из списка.", r);
                continue;
            }
            if (!visible.Contains(r)) visible.Add(r);
        }
        selected = Mathf.Clamp(selected, 0, Mathf.Max(0, visible.Count - 1));
    }

    void TryCraft()
    {
        if (visible.Count == 0) return;
        crafting.Craft(visible[Mathf.Clamp(selected, 0, visible.Count - 1)]);
    }

    // ================== ОТРИСОВКА ==================
    void BuildStyles()
    {
        styleScreenHeight = Screen.height;
        int size = Mathf.Max(14, Screen.height / 40);

        label = new GUIStyle(GUI.skin.label) { fontSize = size, wordWrap = true };
        title = new GUIStyle(label) { fontSize = Mathf.RoundToInt(size * 1.3f), fontStyle = FontStyle.Bold };
        button = new GUIStyle(GUI.skin.button)
        {
            fontSize = size,
            alignment = TextAnchor.MiddleLeft,
            padding = new RectOffset(12, 12, 8, 8)
        };
        bigButton = new GUIStyle(GUI.skin.button) { fontSize = size, fontStyle = FontStyle.Bold };
    }

    void OnGUI()
    {
        if (!IsOpen || crafting == null) return;
        if (label == null || styleScreenHeight != Screen.height) BuildStyles();

        // Смену выбранного рецепта применяем только в событии Layout,
        // иначе IMGUI может пожаловаться на разное число элементов между событиями
        if (Event.current.type == EventType.Layout && pendingSelected >= 0)
        {
            selected = pendingSelected;
            pendingSelected = -1;
        }

        float size = label.fontSize;
        float w = Mathf.Min(Screen.width * 0.92f, size * 40f);
        float h = Mathf.Min(Screen.height * 0.88f, size * 26f);
        var rect = new Rect((Screen.width - w) / 2f, (Screen.height - h) / 2f, w, h);

        GUI.color = new Color(0f, 0f, 0f, 0.88f);
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = Color.white;

        GUILayout.BeginArea(new Rect(rect.x + 16f, rect.y + 12f, rect.width - 32f, rect.height - 24f));

        GUILayout.Label("Крафт", title);
        GUILayout.Label("C или Esc — закрыть   Стрелки вверх/вниз — выбор   Enter — создать", label);
        GUILayout.Space(8f);

        GUILayout.BeginHorizontal();
        DrawList(w * 0.36f);
        GUILayout.Space(16f);
        DrawDetails();
        GUILayout.EndHorizontal();

        GUILayout.EndArea();
    }

    void DrawList(float width)
    {
        GUILayout.BeginVertical(GUILayout.Width(width));
        scroll = GUILayout.BeginScrollView(scroll);

        for (int i = 0; i < visible.Count; i++)
        {
            bool hasMaterials = crafting.HasMaterials(visible[i]);
            GUI.contentColor = hasMaterials ? Color.white : new Color(1f, 1f, 1f, 0.45f);
            GUI.backgroundColor = i == selected ? new Color(0.45f, 0.8f, 0.45f) : Color.white;

            string text = (i == selected ? "> " : "   ") + visible[i].Title;
            if (GUILayout.Button(text, button))
                pendingSelected = i;
        }

        GUI.contentColor = Color.white;
        GUI.backgroundColor = Color.white;

        GUILayout.EndScrollView();
        GUILayout.EndVertical();
    }

    void DrawDetails()
    {
        GUILayout.BeginVertical();

        if (visible.Count == 0)
        {
            GUILayout.Label("Рецептов нет. Выделите Capsule и выберите Survival → Настроить крафт.", label);
            GUILayout.EndVertical();
            return;
        }

        var r = visible[Mathf.Clamp(selected, 0, visible.Count - 1)];

        GUILayout.Label(r.Title, title);
        if (!string.IsNullOrEmpty(r.description))
            GUILayout.Label(r.description, label);

        GUILayout.Space(8f);
        GUILayout.Label("Нужно:", label);

        foreach (var ing in r.ingredients)
        {
            int have = crafting.Have(ing.item);
            GUI.contentColor = have >= ing.amount ? new Color(0.6f, 1f, 0.6f) : new Color(1f, 0.5f, 0.45f);
            GUILayout.Label(ing.item.displayName + "   " + have + " / " + ing.amount, label);
        }
        GUI.contentColor = Color.white;

        GUILayout.Space(8f);
        GUILayout.Label("Результат: " + r.result.displayName + (r.resultAmount > 1 ? " ×" + r.resultAmount : ""), label);

        GUILayout.FlexibleSpace();

        // Статус рисуется всегда (даже пустой), чтобы число элементов не менялось
        GUI.contentColor = statusOk ? new Color(0.6f, 1f, 0.6f) : new Color(1f, 0.5f, 0.45f);
        GUILayout.Label(status, label, GUILayout.Height(label.fontSize * 3.2f));
        GUI.contentColor = Color.white;

        if (GUILayout.Button("Создать (Enter)", bigButton, GUILayout.Height(label.fontSize * 2.4f)))
            TryCraft();

        GUILayout.EndVertical();
    }
}
