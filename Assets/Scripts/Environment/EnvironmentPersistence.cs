// Assets/Scripts/Environment/EnvironmentPersistence.cs
//
// Запоминает время суток и погоду при выходе из игры и восстанавливает при следующем запуске
// (PlayerPrefs, без файлов и без связи с инвентарём или другими системами сохранения).
// Загрузка выполняется ДО EnvironmentController, поэтому мир стартует сразу в нужном состоянии.

using UnityEngine;

namespace SurvivalEnvironment
{
    [DefaultExecutionOrder(-100)]
    [RequireComponent(typeof(EnvironmentController))]
    public class EnvironmentPersistence : MonoBehaviour
    {
        const string TimeKey = "env.timeOfDay";
        const string WeatherKey = "env.weather";

        [Tooltip("Выключите, чтобы игра всегда стартовала с настроек из Inspector.")]
        public bool loadOnStart = true;
        public bool saveOnQuit = true;

        DayNightCycle dayNight;
        WeatherController weather;

        void Awake()
        {
            dayNight = GetComponent<DayNightCycle>();
            weather = GetComponent<WeatherController>();

            if (!loadOnStart) return;

            if (PlayerPrefs.HasKey(TimeKey))
                dayNight.timeOfDay = Mathf.Repeat(PlayerPrefs.GetFloat(TimeKey), 24f);

            if (PlayerPrefs.HasKey(WeatherKey))
            {
                int w = PlayerPrefs.GetInt(WeatherKey);
                if (System.Enum.IsDefined(typeof(WeatherType), w)) weather.weather = (WeatherType)w;
            }
        }

        void OnApplicationQuit()
        {
            if (!saveOnQuit || dayNight == null || weather == null) return;

            PlayerPrefs.SetFloat(TimeKey, dayNight.timeOfDay);
            PlayerPrefs.SetInt(WeatherKey, (int)weather.ActiveWeather);
            PlayerPrefs.Save();
        }

        [ContextMenu("Сбросить сохранённое время и погоду")]
        void ClearSaved()
        {
            PlayerPrefs.DeleteKey(TimeKey);
            PlayerPrefs.DeleteKey(WeatherKey);
            Debug.Log("[EnvironmentPersistence] Сохранённые время и погода удалены.");
        }
    }
}
