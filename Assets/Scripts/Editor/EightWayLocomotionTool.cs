// Assets/Scripts/Editor/EightWayLocomotionTool.cs
//
// Окно «Survival -> 8-направленное движение».
// Заменяет в Animator Controller существующий Blend Tree ходьбы/бега (по скорости) на
// 2D Blend Tree из 8 направлений: клипы Walk и Run (вперёд, назад, влево, вправо и 4 диагонали)
// + Idle. Параметры Animator MoveX / MoveY добавляются автоматически и заполняются
// компонентом LocomotionDirectionDriver. Состояния, переходы и прыжок не меняются.
// Перед заменой создаётся резервная копия контроллера (*_BACKUP_8DIR.controller).

using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

public class EightWayLocomotionTool : EditorWindow
{
    static readonly string[] DirNames =
        { "Вперёд", "Назад", "Влево", "Вправо", "Вперёд-влево", "Вперёд-вправо", "Назад-влево", "Назад-вправо" };

    // x = вправо, y = вперёд (так же считает LocomotionDirectionDriver)
    static readonly Vector2[] DirVec =
    {
        new Vector2(0f, 1f), new Vector2(0f, -1f), new Vector2(-1f, 0f), new Vector2(1f, 0f),
        new Vector2(-1f, 1f).normalized, new Vector2(1f, 1f).normalized,
        new Vector2(-1f, -1f).normalized, new Vector2(1f, -1f).normalized
    };

    static readonly string[] Excluded = { "rootmotion", "start", "stop", "turn", "jump", "crouch", "slide", "sprint", "fall", "land" };

    AnimatorController controller;
    Animator sourceAnimator;
    string searchFolder = "Assets";
    string preferPrefix = "HumanM@";
    string paramX = "MoveX";
    string paramY = "MoveY";
    float walkSpeed = 2f;
    float runSpeed = 5.3f;

    AnimationClip idle;
    readonly AnimationClip[] walk = new AnimationClip[8];
    readonly AnimationClip[] run = new AnimationClip[8];

    readonly List<AnimatorState> treeStates = new List<AnimatorState>();
    string[] treeStateNames = new string[0];
    int treeStateIndex;

    readonly List<AnimationClip> pool = new List<AnimationClip>();
    bool scanned;
    Vector2 scroll;

    [MenuItem("Survival/Анимации/8-направленное движение")]
    static void Open()
    {
        GetWindow<EightWayLocomotionTool>("8-направленное движение");
    }

    void OnGUI()
    {
        EditorGUILayout.HelpBox(
            "1) Выберите персонажа в Hierarchy и нажмите «Взять с выбранного объекта».\n" +
            "2) Укажите папку пака с анимациями и нажмите «Сканировать».\n" +
            "3) Проверьте клипы (красные строки - клип не найден, укажите вручную).\n" +
            "4) Нажмите «Применить», затем добавьте на персонажа компонент LocomotionDirectionDriver.", MessageType.Info);

        controller = (AnimatorController)EditorGUILayout.ObjectField("Animator Controller", controller, typeof(AnimatorController), false);
        if (GUILayout.Button("Взять с выбранного объекта")) TakeFromSelection();

        searchFolder = EditorGUILayout.TextField("Папка с анимациями", searchFolder);
        preferPrefix = EditorGUILayout.TextField("Предпочитать префикс", preferPrefix);

        EditorGUILayout.Space();
        paramX = EditorGUILayout.TextField("Параметр X (вбок)", paramX);
        paramY = EditorGUILayout.TextField("Параметр Y (вперёд)", paramY);
        walkSpeed = EditorGUILayout.FloatField("Скорость ходьбы, м/с", walkSpeed);
        runSpeed = EditorGUILayout.FloatField("Скорость бега, м/с", runSpeed);

        using (new EditorGUI.DisabledScope(controller == null))
        {
            if (GUILayout.Button("Сканировать")) Scan();
            if (GUILayout.Button("Восстановить контроллер из резервной копии")) RestoreBackup();
        }

        if (!scanned) return;

        EditorGUILayout.Space();
        if (treeStateNames.Length == 0)
        {
            EditorGUILayout.HelpBox("В контроллере не найдено состояний с Blend Tree. Пришлите скриншот окна Animator.", MessageType.Warning);
        }
        else
        {
            treeStateIndex = EditorGUILayout.Popup("Какое состояние заменить", treeStateIndex, treeStateNames);
        }

        scroll = EditorGUILayout.BeginScrollView(scroll);
        idle = ClipField("Idle", idle);
        EditorGUILayout.LabelField("Направление: ходьба / бег", EditorStyles.boldLabel);
        for (int i = 0; i < 8; i++)
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(DirNames[i], GUILayout.Width(110));
            walk[i] = ClipSlot(walk[i]);
            run[i] = ClipSlot(run[i]);
            EditorGUILayout.EndHorizontal();
        }
        EditorGUILayout.EndScrollView();

