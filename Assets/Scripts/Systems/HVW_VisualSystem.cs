using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using System.Collections.Generic;

namespace HeavyVehiclesWorld.Systems
{
    /// <summary>
    /// Master Visual & PBR System for HeavyVehiclesWorld.
    /// Handles PBR URP/Lit material configuration with texture slots (Albedo, Normal, Smoothness/Metallic),
    /// balanced daylight lighting (removes yellow blowout, soft shadows, HDRI skybox, light probes),
    /// TerrainLayer configuration with slots for textures, grass detail, and Terrain Tree system.
    /// </summary>
    [ExecuteAlways]
    [DefaultExecutionOrder(-1100)]
    public class HVW_VisualSystem : MonoBehaviour
    {
        public static HVW_VisualSystem Instance { get; private set; }

        [Header("Lighting Settings")]
        [Tooltip("Target Directional Light for sun")]
        public Light sunLight;
        public Color daylightColor = new Color(1.0f, 0.95f, 0.87f);
        public float daylightIntensity = 1.85f;
        public Vector3 sunAngles = new Vector3(36f, -42f, 0f);

        [Header("Skybox & Ambient")]
        public Material customSkyboxMaterial;
        public Texture2D hdriPanoramicTexture;

        [Header("PBR Material Slots")]
        public Material carBodyPBR;
        public Material truckBodyPBR;
        public Material tractorBodyPBR;
        public Material jcbBodyPBR;
        public Material excavatorBodyPBR;
        public Material harvesterBodyPBR;
        public Material rubberTiresPBR;
        public Material metalPartsPBR;
        public Material glassPBR;
        public Material asphaltRoadPBR;
        public Material concreteCurbsPBR;
        public Material constructionPropsPBR;

        [Header("Terrain Layer Slots")]
        public Terrain targetTerrain;
        public TerrainLayer grassLayer;
        public TerrainLayer dirtLayer;
        public TerrainLayer asphaltLayer;
        public TerrainLayer rockLayer;

        [Header("Terrain Tree & Detail Prototypes")]
        public GameObject treePrototypePrefab;
        public Texture2D grassDetailTexture;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                // Destroy only the duplicate component so host GameObjects like WorldInitializer stay alive
                Destroy(this);
                return;
            }
            Instance = this;

