using UnityEngine;

// Показывает модель предмета в руках. Вешается на Capsule (объект игрока).
// Слушает EquipmentManager: при смене предмета в руках старая модель удаляется, новая создаётся.
//
// Модель задаётся в ItemData (Held Prefab, Held Position / Rotation / Scale).
// Если модели нет, предмет остаётся экипированным логически, а в руках ничего не появляется.
// Моделей из примитивов система не создаёт.
public class EquippedItemView : MonoBehaviour
{
    [Header("Ссылки (если пусто — найдутся сами)")]
    public EquipmentManager equipment;

    [Tooltip("Точка крепления предмета в руках. Если пусто, создаётся объект HeldItemMount под камерой. " +
             "Её положение можно менять в Inspector/сцене, и все предметы сдвинутся вместе с ней.")]
    public Transform mount;

    [Header("Положение точки крепления (при автосоздании)")]
    public Vector3 defaultMountPosition = new Vector3(0.35f, -0.3f, 0.6f);
    public Vector3 defaultMountRotation = Vector3.zero;

    [Header("Модель в руках")]
    [Tooltip("Убирать коллайдеры и Rigidbody у модели, чтобы она не мешала движению и лучу взаимодействия.")]
    public bool stripPhysics = true;
    public bool castShadows = false;

    GameObject current;

    public GameObject CurrentModel { get { return current; } }

    void OnEnable()
    {
        if (equipment == null) equipment = GetComponent<EquipmentManager>();
        if (equipment != null) equipment.ActiveItemChanged += Show;
    }

    void OnDisable()
    {
        if (equipment != null) equipment.ActiveItemChanged -= Show;
        Clear();
    }

    void Start()
    {
        if (equipment != null) Show(equipment.ActiveItem);
    }

    void Show(ItemData item)
    {
        Clear();
        if (item == null || item.heldPrefab == null) return;

        EnsureMount();
        if (mount == null)
        {
            Debug.LogWarning("[EquippedItemView] Не найдена камера для точки крепления.", this);
            return;
        }

        current = Instantiate(item.heldPrefab, mount);
        current.name = item.heldPrefab.name + " (held)";

        var t = current.transform;
        t.localPosition = item.heldPosition;
        t.localRotation = Quaternion.Euler(item.heldRotation);
        t.localScale = item.heldScale;

        if (stripPhysics)
        {
            foreach (var c in current.GetComponentsInChildren<Collider>(true)) Destroy(c);
            foreach (var rb in current.GetComponentsInChildren<Rigidbody>(true)) Destroy(rb);
        }

        var shadow = castShadows ? UnityEngine.Rendering.ShadowCastingMode.On
                                 : UnityEngine.Rendering.ShadowCastingMode.Off;
        foreach (var r in current.GetComponentsInChildren<Renderer>(true))
            r.shadowCastingMode = shadow;
    }

    void Clear()
    {
        if (current != null) Destroy(current);
        current = null;
    }

    void EnsureMount()
    {
        if (mount != null) return;

        Camera cam = GetComponentInChildren<Camera>();
        if (cam == null) cam = Camera.main;
        if (cam == null) return;

        var go = new GameObject("HeldItemMount");
        go.transform.SetParent(cam.transform, false);
        go.transform.localPosition = defaultMountPosition;
        go.transform.localRotation = Quaternion.Euler(defaultMountRotation);
        mount = go.transform;
    }
}
