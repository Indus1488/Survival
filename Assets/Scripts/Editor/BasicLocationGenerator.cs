// Положите этот файл в Assets/Scripts/Editor/BasicLocationGenerator.cs (заменяет старый)
// После компиляции в меню Unity: Survival -> Генератор базовой локации
//
// Строит заготовку большой локации из встроенных примитивов Unity (blockout):
// земля, главная дорога, съезды к местам, 11 «мест» (руины, лагерь, заправка, деревня, ферма,
// вышка, озеро, карьер, лесопилка, склад, радиомачта), разбитые машины вдоль дороги,
// деревья, камни, мусор, тренировочные манекены, свет, туман, спаун и невидимые стены.
// Это временная геометрия для проверки масштаба и механик, а не финальное оформление.
//
// Каждое место можно включить или выключить в окне. Все места масштабируются вместе
// с размером площадки. Деревья, камни, брёвна и манекены НЕ помечаются Static,
// потому что они падают или уменьшаются (статическое объединение мешей это ломает).

using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

public class BasicLocationGenerator : EditorWindow
{
    const string RootName = "BasicLocation";
    const string MaterialsFolder = "Assets/Generated/Materials";

    // ---------- Список мест: ключ, название для окна ----------
    static readonly string[] PlaceKeys =
        { "ruin", "camp", "gas", "village", "farm", "tower", "lake", "quarry", "lumber", "warehouse", "radio" };
    static readonly string[] PlaceTitles =
        { "Руины здания", "Заброшенный лагерь", "Заправка", "Деревня", "Ферма", "Сторожевая вышка",
          "Озеро с причалом", "Карьер и шахта", "Лесопилка", "Склад", "Радиомачта" };

    class Poi
    {
        public string key, title;
        public Vector3 pos;
        public float radius;
    }

    // ---------- Настройки в окне ----------
    int seed = 12345;
    float size = 260f;
    int treeCount = 600;
    int rockCount = 120;
    int debrisCount = 120;
    bool addFog = true;
    bool addBoundary = true;
    bool moveCamera = true;
    bool addResourceNodes = true;
    bool addDummies = true;
    bool addWrecks = true;
    bool[] placeOn = { true, true, true, true, true, true, true, true, true, true, true };
    bool showPlaces = true;
    Vector2 scroll;

    // ---------- Внутреннее состояние генерации ----------
    System.Random rng;
    float half;
    List<Vector4> keepouts;          // x, z, радиус (зоны, где не растут деревья и камни)
    List<Vector4> paths;             // x1, z1, x2, z2 (съезды с дороги к местам)
    List<Poi> pois;
    Vector3 spawnPos;

    ItemData itemWood, itemStone;

    Material matGround, matRoad, matPath, matWall, matFloor, matWood, matMetal,
             matRock, matTrunk, matLeafA, matLeafB, matDark, matRoof, matHouseA, matHouseB,
             matHay, matField, matField2, matWater, matBlue, matRed;

    [MenuItem("Survival/Мир/Генератор базовой локации")]
    static void Open()
    {
        var window = GetWindow<BasicLocationGenerator>("Локация");
        window.minSize = new Vector2(360, 460);
        window.Show();
    }

    // ================== ОКНО ==================
    void OnGUI()
    {
        scroll = EditorGUILayout.BeginScrollView(scroll);

        EditorGUILayout.LabelField("Локация (заготовка из примитивов)", EditorStyles.boldLabel);
        EditorGUILayout.Space();

        seed = EditorGUILayout.IntField("Seed (вариант генерации)", seed);
        size = EditorGUILayout.Slider("Размер площадки, м", size, 200f, 600f);
        treeCount = EditorGUILayout.IntSlider("Деревья", treeCount, 0, 2000);
        rockCount = EditorGUILayout.IntSlider("Камни", rockCount, 0, 500);
        debrisCount = EditorGUILayout.IntSlider("Мусор и обломки", debrisCount, 0, 400);
        addFog = EditorGUILayout.Toggle("Включить туман", addFog);
        addBoundary = EditorGUILayout.Toggle("Невидимые стены по краям", addBoundary);
        moveCamera = EditorGUILayout.Toggle("Поставить Main Camera на спаун", moveCamera);
        addResourceNodes = EditorGUILayout.Toggle("Деревья и камни можно добывать", addResourceNodes);
        addDummies = EditorGUILayout.Toggle("Манекены для проверки боя", addDummies);
        addWrecks = EditorGUILayout.Toggle("Разбитые машины вдоль дороги", addWrecks);

        EditorGUILayout.Space();
        showPlaces = EditorGUILayout.Foldout(showPlaces, "Места (что строить)", true);
        if (showPlaces)
        {
            EditorGUI.indentLevel++;
            for (int i = 0; i < PlaceKeys.Length; i++)
                placeOn[i] = EditorGUILayout.ToggleLeft(PlaceTitles[i], placeOn[i]);
            EditorGUI.indentLevel--;
        }

        EditorGUILayout.Space();
        if (GUILayout.Button("Создать / пересоздать локацию", GUILayout.Height(32)))
            Generate();
        if (GUILayout.Button("Удалить локацию"))
            RemoveLocation(true);

        EditorGUILayout.Space();
        EditorGUILayout.HelpBox(
            "Повторное нажатие заменяет прежнюю локацию. Другой Seed даёт другую расстановку. " +
            "Действие можно отменить через Ctrl+Z. После генерации в Console выводится список мест " +
            "с координатами. Чем больше площадка, тем дальше места друг от друга.", MessageType.Info);

        EditorGUILayout.EndScrollView();
    }

    bool PlaceEnabled(string key)
    {
        int i = System.Array.IndexOf(PlaceKeys, key);
        return i >= 0 && placeOn[i];
    }

    // ================== ГЕНЕРАЦИЯ ==================
    void Generate()
    {
        rng = new System.Random(seed);
        half = size / 2f;

        RemoveLocation(false);
        CreateMaterials();

        itemWood = addResourceNodes ? SurvivalEditorTools.GetOrCreateItem("wood", "Дерево", 100) : null;
        itemStone = addResourceNodes ? SurvivalEditorTools.GetOrCreateItem("stone", "Камень", 100) : null;

        var rootGo = new GameObject(RootName);
        Transform root = rootGo.transform;

        float spawnZ = -half + 8f;
        spawnPos = new Vector3(RoadX(spawnZ) + 7f, 0.1f, spawnZ);

        keepouts = new List<Vector4> { new Vector4(spawnPos.x, spawnPos.z, 6f, 0f) };
        paths = new List<Vector4>();
        pois = new List<Poi>();
        PlanPlaces();

        BuildGround(Group(root, "Ground"));
        BuildRoad(Group(root, "Road"));
        Transform pathsGroup = Group(root, "Paths");
        foreach (var p in paths)
            BuildPath(pathsGroup, new Vector2(p.x, p.y), new Vector2(p.z, p.w));

        Transform places = Group(root, "Places");
        foreach (var poi in pois) BuildPlace(places, poi);

        if (addWrecks) BuildRoadWrecks(Group(root, "RoadWrecks"));
        if (addDummies) BuildDummies(Group(root, "TrainingDummies"));
        BuildTrees(Group(root, "Trees"));
        BuildRocks(Group(root, "Rocks"));
        BuildDebris(Group(root, "Debris"));
        if (addBoundary) BuildBoundary(Group(root, "Boundary"));
        BuildSpawn(root);
        SetupEnvironment(root);

        // Статичная геометрия ускоряет отрисовку. Объекты, которые двигаются или падают, пропускаем.
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
        {
            if (t.GetComponentInParent<ResourceNode>() != null) continue;
            if (t.GetComponentInParent<Damageable>() != null) continue;
            t.gameObject.isStatic = true;
        }

        if (moveCamera && Camera.main != null)
        {
            Transform cam = Camera.main.transform;
            Undo.RecordObject(cam, "Move camera to spawn");
            cam.position = spawnPos + Vector3.up * 1.7f;
            cam.rotation = Quaternion.Euler(5f, 0f, 0f);
        }

        Undo.RegisterCreatedObjectUndo(rootGo, "Create location");
        Selection.activeGameObject = rootGo;
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();

        if (SceneView.lastActiveSceneView != null)
            SceneView.lastActiveSceneView.FrameSelected();

        var report = new System.Text.StringBuilder();
        report.AppendLine("[BasicLocationGenerator] Локация создана (" + size + " x " + size + " м). Места:");
        report.AppendLine("  Спаун: x=" + spawnPos.x.ToString("0") + " z=" + spawnPos.z.ToString("0"));
        foreach (var poi in pois)
            report.AppendLine("  " + poi.title + ": x=" + poi.pos.x.ToString("0") + " z=" + poi.pos.z.ToString("0"));
        report.Append("Не забудьте сохранить сцену (Ctrl+S).");
        Debug.Log(report.ToString());
    }

