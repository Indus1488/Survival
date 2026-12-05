// Assets/Scripts/Editor/ConsumableEditorTools.cs
//
// Меню Survival -> «Настроить расходники (выделите Capsule)».
// Создаёт тестовые расходники в Assets/Data/Items (если их ещё нет), добавляет на игрока
// ConsumableUser и подключает его к окну экипировки. Существующие ассеты не перезаписываются.

using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class ConsumableEditorTools
{
    [MenuItem("Survival/Настроить расходники (выделите Capsule)")]
    static void SetupConsumables()
    {
        SetupOn(Selection.activeGameObject, true);
    }

    // Вызывается и из меню настройки интерфейса (InterfaceEditorTools)
    public static bool SetupOn(GameObject go, bool showDialogs)
    {
        if (go != null)
        {
            var controller = go.GetComponentInParent<CharacterController>();
            if (controller != null) go = controller.gameObject;
        }

        if (go == null || go.GetComponent<Inventory>() == null || go.GetComponent<PlayerStats>() == null)
        {
            if (showDialogs)
                EditorUtility.DisplayDialog("Расходники",
                    "Выделите в Hierarchy объект игрока (Capsule): на нём должны стоять Inventory и PlayerStats.\n" +
                    "Если PlayerStats нет, сначала выполните Survival → Настроить характеристики игрока.", "OK");
            return false;
        }

        var items = new[]
        {
            Prepare("canned_food", "Консервы", 10, 0f, 35f, 0f, 3f, "Банка тушёнки. Сытно, не портится."),
            Prepare("water_bottle", "Бутылка воды", 5, 0f, 0f, 40f, 2f, "Чистая питьевая вода."),
            Prepare("bandage", "Бинт", 10, 25f, 0f, 0f, 3.5f, "Чистая повязка. Восстанавливает немного здоровья."),
        };
        AssetDatabase.SaveAssets();

        var user = go.GetComponent<ConsumableUser>();
        if (user == null) user = Undo.AddComponent<ConsumableUser>(go);
        Undo.RecordObject(user, "Расходники");
        user.debugItems = items;
        EditorUtility.SetDirty(user);

        var window = go.GetComponent<EquipmentWindow>();
        if (window != null)
        {
            Undo.RecordObject(window, "Расходники");
            window.consumables = user;
            EditorUtility.SetDirty(window);
        }

        EditorSceneManager.MarkSceneDirty(go.scene);
        Debug.Log("[Survival] Расходники настроены на \"" + go.name + "\". В Play: F5 — выдать тестовые " +
                  "предметы, F — использовать, цифры 1–6 — хотбар, Tab — инвентарь.");
        return true;
    }

    // Создаёт предмет, если его нет; параметры расходника задаются только у новых ассетов
    static ItemData Prepare(string id, string displayName, int maxStack,
                            float health, float hunger, float thirst, float seconds, string description)
    {
        string path = "Assets/Data/Items/" + id + ".asset";
        bool existed = AssetDatabase.LoadAssetAtPath<ItemData>(path) != null;

        ItemData item = SurvivalEditorTools.GetOrCreateItem(id, displayName, maxStack);
        if (item == null || existed) return item;

        item.consumable = true;
        item.healthRestore = health;
        item.hungerRestore = hunger;
        item.thirstRestore = thirst;
        item.useSeconds = seconds;
        item.description = description;
        EditorUtility.SetDirty(item);
        return item;
    }
}
