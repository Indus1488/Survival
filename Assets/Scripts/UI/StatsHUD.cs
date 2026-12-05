// Assets/Scripts/UI/StatsHUD.cs
//
// Интерфейс характеристик в стиле Rust (на IMGUI, как остальной интерфейс проекта):
//   - справа внизу три полоски: здоровье, голод (калории), жажда (вода),
//     тёмная плашка, значок слева, число на полоске;
//   - когда значение ниже 25%, полоска и значок мигают;
//   - красная вспышка по краям экрана при уроне и пульсация при низком здоровье;
//   - экран смерти с кнопкой «Возродиться» (или клавиша R).
// Значки рисуются кодом, внешние файлы не нужны.
// Вешается на Capsule (объект игрока) вместе с PlayerStats.

using System;
using UnityEngine;
using UnityEngine.InputSystem;

public class StatsHUD : MonoBehaviour
{
    public PlayerStats stats;

    [Header("Положение (размеры для экрана высотой 1080, дальше масштабируются сами)")]
    public float margin = 28f;
    public float rowWidth = 270f;
    public float rowHeight = 36f;
    public float rowSpacing = 6f;

    [Header("Поведение")]
    [Range(0f, 1f)] public float lowThreshold = 0.25f;
    public bool damageFlash = true;
    public Key respawnKey = Key.R;

    [Header("Цвета")]
    public Color healthColor = new Color(0.80f, 0.27f, 0.20f);
    public Color hungerColor = new Color(0.86f, 0.62f, 0.18f);
    public Color thirstColor = new Color(0.27f, 0.62f, 0.86f);

    Texture2D heartIcon, foodIcon, dropIcon, vignette, buttonNormal, buttonHover;
    GUIStyle valueStyle, titleStyle, subtitleStyle, hintStyle, buttonStyle;
    int styleHeight;
    float flash;
    bool respawnRequested;

    void Awake()
    {
        if (stats == null) stats = GetComponent<PlayerStats>();
    }

    void OnEnable()
    {
        if (stats != null)
        {
            stats.Damaged += OnDamaged;
            stats.Respawned += OnRespawned;
        }
    }

    void OnDisable()
    {
        if (stats != null)
        {
            stats.Damaged -= OnDamaged;
            stats.Respawned -= OnRespawned;
        }
    }

    void OnDamaged(float amount, string cause)
    {
        if (!damageFlash) return;
        flash = Mathf.Max(flash, Mathf.Clamp(0.30f + amount / 45f, 0.30f, 0.85f));
    }

    void OnRespawned()
    {
        flash = 0f;
        respawnRequested = false;
    }

    void Update()
    {
        flash = Mathf.MoveTowards(flash, 0f, Time.unscaledDeltaTime * 1.3f);

        if (stats == null || !stats.IsDead) return;

        // Возрождение: кнопка (через флаг, чтобы не менять объекты посреди OnGUI) или клавиша
        bool canRespawn = Time.time - stats.DeathTime >= 1.5f;
        var keyboard = Keyboard.current;
        if (canRespawn && keyboard != null && keyboard[respawnKey].wasPressedThisFrame)
            respawnRequested = true;

        if (respawnRequested)
        {
            respawnRequested = false;
            stats.Respawn();
        }
    }

    // ================== ОТРИСОВКА ==================
    void OnGUI()
    {
        if (stats == null) return;
        EnsureResources();

        float s = Screen.height / 1080f;
        bool repaint = Event.current.type == EventType.Repaint;

        if (repaint) DrawVignette();
        if (!stats.IsDead && repaint) DrawStats(s);
        if (stats.IsDead) DrawDeathScreen(s, repaint);
    }

    void DrawStats(float s)
    {
        float w = Screen.width;
        float h = Screen.height;
        float rw = rowWidth * s;
        float rh = rowHeight * s;
        float gap = rowSpacing * s;
        float m = margin * s;

        float x = w - m - rw;
        float y = h - m - (rh * 3f + gap * 2f);

        DrawBar(new Rect(x, y, rw, rh), stats.Health, stats.maxHealth, healthColor, heartIcon, s);
        DrawBar(new Rect(x, y + rh + gap, rw, rh), stats.Hunger, stats.maxHunger, hungerColor, foodIcon, s);
        DrawBar(new Rect(x, y + (rh + gap) * 2f, rw, rh), stats.Thirst, stats.maxThirst, thirstColor, dropIcon, s);
    }

