using System.IO;
using UnityEngine;
using UnityEditor;
using HeavyVehiclesWorld.Systems;

namespace HeavyVehiclesWorld.Editor
{
    /// <summary>
    /// Step 2 — Terrain Texture & Sky Importer.
    ///
    /// Loads CC0 PBR maps (AmbientCG / Poly Haven) into Unity TerrainLayers with proper
    /// URP MaskMaps (G = AO, A = 1 - Roughness) and configures the HDR Cubemap Skybox.
    /// </summary>
    public static class HVW_TerrainTextureImporter
    {
        private const string TERRAIN_DIR     = "Assets/Textures/Terrain";
        private const string RES_TERRAIN_DIR = "Assets/Resources/Terrain";
        private const string SKYBOX_DIR      = "Assets/Textures/Skybox";
        private const string RES_SKYBOX_DIR  = "Assets/Resources/Skybox";

        [MenuItem("HeavyVehiclesWorld/Step 2 - Apply Terrain Textures & Sky")]
        public static void ApplyTerrainTexturesAndSky()
        {
            var report = new System.Text.StringBuilder();
            report.AppendLine("=== Step 2 Terrain Texture & Sky Report ===\n");

            Directory.CreateDirectory(TERRAIN_DIR);
            Directory.CreateDirectory(RES_TERRAIN_DIR);
            Directory.CreateDirectory(SKYBOX_DIR);
            Directory.CreateDirectory(RES_SKYBOX_DIR);
            Directory.CreateDirectory("Assets/Terrain");

            // 1. Pre-bake URP MaskMaps (R=0, G=AO, B=0, A=1-Roughness) BEFORE importing
            var layerNames = new[] { "grass", "dirt", "asphalt", "rock" };
            foreach (var name in layerNames)
            {
                BakeMaskMap(name, report);
            }
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            // 2. Apply clean import settings across Textures/ & Resources/
            SetTextureImportSettings();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            // 3. Find the terrain in the scene
            var terrain = Object.FindAnyObjectByType<Terrain>();
            if (terrain == null)
            {
                report.AppendLine("❌ No Terrain found in scene.");
                Debug.LogError(report.ToString());
                return;
            }

            // 4. Build TerrainLayers with natural smoothness modulated by MaskMap
            var layers = new TerrainLayer[4];
            var layerDefs = new[]
            {
                new { name="grass",   tile=new Vector2(10f,10f), smooth=1.0f, metal=0.00f },
                new { name="dirt",    tile=new Vector2(8f,8f),   smooth=1.0f, metal=0.00f },
                new { name="asphalt", tile=new Vector2(8f,8f),   smooth=1.0f, metal=0.02f },
                new { name="rock",    tile=new Vector2(12f,12f), smooth=1.0f, metal=0.02f },
            };

            for (int i = 0; i < layerDefs.Length; i++)
            {
                var def = layerDefs[i];
                string layerPath = $"Assets/Terrain/Layer_{def.name}_PBR.terrainlayer";
                var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(layerPath);
                bool isNew = (layer == null);
                if (isNew) layer = new TerrainLayer();

                layer.name       = $"Layer_{char.ToUpper(def.name[0])}{def.name.Substring(1)}_PBR";
                layer.tileSize   = def.tile;
                layer.smoothness = def.smooth;
                layer.metallic   = def.metal;
                layer.normalScale = 1.0f;

                var diff = LoadTexByBase(TERRAIN_DIR, $"{def.name}_diff_1k");
                if (diff != null) { layer.diffuseTexture = diff; report.AppendLine($"✅ {def.name} diffuse loaded"); }
                else              { report.AppendLine($"⚠️ {def.name}_diff_1k missing"); layer.diffuseTexture = ProceduralFallback(def.name); }

                var nor = LoadTexByBase(TERRAIN_DIR, $"{def.name}_nor_1k");
                if (nor != null) { layer.normalMapTexture = nor; report.AppendLine($"✅ {def.name} normal loaded"); }

                var mask = LoadTexByBase(TERRAIN_DIR, $"{def.name}_mask_1k");
                if (mask != null)
                {
                    layer.maskMapTexture = mask;
                    report.AppendLine($"✅ {def.name} URP MaskMap (AO+Smoothness) loaded");
                }
                else
                {
                    layer.smoothness = 0.15f;
                }

                if (isNew) AssetDatabase.CreateAsset(layer, layerPath);
                else EditorUtility.SetDirty(layer);

                layers[i] = layer;
            }

            var td = terrain.terrainData;
            td.terrainLayers = layers;
            EditorUtility.SetDirty(td);
            report.AppendLine("\n✅ Terrain layers applied to TerrainData.");

            // 5. Sky — HDR Cubemap Skybox
            var skyMat = ApplyHDRISky(report);

            // 6. Horizon & sun lighting
            FixHorizonAndAmbient(report);

            // 7. Update HVW_VisualSystem references
            UpdateVisualSystemRefs(terrain, layers, skyMat, report);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log(report.ToString());
            if (!Application.isBatchMode)
                EditorUtility.DisplayDialog("Step 2 — Complete", report.ToString(), "OK");
        }

