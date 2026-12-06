// Assets/Scripts/Editor/UrpMaterialFixTool.cs
//
// Меню Survival -> Ассеты. Чинит фиолетовые (розовые) материалы после переноса ассета с Built-in на URP.
// Встроенный конвертер Unity понимает только Standard, а Legacy-шейдеры (Diffuse, Bumped, Transparent/Cutout,
// Nature/Tree...) и материалы с пропавшими шейдерами остаются фиолетовыми. Этот инструмент переводит их
// на Universal Render Pipeline/Lit, перенося текстуры, цвет, нормали, прозрачность и вырезы (заборы, листва).
//
// Какие материалы обрабатываются: те, что лежат в выделенных в Project папках.
// Если ничего не выделено, берётся Assets/Flooded_Grounds.
//
//   «Починить фиолетовые материалы (URP)»              : известные Legacy-шейдеры и материалы с пропавшим шейдером.
//   «... включая неизвестные шейдеры»                    : ещё и чужие шейдеры ассета и Legacy-частицы.
//   «Показать материалы с не-URP шейдерами»              : только список в Console, ничего не меняется.
//   «Пересохранить ассеты папки»                         : убирает предупреждение «Serialized files version 15 are deprecated».
//
// Изменения можно откатить через систему контроля версий (Git), поэтому перед запуском сделайте коммит.