    void DrawBar(Rect r, float value, float max, Color col, Texture2D icon, float s)
    {
        float frac = Mathf.Clamp01(value / Mathf.Max(0.0001f, max));
        bool low = frac <= lowThreshold;
        float pulse = low ? 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 6f) : 0f;

        // Квадрат со значком
        var iconRect = new Rect(r.x, r.y, r.height, r.height);
        Fill(iconRect, new Color(0f, 0f, 0f, 0.62f));

        Color iconColor = Color.Lerp(Color.Lerp(col, Color.white, 0.35f), new Color(1f, 0.25f, 0.2f), pulse);
        float pad = 7f * s;
        GUI.color = iconColor;
        GUI.DrawTexture(new Rect(iconRect.x + pad, iconRect.y + pad, iconRect.width - pad * 2f, iconRect.height - pad * 2f), icon);
        GUI.color = Color.white;

        // Тёмная подложка полоски (оттенок цвета характеристики)
        var barRect = new Rect(r.x + r.height + 3f * s, r.y, r.width - r.height - 3f * s, r.height);
        Fill(barRect, new Color(col.r * 0.18f, col.g * 0.18f, col.b * 0.18f, 0.72f));

        // Заполнение
        float inset = 2f * s;
        var fill = new Rect(barRect.x + inset, barRect.y + inset, (barRect.width - inset * 2f) * frac, barRect.height - inset * 2f);
        Color fillColor = Color.Lerp(col, Color.white, pulse * 0.3f);
        Fill(fill, fillColor);
        Fill(new Rect(fill.x, fill.y, fill.width, Mathf.Max(1f, fill.height * 0.28f)), new Color(1f, 1f, 1f, 0.13f));

