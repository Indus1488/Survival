using System;
using System.Collections.Generic;
using UnityEngine;

// Один слот: предмет и его количество
[Serializable]
public class ItemStack
{
    public ItemData item;
    public int count;
}

// Простой инвентарь с ограниченным числом слотов.
// Одинаковые предметы складываются в стопки до maxStack.
// Вешается на Capsule (объект игрока).
public class Inventory : MonoBehaviour
{
    public int slotCount = 20;
    public List<ItemStack> stacks = new List<ItemStack>();

    public event Action Changed;
    public event Action<ItemData, int> ItemAdded;

    // Сколько штук этого предмета ещё поместится
    public int FreeSpaceFor(ItemData item)
    {
        if (item == null) return 0;
        int maxStack = Mathf.Max(1, item.maxStack);

        int space = 0;
        foreach (var s in stacks)
            if (s.item == item) space += Mathf.Max(0, maxStack - s.count);

        space += (slotCount - stacks.Count) * maxStack;
        return space;
    }

    public bool CanAdd(ItemData item, int amount)
    {
        return amount > 0 && FreeSpaceFor(item) >= amount;
    }

    // Добавляет предмет. Возвращает, сколько штук НЕ поместилось (0 — всё добавлено).
    public int Add(ItemData item, int amount)
    {
        if (item == null || amount <= 0) return amount;

        int maxStack = Mathf.Max(1, item.maxStack);
        int left = amount;

        // 1) докладываем в уже начатые стопки
        foreach (var s in stacks)
        {
            if (s.item != item) continue;
            int put = Mathf.Min(left, maxStack - s.count);
            if (put > 0) { s.count += put; left -= put; }
            if (left == 0) break;
        }

        // 2) остаток — в новые слоты
        while (left > 0 && stacks.Count < slotCount)
        {
            int put = Mathf.Min(left, maxStack);
            stacks.Add(new ItemStack { item = item, count = put });
            left -= put;
        }

        int added = amount - left;
        if (added > 0)
        {
            if (ItemAdded != null) ItemAdded(item, added);
            if (Changed != null) Changed();
        }
        return left;
    }

    // Меняет два слота местами. Если второй слот пуст (за пределами списка), предмет уходит в конец.
    public void Swap(int a, int b)
    {
        if (a < 0 || a >= stacks.Count || a == b) return;

        if (b < 0 || b >= stacks.Count)
        {
            var s = stacks[a];
            stacks.RemoveAt(a);
            stacks.Add(s);
        }
        else
        {
            var tmp = stacks[a];
            stacks[a] = stacks[b];
            stacks[b] = tmp;
        }
        if (Changed != null) Changed();
    }

    public int Count(ItemData item)
    {
        int total = 0;
        foreach (var s in stacks)
            if (s.item == item) total += s.count;
        return total;
    }

    // Убирает предмет. Возвращает false, если его не хватает (тогда ничего не убирается).
    public bool Remove(ItemData item, int amount)
    {
        if (item == null || amount <= 0 || Count(item) < amount) return false;

        int left = amount;
        for (int i = stacks.Count - 1; i >= 0 && left > 0; i--)
        {
            var s = stacks[i];
            if (s.item != item) continue;

            int take = Mathf.Min(left, s.count);
            s.count -= take;
            left -= take;
            if (s.count == 0) stacks.RemoveAt(i);
        }

        if (Changed != null) Changed();
        return true;
    }
}
