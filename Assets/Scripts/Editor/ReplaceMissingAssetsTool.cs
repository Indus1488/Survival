// Assets/Scripts/Editor/ReplaceMissingAssetsTool.cs
//
// Меню Survival -> Мир -> «Заменить объекты без ассетов».
// Работает с УЖЕ созданной сценой (повторно запускать генератор локации не нужно, он снёс бы ваши правки).
//
// Под три вида объектов в вашем списке ассетов нет подходящих моделей, поэтому они заменяются
// на то, под что модели есть (и которые менеджер моделей найдёт по имени):
//   Haystack (стог сена)          ->  Stump (пень, с добычей дерева; модели Scan Stump)
//   Pallet (поддон)               ->  Barrel (бочка; бочки из вашего списка)
//   ShippingContainer (контейнер) ->  Wreck_Car (брошенная машина; Abandoned Rusty Vehicles)
// Камни не затрагиваются. Замена встаёт на то же место и в ту же группу, что и старый объект.
// Изменение можно отменить через Ctrl+Z.

using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class ReplaceMissingAssetsTool
{
    const string MaterialsFolder = "Assets/Generated/Materials/";

    [MenuItem("Survival/Мир/Заменить объекты без ассетов (стога, поддоны, контейнеры)")]
    static void Run()
    {
        var hay = new List<Transform>();
        var pallets = new List<Transform>();
        var containers = new List<Transform>();

        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
        {
            if (EditorUtility.IsPersistent(t)) continue;
            if (t.name == "Haystack") hay.Add(t);
            else if (t.name == "Pallet") pallets.Add(t);
            else if (t.name == "ShippingContainer") containers.Add(t);
        }

        if (hay.Count + pallets.Count + containers.Count == 0)
        {
            EditorUtility.DisplayDialog("Замена объектов",
                "В открытой сцене нет объектов Haystack, Pallet и ShippingContainer. Возможно, они уже заменены.", "Ок");
            return;
        }

        var wood = AssetDatabase.LoadAssetAtPath<ItemData>("Assets/Data/Items/wood.asset");
        var trunkMat = LoadMat("Loc_Trunk");
        var metalMat = LoadMat("Loc_RustMetal");
        var darkMat = LoadMat("Loc_Ash");

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Замена объектов без ассетов");
        int group = Undo.GetCurrentGroup();

        var created = new List<GameObject>();

        foreach (var old in hay)
        {
            Vector3 p = old.localPosition;
            var go = MakeStump(old.parent, new Vector3(p.x, 0.25f, p.z), Pick(trunkMat, old), wood);
            created.Add(go);
            Undo.DestroyObjectImmediate(old.gameObject);
        }

        foreach (var old in pallets)
        {
            // Дно поддона остаётся на уровне пола: бочка высотой 1.1 м ставится на него
            float bottom = old.localPosition.y - old.localScale.y * 0.5f;
            Vector3 p = old.localPosition;
            var go = MakeBarrel(old.parent, new Vector3(p.x, bottom + 0.55f, p.z), Pick(metalMat, old));
            created.Add(go);
            Undo.DestroyObjectImmediate(old.gameObject);
        }

        int n = 0;
        foreach (var old in containers)
        {
            Vector3 p = old.localPosition;
            float yaw = old.localEulerAngles.y + (n % 2 == 0 ? 5f : -8f);
            Material body = old.GetComponent<Renderer>() != null ? old.GetComponent<Renderer>().sharedMaterial : metalMat;

            // Контейнер, стоявший сверху на других, ставим рядом на землю
            Vector3 pos = new Vector3(p.x, 0f, p.z);
            if (p.y > 2.5f) { pos.x += 4.5f; yaw = 40f; }

            created.Add(MakeCar(old.parent, pos, yaw, body, darkMat != null ? darkMat : body));
            Undo.DestroyObjectImmediate(old.gameObject);
            n++;
        }

        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Selection.objects = created.ToArray();

        string msg = "Заменено: стогов " + hay.Count + " на пни, поддонов " + pallets.Count + " на бочки, контейнеров " +
                     containers.Count + " на брошенные машины.\nТеперь в «Менеджер текстур и моделей» → Модели можно " +
                     "нажать «Все виды: найти модели по именам и заменить»: бочки (Barrel), пни (Stump) и машины (Wreck_Car) " +
                     "заменятся вашими ассетами.\nНе забудьте сохранить сцену (Ctrl+S).";
        Debug.Log("[Survival] " + msg);
        EditorUtility.DisplayDialog("Замена объектов", msg, "Ок");
    }

    // Материал из генератора, а если его нет, материал старого объекта
    static Material LoadMat(string name)
    {
        return AssetDatabase.LoadAssetAtPath<Material>(MaterialsFolder + name + ".mat");
    }

    static Material Pick(Material preferred, Transform old)
    {
        if (preferred != null) return preferred;
        var r = old.GetComponent<Renderer>();
        return r != null ? r.sharedMaterial : null;
    }

    static GameObject MakePrim(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale,
                               Material mat, Quaternion rot, bool collider)
    {
        var go = GameObject.CreatePrimitive(type);
        Undo.RegisterCreatedObjectUndo(go, "Создание " + name);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = rot;
        go.transform.localScale = scale;
        if (mat != null) go.GetComponent<Renderer>().sharedMaterial = mat;

        if (!collider)
        {
            var col = go.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);
        }
        return go;
    }

    // Пень: как в генераторе локации, с добычей дерева
    static GameObject MakeStump(Transform parent, Vector3 pos, Material mat, ItemData wood)
    {
        var go = MakePrim(PrimitiveType.Cylinder, "Stump", parent, pos, new Vector3(0.8f, 0.25f, 0.8f),
                          mat, Quaternion.identity, true);
        if (wood != null)
            go.AddComponent<ResourceNode>().Setup("Пень", "Рубить", wood, 3, 1, 2, DepleteStyle.Shrink);
        return go;
    }

    static GameObject MakeBarrel(Transform parent, Vector3 pos, Material mat)
    {
        return MakePrim(PrimitiveType.Cylinder, "Barrel", parent, pos, new Vector3(0.7f, 0.55f, 0.7f),
                        mat, Quaternion.identity, true);
    }

    // Машина из примитивов, как BuildCar в генераторе: группа Wreck_Car с кузовом, кабиной и колёсами
    static GameObject MakeCar(Transform parent, Vector3 pos, float yaw, Material body, Material dark)
    {
        var g = new GameObject("Wreck_Car");
        Undo.RegisterCreatedObjectUndo(g, "Создание машины");
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        g.transform.localRotation = Quaternion.Euler(Random.Range(-2f, 2f), yaw, Random.Range(-3f, 3f));

        MakePrim(PrimitiveType.Cube, "Body", g.transform, new Vector3(0f, 0.65f, 0f), new Vector3(1.9f, 0.7f, 4.2f),
                 body, Quaternion.identity, true);
        MakePrim(PrimitiveType.Cube, "Cabin", g.transform, new Vector3(0f, 1.2f, -0.2f), new Vector3(1.7f, 0.6f, 2.2f),
                 dark, Quaternion.identity, true);

        foreach (float x in new[] { -0.95f, 0.95f })
            foreach (float z in new[] { -1.4f, 1.4f })
                MakePrim(PrimitiveType.Cylinder, "Wheel", g.transform, new Vector3(x, 0.35f, z),
                         new Vector3(0.7f, 0.12f, 0.7f), dark, Quaternion.Euler(0f, 0f, 90f), false);
        return g;
    }
}