        // Число справа
        var textRect = new Rect(barRect.x, barRect.y, barRect.width - 10f * s, barRect.height);
        GUI.color = new Color(0f, 0f, 0f, 0.7f);
        GUI.Label(new Rect(textRect.x + 1.5f, textRect.y + 1.5f, textRect.width, textRect.height), Mathf.CeilToInt(value).ToString(), valueStyle);
        GUI.color = Color.white;
        GUI.Label(textRect, Mathf.CeilToInt(value).ToString(), valueStyle);
    }

    void DrawVignette()
    {
        float lowAlpha = 0f;
        if (!stats.IsDead && stats.HealthNormalized <= lowThreshold)
        {
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 4f);
            lowAlpha = (0.18f + 0.22f * pulse) * (1f - stats.HealthNormalized / Mathf.Max(0.01f, lowThreshold) * 0.5f);
        }

        float alpha = Mathf.Max(flash, lowAlpha);
        if (alpha <= 0.01f) return;

        GUI.color = new Color(0.75f, 0.04f, 0.03f, Mathf.Clamp01(alpha));
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), vignette, ScaleMode.StretchToFill);
        GUI.color = Color.white;
    }

    void DrawDeathScreen(float s, bool repaint)
    {
        float w = Screen.width;
        float h = Screen.height;
        float t = Time.time - stats.DeathTime;

        if (repaint)
        {
            GUI.color = new Color(0f, 0f, 0f, Mathf.Clamp01(t / 1.0f) * 0.78f);
            GUI.DrawTexture(new Rect(0f, 0f, w, h), Texture2D.whiteTexture);
            GUI.color = Color.white;

            float textAlpha = Mathf.Clamp01((t - 0.3f) / 0.8f);
            GUI.color = new Color(1f, 1f, 1f, textAlpha);

            GUI.Label(new Rect(0f, h * 0.30f, w, 110f * s), "ВЫ УМЕРЛИ", titleStyle);
            if (!string.IsNullOrEmpty(stats.DeathCause))
                GUI.Label(new Rect(0f, h * 0.30f + 105f * s, w, 40f * s), "Причина: " + stats.DeathCause, subtitleStyle);
            GUI.color = Color.white;
        }

        if (t < 1.5f) return;

        float bw = 300f * s;
        float bh = 56f * s;
        var buttonRect = new Rect((w - bw) / 2f, h * 0.30f + 190f * s, bw, bh);

        if (GUI.Button(buttonRect, "ВОЗРОДИТЬСЯ", buttonStyle))
            respawnRequested = true;

        GUI.Label(new Rect(0f, buttonRect.yMax + 10f * s, w, 30f * s), "или нажмите " + respawnKey, hintStyle);
    }

    // ================== РЕСУРСЫ ==================
    void Fill(Rect r, Color c)
    {
        GUI.color = c;
        GUI.DrawTexture(r, Texture2D.whiteTexture);
        GUI.color = Color.white;
    }

    void EnsureResources()
    {
        if (heartIcon == null)
        {
            heartIcon = MakeIcon(64, Heart);
            foodIcon = MakeIcon(64, Apple);
            dropIcon = MakeIcon(64, Drop);
            vignette = MakeVignette(128);
            buttonNormal = SolidTexture(new Color(0.62f, 0.18f, 0.14f, 0.95f));
            buttonHover = SolidTexture(new Color(0.80f, 0.26f, 0.20f, 1f));
        }

        if (valueStyle == null || styleHeight != Screen.height)
        {
            styleHeight = Screen.height;
            float s = Screen.height / 1080f;

            valueStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(20f * s),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleRight,
                wordWrap = false
            };
            valueStyle.normal.textColor = Color.white;

            titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(84f * s),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            titleStyle.normal.textColor = new Color(0.9f, 0.25f, 0.2f);

            subtitleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(26f * s),
                alignment = TextAnchor.MiddleCenter
            };
            subtitleStyle.normal.textColor = new Color(0.85f, 0.85f, 0.85f);

            hintStyle = new GUIStyle(subtitleStyle) { fontSize = Mathf.RoundToInt(18f * s) };
            hintStyle.normal.textColor = new Color(0.65f, 0.65f, 0.65f);

            buttonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = Mathf.RoundToInt(24f * s),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                border = new RectOffset(0, 0, 0, 0)
            };
            buttonStyle.normal.background = buttonNormal;
            buttonStyle.hover.background = buttonHover;
            buttonStyle.active.background = buttonHover;
            buttonStyle.normal.textColor = Color.white;
            buttonStyle.hover.textColor = Color.white;
            buttonStyle.active.textColor = Color.white;
        }
    }

    static Texture2D SolidTexture(Color c)
    {
        var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        tex.SetPixel(0, 0, c);
        tex.Apply();
        return tex;
    }

    // Круговой градиент: прозрачный центр, плотные края (для красной вспышки)
    static Texture2D MakeVignette(int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;

        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size * 2f - 1f;
                float v = (y + 0.5f) / size * 2f - 1f;
                float d = Mathf.Sqrt(u * u + v * v) / 1.4142f;          // 0 в центре, 1 в углах
                float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 1f, d));
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * a * 255f));
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply();
        return tex;
    }

    // Рисует белый значок по функции «точка (u,v) внутри фигуры?», u и v от -1 до 1, v вверх
    static Texture2D MakeIcon(int size, Func<float, float, bool> inside)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;

        const int samples = 3;
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int hits = 0;
                for (int sy = 0; sy < samples; sy++)
                {
                    for (int sx = 0; sx < samples; sx++)
                    {
                        float u = (x + (sx + 0.5f) / samples) / size * 2f - 1f;
                        float v = (y + (sy + 0.5f) / samples) / size * 2f - 1f;
                        if (inside(u, v)) hits++;
                    }
                }
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(255 * hits / (samples * samples)));
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply();
        return tex;
    }

    static bool Heart(float u, float v)
    {
        float x = u * 1.25f;
        float y = v * 1.2f + 0.1f;
        float a = x * x + y * y - 1f;
        return a * a * a - x * x * y * y * y <= 0f;
    }

    static bool Drop(float u, float v)
    {
        bool circle = u * u + (v + 0.3f) * (v + 0.3f) <= 0.55f * 0.55f;
        bool cone = v >= -0.3f && v <= 0.95f && Mathf.Abs(u) <= 0.55f * (0.95f - v) / 1.25f;
        return circle || cone;
    }

    static bool Apple(float u, float v)
    {
        bool body = u * u + (v + 0.12f) * (v + 0.12f) <= 0.62f * 0.62f;
        bool dent = u * u + (v - 0.52f) * (v - 0.52f) <= 0.15f * 0.15f;
        bool stem = Mathf.Abs(u) <= 0.05f && v >= 0.38f && v <= 0.82f;

        // Листик: повёрнутый эллипс
        float lu = u - 0.22f;
        float lv = v - 0.72f;
        const float c = 0.819f, sn = 0.574f;   // поворот на 35 градусов
        float ru = lu * c + lv * sn;
        float rv = -lu * sn + lv * c;
        bool leaf = (ru * ru) / (0.26f * 0.26f) + (rv * rv) / (0.11f * 0.11f) <= 1f;

        return (body && !dent) || stem || leaf;
    }
}
