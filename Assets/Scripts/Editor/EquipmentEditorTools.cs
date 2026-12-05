// Положите в Assets/Scripts/Editor/EquipmentEditorTools.cs (рядом с остальными Editor-скриптами)
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Пункты меню Survival для экипировки: настройка игрока, тестовые предметы, выдача предметов в Play.
public static class EquipmentEditorTools
{
    [MenuItem("Survival/Игрок/Экипировка (выделите Capsule)")]
    static void SetupEquipment()
    {
        GameObject go = Selection.activeGameObject;
        if (go == null)
        {
            EditorUtility.DisplayDialog("Настройка экипировки",
                "Сначала выделите в Hierarchy объект игрока (Capsule), потом снова выберите этот пункт меню.", "Понятно");
            return;
        }

        var controller = go.GetComponentInParent<CharacterController>();
        if (controller != null) go = controller.gameObject;

        var inventory = go.GetComponent<Inventory>();
        if (inventory == null)
        {
            EditorUtility.DisplayDialog("Настройка экипировки",
                "На объекте нет Inventory. Сначала выполните Survival → Настроить игрока.", "Понятно");
            return;
        }

        var manager = GetOrAdd<EquipmentManager>(go);
        var view = GetOrAdd<EquippedItemView>(go);
        var window = GetOrAdd<EquipmentWindow>(go);
        var input = GetOrAdd<EquipmentInput>(go);

        manager.inventory = inventory;
        manager.notifier = go.GetComponent<PlayerInteractor>();
        view.equipment = manager;
        window.equipment = manager;
        window.inventory = inventory;
        input.equipment = manager;
        input.window = window;

        EditorUtility.SetDirty(manager);
        EditorUtility.SetDirty(view);
        EditorUtility.SetDirty(window);
        EditorUtility.SetDirty(input);

        int configured = ConfigureTestItems();
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());

        Debug.Log("[Survival] Экипировка настроена на '" + go.name + "'. Тестовых предметов подготовлено: " + configured +
                  ". В игре: I — окно экипировки, 1–4 — предмет в руки.");
    }

    [MenuItem("Survival/Предметы/Сделать тестовые предметы экипируемыми")]
    static void ConfigureTestItemsMenu()
    {
        int n = ConfigureTestItems();
        Debug.Log("[Survival] Тестовых предметов подготовлено: " + n + " (Assets/Data/Items). " +
                  "Модели для рук добавляются позже в поле Held Prefab каждого предмета.");
    }

    // Тестовые предметы совпадают с рецептами крафта (те же id), поэтому после крафта
    // созданный предмет сразу можно экипировать. Уже существующие ассеты не пересоздаются,
    // а настройки экипировки задаются только тем, у кого она ещё не включена.
    static int ConfigureTestItems()
    {
        int count = 0;
        count += Prepare("sharpened_stick", "Заточенная палка", 20, EquipmentSlotType.Secondary);
        count += Prepare("wooden_spear", "Деревянное копьё", 1, EquipmentSlotType.Primary);
        count += Prepare("stone_axe", "Каменный топор", 1, EquipmentSlotType.Tool);
        count += Prepare("stone_pickaxe", "Каменная кирка", 1, EquipmentSlotType.Tool);
        AssetDatabase.SaveAssets();
        return count;
    }

    static int Prepare(string id, string displayName, int maxStack, EquipmentSlotType slot)
    {
        ItemData item = SurvivalEditorTools.GetOrCreateItem(id, displayName, maxStack);
        if (item == null || item.equippable) return 0;

        item.equippable = true;
        item.equipSlot = slot;
        item.usableInHands = true;
        EditorUtility.SetDirty(item);
        return 1;
    }

    // Только для проверки: кладёт в инвентарь по одному тестовому предмету (работает в режиме Play)
    [MenuItem("Survival/Отладка/Выдать тестовые предметы экипировки (в Play)")]
    static void GiveTestItems()
    {
        var inventory = Object.FindFirstObjectByType<Inventory>();
        if (inventory == null)
        {
            Debug.LogWarning("[Survival] Inventory в сцене не найден.");
            return;
        }

        string[] ids = { "sharpened_stick", "wooden_spear", "stone_axe", "stone_pickaxe" };
        foreach (var id in ids)
        {
            var item = AssetDatabase.LoadAssetAtPath<ItemData>("Assets/Data/Items/" + id + ".asset");
            if (item == null) continue;
            inventory.Add(item, 1);
        }
        Debug.Log("[Survival] Тестовые предметы выданы.");
    }

    [MenuItem("Survival/Отладка/Выдать тестовые предметы экипировки (в Play)", true)]
    static bool GiveTestItemsValidate()
    {
        return Application.isPlaying;
    }

    static T GetOrAdd<T>(GameObject go) where T : Component
    {
        var c = go.GetComponent<T>();
        if (c == null) c = Undo.AddComponent<T>(go);
        return c;
    }
}