    void RemoveLocation(bool report)
    {
        foreach (var go in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            if (go.name == RootName)
            {
                Undo.DestroyObjectImmediate(go);
                if (report) Debug.Log("[BasicLocationGenerator] Локация удалена.");
                return;
            }
        }
        if (report) Debug.Log("[BasicLocationGenerator] В сцене нет объекта " + RootName + ".");
    }

    // ================== ПЛАНИРОВАНИЕ МЕСТ ==================
    // Позиции заданы долями размера площадки, поэтому всё масштабируется вместе с ней.
    void PlanPlaces()
    {
        AddPoi("ruin",      -0.23f,  0.12f, 14f, 12f);
        AddPoi("camp",       0.22f, -0.07f, 8f,  3f);
        AddPoi("village",   -0.30f, -0.25f, 22f, 4f);
        AddPoi("farm",       0.27f,  0.27f, 26f, 8f);
        AddPoi("tower",     -0.16f,  0.40f, 9f,  5f);
        AddPoi("lake",       0.32f, -0.34f, 20f, 19f);
        AddPoi("quarry",    -0.34f,  0.32f, 18f, 6f);
        AddPoi("lumber",     0.12f,  0.10f, 11f, 5f);
        AddPoi("warehouse", -0.15f, -0.05f, 16f, 12f);
        AddPoi("radio",      0.40f,  0.05f, 9f,  6f);

        // Заправка стоит прямо у дороги
        if (PlaceEnabled("gas"))
        {
            float z = -0.22f * size;
            AddPoi("gas", 0f, 0f, 14f, 6f, new Vector3(RoadX(z) + 16f, 0f, z));
        }
    }

    void AddPoi(string key, float fx, float fz, float radius, float stopShort, Vector3? exact = null)
    {
        if (!PlaceEnabled(key)) return;

        int idx = System.Array.IndexOf(PlaceKeys, key);
        var poi = new Poi
        {
            key = key,
            title = PlaceTitles[idx],
            pos = exact ?? new Vector3(fx * size, 0f, fz * size),
            radius = radius
        };
        pois.Add(poi);
        keepouts.Add(new Vector4(poi.pos.x, poi.pos.z, radius, 0f));

        // Съезд от ближайшей точки дороги к месту
        Vector2 from = new Vector2(RoadX(poi.pos.z), poi.pos.z);
        Vector2 to = new Vector2(poi.pos.x, poi.pos.z);
        Vector2 dir = to - from;
        float len = dir.magnitude;
        if (len > stopShort + 3f)
        {
            dir /= len;
            Vector2 end = to - dir * stopShort;
            paths.Add(new Vector4(from.x, from.y, end.x, end.y));
        }
    }

    void BuildPlace(Transform parent, Poi poi)
    {
        switch (poi.key)
        {
            case "ruin":      BuildRuin(parent, poi.pos); break;
            case "camp":      BuildCamp(parent, poi.pos); break;
            case "gas":       BuildGasStation(parent, poi.pos); break;
            case "village":   BuildVillage(parent, poi.pos, poi.radius); break;
            case "farm":      BuildFarm(parent, poi.pos); break;
            case "tower":     BuildWatchtower(parent, poi.pos); break;
            case "lake":      BuildLake(parent, poi.pos, poi.radius); break;
            case "quarry":    BuildQuarry(parent, poi.pos); break;
            case "lumber":    BuildLumberCamp(parent, poi.pos); break;
            case "warehouse": BuildWarehouse(parent, poi.pos); break;
            case "radio":     BuildRadioMast(parent, poi.pos); break;
        }
    }

    // ================== ЗЕМЛЯ, ДОРОГА, СЪЕЗДЫ ==================
    void BuildGround(Transform parent)
    {
        // Верхняя грань земли находится на высоте y = 0
        Prim(PrimitiveType.Cube, "GroundPlate", parent,
             new Vector3(0f, -0.5f, 0f), new Vector3(size, 1f, size), matGround);
    }

    // Центральная линия дороги: плавно виляет вдоль оси Z
    float RoadX(float z)
    {
        return Mathf.Sin(z * 0.03f) * 10f;
    }

    void BuildRoad(Transform parent)
    {
        const float segLen = 8f;
        for (float z = -half + segLen * 0.5f; z < half; z += segLen)
        {
            float slope = Mathf.Cos(z * 0.03f) * 0.3f;
            float yaw = Mathf.Atan(slope) * Mathf.Rad2Deg;
            Prim(PrimitiveType.Cube, "RoadSegment", parent,
                 new Vector3(RoadX(z), 0.03f, z), new Vector3(4.5f, 0.06f, segLen + 1.2f),
                 matRoad, Quaternion.Euler(0f, yaw, 0f), false);
        }
    }

    // Грунтовая дорожка между двумя точками
    void BuildPath(Transform parent, Vector2 a, Vector2 b)
    {
        Vector2 d = b - a;
        float len = d.magnitude;
        if (len < 1f) return;
        Vector2 dir = d / len;
        float yaw = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;

        int n = Mathf.CeilToInt(len / 6f);
        float seg = len / n;
        for (int i = 0; i < n; i++)
        {
            Vector2 c = a + dir * (seg * (i + 0.5f));
            Prim(PrimitiveType.Cube, "PathSegment", parent,
                 new Vector3(c.x, 0.02f, c.y), new Vector3(2.8f, 0.04f, seg + 0.5f),
                 matPath, Quaternion.Euler(0f, yaw, 0f), false);
        }
    }

    // Разбитые машины вдоль дороги
    void BuildRoadWrecks(Transform parent)
    {
        Material[] bodies = { matMetal, matBlue, matRed, matWall };
        for (float z = -half + 45f; z < half - 30f; z += Rand(50f, 75f))
        {
            float side = Rand(0f, 1f) < 0.5f ? -1f : 1f;
            float x = RoadX(z) + side * Rand(3.6f, 5f);
            if (InsideAnyPoi(x, z, 1f)) continue;

            float yaw = (Rand(0f, 1f) < 0.5f ? 0f : 180f) + Rand(-35f, 35f);
            BuildCar(parent, new Vector3(x, 0f, z), yaw, bodies[rng.Next(bodies.Length)]);
        }
    }

