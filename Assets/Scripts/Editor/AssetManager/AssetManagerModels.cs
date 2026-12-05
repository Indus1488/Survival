using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Вкладка «Модели».
// Для каждого вида объектов (Деревья, Камни, Бочки, ваша «grass»...) моделей можно добавить двумя способами:
//   1) вручную: перетащить модель в поле или выделить в Project и нажать «Добавить выбранное»;
//   2) по имени: назвать файл модели точно так же, как указано в поле «Имя» (например Rock или Rock_1),
//      и нажать «Найти по имени и заменить». Если такой модели нет, будет красная ошибка.
// «Заменить» скрывает примитивы (шары, цилиндры) и ставит на их место модель подходящего размера.
// Скрипты на объектах (добыча ресурсов, лут) и коллайдеры сохраняются.
public partial class AssetManagerWindow
{
    enum FitMode { Height = 0, Largest = 1, None = 2 }

    static readonly string[] FitLabels =
    {
        "Подогнать по высоте",
        "Подогнать по наибольшему размеру",
        "Как есть (без подгонки)"
    };

    class ModelSlot
    {
        public string id;
        public string title;
        public string sceneName;          // ИМЯ: так называется объект в сцене и так должна называться модель
        public bool custom;               // «выбранные в сцене объекты»
        public bool removable;            // вид, добавленный вами
        public FitMode fit = FitMode.Largest;
        public float scaleMul = 1f;
        public float variation = 0.1f;    // случайный разброс размера (+-)
        public bool randomRotation = true;
        public List<GameObject> variants = new List<GameObject>();
        public int count;
    }

    List<ModelSlot> modelSlots;
    string newKindName = "";

    // ---------- Инициализация ----------