        // ── MaskMap Baker (RGBA: G = AO, A = 1 - Roughness) ─────────────────

        private static void BakeMaskMap(string baseName, System.Text.StringBuilder report)
        {
            string roughPath = FindFileWithExt(TERRAIN_DIR, $"{baseName}_rough_1k");
            string aoPath    = FindFileWithExt(TERRAIN_DIR, $"{baseName}_ao_1k");
            if (roughPath == null && aoPath == null) return;

            var roughTex = LoadRawTexture(roughPath);
            var aoTex    = LoadRawTexture(aoPath);

            int w = roughTex != null ? roughTex.width : aoTex.width;
            int h = roughTex != null ? roughTex.height : aoTex.height;

            Color[] roughPx = roughTex != null ? roughTex.GetPixels() : null;
            Color[] aoPx    = (aoTex != null && aoTex.width == w && aoTex.height == h) ? aoTex.GetPixels() : null;

            var maskTex = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
            var outPx   = new Color[w * h];

            for (int i = 0; i < outPx.Length; i++)
            {
                float r = roughPx != null ? roughPx[i].r : 0.85f;
                // Convert roughness -> URP smoothness (compress glossy highlights subtly so outdoor dirt/grass doesn't look wet)
                float smoothness = Mathf.Clamp01(1.0f - r) * 0.72f;
                float ao = aoPx != null ? aoPx[i].g : 1.0f;
                outPx[i] = new Color(0.0f, ao, 0.0f, smoothness);
            }

            maskTex.SetPixels(outPx);
            maskTex.Apply(false, false);

            byte[] png = maskTex.EncodeToPNG();
            File.WriteAllBytes($"{TERRAIN_DIR}/{baseName}_mask_1k.png", png);
            File.WriteAllBytes($"{RES_TERRAIN_DIR}/{baseName}_mask_1k.png", png);

            if (roughTex != null) Object.DestroyImmediate(roughTex);
            if (aoTex != null) Object.DestroyImmediate(aoTex);
            Object.DestroyImmediate(maskTex);

            report.AppendLine($"✅ Baked URP MaskMap: {baseName}_mask_1k.png ({w}x{h})");
        }

        private static Texture2D LoadRawTexture(string fullAssetPath)
        {
            if (string.IsNullOrEmpty(fullAssetPath)) return null;
            string sysPath = Path.Combine(Application.dataPath, "..", fullAssetPath);
            if (!File.Exists(sysPath)) return null;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            byte[] bytes = File.ReadAllBytes(sysPath);
            if (!tex.LoadImage(bytes))
            {
                Object.DestroyImmediate(tex);
                return null;
            }
            return tex;
        }

        private static string FindFileWithExt(string assetDir, string baseName)
        {
            foreach (var ext in new[] { ".png", ".jpg", ".jpeg" })
            {
                string candidate = $"{assetDir}/{baseName}{ext}";
                string sys = Path.Combine(Application.dataPath, "..", candidate);
                if (File.Exists(sys)) return candidate;
            }
            return null;
        }

        private static Texture2D LoadTexByBase(string assetDir, string baseName)
        {
            string found = FindFileWithExt(assetDir, baseName);
            if (found == null) return null;
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(found);
            if (tex == null)
            {
                AssetDatabase.ImportAsset(found, ImportAssetOptions.ForceSynchronousImport);
                tex = AssetDatabase.LoadAssetAtPath<Texture2D>(found);
            }
            return tex;
        }

        private static void SetTextureImportSettings()
        {
            string[] dirs = { TERRAIN_DIR, RES_TERRAIN_DIR, SKYBOX_DIR, RES_SKYBOX_DIR };
            foreach (var dir in dirs)
            {
                string sysDir = Path.Combine(Application.dataPath, "..", dir);
                if (!Directory.Exists(sysDir)) continue;

                foreach (var fullPath in Directory.GetFiles(sysDir))
                {
                    string ext = Path.GetExtension(fullPath).ToLowerInvariant();
                    if (ext != ".png" && ext != ".jpg" && ext != ".jpeg" && ext != ".hdr" && ext != ".exr")
                        continue;

                    string assetPath = dir + "/" + Path.GetFileName(fullPath);
                    var imp = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                    if (imp == null) continue;

                    HVW_TextureOptimizer.ConfigureImporter(imp, assetPath);
                    EditorUtility.SetDirty(imp);
                    imp.SaveAndReimport();
                }
            }
        }

        private static Texture2D ProceduralFallback(string name)
        {
            var colors = new System.Collections.Generic.Dictionary<string, Color>
            {
                { "grass",   new Color(0.24f, 0.48f, 0.18f) },
                { "dirt",    new Color(0.45f, 0.33f, 0.20f) },
                { "asphalt", new Color(0.18f, 0.19f, 0.21f) },
                { "rock",    new Color(0.44f, 0.43f, 0.40f) }
            };
            var col = colors.ContainsKey(name) ? colors[name] : Color.grey;
            return HVW_VisualSystem.CreateProceduralTexture(col, 64);
        }

