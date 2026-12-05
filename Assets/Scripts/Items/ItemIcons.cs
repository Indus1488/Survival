using System.Collections.Generic;
using UnityEngine;

// Иконки предметов для интерфейса.
//
// Если у предмета задано поле Icon (Sprite), берётся оно. Если нет, рисуется временная
// иконка-заглушка кодом (топор, кирка, копьё, камень, бревно, консервы, бутылка, бинт...).
// Когда появятся настоящие картинки, достаточно назначить их в поле Icon у ItemData,
// заглушки перестанут использоваться сами. Ничего другого менять не нужно.
public static class ItemIcons
{
    const int Size = 96;

    static readonly Dictionary<string, Texture2D> cache = new Dictionary<string, Texture2D>();

    // Иконка предмета (всегда возвращает текстуру, для пустого предмета null)
    public static Texture GetTexture(ItemData item, out Rect uv)
    {
        uv = new Rect(0f, 0f, 1f, 1f);
        if (item == null) return null;

        if (item.icon != null && item.icon.texture != null)
        {
            var tex = item.icon.texture;
            var r = item.icon.textureRect;
            uv = new Rect(r.x / tex.width, r.y / tex.height, r.width / tex.width, r.height / tex.height);
            return tex;
        }

        return GetPlaceholder(KindFor(item), item);
    }

    // Бледный силуэт для пустого слота экипировки
    public static Texture GetSlotGlyph(EquipmentSlotType type)
    {
        switch (type)
        {
            case EquipmentSlotType.Primary: return GetPlaceholder("wooden_spear", null);
            case EquipmentSlotType.Secondary: return GetPlaceholder("sharpened_stick", null);
            case EquipmentSlotType.Tool: return GetPlaceholder("stone_axe", null);
            default: return GetPlaceholder("generic", null);
        }
    }

    // Какой рисунок подходит предмету: по id, а если id незнакомый, по свойствам
    static string KindFor(ItemData item)
    {
        switch (item.id)
        {
            case "wood":
            case "stone":
            case "sharpened_stick":
            case "wooden_spear":
            case "stone_axe":
            case "stone_pickaxe":
            case "canned_food":
            case "water_bottle":
            case "bandage":
                return item.id;
        }

        if (item.IsConsumable)
        {
            if (item.healthRestore > 0f) return "bandage";
            if (item.thirstRestore > 0f) return "water_bottle";
            return "canned_food";
        }
        if (item.isMeleeWeapon) return "wooden_spear";
        return "generic";
    }

    static Texture2D GetPlaceholder(string kind, ItemData item)
    {
        string key = kind == "generic" && item != null ? "generic:" + item.id : kind;
        Texture2D tex;
        if (cache.TryGetValue(key, out tex) && tex != null) return tex;

        tex = Render(kind, item != null ? item.id : "slot");
        cache[key] = tex;
        return tex;
    }

    // ================== РИСОВАНИЕ ==================

    delegate float Shape(float x, float y);   // расстояние до фигуры в пикселях, <0 внутри

    class Layer
    {
        public Shape shape;
        public Color color;
    }

    static Texture2D Render(string kind, string seed)
    {
        var layers = new List<Layer>();
        Build(kind, seed, layers);

        var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.hideFlags = HideFlags.HideAndDontSave;

        var pixels = new Color[Size * Size];
        for (int py = 0; py < Size; py++)
        {
            for (int px = 0; px < Size; px++)
            {
                float x = px + 0.5f;
                float y = py + 0.5f;
                Color o = new Color(0f, 0f, 0f, 0f);

                foreach (var l in layers)
                {
                    float cov = Mathf.Clamp01(0.5f - l.shape(x, y)) * l.color.a;
                    if (cov <= 0f) continue;
                    float a = cov + o.a * (1f - cov);
                    o.r = (l.color.r * cov + o.r * o.a * (1f - cov)) / a;
                    o.g = (l.color.g * cov + o.g * o.a * (1f - cov)) / a;
                    o.b = (l.color.b * cov + o.b * o.a * (1f - cov)) / a;
                    o.a = a;
                }
                pixels[py * Size + px] = o;
            }
        }

        tex.SetPixels(pixels);
        tex.Apply(false, true);
        return tex;
    }

    static void Add(List<Layer> list, Shape s, Color c)
    {
        list.Add(new Layer { shape = s, color = c });
    }

    static Color C(float r, float g, float b, float a = 1f) { return new Color(r, g, b, a); }

