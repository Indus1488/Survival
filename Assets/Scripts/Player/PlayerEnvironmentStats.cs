// Assets/Scripts/Player/PlayerEnvironmentStats.cs
//
// Температура и радиация игрока + простой интерфейс. Вешается на Capsule (объект игрока)
// рядом с PlayerStats. Сам PlayerStats не меняется: урон и жажда идут через его
// публичные TakeDamage и AddWater.
//
// Температура: воздух зависит от времени суток и погоды, плюс жара от HazardZone.
// Температура игрока плавно подстраивается под воздух. Выше "Overheat Start"
// начинается перегрев: расход жажды растёт, здоровье падает. Чем жарче, тем сильнее.
//
// Радиация: набирается в зонах HazardZone, потом медленно спадает вне зоны.
// Выше "Radiation Damage Start" здоровье падает. Радиацию снижают RemoveRadiation
// (для будущих таблеток) и возрождение.
//
// Отладка (редактор и Development Build): F6 +25 радиации, F8 -25 радиации,
// F7 включить или выключить сильную жару (+40 градусов).

using UnityEngine;
using UnityEngine.InputSystem;
using SurvivalEnvironment;

public class PlayerEnvironmentStats : MonoBehaviour
{
    [Header("Ссылки (если пусто — найдутся сами)")]
    public PlayerStats stats;
    public DayNightCycle dayNight;
    public WeatherController weather;

    [Header("Температура воздуха, °C")]
    public float nightTemperature = 12f;
    public float dayTemperature = 24f;
    public float rainOffset = -6f;
    public float cloudyOffset = -2f;
    public float fogOffset = -3f;
    [Tooltip("Как быстро температура игрока догоняет воздух, градусов в секунду.")]
    [Min(0.1f)] public float adaptSpeed = 1.5f;

    [Header("Перегрев")]
    [Tooltip("Выше этой температуры начинается перегрев.")]
    public float overheatStart = 35f;
    [Tooltip("При этой температуре перегрев максимальный.")]
    public float overheatMax = 50f;
    [Tooltip("Урон здоровью в секунду при максимальном перегреве.")]
    [Min(0f)] public float heatDamagePerSecond = 1.5f;
    [Tooltip("Дополнительный расход жажды в секунду при максимальном перегреве.")]
    [Min(0f)] public float heatThirstPerSecond = 0.5f;

    [Header("Радиация")]
    [Min(1f)] public float maxRadiation = 100f;
    [Tooltip("Насколько радиация спадает в секунду вне зоны.")]
    [Min(0f)] public float radiationDecayPerSecond = 0.15f;
    [Tooltip("Выше этого значения радиации начинается урон здоровью.")]
    public float radiationDamageStart = 30f;
    [Tooltip("Урон здоровью в секунду при максимальной радиации.")]
    [Min(0f)] public float radiationDamagePerSecond = 2f;

    [Header("Интерфейс")]
    public bool showHud = true;
    [Tooltip("Отступ от правого нижнего угла (в пикселях при высоте экрана 1080).")]
    public Vector2 hudOffset = new Vector2(24f, 24f);

    [Header("Отладка")]
    public bool debugKeys = true;

    // ---------- Состояние ----------
    public float AmbientTemperature { get; private set; }
    public float Temperature { get; private set; }
    public float Radiation { get; private set; }

    public float Radiation01 { get { return Mathf.Clamp01(Radiation / maxRadiation); } }
    public float HeatSeverity
    {
        get { return Mathf.Clamp01((Temperature - overheatStart) / Mathf.Max(0.1f, overheatMax - overheatStart)); }
    }
    public float RadiationSeverity
    {
        get { return Mathf.Clamp01((Radiation - radiationDamageStart) / Mathf.Max(0.1f, maxRadiation - radiationDamageStart)); }
    }
    public bool IsOverheating { get { return HeatSeverity > 0f; } }
    public bool IsIrradiated { get { return RadiationSeverity > 0f; } }

    bool initialized;
    bool debugHeat;
    float heatAccum, radAccum, tickTimer;

    GUIStyle labelStyle;
    int styleHeight;

    void Awake()
    {
        if (stats == null) stats = GetComponent<PlayerStats>();
    }

    void Start()
    {
        if (dayNight == null) dayNight = FindAnyObjectByType<DayNightCycle>();
        if (weather == null) weather = FindAnyObjectByType<WeatherController>();
    }

    void OnEnable()
    {
        if (stats != null) stats.Respawned += OnRespawned;
    }

    void OnDisable()
    {
        if (stats != null) stats.Respawned -= OnRespawned;
    }

    void OnRespawned()
    {
        Radiation = 0f;
        heatAccum = radAccum = tickTimer = 0f;
        debugHeat = false;
        initialized = false;   // температура снова станет равной воздуху
    }

    // ================== ПУБЛИЧНЫЙ ИНТЕРФЕЙС ==================
    public void AddRadiation(float amount)
    {
        Radiation = Mathf.Clamp(Radiation + amount, 0f, maxRadiation);
    }

    /// <summary>Снижает радиацию (таблетки, душ и т.п.).</summary>
    public void RemoveRadiation(float amount)
    {
        Radiation = Mathf.Clamp(Radiation - amount, 0f, maxRadiation);
    }

