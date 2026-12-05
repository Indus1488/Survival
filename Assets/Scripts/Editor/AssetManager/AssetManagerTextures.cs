using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Вкладка «Текстуры».
// У каждой поверхности (Земля, Дорога, Ржавый металл...) четыре поля: Цвет, Нормали, Шероховатость, AO.
// Вы сами перетаскиваете в них текстуры из Project, и они сразу накладываются на все такие объекты в сцене.
// Ничего не подбирается автоматически из папок.
// Текстура повторяется (тайлится) по размеру объекта, а не растягивается.
public partial class AssetManagerWindow
{
    const string MaterialsOut = "Assets/Materials/PBR";
    const string OriginalMaterials = "Assets/Generated/Materials/";

    class TexSlot
    {
        public string id;
        public string title;
        public string[] sources;     // исходные материалы генератора (Loc_...)
        public float meters;         // сколько метров покрывает одна плитка текстуры
        public float metallic;
        public bool custom;          // «выбранные в сцене объекты»
        public Texture2D albedo, normal, roughness, ao;
        public int count;
    }

    List<TexSlot> texSlots;
    bool applyInstantly = true;

    // ---------- Инициализация ----------

    void InitTextures()
    {
        texSlots = new List<TexSlot>();
        AddTex("ground", "Земля / трава", 3f, 0f, "Loc_Ground");
        AddTex("fields", "Поля (зелёное и сухое)", 2f, 0f, "Loc_FieldGreen", "Loc_FieldDry");
        AddTex("road", "Дорога", 3f, 0f, "Loc_Road");
        AddTex("path", "Тропы", 2f, 0f, "Loc_Path");
        AddTex("rock", "Камни", 2f, 0f, "Loc_Rock");
        AddTex("wood", "Дерево (доски, коричневые дома)", 1.5f, 0f, "Loc_Wood", "Loc_HouseBrown");
        AddTex("metal", "Ржавый металл", 1.5f, 0.7f, "Loc_RustMetal");
        AddTex("wall", "Стены (бетон, штукатурка)", 2f, 0f, "Loc_Wall", "Loc_HouseBeige");
        AddTex("floor", "Полы", 2f, 0f, "Loc_Floor");
        AddTex("roof", "Крыши", 1.5f, 0f, "Loc_Roof");
        texSlots.Add(new TexSlot { id = "custom", title = "Выбранные мной объекты (любые)", meters = 2f, custom = true, sources = new string[0] });

        applyInstantly = EditorPrefs.GetBool("SurvivalAM.applyInstantly", true);

        foreach (var s in texSlots)
        {
            s.meters = EditorPrefs.GetFloat(TexKey(s, "meters"), s.meters);
            s.metallic = EditorPrefs.GetFloat(TexKey(s, "metallic"), s.metallic);
            s.albedo = LoadTex(EditorPrefs.GetString(TexKey(s, "albedo"), ""));
            s.normal = LoadTex(EditorPrefs.GetString(TexKey(s, "normal"), ""));
            s.roughness = LoadTex(EditorPrefs.GetString(TexKey(s, "rough"), ""));
            s.ao = LoadTex(EditorPrefs.GetString(TexKey(s, "ao"), ""));
        }
    }

    void AddTex(string id, string title, float meters, float metallic, params string[] sources)
    {
        texSlots.Add(new TexSlot { id = id, title = title, meters = meters, metallic = metallic, sources = sources });
    }

    static string TexKey(TexSlot s, string what) { return "SurvivalAM.tex." + s.id + "." + what; }

    static string PathOf(Texture2D t) { return t != null ? AssetDatabase.GetAssetPath(t) : ""; }

    void SaveTex(TexSlot s)
    {
        EditorPrefs.SetFloat(TexKey(s, "meters"), s.meters);
        EditorPrefs.SetFloat(TexKey(s, "metallic"), s.metallic);
        EditorPrefs.SetString(TexKey(s, "albedo"), PathOf(s.albedo));
        EditorPrefs.SetString(TexKey(s, "normal"), PathOf(s.normal));
        EditorPrefs.SetString(TexKey(s, "rough"), PathOf(s.roughness));
        EditorPrefs.SetString(TexKey(s, "ao"), PathOf(s.ao));
    }

