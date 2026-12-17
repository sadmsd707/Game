using UnityEngine;
using UnityEngine.Rendering;
using HeavyVehiclesWorld.Vehicles;

namespace HeavyVehiclesWorld.Systems
{
    /// <summary>
    /// Step 3 — Vehicle Lighting: headlights, brake lights, wheel dust.
    ///
    /// Added to each vehicle at runtime by HVW_WorldInitializer.
    /// Does NOT touch WheelColliders, Rigidbody, or existing vehicle logic.
    /// </summary>
    public class HVW_VehicleLights : MonoBehaviour
    {
        [Header("Headlights")]
        public Light leftHeadlight;
        public Light rightHeadlight;

        [Header("Brake Lights")]
        public Renderer leftBrakeRenderer;
        public Renderer rightBrakeRenderer;
        public Color brakeEmissiveOn  = new Color(2.5f, 0.1f, 0.05f); // HDR red
        public Color brakeEmissiveOff = Color.black;

        [Header("Wheel Dust")]
        public ParticleSystem[] wheelDustSystems;

        [Header("Diesel Exhaust")]
        public ParticleSystem dieselExhaustSystem;
        public bool AreHeadlightsOn { get; private set; } = true;

        private VehicleController _ctrl;
        private AudioSource _sfxSource;
        private AudioClip _hornClip;
        private AudioClip _airBrakeClip;
        private bool _brakeLit;
        private bool _wasMovingFast;
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

        private void Awake()
        {
            _ctrl = GetComponent<VehicleController>()
                 ?? GetComponentInParent<VehicleController>();
        }

        private void Start()
        {
            var box = GetComponent<BoxCollider>();
            float halfW = box != null ? box.size.x * 0.34f : 0.45f;
            float frontZ = box != null ? box.size.z * 0.48f : 1.8f;
            float lightY = box != null ? box.center.y : 0.7f;

            // Auto-build bounds-aligned headlights if none assigned in inspector
            if (leftHeadlight  == null) leftHeadlight  = CreateHeadlight("HL_Left",  new Vector3(-halfW, lightY, frontZ));
            if (rightHeadlight == null) rightHeadlight = CreateHeadlight("HL_Right", new Vector3( halfW, lightY, frontZ));

            SetHeadlights(true);

            // Auto-find brake light renderers by name
            if (leftBrakeRenderer  == null) leftBrakeRenderer  = FindChildRenderer("BrakeLight_L");
            if (rightBrakeRenderer == null) rightBrakeRenderer = FindChildRenderer("BrakeLight_R");

            // Build wheel dust if wheel dust systems are not assigned
            if (wheelDustSystems == null || wheelDustSystems.Length == 0)
                wheelDustSystems = BuildWheelDust();

            // Build realistic black diesel exhaust plume for heavy vehicles (not SUV car)
            if (dieselExhaustSystem == null && _ctrl != null && _ctrl.vehicleType != VehicleType.Car)
                dieselExhaustSystem = BuildDieselExhaust(box);

            SetupVehicleSfx();
            SetBrakeLights(false);
        }

        public void SetHeadlights(bool on)
        {
            AreHeadlightsOn = on;
            if (leftHeadlight)  leftHeadlight.enabled  = on;
            if (rightHeadlight) rightHeadlight.enabled = on;
        }

        public void ToggleHeadlights() => SetHeadlights(!AreHeadlightsOn);

        public void PlayHorn()
        {
            if (_sfxSource == null || _hornClip == null) return;
            _sfxSource.PlayOneShot(_hornClip, 0.75f);
        }

        private void Update()
        {
            if (_ctrl == null) return;

            bool active = _ctrl.isOccupied && _ctrl.engineRunning;

            // Brake light + air-brake hiss on heavy STOP press
            bool braking = _ctrl.IsBraking;
            if (braking != _brakeLit)
            {
                SetBrakeLights(braking);
                if (braking && active && _wasMovingFast &&
                    (_ctrl.vehicleType == VehicleType.Truck || _ctrl.vehicleType == VehicleType.Tractor || _ctrl.vehicleType == VehicleType.Harvester))
                {
                    if (_sfxSource != null && _airBrakeClip != null)
                        _sfxSource.PlayOneShot(_airBrakeClip, 0.55f);
                }
                _brakeLit = braking;
            }

            float speed = _ctrl.rb != null ? _ctrl.rb.linearVelocity.magnitude : 0f;
            _wasMovingFast = speed > 2.2f;

            // Wheel dust: active when moving on ground
            bool moving = active && speed > 0.5f;
            foreach (var ps in wheelDustSystems)
            {
                if (ps == null) continue;
                if (moving && !ps.isPlaying) ps.Play();
                else if (!moving && ps.isPlaying) ps.Stop();
            }

            // Diesel exhaust smoke: idle chug + heavy dark soot plume under throttle load
            if (dieselExhaustSystem != null)
            {
                if (active)
                {
                    if (!dieselExhaustSystem.isPlaying) dieselExhaustSystem.Play();
                    var em = dieselExhaustSystem.emission;
                    float load = Mathf.Clamp01(Mathf.Abs(_ctrl.throttleInput) + (_ctrl.engineRPM / Mathf.Max(1000f, _ctrl.maxRPM)) * 0.35f);
                    em.rateOverTime = Mathf.Lerp(6f, 28f, load);
                    var main = dieselExhaustSystem.main;
                    main.startSpeed = Mathf.Lerp(1.1f, 3.2f, load);
                    main.startColor = Color.Lerp(new Color(0.22f, 0.22f, 0.24f, 0.35f), new Color(0.05f, 0.05f, 0.06f, 0.68f), load);
                }
                else if (dieselExhaustSystem.isPlaying)
                {
                    dieselExhaustSystem.Stop();
                }
            }
        }

