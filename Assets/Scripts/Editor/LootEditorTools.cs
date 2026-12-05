using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Меню Survival -> Лут: одним нажатием оживляет все ящики Container_Loot в сцене.
public static class LootEditorTools
{
    const string ItemsFolder = "Assets/Data/Items/";

    [MenuItem("Survival/Мир/Оживить ящики с лутом (Container_Loot)")]
    static void SetupAllContainers()
    {
        var table = BuildDefaultTable();
        if (table.Count == 0)
        {
            EditorUtility.DisplayDialog("Лут",
                "Не найдены предметы в Assets/Data/Items (canned_food, water_bottle, bandage, wood, stone). " +
                "Сначала создайте их через меню Survival.", "Понятно");
            return;
        }

        int added = 0, skipped = 0;
        var all = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include);

        foreach (var t in all)
        {
            if (!t.name.StartsWith("Container_Loot")) continue;

            if (t.GetComponent<LootContainer>() != null) { skipped++; continue; }

            // Чтобы прицел «видел» ящик, нужен коллайдер
            if (t.GetComponent<Collider>() == null) Undo.AddComponent<BoxCollider>(t.gameObject);

            var loot = Undo.AddComponent<LootContainer>(t.gameObject);
            loot.containerName = "Ящик";
            loot.lootTable = CloneTable(table);
            loot.refillMinutes = 0f;
            EditorUtility.SetDirty(loot);
            added++;
        }

        if (added > 0) EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());

        string msg = "Оживлено контейнеров: " + added + (skipped > 0 ? ", уже были настроены: " + skipped : "") +
                     ".\nНе забудьте сохранить сцену (Ctrl+S).";
        Debug.Log("[Survival] " + msg);
        EditorUtility.DisplayDialog("Лут", msg, "Ок");
    }

    // Простая стартовая таблица: еда, вода, бинты и немного материалов
    static List<LootContainer.LootEntry> BuildDefaultTable()
    {
        var list = new List<LootContainer.LootEntry>();
        Add(list, "canned_food", 0.50f, 1, 2);
        Add(list, "water_bottle", 0.50f, 1, 1);
        Add(list, "bandage", 0.35f, 1, 3);
        Add(list, "wood", 0.60f, 2, 6);
        Add(list, "stone", 0.40f, 2, 5);
        return list;
    }

    static void Add(List<LootContainer.LootEntry> list, string assetName, float chance, int min, int max)
    {
        var item = AssetDatabase.LoadAssetAtPath<ItemData>(ItemsFolder + assetName + ".asset");
        if (item == null)
        {
            Debug.LogWarning("[Survival] Не найден предмет: " + ItemsFolder + assetName + ".asset");
            return;
        }
        list.Add(new LootContainer.LootEntry { item = item, chance = chance, minCount = min, maxCount = max });
    }

    static List<LootContainer.LootEntry> CloneTable(List<LootContainer.LootEntry> source)
    {
        var copy = new List<LootContainer.LootEntry>();
        foreach (var e in source)
            copy.Add(new LootContainer.LootEntry { item = e.item, chance = e.chance, minCount = e.minCount, maxCount = e.maxCount });
        return copy;
    }
}
