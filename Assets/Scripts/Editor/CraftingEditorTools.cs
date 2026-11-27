// Положите в Assets/Editor/CraftingEditorTools.cs
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Пункты меню Survival для крафта: настройка игрока и тестовые рецепты.
public static class CraftingEditorTools
{
    const string RecipesFolder = "Assets/Data/Recipes";

    [MenuItem("Survival/Настроить крафт (выделите Capsule)")]
    static void SetupCrafting()
    {
        GameObject go = GetPlayer();
        if (go == null) return;

        var inventory = go.GetComponent<Inventory>();
        if (inventory == null)
        {
            EditorUtility.DisplayDialog("Настройка крафта",
                "На объекте нет Inventory. Сначала выполните Survival → Настроить игрока.", "Понятно");
            return;
        }

        CreateTestRecipes();

        var system = GetOrAdd<CraftingSystem>(go);
        var window = GetOrAdd<CraftingWindow>(go);
        system.inventory = inventory;
        window.crafting = system;

        RefreshList(system);
        EditorUtility.SetDirty(window);
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());

        Debug.Log("[Survival] Крафт настроен. В игре: клавиша C. Рецептов в списке: " + system.recipes.Count);
    }

    [MenuItem("Survival/Обновить список рецептов у игрока (выделите Capsule)")]
    static void RefreshRecipes()
    {
        GameObject go = GetPlayer();
        if (go == null) return;

        var system = go.GetComponent<CraftingSystem>();
        if (system == null)
        {
            EditorUtility.DisplayDialog("Рецепты",
                "На объекте нет CraftingSystem. Сначала выполните Survival → Настроить крафт.", "Понятно");
            return;
        }

        RefreshList(system);
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Debug.Log("[Survival] Список рецептов обновлён: " + system.recipes.Count);
    }

    [MenuItem("Survival/Создать тестовые рецепты")]
    static void CreateTestRecipesMenu()
    {
        CreateTestRecipes();
        Debug.Log("[Survival] Тестовые рецепты лежат в " + RecipesFolder);
    }

    // ---------- Тестовые рецепты ----------
    // Количества — временные заготовки для проверки; балансировать будете вы.
    static void CreateTestRecipes()
    {
        var wood = SurvivalEditorTools.GetOrCreateItem("wood", "Дерево", 100);
        var stone = SurvivalEditorTools.GetOrCreateItem("stone", "Камень", 100);

        var stick = SurvivalEditorTools.GetOrCreateItem("sharpened_stick", "Заточенная палка", 20);
        var spear = SurvivalEditorTools.GetOrCreateItem("wooden_spear", "Деревянное копьё", 1);
        var axe = SurvivalEditorTools.GetOrCreateItem("stone_axe", "Каменный топор", 1);
        var pickaxe = SurvivalEditorTools.GetOrCreateItem("stone_pickaxe", "Каменная кирка", 1);

        EnsureFolder("Assets/Data", "Recipes");

        MakeRecipe("sharpened_stick", "Заточенная палка",
            "Простейшее оружие и заготовка для копья.",
            stick, 1, Ing(wood, 2));

        MakeRecipe("wooden_spear", "Деревянное копьё",
            "Оружие ближнего боя. Использует заточенную палку.",
            spear, 1, Ing(stick, 1), Ing(wood, 3));

        MakeRecipe("stone_axe", "Каменный топор",
            "Инструмент для рубки деревьев.",
            axe, 1, Ing(stone, 3), Ing(wood, 4));

        MakeRecipe("stone_pickaxe", "Каменная кирка",
            "Инструмент для добычи камня.",
            pickaxe, 1, Ing(stone, 4), Ing(wood, 3));

        AssetDatabase.SaveAssets();
    }

    static RecipeIngredient Ing(ItemData item, int amount)
    {
        return new RecipeIngredient { item = item, amount = amount };
    }

    // Если рецепт уже существует, он не перезаписывается (ваши правки сохраняются)
    static void MakeRecipe(string id, string title, string description,
                           ItemData result, int resultAmount, params RecipeIngredient[] ingredients)
    {
        string path = RecipesFolder + "/Recipe_" + id + ".asset";
        if (AssetDatabase.LoadAssetAtPath<CraftingRecipe>(path) != null) return;

        var recipe = ScriptableObject.CreateInstance<CraftingRecipe>();
        recipe.displayName = title;
        recipe.description = description;
        recipe.result = result;
        recipe.resultAmount = resultAmount;
        recipe.ingredients = new List<RecipeIngredient>(ingredients);
        AssetDatabase.CreateAsset(recipe, path);
    }

    // Сохраняет текущий порядок рецептов, убирает пустые ячейки и дописывает новые рецепты из проекта
    static void RefreshList(CraftingSystem system)
    {
        Undo.RecordObject(system, "Refresh recipes");

        var result = new List<CraftingRecipe>();
        foreach (var r in system.recipes)
            if (r != null && !result.Contains(r)) result.Add(r);

        var found = new List<CraftingRecipe>();
        foreach (var guid in AssetDatabase.FindAssets("t:CraftingRecipe"))
        {
            var r = AssetDatabase.LoadAssetAtPath<CraftingRecipe>(AssetDatabase.GUIDToAssetPath(guid));
            if (r != null && !result.Contains(r)) found.Add(r);
        }
        found.Sort((a, b) => string.Compare(a.name, b.name, System.StringComparison.Ordinal));
        result.AddRange(found);

        system.recipes = result;
        EditorUtility.SetDirty(system);
    }

    static GameObject GetPlayer()
    {
        GameObject go = Selection.activeGameObject;
        if (go == null)
        {
            EditorUtility.DisplayDialog("Survival",
                "Сначала выделите в Hierarchy объект игрока (Capsule), потом снова выберите этот пункт меню.", "Понятно");
            return null;
        }

        var controller = go.GetComponentInParent<CharacterController>();
        return controller != null ? controller.gameObject : go;
    }

    static T GetOrAdd<T>(GameObject go) where T : Component
    {
        var c = go.GetComponent<T>();
        if (c == null) c = Undo.AddComponent<T>(go);
        return c;
    }

    static void EnsureFolder(string parent, string name)
    {
        if (!AssetDatabase.IsValidFolder(parent + "/" + name))
            AssetDatabase.CreateFolder(parent, name);
    }
}