        private void SetBrakeLights(bool on)
        {
            SetEmissive(leftBrakeRenderer,  on ? brakeEmissiveOn : brakeEmissiveOff);
            SetEmissive(rightBrakeRenderer, on ? brakeEmissiveOn : brakeEmissiveOff);
        }

        private static void SetEmissive(Renderer r, Color col)
        {
            if (r == null) return;
            var mpb = new MaterialPropertyBlock();
            r.GetPropertyBlock(mpb);
            mpb.SetColor(EmissionColor, col);
            r.SetPropertyBlock(mpb);
        }

        private Light CreateHeadlight(string childName, Vector3 localPos)
        {
            var go = new GameObject(childName);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(10f, 0f, 0f); // slightly downward
            var l = go.AddComponent<Light>();
            l.type      = LightType.Spot;
            l.color     = new Color(1.0f, 0.98f, 0.90f); // warm white
            l.intensity = 2.0f;
            l.range     = 25f;
            l.spotAngle = 55f;
            l.shadows   = LightShadows.None; // mobile perf
            return l;
        }

        private Renderer FindChildRenderer(string childName)
        {
            var t = transform.Find(childName);
            if (t == null) t = transform.Find($"Model/{childName}");
            if (t == null) t = transform.Find($"ImportedModel/{childName}");
            return t?.GetComponent<Renderer>();
        }

        private ParticleSystem[] BuildWheelDust()
        {
            // Find WheelCollider positions and add a small dust particle system above each
            var wcs = GetComponentsInChildren<UnityEngine.WheelCollider>();
            if (wcs == null || wcs.Length == 0) return new ParticleSystem[0];

            var list = new System.Collections.Generic.List<ParticleSystem>();
            foreach (var wc in wcs)
            {
                var go  = new GameObject($"WheelDust_{wc.name}");
                go.transform.SetParent(wc.transform, false);
                go.transform.localPosition = Vector3.zero;

                var ps  = go.AddComponent<ParticleSystem>();
                var main = ps.main;
                main.startLifetime  = 0.6f;
                main.startSpeed     = 1.5f;
                main.startSize      = new ParticleSystem.MinMaxCurve(0.15f, 0.35f);
                main.startColor     = new Color(0.72f, 0.62f, 0.48f, 0.5f); // dusty tan
                main.maxParticles   = 30;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.loop = true;
                main.playOnAwake = false;

                var emission = ps.emission;
                emission.enabled = true;
                emission.rateOverTime = 15f;

                var shape = ps.shape;
                shape.enabled = true;
                shape.shapeType = ParticleSystemShapeType.Circle;
                shape.radius = 0.3f;

                // URP particle shader
                var mr = go.GetComponent<ParticleSystemRenderer>();
                var mat = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
                if (mat != null) mr.material = mat;

                ps.Stop();
                list.Add(ps);
            }
            return list.ToArray();
        }