        if (sourceAnimator != null && sourceAnimator.avatar != null && !sourceAnimator.avatar.isHuman)
            EditorGUILayout.HelpBox("У Animator персонажа не Humanoid-аватар, а клипы пака - Humanoid. " +
                                    "Выберите в Import Settings модели (Rig) Animation Type = Humanoid.", MessageType.Error);

        using (new EditorGUI.DisabledScope(treeStateNames.Length == 0))
        {
            if (GUILayout.Button("Применить (с резервной копией контроллера)", GUILayout.Height(30)))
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

    AnimationClip ClipSlot(AnimationClip clip)
    {
        var old = GUI.color;
        if (clip == null) GUI.color = new Color(1f, 0.5f, 0.5f);
        var result = (AnimationClip)EditorGUILayout.ObjectField(clip, typeof(AnimationClip), false);
        GUI.color = old;
        return result;
    }

    // ---------- получение контроллера ----------
    void TakeFromSelection()
    {
        sourceAnimator = null;
        if (Selection.activeGameObject != null)
            sourceAnimator = Selection.activeGameObject.GetComponentInChildren<Animator>(true);

        if (sourceAnimator == null)
        {
            EditorUtility.DisplayDialog("8-направленное движение", "На выбранном объекте и внутри него нет Animator.", "OK");
            return;
        }

        var rc = sourceAnimator.runtimeAnimatorController;
        controller = rc as AnimatorController;
        if (controller == null && rc != null)
            EditorUtility.DisplayDialog("8-направленное движение",
                "Контроллер \"" + rc.name + "\" не является Animator Controller (возможно, это Override Controller).", "OK");
    }

    // ---------- сканирование ----------
    void Scan()
    {
        pool.Clear();
        treeStates.Clear();

        if (!AssetDatabase.IsValidFolder(searchFolder))
        {
            EditorUtility.DisplayDialog("8-направленное движение", "Папка не найдена: " + searchFolder, "OK");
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

        foreach (var layer in controller.layers) CollectTreeStates(layer.stateMachine);
        treeStateNames = treeStates.Select(s => s.name).ToArray();
        treeStateIndex = Mathf.Max(0, treeStates.FindIndex(s => s.name.ToLowerInvariant().Contains("idle") || s.name.ToLowerInvariant().Contains("blend")));

        // Idle: сначала из старого дерева, иначе из пака
        idle = null;
        if (treeStates.Count > 0)
        {
            var oldTree = treeStates[treeStateIndex].motion as BlendTree;
            if (oldTree != null) idle = FindIdleInTree(oldTree);
        }
        if (idle == null) idle = PickIdle();

        for (int i = 0; i < 8; i++)
        {
            walk[i] = Pick("walk", i);
            run[i] = Pick("run", i);
        }

        scanned = true;
        if (pool.Count == 0)
            EditorUtility.DisplayDialog("8-направленное движение", "В папке не найдено анимационных клипов.", "OK");
    }

    void CollectTreeStates(AnimatorStateMachine sm)
    {
        foreach (var cs in sm.states)
            if (cs.state.motion is BlendTree) treeStates.Add(cs.state);
        foreach (var sub in sm.stateMachines)
            CollectTreeStates(sub.stateMachine);
    }

    static AnimationClip FindIdleInTree(BlendTree tree)
    {
        foreach (var ch in tree.children)
        {
            var clip = ch.motion as AnimationClip;
            if (clip != null && clip.name.ToLowerInvariant().Contains("idle")) return clip;
            var sub = ch.motion as BlendTree;
            if (sub != null)
            {
                var found = FindIdleInTree(sub);
                if (found != null) return found;
            }
        }
        return null;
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

    AnimationClip Pick(string gait, int dir)
    {
        string prefix = (preferPrefix ?? "").ToLowerInvariant();
        return pool
            .Where(c =>
            {
                string n = c.name.ToLowerInvariant();
                return n.Contains(gait) && DirectionOf(n) == dir && !Excluded.Any(x => n.Contains(x));
            })
            .OrderBy(c => c.name.ToLowerInvariant().StartsWith(prefix) ? 0 : 1)
            .ThenBy(c => c.name.Contains("01") ? 0 : 1)
            .ThenBy(c => c.name.Length)
            .ThenBy(c => c.name)
            .FirstOrDefault();
    }

    AnimationClip PickIdle()
    {
        string prefix = (preferPrefix ?? "").ToLowerInvariant();
        return pool
            .Where(c =>
            {
                string n = c.name.ToLowerInvariant();
                return n.Contains("idle") && !n.Contains("rootmotion") && !n.Contains("crouch");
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
        return Path.ChangeExtension(path, null) + "_BACKUP_8DIR.controller";
    }

    void ApplyChanges()
    {
        if (controller == null || treeStates.Count == 0) return;

        if (walk.All(c => c == null) && run.All(c => c == null))
        {
            EditorUtility.DisplayDialog("8-направленное движение", "Не выбран ни один клип ходьбы или бега.", "OK");
            return;
        }

        string path = AssetDatabase.GetAssetPath(controller);
        string backup = BackupPath(path);
        if (AssetDatabase.LoadAssetAtPath<Object>(backup) == null)
            AssetDatabase.CopyAsset(path, backup);

        EnsureParameter(paramX);
        EnsureParameter(paramY);

        var tree = new BlendTree
        {
            name = "Locomotion 8 Directions",
            blendType = BlendTreeType.FreeformDirectional2D,
            blendParameter = paramX,
            blendParameterY = paramY,
            useAutomaticThresholds = false
        };
        AssetDatabase.AddObjectToAsset(tree, controller);

        if (idle != null) tree.AddChild(idle, Vector2.zero);
        for (int i = 0; i < 8; i++)
        {
            if (walk[i] != null) tree.AddChild(walk[i], DirVec[i] * walkSpeed);
            if (run[i] != null) tree.AddChild(run[i], DirVec[i] * runSpeed);
        }

        var state = treeStates[Mathf.Clamp(treeStateIndex, 0, treeStates.Count - 1)];
        state.motion = tree;

        EditorUtility.SetDirty(tree);
        EditorUtility.SetDirty(state);
        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();

        EditorUtility.DisplayDialog("8-направленное движение",
            "Готово. Состояние \"" + state.name + "\" теперь использует 8 направлений.\n" +
            "Резервная копия: " + backup + "\n\n" +
            "Не забудьте добавить на персонажа компонент LocomotionDirectionDriver.", "OK");
    }

    void EnsureParameter(string name)
    {
        if (controller.parameters.Any(p => p.name == name)) return;
        controller.AddParameter(name, AnimatorControllerParameterType.Float);
    }

    void RestoreBackup()
    {
        string path = AssetDatabase.GetAssetPath(controller);
        string backup = BackupPath(path);
        if (AssetDatabase.LoadAssetAtPath<Object>(backup) == null)
        {
            EditorUtility.DisplayDialog("8-направленное движение", "Резервная копия не найдена: " + backup, "OK");
            return;
        }

        string root = Directory.GetParent(Application.dataPath).FullName;
        File.Copy(Path.Combine(root, backup), Path.Combine(root, path), true);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        scanned = false;
        EditorUtility.DisplayDialog("8-направленное движение", "Контроллер восстановлен из резервной копии.", "OK");
    }
}
