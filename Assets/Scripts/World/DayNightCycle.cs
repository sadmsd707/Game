using UnityEngine;
using UnityEngine.Events;

namespace HeavyVehiclesWorld.World
{
    /// <summary>
    /// Drives a 24-hour day/night cycle by rotating the sun and lerping
    /// sky + ambient colours through designer-specified gradients.
    /// </summary>
    public class DayNightCycle : MonoBehaviour
    {
        // ── Sun ───────────────────────────────────────────────────────────
        [Header("Sun")]
        [SerializeField] private Light sun;

        // ── Colour gradients ──────────────────────────────────────────────
        [Header("Sky & Ambient")]
        [SerializeField] private Gradient skyColorGradient;
        [SerializeField] private Gradient ambientColorGradient;

        // ── Time settings ─────────────────────────────────────────────────
        [Header("Time")]
        [Range(0f, 24f)] public float timeOfDay = 13.5f;      // 13:30 bright natural afternoon daylight
        public float dayDurationSeconds = 1200f;                // slow natural cycle; don't darken shots during intro

        // ── Events ────────────────────────────────────────────────────────
        [Header("Events")]
        public UnityEvent OnSunrise;
        public UnityEvent OnSunset;

        // ── Public read-only property (used by MinimapUI, HUDWeatherIndicator) ─
        public float TimeOfDay => timeOfDay;

        // ── Internal state ────────────────────────────────────────────────
        private bool _sunriseTriggered;
        private bool _sunsetTriggered;

        // Sunrise / sunset thresholds (hours)
        private const float SunriseHour = 6f;
        private const float SunsetHour  = 18f;

        // ── Lifecycle ─────────────────────────────────────────────────────
        private void Awake()
        {
            if (sun == null)
            {
                var lightGo = GameObject.Find("Directional Light");
                if (lightGo != null) sun = lightGo.GetComponent<Light>();
            }
            // Start in clear afternoon daylight even if scene YAML held early sunrise
            if (Mathf.Approximately(timeOfDay, 6f))
                timeOfDay = 13.5f;
        }

        private void Update()
        {
            AdvanceTime();
            RotateSun();
            UpdateSkyAndAmbient();
            CheckDawnDusk();
        }

        // ── Private helpers ───────────────────────────────────────────────
        private void AdvanceTime()
        {
            float increment = (24f / Mathf.Max(60f, dayDurationSeconds)) * Time.deltaTime;
            timeOfDay = (timeOfDay + increment) % 24f;
        }

        private void RotateSun()
        {
            if (sun == null) return;
            // Smooth afternoon-to-dusk sun elevation, clamped to tasteful daylight angle above 28° during daytime
            float pitch = (timeOfDay / 24f) * 360f - 90f;
            pitch = Mathf.Clamp(pitch, 32f, 148f);
            sun.transform.rotation = Quaternion.Euler(pitch, -38f, 0f);

            float t = Mathf.InverseLerp(SunriseHour - 1f, SunriseHour + 1.5f, timeOfDay)
                    * Mathf.InverseLerp(SunsetHour  + 1f, SunsetHour  - 1.5f, timeOfDay);
            sun.intensity = Mathf.Lerp(0.35f, 1.85f, t);
        }

        /// <summary>Lerps sky colour and ambient light only when designer configured custom gradients (never overwrite with blank white).</summary>
        private void UpdateSkyAndAmbient()
        {
            if (!HasCustomGradient(skyColorGradient) && !HasCustomGradient(ambientColorGradient))
                return;

            float t = timeOfDay / 24f;

            if (HasCustomGradient(skyColorGradient))
                RenderSettings.fogColor = skyColorGradient.Evaluate(t);

            if (HasCustomGradient(ambientColorGradient))
                RenderSettings.ambientLight = ambientColorGradient.Evaluate(t);
        }

        private static bool HasCustomGradient(Gradient g)
        {
            if (g == null || g.colorKeys == null || g.colorKeys.Length < 2) return false;
            if (g.colorKeys.Length == 2 && g.colorKeys[0].color == Color.white && g.colorKeys[1].color == Color.white)
                return false;
            return true;
        }

        private void CheckDawnDusk()
        {
            // Sunrise – fires once per cycle
            if (!_sunriseTriggered && timeOfDay >= SunriseHour && timeOfDay < SunriseHour + 0.1f)
            {
                _sunriseTriggered = true;
                _sunsetTriggered  = false;
                OnSunrise?.Invoke();
            }

            // Sunset – fires once per cycle
            if (!_sunsetTriggered && timeOfDay >= SunsetHour && timeOfDay < SunsetHour + 0.1f)
            {
                _sunsetTriggered  = true;
                _sunriseTriggered = false;
                OnSunset?.Invoke();
            }
        }
    }
}
