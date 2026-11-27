using System;
using System.Collections.Generic;
using UnityEngine;

public enum CraftResult
{
    Ok,
    InvalidRecipe,
    MissingMaterials,
    InventoryFull
}

// Логика крафта. Вешается на Capsule (объект игрока) рядом с Inventory.
// Не зависит от интерфейса: окно крафта лишь вызывает Craft().
public class CraftingSystem : MonoBehaviour
{
    public Inventory inventory;
    public List<CraftingRecipe> recipes = new List<CraftingRecipe>();

    // (текст, успех?)
    public event Action<string, bool> MessageRaised;
    public event Action<CraftingRecipe> Crafted;

    void Awake()
    {
        if (inventory == null) inventory = GetComponent<Inventory>();
    }

    public int Have(ItemData item)
    {
        return inventory != null ? inventory.Count(item) : 0;
    }

    // Рецепт заполнен корректно (есть результат, у всех материалов указан предмет и количество)
    public bool IsValid(CraftingRecipe r)
    {
        if (r == null || r.result == null || r.resultAmount < 1) return false;
        foreach (var ing in r.ingredients)
            if (ing == null || ing.item == null || ing.amount < 1) return false;
        return true;
    }

    // Чего и сколько не хватает (пустой список — материалов достаточно)
    public List<RecipeIngredient> Missing(CraftingRecipe r)
    {
        var need = new Dictionary<ItemData, int>();
        foreach (var ing in r.ingredients)
        {
            int n;
            need.TryGetValue(ing.item, out n);
            need[ing.item] = n + ing.amount;
        }

        var missing = new List<RecipeIngredient>();
        foreach (var pair in need)
        {
            int have = Have(pair.Key);
            if (have < pair.Value)
                missing.Add(new RecipeIngredient { item = pair.Key, amount = pair.Value - have });
        }
        return missing;
    }

    public bool HasMaterials(CraftingRecipe r)
    {
        return IsValid(r) && Missing(r).Count == 0;
    }

    public CraftResult Check(CraftingRecipe r)
    {
        if (inventory == null || !IsValid(r)) return CraftResult.InvalidRecipe;
        if (Missing(r).Count > 0) return CraftResult.MissingMaterials;
        if (!HasRoomForResult(r)) return CraftResult.InventoryFull;
        return CraftResult.Ok;
    }

    public bool CanCraft(CraftingRecipe r)
    {
        return Check(r) == CraftResult.Ok;
    }

    // Создаёт предмет: списывает материалы и кладёт результат в инвентарь.
    // При нехватке материалов или места ничего не меняется и показывается сообщение.
    public bool Craft(CraftingRecipe r)
    {
        switch (Check(r))
        {
            case CraftResult.Ok:
                break;

            case CraftResult.InvalidRecipe:
                Debug.LogWarning("[Crafting] Рецепт '" + (r != null ? r.name : "null") + "' заполнен неполно или нет Inventory.");
                Raise("Рецепт настроен неправильно", false);
                return false;

            case CraftResult.MissingMaterials:
                Raise("Не хватает: " + Describe(Missing(r)), false);
                return false;

            case CraftResult.InventoryFull:
                Raise("Инвентарь полон", false);
                return false;
        }

        foreach (var ing in r.ingredients)
            inventory.Remove(ing.item, ing.amount);

        inventory.Add(r.result, r.resultAmount);

        Raise("Создано: " + r.Title + (r.resultAmount > 1 ? " ×" + r.resultAmount : ""), true);
        if (Crafted != null) Crafted(r);
        return true;
    }

    // Поместится ли результат ПОСЛЕ списания материалов
    // (списание может освободить слоты, поэтому проверяем на копии инвентаря).
    bool HasRoomForResult(CraftingRecipe r)
    {
        var items = new List<ItemData>();
        var counts = new List<int>();
        foreach (var s in inventory.stacks)
        {
            items.Add(s.item);
            counts.Add(s.count);
        }

        foreach (var ing in r.ingredients)
        {
            int left = ing.amount;
            for (int i = items.Count - 1; i >= 0 && left > 0; i--)
            {
                if (items[i] != ing.item) continue;
                int take = Mathf.Min(left, counts[i]);
                counts[i] -= take;
                left -= take;
                if (counts[i] == 0)
                {
                    items.RemoveAt(i);
                    counts.RemoveAt(i);
                }
            }
        }

        int maxStack = Mathf.Max(1, r.result.maxStack);
        int space = 0;
        for (int i = 0; i < items.Count; i++)
            if (items[i] == r.result) space += Mathf.Max(0, maxStack - counts[i]);
        space += (inventory.slotCount - items.Count) * maxStack;

        return space >= r.resultAmount;
    }

    static string Describe(List<RecipeIngredient> list)
    {
        var parts = new List<string>();
        foreach (var ing in list)
            parts.Add(ing.item.displayName + " ×" + ing.amount);
        return string.Join(", ", parts.ToArray());
    }

    void Raise(string text, bool success)
    {
        if (MessageRaised != null) MessageRaised(text, success);
    }
}