    // ================== ОБНОВЛЕНИЕ ==================
    void Update()
    {
        HandleDebugKeys();

        if (stats == null || stats.IsDead) return;

        float dt = Time.deltaTime;
        Vector3 pos = transform.position;

        // ----- Температура -----
        float daylight = dayNight != null ? Mathf.Clamp01(dayNight.DaylightFactor) : 1f;
        float ambient = Mathf.Lerp(nightTemperature, dayTemperature, daylight);
        ambient += WeatherOffset();
        ambient += HazardZone.TemperatureAt(pos);
        if (debugHeat) ambient += 40f;
        AmbientTemperature = ambient;

        if (!initialized)
        {
            Temperature = ambient;
            initialized = true;
        }
        Temperature = Mathf.MoveTowards(Temperature, ambient, adaptSpeed * dt);

        float heat = HeatSeverity;
        if (heat > 0f)
        {
            stats.AddWater(-heatThirstPerSecond * heat * dt);   // жажда растёт быстрее
            heatAccum += heatDamagePerSecond * heat * dt;
        }

        // ----- Радиация -----
        float inflow = HazardZone.RadiationAt(pos);
        if (inflow > 0f) Radiation += inflow * dt;
        else Radiation -= radiationDecayPerSecond * dt;
        Radiation = Mathf.Clamp(Radiation, 0f, maxRadiation);

        float rad = RadiationSeverity;
        if (rad > 0f) radAccum += radiationDamagePerSecond * rad * dt;

        // Урон отдаём раз в секунду, чтобы не сыпать событиями Damaged каждый кадр
        tickTimer += dt;
        if (tickTimer >= 1f)
        {
            tickTimer = 0f;
            if (heatAccum > 0f) { stats.TakeDamage(heatAccum, "Перегрев"); heatAccum = 0f; }
            if (stats.IsDead) return;
            if (radAccum > 0f) { stats.TakeDamage(radAccum, "Радиация"); radAccum = 0f; }
        }
    }

    float WeatherOffset()
    {
        if (weather == null) return 0f;
        switch (weather.ActiveWeather)
        {
            case WeatherType.Rain: return rainOffset;
            case WeatherType.Cloudy: return cloudyOffset;
            case WeatherType.Fog: return fogOffset;
            default: return 0f;
        }
    }

    void HandleDebugKeys()
    {
        if (!debugKeys || !Debug.isDebugBuild || Keyboard.current == null) return;

        if (Keyboard.current[Key.F6].wasPressedThisFrame) AddRadiation(25f);
        if (Keyboard.current[Key.F8].wasPressedThisFrame) RemoveRadiation(25f);
        if (Keyboard.current[Key.F7].wasPressedThisFrame) debugHeat = !debugHeat;
    }

    // ================== ИНТЕРФЕЙС ==================
    void OnGUI()
    {
        if (!showHud || stats == null || stats.IsDead || Event.current.type != EventType.Repaint) return;

        float s = Screen.height / 1080f;
        if (labelStyle == null || styleHeight != Screen.height)
        {
            styleHeight = Screen.height;
            labelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.Max(12, Mathf.RoundToInt(18f * s)),
                alignment = TextAnchor.MiddleLeft
            };
        }

        float w = 240f * s;
        float h = 14f * s;
        float rowH = 44f * s;
        float x = Screen.width - w - hudOffset.x * s;
        float yBottom = Screen.height - hudOffset.y * s;

        // Радиация (нижняя строка) и температура (над ней)
        DrawRow(x, yBottom - rowH, w, h, s,
                "Радиация  " + Mathf.RoundToInt(Radiation) + "/" + Mathf.RoundToInt(maxRadiation),
                Radiation01, Color.Lerp(new Color(0.3f, 0.8f, 0.25f), new Color(0.9f, 0.2f, 0.15f), RadiationSeverity),
                IsIrradiated ? "РАДИАЦИЯ" : null);

        float tNorm = Mathf.InverseLerp(-10f, 60f, Temperature);
        Color tColor = Temperature < 5f ? new Color(0.35f, 0.6f, 0.95f)
                     : Color.Lerp(new Color(0.9f, 0.75f, 0.2f), new Color(0.9f, 0.2f, 0.15f), HeatSeverity);
        DrawRow(x, yBottom - rowH * 2f, w, h, s,
                "Температура  " + Mathf.RoundToInt(Temperature) + " °C",
                tNorm, tColor, IsOverheating ? "ПЕРЕГРЕВ" : null);

        GUI.color = Color.white;
    }

    void DrawRow(float x, float y, float w, float h, float s, string text, float fill, Color color, string warning)
    {
        // Подпись с тенью
        GUI.color = new Color(0f, 0f, 0f, 0.8f);
        GUI.Label(new Rect(x + 1.5f, y - 20f * s + 1.5f, w, 22f * s), text, labelStyle);
        GUI.color = Color.white;
        GUI.Label(new Rect(x, y - 20f * s, w, 22f * s), text, labelStyle);

        // Полоска
        GUI.color = new Color(0f, 0f, 0f, 0.65f);
        GUI.DrawTexture(new Rect(x - 2f * s, y + 4f * s - 2f * s, w + 4f * s, h + 4f * s), Texture2D.whiteTexture);
        GUI.color = color;
        GUI.DrawTexture(new Rect(x, y + 4f * s, w * Mathf.Clamp01(fill), h), Texture2D.whiteTexture);

        // Предупреждение мигает справа
        if (!string.IsNullOrEmpty(warning) && Mathf.Repeat(Time.time, 1f) < 0.6f)
        {
            GUI.color = new Color(1f, 0.3f, 0.2f);
            var right = new GUIStyle(labelStyle) { alignment = TextAnchor.MiddleRight, fontStyle = FontStyle.Bold };
            GUI.Label(new Rect(x, y - 20f * s, w, 22f * s), warning, right);
        }
    }

    void OnValidate()
    {
        if (overheatMax <= overheatStart) overheatMax = overheatStart + 1f;
        if (radiationDamageStart >= maxRadiation) radiationDamageStart = maxRadiation - 1f;
    }
}
