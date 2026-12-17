using System;
using System.IO;
using UnityEngine;
using UnityEditor;

namespace HeavyVehiclesWorld.Editor
{
    public class HVW_TextureOptimizer : AssetPostprocessor
    {
        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith("Assets/Textures") &&
                !assetPath.StartsWith("Assets/Terrain") &&
                !assetPath.StartsWith("Assets/Resources/PBR"))
                return;

            var importer = (TextureImporter)assetImporter;
            if (importer == null) return;

            ConfigureImporter(importer, assetPath);
        }

        [MenuItem("HeavyVehiclesWorld/Optimize All Textures (ASTC Android)")]
        public static void OptimizeAllExistingTextures()
        {
            Debug.Log("[HVW_TextureOptimizer] Starting texture optimization across Assets/Textures, Assets/Terrain, and Assets/Resources/PBR...");

            string[] searchFolders = new string[] { "Assets/Textures", "Assets/Terrain", "Assets/Resources/PBR" };
            string[] guids = AssetDatabase.FindAssets("t:Texture2D", searchFolders);

            int count = 0;
            foreach (var guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer != null)
                {
                    ConfigureImporter(importer, path);
                    EditorUtility.SetDirty(importer);
                    importer.SaveAndReimport();
                    count++;
                }
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[HVW_TextureOptimizer] Successfully optimized {count} textures for ASTC Android!");
        }

        public static void ConfigureImporter(TextureImporter importer, string path)
        {
            string lower = path.ToLowerInvariant();
            bool isHdr = lower.EndsWith(".hdr") || lower.EndsWith(".exr");
            bool isSkybox = lower.Contains("skybox");
            bool isNormalMap = !isHdr && (lower.Contains("normal") || lower.Contains("bump") || lower.Contains("nrm") || lower.Contains("_nor"));
            bool isLinearData = !isHdr && !isNormalMap && (
                lower.Contains("rough") || lower.Contains("_ao") || lower.Contains("occlusion") ||
                lower.Contains("mask") || lower.Contains("metal") || lower.Contains("_arm") || lower.Contains("height"));
            bool isKeyTexture = lower.Contains("vehicle") || lower.Contains("car") || lower.Contains("truck") ||
                                lower.Contains("tractor") || lower.Contains("jcb") || lower.Contains("excavator") ||
                                lower.Contains("harvester") || lower.Contains("body");

            importer.mipmapEnabled = true;
            importer.filterMode = FilterMode.Trilinear;

            if (isHdr)
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = false;
                importer.wrapMode = TextureWrapMode.Clamp;
                if (isSkybox)
                {
                    importer.textureShape = TextureImporterShape.TextureCube;
                    importer.generateCubemap = TextureImporterGenerateCubemap.AutoCubemap;
                    importer.maxTextureSize = 2048;
                }
                else
                {
                    importer.textureShape = TextureImporterShape.Texture2D;
                }

                var hdrStandalone = importer.GetPlatformTextureSettings("Standalone");
                hdrStandalone.overridden = false;
                importer.SetPlatformTextureSettings(hdrStandalone);

                var hdrAndroid = importer.GetPlatformTextureSettings("Android");
                hdrAndroid.overridden = true;
                hdrAndroid.maxTextureSize = isSkybox ? 1024 : 1024;
                hdrAndroid.format = TextureImporterFormat.ASTC_6x6;
                importer.SetPlatformTextureSettings(hdrAndroid);
                return;
            }

            if (isNormalMap)
            {
                importer.textureType = TextureImporterType.NormalMap;
                importer.sRGBTexture = false;
            }
            else
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = !isLinearData;
            }

            if (lower.Contains("terrain") || lower.Contains("pbr"))
            {
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.anisoLevel = 6;
            }

            // Android Platform Settings
            var androidSettings = importer.GetPlatformTextureSettings("Android");
            androidSettings.overridden = true;
            androidSettings.maxTextureSize = 1024;
            androidSettings.format = (isKeyTexture || lower.Contains("_mask") || isNormalMap)
                ? TextureImporterFormat.ASTC_4x4
                : TextureImporterFormat.ASTC_6x6;
            importer.SetPlatformTextureSettings(androidSettings);

            // Standalone / Windows Platform Settings: let Unity choose optimal BC7/BC5/BC6H rather than forcing DXT5 everywhere
            var standaloneSettings = importer.GetPlatformTextureSettings("Standalone");
            standaloneSettings.overridden = false;
            importer.SetPlatformTextureSettings(standaloneSettings);
        }
    }
}
