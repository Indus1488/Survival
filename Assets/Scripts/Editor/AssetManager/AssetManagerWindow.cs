using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// Менеджер текстур и моделей: одно окно с двумя вкладками.
//   Текстуры: список поверхностей (Земля, Дорога, Ржавый металл...) и выбор текстуры из библиотеки.
//   Модели:   список объектов (Деревья, Камни, Бочки...) и выбор моделей, которыми их заменить.
// Код разбит на три файла: AssetManagerWindow (общее), AssetManagerTextures, AssetManagerModels.
public partial class AssetManagerWindow : EditorWindow
{
    const string ModelContainerName = "Model_Replacement";

    int tab;
    bool onlySelected;
    string status = "";
    bool statusError;
    Vector2 scroll;

    [MenuItem("Survival/Менеджер текстур и моделей", false, 1)]
    static void Open()
    {
        var w = GetWindow<AssetManagerWindow>("Менеджер ассетов");
        w.minSize = new Vector2(480f, 620f);
    }

    void OnEnable()
    {
        InitTextures();
        InitModels();
        RecountAll();
    }

    void OnFocus() { RecountAll(); }
    void OnHierarchyChange() { RecountAll(); Repaint(); }
    void OnSelectionChange() { RecountAll(); Repaint(); }

    void OnGUI()
    {
        if (texSlots == null || modelSlots == null)
        {
            InitTextures();
            InitModels();
            RecountAll();
        }

        tab = GUILayout.Toolbar(tab, new[] { "Текстуры", "Модели" }, GUILayout.Height(28f));

        EditorGUI.BeginChangeCheck();
        onlySelected = EditorGUILayout.ToggleLeft("Менять только выбранные в сцене объекты", onlySelected);
        if (EditorGUI.EndChangeCheck()) RecountAll();

        scroll = EditorGUILayout.BeginScrollView(scroll);
        if (tab == 0) DrawTexturesTab(); else DrawModelsTab();
        EditorGUILayout.EndScrollView();

        if (!string.IsNullOrEmpty(status))
            EditorGUILayout.HelpBox(status, statusError ? MessageType.Error : MessageType.None);
    }

    void SetStatus(string message, bool error = false)
    {
        status = message;
        statusError = error;
    }

    void RecountAll()
    {
        RecountTextures();
        RecountModels();
    }

    // ---------- Общие помощники ----------

    static bool IsMesh(Renderer r) { return r is MeshRenderer || r is SkinnedMeshRenderer; }

    static bool InReplacement(Transform t, Transform stopAt)
    {
        while (t != null && t != stopAt)
        {
            if (t.name == ModelContainerName) return true;
            t = t.parent;
        }
        return false;
    }

    // Выбранные в сцене объекты вместе со всеми вложенными
    HashSet<Transform> SelectedHierarchy()
    {
        var set = new HashSet<Transform>();
        foreach (var go in Selection.gameObjects)
        {
            if (go == null || EditorUtility.IsPersistent(go)) continue;
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) set.Add(t);
        }
        return set;
    }

    List<Renderer> SelectedRenderers()
    {
        var result = new List<Renderer>();
        var seen = new HashSet<Renderer>();
        foreach (var go in Selection.gameObjects)
        {
            if (go == null || EditorUtility.IsPersistent(go)) continue;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                if (IsMesh(r) && seen.Add(r)) result.Add(r);
        }
        return result;
    }

    static string Sanitize(string name)
    {
        foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        name = name.Replace('_', '-').Trim();
        return string.IsNullOrEmpty(name) ? "Asset" : name;
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }

    static string ProjectRoot
    {
        get { return Directory.GetParent(Application.dataPath).FullName; }
    }

    // Копирует папку с диска (например, скачанную с Poly Haven) в проект и возвращает путь внутри Assets
    static string CopyFolderIntoProject(string sourceDir, string destRootAsset)
    {
        EnsureFolder(destRootAsset);
        string name = Path.GetFileName(sourceDir.TrimEnd('/', '\\'));
        string destAsset = destRootAsset + "/" + name;
        CopyDirectory(sourceDir, Path.Combine(ProjectRoot, destAsset));
        AssetDatabase.Refresh();
        return destAsset;
    }

    static void CopyDirectory(string src, string dst)
    {
        Directory.CreateDirectory(dst);
        foreach (var file in Directory.GetFiles(src))
        {
            if (file.EndsWith(".meta")) continue;
            File.Copy(file, Path.Combine(dst, Path.GetFileName(file)), true);
        }
        foreach (var dir in Directory.GetDirectories(src))
            CopyDirectory(dir, Path.Combine(dst, Path.GetFileName(dir)));
    }
}
