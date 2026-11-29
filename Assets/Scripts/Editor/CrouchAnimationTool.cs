// Assets/Scripts/Editor/CrouchAnimationTool.cs
//
// Окно «Survival -> Анимация приседа».
// Добавляет в существующий Animator Controller состояние "Crouch": 2D Blend Tree из 8 направлений
// (приседание на месте + движение в присяде) и переходы в обычное движение и обратно по параметру
// Crouching (его выставляет PlayerMovement). Существующие состояния и переходы не меняются.
// Перед изменением создаётся резервная копия контроллера (*_BACKUP_CROUCH.controller).

using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

public class CrouchAnimationTool : EditorWindow
{
    static readonly string[] DirNames =
        { "Вперёд", "Назад", "Влево", "Вправо", "Вперёд-влево", "Вперёд-вправо", "Назад-влево", "Назад-вправо" };

    static readonly Vector2[] DirVec =
    {
        new Vector2(0f, 1f), new Vector2(0f, -1f), new Vector2(-1f, 0f), new Vector2(1f, 0f),
        new Vector2(-1f, 1f).normalized, new Vector2(1f, 1f).normalized,
        new Vector2(-1f, -1f).normalized, new Vector2(1f, -1f).normalized
    };

    AnimatorController controller;
    string searchFolder = "Assets";
    string preferPrefix = "HumanM@";
    string crouchParam = "Crouching";
    string paramX = "MoveX";
    string paramY = "MoveY";
    float crouchSpeed = 2.5f;      // как в PlayerMovement

    AnimationClip crouchIdle;
    readonly AnimationClip[] crouch = new AnimationClip[8];

    readonly List<AnimatorState> locoStates = new List<AnimatorState>();
    string[] locoNames = new string[0];
    int locoIndex;

    readonly List<AnimationClip> pool = new List<AnimationClip>();
    bool scanned;
    Vector2 scroll;

    [MenuItem("Survival/Анимация приседа")]
    static void Open()
    {
        GetWindow<CrouchAnimationTool>("Анимация приседа");
    }

    void OnGUI()
    {
        EditorGUILayout.HelpBox(
            "1) Выберите персонажа в Hierarchy и нажмите «Взять с выбранного объекта».\n" +
            "2) Нажмите «Сканировать» и проверьте клипы (красные - не найдены, укажите вручную).\n" +
            "3) Выберите состояние обычного движения (Locomotion / Idle Walk Run Blend) и нажмите «Добавить присед».", MessageType.Info);

        controller = (AnimatorController)EditorGUILayout.ObjectField("Animator Controller", controller, typeof(AnimatorController), false);
        if (GUILayout.Button("Взять с выбранного объекта")) TakeFromSelection();

        searchFolder = EditorGUILayout.TextField("Папка с анимациями", searchFolder);
        preferPrefix = EditorGUILayout.TextField("Предпочитать префикс", preferPrefix);
        crouchParam = EditorGUILayout.TextField("Параметр приседа (bool)", crouchParam);
        paramX = EditorGUILayout.TextField("Параметр X", paramX);
        paramY = EditorGUILayout.TextField("Параметр Y", paramY);
        crouchSpeed = EditorGUILayout.FloatField("Скорость в присяде, м/с", crouchSpeed);

        using (new EditorGUI.DisabledScope(controller == null))
        {
            if (GUILayout.Button("Сканировать")) Scan();
            if (GUILayout.Button("Восстановить контроллер из резервной копии")) RestoreBackup();
        }

        if (!scanned) return;

        EditorGUILayout.Space();
        if (locoNames.Length == 0)
            EditorGUILayout.HelpBox("В контроллере не найдено состояний с Blend Tree. Пришлите скриншот окна Animator.", MessageType.Warning);
        else
            locoIndex = EditorGUILayout.Popup("Состояние обычного движения", locoIndex, locoNames);

        scroll = EditorGUILayout.BeginScrollView(scroll);
        crouchIdle = ClipField("Присед на месте", crouchIdle);
        for (int i = 0; i < 8; i++)
            crouch[i] = ClipField(DirNames[i], crouch[i]);
        EditorGUILayout.EndScrollView();

        using (new EditorGUI.DisabledScope(locoNames.Length == 0))
        {
            if (GUILayout.Button("Добавить присед (с резервной копией)", GUILayout.Height(30)))
                ApplyChanges();
        }
    }

    AnimationClip ClipField(string label, AnimationClip clip)
    {
        var old = GUI.color;
        if (clip == null) GUI.color = new Color(1f, 0.5f, 0.5f);
        var result = (AnimationClip)EditorGUILayout.ObjectField(label, clip, typeof(AnimationClip), false);
        GUI.color = old;
        return result;
    }