    // ================== ОБЩИЕ ПОСТРОЙКИ ==================
    // Дом/здание: пол, четыре стены, дверной проём на передней стене (локальная сторона -Z),
    // двускатная или плоская крыша. Контейнер с лутом внутри — по желанию.
    Transform BuildBuilding(Transform parent, string name, Vector3 pos, float yaw,
                            float w, float d, float h, bool gable,
                            Material wallMat, Material roofMat, float doorW = 1.4f, bool loot = false)
    {
        Transform g = Group(parent, name);
        g.localPosition = pos;
        g.localRotation = Quaternion.Euler(0f, yaw, 0f);

        const float t = 0.3f;
        const float doorH = 2.2f;

        Prim(PrimitiveType.Cube, "Floor", g, new Vector3(0f, 0.1f, 0f), new Vector3(w, 0.2f, d), matFloor);

        // Задняя стена
        Prim(PrimitiveType.Cube, "Wall_Back", g,
             new Vector3(0f, 0.2f + h / 2f, d / 2f - t / 2f), new Vector3(w, h, t), wallMat);
        // Боковые стены
        Prim(PrimitiveType.Cube, "Wall_Left", g,
             new Vector3(-w / 2f + t / 2f, 0.2f + h / 2f, 0f), new Vector3(t, h, d - 2f * t), wallMat);
        Prim(PrimitiveType.Cube, "Wall_Right", g,
             new Vector3(w / 2f - t / 2f, 0.2f + h / 2f, 0f), new Vector3(t, h, d - 2f * t), wallMat);

        // Передняя стена с дверным проёмом
        float segW = (w - doorW) / 2f;
        float frontZ = -d / 2f + t / 2f;
        Prim(PrimitiveType.Cube, "Wall_FrontL", g,
             new Vector3(-(doorW / 2f + segW / 2f), 0.2f + h / 2f, frontZ), new Vector3(segW, h, t), wallMat);
        Prim(PrimitiveType.Cube, "Wall_FrontR", g,
             new Vector3((doorW / 2f + segW / 2f), 0.2f + h / 2f, frontZ), new Vector3(segW, h, t), wallMat);
        if (h > doorH + 0.4f)
        {
            float lintelH = h - doorH;
            Prim(PrimitiveType.Cube, "Lintel", g,
                 new Vector3(0f, 0.2f + doorH + lintelH / 2f, frontZ), new Vector3(doorW, lintelH, t), wallMat);
        }

        // Крыша
        if (gable)
        {
            float a = 24f * Mathf.Deg2Rad;
            float overhang = 0.35f;
            float run = w / 2f + overhang;
            float slabLen = run / Mathf.Cos(a);
            float ridge = (w / 2f) * Mathf.Tan(a);
            float cy = 0.2f + h + (ridge - overhang * Mathf.Tan(a)) / 2f + 0.1f;
            float cx = w / 4f + overhang / 2f;

            Prim(PrimitiveType.Cube, "RoofLeft", g, new Vector3(-cx, cy, 0f),
                 new Vector3(slabLen, 0.18f, d + 0.6f), roofMat, Quaternion.Euler(0f, 0f, a * Mathf.Rad2Deg), false);
            Prim(PrimitiveType.Cube, "RoofRight", g, new Vector3(cx, cy, 0f),
                 new Vector3(slabLen, 0.18f, d + 0.6f), roofMat, Quaternion.Euler(0f, 0f, -a * Mathf.Rad2Deg), false);
        }
        else
        {
            Prim(PrimitiveType.Cube, "Roof", g, new Vector3(0f, 0.2f + h + 0.12f, 0f),
                 new Vector3(w + 0.4f, 0.25f, d + 0.4f), roofMat);
        }

        if (loot)
        {
            Prim(PrimitiveType.Cube, "Container_Loot", g,
                 new Vector3(w / 2f - 1.2f, 0.7f, d / 2f - 1.0f), new Vector3(1.1f, 1f, 0.8f),
                 matWood, Quaternion.Euler(0f, Rand(-20f, 20f), 0f));
        }
        return g;
    }

    // Простая машина (разбитая)
    void BuildCar(Transform parent, Vector3 pos, float yaw, Material body)
    {
        Transform g = Group(parent, "Wreck_Car");
        g.localPosition = pos;
        g.localRotation = Quaternion.Euler(Rand(-2f, 2f), yaw, Rand(-3f, 3f));

        Prim(PrimitiveType.Cube, "Body", g, new Vector3(0f, 0.65f, 0f), new Vector3(1.9f, 0.7f, 4.2f), body);
        Prim(PrimitiveType.Cube, "Cabin", g, new Vector3(0f, 1.2f, -0.2f), new Vector3(1.7f, 0.6f, 2.2f), matDark);

        float[] xs = { -0.95f, 0.95f };
        float[] zs = { -1.4f, 1.4f };
        foreach (float x in xs)
            foreach (float z in zs)
                Prim(PrimitiveType.Cylinder, "Wheel", g, new Vector3(x, 0.35f, z), new Vector3(0.7f, 0.12f, 0.7f),
                     matDark, Quaternion.Euler(0f, 0f, 90f), false);
    }

    // ================== РУИНЫ ==================
    void BuildRuin(Transform parent, Vector3 center)
    {
        Transform g = Group(parent, "Ruin_Building");
        g.localPosition = center;

        const float w = 14f, d = 10f, h = 4f, t = 0.5f, seg = 2f;

        Prim(PrimitiveType.Cube, "Floor", g, new Vector3(0f, 0.1f, 0f), new Vector3(w, 0.2f, d), matFloor);

        // 4 стены из секций; часть секций разрушена или отсутствует, в передней стене есть проём
        for (int side = 0; side < 4; side++)
        {
            bool alongX = side < 2;
            float len = alongX ? w : d;
            int n = Mathf.RoundToInt(len / seg);

            for (int i = 0; i < n; i++)
            {
                float u = -len / 2f + seg * (i + 0.5f);

                bool isDoor = side == 0 && Mathf.Abs(u) < 1.1f;
                if (isDoor) continue;
                if (Rand(0f, 1f) < 0.12f) continue;                       // дыра в стене

                float hh = Rand(0f, 1f) < 0.3f ? Rand(1f, 3f) : h;        // обломанная секция
                Vector3 pos, scale;
                if (alongX)
                {
                    pos = new Vector3(u, 0.2f + hh / 2f, side == 0 ? -d / 2f : d / 2f);
                    scale = new Vector3(seg * 0.98f, hh, t);
                }
                else
                {
                    pos = new Vector3(side == 2 ? -w / 2f : w / 2f, 0.2f + hh / 2f, u);
                    scale = new Vector3(t, hh, seg * 0.98f);
                }
                Prim(PrimitiveType.Cube, "Wall", g, pos, scale, matWall);
            }
        }

        // Обломки крыши
        Prim(PrimitiveType.Cube, "RoofSlab", g, new Vector3(-3f, 4.3f, -1f), new Vector3(6f, 0.2f, 4.5f),
             matFloor, Quaternion.Euler(0f, 10f, 6f));
        Prim(PrimitiveType.Cube, "RoofSlab", g, new Vector3(3.5f, 1.6f, 2f), new Vector3(4f, 0.2f, 3f),
             matFloor, Quaternion.Euler(8f, -20f, 18f));

        // Заготовка контейнера с лутом внутри
        Prim(PrimitiveType.Cube, "Container_Loot", g, new Vector3(-4f, 0.7f, 2.5f), new Vector3(1.2f, 1f, 0.8f),
             matWood, Quaternion.Euler(0f, 15f, 0f));

        // Упавшие блоки вокруг
        for (int i = 0; i < 8; i++)
        {
            float a = Rand(0f, 360f) * Mathf.Deg2Rad;
            float r = Rand(8f, 11f);
            float s = Rand(0.5f, 1.2f);
            Prim(PrimitiveType.Cube, "FallenBlock", g,
                 new Vector3(Mathf.Cos(a) * r, s * 0.4f, Mathf.Sin(a) * r), new Vector3(s * 1.5f, s * 0.8f, s),
                 matWall, Quaternion.Euler(Rand(-10f, 10f), Rand(0f, 360f), Rand(-10f, 10f)));
        }
    }

    // ================== ЛАГЕРЬ ==================
    void BuildCamp(Transform parent, Vector3 center)
    {
        Transform g = Group(parent, "Camp_Abandoned");
        g.localPosition = center;

        // Костровище: кольцо камней и тёмный круг золы
        Prim(PrimitiveType.Cylinder, "Campfire_Ash", g, new Vector3(0f, 0.04f, 0f), new Vector3(1.2f, 0.04f, 1.2f), matDark, null, false);
        for (int i = 0; i < 8; i++)
        {
            float a = i * Mathf.PI * 2f / 8f;
            Prim(PrimitiveType.Sphere, "FireStone", g,
                 new Vector3(Mathf.Cos(a) * 0.8f, 0.12f, Mathf.Sin(a) * 0.8f), new Vector3(0.32f, 0.24f, 0.32f), matRock);
        }

        // Брёвна-сиденья вокруг костра
        for (int i = 0; i < 3; i++)
        {
            float a = (i * 120f + 20f) * Mathf.Deg2Rad;
            Prim(PrimitiveType.Cylinder, "LogSeat", g,
                 new Vector3(Mathf.Cos(a) * 2.2f, 0.25f, Mathf.Sin(a) * 2.2f), new Vector3(0.4f, 0.8f, 0.4f),
                 matTrunk, Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 90f));
        }