    static Texture2D LoadTex(string path)
    {
        return string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    // ---------- Распознавание карты по имени файла (только для поля «перетащите сразу все карты») ----------

    static string FileLower(string path) { return Path.GetFileName(path).ToLowerInvariant(); }

    static bool IsAlbedo(string path)
    {
        string n = FileLower(path);
        return n.Contains("_diff") || n.Contains("_color") || n.Contains("_albedo") ||
               n.Contains("basecolor") || n.Contains("_col.");
    }

    static bool IsNormalGL(string path)
    {
        string n = FileLower(path);
        return n.Contains("_nor_gl") || n.Contains("normalgl");
    }

    static bool IsNormalAny(string path)
    {
        string n = FileLower(path);
        if (n.Contains("_dx") || n.Contains("normaldx")) return false;
        return n.Contains("_nor") || n.Contains("_normal");
    }

    static bool IsRough(string path) { return FileLower(path).Contains("_rough"); }

    static bool IsAo(string path)
    {
        string n = FileLower(path);
        return n.Contains("_ao.") || n.Contains("_ao_") || n.Contains("ambientocclusion");
    }

    // ---------- Интерфейс ----------

    void DrawTexturesTab()
    {
        EditorGUILayout.HelpBox(
            "Перетаскивайте текстуры из окна Project в поля нужной поверхности. Обязательна только карта «Цвет». " +
            "Можно перетащить сразу все карты в серую полосу под полями: они разложатся по полям по названию файла.\n" +
            "Текстура повторяется по размеру объекта, а не растягивается. Крупность задаёт «Метров на плитку».",
            MessageType.Info);

        EditorGUI.BeginChangeCheck();
        applyInstantly = EditorGUILayout.ToggleLeft("Применять сразу, как только перетащил текстуру", applyInstantly);
        if (EditorGUI.EndChangeCheck()) EditorPrefs.SetBool("SurvivalAM.applyInstantly", applyInstantly);

        EditorGUILayout.Space();
        foreach (var s in texSlots) DrawTexSlot(s);

        EditorGUILayout.Space();
        if (GUILayout.Button("Применить все заполненные поверхности", GUILayout.Height(30f))) ApplyAllTextures();
    }

    Texture2D MapField(string label, Texture2D current)
    {
        EditorGUILayout.BeginVertical(GUILayout.Width(74f));
        EditorGUILayout.LabelField(label, EditorStyles.miniLabel, GUILayout.Width(74f));
        var result = (Texture2D)EditorGUILayout.ObjectField(GUIContent.none, current, typeof(Texture2D), false,
            GUILayout.Width(70f), GUILayout.Height(70f));
        EditorGUILayout.EndVertical();
        return result;
    }

    void DrawTexSlot(TexSlot s)
    {
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField(s.title + "   (объектов: " + s.count + ")", EditorStyles.boldLabel);

        bool mapsChanged = false;

        EditorGUI.BeginChangeCheck();
        EditorGUILayout.BeginHorizontal();
        s.albedo = MapField("Цвет *", s.albedo);
        s.normal = MapField("Нормали", s.normal);
        s.roughness = MapField("Шерох.", s.roughness);
        s.ao = MapField("AO", s.ao);
        EditorGUILayout.EndHorizontal();
        if (EditorGUI.EndChangeCheck()) mapsChanged = true;

        // Полоса для перетаскивания сразу всех карт
        Rect drop = GUILayoutUtility.GetRect(0f, 22f, GUILayout.ExpandWidth(true));
        EditorGUI.DrawRect(drop, new Color(0.5f, 0.5f, 0.5f, 0.2f));
        GUI.Label(drop, "Перетащите сюда сразу все карты (Diffuse, Normal, Rough, AO)", EditorStyles.centeredGreyMiniLabel);
        if (HandleMultiDrop(drop, s)) mapsChanged = true;

        EditorGUI.BeginChangeCheck();
        EditorGUILayout.BeginHorizontal();
        EditorGUIUtility.labelWidth = 110f;
        s.meters = Mathf.Max(0.1f, EditorGUILayout.FloatField(new GUIContent("Метров на плитку",
            "Сколько метров покрывает одна копия текстуры. Больше число: текстура крупнее."), s.meters));
        EditorGUIUtility.labelWidth = 90f;
        s.metallic = EditorGUILayout.Slider("Металличность", s.metallic, 0f, 1f);
        EditorGUIUtility.labelWidth = 0f;
        EditorGUILayout.EndHorizontal();
        bool settingsChanged = EditorGUI.EndChangeCheck();

        if (mapsChanged || settingsChanged) SaveTex(s);

        EditorGUILayout.BeginHorizontal();
        using (new EditorGUI.DisabledScope(s.albedo == null || s.count == 0))
        {
            if (GUILayout.Button("Применить")) ApplyTexSlot(s, false);
        }
        using (new EditorGUI.DisabledScope(s.count == 0))
        {
            if (GUILayout.Button("Показать в сцене")) PingTexSlot(s);
        }
        using (new EditorGUI.DisabledScope(s.custom || s.count == 0))
        {
            if (GUILayout.Button("Вернуть как было")) ResetTexSlot(s);
        }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.EndVertical();

        // Автоприменение после перетаскивания (после отрисовки блока, чтобы не ломать раскладку)
        if (mapsChanged && applyInstantly)
        {
            if (s.albedo != null) ApplyTexSlot(s, false);
            else SetStatus("«" + s.title + "»: не хватает карты «Цвет» (первое поле).", true);
        }
    }

    // Приём сразу нескольких перетащенных текстур: раскладываем по полям по названию файла
    bool HandleMultiDrop(Rect zone, TexSlot s)
    {
        Event e = Event.current;
        if (e.type != EventType.DragUpdated && e.type != EventType.DragPerform) return false;
        if (!zone.Contains(e.mousePosition)) return false;

        DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
        if (e.type != EventType.DragPerform) return false;

        DragAndDrop.AcceptDrag();
        e.Use();

        var unknown = new List<string>();
        bool any = false;
        foreach (var obj in DragAndDrop.objectReferences)
        {
            var tex = obj as Texture2D;
            if (tex == null) continue;

            string path = AssetDatabase.GetAssetPath(tex);
            if (IsAlbedo(path)) { s.albedo = tex; any = true; }
            else if (IsNormalGL(path)) { s.normal = tex; any = true; }
            else if (IsRough(path)) { s.roughness = tex; any = true; }
            else if (IsAo(path)) { s.ao = tex; any = true; }
            else if (IsNormalAny(path)) { if (s.normal == null) s.normal = tex; any = true; }
            else unknown.Add(tex.name);
        }

        if (unknown.Count > 0)
            SetStatus("Не удалось определить тип карты по названию: " + string.Join(", ", unknown) +
                      ". Перетащите их в нужные поля вручную.", true);
        return any;
    }

    // ---------- Поиск объектов ----------

    List<Renderer> TexSceneRenderers()
    {
        if (onlySelected) return SelectedRenderers();

        var result = new List<Renderer>();
        var all = UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include);
        foreach (var r in all)
        {
            if (!IsMesh(r)) continue;
            if (EditorUtility.IsPersistent(r)) continue;
            if (!r.gameObject.scene.IsValid()) continue;
            result.Add(r);
        }
        return result;
    }