        private static Material ApplyHDRISky(System.Text.StringBuilder report)
        {
            string hdrPath = File.Exists(Path.Combine(Application.dataPath, "..", $"{SKYBOX_DIR}/kloofendal_puresky_2k.hdr"))
                ? $"{SKYBOX_DIR}/kloofendal_puresky_2k.hdr"
                : $"{SKYBOX_DIR}/autumn_field_puresky_1k.hdr";

            var imp = AssetImporter.GetAtPath(hdrPath) as TextureImporter;
            if (imp != null)
            {
                HVW_TextureOptimizer.ConfigureImporter(imp, hdrPath);
                imp.SaveAndReimport();
            }

            // Load as Cubemap (Skybox/Cubemap works reliably across all URP platforms without invalid panoramic keywords)
            var cubemap = AssetDatabase.LoadAssetAtPath<Cubemap>(hdrPath);
            if (cubemap == null)
            {
                AssetDatabase.ImportAsset(hdrPath, ImportAssetOptions.ForceSynchronousImport);
                cubemap = AssetDatabase.LoadAssetAtPath<Cubemap>(hdrPath);
            }

            if (cubemap != null)
            {
                var cubeShader = Shader.Find("Skybox/Cubemap");
                if (cubeShader != null)
                {
                    string matPath = $"{SKYBOX_DIR}/HDRISkybox_ClearSky.mat";
                    var skyMat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                    bool isNew = (skyMat == null);
                    if (isNew) skyMat = new Material(cubeShader);

                    skyMat.shader = cubeShader;
                    skyMat.name   = "HDRISkybox_ClearSky";
                    skyMat.SetTexture("_Tex", cubemap);
                    skyMat.SetColor("_Tint", new Color(0.50f, 0.50f, 0.50f, 1.0f));
                    skyMat.SetFloat("_Exposure", 1.10f);
                    skyMat.SetFloat("_Rotation", 160f);

                    if (isNew) AssetDatabase.CreateAsset(skyMat, matPath);
                    else EditorUtility.SetDirty(skyMat);

                    // Mirror to Resources/Skybox for runtime builds
                    string resMatPath = $"{RES_SKYBOX_DIR}/HDRISkybox_ClearSky.mat";
                    if (AssetDatabase.LoadAssetAtPath<Material>(resMatPath) != null)
                        AssetDatabase.DeleteAsset(resMatPath);
                    AssetDatabase.CopyAsset(matPath, resMatPath);

                    RenderSettings.skybox = skyMat;
                    RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Skybox;
                    DynamicGI.UpdateEnvironment();

                    report.AppendLine($"✅ HDR Cubemap sky applied: {hdrPath}");
                    return skyMat;
                }
            }

            report.AppendLine($"⚠️ Failed to load HDR cubemap from {hdrPath}");
            return null;
        }

        private static void FixHorizonAndAmbient(System.Text.StringBuilder report)
        {
            RenderSettings.fog      = true;
            RenderSettings.fogMode  = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.68f, 0.78f, 0.88f);
            RenderSettings.fogDensity = 0.0008f;
            RenderSettings.ambientIntensity = 1.05f;

            var sun = GameObject.Find("Directional Light")?.GetComponent<Light>();
            if (sun != null)
            {
                sun.color     = new Color(1.0f, 0.96f, 0.89f);
                sun.intensity = 1.80f;
                sun.transform.rotation = Quaternion.Euler(46f, -35f, 0f);
                sun.shadows   = LightShadows.Soft;
                sun.shadowStrength = 0.82f;
                report.AppendLine("✅ Sun light calibrated for realistic outdoor daylight.");
            }
            report.AppendLine("✅ Atmospheric distance fog tuned (cool sky blue, density 0.0008).");
        }

        private static void UpdateVisualSystemRefs(Terrain terrain, TerrainLayer[] layers, Material skyMat,
                                                   System.Text.StringBuilder report)
        {
            var vs = Object.FindAnyObjectByType<HVW_VisualSystem>();
            if (vs == null) { report.AppendLine("⚠️ HVW_VisualSystem not found in scene."); return; }

            vs.targetTerrain = terrain;
            if (layers.Length > 0) vs.grassLayer   = layers[0];
            if (layers.Length > 1) vs.dirtLayer    = layers[1];
            if (layers.Length > 2) vs.asphaltLayer = layers[2];
            if (layers.Length > 3) vs.rockLayer    = layers[3];
            if (skyMat != null)    vs.customSkyboxMaterial = skyMat;

            vs.sunAngles = new Vector3(46f, -35f, 0f);
            vs.daylightIntensity = 1.80f;
            vs.daylightColor = new Color(1.0f, 0.96f, 0.89f);

            var sunGo = GameObject.Find("Directional Light");
            if (sunGo != null) vs.sunLight = sunGo.GetComponent<Light>();

            EditorUtility.SetDirty(vs);
            report.AppendLine("✅ HVW_VisualSystem terrain layer + HDR skybox references updated.");
        }
    }
}
