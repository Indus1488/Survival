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

    void OnValidate()
    {
        if (maxStack < 1) maxStack = 1;
    }
}