        // Ящики и бочки (ящики — заготовки контейнеров с лутом)
        Prim(PrimitiveType.Cube, "Container_Loot", g, new Vector3(4f, 0.5f, 1.5f), new Vector3(1f, 1f, 1f), matWood, Quaternion.Euler(0f, 20f, 0f));
        Prim(PrimitiveType.Cube, "Container_Loot", g, new Vector3(5.2f, 0.5f, 0.6f), new Vector3(1f, 1f, 1f), matWood, Quaternion.Euler(0f, -10f, 0f));
        Prim(PrimitiveType.Cube, "Crate", g, new Vector3(4.6f, 1.5f, 1.1f), new Vector3(0.9f, 0.9f, 0.9f), matWood, Quaternion.Euler(0f, 35f, 0f));
        Prim(PrimitiveType.Cylinder, "Barrel", g, new Vector3(-4f, 0.55f, 2.5f), new Vector3(0.7f, 0.55f, 0.7f), matMetal);
        Prim(PrimitiveType.Cylinder, "Barrel", g, new Vector3(-5f, 0.55f, 1.6f), new Vector3(0.7f, 0.55f, 0.7f), matMetal);

        // Простой навес: две стойки и наклонная плита
        Prim(PrimitiveType.Cylinder, "ShelterPost", g, new Vector3(-3f, 1.1f, -3.5f), new Vector3(0.18f, 1.1f, 0.18f), matTrunk);
        Prim(PrimitiveType.Cylinder, "ShelterPost", g, new Vector3(-0.5f, 1.1f, -3.5f), new Vector3(0.18f, 1.1f, 0.18f), matTrunk);
        Prim(PrimitiveType.Cube, "ShelterRoof", g, new Vector3(-1.75f, 2.35f, -3.5f), new Vector3(3.4f, 0.1f, 2.6f), matMetal,
             Quaternion.Euler(0f, 0f, -6f), false);
    }

    // ================== ЗАПРАВКА ==================
    void BuildGasStation(Transform parent, Vector3 center)
    {
        Transform g = Group(parent, "GasStation");
        g.localPosition = center;
        g.localRotation = Quaternion.Euler(0f, 90f, 0f);   // лицом к дороге (на запад)

        // Бетонная площадка
        Prim(PrimitiveType.Cube, "Apron", g, new Vector3(0f, 0.04f, -3f), new Vector3(26f, 0.08f, 22f), matFloor, null, false);

        // Магазин
        BuildBuilding(g, "Shop", new Vector3(0f, 0.08f, 6f), 0f, 10f, 6f, 3.4f, false, matWall, matRoof, 1.6f, true);

        // Навес над колонками
        float[] px = { -4.5f, 4.5f };
        float[] pz = { -9f, -3f };
        foreach (float x in px)
            foreach (float z in pz)
                Prim(PrimitiveType.Cylinder, "CanopyPillar", g, new Vector3(x, 2.2f, z), new Vector3(0.25f, 2.2f, 0.25f), matMetal);
        Prim(PrimitiveType.Cube, "CanopyRoof", g, new Vector3(0f, 4.5f, -6f), new Vector3(11f, 0.3f, 8f), matRed);

        // Колонки
        Prim(PrimitiveType.Cube, "Pump", g, new Vector3(-2.2f, 0.88f, -6f), new Vector3(0.7f, 1.6f, 0.5f), matMetal);
        Prim(PrimitiveType.Cube, "Pump", g, new Vector3(2.2f, 0.88f, -6f), new Vector3(0.7f, 1.6f, 0.5f), matMetal);

        // Вывеска у дороги
        Prim(PrimitiveType.Cylinder, "SignPole", g, new Vector3(-9f, 3.5f, -13f), new Vector3(0.2f, 3.5f, 0.2f), matMetal);
        Prim(PrimitiveType.Cube, "Sign", g, new Vector3(-9f, 6.4f, -13f), new Vector3(3f, 1.2f, 0.2f), matRed);

        // Бочки и разбитая машина
        Prim(PrimitiveType.Cylinder, "Barrel", g, new Vector3(6.5f, 0.63f, 2f), new Vector3(0.7f, 0.55f, 0.7f), matMetal);
        Prim(PrimitiveType.Cylinder, "Barrel", g, new Vector3(7.3f, 0.63f, 3.1f), new Vector3(0.7f, 0.55f, 0.7f), matMetal);
        BuildCar(g, new Vector3(5f, 0.08f, -9f), 25f, matBlue);
    }

    // ================== ДЕРЕВНЯ ==================
    void BuildVillage(Transform parent, Vector3 center, float radius)
    {
        Transform g = Group(parent, "Village");
        g.localPosition = center;

        // Колодец в центре
        Transform well = Group(g, "Well_Water");
        Prim(PrimitiveType.Cylinder, "WellRing", well, new Vector3(0f, 0.5f, 0f), new Vector3(2.4f, 0.5f, 2.4f), matRock);
        Prim(PrimitiveType.Cylinder, "WellWater", well, new Vector3(0f, 0.95f, 0f), new Vector3(1.7f, 0.02f, 1.7f), matWater, null, false);
        Prim(PrimitiveType.Cylinder, "WellPost", well, new Vector3(-1.1f, 1.6f, 0f), new Vector3(0.12f, 1.6f, 0.12f), matTrunk);
        Prim(PrimitiveType.Cylinder, "WellPost", well, new Vector3(1.1f, 1.6f, 0f), new Vector3(0.12f, 1.6f, 0.12f), matTrunk);
        Prim(PrimitiveType.Cube, "WellRoof", well, new Vector3(0f, 3.3f, 0f), new Vector3(3f, 0.15f, 2.2f), matRoof, null, false);

        // Дома по кругу, дверями к колодцу. Там, где проходит съезд, дом не ставим.
        Vector2 c2 = new Vector2(center.x, center.z);
        int count = 7;
        float startAngle = Rand(0f, 360f);
        for (int i = 0; i < count; i++)
        {
            float a = (startAngle + i * 360f / count) * Mathf.Deg2Rad;
            float r = (radius - 7f) + Rand(-1.5f, 2f);
            Vector3 local = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
            Vector2 world = c2 + new Vector2(local.x, local.z);
            if (DistToPaths(world) < 7f) continue;

            float w = Rand(6f, 9f), d = Rand(5f, 7f);
            float yaw = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;   // дверью (-Z) к центру
            bool a1 = (i % 2) == 0;
            BuildBuilding(g, "House", local, yaw, w, d, 3.2f, true,
                          a1 ? matHouseA : matHouseB, matRoof, 1.4f, (i % 2) == 1);
        }

        // Грядки
        for (int i = 0; i < 2; i++)
        {
            float a = Rand(0f, 360f) * Mathf.Deg2Rad;
            Vector2 w2 = c2 + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (radius - 2f);
            if (DistToPaths(w2) < 6f) continue;
            Prim(PrimitiveType.Cube, "Garden", g, new Vector3(Mathf.Cos(a) * (radius - 2f), 0.03f, Mathf.Sin(a) * (radius - 2f)),
                 new Vector3(4f, 0.06f, 3f), matField, Quaternion.Euler(0f, Rand(0f, 90f), 0f), false);
        }
    }

    // ================== ФЕРМА ==================
    void BuildFarm(Transform parent, Vector3 center)
    {
        Transform g = Group(parent, "Farm");
        g.localPosition = center;

        BuildBuilding(g, "Farmhouse", new Vector3(-10f, 0f, -8f), 0f, 9f, 7f, 3.4f, true, matHouseA, matRoof, 1.5f, true);
        BuildBuilding(g, "Barn", new Vector3(10f, 0f, -8f), 0f, 11f, 16f, 5.5f, true, matHouseB, matRoof, 5f, true);

        // Поля
        Prim(PrimitiveType.Cube, "Field", g, new Vector3(-12f, 0.03f, 12f), new Vector3(16f, 0.06f, 18f), matField, null, false);
        Prim(PrimitiveType.Cube, "Field", g, new Vector3(6f, 0.03f, 14f), new Vector3(14f, 0.06f, 20f), matField2, null, false);
        for (int i = 0; i < 6; i++)
            Prim(PrimitiveType.Cube, "FieldRow", g, new Vector3(-17f + i * 2.4f, 0.08f, 12f), new Vector3(0.5f, 0.1f, 16f),
                 matField2, null, false);

        // Вырубка у поля: пни вместо стогов сена (под стога нет моделей, а под пни есть Scan Stump)
        Vector3[] cutStumps = { new Vector3(22f, 0.25f, 2f), new Vector3(22.5f, 0.25f, 5.5f), new Vector3(19f, 0.25f, 4f) };
        foreach (Vector3 sp in cutStumps)
        {
            GameObject cut = Prim(PrimitiveType.Cylinder, "Stump", g, sp, new Vector3(0.8f, 0.25f, 0.8f), matTrunk);
            if (itemWood != null)
                cut.AddComponent<ResourceNode>().Setup("Пень", "Рубить", itemWood, 3, 1, 2, DepleteStyle.Shrink);
        }

        // Загон: столбы и жерди
        for (int i = -4; i <= 4; i++)
            Prim(PrimitiveType.Cylinder, "FencePost", g, new Vector3(i * 2f, 0.55f, -20f), new Vector3(0.14f, 0.55f, 0.14f), matTrunk);
        Prim(PrimitiveType.Cube, "FenceRail", g, new Vector3(0f, 0.9f, -20f), new Vector3(16.2f, 0.1f, 0.08f), matWood, null, false);
        Prim(PrimitiveType.Cube, "FenceRail", g, new Vector3(0f, 0.5f, -20f), new Vector3(16.2f, 0.1f, 0.08f), matWood, null, false);

        // Старая техника
        BuildCar(g, new Vector3(0f, 0f, -4f), 40f, matHay);
    }

    // ================== ВЫШКА ==================
    void BuildWatchtower(Transform parent, Vector3 center)
    {
        Transform g = Group(parent, "Watchtower");
        g.localPosition = center;

        float[] cx = { -2f, 2f };
        float[] cz = { -2f, 2f };
        foreach (float x in cx)
            foreach (float z in cz)
                Prim(PrimitiveType.Cylinder, "Leg", g, new Vector3(x, 4f, z), new Vector3(0.3f, 4f, 0.3f), matTrunk);

        // Площадка и перила (со стороны пандуса перила нет)
        Prim(PrimitiveType.Cube, "Platform", g, new Vector3(0f, 8.1f, 0f), new Vector3(6f, 0.25f, 6f), matWood);
        Prim(PrimitiveType.Cube, "Rail_Back", g, new Vector3(0f, 8.8f, 2.9f), new Vector3(6f, 1.1f, 0.15f), matWood);
        Prim(PrimitiveType.Cube, "Rail_Left", g, new Vector3(-2.9f, 8.8f, 0f), new Vector3(0.15f, 1.1f, 6f), matWood);
        Prim(PrimitiveType.Cube, "Rail_Right", g, new Vector3(2.9f, 8.8f, 0f), new Vector3(0.15f, 1.1f, 6f), matWood);
        Prim(PrimitiveType.Cube, "Rail_FrontL", g, new Vector3(-2f, 8.8f, -2.9f), new Vector3(2f, 1.1f, 0.15f), matWood);
        Prim(PrimitiveType.Cube, "Rail_FrontR", g, new Vector3(2f, 8.8f, -2.9f), new Vector3(2f, 1.1f, 0.15f), matWood);

        // Крыша
        foreach (float x in cx)
            foreach (float z in cz)
                Prim(PrimitiveType.Cylinder, "RoofPost", g, new Vector3(x * 1.4f, 9.9f, z * 1.4f), new Vector3(0.1f, 1.5f, 0.1f), matTrunk);
        Prim(PrimitiveType.Cube, "Roof", g, new Vector3(0f, 11.5f, 0f), new Vector3(6.8f, 0.2f, 6.8f), matRoof);

        // Пологий пандус на площадку (угол около 26 градусов, пройдёт Character Controller)
        const float run = 16f;
        const float rise = 8f;
        float len = Mathf.Sqrt(run * run + rise * rise);
        float ang = Mathf.Atan2(rise, run) * Mathf.Rad2Deg;
        Prim(PrimitiveType.Cube, "Ramp", g, new Vector3(0f, rise / 2f + 0.05f, -3f - run / 2f), new Vector3(2.2f, 0.2f, len),
             matWood, Quaternion.Euler(-ang, 0f, 0f));

        // Лут на площадке и хижина у подножия
        Prim(PrimitiveType.Cube, "Container_Loot", g, new Vector3(1.8f, 8.75f, 1.8f), new Vector3(1.1f, 1f, 0.8f),
             matWood, Quaternion.Euler(0f, 30f, 0f));
        BuildBuilding(g, "Hut", new Vector3(9f, 0f, 3f), -70f, 4.5f, 4f, 2.8f, true, matWood, matRoof, 1.3f, true);
    }

    // ================== ОЗЕРО ==================
    void BuildLake(Transform parent, Vector3 center, float radius)
    {
        Transform g = Group(parent, "Lake");
        g.localPosition = center;

        // Вода: несколько перекрывающихся дисков без коллайдеров (в воду можно зайти)
        Transform water = Group(g, "Lake_Water");
        Prim(PrimitiveType.Cylinder, "Water", water, new Vector3(0f, 0.02f, 0f),
             new Vector3(radius * 1.5f, 0.03f, radius * 1.5f), matWater, null, false);
        Prim(PrimitiveType.Cylinder, "Water", water, new Vector3(radius * 0.25f, 0.021f, radius * 0.2f),
             new Vector3(radius * 1.1f, 0.03f, radius * 1.1f), matWater, null, false);
        Prim(PrimitiveType.Cylinder, "Water", water, new Vector3(-radius * 0.2f, 0.022f, -radius * 0.25f),
             new Vector3(radius * 1.0f, 0.03f, radius * 1.0f), matWater, null, false);

        // Причал в сторону дороги (на запад)
        float dockStart = -radius * 0.78f;
        for (int i = 0; i < 8; i++)
            Prim(PrimitiveType.Cube, "DockPlank", g, new Vector3(dockStart + i * 0.9f, 0.28f, 0f), new Vector3(0.85f, 0.1f, 1.8f),
                 matWood, null, true);
        for (int i = 0; i < 4; i++)
        {
            float x = dockStart + 0.4f + i * 1.9f;
            Prim(PrimitiveType.Cylinder, "DockPost", g, new Vector3(x, 0.4f, 0.95f), new Vector3(0.12f, 0.45f, 0.12f), matTrunk);
            Prim(PrimitiveType.Cylinder, "DockPost", g, new Vector3(x, 0.4f, -0.95f), new Vector3(0.12f, 0.45f, 0.12f), matTrunk);
        }

        // Лодка
        Prim(PrimitiveType.Cube, "Boat", g, new Vector3(dockStart + 4f, 0.2f, 2.8f), new Vector3(3.2f, 0.45f, 1.3f),
             matWood, Quaternion.Euler(0f, 12f, 4f));

        // Камыш по берегу
        for (int i = 0; i < 28; i++)
        {
            float a = Rand(0f, 360f) * Mathf.Deg2Rad;
            float r = radius * Rand(0.68f, 0.82f);
            Prim(PrimitiveType.Cylinder, "Reed", g, new Vector3(Mathf.Cos(a) * r, 0.45f, Mathf.Sin(a) * r),
                 new Vector3(0.05f, 0.45f, 0.05f), matLeafB, null, false);
        }
    }

    // ================== КАРЬЕР ==================
    void BuildQuarry(Transform parent, Vector3 center)
    {
        Transform g = Group(parent, "Quarry");
        g.localPosition = center;

        // Скальная стена дугой
        for (int i = 0; i < 9; i++)
        {
            float a = (120f + i * 22f) * Mathf.Deg2Rad;
            float r = Rand(11f, 13f);
            float rx = Rand(5f, 9f), ry = Rand(4f, 8f), rz = Rand(5f, 9f);
            Prim(PrimitiveType.Sphere, "CliffRock", g, new Vector3(Mathf.Cos(a) * r, ry * 0.25f, Mathf.Sin(a) * r),
                 new Vector3(rx, ry, rz), matRock, Quaternion.Euler(Rand(-8f, 8f), Rand(0f, 360f), Rand(-8f, 8f)));
        }

        // Вход в шахту в центре дуги, дверью к центру карьера
        float ma = 210f * Mathf.Deg2Rad;
        Vector3 mp = new Vector3(Mathf.Cos(ma) * 10.2f, 0f, Mathf.Sin(ma) * 10.2f);
        Transform mine = Group(g, "MineEntrance");
        mine.localPosition = mp;
        mine.localRotation = Quaternion.Euler(0f, Mathf.Atan2(mp.x, mp.z) * Mathf.Rad2Deg, 0f);
        Prim(PrimitiveType.Cube, "MineDark", mine, new Vector3(0f, 1.4f, 0.4f), new Vector3(2.4f, 2.8f, 0.5f), matDark);
        Prim(PrimitiveType.Cube, "MinePost", mine, new Vector3(-1.4f, 1.5f, -0.1f), new Vector3(0.4f, 3f, 0.4f), matTrunk);
        Prim(PrimitiveType.Cube, "MinePost", mine, new Vector3(1.4f, 1.5f, -0.1f), new Vector3(0.4f, 3f, 0.4f), matTrunk);
        Prim(PrimitiveType.Cube, "MineBeam", mine, new Vector3(0f, 3.1f, -0.1f), new Vector3(3.6f, 0.4f, 0.5f), matTrunk);
        Prim(PrimitiveType.Cube, "Container_Loot", mine, new Vector3(2.8f, 0.5f, -1.5f), new Vector3(1f, 1f, 1f), matWood,
             Quaternion.Euler(0f, 20f, 0f));
        Prim(PrimitiveType.Cube, "MineCart", mine, new Vector3(-3f, 0.5f, -4f), new Vector3(1.2f, 0.8f, 2f), matMetal,
             Quaternion.Euler(0f, 15f, 0f));

        // Добываемые камни внутри карьера (выше отдача, чем у обычных)
        for (int i = 0; i < 10; i++)
        {
            float a = Rand(0f, 360f) * Mathf.Deg2Rad;
            float r = Rand(2f, 8f);
            float rx = Rand(1.0f, 2.2f), ry = Rand(0.7f, 1.4f), rz = Rand(1.0f, 2.2f);
            GameObject rock = Prim(PrimitiveType.Sphere, "QuarryStone", g,
                new Vector3(Mathf.Cos(a) * r, ry * 0.3f, Mathf.Sin(a) * r), new Vector3(rx, ry, rz), matRock,
                Quaternion.Euler(Rand(-12f, 12f), Rand(0f, 360f), Rand(-12f, 12f)));
            if (itemStone != null)
                rock.AddComponent<ResourceNode>().Setup("Камень", "Добывать", itemStone, 7, 2, 4, DepleteStyle.Shrink);
        }
    }

    // ================== ЛЕСОПИЛКА ==================
    void BuildLumberCamp(Transform parent, Vector3 center)
    {
        Transform g = Group(parent, "LumberCamp");
        g.localPosition = center;

        BuildBuilding(g, "Shed", new Vector3(5f, 0f, 4f), 200f, 7f, 5f, 3f, true, matWood, matRoof, 2.2f, true);

        // Штабели брёвен (добываются как ресурс)
        Vector3[] pilePos = { new Vector3(-5f, 0f, -2f), new Vector3(-5f, 0f, 2f), new Vector3(0f, 0f, -6f) };
        for (int p = 0; p < pilePos.Length; p++)
        {
            Transform pile = Group(g, "LogPile");
            pile.localPosition = pilePos[p];
            pile.localRotation = Quaternion.Euler(0f, p == 2 ? 90f : Rand(-10f, 10f), 0f);

            float[] rows = { 0.35f, 0.95f, 1.55f };
            int[] counts = { 3, 2, 1 };
            for (int r = 0; r < 3; r++)
            {
                for (int k = 0; k < counts[r]; k++)
                {
                    float z = (k - (counts[r] - 1) / 2f) * 0.72f;
                    Prim(PrimitiveType.Cylinder, "Log", pile, new Vector3(0f, rows[r], z), new Vector3(0.35f, 2f, 0.35f),
                         matTrunk, Quaternion.Euler(0f, 0f, 90f));
                }
            }
            if (itemWood != null)
                pile.gameObject.AddComponent<ResourceNode>().Setup("Штабель брёвен", "Рубить", itemWood, 8, 3, 5, DepleteStyle.Shrink);
        }

        // Пни
        for (int i = 0; i < 6; i++)
        {
            float a = Rand(0f, 360f) * Mathf.Deg2Rad;
            float r = Rand(4f, 9f);
            GameObject stump = Prim(PrimitiveType.Cylinder, "Stump", g,
                new Vector3(Mathf.Cos(a) * r, 0.25f, Mathf.Sin(a) * r), new Vector3(0.8f, 0.25f, 0.8f), matTrunk);
            if (itemWood != null)
                stump.AddComponent<ResourceNode>().Setup("Пень", "Рубить", itemWood, 3, 1, 2, DepleteStyle.Shrink);
        }

        BuildCar(g, new Vector3(9f, 0f, -4f), -30f, matRed);
    }

    // ================== СКЛАД ==================
    void BuildWarehouse(Transform parent, Vector3 center)
    {
        Transform g = Group(parent, "Warehouse");
        g.localPosition = center;

        Transform hall = BuildBuilding(g, "Hall", Vector3.zero, 0f, 20f, 12f, 6f, false, matWall, matMetal, 5f, true);

        // Стеллажи и поддоны внутри
        for (int i = 0; i < 4; i++)
            Prim(PrimitiveType.Cube, "Shelf", hall, new Vector3(-7.5f + i * 3.2f, 1.3f, 4.5f), new Vector3(3f, 2.2f, 0.6f), matMetal);
        Prim(PrimitiveType.Cube, "Container_Loot", hall, new Vector3(-6f, 0.7f, 0f), new Vector3(1.2f, 1f, 0.9f), matWood,
             Quaternion.Euler(0f, 10f, 0f));
        Prim(PrimitiveType.Cube, "Container_Loot", hall, new Vector3(0f, 0.7f, 1.5f), new Vector3(1.2f, 1f, 0.9f), matWood,
             Quaternion.Euler(0f, -15f, 0f));
        // Бочки вместо поддонов (под поддоны и контейнеры нет моделей, а под бочки и машины есть)
        for (int i = 0; i < 3; i++)
            Prim(PrimitiveType.Cylinder, "Barrel", hall, new Vector3(3f + i * 1.5f, 0.75f, -1.5f), new Vector3(0.7f, 0.55f, 0.7f), matMetal);

        // Брошенные машины вместо морских контейнеров снаружи
        BuildCar(g, new Vector3(14f, 0f, -3f), 5f, matBlue);
        BuildCar(g, new Vector3(14f, 0f, 3.5f), -8f, matRed);
        BuildCar(g, new Vector3(18.5f, 0f, 0.5f), 40f, matMetal);
        BuildCar(g, new Vector3(-6f, 0f, -11f), 70f, matMetal);
    }

    // ================== РАДИОМАЧТА ==================
    void BuildRadioMast(Transform parent, Vector3 center)
    {
        Transform g = Group(parent, "RadioMast");
        g.localPosition = center;

        Prim(PrimitiveType.Cylinder, "Mast", g, new Vector3(0f, 12.5f, 0f), new Vector3(0.35f, 12.5f, 0.35f), matMetal);
        Prim(PrimitiveType.Cylinder, "MastBase", g, new Vector3(0f, 0.3f, 0f), new Vector3(1.6f, 0.3f, 1.6f), matFloor);
        for (int i = 0; i < 3; i++)
            Prim(PrimitiveType.Cylinder, "MastRing", g, new Vector3(0f, 8f + i * 8f, 0f), new Vector3(2.2f, 0.08f, 2.2f),
                 matMetal, null, false);
        Prim(PrimitiveType.Sphere, "Dish", g, new Vector3(0.9f, 20f, 0f), new Vector3(1.4f, 1.4f, 0.3f), matWall,
             Quaternion.Euler(0f, 90f, 0f), false);

        BuildBuilding(g, "Hut", new Vector3(6f, 0f, 3f), 230f, 4f, 4f, 3f, false, matWall, matMetal, 1.3f, true);
        Prim(PrimitiveType.Cube, "Generator", g, new Vector3(-3f, 0.5f, 3f), new Vector3(1.6f, 1f, 0.9f), matMetal);

        // Ограда из столбов
        for (int i = 0; i < 20; i++)
        {
            float a = i * Mathf.PI * 2f / 20f;
            if (i == 4 || i == 5) continue;   // проход
            Prim(PrimitiveType.Cylinder, "FencePost", g, new Vector3(Mathf.Cos(a) * 8f, 0.55f, Mathf.Sin(a) * 8f),
                 new Vector3(0.1f, 0.55f, 0.1f), matMetal);
        }
    }

    // ================== МАНЕКЕНЫ ==================
    // Цели для проверки Damageable и MeleeAttack рядом со спауном
    void BuildDummies(Transform parent)
    {
        Vector3[] spots =
        {
            spawnPos + new Vector3(12f, 0f, 10f),
            spawnPos + new Vector3(15f, 0f, 13f),
            spawnPos + new Vector3(10f, 0f, 16f)
        };
        keepouts.Add(new Vector4(spawnPos.x + 12f, spawnPos.z + 13f, 8f, 0f));

        for (int i = 0; i < spots.Length; i++)
        {
            Transform d = Group(parent, "Training_Dummy");
            d.localPosition = new Vector3(spots[i].x, 0f, spots[i].z);
            d.localRotation = Quaternion.Euler(0f, Rand(0f, 360f), 0f);

            Prim(PrimitiveType.Cylinder, "Post", d, new Vector3(0f, 0.45f, 0f), new Vector3(0.18f, 0.45f, 0.18f), matTrunk);
            Prim(PrimitiveType.Cylinder, "Torso", d, new Vector3(0f, 1.05f, 0f), new Vector3(0.55f, 0.6f, 0.4f), matHay);
            Prim(PrimitiveType.Sphere, "Head", d, new Vector3(0f, 1.9f, 0f), new Vector3(0.38f, 0.38f, 0.38f), matHay);

            var dmg = d.gameObject.AddComponent<Damageable>();
            dmg.displayName = "Манекен";
            dmg.maxHealth = 60f;
            dmg.deathStyle = DeathStyle.Fall;
            dmg.removeDelay = 1.5f;
            dmg.respawnSeconds = 6f;
        }
    }

    // ================== ДЕРЕВЬЯ ==================
    void BuildTrees(Transform parent)
    {
        var placed = new List<Vector2>();
        int attempts = treeCount * 25;
        int made = 0;

        for (int i = 0; i < attempts && made < treeCount; i++)
        {
            Vector3 p = RandomPoint(2f);
            if (!IsFree(p, 2f)) continue;

            bool tooClose = false;
            foreach (var o in placed)
            {
                if ((o - new Vector2(p.x, p.z)).sqrMagnitude < 3.5f * 3.5f) { tooClose = true; break; }
            }
            if (tooClose) continue;

            placed.Add(new Vector2(p.x, p.z));
            made++;

            float height = Rand(5f, 9f);
            float s = height / 7f;
            Material leaf = Rand(0f, 1f) < 0.5f ? matLeafA : matLeafB;

            Transform tree = Group(parent, "Tree");
            tree.localPosition = p;
            tree.localRotation = Quaternion.Euler(0f, Rand(0f, 360f), 0f);

            if (itemWood != null)
                tree.gameObject.AddComponent<ResourceNode>().Setup("Дерево", "Рубить", itemWood, 6, 2, 4, DepleteStyle.Fall);

            // Ствол: высота цилиндра = 2 * scale.y
            Prim(PrimitiveType.Cylinder, "Trunk", tree, new Vector3(0f, height / 2f, 0f),
                 new Vector3(0.45f * s, height / 2f, 0.45f * s), matTrunk);

            // Крона из трёх сплюснутых сфер, уменьшающихся кверху
            for (int c = 0; c < 3; c++)
            {
                float diam = (4.6f - c * 1.3f) * s;
                Prim(PrimitiveType.Sphere, "Crown", tree,
                     new Vector3(0f, height * 0.55f + c * height * 0.2f, 0f),
                     new Vector3(diam, diam * 1.2f, diam), leaf, null, false);
            }
        }
    }

    // ================== КАМНИ ==================
    void BuildRocks(Transform parent)
    {
        int attempts = rockCount * 20;
        int made = 0;

        for (int i = 0; i < attempts && made < rockCount; i++)
        {
            Vector3 p = RandomPoint(2f);
            if (!IsFree(p, 1f)) continue;
            made++;

            float rx = Rand(0.8f, 2.6f);
            float ry = Rand(0.6f, 1.8f);
            float rz = Rand(0.8f, 2.6f);
            GameObject rock = Prim(PrimitiveType.Sphere, "Rock", parent,
                 new Vector3(p.x, ry * 0.3f, p.z), new Vector3(rx, ry, rz), matRock,
                 Quaternion.Euler(Rand(-12f, 12f), Rand(0f, 360f), Rand(-12f, 12f)));

            if (itemStone != null)
                rock.AddComponent<ResourceNode>().Setup("Камень", "Добывать", itemStone, 5, 1, 3, DepleteStyle.Shrink);
        }
    }

    // ================== МУСОР ==================
    void BuildDebris(Transform parent)
    {
        var centers = new List<Vector3>();
        foreach (var poi in pois) centers.Add(poi.pos);
        centers.Add(RandomPoint(15f));
        centers.Add(RandomPoint(15f));
        centers.Add(RandomPoint(15f));

        for (int i = 0; i < debrisCount; i++)
        {
            Vector3 c = centers[rng.Next(centers.Count)];
            float a = Rand(0f, 360f) * Mathf.Deg2Rad;
            float r = Rand(4f, 16f);
            Vector3 p = c + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);

            if (Mathf.Abs(p.x) > half - 2f || Mathf.Abs(p.z) > half - 2f) continue;
            if (Mathf.Abs(p.x - RoadX(p.z)) < 3f) continue;
            if (InsideAnyPoi(p.x, p.z, 0.55f)) continue;   // не внутри построек
            if (DistToPaths(new Vector2(p.x, p.z)) < 2.2f) continue;

            if (Rand(0f, 1f) < 0.25f)
            {
                Prim(PrimitiveType.Cylinder, "Debris_Barrel", parent,
                     new Vector3(p.x, 0.55f, p.z), new Vector3(0.7f, 0.55f, 0.7f), matMetal,
                     Quaternion.Euler(0f, Rand(0f, 360f), 0f));
            }
            else
            {
                Prim(PrimitiveType.Cube, "Debris", parent,
                     new Vector3(p.x, 0.2f, p.z), new Vector3(Rand(0.5f, 2f), Rand(0.1f, 0.4f), Rand(0.3f, 1f)),
                     Rand(0f, 1f) < 0.5f ? matMetal : matWall,
                     Quaternion.Euler(Rand(-10f, 10f), Rand(0f, 360f), Rand(-10f, 10f)));
            }
        }
    }

    // ================== ГРАНИЦЫ, СПАУН, СРЕДА ==================
    void BuildBoundary(Transform parent)
    {
        float wallH = 12f, thick = 2f;
        MakeWall(parent, "Boundary_N", new Vector3(0f, wallH / 2f, half + thick / 2f), new Vector3(size + thick * 2f, wallH, thick));
        MakeWall(parent, "Boundary_S", new Vector3(0f, wallH / 2f, -half - thick / 2f), new Vector3(size + thick * 2f, wallH, thick));
        MakeWall(parent, "Boundary_E", new Vector3(half + thick / 2f, wallH / 2f, 0f), new Vector3(thick, wallH, size));
        MakeWall(parent, "Boundary_W", new Vector3(-half - thick / 2f, wallH / 2f, 0f), new Vector3(thick, wallH, size));
    }

    void MakeWall(Transform parent, string name, Vector3 pos, Vector3 scale)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        var box = go.AddComponent<BoxCollider>();
        box.size = scale;
    }

    void BuildSpawn(Transform root)
    {
        // Пустой объект с встроенным тегом Respawn, чтобы его легко находить из кода
        var go = new GameObject("PlayerSpawn");
        go.transform.SetParent(root, false);
        go.transform.position = spawnPos;
        go.transform.rotation = Quaternion.Euler(0f, 0f, 0f);
        go.tag = "Respawn";
    }

    void SetupEnvironment(Transform root)
    {
        Light sun = RenderSettings.sun;
        if (sun == null)
        {
            var lightGo = new GameObject("Sun");
            lightGo.transform.SetParent(root, false);
            sun = lightGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            RenderSettings.sun = sun;
        }
        sun.transform.rotation = Quaternion.Euler(42f, -35f, 0f);
        sun.color = new Color(1f, 0.93f, 0.8f);
        sun.intensity = 1.1f;
        sun.shadows = LightShadows.Soft;

        // Туман через RenderSettings работает в Built-in и URP. В HDRP туман задаётся через Volume.
        RenderSettings.fog = addFog;
        if (addFog)
        {
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.008f;   // площадка больше, туман реже
            RenderSettings.fogColor = new Color(0.62f, 0.68f, 0.72f);
        }
    }

    // ================== ВСПОМОГАТЕЛЬНОЕ ==================
    float Rand(float min, float max)
    {
        return min + (float)rng.NextDouble() * (max - min);
    }

    Vector3 RandomPoint(float margin)
    {
        return new Vector3(Rand(-half + margin, half - margin), 0f, Rand(-half + margin, half - margin));
    }

    // Свободна ли точка для дерева или камня (не дорога, не съезд, не место)
    bool IsFree(Vector3 p, float extra)
    {
        if (Mathf.Abs(p.x - RoadX(p.z)) < 3.5f + extra) return false;
        if (DistToPaths(new Vector2(p.x, p.z)) < 2.5f + extra) return false;
        foreach (var k in keepouts)
        {
            if (Vector2.Distance(new Vector2(p.x, p.z), new Vector2(k.x, k.y)) < k.z + extra)
                return false;
        }
        return true;
    }

    // Внутри ли точка какого-либо места (радиус места умножается на scale)
    bool InsideAnyPoi(float x, float z, float scale)
    {
        foreach (var poi in pois)
        {
            if (Vector2.Distance(new Vector2(x, z), new Vector2(poi.pos.x, poi.pos.z)) < poi.radius * scale)
                return true;
        }
        return false;
    }

    float DistToPaths(Vector2 p)
    {
        float best = float.MaxValue;
        foreach (var s in paths)
        {
            float d = DistToSegment(p, new Vector2(s.x, s.y), new Vector2(s.z, s.w));
            if (d < best) best = d;
        }
        return best;
    }

    static float DistToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float len2 = ab.sqrMagnitude;
        if (len2 < 0.0001f) return Vector2.Distance(p, a);
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2);
        return Vector2.Distance(p, a + ab * t);
    }

    Transform Group(Transform parent, string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        return go.transform;
    }

    GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 localPos, Vector3 scale,
                    Material mat, Quaternion? rot = null, bool collider = true)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = rot ?? Quaternion.identity;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = mat;

        if (!collider)
        {
            var col = go.GetComponent<Collider>();
            if (col != null) DestroyImmediate(col);
        }
        return go;
    }

    // ================== МАТЕРИАЛЫ ==================
    void CreateMaterials()
    {
        EnsureFolder("Assets", "Generated");
        EnsureFolder("Assets/Generated", "Materials");

        matGround = GetMaterial("Loc_Ground", new Color(0.30f, 0.38f, 0.22f));
        matRoad   = GetMaterial("Loc_Road",   new Color(0.36f, 0.31f, 0.26f));
        matPath   = GetMaterial("Loc_Path",   new Color(0.42f, 0.35f, 0.26f));
        matWall   = GetMaterial("Loc_Wall",   new Color(0.55f, 0.53f, 0.50f));
        matFloor  = GetMaterial("Loc_Floor",  new Color(0.40f, 0.40f, 0.40f));
        matWood   = GetMaterial("Loc_Wood",   new Color(0.45f, 0.32f, 0.18f));
        matMetal  = GetMaterial("Loc_RustMetal", new Color(0.45f, 0.25f, 0.15f));
        matRock   = GetMaterial("Loc_Rock",   new Color(0.45f, 0.45f, 0.47f));
        matTrunk  = GetMaterial("Loc_Trunk",  new Color(0.28f, 0.20f, 0.12f));
        matLeafA  = GetMaterial("Loc_LeafDark",  new Color(0.12f, 0.30f, 0.14f));
        matLeafB  = GetMaterial("Loc_LeafOlive", new Color(0.20f, 0.34f, 0.12f));
        matDark   = GetMaterial("Loc_Ash",    new Color(0.10f, 0.10f, 0.10f));
        matRoof   = GetMaterial("Loc_Roof",   new Color(0.34f, 0.20f, 0.17f));
        matHouseA = GetMaterial("Loc_HouseBeige", new Color(0.62f, 0.56f, 0.45f));
        matHouseB = GetMaterial("Loc_HouseBrown", new Color(0.45f, 0.32f, 0.26f));
        matHay    = GetMaterial("Loc_Hay",    new Color(0.72f, 0.60f, 0.28f));
        matField  = GetMaterial("Loc_FieldGreen", new Color(0.26f, 0.36f, 0.16f));
        matField2 = GetMaterial("Loc_FieldDry",   new Color(0.45f, 0.38f, 0.20f));
        matWater  = GetMaterial("Loc_Water",  new Color(0.14f, 0.30f, 0.42f));
        matBlue   = GetMaterial("Loc_PaintBlue", new Color(0.18f, 0.30f, 0.45f));
        matRed    = GetMaterial("Loc_PaintRed",  new Color(0.50f, 0.18f, 0.16f));
    }

    static void EnsureFolder(string parent, string name)
    {
        if (!AssetDatabase.IsValidFolder(parent + "/" + name))
            AssetDatabase.CreateFolder(parent, name);
    }

    static Material GetMaterial(string name, Color color)
    {
        string path = MaterialsFolder + "/" + name + ".mat";
        Shader shader = FindShader();

        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
        }
        else if (mat.shader != shader)
        {
            mat.shader = shader;   // проект перешли на другой рендер-пайплайн
        }

        mat.color = color;
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.1f);   // URP / HDRP
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.1f);   // Built-in
        EditorUtility.SetDirty(mat);
        return mat;
    }

    // Подбирает шейдер под текущий рендер-пайплайн проекта
    static Shader FindShader()
    {
        var rp = GraphicsSettings.currentRenderPipeline;
        string rpName = rp != null ? rp.GetType().Name : "";

        Shader s = null;
        if (rpName.Contains("Universal")) s = Shader.Find("Universal Render Pipeline/Lit");
        else if (rpName.Contains("HD")) s = Shader.Find("HDRP/Lit");

        if (s == null) s = Shader.Find("Standard");
        if (s == null) s = Shader.Find("Universal Render Pipeline/Lit");
        return s;
    }
}
