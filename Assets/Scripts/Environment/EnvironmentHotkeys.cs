// Assets/Scripts/Environment/EnvironmentHotkeys.cs
//
// Горячие клавиши для тестов окружения (удобно, когда курсор захвачен игрой и Inspector недоступен):
//   F6 - следующая погода (Ясно -> Облачно -> Туман -> Дождь -> ...)
//   F7 - быстрое время вкл/выкл
//   F8 - пауза времени
// Клавиши можно поменять в Inspector. Использует новый Input System (он уже есть в проекте).
// Добавьте на объект Environment на время тестов, потом можно удалить.

using UnityEngine;
using UnityEngine.InputSystem;

namespace SurvivalEnvironment
{
    [RequireComponent(typeof(EnvironmentController))]
    public class EnvironmentHotkeys : MonoBehaviour
    {
        public Key nextWeatherKey = Key.F6;
        public Key fastTimeKey = Key.F7;
        public Key pauseKey = Key.F8;

        [Tooltip("Множитель скорости времени, когда включено быстрое время.")]
        [Min(1f)] public float fastTimeScale = 60f;

        EnvironmentController env;
        float normalTimeScale = 1f;
        bool fast;

        void Awake()
        {
            env = GetComponent<EnvironmentController>();
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb == null || env == null || env.dayNight == null || env.weather == null) return;

            if (kb[nextWeatherKey].wasPressedThisFrame)
            {
                int count = System.Enum.GetValues(typeof(WeatherType)).Length;
                env.SetWeather((WeatherType)(((int)env.CurrentWeather + 1) % count));
            }

            if (kb[fastTimeKey].wasPressedThisFrame)
            {
                fast = !fast;
                if (fast) { normalTimeScale = env.dayNight.timeScale; env.SetTimeScale(fastTimeScale); }
                else env.SetTimeScale(normalTimeScale);
            }

            if (kb[pauseKey].wasPressedThisFrame)
                env.dayNight.paused = !env.dayNight.paused;
        }
    }
}