    // Индекс исходного материала в слоте: по имени Loc_... или по имени нашего PBR-материала. -1: не подходит
    static int SourceIndex(TexSlot s, string matName)
    {
        string prefix = "PBR_" + s.id + "_";
        if (matName.StartsWith(prefix))
        {
            string rest = matName.Substring(prefix.Length);
            int us = rest.IndexOf('_');
            int k;
            if (us > 0 && int.TryParse(rest.Substring(0, us), out k)) return k;
            return 0;
        }
        for (int i = 0; i < s.sources.Length; i++)
            if (matName == s.sources[i]) return i;
        return -1;
    }

    static bool UsesSlot(TexSlot s, Renderer r)
    {
        foreach (var m in r.sharedMaterials)
            if (m != null && SourceIndex(s, m.name) >= 0) return true;
        return false;
    }

    List<Renderer> FindTexTargets(TexSlot s)
    {
        if (s.custom) return SelectedRenderers();
        var result = new List<Renderer>();
        foreach (var r in TexSceneRenderers())
            if (UsesSlot(s, r)) result.Add(r);
        return result;
    }

    void RecountTextures()
    {
        if (texSlots == null) return;
        foreach (var s in texSlots) s.count = 0;

        foreach (var r in TexSceneRenderers())
        {
            var mats = r.sharedMaterials;
            foreach (var s in texSlots)
            {
                if (s.custom) continue;
                foreach (var m in mats)
                {
                    if (m != null && SourceIndex(s, m.name) >= 0) { s.count++; break; }
                }
            }
        }

        int selected = SelectedRenderers().Count;
        foreach (var s in texSlots)
            if (s.custom) s.count = selected;
    }

    void PingTexSlot(TexSlot s)
    {
        var targets = FindTexTargets(s);
        if (targets.Count == 0) return;
        Selection.activeGameObject = targets[0].gameObject;
        if (SceneView.lastActiveSceneView != null) SceneView.lastActiveSceneView.FrameSelected();
    }

    // ---------- Применение ----------

