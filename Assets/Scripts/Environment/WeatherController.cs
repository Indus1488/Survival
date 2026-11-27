// Assets/Scripts/Environment/WeatherController.cs
//
// Погодные состояния: ясно, облачно, туман, дождь. Погода не трогает свет и туман напрямую:
// она выдаёт набор множителей (WeatherPreset Current), которые применяют DayNightCycle и FogController.
// Так в будущем можно добавлять новые состояния (гроза, снег) без правок остальных скриптов.

using System;
using UnityEngine;

namespace SurvivalEnvironment
{
    public enum WeatherType
    {
        Clear,   // ясно
        Cloudy,  // облачно
        Fog,     // туман
        Rain     // дождь
    }

    /// <summary>Как погода влияет на окружение. Все значения плавно смешиваются при смене погоды.</summary>
    [Serializable]
    public class WeatherPreset
    {
        [Header("Свет")]
        [Tooltip("Множитель яркости солнца.")]
        [Range(0f, 1.5f)] public float sunIntensity = 1f;
        [Tooltip("Множитель яркости ambient-света.")]
        [Range(0f, 1.5f)] public float ambient = 1f;
        [Tooltip("Множитель экспозиции неба.")]
        [Range(0f, 1.5f)] public float exposure = 1f;
        [Tooltip("Множитель силы теней (в пасмурную погоду тени мягче).")]
        [Range(0f, 1f)] public float shadow = 1f;
        [Tooltip("Обесцвечивание света и тумана: 0 = как есть, 1 = серое.")]
        [Range(0f, 1f)] public float desaturation = 0f;
        [Tooltip("Закрытость неба облаками (прячет диск солнца).")]
        [Range(0f, 1f)] public float cloudCover = 0f;

        [Header("Туман")]
        [Tooltip("Множитель дальности видимости: меньше 1 = гуще туман.")]
        [Range(0.05f, 2f)] public float fogVisibility = 1f;
        public Color fogTint = new Color(0.6f, 0.62f, 0.65f);
        [Tooltip("Насколько цвет тумана смещается к fogTint.")]
        [Range(0f, 1f)] public float fogTintAmount = 0f;

        [Header("Осадки")]
        [Tooltip("Сила дождя: 0 = нет, 1 = максимум.")]
        [Range(0f, 1f)] public float rain = 0f;

        public void CopyFrom(WeatherPreset o)
        {
            sunIntensity = o.sunIntensity; ambient = o.ambient; exposure = o.exposure; shadow = o.shadow;
            desaturation = o.desaturation; cloudCover = o.cloudCover;
            fogVisibility = o.fogVisibility; fogTint = o.fogTint; fogTintAmount = o.fogTintAmount;
            rain = o.rain;
        }

        public static void Lerp(WeatherPreset a, WeatherPreset b, float t, WeatherPreset r)
        {
            r.sunIntensity = Mathf.Lerp(a.sunIntensity, b.sunIntensity, t);
            r.ambient = Mathf.Lerp(a.ambient, b.ambient, t);
            r.exposure = Mathf.Lerp(a.exposure, b.exposure, t);
            r.shadow = Mathf.Lerp(a.shadow, b.shadow, t);
            r.desaturation = Mathf.Lerp(a.desaturation, b.desaturation, t);
            r.cloudCover = Mathf.Lerp(a.cloudCover, b.cloudCover, t);
            r.fogVisibility = Mathf.Lerp(a.fogVisibility, b.fogVisibility, t);
            r.fogTint = Color.Lerp(a.fogTint, b.fogTint, t);
            r.fogTintAmount = Mathf.Lerp(a.fogTintAmount, b.fogTintAmount, t);
            r.rain = Mathf.Lerp(a.rain, b.rain, t);
        }

        // ---- Значения по умолчанию (можно менять в Inspector) ----
        public static WeatherPreset Clear()
        {
            return new WeatherPreset();
        }

        public static WeatherPreset Cloudy()
        {
            return new WeatherPreset
            {
                sunIntensity = 0.45f, ambient = 0.85f, exposure = 0.8f, shadow = 0.5f,
                desaturation = 0.35f, cloudCover = 0.7f,
                fogVisibility = 0.75f, fogTint = new Color(0.60f, 0.63f, 0.66f), fogTintAmount = 0.3f,
                rain = 0f
            };
        }

