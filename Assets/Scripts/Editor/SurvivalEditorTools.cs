// Положите в Assets/Editor/SurvivalEditorTools.cs
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Пункты меню Survival: настройка игрока и создание тестовых предметов.
public static class SurvivalEditorTools
{
    [MenuItem("Survival/Игрок/Основа игрока (выделите Capsule)")]
    static void SetupPlayer()
    {
        GameObject go = Selection.activeGameObject;
        if (go == null)
        {
            EditorUtility.DisplayDialog("Настройка игрока",
                "Сначала выделите в Hierarchy объект игрока (Capsule), потом снова выберите этот пункт меню.", "Понятно");
            return;
        }

        // Если выделен дочерний объект (камера, модель), поднимаемся к объекту с Character Controller
        var controller = go.GetComponentInParent<CharacterController>();
        if (controller != null) go = controller.gameObject;

        var inventory = GetOrAdd<Inventory>(go);
        var interactor = GetOrAdd<PlayerInteractor>(go);
        var hud = GetOrAdd<SurvivalHUD>(go);

        interactor.inventory = inventory;
        interactor.playerCamera = go.GetComponentInChildren<Camera>();
        hud.inventory = inventory;
        hud.interactor = interactor;

        EditorUtility.SetDirty(interactor);
        EditorUtility.SetDirty(hud);
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());

        Debug.Log("[Survival] Игрок '" + go.name + "' настроен: Inventory, PlayerInteractor, SurvivalHUD.");
    }

    [MenuItem("Survival/Предметы/Создать тестовые предметы (Дерево, Камень)")]
    static void CreateTestItems()
    {
        GetOrCreateItem("wood", "Дерево", 100);
        GetOrCreateItem("stone", "Камень", 100);
        AssetDatabase.SaveAssets();
        Debug.Log("[Survival] Предметы лежат в Assets/Data/Items.");
    }

    static T GetOrAdd<T>(GameObject go) where T : Component
    {
        var c = go.GetComponent<T>();
        if (c == null) c = Undo.AddComponent<T>(go);
        return c;
    }

    // Используется также генератором локации
    public static ItemData GetOrCreateItem(string id, string displayName, int maxStack)
    {
        EnsureFolder("Assets", "Data");
        EnsureFolder("Assets/Data", "Items");

        string path = "Assets/Data/Items/" + id + ".asset";
        var item = AssetDatabase.LoadAssetAtPath<ItemData>(path);
        if (item == null)
        {
            item = ScriptableObject.CreateInstance<ItemData>();
            item.id = id;
            item.displayName = displayName;
            item.maxStack = maxStack;
            AssetDatabase.CreateAsset(item, path);
        }
        return item;
    }

    static void EnsureFolder(string parent, string name)
    {
        if (!AssetDatabase.IsValidFolder(parent + "/" + name))
            AssetDatabase.CreateFolder(parent, name);
    }
}