    void InitModels()
    {
        modelSlots = new List<ModelSlot>();
        AddModel("tree", "Деревья", "Tree", FitMode.Height, 0.15f, true);
        AddModel("rock", "Камни", "Rock", FitMode.Largest, 0.10f, true);
        AddModel("quarry", "Камни карьера", "QuarryStone", FitMode.Largest, 0.10f, true);
        AddModel("stump", "Пни", "Stump", FitMode.Height, 0.10f, true);
        AddModel("barrel", "Бочки", "Barrel", FitMode.Height, 0f, true);
        AddModel("container", "Морские контейнеры", "ShippingContainer", FitMode.Largest, 0f, false);
        AddModel("hay", "Стога сена", "Haystack", FitMode.Largest, 0.10f, true);
        AddModel("pallet", "Поддоны", "Pallet", FitMode.Largest, 0f, false);
        AddModel("loot", "Ящики с лутом", "Container_Loot", FitMode.Largest, 0f, false);

        // Виды, которые вы добавили сами
        string kinds = EditorPrefs.GetString("SurvivalAM.model.customKinds", "");
        if (!string.IsNullOrEmpty(kinds))
        {
            foreach (var name in kinds.Split('|'))
            {
                if (string.IsNullOrEmpty(name) || KindExists(name)) continue;
                var slot = AddModel("kind_" + name, name, name, FitMode.Largest, 0.1f, true);
                slot.removable = true;
            }
        }

        modelSlots.Add(new ModelSlot
        {
            id = "custom", title = "Выбранные мной объекты (любые)", sceneName = "", custom = true,
            fit = FitMode.Largest, variation = 0f, randomRotation = false
        });

        foreach (var m in modelSlots)
        {
            m.fit = (FitMode)EditorPrefs.GetInt(ModelKey(m, "fit"), (int)m.fit);
            m.scaleMul = EditorPrefs.GetFloat(ModelKey(m, "scale"), m.scaleMul);
            m.variation = EditorPrefs.GetFloat(ModelKey(m, "variation"), m.variation);
            m.randomRotation = EditorPrefs.GetBool(ModelKey(m, "rotate"), m.randomRotation);

            string joined = EditorPrefs.GetString(ModelKey(m, "variants"), "");
            if (string.IsNullOrEmpty(joined)) continue;
            foreach (var path in joined.Split('|'))
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (go != null) m.variants.Add(go);
            }
        }
    }

    ModelSlot AddModel(string id, string title, string sceneName, FitMode fit, float variation, bool rotate)
    {
        var slot = new ModelSlot
        {
            id = id, title = title, sceneName = sceneName, fit = fit, variation = variation, randomRotation = rotate
        };
        modelSlots.Add(slot);
        return slot;
    }

    bool KindExists(string name)
    {
        foreach (var m in modelSlots)
            if (!m.custom && string.Equals(m.sceneName, name, System.StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    void SaveCustomKinds()
    {
        var names = new List<string>();
        foreach (var m in modelSlots)
            if (m.removable) names.Add(m.sceneName);
        EditorPrefs.SetString("SurvivalAM.model.customKinds", string.Join("|", names));
    }

    static string ModelKey(ModelSlot m, string what) { return "SurvivalAM.model." + m.id + "." + what; }

    void SaveModel(ModelSlot m)
    {
        EditorPrefs.SetInt(ModelKey(m, "fit"), (int)m.fit);
        EditorPrefs.SetFloat(ModelKey(m, "scale"), m.scaleMul);
        EditorPrefs.SetFloat(ModelKey(m, "variation"), m.variation);
        EditorPrefs.SetBool(ModelKey(m, "rotate"), m.randomRotation);

        var paths = new List<string>();
        foreach (var v in m.variants)
            if (v != null) paths.Add(AssetDatabase.GetAssetPath(v));
        EditorPrefs.SetString(ModelKey(m, "variants"), string.Join("|", paths));
    }

    // ---------- Интерфейс ----------

    void DrawModelsTab()
    {
        EditorGUILayout.HelpBox(
            "Два способа добавить модель:\n" +
            "• Вручную: перетащите модель в поле «Добавить модель» нужного вида.\n" +
            "• По имени: назовите файл модели точно так, как указано в строке «Имя» (регистр не важен; можно Rock_1, Rock_2…), " +
            "и нажмите «Найти по имени и заменить». Если модели с таким именем нет, появится ошибка.\n" +
            "Нужного вида нет в списке (например, grass)? Добавьте его внизу страницы.",
            MessageType.Info);

        if (GUILayout.Button("Все виды: найти модели по именам и заменить", GUILayout.Height(28f))) FindByNameAndApplyAll();
        EditorGUILayout.Space();

        ModelSlot toRemove = null;
        foreach (var m in modelSlots)
            if (DrawModelSlot(m)) toRemove = m;

        if (toRemove != null)
        {
            RemoveKind(toRemove);
            GUIUtility.ExitGUI();
        }

        DrawAddKind();
    }

    void DrawAddKind()
    {
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("Добавить свой вид объектов", EditorStyles.boldLabel);
        EditorGUILayout.LabelField(
            "Впишите имя, которым названы объекты в сцене (и по которому будут искаться модели). Только латинские буквы, цифры и _.",
            EditorStyles.wordWrappedMiniLabel);
        EditorGUILayout.BeginHorizontal();
        newKindName = EditorGUILayout.TextField(newKindName);
        if (GUILayout.Button("Добавить вид", GUILayout.Width(110f))) AddKind();
        EditorGUILayout.EndHorizontal();
        EditorGUILayout.EndVertical();
    }

    static bool IsValidKindName(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        foreach (char c in name)
        {
            bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_';
            if (!ok) return false;
        }
        return true;
    }

    void AddKind()
    {
        string name = (newKindName ?? "").Trim();
        if (!IsValidKindName(name))
        {
            SetStatus("ОШИБКА: имя «" + name + "» не подходит. Используйте только латинские буквы, цифры и _ (например grass).", true);
            return;
        }
        if (KindExists(name))
        {
            SetStatus("ОШИБКА: вид с именем «" + name + "» уже есть в списке.", true);
            return;
        }

        // новый вид ставим перед строкой «Выбранные мной объекты»
        var slot = new ModelSlot
        {
            id = "kind_" + name, title = name, sceneName = name, removable = true,
            fit = FitMode.Largest, variation = 0.1f, randomRotation = true
        };
        modelSlots.Insert(modelSlots.Count - 1, slot);
        SaveCustomKinds();
        SaveModel(slot);
        newKindName = "";
        RecountAll();
        SetStatus("Вид «" + name + "» добавлен. Назовите модель «" + name + "» и нажмите «Найти по имени и заменить».");
    }

    void RemoveKind(ModelSlot m)
    {
        modelSlots.Remove(m);
        SaveCustomKinds();
        SetStatus("Вид «" + m.title + "» убран из списка (объекты в сцене не изменены).");
    }

    // Возвращает true, если нажали «Удалить вид»
    bool DrawModelSlot(ModelSlot m)
    {
        bool remove = false;
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField(m.title + "   (объектов: " + m.count + ")", EditorStyles.boldLabel);
        if (!m.custom)
            EditorGUILayout.LabelField("Имя (объекта и модели): " + m.sceneName, EditorStyles.miniLabel);

        // Превью добавленных моделей
        if (m.variants.Count == 0)
        {
            EditorGUILayout.LabelField("Модели не добавлены.", EditorStyles.miniLabel);
        }
        else
        {
            int removeIndex = -1;
            const int perRow = 6;
            for (int i = 0; i < m.variants.Count; i++)
            {
                if (i % perRow == 0)
                {
                    if (i > 0) EditorGUILayout.EndHorizontal();
                    EditorGUILayout.BeginHorizontal();
                }

                var go = m.variants[i];
                EditorGUILayout.BeginVertical(GUILayout.Width(64f));
                Rect r = GUILayoutUtility.GetRect(60f, 60f, GUILayout.Width(60f), GUILayout.Height(60f));
                if (go != null)
                {
                    Texture preview = AssetPreview.GetAssetPreview(go);
                    if (preview == null)
                    {
                        preview = AssetPreview.GetMiniThumbnail(go);
                        if (AssetPreview.IsLoadingAssetPreview(go.GetEntityId())) Repaint();
                    }
                    GUI.DrawTexture(r, preview, ScaleMode.ScaleToFit);
                    GUI.Label(r, new GUIContent("", go.name));
                    EditorGUILayout.LabelField(go.name, EditorStyles.miniLabel, GUILayout.Width(60f));
                }
                else
                {
                    EditorGUI.DrawRect(r, new Color(0.5f, 0.5f, 0.5f, 0.25f));
                }
                if (GUILayout.Button("убрать", EditorStyles.miniButton, GUILayout.Width(60f))) removeIndex = i;
                EditorGUILayout.EndVertical();
            }
            EditorGUILayout.EndHorizontal();

            if (removeIndex >= 0)
            {
                m.variants.RemoveAt(removeIndex);
                SaveModel(m);
            }
        }

        // Добавление моделей вручную
        var added = (GameObject)EditorGUILayout.ObjectField("Добавить модель", null, typeof(GameObject), false);
        if (added != null) AddVariant(m, added);

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Добавить выбранное в Project")) AddSelectedFromProject(m);
        using (new EditorGUI.DisabledScope(m.variants.Count == 0))
        {
            if (GUILayout.Button("Очистить", GUILayout.Width(70f))) { m.variants.Clear(); SaveModel(m); }
        }
        EditorGUILayout.EndHorizontal();

        // Настройки
        EditorGUI.BeginChangeCheck();
        m.fit = (FitMode)EditorGUILayout.Popup("Размер", (int)m.fit, FitLabels);
        m.scaleMul = EditorGUILayout.Slider("Множитель размера", m.scaleMul, 0.2f, 3f);
        m.variation = EditorGUILayout.Slider("Случайный разброс", m.variation, 0f, 0.5f);
        m.randomRotation = EditorGUILayout.Toggle("Случайный поворот", m.randomRotation);
        if (EditorGUI.EndChangeCheck()) SaveModel(m);

        // Кнопки действий
        EditorGUILayout.BeginHorizontal();
        using (new EditorGUI.DisabledScope(m.variants.Count == 0 || m.count == 0))
        {
            if (GUILayout.Button("Заменить", GUILayout.Height(24f))) ApplyModel(m);
        }
        if (!m.custom)
        {
            if (GUILayout.Button("Найти по имени и заменить", GUILayout.Height(24f))) FindByNameAndApply(m);
        }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.BeginHorizontal();
        using (new EditorGUI.DisabledScope(m.count == 0))
        {
            if (GUILayout.Button("Показать в сцене")) PingModelSlot(m);
            if (GUILayout.Button("Вернуть как было")) ResetModelSlot(m);
        }
        if (m.removable && GUILayout.Button("Удалить вид", GUILayout.Width(100f))) remove = true;
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.EndVertical();
        EditorGUILayout.Space(4f);
        return remove;
    }

    // ---------- Добавление моделей ----------

    void AddVariant(ModelSlot m, GameObject go)
    {
        if (go == null || !EditorUtility.IsPersistent(go)) return;
        if (PrefabUtility.GetPrefabAssetType(go) == PrefabAssetType.NotAPrefab) return;
        if (m.variants.Contains(go)) return;
        m.variants.Add(go);
        SaveModel(m);
    }

    void AddSelectedFromProject(ModelSlot m)
    {
        int before = m.variants.Count;
        foreach (var guid in Selection.assetGUIDs)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (AssetDatabase.IsValidFolder(path)) continue;   // папки не разворачиваем: добавляете только то, что выделили
            AddVariant(m, AssetDatabase.LoadAssetAtPath<GameObject>(path));
        }

        int added = m.variants.Count - before;
        if (added > 0) SetStatus("Добавлено моделей: " + added + " («" + m.title + "»).");
        else SetStatus("В Project не выбрано ни одной модели (FBX или префаб). Выделите файл модели и повторите.", true);
    }

    // ---------- Поиск по имени ----------

    // Имя модели подходит, если оно равно имени вида (регистр не важен) или это имя с номером: Rock_1, Rock 2
    static bool NameMatches(string assetName, string key)
    {
        if (string.Equals(assetName, key, System.StringComparison.OrdinalIgnoreCase)) return true;
        if (!assetName.StartsWith(key, System.StringComparison.OrdinalIgnoreCase)) return false;

        string rest = assetName.Substring(key.Length).TrimStart('_', '-', ' ');
        if (rest.Length == 0) return false;
        foreach (char c in rest)
            if (c < '0' || c > '9') return false;
        return true;
    }

    static List<GameObject> FindModelsByName(string key)
    {
        var result = new List<GameObject>();
        foreach (var guid in AssetDatabase.FindAssets(key + " t:GameObject"))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (go == null) continue;
            if (PrefabUtility.GetPrefabAssetType(go) == PrefabAssetType.NotAPrefab) continue;
            if (NameMatches(go.name, key) && !result.Contains(go)) result.Add(go);
        }
        return result;
    }

    // Возвращает: 1 = заменено, 0 = модель найдена, но объектов в сцене нет, -1 = модель с таким именем не найдена
    int FindByNameAndApplyCore(ModelSlot m)
    {
        var found = FindModelsByName(m.sceneName);
        if (found.Count == 0) return -1;

        m.variants.Clear();
        m.variants.AddRange(found);
        SaveModel(m);

        if (m.count == 0) return 0;
        ApplyModel(m);
        return 1;
    }

    void FindByNameAndApply(ModelSlot m)
    {
        int result = FindByNameAndApplyCore(m);
        if (result == -1)
        {
            SetStatus("ОШИБКА: в проекте нет модели с именем «" + m.sceneName + "». Переименуйте файл модели в «" +
                      m.sceneName + "» (допустимо " + m.sceneName + "_1, " + m.sceneName + "_2…) и повторите. " +
                      "Или перетащите модель в поле «Добавить модель» вручную.", true);
        }
        else if (result == 0)
        {
            SetStatus("Модель «" + m.sceneName + "» найдена и добавлена, но в сцене нет объектов с именем «" +
                      m.sceneName + "», заменять нечего.", true);
        }
    }

    void FindByNameAndApplyAll()
    {
        var replaced = new List<string>();
        var noScene = new List<string>();
        var missing = new List<string>();

        foreach (var m in modelSlots.ToArray())
        {
            if (m.custom) continue;
            int result = FindByNameAndApplyCore(m);
            if (result == 1) replaced.Add(m.sceneName);
            else if (result == 0) noScene.Add(m.sceneName);
            else missing.Add(m.sceneName);
        }

        string text = "Заменено: " + (replaced.Count > 0 ? string.Join(", ", replaced) : "ничего") + ".";
        if (noScene.Count > 0) text += " Модель есть, но объектов в сцене нет: " + string.Join(", ", noScene) + ".";
        if (missing.Count > 0) text += " Моделей с такими именами нет: " + string.Join(", ", missing) + ".";
        SetStatus(text, replaced.Count == 0 && noScene.Count == 0);
    }

    // ---------- Поиск объектов ----------

    List<Transform> FindModelTargets(ModelSlot m)
    {
        var result = new List<Transform>();

        if (m.custom)
        {
            foreach (var t in Selection.GetTransforms(SelectionMode.TopLevel | SelectionMode.Editable))
                if (t != null && !EditorUtility.IsPersistent(t) && !InReplacement(t, null)) result.Add(t);
            return result;
        }

        HashSet<Transform> allowed = onlySelected ? SelectedHierarchy() : null;
        var all = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include);
        foreach (var t in all)
        {
            if (!string.Equals(t.name, m.sceneName, System.StringComparison.Ordinal)) continue;
            if (EditorUtility.IsPersistent(t)) continue;
            if (InReplacement(t, null)) continue;
            if (allowed != null && !allowed.Contains(t)) continue;
            result.Add(t);
        }
        return result;
    }

    void RecountModels()
    {
        if (modelSlots == null) return;

        var counts = new Dictionary<string, int>();
        HashSet<Transform> allowed = onlySelected ? SelectedHierarchy() : null;
        var all = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include);
        foreach (var t in all)
        {
            if (EditorUtility.IsPersistent(t)) continue;
            if (allowed != null && !allowed.Contains(t)) continue;
            if (InReplacement(t, null)) continue;
            int c;
            counts.TryGetValue(t.name, out c);
            counts[t.name] = c + 1;
        }

        int selected = Selection.GetTransforms(SelectionMode.TopLevel | SelectionMode.Editable).Length;
        foreach (var m in modelSlots)
        {
            if (m.custom) { m.count = selected; continue; }
            int n;
            counts.TryGetValue(m.sceneName, out n);
            m.count = n;
        }
    }

    void PingModelSlot(ModelSlot m)
    {
        var targets = FindModelTargets(m);
        if (targets.Count == 0) return;
        Selection.activeTransform = targets[0];
        if (SceneView.lastActiveSceneView != null) SceneView.lastActiveSceneView.FrameSelected();
    }

    // ---------- Замена ----------

    static bool TryGetBounds(Transform root, bool skipReplacement, out Bounds bounds)
    {
        bounds = new Bounds(root.position, Vector3.zero);
        bool has = false;
        foreach (var r in root.GetComponentsInChildren<Renderer>(true))
        {
            if (!IsMesh(r)) continue;
            if (skipReplacement && InReplacement(r.transform, root)) continue;
            if (!has) { bounds = r.bounds; has = true; }
            else bounds.Encapsulate(r.bounds);
        }
        return has;
    }

    // Удаляет поставленную модель и снова показывает исходные примитивы
    static bool RemoveReplacement(Transform t)
    {
        Transform container = t.Find(ModelContainerName);
        if (container == null) return false;

        Undo.DestroyObjectImmediate(container.gameObject);
        foreach (var r in t.GetComponentsInChildren<Renderer>(true))
        {
            if (!IsMesh(r) || r.enabled) continue;
            Undo.RecordObject(r, "Show original");
            r.enabled = true;
        }
        return true;
    }

    void ApplyModel(ModelSlot m)
    {
        var variants = m.variants.FindAll(v => v != null);
        if (variants.Count == 0) { SetStatus("Сначала добавьте хотя бы одну модель.", true); return; }

        var targets = FindModelTargets(m);
        if (targets.Count == 0) { SetStatus("В сцене нет подходящих объектов для «" + m.title + "».", true); return; }

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Заменить модели: " + m.title);
        int group = Undo.GetCurrentGroup();

        int done = 0;
        foreach (var t in targets)
        {
            if (t == null) continue;

            RemoveReplacement(t);

            Bounds original;
            if (!TryGetBounds(t, true, out original)) continue;

            // Исходные рендереры запоминаем до создания контейнера, чтобы скрыть именно их
            var originals = new List<Renderer>();
            foreach (var r in t.GetComponentsInChildren<Renderer>(true))
                if (IsMesh(r)) originals.Add(r);

            var prefab = variants[Random.Range(0, variants.Count)];

            var container = new GameObject(ModelContainerName);
            Undo.RegisterCreatedObjectUndo(container, "Create model");
            var ct = container.transform;
            ct.SetParent(t, false);

            // Контейнер гасит масштаб родителя: у шара-камня масштаб неравномерный, а модель искажаться не должна
            Vector3 ls = t.lossyScale;
            Vector3 inv = new Vector3(
                1f / Mathf.Max(1e-4f, Mathf.Abs(ls.x)),
                1f / Mathf.Max(1e-4f, Mathf.Abs(ls.y)),
                1f / Mathf.Max(1e-4f, Mathf.Abs(ls.z)));
            ct.localPosition = Vector3.zero;
            ct.localRotation = Quaternion.identity;
            ct.localScale = inv;

            var instance = PrefabUtility.InstantiatePrefab(prefab, ct) as GameObject;
            if (instance == null)
            {
                Object.DestroyImmediate(container);
                continue;
            }

            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = m.randomRotation
                ? Quaternion.Euler(0f, Random.Range(0f, 360f), 0f)
                : Quaternion.identity;

            // Столкновения остаются от исходного объекта, лишние коллайдеры модели выключаем
            foreach (var c in instance.GetComponentsInChildren<Collider>(true)) c.enabled = false;

            Bounds native;
            if (!TryGetBounds(ct, false, out native))
            {
                Object.DestroyImmediate(container);
                continue;
            }

            float f = 1f;
            if (m.fit == FitMode.Height && native.size.y > 1e-4f)
            {
                f = original.size.y / native.size.y;
            }
            else if (m.fit == FitMode.Largest)
            {
                float nativeMax = Mathf.Max(native.size.x, Mathf.Max(native.size.y, native.size.z));
                float originalMax = Mathf.Max(original.size.x, Mathf.Max(original.size.y, original.size.z));
                if (nativeMax > 1e-4f) f = originalMax / nativeMax;
            }
            f *= m.scaleMul * (1f + Random.Range(-m.variation, m.variation));

            ct.localScale = new Vector3(inv.x * f, inv.y * f, inv.z * f);

            // Ставим модель на то же место: по центру исходного объекта, низом на тот же уровень
            Bounds placed;
            if (TryGetBounds(ct, false, out placed))
            {
                ct.position += new Vector3(
                    original.center.x - placed.center.x,
                    original.min.y - placed.min.y,
                    original.center.z - placed.center.z);
            }

            foreach (var r in originals)
            {
                Undo.RecordObject(r, "Hide original");
                r.enabled = false;
            }
            done++;
        }

        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        RecountAll();
        SetStatus("«" + m.title + "»: заменено объектов: " + done + ". Сохраните сцену (Ctrl+S).");
    }

    void ResetModelSlot(ModelSlot m)
    {
        int n = 0;
        foreach (var t in FindModelTargets(m))
            if (t != null && RemoveReplacement(t)) n++;

        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        RecountAll();
        SetStatus("«" + m.title + "»: возвращено как было на " + n + " объектах.");
    }
}
