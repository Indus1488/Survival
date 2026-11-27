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

    // Предмет можно экипировать И показывать в руках
    public bool IsHeldInHands
    {
        get { return equippable && usableInHands; }
    }

    void OnValidate()
    {
        if (maxStack < 1) maxStack = 1;
        if (heldScale == Vector3.zero) heldScale = Vector3.one;
    }
}