        public static WeatherPreset Fog()
        {
            return new WeatherPreset
            {
                sunIntensity = 0.3f, ambient = 0.8f, exposure = 0.8f, shadow = 0.3f,
                desaturation = 0.4f, cloudCover = 0.85f,
                fogVisibility = 0.3f, fogTint = new Color(0.72f, 0.74f, 0.76f), fogTintAmount = 0.5f,
                rain = 0f
            };
        }

        public static WeatherPreset Rain()
        {
            return new WeatherPreset
            {
                sunIntensity = 0.2f, ambient = 0.7f, exposure = 0.65f, shadow = 0.2f,
                desaturation = 0.5f, cloudCover = 1f,
                fogVisibility = 0.5f, fogTint = new Color(0.45f, 0.49f, 0.54f), fogTintAmount = 0.4f,
                rain = 1f
            };
        }
    }

    [RequireComponent(typeof(RainEffect))]
    public class WeatherController : MonoBehaviour
    {
        [Header("Погода (для теста выбирайте прямо в Inspector)")]
        public WeatherType weather = WeatherType.Clear;

        [Tooltip("Сколько секунд занимает плавная смена погоды. 0 = мгновенно.")]
        [Min(0f)] public float transitionSeconds = 15f;

        [Header("Случайная смена погоды")]
        public bool randomWeather = false;
        [Tooltip("Через сколько секунд (от и до) погода меняется случайно.")]
        public Vector2 randomIntervalSeconds = new Vector2(120f, 300f);

        [Header("Параметры состояний")]
        public WeatherPreset clear = WeatherPreset.Clear();
        public WeatherPreset cloudy = WeatherPreset.Cloudy();
        public WeatherPreset fog = WeatherPreset.Fog();
        public WeatherPreset rain = WeatherPreset.Rain();

        /// <summary>Текущие (уже смешанные) параметры погоды.</summary>
        public WeatherPreset Current { get; } = new WeatherPreset();
        public WeatherType ActiveWeather { get; private set; }
        public event Action<WeatherType> WeatherChanged;

        RainEffect rainEffect;
        readonly WeatherPreset from = new WeatherPreset();
        WeatherPreset to;
        float progress = 1f;
        float nextRandomTime;

        public void Initialize()
        {
            rainEffect = GetComponent<RainEffect>();
            ActiveWeather = weather;
            to = GetPreset(weather);
            Current.CopyFrom(to);
            progress = 1f;
            ScheduleRandom();
            if (rainEffect != null) rainEffect.SetIntensity(Current.rain);
        }

        public WeatherPreset GetPreset(WeatherType type)
        {
            switch (type)
            {
                case WeatherType.Cloudy: return cloudy;
                case WeatherType.Fog: return fog;
                case WeatherType.Rain: return rain;
                default: return clear;
            }
        }

        /// <summary>Сменить погоду. instant = true: без плавного перехода.</summary>
        public void SetWeather(WeatherType type, bool instant = false)
        {
            bool changed = type != ActiveWeather;

            from.CopyFrom(Current);
            to = GetPreset(type);
            ActiveWeather = type;
            weather = type;
            progress = (instant || transitionSeconds <= 0f) ? 1f : 0f;

            if (changed && WeatherChanged != null) WeatherChanged(type);
        }

        public void Tick(float dt)
        {
            // Выбор погоды из Inspector
            if (weather != ActiveWeather) SetWeather(weather);

            // Случайная смена
            if (randomWeather && Time.time >= nextRandomTime)
            {
                SetWeather(PickRandom());
                ScheduleRandom();
            }

            if (progress < 1f)
            {
                progress = Mathf.Min(1f, progress + dt / Mathf.Max(0.01f, transitionSeconds));
                WeatherPreset.Lerp(from, to, Mathf.SmoothStep(0f, 1f, progress), Current);
            }
            else
            {
                // Погода «установилась»: копируем каждый кадр, чтобы правки пресета в Inspector
                // были видны сразу, без перезапуска игры
                Current.CopyFrom(to);
            }

            if (rainEffect != null) rainEffect.SetIntensity(Current.rain);
        }

        WeatherType PickRandom()
        {
            var values = (WeatherType[])Enum.GetValues(typeof(WeatherType));
            WeatherType result;
            int guard = 0;
            do { result = values[UnityEngine.Random.Range(0, values.Length)]; }
            while (result == ActiveWeather && ++guard < 10);
            return result;
        }

        void ScheduleRandom()
        {
            float min = Mathf.Max(1f, randomIntervalSeconds.x);
            float max = Mathf.Max(min, randomIntervalSeconds.y);
            nextRandomTime = Time.time + UnityEngine.Random.Range(min, max);
        }
    }
}
