using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace HeavyVehiclesWorld.Systems
{
    /// <summary>
    /// Step 3 — Post-processing Global Volume + URP polish.
    ///
    /// Applied at runtime (Awake) so it works in both Editor Play mode and
    /// built APK/Windows builds without any manual setup.
    ///
    /// Settings tuned for a bright, clean, stylized-realistic mobile look:
    ///   • Bloom: soft glow on headlights and bright surfaces
    ///   • Color Grading (ACES tonemapping): punchy, saturated, no yellow blowout
    ///   • Vignette: subtle edge darkening
    ///   • Depth of Field: disabled (mobile perf + open-world readability)
    ///   • Film Grain: very subtle
    ///   • Chromatic Aberration: off (too harsh on mobile)
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class HVW_PostProcessing : MonoBehaviour
    {
        public static HVW_PostProcessing Instance { get; private set; }

        // ── Inspector knobs (realistic daylight ACES filmlike look) ────────────
        [Header("Bloom")]
        [Range(0f, 2f)]  public float bloomThreshold  = 1.05f;
        [Range(0f, 1f)]  public float bloomIntensity  = 0.22f;
        [Range(0f, 1f)]  public float bloomScatter    = 0.65f;

        [Header("Color Grading")]
        [Range(-1f, 1f)] public float postExposure    = 0.06f;
        [Range(-100f, 100f)] public float contrast    = 16f;
        [Range(-100f, 100f)] public float saturation  = 11f;
        [Range(1500f, 20000f)] public float colorTempK = 6500f;

        [Header("Vignette")]
        [Range(0f, 1f)]  public float vignetteIntensity = 0.18f;
        [Range(0f, 1f)]  public float vignetteSmoothness = 0.45f;

        [Header("Film Grain")]
        [Range(0f, 1f)]  public float grainIntensity  = 0.0f;

        private Volume _volume;

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;

            SetupGlobalVolume();
        }

        private void SetupGlobalVolume()
        {
            // Reuse GlobalPostProcessVolume if present so there is a single unified Global Volume
            var existingGo = GameObject.Find("GlobalPostProcessVolume");
            if (existingGo != null && existingGo != gameObject)
            {
                _volume = existingGo.GetComponent<Volume>();
                var selfVol = GetComponent<Volume>();
                if (selfVol != null) Destroy(selfVol);
            }
            else
            {
                _volume = GetComponent<Volume>();
                if (_volume == null) _volume = gameObject.AddComponent<Volume>();
            }
            if (_volume == null) _volume = existingGo.AddComponent<Volume>();

            _volume.isGlobal   = true;
            _volume.priority   = 10;
            if (_volume.profile == null)
            {
                _volume.profile = ScriptableObject.CreateInstance<VolumeProfile>();
                _volume.profile.name = "HVW_PostProcessProfile";
            }

            // ── Tonemapping (ACES) ───────────────────────────────────────────
            if (!_volume.profile.TryGet<Tonemapping>(out var tone))
                tone = _volume.profile.Add<Tonemapping>(overrides: true);
            tone.mode.Override(TonemappingMode.ACES);

            // ── Bloom ────────────────────────────────────────────────────────
            if (!_volume.profile.TryGet<Bloom>(out var bloom))
                bloom = _volume.profile.Add<Bloom>(overrides: true);
            bloom.threshold.Override(bloomThreshold);
            bloom.intensity.Override(bloomIntensity);
            bloom.scatter.Override(bloomScatter);
            bloom.highQualityFiltering.Override(false);

            // ── Color Adjustments ────────────────────────────────────────────
            if (!_volume.profile.TryGet<ColorAdjustments>(out var ca))
                ca = _volume.profile.Add<ColorAdjustments>(overrides: true);
            ca.postExposure.Override(postExposure);
            ca.contrast.Override(contrast);
            ca.saturation.Override(saturation);
            ca.colorFilter.Override(Color.white);

            // ── White Balance (cool/neutral daylight) ────────────────────────
            if (!_volume.profile.TryGet<WhiteBalance>(out var wb))
                wb = _volume.profile.Add<WhiteBalance>(overrides: true);
            float tintK = Mathf.Clamp((colorTempK - 6500f) / 100f, -100f, 100f);
            wb.temperature.Override(tintK);
            wb.tint.Override(0f);

            // ── Vignette ─────────────────────────────────────────────────────
            if (!_volume.profile.TryGet<Vignette>(out var vig))
                vig = _volume.profile.Add<Vignette>(overrides: true);
            vig.intensity.Override(vignetteIntensity);
            vig.smoothness.Override(vignetteSmoothness);
            vig.rounded.Override(true);

            // ── Film Grain (disabled by default for clean realistic sharpness) ──
            if (_volume.profile.TryGet<FilmGrain>(out var fg))
                fg.active = grainIntensity > 0.001f;
            else if (grainIntensity > 0.001f)
            {
                fg = _volume.profile.Add<FilmGrain>(overrides: true);
                fg.type.Override(FilmGrainLookup.Thin1);
                fg.intensity.Override(grainIntensity);
                fg.response.Override(0.8f);
            }

            Debug.Log("[HVW_PostProcessing] Unified Global Volume applied: ACES + Bloom + ColorGrading + Vignette");
        }
    }
}