        private ParticleSystem BuildDieselExhaust(BoxCollider box)
        {
            Vector3 stackPos = new Vector3(-0.38f, 2.35f, 0.55f);
            if (_ctrl != null)
            {
                switch (_ctrl.vehicleType)
                {
                    case VehicleType.Tractor:   stackPos = new Vector3(0.32f, 2.25f, 0.72f); break;
                    case VehicleType.Truck:     stackPos = new Vector3(-0.85f, 3.05f, 1.35f); break;
                    case VehicleType.JCB:       stackPos = new Vector3(0.45f, 2.55f, 0.65f); break;
                    case VehicleType.Excavator: stackPos = new Vector3(-0.75f, 2.65f, -0.95f); break;
                    case VehicleType.Harvester: stackPos = new Vector3(-0.80f, 3.35f, -1.25f); break;
                }
            }
            else if (box != null)
            {
                stackPos = new Vector3(-box.size.x * 0.25f, box.center.y + box.size.y * 0.65f, 0f);
            }

            var go = new GameObject("DieselExhaust_PS");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = stackPos;
            go.transform.localRotation = Quaternion.Euler(-75f, 0f, 0f);

            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.startLifetime   = new ParticleSystem.MinMaxCurve(0.85f, 1.45f);
            main.startSpeed      = 1.8f;
            main.startSize       = new ParticleSystem.MinMaxCurve(0.14f, 0.42f);
            main.startColor      = new Color(0.10f, 0.10f, 0.11f, 0.55f);
            main.gravityModifier = -0.18f;
            main.maxParticles    = 60;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.loop            = true;
            main.playOnAwake     = false;

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.45f), new Keyframe(0.5f, 1.15f), new Keyframe(1f, 1.75f)));

            var colOverLife = ps.colorOverLifetime;
            colOverLife.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(new Color(0.08f, 0.08f, 0.09f), 0f), new GradientColorKey(new Color(0.28f, 0.28f, 0.30f), 1f) },
                new[] { new GradientAlphaKey(0.65f, 0f), new GradientAlphaKey(0.0f, 1f) });
            colOverLife.color = grad;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 12f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 14f;
            shape.radius = 0.06f;

            var mr = go.GetComponent<ParticleSystemRenderer>();
            mr.sharedMaterial = CreateSoftSmokeParticleMaterial("M_DieselExhaust_Soft", new Color(0.14f, 0.14f, 0.15f, 0.72f));

            ps.Stop();
            return ps;
        }

        private static Material _sharedSoftSmokeMat;
        public static Material CreateSoftSmokeParticleMaterial(string matName, Color tint)
        {
            // Sprites/Default guarantees clean SrcAlpha/OneMinusSrcAlpha circular transparency across URP Player & Android builds
            Shader pShader = Shader.Find("Sprites/Default")
                          ?? Shader.Find("Universal Render Pipeline/Particles/Unlit")
                          ?? Shader.Find("Particles/Standard Unlit");
            var mat = new Material(pShader) { name = matName };

            // 64x64 radial gaussian puff texture so particles are soft round wisps, never opaque squares
            const int sz = 64;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            float half = (sz - 1) * 0.5f;
            for (int y = 0; y < sz; y++)
            for (int x = 0; x < sz; x++)
            {
                float dx = (x - half) / half;
                float dy = (y - half) / half;
                float r2 = dx * dx + dy * dy;
                float a = Mathf.Clamp01(Mathf.Exp(-r2 * 4.2f) - 0.04f);
                tex.SetPixel(x, y, new Color(tint.r, tint.g, tint.b, a * tint.a));
            }
            tex.Apply();

            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            mat.renderQueue = 3000;
            return mat;
        }

        private void SetupVehicleSfx()
        {
            _sfxSource = gameObject.AddComponent<AudioSource>();
            _sfxSource.playOnAwake = false;
            _sfxSource.loop = false;
            _sfxSource.spatialBlend = 0.2f;

            int sr = 22050;
            // Dual-tone truck/tractor air horn
            int hornSamples = (int)(sr * 0.45f);
            float[] h = new float[hornSamples];
            float f1 = (_ctrl != null && _ctrl.vehicleType == VehicleType.Truck) ? 185f : 275f;
            float f2 = (_ctrl != null && _ctrl.vehicleType == VehicleType.Truck) ? 232f : 346f;
            for (int i = 0; i < hornSamples; i++)
            {
                float t = i / (float)sr;
                float env = Mathf.Sin(Mathf.Clamp01(t / 0.04f) * Mathf.PI * 0.5f) * Mathf.Clamp01((0.45f - t) / 0.05f);
                h[i] = Mathf.Clamp((Mathf.Sin(2f * Mathf.PI * f1 * t) + 0.85f * Mathf.Sin(2f * Mathf.PI * f2 * t)) * 0.35f * env, -1f, 1f);
            }
            _hornClip = AudioClip.Create("HVW_HornSFX", hornSamples, 1, sr, false);
            _hornClip.SetData(h, 0);

            // Air-brake pressure release hiss
            int brakeSamples = (int)(sr * 0.28f);
            float[] b = new float[brakeSamples];
            for (int i = 0; i < brakeSamples; i++)
            {
                float t = i / (float)sr;
                float env = (1f - t / 0.28f);
                b[i] = (UnityEngine.Random.value * 2f - 1f) * env * env * 0.28f;
            }
            _airBrakeClip = AudioClip.Create("HVW_AirBrakeSFX", brakeSamples, 1, sr, false);
            _airBrakeClip.SetData(b, 0);
        }
    }
}