using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class UrpMaterialFixTool
{
    const string DefaultFolder = "Assets/Flooded_Grounds";

    enum Kind { Ok, LegacyLit, Broken, Particle, Unknown, Skip }

    class Props
    {
        public readonly Dictionary<string, Texture> tex = new Dictionary<string, Texture>();
        public readonly Dictionary<string, Vector2> scale = new Dictionary<string, Vector2>();
        public readonly Dictionary<string, Vector2> offset = new Dictionary<string, Vector2>();
        public readonly Dictionary<string, float> floats = new Dictionary<string, float>();
        public readonly Dictionary<string, Color> colors = new Dictionary<string, Color>();

        public bool HasFloat(string n) { return floats.ContainsKey(n); }
        public float Float(string n, float def) { float v; return floats.TryGetValue(n, out v) ? v : def; }

        public Texture Tex(out string foundName, params string[] names)
        {
            foreach (var n in names)
            {
                Texture t;
                if (tex.TryGetValue(n, out t) && t != null) { foundName = n; return t; }
            }
            foundName = null;
            return null;
        }

        public bool TryColor(out Color c, params string[] names)
        {
            foreach (var n in names)
                if (colors.TryGetValue(n, out c)) return true;
            c = UnityEngine.Color.white;
            return false;
        }
    }

    // ================== МЕНЮ ==================
    [MenuItem("Survival/Ассеты/Починить фиолетовые материалы (URP)")]
    static void Fix() { Run(false, false); }

    [MenuItem("Survival/Ассеты/Починить фиолетовые материалы, включая неизвестные шейдеры")]
    static void FixAll() { Run(true, false); }

    [MenuItem("Survival/Ассеты/Показать материалы с не-URP шейдерами (без изменений)")]
    static void Report() { Run(true, true); }

    [MenuItem("Survival/Ассеты/Пересохранить ассеты папки (убрать предупреждения о старом формате)")]
    static void Reserialize()
    {
        string[] folders = GetFolders();
        if (folders == null) return;

        var paths = new List<string>();
        foreach (string filter in new[] { "t:Material", "t:Prefab", "t:Scene" })
        {
            foreach (string guid in AssetDatabase.FindAssets(filter, folders))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                if (!paths.Contains(p)) paths.Add(p);
            }
        }

        if (!EditorUtility.DisplayDialog("Пересохранение",
                "Будет пересохранено файлов: " + paths.Count + " (материалы, префабы, сцены в " + string.Join(", ", folders) + ").\n" +
                "Это может занять несколько минут. Сделайте коммит перед запуском.", "Пересохранить", "Отмена"))
            return;

        AssetDatabase.ForceReserializeAssets(paths);
        Debug.Log("[Survival] Пересохранено файлов: " + paths.Count);
    }

    // ================== ОСНОВНОЙ ПРОХОД ==================
    static string[] GetFolders()
    {
        var folders = new List<string>();
        foreach (string guid in Selection.assetGUIDs)
        {
            string p = AssetDatabase.GUIDToAssetPath(guid);
            if (AssetDatabase.IsValidFolder(p)) folders.Add(p);
        }

        if (folders.Count == 0)
        {
            if (!AssetDatabase.IsValidFolder(DefaultFolder))
            {
                EditorUtility.DisplayDialog("Материалы",
                    "Выделите в Project папку с ассетом (например Flooded_Grounds) и повторите.", "Ок");
                return null;
            }
            folders.Add(DefaultFolder);
        }
        return folders.ToArray();
    }

    static void Run(bool includeUnknown, bool dryRun)
    {
        string[] folders = GetFolders();
        if (folders == null) return;

        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        Shader particles = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (lit == null)
        {
            EditorUtility.DisplayDialog("Материалы",
                "Не найден шейдер Universal Render Pipeline/Lit. Проект должен быть на URP.", "Ок");
            return;
        }

        var log = new StringBuilder();
        var skipped = new List<string>();
        int ok = 0, fixedCount = 0, unknownLeft = 0;

        string[] guids = AssetDatabase.FindAssets("t:Material", folders);
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            if (!path.StartsWith("Assets/")) continue;

            EditorUtility.DisplayProgressBar("Материалы URP", path, i / (float)guids.Length);

            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) continue;

            string oldName = mat.shader != null ? mat.shader.name : "(шейдер пропал)";
            Kind kind = Classify(mat);

            if (kind == Kind.Ok) { ok++; continue; }
            if (kind == Kind.Skip) { skipped.Add(path + "  [" + oldName + "]"); continue; }
            if ((kind == Kind.Unknown || kind == Kind.Particle) && !includeUnknown)
            {
                unknownLeft++;
                skipped.Add(path + "  [" + oldName + "]");
                continue;
            }

            if (dryRun)
            {
                log.AppendLine(kind + ": " + path + "  [" + oldName + "]");
                fixedCount++;
                continue;
            }

            Undo.RecordObject(mat, "Починка материала URP");
            Props props = ReadProps(mat);
            int oldQueue = mat.renderQueue;

            if (kind == Kind.Particle && particles != null) ConvertParticle(mat, props, oldName, particles);
            else ConvertLit(mat, props, oldName, oldQueue, lit);

            EditorUtility.SetDirty(mat);
            log.AppendLine(path + "  [" + oldName + "]  ->  " + mat.shader.name);
            fixedCount++;
        }

        EditorUtility.ClearProgressBar();
        if (!dryRun) AssetDatabase.SaveAssets();

        string head = (dryRun ? "Найдено материалов с не-URP шейдерами: " : "Исправлено материалов: ") + fixedCount +
                      ". Уже в порядке: " + ok + ".";
        if (unknownLeft > 0)
            head += "\nНе тронуты материалы с неизвестными шейдерами: " + unknownLeft +
                    ". Если они остались фиолетовыми, запустите пункт «включая неизвестные шейдеры».";
        if (skipped.Count > 0) head += "\nПодробный список пропущенных смотрите в Console.";

        Debug.Log("[Survival] " + head + "\n" + log + (skipped.Count > 0 ? "\nПРОПУЩЕНО:\n" + string.Join("\n", skipped.ToArray()) : ""));
        EditorUtility.DisplayDialog("Материалы URP", head, "Ок");
    }

    // ================== КЛАССИФИКАЦИЯ ==================
    static bool StartsAny(string s, params string[] prefixes)
    {
        foreach (var p in prefixes)
            if (s.StartsWith(p, System.StringComparison.Ordinal)) return true;
        return false;
    }

    static Kind Classify(Material m)
    {
        Shader sh = m.shader;
        if (sh == null) return Kind.Broken;

        string n = sh.name;
        if (n == "Hidden/InternalErrorShader") return Kind.Broken;

        // Работают в URP как есть
        if (StartsAny(n, "Universal Render Pipeline/", "Shader Graphs/", "Sprites/", "UI/", "TextMeshPro/",
                      "Skybox/", "Hidden/", "GUI/", "Unlit/", "VFX/", "Particles/Standard"))
            return Kind.Ok;

        // Деревья SpeedTree и террейн: конвертируются отдельными средствами Unity
        if (StartsAny(n, "Nature/SpeedTree", "Nature/Terrain", "Nature/Tree Creator")) return Kind.Skip;

        // Legacy-частицы без lit-проходов в URP обычно рисуются, поэтому трогаем только по запросу
        if (n.Contains("Particles/") || n.Contains("Particle")) return Kind.Particle;

        // Точно lit-шейдеры Built-in, которых нет в URP
        if (n == "Standard" || n == "Standard (Specular setup)" ||
            StartsAny(n, "Legacy Shaders/", "Mobile/", "Nature/Tree", "Transparent/", "Diffuse", "Bumped", "Specular", "VertexLit"))
            return Kind.LegacyLit;

        // Шейдеры самого ассета или сторонних авторов
        return Kind.Unknown;
    }

    // ================== ЧТЕНИЕ СВОЙСТВ ==================
    // Читаем через SerializedObject: так работает и когда шейдер пропал
    static Props ReadProps(Material m)
    {
        var p = new Props();
        var so = new SerializedObject(m);
        SerializedProperty saved = so.FindProperty("m_SavedProperties");
        if (saved == null) return p;

        SerializedProperty texEnvs = saved.FindPropertyRelative("m_TexEnvs");
        if (texEnvs != null)
        {
            for (int i = 0; i < texEnvs.arraySize; i++)
            {
                SerializedProperty e = texEnvs.GetArrayElementAtIndex(i);
                string name = e.FindPropertyRelative("first").stringValue;
                SerializedProperty v = e.FindPropertyRelative("second");
                p.tex[name] = v.FindPropertyRelative("m_Texture").objectReferenceValue as Texture;
                p.scale[name] = v.FindPropertyRelative("m_Scale").vector2Value;
                p.offset[name] = v.FindPropertyRelative("m_Offset").vector2Value;
            }
        }

        SerializedProperty floats = saved.FindPropertyRelative("m_Floats");
        if (floats != null)
        {
            for (int i = 0; i < floats.arraySize; i++)
            {
                SerializedProperty e = floats.GetArrayElementAtIndex(i);
                p.floats[e.FindPropertyRelative("first").stringValue] = e.FindPropertyRelative("second").floatValue;
            }
        }

        SerializedProperty colors = saved.FindPropertyRelative("m_Colors");
        if (colors != null)
        {
            for (int i = 0; i < colors.arraySize; i++)
            {
                SerializedProperty e = colors.GetArrayElementAtIndex(i);
                p.colors[e.FindPropertyRelative("first").stringValue] = e.FindPropertyRelative("second").colorValue;
            }
        }
        return p;
    }

    // ================== КОНВЕРТАЦИЯ В LIT ==================
    static void ConvertLit(Material mat, Props p, string oldName, int oldQueue, Shader lit)
    {
        string ln = oldName.ToLowerInvariant();

        // 0 = непрозрачный, 1 = вырез (заборы, листва), 2 = прозрачный
        int mode = 0;
        if (p.HasFloat("_Mode"))
        {
            int md = Mathf.RoundToInt(p.Float("_Mode", 0f));
            mode = md == 0 ? 0 : (md == 1 ? 1 : 2);
        }
        else if (ln.Contains("cutout") || ln.Contains("alphatest") || ln.Contains("leaves") || ln.Contains("alpha test"))
        {
            mode = 1;
        }
        else if (ln.Contains("transparent") || ln.Contains("fade"))
        {
            mode = 2;
        }
        else if (oldQueue >= 3000) mode = 2;
        else if (oldQueue >= 2450) mode = 1;

        mat.shader = lit;

        // Основная текстура и цвет
        string foundName;
        Texture baseTex = p.Tex(out foundName, "_MainTex", "_BaseMap", "_BaseColorMap", "_Diffuse", "_DiffuseMap", "_Albedo", "_AlbedoMap", "_Tex");
        mat.SetTexture("_BaseMap", baseTex);
        if (foundName != null)
        {
            mat.SetTextureScale("_BaseMap", p.scale[foundName]);
            mat.SetTextureOffset("_BaseMap", p.offset[foundName]);
        }

        Color col;
        if (!p.TryColor(out col, "_Color", "_BaseColor", "_Tint", "_TintColor")) col = Color.white;
        col.a = mode == 0 ? 1f : col.a;
        mat.SetColor("_BaseColor", col);

        // Нормали
        string normName;
        Texture normal = p.Tex(out normName, "_BumpMap", "_NormalMap", "_Normal", "_NormalTex");
        if (normal != null)
        {
            EnsureNormalMap(normal);
            mat.SetTexture("_BumpMap", normal);
            mat.SetFloat("_BumpScale", p.Float("_BumpScale", 1f));
            mat.EnableKeyword("_NORMALMAP");
        }

        // Металл и гладкость
        bool standard = oldName == "Standard";
        string metName;
        Texture metal = standard ? p.Tex(out metName, "_MetallicGlossMap") : null;
        if (metal != null)
        {
            mat.SetTexture("_MetallicGlossMap", metal);
            mat.EnableKeyword("_METALLICSPECGLOSSMAP");
        }
        mat.SetFloat("_Metallic", standard ? p.Float("_Metallic", 0f) : 0f);

        float smooth = 0.2f;
        if (p.HasFloat("_Glossiness")) smooth = p.Float("_Glossiness", 0.2f);
        else if (p.HasFloat("_Shininess")) smooth = Mathf.Clamp(p.Float("_Shininess", 0.1f), 0.03f, 0.9f);
        mat.SetFloat("_Smoothness", smooth);

        // Occlusion
        string occName;
        Texture occ = p.Tex(out occName, "_OcclusionMap");
        if (occ != null)
        {
            mat.SetTexture("_OcclusionMap", occ);
            mat.SetFloat("_OcclusionStrength", p.Float("_OcclusionStrength", 1f));
            mat.EnableKeyword("_OCCLUSIONMAP");
        }

        // Свечение
        string emName;
        Texture emTex = p.Tex(out emName, "_EmissionMap");
        Color em;
        bool hasEmColor = p.TryColor(out em, "_EmissionColor");
        if (emTex != null || (hasEmColor && (em.r > 0.01f || em.g > 0.01f || em.b > 0.01f)))
        {
            mat.SetColor("_EmissionColor", hasEmColor ? em : Color.white);
            if (emTex != null) mat.SetTexture("_EmissionMap", emTex);
            mat.EnableKeyword("_EMISSION");
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
        }

        // Прозрачность
        if (mode == 1)
        {
            mat.SetFloat("_AlphaClip", 1f);
            mat.SetFloat("_Cutoff", p.Float("_Cutoff", 0.5f));
            mat.EnableKeyword("_ALPHATEST_ON");
            mat.SetFloat("_Cull", 0f);   // двусторонний: заборы и листва видны с обеих сторон
            mat.SetOverrideTag("RenderType", "TransparentCutout");
            mat.renderQueue = 2450;
        }
        else if (mode == 2)
        {
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_SrcBlend", 5f);          // SrcAlpha
            mat.SetFloat("_DstBlend", 10f);         // OneMinusSrcAlpha
            mat.SetFloat("_SrcBlendAlpha", 1f);
            mat.SetFloat("_DstBlendAlpha", 10f);
            mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = 3000;
        }
        else
        {
            mat.SetFloat("_Cull", p.Float("_Cull", 2f));
            mat.renderQueue = -1;
        }
    }

    // ================== КОНВЕРТАЦИЯ ЧАСТИЦ ==================
    static void ConvertParticle(Material mat, Props p, string oldName, Shader particles)
    {
        string ln = oldName.ToLowerInvariant();
        mat.shader = particles;

        string foundName;
        Texture t = p.Tex(out foundName, "_MainTex", "_BaseMap", "_Tex");
        mat.SetTexture("_BaseMap", t);
        if (foundName != null)
        {
            mat.SetTextureScale("_BaseMap", p.scale[foundName]);
            mat.SetTextureOffset("_BaseMap", p.offset[foundName]);
        }

        Color c;
        if (!p.TryColor(out c, "_TintColor", "_Color", "_BaseColor")) c = new Color(0.5f, 0.5f, 0.5f, 0.5f);
        mat.SetColor("_BaseColor", c);

        bool additive = ln.Contains("additive");
        mat.SetFloat("_Surface", 1f);
        mat.SetFloat("_Blend", additive ? 2f : 0f);
        mat.SetFloat("_SrcBlend", 5f);
        mat.SetFloat("_DstBlend", additive ? 1f : 10f);
        mat.SetFloat("_ZWrite", 0f);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.renderQueue = 3000;
    }

    // Нормали должны быть импортированы как Normal map, иначе освещение выглядит неправильно
    static void EnsureNormalMap(Texture t)
    {
        string path = AssetDatabase.GetAssetPath(t);
        if (string.IsNullOrEmpty(path)) return;

        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null || importer.textureType == TextureImporterType.NormalMap) return;

        importer.textureType = TextureImporterType.NormalMap;
        importer.SaveAndReimport();
    }
}
