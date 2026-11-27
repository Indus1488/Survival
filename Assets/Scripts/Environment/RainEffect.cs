// Assets/Scripts/Environment/RainEffect.cs
//
// Дождь: Particle System создаётся кодом при запуске игры, без скачанных ассетов.
// Капли падают вокруг камеры (облако частиц следует за Main Camera).
// Материал: по умолчанию встроенный Sprites/Default (работает в URP, всегда есть в сборке).
// При желании можно подставить свой материал в поле rainMaterial.

using UnityEngine;

namespace SurvivalEnvironment
{
    public class RainEffect : MonoBehaviour
    {
        [Header("Следование")]
        [Tooltip("За кем следует дождь. Пусто = Main Camera.")]
        public Transform followTarget;

        [Header("Капли")]
        [Tooltip("Необязательно. Пусто = встроенный материал Sprites/Default.")]
        public Material rainMaterial;
        [Min(0f)] public float maxParticlesPerSecond = 2500f;
        [Tooltip("Размер квадрата, в котором падают капли вокруг игрока, м.")]
        [Min(5f)] public float areaSize = 36f;
        [Tooltip("Высота, с которой стартуют капли, м.")]
        [Min(3f)] public float height = 16f;
        [Min(1f)] public float fallSpeed = 26f;
        [Tooltip("Толщина капли, м.")]
        [Min(0.002f)] public float dropWidth = 0.03f;
        [Tooltip("Длина штриха капли, м.")]
        [Min(0.05f)] public float streakLength = 0.8f;
        public Color dropColor = new Color(0.75f, 0.82f, 0.90f, 0.35f);

        ParticleSystem ps;
        ParticleSystemRenderer psr;
        Material runtimeMaterial;
        float intensity = -1f;
        float brightness = 1f;
        bool built;

        void Awake()
        {
            EnsureBuilt();
        }

        void EnsureBuilt()
        {
            if (built) return;
            built = true;

            Shader shader = rainMaterial != null ? rainMaterial.shader : Shader.Find("Sprites/Default");
            if (shader == null)
            {
                Debug.LogError("[RainEffect] Не найден шейдер для дождя. Укажите материал в поле Rain Material.");
                enabled = false;
                return;
            }

            var go = new GameObject("Rain (runtime)");
            go.transform.SetParent(transform, false);
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);   // Box излучает вдоль +Z, поворачиваем вниз

            ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            float lifetime = (height * 1.25f) / fallSpeed;

            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = lifetime;
            main.startSpeed = new ParticleSystem.MinMaxCurve(fallSpeed * 0.9f, fallSpeed * 1.1f);
            main.startSize = dropWidth;
            main.gravityModifier = 0f;
            main.maxParticles = Mathf.CeilToInt(maxParticlesPerSecond * lifetime * 1.2f) + 64;
            main.startColor = dropColor;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(areaSize, areaSize, 0.1f);

            psr = go.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Stretch;
            psr.lengthScale = 1f;
            psr.velocityScale = streakLength / fallSpeed;
            psr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            psr.receiveShadows = false;
            psr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            psr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;

            if (rainMaterial != null) psr.sharedMaterial = rainMaterial;
            else
            {
                runtimeMaterial = new Material(shader);
                psr.sharedMaterial = runtimeMaterial;
            }
        }

        /// <summary>Сила дождя 0..1 (вызывается WeatherController).</summary>
        public void SetIntensity(float value)
        {
            EnsureBuilt();
            if (ps == null) return;

            value = Mathf.Clamp01(value);
            if (Mathf.Approximately(value, intensity)) return;
            intensity = value;

            var emission = ps.emission;
            emission.rateOverTime = maxParticlesPerSecond * intensity;

            if (intensity > 0.001f)
            {
                if (!ps.isPlaying) ps.Play();
            }
            else if (ps.isEmitting)
            {
                ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);   // оставшиеся капли долетают сами
            }
        }

        /// <summary>Яркость капель 0..1: ночью капли тусклее (вызывается EnvironmentController).</summary>
        public void SetBrightness(float value)
        {
            EnsureBuilt();
            if (ps == null) return;

            value = Mathf.Clamp01(value);
            if (Mathf.Abs(value - brightness) < 0.005f) return;
            brightness = value;

            var main = ps.main;
            main.startColor = new Color(dropColor.r * brightness, dropColor.g * brightness, dropColor.b * brightness, dropColor.a);
        }

        void LateUpdate()
        {
            if (ps == null) return;

            if (followTarget == null && Camera.main != null) followTarget = Camera.main.transform;
            if (followTarget == null) return;

            ps.transform.position = followTarget.position + Vector3.up * height;
            ps.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        }

        void OnDestroy()
        {
            if (runtimeMaterial != null) Destroy(runtimeMaterial);
        }
    }
}
