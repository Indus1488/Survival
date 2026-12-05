using UnityEngine;

// Описание предмета. Создаётся как файл-ассет:
// ПКМ в Project -> Create -> Survival -> Item
[CreateAssetMenu(fileName = "NewItem", menuName = "Survival/Item")]
public class ItemData : ScriptableObject
{
    public string id = "item";              // внутреннее имя, латиницей
    public string displayName = "Предмет";  // название для игрока
    public int maxStack = 100;              // сколько помещается в один слот
    public Sprite icon;                     // иконка (пока необязательна)

    [TextArea(1, 4)]
    [Tooltip("Описание для подсказки в инвентаре (необязательно).")]
    public string description = "";

    // ---------- Экипировка (все поля необязательны: по умолчанию предмет не экипируется) ----------

    [Header("Экипировка (необязательно)")]
    [Tooltip("Можно ли экипировать этот предмет.")]
    public bool equippable = false;

    [Tooltip("В какой слот экипировки он ставится.")]
    public EquipmentSlotType equipSlot = EquipmentSlotType.Primary;

    [Tooltip("Можно ли держать предмет в руках (показывать модель перед камерой). " +
             "Если выключено, предмет просто экипируется в слот без модели в руках.")]
    public bool usableInHands = false;

    [Header("Модель в руках (необязательно)")]
    [Tooltip("Префаб, который показывается в руках. Если пусто, предмет экипируется логически, без модели.")]
    public GameObject heldPrefab;
    [Tooltip("Положение модели относительно точки крепления в руках.")]
    public Vector3 heldPosition = Vector3.zero;
    [Tooltip("Поворот модели (углы Эйлера, градусы) относительно точки крепления.")]
    public Vector3 heldRotation = Vector3.zero;
    [Tooltip("Масштаб модели.")]
    public Vector3 heldScale = Vector3.one;

    // ---------- Оружие ближнего боя (необязательно) ----------

    [Header("Оружие ближнего боя (необязательно)")]
    [Tooltip("Можно ли бить этим предметом, когда он в руках (ЛКМ). Нужно, чтобы предмет был экипирован и \"в руках\".")]
    public bool isMeleeWeapon = false;

    [Tooltip("Урон за один удар.")]
    [Min(0f)] public float meleeDamage = 15f;

    [Tooltip("Дальность удара от камеры, метры.")]
    [Min(0.3f)] public float meleeRange = 2.2f;

    [Tooltip("Пауза между ударами, секунды.")]
    [Min(0.1f)] public float meleeCooldown = 0.6f;

    [Tooltip("Толщина удара (радиус), метры: чем больше, тем легче попасть.")]
    [Min(0.05f)] public float meleeRadius = 0.3f;

    // ---------- Расходник: еда, вода, лекарства (необязательно) ----------

    [Header("Расходник (необязательно)")]
    [Tooltip("Можно ли использовать предмет (съесть, выпить, перевязаться). Само применение делает PlayerStats или отдельный скрипт.")]
    public bool consumable = false;

    [Tooltip("Сколько здоровья восстанавливает.")]
    [Min(0f)] public float healthRestore = 0f;

    [Tooltip("Сколько голода утоляет.")]
    [Min(0f)] public float hungerRestore = 0f;

    [Tooltip("Сколько жажды утоляет.")]
    [Min(0f)] public float thirstRestore = 0f;

    [Tooltip("Сколько секунд длится использование.")]
    [Min(0.1f)] public float useSeconds = 1f;

    // Расходник с настоящим эффектом
    public bool IsConsumable
    {
        get { return consumable && (healthRestore > 0f || hungerRestore > 0f || thirstRestore > 0f); }
    }

    // Предмет можно экипировать И показывать в руках
    public bool IsHeldInHands
    {
        get { return equippable && usableInHands; }
    }

    void OnValidate()
    {
        if (maxStack < 1) maxStack = 1;
        if (heldScale == Vector3.zero) heldScale = Vector3.one;

        // Оружие бьёт только из рук, поэтому для него эти галочки нужны всегда
        if (isMeleeWeapon)
        {
            equippable = true;
            usableInHands = true;
        }
    }
}
