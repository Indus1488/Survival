using System;
using System.Collections.Generic;
using UnityEngine;

// Одна строка рецепта: какой предмет и сколько штук нужно
[Serializable]
public class RecipeIngredient
{
    public ItemData item;
    public int amount = 1;
}

// Рецепт крафта. Это файл-ассет: чтобы добавить новый предмет в игру, достаточно
// создать новый рецепт (ПКМ в Project -> Create -> Survival -> Recipe), заполнить его
// в Inspector и добавить в список рецептов игрока. Код менять не нужно.
[CreateAssetMenu(fileName = "NewRecipe", menuName = "Survival/Recipe")]
public class CraftingRecipe : ScriptableObject
{
    [Tooltip("Название в списке. Если пусто — берётся название результата.")]
    public string displayName;

    [TextArea]
    public string description;

    [Header("Материалы")]
    public List<RecipeIngredient> ingredients = new List<RecipeIngredient>();

    [Header("Результат")]
    public ItemData result;
    public int resultAmount = 1;

    public string Title
    {
        get
        {
            if (!string.IsNullOrEmpty(displayName)) return displayName;
            return result != null ? result.displayName : name;
        }
    }

    void OnValidate()
    {
        if (resultAmount < 1) resultAmount = 1;
        foreach (var ing in ingredients)
            if (ing != null && ing.amount < 1) ing.amount = 1;
    }
}
