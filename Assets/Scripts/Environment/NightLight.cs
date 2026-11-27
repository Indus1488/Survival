// Assets/Scripts/Environment/NightLight.cs
//
// Включает свет (лампа, костёр, окно) с наступлением темноты и плавно гасит днём.
// Берёт данные у EnvironmentController (DayNightCycle.DaylightFactor), сам свет не создаёт:
// повесьте компонент на объект с Light или на родителя нескольких Light.
// Яркость света, заданная в Inspector, считается «яркостью ночью».
// Для живого огня включите Flicker.

using UnityEngine;

namespace SurvivalEnvironment
{
    public class NightLight : MonoBehaviour
    {
        [Tooltip("Какие источники света включать. Пусто = все Light на этом объекте и внутри него.")]
        public Light[] lights;

        [Header("Когда включать")]
        [Tooltip("Свет включается, когда дневная освещённость (0 = ночь, 1 = день) ниже этого порога.")]
        [Range(0.05f, 0.95f)] public float turnOnBelowDaylight = 0.4f;
        [Tooltip("Сколько секунд свет плавно разгорается или гаснет.")]
        [Min(0.05f)] public float fadeSeconds = 3f;

        [Header("Мерцание (для огня)")]
        public bool flicker = false;
        [Range(0f, 0.6f)] public float flickerAmount = 0.15f;
        [Min(0.1f)] public float flickerSpeed = 7f;

        float[] baseIntensity;
        float level;          // 0 = выключено, 1 = полностью включено
        float seed;

        void Reset()
        {
            lights = GetComponentsInChildren<Light>();
        }

        void Awake()
        {
            if (lights == null || lights.Length == 0) lights = GetComponentsInChildren<Light>();

            baseIntensity = new float[lights.Length];
            for (int i = 0; i < lights.Length; i++)
                if (lights[i] != null) baseIntensity[i] = lights[i].intensity;

            seed = Random.value * 100f;   // чтобы несколько костров мерцали по-разному
            Apply(0f);                    // до первого кадра: свет выключен
        }

        void Update()
        {
            var env = EnvironmentController.Instance;
            if (env == null || env.dayNight == null) return;

            float target = env.dayNight.DaylightFactor < turnOnBelowDaylight ? 1f : 0f;
            level = Mathf.MoveTowards(level, target, Time.deltaTime / fadeSeconds);
            Apply(level);
        }

        void Apply(float lvl)
        {
            float noise = 1f;
            if (flicker)
                noise = 1f + (Mathf.PerlinNoise(Time.time * flickerSpeed, seed) - 0.5f) * 2f * flickerAmount;

            for (int i = 0; i < lights.Length; i++)
            {
                var l = lights[i];
                if (l == null) continue;

                l.intensity = baseIntensity[i] * lvl * noise;
                l.enabled = lvl > 0.001f;   // полностью выключенный свет не стоит ничего
            }
        }
    }
}
