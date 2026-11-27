// Положите в Assets/Editor/EnvironmentEditorTools.cs
using SurvivalEnvironment;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Меню Survival: добавляет в сцену объект "Environment" со всеми скриптами окружения.
public static class EnvironmentEditorTools
{
    const string MaterialPath = "Assets/Generated/Materials/Loc_Rain.mat";

    [MenuItem("Survival/Настроить окружение (день, ночь, погода)")]
    static void SetupEnvironment()
    {
        var existing = Object.FindFirstObjectByType<EnvironmentController>();
        if (existing != null)
        {
            EnsureRainMaterial(existing.gameObject);
            Selection.activeGameObject = existing.gameObject;
            Debug.Log("[Survival] Окружение в сцене уже есть, объект выделен.");
            return;
        }

        var go = new GameObject("Environment");
        Undo.RegisterCreatedObjectUndo(go, "Create environment");

        var controller = Undo.AddComponent<EnvironmentController>(go);

        // RequireComponent добавляет нужные компоненты сам, но на всякий случай проверяем
        controller.dayNight = GetOrAdd<DayNightCycle>(go);
        controller.weather = GetOrAdd<WeatherController>(go);
        controller.fog = GetOrAdd<FogController>(go);
        GetOrAdd<RainEffect>(go);

        EnsureRainMaterial(go);

        EditorUtility.SetDirty(controller);
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Selection.activeGameObject = go;

        WarnIfNoSun();
        Debug.Log("[Survival] Окружение создано. Сохраните сцену (Ctrl+S). " +
                  "В игре: F6 — следующая погода, F7 — +1 час, F8 — ускорить время.");
    }

    static void EnsureRainMaterial(GameObject go)
    {
        var rain = go.GetComponent<RainEffect>();
        if (rain == null || rain.rainMaterial != null) return;

        Undo.RecordObject(rain, "Assign rain material");
        rain.rainMaterial = GetRainMaterial();
        EditorUtility.SetDirty(rain);
    }

    static Material GetRainMaterial()
    {
        EnsureFolder("Assets", "Generated");
        EnsureFolder("Assets/Generated", "Materials");

        var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (mat != null) return mat;

        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Legacy Shaders/Particles/Alpha Blended");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");

        mat = new Material(shader);
        mat.color = Color.white;   // цвет капель задаётся в RainEffect
        AssetDatabase.CreateAsset(mat, MaterialPath);
        AssetDatabase.SaveAssets();
        return mat;
    }

    static void WarnIfNoSun()
    {
        if (RenderSettings.sun != null) return;

        foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            if (l.type == LightType.Directional) return;

        Debug.LogWarning("[Survival] В сцене нет Directional Light, поэтому солнце не будет двигаться. " +
                         "Добавьте GameObject > Light > Directional Light или создайте локацию генератором.");
    }

    static T GetOrAdd<T>(GameObject go) where T : Component
    {
        var c = go.GetComponent<T>();
        if (c == null) c = Undo.AddComponent<T>(go);
        return c;
    }

    static void EnsureFolder(string parent, string name)
    {
        if (!AssetDatabase.IsValidFolder(parent + "/" + name))
            AssetDatabase.CreateFolder(parent, name);
    }
}
