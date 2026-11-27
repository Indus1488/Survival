// Assets/Scripts/Environment/DayNightCycle.cs
//
// Время суток + освещение: положение/цвет/яркость солнца, ambient-свет, экспозиция неба, тени.
// Работает в URP (и в Built-in). НЕ создаёт новых источников света: берёт уже существующий
// Directional Light сцены (RenderSettings.sun или самый яркий Directional Light).
//
// Обновляется из EnvironmentController (сам по себе Update не использует), чтобы порядок
// расчёта был всегда одинаковым: погода -> свет -> туман.

using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace SurvivalEnvironment
{
    /// <summary>Набор параметров освещения для одного времени суток.</summary>
    [Serializable]
    public class LightingPreset
    {
        [Header("Солнце")]
        public Color sunColor = Color.white;
        [Min(0f)] public float sunIntensity = 1f;
        [Range(0f, 1f)] public float shadowStrength = 1f;

        [Header("Ambient (Trilight): небо / горизонт / земля")]
        public Color ambientSky = new Color(0.55f, 0.68f, 0.88f);
        public Color ambientEquator = new Color(0.60f, 0.64f, 0.66f);
        public Color ambientGround = new Color(0.28f, 0.27f, 0.24f);

        [Header("Небо и отражения")]
        [Min(0f)] public float skyExposure = 1f;
        [Range(0f, 1f)] public float reflectionIntensity = 1f;

        [Header("Туман (цвет и множитель дальности видимости)")]
        public Color fogColor = new Color(0.62f, 0.68f, 0.72f);
        [Min(0.05f)] public float fogVisibilityMultiplier = 1f;

        public void CopyFrom(LightingPreset o)
        {
            sunColor = o.sunColor; sunIntensity = o.sunIntensity; shadowStrength = o.shadowStrength;
            ambientSky = o.ambientSky; ambientEquator = o.ambientEquator; ambientGround = o.ambientGround;
            skyExposure = o.skyExposure; reflectionIntensity = o.reflectionIntensity;
            fogColor = o.fogColor; fogVisibilityMultiplier = o.fogVisibilityMultiplier;
        }

        public static void Lerp(LightingPreset a, LightingPreset b, float t, LightingPreset r)
        {
            r.sunColor = Color.Lerp(a.sunColor, b.sunColor, t);
            r.sunIntensity = Mathf.Lerp(a.sunIntensity, b.sunIntensity, t);
            r.shadowStrength = Mathf.Lerp(a.shadowStrength, b.shadowStrength, t);
            r.ambientSky = Color.Lerp(a.ambientSky, b.ambientSky, t);
            r.ambientEquator = Color.Lerp(a.ambientEquator, b.ambientEquator, t);
            r.ambientGround = Color.Lerp(a.ambientGround, b.ambientGround, t);
            r.skyExposure = Mathf.Lerp(a.skyExposure, b.skyExposure, t);
            r.reflectionIntensity = Mathf.Lerp(a.reflectionIntensity, b.reflectionIntensity, t);
            r.fogColor = Color.Lerp(a.fogColor, b.fogColor, t);
            r.fogVisibilityMultiplier = Mathf.Lerp(a.fogVisibilityMultiplier, b.fogVisibilityMultiplier, t);
        }

        // ---- Значения по умолчанию (можно менять в Inspector) ----

        public static LightingPreset Morning()
        {
            return new LightingPreset
            {
                sunColor = new Color(1.00f, 0.72f, 0.50f), sunIntensity = 0.8f, shadowStrength = 0.85f,
                ambientSky = new Color(0.45f, 0.55f, 0.70f), ambientEquator = new Color(0.45f, 0.45f, 0.48f),
                ambientGround = new Color(0.22f, 0.20f, 0.18f),
                skyExposure = 0.9f, reflectionIntensity = 0.8f,
                fogColor = new Color(0.75f, 0.68f, 0.62f), fogVisibilityMultiplier = 0.7f
            };
        }

        public static LightingPreset Day()
        {
            return new LightingPreset
            {
                sunColor = new Color(1.00f, 0.95f, 0.84f), sunIntensity = 1.1f, shadowStrength = 1f,
                ambientSky = new Color(0.55f, 0.68f, 0.88f), ambientEquator = new Color(0.60f, 0.64f, 0.66f),
                ambientGround = new Color(0.28f, 0.27f, 0.24f),
                skyExposure = 1f, reflectionIntensity = 1f,
                fogColor = new Color(0.62f, 0.68f, 0.72f), fogVisibilityMultiplier = 1f
            };
        }

        public static LightingPreset Evening()
        {
            return new LightingPreset
            {
                sunColor = new Color(1.00f, 0.55f, 0.28f), sunIntensity = 0.7f, shadowStrength = 0.9f,
                ambientSky = new Color(0.40f, 0.38f, 0.52f), ambientEquator = new Color(0.42f, 0.34f, 0.32f),
                ambientGround = new Color(0.16f, 0.13f, 0.12f),
                skyExposure = 0.7f, reflectionIntensity = 0.6f,
                fogColor = new Color(0.65f, 0.45f, 0.38f), fogVisibilityMultiplier = 0.85f
            };
        }

        public static LightingPreset Night()
        {
            // Солнце ночью выключено полностью (интенсивность 0), темнота достигается
            // низким ambient и низкой экспозицией неба, а не только цветом света.
            return new LightingPreset
            {
                sunColor = new Color(0.45f, 0.55f, 0.85f), sunIntensity = 0f, shadowStrength = 0f,
                ambientSky = new Color(0.04f, 0.05f, 0.10f), ambientEquator = new Color(0.03f, 0.035f, 0.07f),
                ambientGround = new Color(0.015f, 0.015f, 0.02f),
                skyExposure = 0.05f, reflectionIntensity = 0.05f,
                fogColor = new Color(0.03f, 0.04f, 0.07f), fogVisibilityMultiplier = 0.7f
            };
        }
    }

    public class DayNightCycle : MonoBehaviour
    {
        [Header("Время суток")]
        [Tooltip("Текущее время в часах (0-24). Можно менять в Inspector прямо во время игры.")]
        [Range(0f, 24f)] public float timeOfDay = 10f;

        [Tooltip("Сколько реальных минут длятся игровые сутки при скорости 1.")]
        [Min(0.1f)] public float dayLengthMinutes = 20f;

        [Tooltip("Множитель скорости времени. 0 = стоп, 1 = обычно, 5 = в 5 раз быстрее.")]
        [Min(0f)] public float timeScale = 1f;

        [Tooltip("Поставить время на паузу (освещение при этом продолжает обновляться).")]
        public bool paused = false;

        [Header("Солнце")]
        [Tooltip("Если пусто: берётся RenderSettings.sun или самый яркий Directional Light в сцене.")]
        public Light sun;
        [Range(0f, 24f)] public float sunriseHour = 6f;
        [Range(0f, 24f)] public float sunsetHour = 18f;
        [Tooltip("Максимальная высота солнца над горизонтом (в полдень), градусы.")]
        [Range(15f, 85f)] public float maxSunElevation = 60f;
        [Tooltip("Куда смотрит солнечный свет в полдень (поворот по Y). -35 как в генераторе локации.")]
        public float noonYaw = -35f;
        [Tooltip("Тип теней основного света. Качество/дальность теней задаётся в URP-ассете.")]
        public LightShadows shadowType = LightShadows.Soft;

        [Header("Времена суток (часы) для пресетов")]
        [Tooltip("До этого часа ночной пресет держится неизменным.")]
        [Range(0f, 24f)] public float nightEndHour = 4.5f;
        [Range(0f, 24f)] public float morningHour = 6.5f;
        [Range(0f, 24f)] public float dayHour = 12f;
        [Range(0f, 24f)] public float eveningHour = 18.5f;
        [Tooltip("С этого часа и до nightEndHour держится ночной пресет.")]
        [Range(0f, 24f)] public float nightStartHour = 21.5f;

        [Header("Пресеты освещения")]
        public LightingPreset morning = LightingPreset.Morning();
        public LightingPreset day = LightingPreset.Day();
        public LightingPreset evening = LightingPreset.Evening();
        public LightingPreset night = LightingPreset.Night();

        [Header("Что регулировать")]
        [Tooltip("Ambient-свет по трём цветам (небо/горизонт/земля). Нужен для настоящей ночной темноты.")]
        public bool driveAmbient = true;
        [Tooltip("Менять экспозицию skybox (работает на копии материала, исходный ассет не трогается).")]
        public bool driveSkybox = true;

        // ---------- Результаты для других систем ----------
        /// <summary>Итоговые параметры освещения для текущего времени (без учёта погоды).</summary>
        public LightingPreset Current { get; } = new LightingPreset();
        /// <summary>Высота солнца над горизонтом в градусах (ниже 0 = ночь).</summary>
        public float SunElevation { get; private set; }
        /// <summary>0 = ночь, 1 = солнце высоко. Удобно для звуков, эффектов и т.п.</summary>
        public float DaylightFactor { get; private set; }
        public bool IsNight { get { return DaylightFactor < 0.05f; } }
        public Light Sun { get { return sun; } }
        public string TimeString
        {
            get
            {
                int h = Mathf.FloorToInt(timeOfDay) % 24;
                int m = Mathf.FloorToInt((timeOfDay - Mathf.Floor(timeOfDay)) * 60f);
                return h.ToString("00") + ":" + m.ToString("00");
            }
        }
        /// <summary>Срабатывает при смене игрового часа (0-23).</summary>
        public event Action<int> HourChanged;

        Material skyInstance;
        float baseSunSize = 0.04f;
        int lastHour = -1;

        // ================== ИНИЦИАЛИЗАЦИЯ ==================
        public void Initialize()
        {
            FindSun();

            if (driveSkybox && RenderSettings.skybox != null)
            {
                // Работаем с копией, чтобы не менять файл материала неба в проекте
                skyInstance = new Material(RenderSettings.skybox);
                skyInstance.name = RenderSettings.skybox.name + " (runtime)";
                RenderSettings.skybox = skyInstance;
                if (skyInstance.HasProperty("_SunSize")) baseSunSize = skyInstance.GetFloat("_SunSize");
            }
        }

        void FindSun()
        {
            if (sun == null) sun = RenderSettings.sun;

            if (sun == null)
            {
                var lights = FindObjectsByType<Light>(FindObjectsSortMode.None);
                foreach (var l in lights)
                {
                    if (l.type != LightType.Directional || !l.isActiveAndEnabled) continue;
                    if (sun == null || l.intensity > sun.intensity) sun = l;
                }
            }

            if (sun != null) RenderSettings.sun = sun;
            else Debug.LogWarning("[DayNightCycle] В сцене нет Directional Light. Новый свет автоматически не создаётся: " +
                                  "добавьте GameObject > Light > Directional Light вручную.");
        }

        void OnDestroy()
        {
            if (skyInstance != null) Destroy(skyInstance);
        }

        // ================== ПУБЛИЧНОЕ УПРАВЛЕНИЕ ==================
        public void SetTime(float hour) { timeOfDay = Mathf.Repeat(hour, 24f); }
        public void SetTimeScale(float scale) { timeScale = Mathf.Max(0f, scale); }
        public void Pause() { paused = true; }
        public void Resume() { paused = false; }

        // ================== ОБНОВЛЕНИЕ ==================
        public void Tick(float dt, WeatherPreset w)
        {
            if (!paused && timeScale > 0f)
                timeOfDay = Mathf.Repeat(timeOfDay + dt * timeScale * 24f / (dayLengthMinutes * 60f), 24f);

            int hour = Mathf.FloorToInt(timeOfDay) % 24;
            if (hour != lastHour)
            {
                lastHour = hour;
                if (HourChanged != null) HourChanged(hour);
            }

            EvaluatePreset(timeOfDay);

            SunElevation = ComputeElevation(timeOfDay);
            DaylightFactor = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-2f, 5f, SunElevation));

            ApplySun(w);
            ApplyAmbient(w);
            ApplySky(w);
        }

        // ---- выбор/смешивание пресета по времени ----
        void EvaluatePreset(float t)
        {
            if (t <= nightEndHour || t >= nightStartHour) { Current.CopyFrom(night); return; }

            if (t < morningHour) Blend(night, morning, nightEndHour, morningHour, t);
            else if (t < dayHour) Blend(morning, day, morningHour, dayHour, t);
            else if (t < eveningHour) Blend(day, evening, dayHour, eveningHour, t);
            else Blend(evening, night, eveningHour, nightStartHour, t);
        }

        void Blend(LightingPreset a, LightingPreset b, float t0, float t1, float t)
        {
            float u = Mathf.Clamp01((t - t0) / Mathf.Max(0.0001f, t1 - t0));
            LightingPreset.Lerp(a, b, Mathf.SmoothStep(0f, 1f, u), Current);
        }

        // ---- высота солнца: днём дуга над горизонтом, ночью под горизонтом ----
        float ComputeElevation(float t)
        {
            float dayLen = Mathf.Max(1f, sunsetHour - sunriseHour);
            if (t >= sunriseHour && t <= sunsetHour)
                return Mathf.Sin((t - sunriseHour) / dayLen * Mathf.PI) * maxSunElevation;

            float nightLen = 24f - dayLen;
            float nt = t > sunsetHour ? t - sunsetHour : t + 24f - sunsetHour;
            return -Mathf.Sin(nt / nightLen * Mathf.PI) * maxSunElevation;
        }

        void ApplySun(WeatherPreset w)
        {
            if (sun == null) return;

            float solarNoon = (sunriseHour + sunsetHour) * 0.5f;
            float yaw = noonYaw + (timeOfDay - solarNoon) * 15f;   // 15 градусов в час
            sun.transform.rotation = Quaternion.Euler(SunElevation, yaw, 0f);

            sun.color = Desaturate(Current.sunColor, w.desaturation);
            sun.intensity = Current.sunIntensity * DaylightFactor * w.sunIntensity;

            float strength = Current.shadowStrength * DaylightFactor * w.shadow;
            sun.shadowStrength = strength;
            // Когда света практически нет, тени отключаем совсем (экономия производительности)
            sun.shadows = (sun.intensity > 0.01f && strength > 0.02f) ? shadowType : LightShadows.None;
        }

        void ApplyAmbient(WeatherPreset w)
        {
            if (!driveAmbient) return;

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Scale(Desaturate(Current.ambientSky, w.desaturation), w.ambient);
            RenderSettings.ambientEquatorColor = Scale(Desaturate(Current.ambientEquator, w.desaturation), w.ambient);
            RenderSettings.ambientGroundColor = Scale(Desaturate(Current.ambientGround, w.desaturation), w.ambient);
            RenderSettings.reflectionIntensity = Current.reflectionIntensity;
        }

        void ApplySky(WeatherPreset w)
        {
            if (skyInstance == null) return;

            if (skyInstance.HasProperty("_Exposure"))
                skyInstance.SetFloat("_Exposure", Current.skyExposure * w.exposure);

            // В облачную погоду диск солнца на небе пропадает
            if (skyInstance.HasProperty("_SunSize"))
                skyInstance.SetFloat("_SunSize", baseSunSize * (1f - 0.95f * w.cloudCover));
        }

        // ================== ВСПОМОГАТЕЛЬНОЕ ==================
        public static Color Desaturate(Color c, float amount)
        {
            float g = c.grayscale;
            return Color.Lerp(c, new Color(g, g, g, c.a), Mathf.Clamp01(amount));
        }

        static Color Scale(Color c, float k)
        {
            return new Color(c.r * k, c.g * k, c.b * k, 1f);
        }

        void OnValidate()
        {
            sunsetHour = Mathf.Max(sunsetHour, sunriseHour + 1f);
            morningHour = Mathf.Max(morningHour, nightEndHour + 0.1f);
            dayHour = Mathf.Max(dayHour, morningHour + 0.1f);
            eveningHour = Mathf.Max(eveningHour, dayHour + 0.1f);
            nightStartHour = Mathf.Max(nightStartHour, eveningHour + 0.1f);
        }
    }
}
