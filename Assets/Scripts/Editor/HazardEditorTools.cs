// Положите в Assets/Scripts/Editor/HazardEditorTools.cs
// Пункты меню Survival: создать зону радиации или источник жары в центре окна Scene.

using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class HazardEditorTools
{
    [MenuItem("Survival/Создать зону радиации")]
    static void CreateRadiation()
    {
        Create("RadiationZone", "Зона радиации", 12f, 0f, 3f);
    }

    [MenuItem("Survival/Создать источник жары")]
    static void CreateHeat()
    {
        Create("HeatZone", "Источник жары", 8f, 20f, 0f);
    }

    static void Create(string objectName, string title, float radius, float temperature, float radiation)
    {
        // Ставим в центр обзора Scene, опуская на землю, если под ней есть коллайдер
        Vector3 pos = Vector3.zero;
        var view = SceneView.lastActiveSceneView;
        if (view != null) pos = view.pivot;

        RaycastHit hit;
        if (Physics.Raycast(pos + Vector3.up * 100f, Vector3.down, out hit, 300f))
            pos = hit.point;
        else
            pos.y = 0f;

        var go = new GameObject(objectName);
        go.transform.position = pos;
        var zone = go.AddComponent<HazardZone>();
        zone.displayName = title;
        zone.radius = radius;
        zone.temperatureOffset = temperature;
        zone.radiationPerSecond = radiation;

        Undo.RegisterCreatedObjectUndo(go, "Create " + title);
        Selection.activeGameObject = go;
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Debug.Log("[Survival] Создан объект '" + objectName + "'. Радиус и силу можно менять в Inspector.");
    }
}
