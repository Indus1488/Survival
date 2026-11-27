// Assets/Scripts/Environment/EnvironmentDebugOverlay.cs
//
// Необязательная отладочная надпись в углу экрана: время, погода, высота солнца, дальность тумана.
// Только показывает данные, ничего не меняет. Добавьте на объект Environment на время тестов
// и снимите галочку (или удалите компонент), когда он больше не нужен.
// Не связан с SurvivalHUD.

using UnityEngine;

namespace SurvivalEnvironment
{
    [RequireComponent(typeof(EnvironmentController))]
    public class EnvironmentDebugOverlay : MonoBehaviour
    {
        public bool visible = true;
        public Vector2 offset = new Vector2(12f, 12f);
        [Min(8)] public int fontSize = 14;

        EnvironmentController env;
        GUIStyle style;

        void Awake()
        {
            env = GetComponent<EnvironmentController>();
        }

        void OnGUI()
        {
            if (!visible || env == null || env.dayNight == null) return;

            if (style == null)
            {
                style = new GUIStyle(GUI.skin.label) { richText = true };
                style.normal.textColor = Color.white;
            }
            style.fontSize = fontSize;

            var d = env.dayNight;
            string text =
                "Время: " + d.TimeString + (d.paused ? " (пауза)" : "") + "  x" + d.timeScale.ToString("0.#") + "\n" +
                "Погода: " + env.weather.ActiveWeather + "\n" +
                "Солнце: " + d.SunElevation.ToString("0") + "°, яркость " + d.Sun_Intensity().ToString("0.00") + "\n" +
                "Видимость: " + env.fog.VisibilityDistance.ToString("0") + " м";

            var rect = new Rect(offset.x, offset.y, 360f, fontSize * 6f);
            // тень для читаемости на любом фоне
            var shadow = new GUIStyle(style);
            shadow.normal.textColor = Color.black;
            GUI.Label(new Rect(rect.x + 1f, rect.y + 1f, rect.width, rect.height), text, shadow);
            GUI.Label(rect, text, style);
        }
    }

    static class DayNightCycleDebugExtensions
    {
        // Текущая яркость солнца (0, если света нет)
        public static float Sun_Intensity(this DayNightCycle d)
        {
            return d.Sun != null ? d.Sun.intensity : 0f;
        }
    }
}