    void ApplyAllTextures()
    {
        int slotsDone = 0;
        var report = new System.Text.StringBuilder();
        foreach (var s in texSlots)
        {
            if (s.custom || s.albedo == null) continue;
            int n = ApplyTexSlot(s, true);
            if (n > 0) { slotsDone++; report.Append(s.title).Append(": ").Append(n).Append("; "); }
        }
        if (slotsDone == 0)
            SetStatus("Нечего применять: перетащите карту «Цвет» хотя бы в одну поверхность.", true);
        else
            SetStatus("Готово. " + report + "Сохраните сцену (Ctrl+S).");
    }

    int ApplyTexSlot(TexSlot s, bool quiet)
    {
        if (s.albedo == null)
        {
            if (!quiet) SetStatus("«" + s.title + "»: не хватает карты «Цвет» (первое поле).", true);
            return 0;
        }

        var targets = FindTexTargets(s);
        if (targets.Count == 0)
        {
            if (!quiet) SetStatus("В сцене нет подходящих объектов для «" + s.title + "».", true);
            return 0;
        }

        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null)
        {
            SetStatus("Не найден шейдер Universal Render Pipeline/Lit. Проект должен быть на URP.", true);
            return 0;
        }

        EnsureFolder(MaterialsOut);

        SetupTexImporter(s.albedo, false);
        SetupTexImporter(s.normal, true);
        SetupTexImporter(s.roughness, false, true);
        SetupTexImporter(s.ao, false, true);

        Texture2D mask = BuildMask(s);

        var cache = new Dictionary<string, Material>();
        int changedCount = 0;

        foreach (var r in targets)
        {
            var mats = r.sharedMaterials;
            if (mats.Length == 0) continue;

            Vector2 tiling = TilingFor(r, s);
            string key = FormatNum(tiling.x) + "x" + FormatNum(tiling.y);
            bool changed = false;

            for (int i = 0; i < mats.Length; i++)
            {
                int k = s.custom ? 0 : (mats[i] != null ? SourceIndex(s, mats[i].name) : -1);
                if (k < 0) continue;

                string cacheKey = k + "|" + key;
                Material m;
                if (!cache.TryGetValue(cacheKey, out m))
                {
                    m = CreateOrUpdateTexMaterial(shader, s, k, key, mask, tiling);
                    cache[cacheKey] = m;
                }
                mats[i] = m;
                changed = true;
            }

            if (changed)
            {
                Undo.RecordObject(r, "Apply PBR material");
                r.sharedMaterials = mats;
                EditorUtility.SetDirty(r);
                changedCount++;
            }
        }

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        RecountAll();