            ApplyCalibratedLighting();
            InitializePBRMaterials();
            ConfigureTerrainSystem();
            SetupLightProbeGrid();
            SetupReflectionProbe();
            SetupPostProcessing();
            CheckMissingAssetsWarnings();
        }

        // ══════════════════════════════════════════════════════════════════════
        // 1. CALIBRATED LIGHTING & SKYBOX (REMOVES YELLOW BLOWOUT)
        // ══════════════════════════════════════════════════════════════════════
        public void ApplyCalibratedLighting()
        {
            if (sunLight == null)
            {
                var lightGo = GameObject.Find("Directional Light");
                if (lightGo != null) sunLight = lightGo.GetComponent<Light>();
                else
                {
                    lightGo = new GameObject("Directional Light");
                    sunLight = lightGo.AddComponent<Light>();
                    sunLight.type = LightType.Directional;
                }
            }

            if (sunLight != null)
            {
                sunLight.type = LightType.Directional;
                sunLight.color = daylightColor;
                sunLight.intensity = daylightIntensity;
                sunLight.transform.rotation = Quaternion.Euler(sunAngles);

                // Calibrated Soft Shadows with tight ground tire contact
                sunLight.shadows = LightShadows.Soft;
                sunLight.shadowStrength = 0.88f;
                sunLight.shadowBias = 0.008f;
                sunLight.shadowNormalBias = 0.16f;
            }

            // Skybox setup: custom material -> Resources/Skybox -> HDRI panorama -> calibrated procedural sky
            if (customSkyboxMaterial == null)
            {
                customSkyboxMaterial = Resources.Load<Material>("Skybox/HDRISkybox_ClearSky");
            }

            bool hasRealSkybox = false;
            if (customSkyboxMaterial != null && customSkyboxMaterial.shader != null && customSkyboxMaterial.shader.isSupported)
            {
                RenderSettings.skybox = customSkyboxMaterial;
                hasRealSkybox = true;
            }
            else if (hdriPanoramicTexture != null)
            {
                var panoShader = Shader.Find("Skybox/Panoramic");
                if (panoShader != null)
                {
                    var panoMat = new Material(panoShader);
                    panoMat.SetTexture("_MainTex", hdriPanoramicTexture);
                    panoMat.SetFloat("_Exposure", 1.05f);
                    RenderSettings.skybox = panoMat;
                    hasRealSkybox = true;
                }
            }
            else
            {
                var proceduralSkyShader = Shader.Find("Skybox/Procedural");
                if (proceduralSkyShader != null)
                {
                    var skyMat = new Material(proceduralSkyShader);
                    skyMat.SetFloat("_SunSize", 0.03f);
                    skyMat.SetFloat("_AtmosphereThickness", 0.9f);
                    skyMat.SetColor("_SkyTint", new Color(0.38f, 0.62f, 0.92f));
                    skyMat.SetColor("_GroundColor", new Color(0.55f, 0.60f, 0.68f));
                    skyMat.SetFloat("_Exposure", 1.05f);
                    RenderSettings.skybox = skyMat;
                }
            }

            // Ensure Main Camera clears safely and enables URP post processing
            var cam = Camera.main;
            if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.Skybox;
                cam.backgroundColor = new Color(0.42f, 0.65f, 0.90f);
                var urpCam = cam.GetComponent<UniversalAdditionalCameraData>();
                if (urpCam != null)
                {
                    urpCam.renderPostProcessing = true;
                    urpCam.renderShadows = true;
                }
            }

            if (hasRealSkybox)
            {
                RenderSettings.ambientMode = AmbientMode.Skybox;
                RenderSettings.ambientIntensity = 0.72f;
                RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
                RenderSettings.reflectionIntensity = 1.05f;
                if (Application.isPlaying) DynamicGI.UpdateEnvironment();
            }
            else
            {
                RenderSettings.ambientMode = AmbientMode.Trilight;
                RenderSettings.ambientSkyColor     = new Color(0.56f, 0.67f, 0.80f);
                RenderSettings.ambientEquatorColor = new Color(0.46f, 0.51f, 0.57f);
                RenderSettings.ambientGroundColor  = new Color(0.30f, 0.32f, 0.34f);
            }

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.68f, 0.78f, 0.89f);
            RenderSettings.fogDensity = 0.0010f;
        }

        // ══════════════════════════════════════════════════════════════════════
        // 2. PBR MATERIAL FACTORY & SLOT CONFIGURATION
        // ══════════════════════════════════════════════════════════════════════
        public void InitializePBRMaterials()
        {
            Shader pbrShader = GetSafeShader();

            // Car: Metallic Cobalt Blue
            carBodyPBR = CreatePBRMaterial(pbrShader, "M_PBR_Car_Body",
                new Color(0.12f, 0.42f, 0.85f), metallic: 0.75f, smoothness: 0.85f);

            // Truck: Heavy Industrial White
            truckBodyPBR = CreatePBRMaterial(pbrShader, "M_PBR_Truck_Body",
                new Color(0.88f, 0.88f, 0.90f), metallic: 0.35f, smoothness: 0.65f);

            // Tractor: Agriculture Green
            tractorBodyPBR = CreatePBRMaterial(pbrShader, "M_PBR_Tractor_Body",
                new Color(0.16f, 0.62f, 0.22f), metallic: 0.25f, smoothness: 0.60f);

            // JCB: Construction Yellow
            jcbBodyPBR = CreatePBRMaterial(pbrShader, "M_PBR_JCB_Body",
                new Color(0.98f, 0.78f, 0.05f), metallic: 0.20f, smoothness: 0.55f);

            // Excavator: Industrial Orange
            excavatorBodyPBR = CreatePBRMaterial(pbrShader, "M_PBR_Excavator_Body",
                new Color(0.95f, 0.45f, 0.08f), metallic: 0.25f, smoothness: 0.50f);

            // Harvester: Combine Forest Green
            harvesterBodyPBR = CreatePBRMaterial(pbrShader, "M_PBR_Harvester_Body",
                new Color(0.12f, 0.52f, 0.18f), metallic: 0.30f, smoothness: 0.60f);

            // Rubber Tires: Matte Dark Grey/Black
            rubberTiresPBR = CreatePBRMaterial(pbrShader, "M_PBR_Rubber_Tires",
                new Color(0.10f, 0.10f, 0.10f), metallic: 0.02f, smoothness: 0.25f);

            // Metal Parts / Chassis / Rims: Dark Steel
            metalPartsPBR = CreatePBRMaterial(pbrShader, "M_PBR_MetalParts",
                new Color(0.25f, 0.26f, 0.28f), metallic: 0.85f, smoothness: 0.65f);

            // Glass: Tinted Reflective Glass
            glassPBR = CreatePBRMaterial(pbrShader, "M_PBR_Glass",
                new Color(0.15f, 0.20f, 0.25f, 0.70f), metallic: 0.10f, smoothness: 0.95f);

            // Road: Dark Asphalt
            asphaltRoadPBR = CreatePBRMaterial(pbrShader, "M_PBR_Asphalt_Road",
                new Color(0.18f, 0.18f, 0.20f), metallic: 0.05f, smoothness: 0.20f);

            // Curbs: Concrete Red / White
            concreteCurbsPBR = CreatePBRMaterial(pbrShader, "M_PBR_Concrete_Curbs",
                new Color(0.80f, 0.25f, 0.25f), metallic: 0.02f, smoothness: 0.15f);

            // Props: Construction Hazard Orange
            constructionPropsPBR = CreatePBRMaterial(pbrShader, "M_PBR_Construction_Props",
                new Color(1.0f, 0.45f, 0.05f), metallic: 0.10f, smoothness: 0.40f);
        }

        public static Shader GetSafeShader()
        {
            Shader s = null;
            if (GraphicsSettings.currentRenderPipeline != null)
            {
                s = Shader.Find("Universal Render Pipeline/Lit");
            }
            if (s == null) s = Shader.Find("Standard");
            if (s == null) s = Shader.Find("Mobile/Diffuse");
            if (s == null) s = Shader.Find("Diffuse");
            if (s == null) s = Shader.Find("Unlit/Color");
            return s;
        }

        public static Texture2D CreateProceduralTexture(Color col, int size = 64)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color[size * size];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = col;
            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

        public static Texture2D CreateProceduralNormalMap(int size = 64)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (Mathf.PerlinNoise(x * 0.15f, y * 0.15f) - 0.5f) * 0.35f;
                    float ny = (Mathf.PerlinNoise(x * 0.15f + 50f, y * 0.15f + 50f) - 0.5f) * 0.35f;
                    Vector3 normal = new Vector3(nx, ny, 1f).normalized;
                    pixels[y * size + x] = new Color(normal.x * 0.5f + 0.5f, normal.y * 0.5f + 0.5f, normal.z * 0.5f + 0.5f, 1f);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

        public static Texture2D CreateProceduralGrassBladeTexture()
        {
            int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color[size * size];
            Color grassGreen = new Color(0.28f, 0.65f, 0.22f, 1f);
            Color transparent = new Color(0f, 0f, 0f, 0f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / size;
                    float v = (float)y / size;
                    bool isBlade = (Mathf.Abs(u - 0.5f) < (1f - v) * 0.18f) ||
                                  (Mathf.Abs(u - 0.35f - (1f - v) * 0.15f) < (1f - v) * 0.12f) ||
                                  (Mathf.Abs(u - 0.65f + (1f - v) * 0.15f) < (1f - v) * 0.12f);
                    pixels[y * size + x] = (isBlade && v < 0.95f) ? grassGreen : transparent;
                }
            }
            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

        public Material CreatePBRMaterial(Shader shader, string name, Color baseColor, float metallic, float smoothness)
        {
            if (shader == null || !shader.isSupported) shader = GetSafeShader();
            var mat = new Material(shader) { name = name };

            Texture2D tex = CreateProceduralTexture(baseColor, 32);
            Texture2D nrm = CreateProceduralNormalMap(32);

            // Both URP & Standard / Mobile compatible assignments
            if (mat.HasProperty("_BaseMap"))   mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_MainTex"))   mat.SetTexture("_MainTex", tex);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
            if (mat.HasProperty("_Color"))     mat.SetColor("_Color", baseColor);

            if (mat.HasProperty("_BumpMap"))
            {
                mat.SetTexture("_BumpMap", nrm);
                mat.EnableKeyword("_NORMALMAP");
            }

            if (mat.HasProperty("_Metallic"))   mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", smoothness);

            return mat;
        }

        // ══════════════════════════════════════════════════════════════════════
        // 3. TERRAIN SYSTEM & TERRAIN LAYERS CONFIGURATION
        // ══════════════════════════════════════════════════════════════════════
        public void ConfigureTerrainSystem()
        {
            var terrainGo = GameObject.Find("Terrain");
            if (terrainGo == null)
            {
                var tObj = Object.FindAnyObjectByType<Terrain>();
                if (tObj != null) terrainGo = tObj.gameObject;
            }

            if (terrainGo != null)
            {
                targetTerrain = terrainGo.GetComponent<Terrain>();
            }

            // ── Step 2: Try to load real PBR textures from Resources/ first ──
            bool realTexturesLoaded = TryLoadRealTerrainTextures();
            if (realTexturesLoaded)
            {
                Debug.Log("[VisualSystem] Real PBR terrain textures loaded from Resources/.");
            }
            else
            {
                Debug.LogWarning("[VisualSystem] Real PBR textures not found in Resources/ — using procedural fallback.");
                HVW_DiagnosticsOverlay.AddWarning("Terrain: using procedural textures. Place PBR PNGs in Assets/Resources/Terrain/.");
            }

            var normalMap = CreateProceduralNormalMap(64);

            // Create TerrainLayers with procedural textures and normal maps
            if (grassLayer == null)
            {
                grassLayer = new TerrainLayer
                {
                    name = "Layer_Grass",
                    tileSize = new Vector2(10f, 10f),
                    smoothness = 0.2f,
                    metallic = 0.0f,
                    diffuseTexture = CreateProceduralTexture(new Color(0.26f, 0.50f, 0.22f), 64),
                    normalMapTexture = normalMap
                };
            }
            else if (grassLayer.diffuseTexture == null)
            {
                grassLayer.diffuseTexture = CreateProceduralTexture(new Color(0.26f, 0.50f, 0.22f), 64);
                if (grassLayer.normalMapTexture == null) grassLayer.normalMapTexture = normalMap;
            }

            if (dirtLayer == null)
            {
                dirtLayer = new TerrainLayer
                {
                    name = "Layer_Dirt",
                    tileSize = new Vector2(8f, 8f),
                    smoothness = 0.15f,
                    metallic = 0.0f,
                    diffuseTexture = CreateProceduralTexture(new Color(0.48f, 0.35f, 0.20f), 64),
                    normalMapTexture = normalMap
                };
            }
            else if (dirtLayer.diffuseTexture == null)
            {
                dirtLayer.diffuseTexture = CreateProceduralTexture(new Color(0.48f, 0.35f, 0.20f), 64);
                if (dirtLayer.normalMapTexture == null) dirtLayer.normalMapTexture = normalMap;
            }

            if (asphaltLayer == null)
            {
                asphaltLayer = new TerrainLayer
                {
                    name = "Layer_Asphalt",
                    tileSize = new Vector2(12f, 12f),
                    smoothness = 0.25f,
                    metallic = 0.05f,
                    diffuseTexture = CreateProceduralTexture(new Color(0.18f, 0.18f, 0.20f), 64),
                    normalMapTexture = normalMap
                };
            }
            else if (asphaltLayer.diffuseTexture == null)
            {
                asphaltLayer.diffuseTexture = CreateProceduralTexture(new Color(0.18f, 0.18f, 0.20f), 64);
                if (asphaltLayer.normalMapTexture == null) asphaltLayer.normalMapTexture = normalMap;
            }

            if (rockLayer == null)
            {
                rockLayer = new TerrainLayer
                {
                    name = "Layer_Rock",
                    tileSize = new Vector2(14f, 14f),
                    smoothness = 0.18f,
                    metallic = 0.05f,
                    diffuseTexture = CreateProceduralTexture(new Color(0.42f, 0.42f, 0.45f), 64),
                    normalMapTexture = normalMap
                };
            }
            else if (rockLayer.diffuseTexture == null)
            {
                rockLayer.diffuseTexture = CreateProceduralTexture(new Color(0.42f, 0.42f, 0.45f), 64);
                if (rockLayer.normalMapTexture == null) rockLayer.normalMapTexture = normalMap;
            }

            if (targetTerrain != null && targetTerrain.terrainData != null)
            {
                var td = targetTerrain.terrainData;
                // Check TerrainLayers
                var layers = new TerrainLayer[]
                {
                    grassLayer,
                    dirtLayer,
                    asphaltLayer,
                    rockLayer
                };
                td.terrainLayers = layers;

                // Sculpt surrounding valley hills cleanly around flat 280x280m central plateau
                SculptTerrainHeightmap(td);

                // Paint 512x512 organically feathered Terrain Alphamaps across zones & mountain slopes
                PaintTerrainAlphamaps(td);

                // Clear legacy TerrainData treePrototypes (avoids Nature/Soft Occlusion shader warning & shadow loss);
                // trees are placed as real GPU-instanced URP Oak/Birch prefabs below and in BuildWorldProps.
                td.treeInstances = new TreeInstance[0];
                td.treePrototypes = new TreePrototype[0];
                if (Application.isPlaying)
                    PopulateHillsideTrees(targetTerrain);

                // Configure Terrain Detail Grass Prototypes and Layers
                if (grassDetailTexture == null)
                {
                    grassDetailTexture = Resources.Load<Texture2D>("Environment/GrassBlade_Billboard") ?? CreateProceduralGrassBladeTexture();
                }
                var detailProto = new DetailPrototype
                {
                    prototypeTexture = grassDetailTexture,
                    renderMode = DetailRenderMode.GrassBillboard,
                    minWidth = 0.7f,
                    maxWidth = 1.4f,
                    minHeight = 0.45f,
                    maxHeight = 1.05f,
                    healthyColor = new Color(0.28f, 0.54f, 0.16f),
                    dryColor = new Color(0.55f, 0.54f, 0.22f)
                };
                td.detailPrototypes = new DetailPrototype[] { detailProto };
                PopulateGrassDetails(td);

                targetTerrain.drawTreesAndFoliage = true;
                targetTerrain.treeDistance = 650f;
                targetTerrain.treeBillboardDistance = 220f;
                targetTerrain.detailObjectDistance = 145f;
                targetTerrain.detailObjectDensity = 1.0f;
                targetTerrain.basemapDistance = 420f;
            }
        }

        private static bool IsValidTerrainTreePrefab(GameObject prefab)
        {
            if (prefab == null) return false;
            // Scene instances created procedurally cause "couldn't be instanced" warnings if inactive/multi-mesh without asset prefab
            if (prefab.scene.IsValid()) return false;
            return prefab.GetComponentInChildren<MeshFilter>() != null && prefab.GetComponentInChildren<MeshRenderer>() != null;
        }

        // ══════════════════════════════════════════════════════════════════════
        // Step 2 — Runtime PBR terrain texture loader
        // Looks for textures in Resources/Terrain/<name>_diff|nor|mask
        // so the APK can ship real PBR textures without streaming assets.
        // ══════════════════════════════════════════════════════════════════════
        private bool TryLoadRealTerrainTextures()
        {
            var defs = new[]
            {
                new { res="Terrain/grass",   tile=new Vector2(14f,14f), smooth=0.14f, metal=0.00f, layerRef=(System.Action<TerrainLayer>)(l => grassLayer   = l) },
                new { res="Terrain/dirt",    tile=new Vector2(11f,11f), smooth=0.10f, metal=0.00f, layerRef=(System.Action<TerrainLayer>)(l => dirtLayer    = l) },
                new { res="Terrain/asphalt", tile=new Vector2(8f,8f),   smooth=0.22f, metal=0.02f, layerRef=(System.Action<TerrainLayer>)(l => asphaltLayer = l) },
                new { res="Terrain/rock",    tile=new Vector2(16f,16f), smooth=0.12f, metal=0.02f, layerRef=(System.Action<TerrainLayer>)(l => rockLayer    = l) },
            };

            bool anyLoaded = false;
            foreach (var d in defs)
            {
                var diff = Resources.Load<Texture2D>($"{d.res}_diff_1k");
                if (diff == null) continue;

                var mask = Resources.Load<Texture2D>($"{d.res}_mask_1k");
                var layer = new TerrainLayer
                {
                    name           = $"Layer_{System.IO.Path.GetFileName(d.res)}_PBR",
                    tileSize       = d.tile,
                    smoothness     = mask != null ? 1.0f : d.smooth,
                    metallic       = d.metal,
                    diffuseTexture = diff
                };

                var nor = Resources.Load<Texture2D>($"{d.res}_nor_1k");
                if (nor  != null) layer.normalMapTexture = nor;
                if (mask != null) layer.maskMapTexture   = mask;

                d.layerRef(layer);
                anyLoaded = true;
            }

            if (anyLoaded && targetTerrain != null && targetTerrain.terrainData != null)
            {
                var layers = new TerrainLayer[]
                {
                    grassLayer   ?? FallbackLayer("grass",   new Color(0.24f,0.48f,0.18f), new Vector2(10f,10f)),
                    dirtLayer    ?? FallbackLayer("dirt",    new Color(0.45f,0.33f,0.20f), new Vector2(8f,8f)),
                    asphaltLayer ?? FallbackLayer("asphalt", new Color(0.18f,0.19f,0.21f), new Vector2(8f,8f)),
                    rockLayer    ?? FallbackLayer("rock",    new Color(0.44f,0.43f,0.40f), new Vector2(12f,12f)),
                };
                targetTerrain.terrainData.terrainLayers = layers;
            }

            return anyLoaded;
        }

        private TerrainLayer FallbackLayer(string name, Color col, Vector2 tile)
        {
            return new TerrainLayer
            {
                name = $"Layer_{name}_Fallback",
                tileSize = tile,
                diffuseTexture = CreateProceduralTexture(col, 64),
                normalMapTexture = CreateProceduralNormalMap(64)
            };
        }

        public void SculptTerrainHeightmap(TerrainData td)
        {
            if (td == null) return;
            if (td.heightmapResolution < 257)
            {
                Vector3 prevSize = td.size;
                td.heightmapResolution = 257;
                td.size = prevSize;
            }

            int hRes = td.heightmapResolution;
            float[,] heights = new float[hRes, hRes];
            float w = td.size.x;
            float l = td.size.z;
            float maxH = Mathf.Max(1f, td.size.y);

            for (int z = 0; z < hRes; z++)
            {
                for (int x = 0; x < hRes; x++)
                {
                    float wx = ((float)x / (hRes - 1)) * w - w * 0.5f;
                    float wz = ((float)z / (hRes - 1)) * l - l * 0.5f;

                    // Smooth L4 superellipse around central 280x280m basin so corner ridges have zero sharp crease
                    float rx = Mathf.Abs(wx) / 142f;
                    float rz = Mathf.Abs(wz) / 145f;
                    float radial = Mathf.Pow(rx * rx * rx * rx + rz * rz * rz * rz, 0.25f);
                    float mask = Mathf.SmoothStep(0f, 1f, (radial - 1.0f) / 1.15f);

                    if (mask <= 0.0001f)
                    {
                        heights[z, x] = 0f;
                        continue;
                    }

                    // Multi-octave rolling hills with smooth C1-continuous undulations (zero V-fold ridges)
                    float n1 = Mathf.PerlinNoise((wx + 500f) * 0.0055f, (wz + 500f) * 0.0055f);
                    float n2 = Mathf.PerlinNoise((wx + 1200f) * 0.014f, (wz + 1200f) * 0.014f) * 0.35f;
                    float n3 = Mathf.PerlinNoise((wx + 200f) * 0.008f, (wz + 200f) * 0.008f) - 0.5f;
                    float ridge = 1f - Mathf.Clamp01(n3 * n3 * 4f);
                    float boostX = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(-wx / 150f));
                    float boostZ = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((wz + 30f) / 120f));
                    float nwBoost = 1.0f + 0.40f * boostX * boostZ;

                    float worldH = mask * nwBoost * (6f + n1 * 22f + n2 * 10f + ridge * 7f);
                    heights[z, x] = Mathf.Clamp01(worldH / maxH);
                }
            }
            td.SetHeights(0, 0, heights);
        }

        private void PopulateHillsideTrees(Terrain terrain)
        {
            if (terrain == null || terrain.terrainData == null) return;
            if (GameObject.Find("HillsideForest") != null) return;

            var oakPrefab = Resources.Load<GameObject>("Environment/Oak_Tree");
            var birchPrefab = Resources.Load<GameObject>("Environment/Birch_Tree");
            if (oakPrefab == null && birchPrefab == null) return;

            var forestRoot = new GameObject("HillsideForest");
            var td = terrain.terrainData;
            float w = td.size.x;
            float l = td.size.z;
            var rng = new System.Random(42);

            for (int i = 0; i < 360; i++)
            {
                float wx = (float)(rng.NextDouble() * 640.0 - 320.0);
                float wz = (float)(rng.NextDouble() * 640.0 - 320.0);
                if (Mathf.Max(Mathf.Abs(wx), Mathf.Abs(wz)) < 144f) continue;

                float normX = (wx + w * 0.5f) / w;
                float normZ = (wz + l * 0.5f) / l;
                if (td.GetSteepness(normX, normZ) > 26f) continue;

                float wy = terrain.SampleHeight(new Vector3(wx, 0f, wz)) + terrain.transform.position.y;
                var prefab = ((i % 2 == 0 || birchPrefab == null) && oakPrefab != null) ? oakPrefab : birchPrefab;
                var tree = Instantiate(prefab, new Vector3(wx, wy - 0.05f, wz), Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), 0f), forestRoot.transform);
                tree.name = $"HillTree_{i}";
                float s = 0.85f + (float)rng.NextDouble() * 0.45f;
                tree.transform.localScale = Vector3.one * s;
            }
        }

        private void PaintTerrainAlphamaps(TerrainData td)
        {
            if (td.alphamapResolution < 512)
                td.alphamapResolution = 512;

            int res = td.alphamapResolution;
            float[,,] maps = new float[res, res, 4];
            float terrainWidth = td.size.x;
            float terrainLength = td.size.z;

            for (int y = 0; y < res; y++)
            {
                for (int x = 0; x < res; x++)
                {
                    float u = (x + 0.5f) / res;
                    float v = (y + 0.5f) / res;
                    float wx = u * terrainWidth - (terrainWidth * 0.5f);
                    float wz = v * terrainLength - (terrainLength * 0.5f);
                    float slope = td.GetSteepness(u, v);

                    float edgeNoise = (Mathf.PerlinNoise((wx + 310f) * 0.075f, (wz + 710f) * 0.075f) - 0.5f) * 8.0f;
                    float patchNoise = Mathf.PerlinNoise((wx + 90f) * 0.04f, (wz + 140f) * 0.04f);

                    float grass = 1.0f;
                    float dirt = 0.0f;
                    float asphalt = 0.0f;
                    float rock = 0.0f;

                    // Road Track: Asphalt + narrow gravel shoulder matching shortened road network
                    bool onMainRoad = Mathf.Abs(wx) < 8.0f && Mathf.Abs(wz) < 142f;
                    bool onCrossRoad = Mathf.Abs(wz - 50f) < 8.0f && Mathf.Abs(wx) < 130f;
                    if (onMainRoad || onCrossRoad)
                    {
                        asphalt = 1.0f;
                        grass = 0.0f;
                    }
                    else
                    {
                        float dConstr = Mathf.Max(Mathf.Abs(wx - 35f), Mathf.Abs(wz - 35f));
                        if (dConstr < 34f + edgeNoise)
                        {
                            float w = Mathf.SmoothStep(1f, 0f, (dConstr - (24f + edgeNoise)) / 10f);
                            dirt = Mathf.Max(dirt, w * (0.85f + patchNoise * 0.15f));
                            rock = Mathf.Max(rock, w * 0.10f * patchNoise);
                        }

                        float dQuarry = Mathf.Max(Mathf.Abs(wx + 35f), Mathf.Abs(wz - 35f));
                        if (dQuarry < 34f + edgeNoise)
                        {
                            float w = Mathf.SmoothStep(1f, 0f, (dQuarry - (24f + edgeNoise)) / 10f);
                            rock = Mathf.Max(rock, w * 0.85f);
                            dirt = Mathf.Max(dirt, w * 0.15f);
                        }

                        // Farm Wheat Field: rich tilled soil
                        float dxFarm = Mathf.Abs(wx - 45f);
                        float dzFarm = Mathf.Abs(wz + 40f);
                        float dFarm = Mathf.Max(dxFarm, dzFarm);
                        if (dFarm < 43f + edgeNoise * 0.5f)
                        {
                            float w = Mathf.SmoothStep(1f, 0f, (dFarm - (36f + edgeNoise * 0.5f)) / 7f);
                            dirt = Mathf.Max(dirt, w * 0.82f);
                        }

                        // Natural hill slope rock blending
                        if (slope > 16f)
                        {
                            float sr = Mathf.Clamp01((slope - 16f) / 14f);
                            rock = Mathf.Max(rock, sr);
                            dirt = Mathf.Max(dirt, sr * 0.25f);
                        }
                        else if (patchNoise > 0.72f && Mathf.Max(Mathf.Abs(wx), Mathf.Abs(wz)) > 110f)
                        {
                            dirt = Mathf.Max(dirt, (patchNoise - 0.72f) * 2.0f);
                        }

                        grass = Mathf.Max(0f, 1.0f - (dirt + rock));
                    }

                    float total = grass + dirt + asphalt + rock;
                    if (total > 0f)
                    {
                        maps[y, x, 0] = grass / total;
                        maps[y, x, 1] = dirt / total;
                        maps[y, x, 2] = asphalt / total;
                        maps[y, x, 3] = rock / total;
                    }
                    else
                    {
                        maps[y, x, 0] = 1.0f;
                    }
                }
            }
            td.SetAlphamaps(0, 0, maps);
        }

        private GameObject CreateProceduralTreePrefab()
        {
            var treeRoot = new GameObject("Prefab_Tree_Oak");
            var trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            trunk.name = "Trunk";
            trunk.transform.SetParent(treeRoot.transform, false);
            trunk.transform.localPosition = new Vector3(0, 2.5f, 0);
            trunk.transform.localScale = new Vector3(0.7f, 2.5f, 0.7f);
            var woodMat = new Material(GetSafeShader()) { color = new Color(0.35f, 0.22f, 0.12f) };
            trunk.GetComponent<Renderer>().sharedMaterial = woodMat;

            var capCol = trunk.GetComponent<CapsuleCollider>();
            if (capCol == null) capCol = trunk.AddComponent<CapsuleCollider>();
            capCol.radius = 0.45f;
            capCol.height = 5.0f;
            capCol.center = Vector3.zero;

            var foliage = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            foliage.name = "Foliage";
            foliage.transform.SetParent(treeRoot.transform, false);
            foliage.transform.localPosition = new Vector3(0, 6.0f, 0);
            foliage.transform.localScale = new Vector3(4.5f, 4.0f, 4.5f);
            var leavesMat = new Material(GetSafeShader()) { color = new Color(0.18f, 0.48f, 0.15f) };
            foliage.GetComponent<Renderer>().sharedMaterial = leavesMat;
            var leafCol = foliage.GetComponent<Collider>();
            if (leafCol != null)
            {
                if (Application.isPlaying) Destroy(leafCol);
                else DestroyImmediate(leafCol);
            }

            treeRoot.SetActive(false);
            return treeRoot;
        }

        private void PopulateTerrainTrees(Terrain terrain)
        {
            var td = terrain.terrainData;
            if (td.treePrototypes == null || td.treePrototypes.Length == 0) return;

            var treeInstances = new List<TreeInstance>();
            float terrainWidth = td.size.x;
            float terrainLength = td.size.z;
            int protoCount = td.treePrototypes.Length;

            // Scatter realistic trees across outer hillside countryside and distant fields
            var rng = new System.Random(42);
            for (int i = 0; i < 160; i++)
            {
                float wx = (float)(rng.NextDouble() * 680.0 - 340.0);
                float wz = (float)(rng.NextDouble() * 680.0 - 340.0);

                // Keep central work/road area clear for hand-placed hero roadside/site trees
                if (Mathf.Max(Mathf.Abs(wx), Mathf.Abs(wz)) < 115f) continue;
                if (Mathf.Abs(wx) < 22f || Mathf.Abs(wz - 50f) < 22f) continue;

                float normX = (wx + terrainWidth * 0.5f) / terrainWidth;
                float normZ = (wz + terrainLength * 0.5f) / terrainLength;
                if (td.GetSteepness(normX, normZ) > 28f) continue;

                float normY = td.GetInterpolatedHeight(normX, normZ) / td.size.y;
                float scale = 0.75f + (float)rng.NextDouble() * 0.55f;
                int pIdx = i % protoCount;

                treeInstances.Add(new TreeInstance
                {
                    position = new Vector3(normX, normY, normZ),
                    widthScale = scale,
                    heightScale = scale,
                    rotation = (float)(rng.NextDouble() * Mathf.PI * 2.0),
                    color = Color.white,
                    lightmapColor = Color.white,
                    prototypeIndex = pIdx
                });
            }

            td.treeInstances = treeInstances.ToArray();
        }

        private void AddTerrainTree(List<TreeInstance> list, float wx, float wz, float width, float length, int prototypeIdx)
        {
            float normX = (wx + width * 0.5f) / width;
            float normZ = (wz + length * 0.5f) / length;
            if (normX < 0f || normX > 1f || normZ < 0f || normZ > 1f) return;

            var tree = new TreeInstance
            {
                position = new Vector3(normX, 0f, normZ),
                widthScale = 1.0f,
                heightScale = 1.0f,
                color = Color.white,
                lightmapColor = Color.white,
                prototypeIndex = prototypeIdx
            };
            list.Add(tree);
        }

        private void PopulateGrassDetails(TerrainData td)
        {
            if (td.detailPrototypes == null || td.detailPrototypes.Length == 0) return;
            int detailRes = td.detailResolution;
            if (detailRes <= 0) return;

            int[,] grassMap = new int[detailRes, detailRes];
            float terrainWidth = td.size.x;
            float terrainLength = td.size.z;

            for (int y = 0; y < detailRes; y++)
            {
                for (int x = 0; x < detailRes; x++)
                {
                    float wx = ((float)x / detailRes) * terrainWidth - (terrainWidth * 0.5f);
                    float wz = ((float)y / detailRes) * terrainLength - (terrainLength * 0.5f);

                    bool onRoad = (Mathf.Abs(wx) < 8f && Mathf.Abs(wz) < 200f) || (Mathf.Abs(wz - 50f) < 8f && Mathf.Abs(wx) < 150f);
                    bool onSite = (Mathf.Abs(wx - 35f) < 32f && Mathf.Abs(wz - 35f) < 32f) || (Mathf.Abs(wx + 35f) < 32f && Mathf.Abs(wz - 35f) < 32f);

                    if (!onRoad && !onSite && Mathf.Abs(wx) < 160f && Mathf.Abs(wz) < 160f)
                    {
                        float noise = Mathf.PerlinNoise(wx * 0.2f, wz * 0.2f);
                        grassMap[y, x] = (noise > 0.45f) ? Mathf.RoundToInt(noise * 4f) : 0;
                    }
                    else
                    {
                        grassMap[y, x] = 0;
                    }
                }
            }
            td.SetDetailLayer(0, 0, 0, grassMap);
        }

        // ══════════════════════════════════════════════════════════════════════
        // 4. LIGHT PROBE GRID GENERATION
        // ══════════════════════════════════════════════════════════════════════
        public void SetupLightProbeGrid()
        {
            var lpGo = GameObject.Find("LightProbeGroup_Vehicles");
            if (lpGo != null) return;

            lpGo = new GameObject("LightProbeGroup_Vehicles");
            var lpg = lpGo.AddComponent<LightProbeGroup>();

            int stepsX = 7;
            int stepsZ = 7;
            int stepsY = 3;

            float startX = -120f;
            float endX   =  120f;
            float startZ = -120f;
            float endZ   =  120f;
            float[] yLevels = new float[] { 0.6f, 2.5f, 6.0f };

            var positions = new Vector3[stepsX * stepsZ * stepsY];
            int idx = 0;

            for (int y = 0; y < stepsY; y++)
            {
                for (int x = 0; x < stepsX; x++)
                {
                    for (int z = 0; z < stepsZ; z++)
                    {
                        float px = Mathf.Lerp(startX, endX, (float)x / (stepsX - 1));
                        float pz = Mathf.Lerp(startZ, endZ, (float)z / (stepsZ - 1));
                        positions[idx++] = new Vector3(px, yLevels[y], pz);
                    }
                }
            }

#if UNITY_EDITOR
            lpg.probePositions = positions;
#endif
        }

        // ══════════════════════════════════════════════════════════════════════
        // 5. POST-PROCESSING VOLUME (TONE MAPPING, LOW BLOOM, COLOR GRADING)
        // ══════════════════════════════════════════════════════════════════════
        public void SetupPostProcessing()
        {
            var volumeGo = GameObject.Find("GlobalPostProcessVolume");
            if (volumeGo == null)
            {
                volumeGo = new GameObject("GlobalPostProcessVolume");
            }

            var volume = volumeGo.GetComponent<Volume>();
            if (volume == null)
            {
                volume = volumeGo.AddComponent<Volume>();
            }
            volume.isGlobal = true;
            volume.priority = 1f;

            var activeProfile = volume.profile != null ? volume.profile : volume.sharedProfile;
            if (activeProfile == null)
            {
                activeProfile = ScriptableObject.CreateInstance<VolumeProfile>();
                activeProfile.name = "HVW_PostProcessing_Profile";
                volume.profile = activeProfile;
            }

            // 1. Tonemapping (ACES for natural daylight roll-off)
            if (!activeProfile.TryGet<Tonemapping>(out var tonemapping))
            {
                tonemapping = activeProfile.Add<Tonemapping>(true);
            }
            tonemapping.mode.Override(TonemappingMode.ACES);

            // 2. Bloom (Subtle low bloom to prevent blowout while retaining specular glints)
            if (!activeProfile.TryGet<Bloom>(out var bloom))
            {
                bloom = activeProfile.Add<Bloom>(true);
            }
            bloom.intensity.Override(0.18f);
            bloom.threshold.Override(1.10f);
            bloom.scatter.Override(0.65f);

            // 3. Color Grading / Color Adjustments
            if (!activeProfile.TryGet<ColorAdjustments>(out var colorAdj))
            {
                colorAdj = activeProfile.Add<ColorAdjustments>(true);
            }
            colorAdj.postExposure.Override(0.06f);
            colorAdj.contrast.Override(16.0f);
            colorAdj.saturation.Override(11.0f);

            // 4. Subtle Vignette
            if (!activeProfile.TryGet<Vignette>(out var vignette))
            {
                vignette = activeProfile.Add<Vignette>(true);
            }
            vignette.intensity.Override(0.18f);
            vignette.smoothness.Override(0.40f);
        }

        // ══════════════════════════════════════════════════════════════════════
        // 5b. REFLECTION PROBE (REALTIME / BAKED WORLD REFLECTIONS)
        // ══════════════════════════════════════════════════════════════════════
        public void SetupReflectionProbe()
        {
            var rpGo = GameObject.Find("ReflectionProbe_World");
            if (rpGo == null)
            {
                rpGo = new GameObject("ReflectionProbe_World");
            }

            var rp = rpGo.GetComponent<ReflectionProbe>();
            if (rp == null) rp = rpGo.AddComponent<ReflectionProbe>();

            rp.transform.position = new Vector3(0f, 3.0f, 0f);
            rp.size = new Vector3(500f, 120f, 500f);
            rp.resolution = 256;
            rp.hdr = true;
            rp.boxProjection = true;
            rp.intensity = 1.0f;
            rp.mode = ReflectionProbeMode.Realtime;
            rp.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            rp.clearFlags = ReflectionProbeClearFlags.Skybox;
            rp.RenderProbe();
        }

        // ══════════════════════════════════════════════════════════════════════
        // 6. ASSET PRESENCE VALIDATION & CLEAR WARNINGS
        // ══════════════════════════════════════════════════════════════════════
        private void CheckMissingAssetsWarnings()
        {
            if (grassLayer == null || grassLayer.diffuseTexture == null)
            {
                Debug.LogWarning("[HVW_VisualSystem] ⚠️ TerrainLayer 'Layer_Grass' has no diffuse texture assigned.\n" +
                                 "Drop grass albedo and normal textures into 'Assets/Textures/Terrain/'. See ASSET_INTEGRATION_GUIDE.md.");
            }

            if (treePrototypePrefab == null)
            {
                Debug.LogWarning("[HVW_VisualSystem] ⚠️ Tree prototype slot is empty.\n" +
                                 "Download tree FBX models and place them in 'Assets/Models/Environment/Trees/' to populate the Terrain Tree system. See ASSET_INTEGRATION_GUIDE.md.");
            }
        }
    }
}
