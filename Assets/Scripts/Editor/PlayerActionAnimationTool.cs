// Assets/Scripts/Editor/PlayerActionAnimationTool.cs
//
// Окно «Survival -> Анимации -> Прыжок, добыча и подбор». Одним нажатием:
//
//  1) ЧИНИТ ПРЫЖОК. В контроллере JumpLand был Blend Tree, в котором лежал целый клип Jump01
//     вместе с ходьбой и бегом, а JumpStart проигрывал тот же Jump01 целиком: прыжок играл дважды и дёргался.
//     Инструмент ставит нормальные клипы Kevin Iglesias (Jump01 - Begin -> Fall01 (цикл) -> Jump01 - Land)
//     и пересобирает переходы между JumpStart, InAir и JumpLand. Параметры (Jump, Grounded, FreeFall)
//     по-прежнему выставляет PlayerMovement.
//
//  2) ДОБАВЛЯЕТ СЛОЙ "Actions" с маской верхней части тела (корпус, голова, руки) и тремя состояниями:
//     Empty, Mine (добыча киркой), Pickup (подбирание). Ноги продолжают играть ходьбу.
//     Состояниями управляет скрипт PlayerActionAnimator (CrossFade из кода), переходы не нужны.
//
//  3) Вешает PlayerActionAnimator на игрока, подставляет клипы и связывает его с PlayerInteractor.
//
// Перед изменением контроллер копируется в *_BACKUP_ACTIONS.controller (кнопка «Восстановить»).
// Инструмент можно запускать повторно: слой и состояния пересоздаются, дублей не будет.

using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

public class PlayerActionAnimationTool : EditorWindow
{
    const string LayerName = "Actions";
    const string SpeedParam = "ActionSpeed";

    // Имена файлов клипов (без расширения). Для добычи и подбора достаточно части имени.
    const string JumpBeginName = "HumanM@Jump01 - Begin";
    const string FallName = "HumanM@Fall01";
    const string JumpLandName = "HumanM@Jump01 - Land";
    const string MiningName = "A_Mining_PickAxe_2H_01_Loop_01";
    const string PickupName = "A_ItemPickup_fromIdle_RH_100cm";

    AnimatorController controller;
    PlayerMovement player;
    Animator animator;

    AnimationClip jumpBegin, fall, jumpLand, mining, pickup;

    bool fixJump = true;
    bool addActions = true;

    // Настройка прыжка
    float jumpStartExit = 0.8f;      // на какой доле клипа Begin переходим в падение
    float landEarlyExit = 0.3f;      // с какой доли Land можно перейти в движение, если игрок бежит
    float landExit = 0.85f;          // с какой доли Land переходим в движение, если игрок стоит

    Vector2 scroll;

    [MenuItem("Survival/Анимации/Прыжок, добыча и подбор")]
    static void Open()
    {
        GetWindow<PlayerActionAnimationTool>("Прыжок, добыча, подбор");
    }

    void OnEnable()
    {
        if (player == null) TakeFromScene();
        AutoFindClips(false);
    }

    void OnGUI()
    {
        EditorGUILayout.HelpBox(
            "1) Проверьте, что игрок и контроллер найдены (иначе выберите Capsule и нажмите «Взять с выбранного объекта»).\n" +
            "2) Проверьте клипы (пустые — не найдены, укажите вручную).\n" +
            "3) Нажмите «Применить». Резервная копия контроллера создаётся автоматически.", MessageType.Info);

        player = (PlayerMovement)EditorGUILayout.ObjectField("Игрок (PlayerMovement)", player, typeof(PlayerMovement), true);
        controller = (AnimatorController)EditorGUILayout.ObjectField("Animator Controller", controller, typeof(AnimatorController), false);

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Взять с выбранного объекта")) TakeFromSelection();
            if (GUILayout.Button("Найти в сцене")) TakeFromScene();
        }

        EditorGUILayout.Space();
        scroll = EditorGUILayout.BeginScrollView(scroll);