        if (!quiet)
            SetStatus("«" + s.title + "»: текстура применена к " + changedCount + " объектам. Сохраните сцену (Ctrl+S).");
        return changedCount;
    }

    void ResetTexSlot(TexSlot s)
    {
        if (s.custom) return;

        int n = 0;
        foreach (var r in FindTexTargets(s))
        {
            var mats = r.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null) continue;
                int k = SourceIndex(s, mats[i].name);
                if (k < 0 || k >= s.sources.Length) continue;
                if (mats[i].name == s.sources[k]) continue;

                var original = AssetDatabase.LoadAssetAtPath<Material>(OriginalMaterials + s.sources[k] + ".mat");
                if (original == null) continue;
                mats[i] = original;
                changed = true;
            }
            if (changed)
            {
                Undo.RecordObject(r, "Reset material");
                r.sharedMaterials = mats;
                EditorUtility.SetDirty(r);
                n++;
            }
        }

        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        RecountAll();
        SetStatus("«" + s.title + "»: возвращено как было на " + n + " объектах.");
    }

    string TexBaseName(TexSlot s)
    {
        if (!s.custom) return "PBR_" + s.id;
        return "Custom_" + Sanitize(s.albedo != null ? s.albedo.name : "Texture");
    }

    Material CreateOrUpdateTexMaterial(Shader shader, TexSlot s, int sourceIndex, string tilingKey, Texture2D mask, Vector2 tiling)
    {
        string name = TexBaseName(s) + "_" + sourceIndex + "_t" + tilingKey;
        string path = MaterialsOut + "/" + name + ".mat";

        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.shader = shader;

        mat.SetColor("_BaseColor", Color.white);
        mat.SetTexture("_BaseMap", s.albedo);
        mat.SetTextureScale("_BaseMap", tiling);
        mat.SetTextureOffset("_BaseMap", Vector2.zero);

        if (s.normal != null)
        {
            mat.SetTexture("_BumpMap", s.normal);
            mat.SetFloat("_BumpScale", 1f);
            mat.EnableKeyword("_NORMALMAP");
        }
        else
        {
            mat.SetTexture("_BumpMap", null);
            mat.DisableKeyword("_NORMALMAP");
        }

        if (mask != null)
        {
            // R = металличность, A = гладкость (из карты шероховатости)
            mat.SetTexture("_MetallicGlossMap", mask);
            mat.SetFloat("_SmoothnessTextureChannel", 0f);
            mat.SetFloat("_Smoothness", 1f);
            mat.SetFloat("_Metallic", 1f);
            mat.EnableKeyword("_METALLICSPECGLOSSMAP");
        }
        else
        {
            mat.SetTexture("_MetallicGlossMap", null);
            mat.DisableKeyword("_METALLICSPECGLOSSMAP");
            mat.SetFloat("_Metallic", s.metallic);
            mat.SetFloat("_Smoothness", 0.2f);
        }

        if (s.ao != null)
        {
            mat.SetTexture("_OcclusionMap", s.ao);
            mat.SetFloat("_OcclusionStrength", 1f);
            mat.EnableKeyword("_OCCLUSIONMAP");
        }
        else
        {
            mat.SetTexture("_OcclusionMap", null);
            mat.DisableKeyword("_OCCLUSIONMAP");
        }

        EditorUtility.SetDirty(mat);
        return mat;
    }

    // URP хранит гладкость в альфа-канале карты металличности:
    // из карты шероховатости (Rough) собираем такую карту, A = 1 - Rough.
    Texture2D BuildMask(TexSlot s)
    {
        if (s.roughness == null) return null;

        string roughPath = AssetDatabase.GetAssetPath(s.roughness);
        string dir = Path.GetDirectoryName(roughPath).Replace('\\', '/');
        string outPath = dir + "/" + TexBaseName(s) + "_URP_Mask.png";

        int w = s.roughness.width, h = s.roughness.height;
        var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
        Graphics.Blit(s.roughness, rt);

        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        var tmp = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
        tmp.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tmp.Apply();
        RenderTexture.active = prev;
        RenderTexture.ReleaseTemporary(rt);

        var pixels = tmp.GetPixels32();
        byte metal = (byte)Mathf.RoundToInt(Mathf.Clamp01(s.metallic) * 255f);
        for (int i = 0; i < pixels.Length; i++)
            pixels[i] = new Color32(metal, 0, 0, (byte)(255 - pixels[i].r));
        tmp.SetPixels32(pixels);
        tmp.Apply();

        File.WriteAllBytes(outPath, tmp.EncodeToPNG());
        DestroyImmediate(tmp);

        AssetDatabase.ImportAsset(outPath, ImportAssetOptions.ForceUpdate);
        var importer = AssetImporter.GetAtPath(outPath) as TextureImporter;
        if (importer != null)
        {
            importer.sRGBTexture = false;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = false;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(outPath);
    }

    // Сколько раз текстура повторится по размеру объекта (плитка = «метров на плитку»)
    Vector2 TilingFor(Renderer r, TexSlot s)
    {
        Vector3 size = r.bounds.size;
        float[] d = { size.x, size.y, size.z };
        Array.Sort(d);
        float m = Mathf.Max(0.1f, s.meters);
        return new Vector2(SnapTiling(d[2] / m), SnapTiling(d[1] / m));
    }

    // Округляем, чтобы не плодить сотни почти одинаковых материалов
    static float SnapTiling(float v)
    {
        v = Mathf.Max(0.5f, v);
        return v < 8f ? Mathf.Round(v * 2f) / 2f : Mathf.Round(v / 2f) * 2f;
    }

    static string FormatNum(float v) { return v.ToString("0.##", CultureInfo.InvariantCulture); }

    // Карты должны повторяться (Repeat), нормали быть Normal Map, остальные карты без sRGB
    static void SetupTexImporter(Texture2D tex, bool isNormal, bool linearData = false)
    {
        if (tex == null) return;
        var importer = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(tex)) as TextureImporter;
        if (importer == null) return;

        bool changed = false;
        if (importer.wrapMode != TextureWrapMode.Repeat) { importer.wrapMode = TextureWrapMode.Repeat; changed = true; }
        if (importer.anisoLevel < 8) { importer.anisoLevel = 8; changed = true; }
        if (isNormal && importer.textureType != TextureImporterType.NormalMap)
        {
            importer.textureType = TextureImporterType.NormalMap;
            changed = true;
        }
        if (linearData && importer.sRGBTexture) { importer.sRGBTexture = false; changed = true; }
        if (changed) importer.SaveAndReimport();
    }
}
