// Assets/Scripts/Editor/StatsEditorTools.cs
//
// Меню Survival -> «Настроить характеристики игрока (выделите Capsule)».
// Добавляет на выделенного игрока PlayerStats и StatsHUD (если их ещё нет).

using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class StatsEditorTools
{
    [MenuItem("Survival/Настроить характеристики игрока (выделите Capsule)")]
    static void SetupStats()
    {
        var go = Selection.activeGameObject;
        if (go == null || go.GetComponent<PlayerMovement>() == null)
        {
            EditorUtility.DisplayDialog("Характеристики игрока",
                "Выделите в Hierarchy объект игрока (Capsule): на нём должен стоять PlayerMovement.", "OK");
            return;
        }

        bool added = false;
        if (go.GetComponent<PlayerStats>() == null) { Undo.AddComponent<PlayerStats>(go); added = true; }
        if (go.GetComponent<StatsHUD>() == null) { Undo.AddComponent<StatsHUD>(go); added = true; }

        EditorUtility.SetDirty(go);
        EditorSceneManager.MarkSceneDirty(go.scene);

        Debug.Log(added
            ? "[Survival] На \"" + go.name + "\" добавлены PlayerStats и StatsHUD."
            : "[Survival] На \"" + go.name + "\" характеристики уже настроены.");
    }
}