        fixJump = EditorGUILayout.ToggleLeft("Починить прыжок", fixJump);
        using (new EditorGUI.DisabledScope(!fixJump))
        {
            jumpBegin = ClipField("Начало прыжка", jumpBegin);
            fall = ClipField("Полёт / падение (цикл)", fall);
            jumpLand = ClipField("Приземление", jumpLand);
            jumpStartExit = EditorGUILayout.Slider("Начало → полёт (доля клипа)", jumpStartExit, 0.3f, 1f);
            landEarlyExit = EditorGUILayout.Slider("Приземление при беге (доля)", landEarlyExit, 0.05f, 1f);
            landExit = EditorGUILayout.Slider("Приземление на месте (доля)", landExit, 0.3f, 1f);
        }

        EditorGUILayout.Space();
        addActions = EditorGUILayout.ToggleLeft("Добавить добычу киркой и подбирание", addActions);
        using (new EditorGUI.DisabledScope(!addActions))
        {
            mining = ClipField("Добыча киркой", mining);
            pickup = ClipField("Подбирание", pickup);
        }

        EditorGUILayout.EndScrollView();

        if (GUILayout.Button("Найти клипы автоматически")) AutoFindClips(true);

        if (AllClips().Any(c => c != null && !c.isHumanMotion))
            EditorGUILayout.HelpBox("Некоторые клипы не Humanoid. Они не заработают на этой модели: в Import Settings " +
                                    "клипа (вкладка Rig) выберите Animation Type = Humanoid.", MessageType.Warning);

        if (animator != null && animator.avatar != null && !animator.avatar.isHuman)
            EditorGUILayout.HelpBox("У Animator персонажа не Humanoid-аватар, а клипы пака Humanoid. " +
                                    "В Import Settings модели (Rig) выберите Animation Type = Humanoid.", MessageType.Error);

        string problem = Validate();
        if (problem != null) EditorGUILayout.HelpBox(problem, MessageType.Error);

        using (new EditorGUI.DisabledScope(problem != null))
        {
            if (GUILayout.Button("Применить (с резервной копией контроллера)", GUILayout.Height(30)))
                Apply();
        }