    // ---------- получение контроллера ----------
    void TakeFromSelection()
    {
        Animator animator = null;
        if (Selection.activeGameObject != null)
            animator = Selection.activeGameObject.GetComponentInChildren<Animator>(true);

        if (animator == null)
        {
            EditorUtility.DisplayDialog("Анимация приседа", "На выбранном объекте и внутри него нет Animator.", "OK");
            return;
        }

        controller = animator.runtimeAnimatorController as AnimatorController;
        if (controller == null)
            EditorUtility.DisplayDialog("Анимация приседа", "Контроллер персонажа не является Animator Controller.", "OK");
    }

    // ---------- сканирование ----------
    void Scan()
    {
        pool.Clear();
        locoStates.Clear();

        if (!AssetDatabase.IsValidFolder(searchFolder))
        {
            EditorUtility.DisplayDialog("Анимация приседа", "Папка не найдена: " + searchFolder, "OK");
            return;
        }

        foreach (var guid in AssetDatabase.FindAssets("t:AnimationClip", new[] { searchFolder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                var clip = o as AnimationClip;
                if (clip != null && !clip.name.StartsWith("__preview__")) pool.Add(clip);
            }
        }

        foreach (var layer in controller.layers) CollectLocoStates(layer.stateMachine);
        locoNames = locoStates.Select(s => s.name).ToArray();

        // По умолчанию: дерево, которое управляется параметром X, иначе по названию
        locoIndex = locoStates.FindIndex(s => (s.motion as BlendTree) != null && ((BlendTree)s.motion).blendParameter == paramX);
        if (locoIndex < 0)
            locoIndex = locoStates.FindIndex(s => s.name.ToLowerInvariant().Contains("loco") || s.name.ToLowerInvariant().Contains("blend"));
        if (locoIndex < 0) locoIndex = 0;

        crouchIdle = PickCrouchIdle();
        for (int i = 0; i < 8; i++) crouch[i] = PickCrouch(i);

        scanned = true;
        if (pool.Count == 0)
            EditorUtility.DisplayDialog("Анимация приседа", "В папке не найдено анимационных клипов.", "OK");
    }

    void CollectLocoStates(AnimatorStateMachine sm)
    {
        foreach (var cs in sm.states)
            if (cs.state.motion is BlendTree) locoStates.Add(cs.state);
        foreach (var sub in sm.stateMachines)
            CollectLocoStates(sub.stateMachine);
    }

    // ---------- подбор клипов ----------
    static int DirectionOf(string n)
    {
        bool f = n.Contains("forward");
        bool b = n.Contains("backward");
        bool l = n.Contains("left");
        bool r = n.Contains("right");

        if (f && l) return 4;
        if (f && r) return 5;
        if (b && l) return 6;
        if (b && r) return 7;
        if (f) return 0;
        if (b) return 1;
        if (l) return 2;
        if (r) return 3;
        return -1;
    }

    static bool IsBadName(string n)
    {
        // Исключаем переходы и служебные клипы (вход/выход из приседа, прыжок, скольжение и т.п.)
        return n.Contains("rootmotion") || n.Contains("start") || n.Contains("stop") || n.Contains("turn") ||
               n.Contains("jump") || n.Contains("slide") || n.Contains("enter") || n.Contains("exit") ||
               n.Contains("standup") || n.Contains("stand up") || n.Contains("getup");
    }

    AnimationClip PickCrouch(int dir)
    {
        string prefix = (preferPrefix ?? "").ToLowerInvariant();
        return pool
            .Where(c =>
            {
                string n = c.name.ToLowerInvariant();
                return n.Contains("crouch") && !n.Contains("idle") && DirectionOf(n) == dir && !IsBadName(n);
            })
            .OrderBy(c => c.name.ToLowerInvariant().StartsWith(prefix) ? 0 : 1)
            .ThenBy(c => c.name.Contains("01") ? 0 : 1)
            .ThenBy(c => c.name.Length)
            .ThenBy(c => c.name)
            .FirstOrDefault();
    }

    AnimationClip PickCrouchIdle()
    {
        string prefix = (preferPrefix ?? "").ToLowerInvariant();
        return pool
            .Where(c =>
            {
                string n = c.name.ToLowerInvariant();
                return n.Contains("crouch") && n.Contains("idle") && !IsBadName(n);
            })
            .OrderBy(c => c.name.ToLowerInvariant().StartsWith(prefix) ? 0 : 1)
            .ThenBy(c => c.name.Contains("01") ? 0 : 1)
            .ThenBy(c => c.name.Length)
            .ThenBy(c => c.name)
            .FirstOrDefault();
    }

    // ---------- применение ----------
    string BackupPath(string path)
    {
        return Path.ChangeExtension(path, null) + "_BACKUP_CROUCH.controller";
    }

    static AnimatorStateMachine FindOwner(AnimatorStateMachine sm, AnimatorState state)
    {
        foreach (var cs in sm.states)
            if (cs.state == state) return sm;
        foreach (var sub in sm.stateMachines)
        {
            var r = FindOwner(sub.stateMachine, state);
            if (r != null) return r;
        }
        return null;
    }

    void ApplyChanges()
    {
        if (controller == null || locoStates.Count == 0) return;

        if (crouchIdle == null && crouch.All(c => c == null))
        {
            EditorUtility.DisplayDialog("Анимация приседа", "Не выбран ни один клип приседа.", "OK");
            return;
        }

        var loco = locoStates[Mathf.Clamp(locoIndex, 0, locoStates.Count - 1)];
        AnimatorStateMachine owner = null;
        foreach (var layer in controller.layers)
        {
            owner = FindOwner(layer.stateMachine, loco);
            if (owner != null) break;
        }
        if (owner == null)
        {
            EditorUtility.DisplayDialog("Анимация приседа", "Не удалось найти машину состояний для \"" + loco.name + "\".", "OK");
            return;
        }

        // Если Crouch уже добавлялся раньше, не создаём дубликат
        if (owner.states.Any(s => s.state.name == "Crouch"))
        {
            EditorUtility.DisplayDialog("Анимация приседа",
                "Состояние \"Crouch\" уже есть в контроллере. Удалите его в окне Animator или восстановите контроллер из резервной копии.", "OK");
            return;
        }

        string path = AssetDatabase.GetAssetPath(controller);
        string backup = BackupPath(path);
        if (AssetDatabase.LoadAssetAtPath<Object>(backup) == null)
            AssetDatabase.CopyAsset(path, backup);

        EnsureParameter(crouchParam, AnimatorControllerParameterType.Bool);
        EnsureParameter(paramX, AnimatorControllerParameterType.Float);
        EnsureParameter(paramY, AnimatorControllerParameterType.Float);

        var tree = new BlendTree
        {
            name = "Crouch 8 Directions",
            blendType = BlendTreeType.FreeformDirectional2D,
            blendParameter = paramX,
            blendParameterY = paramY,
            useAutomaticThresholds = false
        };
        AssetDatabase.AddObjectToAsset(tree, controller);

        if (crouchIdle != null) tree.AddChild(crouchIdle, Vector2.zero);
        for (int i = 0; i < 8; i++)
            if (crouch[i] != null) tree.AddChild(crouch[i], DirVec[i] * crouchSpeed);

        var crouchState = owner.AddState("Crouch");
        crouchState.motion = tree;

        var toCrouch = loco.AddTransition(crouchState);
        toCrouch.hasExitTime = false;
        toCrouch.duration = 0.15f;
        toCrouch.AddCondition(AnimatorConditionMode.If, 0f, crouchParam);

        var fromCrouch = crouchState.AddTransition(loco);
        fromCrouch.hasExitTime = false;
        fromCrouch.duration = 0.15f;
        fromCrouch.AddCondition(AnimatorConditionMode.IfNot, 0f, crouchParam);

        EditorUtility.SetDirty(tree);
        EditorUtility.SetDirty(crouchState);
        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();

        EditorUtility.DisplayDialog("Анимация приседа",
            "Готово. Добавлено состояние \"Crouch\" и переходы из \"" + loco.name + "\" и обратно.\n" +
            "Резервная копия: " + backup, "OK");
    }

    void EnsureParameter(string name, AnimatorControllerParameterType type)
    {
        if (controller.parameters.Any(p => p.name == name)) return;
        controller.AddParameter(name, type);
    }

    void RestoreBackup()
    {
        string path = AssetDatabase.GetAssetPath(controller);
        string backup = BackupPath(path);
        if (AssetDatabase.LoadAssetAtPath<Object>(backup) == null)
        {
            EditorUtility.DisplayDialog("Анимация приседа", "Резервная копия не найдена: " + backup, "OK");
            return;
        }

        string root = Directory.GetParent(Application.dataPath).FullName;
        File.Copy(Path.Combine(root, backup), Path.Combine(root, path), true);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        scanned = false;
        EditorUtility.DisplayDialog("Анимация приседа", "Контроллер восстановлен из резервной копии.", "OK");
    }
}
