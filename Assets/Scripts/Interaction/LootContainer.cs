using System;
using System.Collections.Generic;
using UnityEngine;

// Контейнер с лутом: ящик, бочка, шкаф и т.п.
// Игрок наводит прицел и нажимает E — всё содержимое переходит в инвентарь.
// Если инвентарь полон, то лишнее остаётся в контейнере.
// Работает через уже существующие IInteractable, PlayerInteractor и Inventory.
// Если на игроке настроен PlayerActionAnimator, сначала играется анимация подбирания,
// а предметы попадают в инвентарь в момент, когда рука берёт их.
// Повесьте на объект с коллайдером (или используйте меню Survival -> Лут).
public class LootContainer : MonoBehaviour, IInteractable
{
    [Serializable]
    public class LootEntry
    {
        public ItemData item;
        [Range(0f, 1f)] [Tooltip("Шанс, что этот предмет окажется в контейнере (1 = всегда).")]
        public float chance = 1f;
        [Min(1)] public int minCount = 1;
        [Min(1)] public int maxCount = 1;
    }

    [Header("Контейнер")]
    public string containerName = "Ящик";

    [Header("Что может лежать внутри")]
    public List<LootEntry> lootTable = new List<LootEntry>();

    [Header("Пополнение")]
    [Tooltip("Через сколько минут игрового времени пустой контейнер снова наполнится. 0 = никогда.")]
    [Min(0f)] public float refillMinutes = 0f;

    readonly List<ItemStack> contents = new List<ItemStack>();
    bool generated;
    bool busy;              // идёт анимация подбирания
    float emptiedAt = -1f;

    void Awake()
    {
        Generate();
    }

    public string Prompt
    {
        get
        {
            TryRefill();
            if (contents.Count == 0) return containerName + ": пусто";
            return "E — Обыскать: " + containerName;
        }
    }

    public void Interact(PlayerInteractor who)
    {
        if (who == null || busy) return;
        TryRefill();

        if (contents.Count == 0)
        {
            who.Say(containerName + " пуст");
            return;
        }

        var anim = who.actionAnimator;
        if (anim != null && anim.IsReady)
        {
            // Анимация подбирания; предметы отдаём в момент, когда рука берёт их
            busy = anim.PlayPickup(() =>
            {
                busy = false;
                if (this != null) Collect(who);
            });
            return;   // не получилось начать (в воздухе, мёртв): нажатие E пропускаем
        }

        Collect(who);
    }

    void Collect(PlayerInteractor who)
    {
        TryRefill();
        if (contents.Count == 0) return;

        var inventory = who.inventory;
        if (inventory == null)
        {
            Debug.LogWarning("[LootContainer] У игрока нет Inventory.");
            return;
        }

        bool leftover = false;
        for (int i = contents.Count - 1; i >= 0; i--)
        {
            var stack = contents[i];
            int notAdded = inventory.Add(stack.item, stack.count);
            stack.count = notAdded;
            if (notAdded > 0) leftover = true;
            else contents.RemoveAt(i);
        }

        if (leftover) who.Say("Инвентарь полон");
        if (contents.Count == 0) emptiedAt = Time.time;
    }

    void Generate()
    {
        generated = true;
        contents.Clear();

        var candidates = new List<LootEntry>();
        foreach (var entry in lootTable)
            if (entry != null && entry.item != null) candidates.Add(entry);

        foreach (var entry in candidates)
        {
            if (UnityEngine.Random.value > entry.chance) continue;
            int max = Mathf.Max(entry.minCount, entry.maxCount);
            int count = UnityEngine.Random.Range(Mathf.Max(1, entry.minCount), max + 1);
            contents.Add(new ItemStack { item = entry.item, count = count });
        }

        // Пустой контейнер при первом осмотре — скучно: гарантируем хотя бы один предмет
        if (contents.Count == 0 && candidates.Count > 0)
        {
            var entry = candidates[UnityEngine.Random.Range(0, candidates.Count)];
            contents.Add(new ItemStack { item = entry.item, count = Mathf.Max(1, entry.minCount) });
        }
    }

    void TryRefill()
    {
        if (!generated || refillMinutes <= 0f || contents.Count > 0 || emptiedAt < 0f) return;
        if (Time.time - emptiedAt < refillMinutes * 60f) return;

        emptiedAt = -1f;
        Generate();
    }
}
