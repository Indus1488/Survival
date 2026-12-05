// Assets/Scripts/Editor/AnimationReplaceTool.cs
//
// Окно «Survival -> Замена анимаций». Берёт существующий Animator Controller и заменяет
// в нём клипы (Idle, Walk, Run, Jump ...) на клипы из выбранной папки (например, Human Basic Motions).
// Состояния, переходы и параметры контроллера НЕ меняются, поэтому PlayerMovement продолжает работать.
// Перед заменой автоматически создаётся резервная копия контроллера (*_BACKUP.controller).

using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

public class AnimationReplaceTool : EditorWindow
{
    class Entry
    {
        public AnimatorState state;
        public BlendTree tree;       // если клип лежит внутри Blend Tree
        public int childIndex;
        public string label;
        public string keyText;       // по чему подбирать клип (для Blend Tree - только имя клипа)
        public AnimationClip oldClip;
        public AnimationClip newClip;
        public bool apply = true;
    }

    static readonly string[] Keywords = { "idle", "walk", "sprint", "run", "jump", "fall", "land", "crouch" };

    AnimatorController controller;
    Animator sourceAnimator;
    string searchFolder = "Assets";
    string preferPrefix = "HumanM@";
    readonly List<Entry> entries = new List<Entry>();
    readonly List<AnimationClip> pool = new List<AnimationClip>();
    Vector2 scroll;

    [MenuItem("Survival/Анимации/Замена анимаций")]
    static void Open()
    {
        GetWindow<AnimationReplaceTool>("Замена анимаций");
    }

    void OnGUI()
    {
        EditorGUILayout.HelpBox(
            "1) Выберите персонажа (Capsule) в Hierarchy и нажмите «Взять с выбранного объекта».\n" +
            "2) Укажите папку с новыми анимациями и нажмите «Сканировать».\n" +
            "3) Проверьте подобранные клипы, при необходимости поменяйте, и нажмите «Применить».", MessageType.Info);

        controller = (AnimatorController)EditorGUILayout.ObjectField("Animator Controller", controller, typeof(AnimatorController), false);

        if (GUILayout.Button("Взять с выбранного объекта"))
            TakeFromSelection();

        searchFolder = EditorGUILayout.TextField("Папка с новыми анимациями", searchFolder);
        preferPrefix = EditorGUILayout.TextField("Предпочитать префикс", preferPrefix);

        using (new EditorGUI.DisabledScope(controller == null))
        {
            if (GUILayout.Button("Сканировать")) Scan();
        }

        DrawRestoreButton();

        if (entries.Count == 0) return;

        EditorGUILayout.Space();
        scroll = EditorGUILayout.BeginScrollView(scroll);
        foreach (var e in entries)
        {
            EditorGUILayout.BeginHorizontal();
            e.apply = EditorGUILayout.Toggle(e.apply, GUILayout.Width(18));
            EditorGUILayout.LabelField(e.label + "  (сейчас: " + (e.oldClip != null ? e.oldClip.name : "-") + ")", GUILayout.Width(340));
            e.newClip = (AnimationClip)EditorGUILayout.ObjectField(e.newClip, typeof(AnimationClip), false);
            EditorGUILayout.EndHorizontal();

            if (e.apply && e.newClip != null && NeedsLoop(e.keyText) && !e.newClip.isLooping)
                EditorGUILayout.HelpBox("Клип не зациклен. Откройте FBX -> вкладка Animation -> включите Loop Time -> Apply.", MessageType.Warning);
        }
        EditorGUILayout.EndScrollView();

        if (RigMismatch())
            EditorGUILayout.HelpBox("Новые клипы - Humanoid, а у Animator персонажа не Humanoid-аватар. " +
                                    "Анимации не заработают, пока в Import Settings модели (Rig) не выбран Animation Type = Humanoid.", MessageType.Error);

        if (GUILayout.Button("Применить (с резервной копией контроллера)", GUILayout.Height(30)))
            ApplyChanges();
    }

    void DrawRestoreButton()
    {
        using (new EditorGUI.DisabledScope(controller == null))
        {
            if (GUILayout.Button("Восстановить контроллер из резервной копии"))
                RestoreBackup();
        }
    }

    // ---------- получение контроллера ----------
    void TakeFromSelection()
    {
        sourceAnimator = null;
        if (Selection.activeGameObject != null)
            sourceAnimator = Selection.activeGameObject.GetComponentInChildren<Animator>(true);

        if (sourceAnimator == null)
        {
            EditorUtility.DisplayDialog("Замена анимаций", "На выбранном объекте и внутри него нет Animator.", "OK");
            return;
        }

        var rc = sourceAnimator.runtimeAnimatorController;
        controller = rc as AnimatorController;
        if (controller == null && rc != null)
            EditorUtility.DisplayDialog("Замена анимаций",
                "Контроллер \"" + rc.name + "\" не является Animator Controller (возможно, это Override Controller).", "OK");
    }