    // Координаты рисунка: 0..96, начало слева снизу
    static void Build(string kind, string seed, List<Layer> L)
    {
        Color wood = C(0.55f, 0.36f, 0.2f);
        Color woodLight = C(0.7f, 0.5f, 0.3f);
        Color woodDark = C(0.38f, 0.24f, 0.13f);
        Color rock = C(0.58f, 0.6f, 0.62f);
        Color rockDark = C(0.38f, 0.4f, 0.43f);
        Color shadow = C(0f, 0f, 0f, 0.28f);

        switch (kind)
        {
            case "wood":
                Add(L, Capsule(14, 34, 82, 40, 11), shadow);
                Add(L, Capsule(12, 30, 80, 36, 11), woodDark);
                Add(L, Capsule(12, 32, 80, 38, 9), wood);
                Add(L, Circle(80, 36, 8), woodLight);
                Add(L, Circle(80, 36, 4.5f), C(0.62f, 0.42f, 0.24f));
                Add(L, Capsule(20, 62, 74, 66, 10), woodDark);
                Add(L, Capsule(20, 64, 74, 68, 8), wood);
                Add(L, Circle(74, 66, 7), woodLight);
                Add(L, Circle(74, 66, 3.8f), C(0.62f, 0.42f, 0.24f));
                break;

            case "stone":
                Add(L, Poly(new[] { 14f, 26f, 34f, 12f, 66f, 14f, 84f, 34f, 78f, 62f, 54f, 78f, 26f, 68f, 12f, 48f }), rockDark);
                Add(L, Poly(new[] { 18f, 30f, 36f, 18f, 64f, 20f, 78f, 36f, 72f, 58f, 52f, 70f, 28f, 62f, 18f, 46f }), rock);
                Add(L, Poly(new[] { 28f, 54f, 40f, 66f, 54f, 66f, 44f, 52f }), C(0.75f, 0.77f, 0.79f, 0.8f));
                break;

            case "sharpened_stick":
                Add(L, Capsule(24, 20, 70, 66, 6.5f), shadow);
                Add(L, Capsule(22, 22, 66, 66, 5.5f), woodDark);
                Add(L, Capsule(22, 22, 66, 66, 4f), wood);
                Add(L, Poly(new[] { 62f, 62f, 70f, 70f, 82f, 84f }), woodLight);
                break;

            case "wooden_spear":
                Add(L, Capsule(14, 14, 72, 72, 4.5f), woodDark);
                Add(L, Capsule(14, 14, 72, 72, 3f), wood);
                Add(L, Poly(new[] { 66f, 76f, 76f, 66f, 86f, 88f }), rockDark);
                Add(L, Poly(new[] { 68f, 76f, 76f, 68f, 84f, 84f }), rock);
                break;

            case "stone_axe":
                Add(L, Capsule(18, 16, 68, 70, 5f), woodDark);
                Add(L, Capsule(18, 16, 68, 70, 3.4f), wood);
                Add(L, Poly(new[] { 50f, 62f, 66f, 78f, 82f, 70f, 86f, 52f, 70f, 46f }), rockDark);
                Add(L, Poly(new[] { 54f, 62f, 66f, 74f, 78f, 68f, 80f, 54f, 68f, 50f }), rock);
                Add(L, Poly(new[] { 70f, 74f, 78f, 68f, 80f, 56f, 76f, 60f }), C(0.8f, 0.82f, 0.84f, 0.8f));
                break;

            case "stone_pickaxe":
                Add(L, Capsule(18, 14, 70, 66, 5f), woodDark);
                Add(L, Capsule(18, 14, 70, 66, 3.4f), wood);
                Add(L, Poly(new[] { 26f, 62f, 44f, 78f, 70f, 80f, 86f, 66f, 66f, 70f, 50f, 68f, 40f, 58f }), rockDark);
                Add(L, Poly(new[] { 30f, 62f, 46f, 74f, 68f, 76f, 80f, 66f, 66f, 72f, 50f, 70f, 40f, 61f }), rock);
                break;

            case "canned_food":
                Add(L, Box(24, 12, 72, 70, 5), shadow);
                Add(L, Box(22, 14, 70, 68, 5), C(0.62f, 0.64f, 0.67f));
                Add(L, Box(22, 32, 70, 54, 0), C(0.78f, 0.22f, 0.18f));
                Add(L, Box(22, 36, 70, 38, 0), C(0.95f, 0.8f, 0.3f));
                Add(L, Ellipse(48, 72, 26, 7), C(0.86f, 0.88f, 0.9f));
                Add(L, Ellipse(48, 72, 19, 4.5f), C(0.66f, 0.68f, 0.7f));
                Add(L, Box(26, 16, 30, 66, 0), C(1f, 1f, 1f, 0.18f));
                break;

            case "water_bottle":
                Add(L, Box(34, 10, 62, 64, 8), C(0.25f, 0.55f, 0.85f, 0.9f));
                Add(L, Box(38, 60, 58, 72, 4), C(0.3f, 0.6f, 0.9f, 0.9f));
                Add(L, Box(40, 70, 56, 82, 2), C(0.2f, 0.25f, 0.3f));
                Add(L, Box(38, 14, 58, 40, 5), C(0.55f, 0.82f, 1f, 0.9f));
                Add(L, Box(38, 18, 42, 60, 2), C(1f, 1f, 1f, 0.35f));
                break;

            case "bandage":
                Add(L, Box(14, 30, 82, 66, 14), shadow);
                Add(L, Box(12, 32, 80, 64, 14), C(0.93f, 0.93f, 0.9f));
                Add(L, Box(12, 42, 80, 54, 0), C(0.85f, 0.85f, 0.82f));
                Add(L, Box(40, 22, 56, 74, 3), C(0.82f, 0.12f, 0.12f));
                Add(L, Box(24, 40, 72, 56, 3), C(0.82f, 0.12f, 0.12f));
                break;

            default:
                int h = Mathf.Abs(seed.GetHashCode());
                Color c = Color.HSVToRGB((h % 360) / 360f, 0.45f, 0.8f);
                Add(L, Poly(new[] { 48f, 10f, 86f, 48f, 48f, 86f, 10f, 48f }), new Color(c.r * 0.6f, c.g * 0.6f, c.b * 0.6f));
                Add(L, Poly(new[] { 48f, 18f, 78f, 48f, 48f, 78f, 18f, 48f }), c);
                Add(L, Poly(new[] { 48f, 26f, 56f, 48f, 48f, 70f, 40f, 48f }), C(1f, 1f, 1f, 0.3f));
                break;
        }
    }

