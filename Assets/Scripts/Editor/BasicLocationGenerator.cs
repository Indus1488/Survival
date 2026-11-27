// Положите этот файл в Assets/Editor/BasicLocationGenerator.cs
// После компиляции в меню Unity появится пункт: Survival -> Генератор базовой локации
//
// Скрипт строит заготовку локации из встроенных примитивов Unity (blockout):
// земля, дорога, руины здания, лагерь, деревья, камни, мусор, свет, туман,
// точка появления игрока и невидимые стены по краям.
// Это временная геометрия для проверки масштаба и механик, а не финальное оформление.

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

    // ---------- Настройки в окне ----------
    int seed = 12345;
    float size = 120f;
    int treeCount = 140;
    int rockCount = 40;
    int debrisCount = 30;
    bool addFog = true;
    bool addBoundary = true;
    bool moveCamera = true;
    bool addResourceNodes = true;

    // ---------- Внутреннее состояние генерации ----------
    System.Random rng;
    float half;
    List<Vector4> keepouts;          // x, z, радиус (зоны, где не растут деревья и камни)
    Vector3 ruinPos, campPos, spawnPos;

    ItemData itemWood, itemStone;

    Material matGround, matRoad, matWall, matFloor, matWood, matMetal,
             matRock, matTrunk, matLeafA, matLeafB, matDark;

    [MenuItem("Survival/Генератор базовой локации")]
    static void Open()
    {
        var window = GetWindow<BasicLocationGenerator>("Локация");
        window.minSize = new Vector2(340, 330);
        window.Show();
    }

    // ================== ОКНО ==================
    void OnGUI()
    {
        EditorGUILayout.LabelField("Базовая локация (заготовка из примитивов)", EditorStyles.boldLabel);
        EditorGUILayout.Space();

        seed = EditorGUILayout.IntField("Seed (вариант генерации)", seed);
        size = EditorGUILayout.Slider("Размер площадки, м", size, 80f, 300f);
        treeCount = EditorGUILayout.IntSlider("Деревья", treeCount, 0, 600);
        rockCount = EditorGUILayout.IntSlider("Камни", rockCount, 0, 200);
        debrisCount = EditorGUILayout.IntSlider("Мусор и обломки", debrisCount, 0, 150);
        addFog = EditorGUILayout.Toggle("Включить туман", addFog);
        addBoundary = EditorGUILayout.Toggle("Невидимые стены по краям", addBoundary);
        moveCamera = EditorGUILayout.Toggle("Поставить Main Camera на спаун", moveCamera);
        addResourceNodes = EditorGUILayout.Toggle("Деревья и камни можно добывать", addResourceNodes);

        EditorGUILayout.Space();
        if (GUILayout.Button("Создать / пересоздать локацию", GUILayout.Height(32)))
            Generate();
        if (GUILayout.Button("Удалить локацию"))
            RemoveLocation(true);

        EditorGUILayout.Space();
        EditorGUILayout.HelpBox(
            "Повторное нажатие заменяет прежнюю локацию. Другой Seed даёт другую расстановку. " +
            "Действие можно отменить через Ctrl+Z.", MessageType.Info);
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

        // Ключевые точки (масштабируются вместе с размером площадки)
        ruinPos = new Vector3(-0.23f * size, 0f, 0.12f * size);
        campPos = new Vector3(0.22f * size, 0f, -0.07f * size);
        float spawnZ = -half + 8f;
        spawnPos = new Vector3(RoadX(spawnZ) + 7f, 0.1f, spawnZ);

        keepouts = new List<Vector4>
        {
            new Vector4(ruinPos.x, ruinPos.z, 12f, 0f),
            new Vector4(campPos.x, campPos.z, 8f, 0f),
            new Vector4(spawnPos.x, spawnPos.z, 6f, 0f)
        };

        BuildGround(Group(root, "Ground"));
        BuildRoad(Group(root, "Road"));
        BuildRuin(Group(root, "Ruins"), ruinPos);
        BuildCamp(Group(root, "Camp"), campPos);
        BuildTrees(Group(root, "Trees"));
        BuildRocks(Group(root, "Rocks"));
        BuildDebris(Group(root, "Debris"));
        if (addBoundary) BuildBoundary(Group(root, "Boundary"));
        BuildSpawn(root);
        SetupEnvironment(root);

        // Вся геометрия статическая: это ускоряет отрисовку и подходит для запекания света
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            t.gameObject.isStatic = true;

        if (moveCamera && Camera.main != null)
        {
            Transform cam = Camera.main.transform;
            Undo.RecordObject(cam, "Move camera to spawn");
            cam.position = spawnPos + Vector3.up * 1.7f;
            cam.rotation = Quaternion.Euler(5f, 0f, 0f);
        }

        Undo.RegisterCreatedObjectUndo(rootGo, "Create basic location");
        Selection.activeGameObject = rootGo;
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();

        if (SceneView.lastActiveSceneView != null)
            SceneView.lastActiveSceneView.FrameSelected();

        Debug.Log("[BasicLocationGenerator] Локация создана. Не забудьте сохранить сцену (Ctrl+S).");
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

    // ================== ЗЕМЛЯ И ДОРОГА ==================
    void BuildGround(Transform parent)
    {
        // Верхняя грань земли находится на высоте y = 0
        Prim(PrimitiveType.Cube, "GroundPlate", parent,
             new Vector3(0f, -0.5f, 0f), new Vector3(size, 1f, size), matGround);
    }

    // Центральная линия дороги: плавно виляет вдоль оси Z
    float RoadX(float z)
    {
        return Mathf.Sin(z * 0.05f) * 8f;
    }

    void BuildRoad(Transform parent)
    {
        const float segLen = 8f;
        for (float z = -half + segLen * 0.5f; z < half; z += segLen)
        {
            float slope = Mathf.Cos(z * 0.05f) * 0.4f;
            float yaw = Mathf.Atan(slope) * Mathf.Rad2Deg;
            Prim(PrimitiveType.Cube, "RoadSegment", parent,
                 new Vector3(RoadX(z), 0.03f, z), new Vector3(4.5f, 0.06f, segLen + 1.2f),
                 matRoad, Quaternion.Euler(0f, yaw, 0f), false);
        }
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
        var centers = new List<Vector3> { ruinPos, campPos, RandomPoint(15f), RandomPoint(15f) };

        for (int i = 0; i < debrisCount; i++)
        {
            Vector3 c = centers[rng.Next(centers.Count)];
            float a = Rand(0f, 360f) * Mathf.Deg2Rad;
            float r = Rand(4f, 16f);
            Vector3 p = c + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);

            if (Mathf.Abs(p.x) > half - 2f || Mathf.Abs(p.z) > half - 2f) continue;
            if (Mathf.Abs(p.x - RoadX(p.z)) < 3f) continue;
            if (Vector2.Distance(new Vector2(p.x, p.z), new Vector2(ruinPos.x, ruinPos.z)) < 9f) continue;
            if (Vector2.Distance(new Vector2(p.x, p.z), new Vector2(campPos.x, campPos.z)) < 4f) continue;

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
            RenderSettings.fogDensity = 0.012f;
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

    bool IsFree(Vector3 p, float extra)
    {
        if (Mathf.Abs(p.x - RoadX(p.z)) < 3.5f + extra) return false;
        foreach (var k in keepouts)
        {
            if (Vector2.Distance(new Vector2(p.x, p.z), new Vector2(k.x, k.y)) < k.z + extra)
                return false;
        }
        return true;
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
        matWall   = GetMaterial("Loc_Wall",   new Color(0.55f, 0.53f, 0.50f));
        matFloor  = GetMaterial("Loc_Floor",  new Color(0.40f, 0.40f, 0.40f));
        matWood   = GetMaterial("Loc_Wood",   new Color(0.45f, 0.32f, 0.18f));
        matMetal  = GetMaterial("Loc_RustMetal", new Color(0.45f, 0.25f, 0.15f));
        matRock   = GetMaterial("Loc_Rock",   new Color(0.45f, 0.45f, 0.47f));
        matTrunk  = GetMaterial("Loc_Trunk",  new Color(0.28f, 0.20f, 0.12f));
        matLeafA  = GetMaterial("Loc_LeafDark",  new Color(0.12f, 0.30f, 0.14f));
        matLeafB  = GetMaterial("Loc_LeafOlive", new Color(0.20f, 0.34f, 0.12f));
        matDark   = GetMaterial("Loc_Ash",    new Color(0.10f, 0.10f, 0.10f));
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