    // ---------- сканирование ----------
    void Scan()
    {
        entries.Clear();
        pool.Clear();
        LoadPool();

        foreach (var layer in controller.layers)
            CollectStates(layer.stateMachine);

        foreach (var e in entries)
            e.newClip = Suggest(e);

        if (pool.Count == 0)
            EditorUtility.DisplayDialog("Замена анимаций", "В папке \"" + searchFolder + "\" не найдено анимационных клипов.", "OK");
    }

    void LoadPool()
    {
        if (!AssetDatabase.IsValidFolder(searchFolder)) return;

        foreach (var guid in AssetDatabase.FindAssets("t:AnimationClip", new[] { searchFolder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                var clip = o as AnimationClip;
                if (clip != null && !clip.name.StartsWith("__preview__")) pool.Add(clip);
            }
        }
    }

    void CollectStates(AnimatorStateMachine sm)
    {
        foreach (var cs in sm.states)
        {
            var state = cs.state;
            var clip = state.motion as AnimationClip;
            if (clip != null)
                entries.Add(new Entry { state = state, label = state.name, oldClip = clip, keyText = state.name + " " + clip.name });
            else if (state.motion is BlendTree)
                CollectTree(state, (BlendTree)state.motion, state.name);
        }
        foreach (var sub in sm.stateMachines)
            CollectStates(sub.stateMachine);
    }

    void CollectTree(AnimatorState state, BlendTree tree, string label)
    {
        var children = tree.children;
        for (int i = 0; i < children.Length; i++)
        {
            var clip = children[i].motion as AnimationClip;
            if (clip != null)
                entries.Add(new Entry { state = state, tree = tree, childIndex = i, label = label + " / " + clip.name, oldClip = clip, keyText = clip.name });
            else if (children[i].motion is BlendTree)
                CollectTree(state, (BlendTree)children[i].motion, label);
        }
    }

    // ---------- подбор подходящего клипа по названию состояния ----------
    AnimationClip Suggest(Entry e)
    {
        string text = (e.keyText ?? "").ToLowerInvariant();
        string keyword = Keywords.FirstOrDefault(k => text.Contains(k));
        if (keyword == null) return null;

        string prefix = (preferPrefix ?? "").ToLowerInvariant();
        return pool
            .Where(c => c.name.ToLowerInvariant().Contains(keyword) && !c.name.ToLowerInvariant().Contains("rootmotion"))
            .OrderBy(c => c.name.ToLowerInvariant().StartsWith(prefix) ? 0 : 1)
            .ThenBy(c => c.name.ToLowerInvariant().Contains("forward") ? 0 : 1)
            .ThenBy(c => c.name.Length)
            .ThenBy(c => c.name)
            .FirstOrDefault();
    }

    static bool NeedsLoop(string keyText)
    {
        string t = (keyText ?? "").ToLowerInvariant();
        return t.Contains("idle") || t.Contains("walk") || t.Contains("run") || t.Contains("sprint");
    }

    bool RigMismatch()
    {
        if (sourceAnimator == null || sourceAnimator.avatar == null || sourceAnimator.avatar.isHuman) return false;
        return entries.Any(e => e.apply && e.newClip != null && e.newClip.isHumanMotion);
    }

    // ---------- откат ----------
    void RestoreBackup()
    {
        string path = AssetDatabase.GetAssetPath(controller);
        string backup = Path.ChangeExtension(path, null) + "_BACKUP.controller";
        if (AssetDatabase.LoadAssetAtPath<Object>(backup) == null)
        {
            EditorUtility.DisplayDialog("Замена анимаций", "Резервная копия не найдена: " + backup, "OK");
            return;
        }

        string root = Directory.GetParent(Application.dataPath).FullName;
        File.Copy(Path.Combine(root, backup), Path.Combine(root, path), true);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);

        entries.Clear();
        Scan();
        EditorUtility.DisplayDialog("Замена анимаций", "Контроллер восстановлен из резервной копии.", "OK");
    }

    // ---------- применение ----------
    void ApplyChanges()
    {
        if (controller == null) return;

        string path = AssetDatabase.GetAssetPath(controller);
        string backup = Path.ChangeExtension(path, null) + "_BACKUP.controller";
        if (AssetDatabase.LoadAssetAtPath<Object>(backup) == null)
            AssetDatabase.CopyAsset(path, backup);

        int changed = 0;
        foreach (var e in entries)
        {
            if (!e.apply || e.newClip == null) continue;

            if (e.tree == null)
            {
                e.state.motion = e.newClip;
                EditorUtility.SetDirty(e.state);
            }
            else
            {
                var children = e.tree.children;
                children[e.childIndex].motion = e.newClip;
                e.tree.children = children;
                EditorUtility.SetDirty(e.tree);
            }
            changed++;
        }

        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
        Scan();   // обновить список: в колонке «сейчас» будут новые клипы

        EditorUtility.DisplayDialog("Замена анимаций",
            "Заменено клипов: " + changed + "\nРезервная копия: " + backup, "OK");
    }
}
