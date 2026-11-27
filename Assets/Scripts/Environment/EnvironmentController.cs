// Assets/Scripts/Environment/EnvironmentController.cs
//
// Общий контроллер окружения. Достаточно добавить ЭТОТ компонент на пустой объект "Environment":
// остальные компоненты (DayNightCycle, WeatherController, FogController, RainEffect)
// добавятся автоматически.
//
// Порядок обновления каждый кадр: погода -> свет и время суток -> туман.
// Другие системы (звуки, молнии, снег) в будущем подключаются через Instance / события.

using UnityEngine;

namespace SurvivalEnvironment
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(DayNightCycle))]
    [RequireComponent(typeof(WeatherController))]
    [RequireComponent(typeof(FogController))]
    public class EnvironmentController : MonoBehaviour
    {
        public static EnvironmentController Instance { get; private set; }

        public DayNightCycle dayNight;
        public WeatherController weather;
        public FogController fog;

        RainEffect rain;

        // ---- удобные ярлыки для других скриптов ----
        public float TimeOfDay { get { return dayNight.timeOfDay; } }
        public bool IsNight { get { return dayNight.IsNight; } }
        public WeatherType CurrentWeather { get { return weather.ActiveWeather; } }

        public void SetWeather(WeatherType type) { weather.SetWeather(type); }
        public void SetTime(float hour) { dayNight.SetTime(hour); }
        public void SetTimeScale(float scale) { dayNight.SetTimeScale(scale); }

        void Reset()
        {
            Resolve();
        }

        void Resolve()
        {
            if (dayNight == null) dayNight = GetComponent<DayNightCycle>();
            if (weather == null) weather = GetComponent<WeatherController>();
            if (fog == null) fog = GetComponent<FogController>();
            if (rain == null) rain = GetComponent<RainEffect>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning("[EnvironmentController] В сцене больше одного EnvironmentController. Лишний отключён.");
                enabled = false;
                return;
            }
            Instance = this;

            Resolve();
            weather.Initialize();
            dayNight.Initialize();
            fog.Initialize();

            Step(0f, true);   // сразу выставляем стартовое состояние, без плавного перехода
        }

        void Update()
        {
            Step(Time.deltaTime, false);
        }

        void Step(float dt, bool instant)
        {
            weather.Tick(dt);
            dayNight.Tick(dt, weather.Current);
            fog.Tick(dt, dayNight.Current, weather.Current, instant);

            if (rain != null) rain.SetBrightness(Mathf.Lerp(0.15f, 1f, dayNight.DaylightFactor));
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }
    }
}