    // ---------- фигуры (расстояние со знаком в пикселях) ----------

    static Shape Circle(float cx, float cy, float r)
    {
        return (x, y) => Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) - r;
    }

    static Shape Ellipse(float cx, float cy, float rx, float ry)
    {
        return (x, y) =>
        {
            float dx = (x - cx) / rx, dy = (y - cy) / ry;
            return (Mathf.Sqrt(dx * dx + dy * dy) - 1f) * Mathf.Min(rx, ry);
        };
    }

    static Shape Capsule(float ax, float ay, float bx, float by, float r)
    {
        return (x, y) =>
        {
            float abx = bx - ax, aby = by - ay;
            float t = Mathf.Clamp01(((x - ax) * abx + (y - ay) * aby) / (abx * abx + aby * aby));
            float dx = x - (ax + abx * t), dy = y - (ay + aby * t);
            return Mathf.Sqrt(dx * dx + dy * dy) - r;
        };
    }

    // Прямоугольник со скруглением
    static Shape Box(float x0, float y0, float x1, float y1, float round)
    {
        float cx = (x0 + x1) * 0.5f, cy = (y0 + y1) * 0.5f;
        float hx = (x1 - x0) * 0.5f - round, hy = (y1 - y0) * 0.5f - round;
        return (x, y) =>
        {
            float dx = Mathf.Abs(x - cx) - hx, dy = Mathf.Abs(y - cy) - hy;
            float ox = Mathf.Max(dx, 0f), oy = Mathf.Max(dy, 0f);
            return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(dx, dy), 0f) - round;
        };
    }

    // Многоугольник: пары x,y подряд
    static Shape Poly(float[] pts)
    {
        int n = pts.Length / 2;
        return (x, y) =>
        {
            float minD = float.MaxValue;
            bool inside = false;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                float xi = pts[i * 2], yi = pts[i * 2 + 1], xj = pts[j * 2], yj = pts[j * 2 + 1];
                if (((yi > y) != (yj > y)) && (x < (xj - xi) * (y - yi) / (yj - yi) + xi)) inside = !inside;

                float ex = xj - xi, ey = yj - yi;
                float t = Mathf.Clamp01(((x - xi) * ex + (y - yi) * ey) / (ex * ex + ey * ey));
                float dx = x - (xi + ex * t), dy = y - (yi + ey * t);
                float d = dx * dx + dy * dy;
                if (d < minD) minD = d;
            }
            float dist = Mathf.Sqrt(minD);
            return inside ? -dist : dist;
        };
    }
}
