// Assets/Scripts/Editor/InterfaceEditorTools.cs
//
// Меню Survival -> «Настроить интерфейс инвентаря (выделите Capsule)».
// Добавляет на игрока InventoryUI (хотбар из 6 слотов и инвентарь из слотов с иконками),
// настраивает расходники и создаёт тестовые предметы. Старые окна отключаются сами при запуске.

using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class InterfaceEditorTools
{
    [MenuItem("Survival/Настроить интерфейс инвентаря (выделите Capsule)")]
    static void SetupInterface()
    {
        GameObject go = Selection.activeGameObject;
        if (go != null)
        {
            var controller = go.GetComponentInParent<CharacterController>();
            if (controller != null) go = controller.gameObject;
        }

        if (go == null || go.GetComponent<Inventory>() == null)
        {
            EditorUtility.DisplayDialog("Интерфейс инвентаря",
                "Выделите в Hierarchy объект игрока (Capsule): на нём должен стоять Inventory.", "OK");
            return;
        }

        if (go.GetComponent<PlayerStats>() == null)
        {
            EditorUtility.DisplayDialog("Интерфейс инвентаря",
                "На игроке нет PlayerStats. Сначала выполните Survival → Настроить характеристики игрока.", "OK");
            return;
        }

        if (go.GetComponent<InventoryUI>() == null) Undo.AddComponent<InventoryUI>(go);

        // Расходники, тестовые предметы и связка с ConsumableUser
        ConsumableEditorTools.SetupOn(go, false);

        EditorUtility.SetDirty(go);
        EditorSceneManager.MarkSceneDirty(go.scene);

        Debug.Log("[Survival] Интерфейс инвентаря добавлен на \"" + go.name + "\". Tab — инвентарь, 1–6 — хотбар, " +
                  "F5 — выдать тестовые расходники (в Play). Старое окно экипировки и список по Tab отключатся сами.");
    }
}
