// Assets/Scripts/Environment/FogController.cs
//
// Атмосферный туман через RenderSettings (так туман работает в Built-in и URP).
// Главный параметр - ДАЛЬНОСТЬ ВИДИМОСТИ в метрах (на каком расстоянии объекты почти полностью
// тонут в тумане). Плотность вычисляется из неё автоматически.
// Итоговая дальность = baseVisibility * множитель времени суток * множитель погоды,
// но не меньше minVisibility, поэтому туман никогда не скрывает локацию полностью.

using UnityEngine;

namespace SurvivalEnvironment
{
    public class FogController : MonoBehaviour
    {
        [Header("Туман")]
        public bool fogEnabled = true;

        [Tooltip("ExponentialSquared - самый естественный для открытого мира (как в генераторе локации).")]
        public FogMode fogMode = FogMode.ExponentialSquared;

        [Tooltip("Базовая дальность видимости в ясный день, метры. 140 примерно соответствует плотности 0.012 из генератора.")]
        [Min(10f)] public float baseVisibility = 140f;

        [Tooltip("Ниже этой дальности туман не опускается никогда.")]
        [Min(5f)] public float minVisibility = 25f;

        [Tooltip("Верхняя граница дальности видимости.")]
        [Min(50f)] public float maxVisibility = 1000f;

        [Tooltip("Время сглаживания изменений тумана, секунды.")]
        [Min(0.05f)] public float smoothTime = 3f;

        /// <summary>Текущая дальность видимости, м.</summary>
        public float VisibilityDistance { get; private set; }
        /// <summary>Текущий цвет тумана.</summary>
        public Color CurrentColor { get; private set; }

        bool initialized;

        public void Initialize()
        {
            initialized = false;
        }

        public void Tick(float dt, LightingPreset lighting, WeatherPreset weather, bool instant)
        {
            RenderSettings.fog = fogEnabled;
            if (!fogEnabled) return;

            // ---- целевая дальность видимости ----
            float targetVis = baseVisibility * lighting.fogVisibilityMultiplier * weather.fogVisibility;
            targetVis = Mathf.Clamp(targetVis, minVisibility, Mathf.Max(minVisibility, maxVisibility));

            // ---- целевой цвет ----
            Color baseCol = DayNightCycle.Desaturate(lighting.fogColor, weather.desaturation);
            // Оттенок погоды тоже темнеет ночью (по яркости цвета тумана текущего времени суток)
            float brightness = Mathf.Clamp01(lighting.fogColor.grayscale / 0.65f);
            Color tint = weather.fogTint * brightness;
            Color targetCol = Color.Lerp(baseCol, tint, weather.fogTintAmount);
            targetCol.a = 1f;

            if (!initialized || instant)
            {
                VisibilityDistance = targetVis;
                CurrentColor = targetCol;
                initialized = true;
            }
            else
            {
                float k = 1f - Mathf.Exp(-dt / smoothTime);
                // Дальность смешиваем в логарифмической шкале: переходы выглядят равномерно
                VisibilityDistance = Mathf.Exp(Mathf.Lerp(Mathf.Log(VisibilityDistance), Mathf.Log(targetVis), k));
                CurrentColor = Color.Lerp(CurrentColor, targetCol, k);
            }

            Apply();
        }

        void Apply()
        {
            RenderSettings.fogMode = fogMode;
            RenderSettings.fogColor = CurrentColor;

            switch (fogMode)
            {
                case FogMode.Linear:
                    RenderSettings.fogStartDistance = VisibilityDistance * 0.1f;
                    RenderSettings.fogEndDistance = VisibilityDistance;
                    break;
                case FogMode.Exponential:
                    RenderSettings.fogDensity = 3f / VisibilityDistance;       // ~5% видимости на этой дальности
                    break;
                default:
                    RenderSettings.fogDensity = 1.732f / VisibilityDistance;   // sqrt(3): ~5% видимости на этой дальности
                    break;
            }
        }

        void OnValidate()
        {
            maxVisibility = Mathf.Max(maxVisibility, minVisibility);
        }
    }
}