        using (new EditorGUI.DisabledScope(controller == null))
        {
            if (GUILayout.Button("Восстановить контроллер из резервной копии"))
                RestoreBackup();
        }
    }

    AnimationClip ClipField(string label, AnimationClip clip)
    {
        var rect = EditorGUILayout.GetControlRect();
        var color = GUI.color;
        if (clip == null) GUI.color = new Color(1f, 0.6f, 0.6f);
        var result = (AnimationClip)EditorGUI.ObjectField(rect, label, clip, typeof(AnimationClip), false);
        GUI.color = color;
        return result;
    }

    AnimationClip[] AllClips()
    {
        return new[] { jumpBegin, fall, jumpLand, mining, pickup };
    }

    string Validate()
    {
        if (controller == null) return "Не выбран Animator Controller.";
        if (player == null) return "Не найден игрок (PlayerMovement).";
        if (!fixJump && !addActions) return "Включите хотя бы один пункт.";
        if (fixJump && (jumpBegin == null || fall == null || jumpLand == null))
            return "Не найдены клипы прыжка. Если папки Kevin Iglesias есть, а клипов нет: файлы .fbx могли не скачаться " +
                   "(Git LFS). Выполните git lfs pull и вернитесь в Unity.";
        if (addActions && (mining == null || pickup == null))
            return "Не найдены клипы добычи или подбора (VanillaLoopStudio). Если папка есть, а клипов нет: файлы .fbx " +
                   "могли не скачаться (Git LFS). Выполните git lfs pull и вернитесь в Unity.";
        return null;
    }

    // ================== ПОИСК ==================

    void TakeFromSelection()
    {
        var go = Selection.activeGameObject;
        if (go == null)
        {
            EditorUtility.DisplayDialog("Прыжок, добыча, подбор", "Выберите игрока (Capsule) в Hierarchy.", "OK");
            return;
        }

        var found = go.GetComponentInParent<PlayerMovement>();
        if (found == null) found = go.GetComponentInChildren<PlayerMovement>();
        if (found == null)
        {
            EditorUtility.DisplayDialog("Прыжок, добыча, подбор", "На выбранном объекте нет PlayerMovement.", "OK");
            return;
        }

        SetPlayer(found);
    }

    void TakeFromScene()
    {
        var found = UnityEngine.Object.FindFirstObjectByType<PlayerMovement>();
        if (found != null) SetPlayer(found);
    }

    void SetPlayer(PlayerMovement found)
    {
        player = found;
        animator = found.GetComponentInChildren<Animator>(true);
        controller = animator != null ? animator.runtimeAnimatorController as AnimatorController : null;
    }

    void AutoFindClips(bool overwrite)
    {
        jumpBegin = Pick(jumpBegin, JumpBeginName, true, overwrite);
        fall = Pick(fall, FallName, true, overwrite);
        jumpLand = Pick(jumpLand, JumpLandName, true, overwrite);
        mining = Pick(mining, MiningName, false, overwrite);
        pickup = Pick(pickup, PickupName, false, overwrite);
    }

    static AnimationClip Pick(AnimationClip current, string name, bool exact, bool overwrite)
    {
        if (current != null && !overwrite) return current;
        return FindClip(name, exact) ?? current;
    }

    static AnimationClip FindClip(string name, bool exactFileName)
    {
        // Перебираем пути напрямую: поиск AssetDatabase.FindAssets плохо переносит пробелы, дефис и "@" в именах
        foreach (string path in AssetDatabase.GetAllAssetPaths())
        {
            if (!path.StartsWith("Assets/", StringComparison.Ordinal)) continue;
            if (!path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase) &&
                !path.EndsWith(".anim", StringComparison.OrdinalIgnoreCase)) continue;

            string file = Path.GetFileNameWithoutExtension(path);
            if (exactFileName ? file != name : !file.Contains(name)) continue;
            if (file.Contains("[RM]")) continue;   // версии с root motion не нужны

            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                var clip = o as AnimationClip;
                if (clip != null && !clip.name.StartsWith("__preview__")) return clip;
            }
        }
        return null;
    }

    // ================== ПРИМЕНЕНИЕ ==================

    void Apply()
    {
        string path = AssetDatabase.GetAssetPath(controller);
        string backup = BackupPath(path);
        if (AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(backup) == null)
            AssetDatabase.CopyAsset(path, backup);

        try
        {
            Undo.RecordObject(controller, "Прыжок, добыча, подбор");

            EnsureParameters();
            if (fixJump) FixJump();
            if (addActions) BuildActionsLayer(path);

            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            EditorUtility.DisplayDialog("Прыжок, добыча, подбор",
                "Не удалось изменить контроллер: " + e.Message + "\n\nКонтроллер можно вернуть кнопкой «Восстановить».", "OK");
            return;
        }

        SetupPlayer();

        EditorUtility.DisplayDialog("Прыжок, добыча, подбор",
            "Готово.\n\n" +
            (fixJump ? "• Прыжок: Begin → Fall (цикл) → Land.\n" : "") +
            (addActions ? "• Слой Actions: добыча киркой и подбирание.\n• PlayerActionAnimator добавлен на игрока.\n" : "") +
            "\nРезервная копия контроллера: " + backup +
            "\n\nСохраните сцену (Ctrl+S) и запустите игру.", "OK");
    }

    void EnsureParameters()
    {
        AddParameterIfMissing("Jump", AnimatorControllerParameterType.Bool, 0f);
        AddParameterIfMissing("Grounded", AnimatorControllerParameterType.Bool, 0f);
        AddParameterIfMissing("FreeFall", AnimatorControllerParameterType.Bool, 0f);
        AddParameterIfMissing("MotionSpeed", AnimatorControllerParameterType.Float, 1f);
        if (addActions) AddParameterIfMissing(SpeedParam, AnimatorControllerParameterType.Float, 1f);
    }

    void AddParameterIfMissing(string name, AnimatorControllerParameterType type, float defaultFloat)
    {
        if (controller.parameters.Any(p => p.name == name)) return;

        controller.AddParameter(name, type);
        if (type != AnimatorControllerParameterType.Float) return;

        var list = controller.parameters;
        for (int i = 0; i < list.Length; i++)
            if (list[i].name == name) list[i].defaultFloat = defaultFloat;
        controller.parameters = list;
    }

    // ---------- прыжок ----------
    void FixJump()
    {
        var sm = controller.layers[0].stateMachine;
        var loco = sm.defaultState;
        if (loco == null)
            throw new InvalidOperationException("В базовом слое нет состояния по умолчанию (движение).");

        var jumpStart = GetOrAddState(sm, "JumpStart", new Vector3(200, 600, 0));
        var inAir = GetOrAddState(sm, "InAir", new Vector3(450, 600, 0));
        var land = GetOrAddState(sm, "JumpLand", new Vector3(450, 450, 0));

        // Старый JumpLand хранит Blend Tree внутри контроллера: убираем его, чтобы не копился мусор
        var oldTree = land.motion as BlendTree;

        jumpStart.motion = jumpBegin;
        inAir.motion = fall;
        land.motion = jumpLand;
        jumpStart.speed = 1f;
        inAir.speed = 1f;
        land.speed = 1f;
        jumpStart.speedParameterActive = false;
        inAir.speedParameterActive = false;
        land.speedParameterActive = false;

        if (oldTree != null && AssetDatabase.GetAssetPath(oldTree) == AssetDatabase.GetAssetPath(controller))
        {
            AssetDatabase.RemoveObjectFromAsset(oldTree);
            UnityEngine.Object.DestroyImmediate(oldTree, true);
        }

        ClearTransitions(jumpStart);
        ClearTransitions(inAir);
        ClearTransitions(land);

        // Из движения убираем только переходы в прыжковые состояния (остальные, например приседание, не трогаем)
        foreach (var t in loco.transitions)
        {
            var dst = t.destinationState;
            if (dst != null && (dst == jumpStart || dst == inAir || dst == land || dst.name == "Fly"))
                loco.RemoveTransition(t);
        }

        // Движение -> прыжок / падение с края
        Link(loco, jumpStart, 0.05f, false, 0f, Cond.If("Jump"));
        Link(loco, inAir, 0.15f, false, 0f, Cond.If("FreeFall"));

        // Начало прыжка: если успели приземлиться раньше, сразу в приземление; иначе в полёт
        Link(jumpStart, land, 0.05f, false, 0f, Cond.If("Grounded"));
        Link(jumpStart, inAir, 0.12f, true, jumpStartExit);

        // Полёт -> приземление
        Link(inAir, land, 0.05f, false, 0f, Cond.If("Grounded"));

        // Приземление: можно сразу прыгнуть снова, сорваться вниз или пойти дальше
        Link(land, jumpStart, 0.05f, false, 0f, Cond.If("Jump"));
        Link(land, inAir, 0.1f, false, 0f, Cond.If("FreeFall"));

        var early = Link(land, loco, 0.12f, true, landEarlyExit, Cond.Greater("MotionSpeed", 0.1f));
        early.interruptionSource = TransitionInterruptionSource.Source;
        var normal = Link(land, loco, 0.15f, true, landExit);
        normal.interruptionSource = TransitionInterruptionSource.Source;
    }

    static AnimatorState GetOrAddState(AnimatorStateMachine sm, string name, Vector3 position)
    {
        var existing = sm.states.Select(c => c.state).FirstOrDefault(s => s.name == name);
        return existing != null ? existing : sm.AddState(name, position);
    }

    static void ClearTransitions(AnimatorState state)
    {
        foreach (var t in state.transitions) state.RemoveTransition(t);
    }

    struct Cond
    {
        public AnimatorConditionMode mode;
        public float threshold;
        public string parameter;

        public static Cond If(string p) { return new Cond { mode = AnimatorConditionMode.If, parameter = p }; }
        public static Cond Greater(string p, float v) { return new Cond { mode = AnimatorConditionMode.Greater, parameter = p, threshold = v }; }
    }

    static AnimatorStateTransition Link(AnimatorState from, AnimatorState to, float duration, bool hasExitTime, float exitTime, params Cond[] conditions)
    {
        var t = from.AddTransition(to);
        t.hasExitTime = hasExitTime;
        t.exitTime = exitTime;
        t.hasFixedDuration = true;
        t.duration = duration;
        t.offset = 0f;
        t.canTransitionToSelf = false;
        foreach (var c in conditions) t.AddCondition(c.mode, c.threshold, c.parameter);
        return t;
    }

    // ---------- слой действий ----------
    void BuildActionsLayer(string controllerPath)
    {
        var mask = GetOrCreateMask(Path.GetDirectoryName(controllerPath).Replace('\\', '/') + "/UpperBodyActions.mask");

        int index = Array.FindIndex(controller.layers, l => l.name == LayerName);
        if (index < 0)
        {
            controller.AddLayer(LayerName);
            index = controller.layers.Length - 1;
        }

        var layers = controller.layers;
        layers[index].defaultWeight = 1f;
        layers[index].blendingMode = AnimatorLayerBlendingMode.Override;
        layers[index].avatarMask = mask;
        layers[index].iKPass = false;
        controller.layers = layers;

        var sm = controller.layers[index].stateMachine;

        foreach (var child in sm.states.ToArray())
            sm.RemoveState(child.state);

        var empty = AddActionState(sm, "Empty", null, new Vector3(300, 0, 0));
        var mine = AddActionState(sm, "Mine", mining, new Vector3(300, 100, 0));
        var pick = AddActionState(sm, "Pickup", pickup, new Vector3(300, 200, 0));
        sm.defaultState = empty;

        mine.speedParameterActive = true;
        mine.speedParameter = SpeedParam;
        pick.speedParameterActive = true;
        pick.speedParameter = SpeedParam;
    }

    static AnimatorState AddActionState(AnimatorStateMachine sm, string name, AnimationClip clip, Vector3 position)
    {
        var state = sm.AddState(name, position);
        state.motion = clip;
        // Без Write Defaults слой не затирает позу нижнего слоя на костях, которые клип не анимирует
        state.writeDefaultValues = false;
        return state;
    }

    static AvatarMask GetOrCreateMask(string path)
    {
        var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(path);
        bool isNew = mask == null;
        if (isNew) mask = new AvatarMask();

        foreach (AvatarMaskBodyPart part in Enum.GetValues(typeof(AvatarMaskBodyPart)))
        {
            if (part == AvatarMaskBodyPart.LastBodyPart) continue;

            bool active = part == AvatarMaskBodyPart.Body ||
                          part == AvatarMaskBodyPart.Head ||
                          part == AvatarMaskBodyPart.LeftArm ||
                          part == AvatarMaskBodyPart.RightArm ||
                          part == AvatarMaskBodyPart.LeftFingers ||
                          part == AvatarMaskBodyPart.RightFingers ||
                          part == AvatarMaskBodyPart.LeftHandIK ||
                          part == AvatarMaskBodyPart.RightHandIK;
            mask.SetHumanoidBodyPartActive(part, active);
        }

        if (isNew) AssetDatabase.CreateAsset(mask, path);
        else EditorUtility.SetDirty(mask);
        return mask;
    }

    // ---------- игрок ----------
    void SetupPlayer()
    {
        var go = player.gameObject;

        var actions = go.GetComponent<PlayerActionAnimator>();
        if (actions == null) actions = Undo.AddComponent<PlayerActionAnimator>(go);

        if (addActions)
        {
            Undo.RecordObject(actions, "PlayerActionAnimator");
            actions.miningClip = mining;
            actions.pickupClip = pickup;
            EditorUtility.SetDirty(actions);
            PrefabUtility.RecordPrefabInstancePropertyModifications(actions);

            var interactor = go.GetComponent<PlayerInteractor>();
            if (interactor != null)
            {
                Undo.RecordObject(interactor, "PlayerInteractor");
                interactor.actionAnimator = actions;
                EditorUtility.SetDirty(interactor);
                PrefabUtility.RecordPrefabInstancePropertyModifications(interactor);
            }
            else
            {
                Debug.LogWarning("[PlayerActionAnimationTool] На игроке нет PlayerInteractor: добыча и подбор не будут " +
                                 "запускать анимацию.", go);
            }
        }

        EditorSceneManager.MarkSceneDirty(go.scene);
    }

    // ================== ОТКАТ ==================
    static string BackupPath(string controllerPath)
    {
        return Path.ChangeExtension(controllerPath, null) + "_BACKUP_ACTIONS.controller";
    }

    void RestoreBackup()
    {
        string path = AssetDatabase.GetAssetPath(controller);
        string backup = BackupPath(path);
        if (AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(backup) == null)
        {
            EditorUtility.DisplayDialog("Прыжок, добыча, подбор", "Резервная копия не найдена: " + backup, "OK");
            return;
        }

        string root = Directory.GetParent(Application.dataPath).FullName;
        File.Copy(Path.Combine(root, backup), Path.Combine(root, path), true);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);

        EditorUtility.DisplayDialog("Прыжок, добыча, подбор", "Контроллер восстановлен из резервной копии.", "OK");
    }
}
