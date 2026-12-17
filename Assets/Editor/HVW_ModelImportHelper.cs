using System.IO;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEngine.Rendering;
using HeavyVehiclesWorld.Vehicles;
using HeavyVehiclesWorld.Systems;

namespace HeavyVehiclesWorld.Editor
{
    /// <summary>
    /// Step 1 — Vehicle & Environment Model Import + Resource Baker.
    ///
    /// Imports .glb / .gltf models via Unity glTFast, normalizes forward facing (+Z),
    /// scale, grounding, and GPU instancing, merges multi-twig tree canopies into single
    /// instanced UInt32 meshes, and bakes clean .prefab assets into Assets/Resources/.
    /// </summary>
    public static class HVW_ModelImportHelper
    {
        private struct EnvAssetSpec
        {
            public string srcPath;
            public string prefabName;
            public float targetHeight;
            public float targetWidth;
            public bool isTree;
            public bool layFlat;
            public string keepOnlyChild;
        }

        private static readonly EnvAssetSpec[] EnvSpecs =
        {
            new EnvAssetSpec { srcPath = "Assets/Models/Environment/Trees/oak_tree.glb",                             prefabName = "Oak_Tree",         targetHeight = 9.5f,  isTree = true },
            new EnvAssetSpec { srcPath = "Assets/Models/Environment/Trees/birch_tree.glb",                           prefabName = "Birch_Tree",       targetHeight = 10.5f, isTree = true },
            new EnvAssetSpec { srcPath = "Assets/Models/Environment/Trees/shrub_02/shrub_02.gltf",                   prefabName = "shrub_02",         targetHeight = 1.35f, keepOnlyChild = "shrub_02_b" },
            new EnvAssetSpec { srcPath = "Assets/Models/Environment/Trees/shrub_03/shrub_03.gltf",                   prefabName = "shrub_03",         targetHeight = 0.70f, keepOnlyChild = "shrub_03_a" },
            new EnvAssetSpec { srcPath = "Assets/Models/Environment/Trees/grass_medium_01/grass_medium_01.gltf",     prefabName = "grass_medium_01",  targetHeight = 0.55f, keepOnlyChild = "grass_medium_01_large_b_LOD0" },
            new EnvAssetSpec { srcPath = "Assets/Models/Environment/Props/concrete_barrier/concrete_road_barrier_02.gltf", prefabName = "concrete_barrier", targetHeight = 1.00f },
            new EnvAssetSpec { srcPath = "Assets/Models/Environment/Props/Barrel_01/Barrel_01.gltf",                 prefabName = "Barrel_01",        targetHeight = 0.95f },
            new EnvAssetSpec { srcPath = "Assets/Models/Environment/Props/wooden_crate_01/wooden_crate_01.gltf",     prefabName = "wooden_crate_01",  targetHeight = 0.95f },
            new EnvAssetSpec { srcPath = "Assets/Models/Environment/Props/boulder_01/boulder_01.gltf",               prefabName = "boulder_01",       targetHeight = 1.90f },
            new EnvAssetSpec { srcPath = "Assets/Models/Environment/Props/rock_07/rock_07.gltf",                     prefabName = "rock_07",          targetHeight = 1.50f },
            new EnvAssetSpec { srcPath = "Assets/Models/Environment/Props/old_tyre/old_tyre.gltf",                   prefabName = "old_tyre",         targetHeight = 0f, targetWidth = 0.90f, layFlat = true },
        };

        // Exact verified yaw corrections (degrees) so every vehicle faces +Z forward:
        //   Car       -> Front (+Z): 0
        //   Truck     -> Cab (-X): +90 -> +Z
        //   Tractor   -> Hood (-X), Cab (+X): +90 -> +Z
        //   JCB       -> Backhoe arm (+X), Loader (-X): +90 -> +Z
        //   Excavator -> Blade/boom (+X): -90 -> +Z
        //   Harvester -> Windscreen/SliceyBits (-X): +90 -> +Z
        private static readonly Dictionary<VehicleType, float> VehicleYawFixes = new Dictionary<VehicleType, float>
        {
            { VehicleType.Car,        0f },
            { VehicleType.Truck,     90f },
            { VehicleType.Tractor,   90f },
            { VehicleType.JCB,       90f },
            { VehicleType.Excavator,-90f },
            { VehicleType.Harvester, 90f },
        };

        [MenuItem("HeavyVehiclesWorld/Step 1 - Inspect Imported Models")]
        public static void InspectImportedModels()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("=== HVW Model & Shader Inspection ===");

            var types = new[] { VehicleType.Car, VehicleType.Truck, VehicleType.Tractor, VehicleType.JCB, VehicleType.Excavator, VehicleType.Harvester };
            foreach (var vt in types)
            {
                InspectSingleAsset($"Assets/Models/Vehicles/{vt}/vehicle_body.glb", sb);
            }
            foreach (var spec in EnvSpecs)
            {
                InspectSingleAsset(spec.srcPath, sb);
            }
            Debug.Log(sb.ToString());
        }

        private static void InspectSingleAsset(string assetPath, System.Text.StringBuilder sb)
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (go == null)
            {
                sb.AppendLine($"[INSPECT] MISSING GameObject at {assetPath} (importer={AssetImporter.GetAtPath(assetPath)?.GetType().Name})");
                return;
            }
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(go);
            var rends = inst.GetComponentsInChildren<Renderer>(true);
            if (rends.Length > 0)
            {
                Bounds b = rends[0].bounds;
                for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
                var shaders = new HashSet<string>();
                foreach (var r in rends)
                    foreach (var m in r.sharedMaterials)
                        if (m != null) shaders.Add($"{m.shader?.name}(inst={m.enableInstancing})");

                sb.AppendLine($"[INSPECT] OK {assetPath}: rends={rends.Length}, center={b.center}, min={b.min}, max={b.max}, shaders=[{string.Join(", ", shaders)}]");
                int printed = 0;
                foreach (var r in rends)
                {
                    string nl = r.name.ToLowerInvariant();
                    if (nl.Contains("cab") || nl.Contains("tipper") || nl.Contains("windscreen") || nl.Contains("slicey") ||
                        nl.Contains("loader") || nl.Contains("backhoe") || nl.Contains("hood") || nl.Contains("blade") ||
                        nl.Contains("wheel") || nl.Contains("tire") || nl.Contains("rim") || nl.Contains("lamp") || nl.Contains("body"))
                    {
                        sb.AppendLine($"   rend: '{r.name}' boundsCenter={r.bounds.center} size={r.bounds.size}");
                        printed++;
                        if (printed >= 14) break;
                    }
                }
            }
            else
            {
                sb.AppendLine($"[INSPECT] EMPTY RENDERERS {assetPath}");
            }
            Object.DestroyImmediate(inst);
        }

        [MenuItem("HeavyVehiclesWorld/Step 1 - Import Vehicle Models")]
        public static void ImportVehicleModels()
        {
            var report = new System.Text.StringBuilder();
            report.AppendLine("=== Step 1 Vehicle & Environment Baking Report ===\n");

            Directory.CreateDirectory("Assets/Resources/Vehicles");
            Directory.CreateDirectory("Assets/Resources/Environment");
            Directory.CreateDirectory("Assets/Resources/Environment/Meshes");

            int bakedVeh = 0;
            var vehicleTypes = new[] { VehicleType.Car, VehicleType.Truck, VehicleType.Tractor, VehicleType.JCB, VehicleType.Excavator, VehicleType.Harvester };
            foreach (var vType in vehicleTypes)
            {
                string srcPath = $"Assets/Models/Vehicles/{vType}/vehicle_body.glb";
                if (BakeVehiclePrefab(srcPath, vType, report))
                    bakedVeh++;
            }

            int bakedEnv = 0;
            foreach (var spec in EnvSpecs)
            {
                if (BakeEnvironmentPrefab(spec, report))
                    bakedEnv++;
            }

            CleanupSceneTreePrototype(report);

            report.AppendLine($"\nSummary: {bakedVeh}/6 vehicles baked, {bakedEnv}/{EnvSpecs.Length} environment prefabs baked.");
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log(report.ToString());
            if (!Application.isBatchMode)
                EditorUtility.DisplayDialog("Step 1 — Bake Models", report.ToString(), "OK");
        }

        private static bool BakeVehiclePrefab(string srcAssetPath, VehicleType vType, System.Text.StringBuilder report)
        {
            var srcGo = AssetDatabase.LoadAssetAtPath<GameObject>(srcAssetPath);
            if (srcGo == null)
            {
                AssetDatabase.ImportAsset(srcAssetPath, ImportAssetOptions.ForceSynchronousImport);
                srcGo = AssetDatabase.LoadAssetAtPath<GameObject>(srcAssetPath);
            }
            if (srcGo == null)
            {
                report.AppendLine($"❌ {vType}: could not load {srcAssetPath}");
                return false;
            }

            string outDir = $"Assets/Resources/Vehicles/{vType}";
            string matDir = $"{outDir}/Materials";
            Directory.CreateDirectory(outDir);
            Directory.CreateDirectory(matDir);

            var bakeRoot = new GameObject($"Vehicle_{vType}");
            var yawPivot = new GameObject("YawPivot");
            yawPivot.transform.SetParent(bakeRoot.transform, false);
            float yaw = VehicleYawFixes.TryGetValue(vType, out float y) ? y : 0f;
            yawPivot.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            yawPivot.transform.localPosition = Vector3.zero;
            yawPivot.transform.localScale = Vector3.one;

            var modelChild = (GameObject)PrefabUtility.InstantiatePrefab(srcGo);
            modelChild.name = "ModelRoot";
            modelChild.transform.SetParent(yawPivot.transform, false);

            foreach (var col in modelChild.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(col);

            // Cleanup clumsy cylinder / pose artifacts before computing clean bounds
            PrepareVehicleGeometry(modelChild.transform, vType);

            // Center in XZ and rest lowest point cleanly at local Y = 0
            var rends = modelChild.GetComponentsInChildren<Renderer>(true);
            Bounds centeredBounds = new Bounds(Vector3.zero, Vector3.one);
            if (rends.Length > 0)
            {
                Bounds b = rends[0].bounds;
                for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
                yawPivot.transform.position = new Vector3(-b.center.x, -b.min.y, -b.center.z);

                Bounds cb = rends[0].bounds;
                for (int i = 1; i < rends.Length; i++) cb.Encapsulate(rends[i].bounds);
                centeredBounds = cb;
            }

            UpgradeAndSaveMaterials(bakeRoot, matDir, enableInstancing: true, doubleSidedFoliage: false, isVehicle: true, vType: vType);
            HVW_HeavyMachineryRigBuilder.RigAndEnhanceAfterCenter(bakeRoot, modelChild, centeredBounds, vType, matDir);
            AddVehicleMechanicalDetails(bakeRoot, centeredBounds, vType, matDir);

            string prefabPath = $"{outDir}/vehicle_body.prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) != null)
                AssetDatabase.DeleteAsset(prefabPath);

            PrefabUtility.SaveAsPrefabAsset(bakeRoot, prefabPath);
            Object.DestroyImmediate(bakeRoot);

            report.AppendLine($"✅ {vType}: Baked URP Clearcoat + Details (+Z yaw={yaw}°) -> {prefabPath}");
            return true;
        }

        private static bool BakeEnvironmentPrefab(EnvAssetSpec spec, System.Text.StringBuilder report)
        {
            var srcGo = AssetDatabase.LoadAssetAtPath<GameObject>(spec.srcPath);
            if (srcGo == null)
            {
                AssetDatabase.ImportAsset(spec.srcPath, ImportAssetOptions.ForceSynchronousImport);
                srcGo = AssetDatabase.LoadAssetAtPath<GameObject>(spec.srcPath);
            }
            if (srcGo == null)
            {
                report.AppendLine($"⚠️ Env missing: {spec.srcPath}");
                return false;
            }

            string matDir = $"Assets/Resources/Environment/Materials/{spec.prefabName}";
            Directory.CreateDirectory(matDir);

            var bakeRoot = new GameObject(spec.prefabName);
            var child = (GameObject)PrefabUtility.InstantiatePrefab(srcGo);
            child.transform.SetParent(bakeRoot.transform, false);
            child.transform.localPosition = Vector3.zero;
            child.transform.localRotation = spec.layFlat ? Quaternion.Euler(90f, 0f, 0f) : Quaternion.identity;
            child.transform.localScale = Vector3.one;

            foreach (var col in child.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(col);

            // Isolate single variant from multi-variant Poly Haven foliage packs (shrub_02/03, grass_medium_01)
            if (!string.IsNullOrEmpty(spec.keepOnlyChild))
            {
                IsolateSingleVariant(child.transform, spec.keepOnlyChild);
            }

            // Compute scale factor to target real-world height/width and ground bottom to Y = 0
            var rends = child.GetComponentsInChildren<Renderer>(true);
            if (rends.Length > 0)
            {
                Bounds b = rends[0].bounds;
                for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);

                float scale = 1f;
                if (spec.targetHeight > 0.01f && b.size.y > 0.001f)
                    scale = spec.targetHeight / b.size.y;
                else if (spec.targetWidth > 0.01f && Mathf.Max(b.size.x, b.size.z) > 0.001f)
                    scale = spec.targetWidth / Mathf.Max(b.size.x, b.size.z);

                child.transform.localScale = Vector3.one * scale;
                Bounds scaledB = rends[0].bounds;
                for (int i = 1; i < rends.Length; i++) scaledB.Encapsulate(rends[i].bounds);
                child.transform.position = new Vector3(-scaledB.center.x, -scaledB.min.y, -scaledB.center.z);
            }

            bool isPlant = spec.isTree || spec.prefabName.StartsWith("shrub") || spec.prefabName.StartsWith("grass");
            UpgradeAndSaveMaterials(bakeRoot, matDir, enableInstancing: true, doubleSidedFoliage: isPlant);

            // Combine multi-twig tree canopies into a single root MeshFilter+MeshRenderer so Terrain TreePrototype instances cleanly with minimal draw calls
            if (spec.isTree)
            {
                CombineTreeIntoSingleRootRenderer(bakeRoot, spec.prefabName);
            }

            string prefabPath = $"Assets/Resources/Environment/{spec.prefabName}.prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) != null)
                AssetDatabase.DeleteAsset(prefabPath);

            PrefabUtility.SaveAsPrefabAsset(bakeRoot, prefabPath);
            Object.DestroyImmediate(bakeRoot);

            report.AppendLine($"✅ Env baked: {spec.prefabName} -> {prefabPath}");
            return true;
        }

        private static void IsolateSingleVariant(Transform gltfRoot, string keepName)
        {
            Transform keepT = null;
            foreach (var r in gltfRoot.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.name == keepName)
                {
                    keepT = r.transform;
                    break;
                }
            }
            if (keepT == null) return;

            // Reparent kept variant directly under gltfRoot at zero offset, then destroy all siblings
            keepT.SetParent(gltfRoot, true);
            keepT.localPosition = Vector3.zero;
            var toDestroy = new List<GameObject>();
            for (int i = 0; i < gltfRoot.childCount; i++)
            {
                var c = gltfRoot.GetChild(i);
                if (c != keepT) toDestroy.Add(c.gameObject);
            }
            foreach (var go in toDestroy)
                Object.DestroyImmediate(go);
        }

        private static void CombineTreeIntoSingleRootRenderer(GameObject treeRoot, string namePrefix)
        {
            var filters = treeRoot.GetComponentsInChildren<MeshFilter>(true);
            if (filters.Length <= 1) return;

            var byMat = new Dictionary<Material, List<CombineInstance>>();
            foreach (var mf in filters)
            {
                var mr = mf.GetComponent<MeshRenderer>();
                if (mf.sharedMesh == null || mr == null || mr.sharedMaterials.Length == 0) continue;

                Mesh mesh = mf.sharedMesh;
                for (int s = 0; s < Mathf.Min(mesh.subMeshCount, mr.sharedMaterials.Length); s++)
                {
                    var mat = mr.sharedMaterials[s];
                    if (mat == null) continue;
                    if (!byMat.TryGetValue(mat, out var list))
                    {
                        list = new List<CombineInstance>();
                        byMat[mat] = list;
                    }
                    list.Add(new CombineInstance
                    {
                        mesh = mesh,
                        subMeshIndex = s,
                        transform = treeRoot.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix
                    });
                }
            }

            if (byMat.Count == 0) return;

            var matList = new List<Material>();
            var subMeshCombines = new List<CombineInstance>();
            var tempMeshes = new List<Mesh>();

            foreach (var kvp in byMat)
            {
                var mergedForMat = new Mesh { indexFormat = IndexFormat.UInt32 };
                mergedForMat.CombineMeshes(kvp.Value.ToArray(), mergeSubMeshes: true, useMatrices: true);
                matList.Add(kvp.Key);
                tempMeshes.Add(mergedForMat);
                subMeshCombines.Add(new CombineInstance
                {
                    mesh = mergedForMat,
                    subMeshIndex = 0,
                    transform = Matrix4x4.identity
                });
            }

            var finalMesh = new Mesh
            {
                name = $"{namePrefix}_CombinedMesh",
                indexFormat = IndexFormat.UInt32
            };
            finalMesh.CombineMeshes(subMeshCombines.ToArray(), mergeSubMeshes: false, useMatrices: false);
            finalMesh.RecalculateBounds();

            foreach (var tm in tempMeshes) Object.DestroyImmediate(tm);

            string meshPath = $"Assets/Resources/Environment/Meshes/{namePrefix}_Mesh.asset";
            if (AssetDatabase.LoadAssetAtPath<Mesh>(meshPath) != null)
                AssetDatabase.DeleteAsset(meshPath);
            AssetDatabase.CreateAsset(finalMesh, meshPath);
            var persistedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);

            // Destroy old children and put single combined MeshFilter + MeshRenderer on root
            for (int i = treeRoot.transform.childCount - 1; i >= 0; i--)
                Object.DestroyImmediate(treeRoot.transform.GetChild(i).gameObject);

            var rootMf = treeRoot.AddComponent<MeshFilter>();
            rootMf.sharedMesh = persistedMesh;
            var rootMr = treeRoot.AddComponent<MeshRenderer>();
            rootMr.sharedMaterials = matList.ToArray();
            rootMr.shadowCastingMode = ShadowCastingMode.On;
            rootMr.receiveShadows = true;
        }

        private static void PrepareVehicleGeometry(Transform modelRoot, VehicleType vType)
        {
            HVW_HeavyMachineryRigBuilder.PrepareBeforeBounds(modelRoot, vType);
            if (vType == VehicleType.Car)
            {
                // CarConcept.glb ships with front wheels turned for a static showcase pose; align straight along +Z
                foreach (var t in modelRoot.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name == "WheelFrontL" || t.name == "WheelFrontR" ||
                        t.name == "WheelRearL"  || t.name == "WheelRearR")
                    {
                        t.localRotation = Quaternion.identity;
                    }
                }
            }
            else if (vType == VehicleType.Harvester)
            {
                // Remove solid opaque white cylinder ("Slicey Bits") so we replace it with an open steel pick-up reel & cutter bar
                foreach (var t in modelRoot.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name == "Slicey Bits")
                    {
                        Object.DestroyImmediate(t.gameObject);
                        break;
                    }
                }
            }
        }

        private static void UpgradeAndSaveMaterials(GameObject root, string matSaveDir, bool enableInstancing, bool doubleSidedFoliage, bool isVehicle = false, VehicleType vType = VehicleType.Car)
        {
            var urpLit = Shader.Find("Universal Render Pipeline/Lit");
            var tireNor = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/PBR/PBR_TireRubber_Nor.png");
            var metalNor = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/PBR/PBR_BrushedMetal_Nor.png");
            var savedMap = new Dictionary<Material, Material>();
            int idx = 0;

            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = ShadowCastingMode.On;
                r.receiveShadows = true;

                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var srcMat = mats[i];
                    if (srcMat == null) continue;

                    if (savedMap.TryGetValue(srcMat, out var cached))
                    {
                        mats[i] = cached;
                        changed = true;
                        continue;
                    }

                    Material outMat;
                    string shaderName = srcMat.shader != null ? srcMat.shader.name : "";
                    bool isGltfShader = shaderName.Contains("glTF");
                    bool isValidUrp = shaderName.Contains("Universal Render Pipeline");

                    if (isVehicle || !isValidUrp)
                    {
                        outMat = new Material(urpLit);
                        CopyPbrPropertiesToUrpLit(srcMat, outMat, isGltfShader);
                        if (isVehicle)
                            TuneVehicleUrpMaterial(outMat, srcMat.name, vType, tireNor, metalNor);
                    }
                    else
                    {
                        outMat = new Material(srcMat);
                    }

                    outMat.enableInstancing = enableInstancing;
                    if (doubleSidedFoliage && outMat.HasProperty("_Cull"))
                        outMat.SetFloat("_Cull", 0f);

                    string safeName = string.IsNullOrEmpty(srcMat.name) ? $"Mat_{idx}" : srcMat.name.Replace("/", "_").Replace(":", "_");
                    string matPath = $"{matSaveDir}/{idx}_{safeName}.mat";
                    if (AssetDatabase.LoadAssetAtPath<Material>(matPath) != null)
                        AssetDatabase.DeleteAsset(matPath);
                    AssetDatabase.CreateAsset(outMat, matPath);

                    var loadedMat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                    savedMap[srcMat] = loadedMat;
                    mats[i] = loadedMat;
                    changed = true;
                    idx++;
                }
                if (changed) r.sharedMaterials = mats;
            }
        }

        private static void CopyPbrPropertiesToUrpLit(Material src, Material dst, bool fromGltf)
        {
            Color col = Color.white;
            if (src.HasProperty("_BaseColor")) col = src.GetColor("_BaseColor");
            else if (src.HasProperty("_Color")) col = src.GetColor("_Color");
            else if (src.HasProperty("baseColorFactor")) col = src.GetColor("baseColorFactor");
            dst.SetColor("_BaseColor", col);

            Texture baseTex = GetFirstTex(src, "_BaseMap", "_MainTex", "baseColorTexture");
            if (baseTex != null)
            {
                dst.SetTexture("_BaseMap", baseTex);
                if (src.HasProperty("baseColorTexture"))
                {
                    dst.SetTextureScale("_BaseMap", src.GetTextureScale("baseColorTexture"));
                    dst.SetTextureOffset("_BaseMap", src.GetTextureOffset("baseColorTexture"));
                }
                else if (src.HasProperty("_BaseMap"))
                {
                    dst.SetTextureScale("_BaseMap", src.GetTextureScale("_BaseMap"));
                    dst.SetTextureOffset("_BaseMap", src.GetTextureOffset("_BaseMap"));
                }
            }

            Texture norTex = GetFirstTex(src, "_BumpMap", "normalTexture");
            if (norTex != null && dst.HasProperty("_BumpMap"))
            {
                dst.SetTexture("_BumpMap", norTex);
                dst.EnableKeyword("_NORMALMAP");
            }

            float metallic = src.HasProperty("_Metallic") ? src.GetFloat("_Metallic")
                           : (src.HasProperty("metallicFactor") ? src.GetFloat("metallicFactor") : 0.1f);
            float smoothness = src.HasProperty("_Smoothness") ? src.GetFloat("_Smoothness")
                             : (src.HasProperty("roughnessFactor") ? (1f - Mathf.Clamp01(src.GetFloat("roughnessFactor"))) : 0.5f);

            dst.SetFloat("_Metallic", Mathf.Clamp01(metallic));
            dst.SetFloat("_Smoothness", Mathf.Clamp01(smoothness));
            if (dst.HasProperty("_SpecularHighlights")) dst.SetFloat("_SpecularHighlights", 1f);
            if (dst.HasProperty("_EnvironmentReflections")) dst.SetFloat("_EnvironmentReflections", 1f);

            if (fromGltf && col.a < 0.98f)
            {
                ConfigureTransparentGlassSurface(dst, col);
            }
        }

        private static Texture GetFirstTex(Material mat, params string[] props)
        {
            foreach (var p in props)
            {
                if (mat.HasProperty(p))
                {
                    var t = mat.GetTexture(p);
                    if (t != null) return t;
                }
            }
            return null;
        }

        private static void ConfigureTransparentGlassSurface(Material mat, Color tint)
        {
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_AlphaClip", 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;
            mat.SetColor("_BaseColor", tint);
        }

        private static void TuneVehicleUrpMaterial(Material mat, string matName, VehicleType vType, Texture2D tireNor, Texture2D metalNor)
        {
            string nl = (matName ?? "").ToLowerInvariant();

            // 1. Cab glazing & glass -> Dark tinted sky-reflective automotive safety glass
            if (nl.Contains("glass") || nl.Contains("glazing") || nl.Contains("windscreen") ||
                nl.Contains("vidro") || nl.StartsWith("0.615686"))
            {
                mat.SetTexture("_BaseMap", null);
                ConfigureTransparentGlassSurface(mat, new Color(0.05f, 0.08f, 0.12f, 0.44f));
                mat.SetFloat("_Metallic", 0.20f);
                mat.SetFloat("_Smoothness", 0.96f);
                return;
            }

            // 2. Optical lamps / headlights / taillights / beacons
            if (nl.Contains("tail") || nl.Contains("brake") && nl.Contains("light") || nl.Contains("ruby"))
            {
                mat.SetColor("_BaseColor", new Color(0.78f, 0.05f, 0.04f, 1f));
                mat.SetFloat("_Metallic", 0.15f);
                mat.SetFloat("_Smoothness", 0.95f);
                mat.SetColor("_EmissionColor", new Color(0.65f, 0.04f, 0.02f));
                mat.EnableKeyword("_EMISSION");
                return;
            }
            if (nl.Contains("amber") || nl.Contains("signal"))
            {
                mat.SetColor("_BaseColor", new Color(0.95f, 0.52f, 0.04f, 1f));
                mat.SetFloat("_Metallic", 0.10f);
                mat.SetFloat("_Smoothness", 0.94f);
                mat.SetColor("_EmissionColor", new Color(0.85f, 0.42f, 0.02f));
                mat.EnableKeyword("_EMISSION");
                return;
            }
            if (nl.Contains("lamp") || nl.Contains("headlight") || nl.Contains("lens"))
            {
                mat.SetColor("_BaseColor", new Color(0.92f, 0.95f, 1.0f, 1f));
                mat.SetFloat("_Metallic", 0.15f);
                mat.SetFloat("_Smoothness", 0.96f);
                mat.SetColor("_EmissionColor", new Color(0.95f, 0.96f, 0.90f) * 1.1f);
                mat.EnableKeyword("_EMISSION");
                return;
            }

            // 3. Tires, tracks, heavy rubber -> rich dark carbon rubber + micro-tread normal
            if (nl.Contains("tyre") || nl.Contains("tire") || nl.Contains("rubber") ||
                (vType == VehicleType.Harvester && nl.StartsWith("0.039216")))
            {
                if (tireNor != null)
                {
                    mat.SetTexture("_BumpMap", tireNor);
                    mat.SetTextureScale("_BumpMap", new Vector2(5f, 5f));
                    mat.SetFloat("_BumpScale", 0.85f);
                    mat.EnableKeyword("_NORMALMAP");
                }
                if (mat.GetTexture("_BaseMap") == null)
                    mat.SetColor("_BaseColor", new Color(0.11f, 0.115f, 0.125f, 1f));
                mat.SetFloat("_Metallic", 0.02f);
                mat.SetFloat("_Smoothness", 0.28f);
                return;
            }

            // 4. Polished chrome, pistons, alloy rims, discs, brass
            if (nl.Contains("chrome") || nl.Contains("piston") || nl.Contains("polished") ||
                nl.Contains("aluminium") || nl.Contains("aluminum") || nl.Contains("rim") ||
                nl.Contains("disc") || nl.Contains("brass") ||
                (vType == VehicleType.Harvester && (nl.StartsWith("0.901961") || nl.StartsWith("0.701961"))))
            {
                if (metalNor != null)
                {
                    mat.SetTexture("_BumpMap", metalNor);
                    mat.SetFloat("_BumpScale", 0.14f);
                    mat.EnableKeyword("_NORMALMAP");
                }
                if (vType == VehicleType.Harvester && nl.StartsWith("0.901961"))
                    mat.SetColor("_BaseColor", new Color(0.76f, 0.78f, 0.80f, 1f)); // Harvester steel hub caps
                mat.SetFloat("_Metallic", 0.92f);
                mat.SetFloat("_Smoothness", 0.88f);
                return;
            }

            // 5. Harvester Body cleanup (replace flat cartoon decal with deep glossy industrial metallic harvest gold)
            if (vType == VehicleType.Harvester && nl == "body")
            {
                mat.SetTexture("_BaseMap", null);
                mat.SetColor("_BaseColor", new Color(0.84f, 0.54f, 0.05f, 1f));
                mat.SetFloat("_Metallic", 0.38f);
                mat.SetFloat("_Smoothness", 0.80f);
                EnableClearCoat(mat, 1.0f, 0.92f);
                if (metalNor != null)
                {
                    mat.SetTexture("_BumpMap", metalNor);
                    mat.SetFloat("_BumpScale", 0.08f);
                    mat.EnableKeyword("_NORMALMAP");
                }
                return;
            }

            // 6. Painted automotive & heavy equipment bodywork -> Clearcoat metallic gloss!
            if (nl.Contains("paint") || nl.Contains("carmine") || nl.Contains("ochre") ||
                nl.Contains("cab") || nl.Contains("steel body") || nl.Contains("green") || nl.Contains("panel"))
            {
                if (vType == VehicleType.Truck && nl.Contains("cab"))
                    mat.SetColor("_BaseColor", new Color(0.85f, 0.87f, 0.90f, 1f));

                mat.SetFloat("_Metallic", Mathf.Max(mat.GetFloat("_Metallic"), 0.32f));
                mat.SetFloat("_Smoothness", Mathf.Max(mat.GetFloat("_Smoothness"), 0.76f));
                EnableClearCoat(mat, 1.0f, 0.92f);
                if (metalNor != null)
                {
                    mat.SetTexture("_BumpMap", metalNor);
                    mat.SetFloat("_BumpScale", 0.06f);
                    mat.EnableKeyword("_NORMALMAP");
                }
            }
        }

        private static void EnableClearCoat(Material mat, float mask, float smoothness)
        {
            if (mat.HasProperty("_ClearCoat")) mat.SetFloat("_ClearCoat", 1f);
            if (mat.HasProperty("_ClearCoatMask")) mat.SetFloat("_ClearCoatMask", mask);
            if (mat.HasProperty("_ClearCoatSmoothness")) mat.SetFloat("_ClearCoatSmoothness", smoothness);
            mat.EnableKeyword("_CLEARCOAT");
        }

        private static void AddVehicleMechanicalDetails(GameObject bakeRoot, Bounds b, VehicleType vType, string matDir)
        {
            if (vType != VehicleType.Truck && vType != VehicleType.Tractor && vType != VehicleType.Harvester)
                return;

            var darkSteel  = CreateSavedDetailMat(matDir, "Detail_DarkSteel",  new Color(0.11f, 0.12f, 0.14f), 0.78f, 0.48f, Color.black);
            var chrome     = CreateSavedDetailMat(matDir, "Detail_Chrome",     new Color(0.82f, 0.85f, 0.89f), 0.96f, 0.94f, Color.black);
            var ledWhite   = CreateSavedDetailMat(matDir, "Detail_LEDWhite",   new Color(0.95f, 0.98f, 1.00f), 0.15f, 0.95f, new Color(1.0f, 0.98f, 0.90f) * 1.4f);
            var amberGlow  = CreateSavedDetailMat(matDir, "Detail_AmberGlow",  new Color(0.98f, 0.56f, 0.04f), 0.10f, 0.94f, new Color(1.0f, 0.52f, 0.02f) * 1.4f);
            var rubyRed    = CreateSavedDetailMat(matDir, "Detail_RubyRed",    new Color(0.75f, 0.05f, 0.04f), 0.15f, 0.94f, new Color(0.70f, 0.03f, 0.02f));

            var detailGroup = new GameObject($"{vType}_DetailUpgrade");
            detailGroup.transform.SetParent(bakeRoot.transform, false);

            if (vType == VehicleType.Truck)
            {
                float frontZ = b.max.z;
                float rearZ  = b.min.z;
                float cabW   = Mathf.Min(2.4f, b.size.x * 0.92f);

                // Recessed matte-black radiator grille backing + 5 horizontal brushed chrome louvers
                SpawnDetailPart(PrimitiveType.Cube, "Grille_Frame", detailGroup.transform,
                    new Vector3(0f, 1.48f, frontZ + 0.01f), new Vector3(cabW * 0.74f, 0.62f, 0.06f), Vector3.zero, darkSteel);
                for (int s = 0; s < 5; s++)
                {
                    SpawnDetailPart(PrimitiveType.Cube, $"Grille_Slat_{s}", detailGroup.transform,
                        new Vector3(0f, 1.24f + s * 0.12f, frontZ + 0.045f), new Vector3(cabW * 0.68f, 0.035f, 0.03f), Vector3.zero, chrome);
                }
                // Center truck emblem badge
                SpawnDetailPart(PrimitiveType.Cube, "Grille_Emblem", detailGroup.transform,
                    new Vector3(0f, 1.60f, frontZ + 0.065f), new Vector3(0.28f, 0.10f, 0.03f), Vector3.zero, chrome);

                // Quad LED Headlights + Amber corner indicators
                for (int side = -1; side <= 1; side += 2)
                {
                    float hx = side * cabW * 0.40f;
                    SpawnDetailPart(PrimitiveType.Cube, $"Headlight_Housing_{side}", detailGroup.transform,
                        new Vector3(hx, 1.22f, frontZ + 0.01f), new Vector3(0.32f, 0.18f, 0.06f), Vector3.zero, darkSteel);
                    SpawnDetailPart(PrimitiveType.Cube, $"Headlight_LED_{side}", detailGroup.transform,
                        new Vector3(hx - side * 0.04f, 1.22f, frontZ + 0.042f), new Vector3(0.20f, 0.12f, 0.02f), Vector3.zero, ledWhite);
                    SpawnDetailPart(PrimitiveType.Cube, $"TurnMarker_{side}", detailGroup.transform,
                        new Vector3(hx + side * 0.11f, 1.22f, frontZ + 0.042f), new Vector3(0.06f, 0.12f, 0.02f), Vector3.zero, amberGlow);

                    // Exterior side mirrors on chrome arms
                    SpawnDetailPart(PrimitiveType.Cube, $"Mirror_Arm_{side}", detailGroup.transform,
                        new Vector3(side * (cabW * 0.56f), 2.52f, frontZ - 0.55f), new Vector3(0.26f, 0.04f, 0.04f), Vector3.zero, darkSteel);
                    SpawnDetailPart(PrimitiveType.Cube, $"Mirror_Head_{side}", detailGroup.transform,
                        new Vector3(side * (cabW * 0.65f), 2.46f, frontZ - 0.55f), new Vector3(0.08f, 0.34f, 0.16f), Vector3.zero, darkSteel);

                    // Vertical chrome exhaust stacks behind cab
                    SpawnDetailPart(PrimitiveType.Cylinder, $"Exhaust_Stack_{side}", detailGroup.transform,
                        new Vector3(side * (cabW * 0.48f), 2.45f, frontZ - 2.38f), new Vector3(0.11f, 1.15f, 0.11f), Vector3.zero, chrome);

                    // Rooftop Amber Beacons
                    SpawnDetailPart(PrimitiveType.Cylinder, $"Roof_Beacon_{side}", detailGroup.transform,
                        new Vector3(side * 0.72f, b.max.y + 0.08f, frontZ - 0.85f), new Vector3(0.16f, 0.08f, 0.16f), Vector3.zero, amberGlow);

                    // Rear Tail Lights
                    SpawnDetailPart(PrimitiveType.Cube, $"TailLight_{side}", detailGroup.transform,
                        new Vector3(side * 0.88f, 0.92f, rearZ - 0.02f), new Vector3(0.42f, 0.14f, 0.05f), Vector3.zero, rubyRed);
                }

                // Cab sun visor above windshield & cylindrical aluminum saddle fuel tank
                SpawnDetailPart(PrimitiveType.Cube, "Cab_SunVisor", detailGroup.transform,
                    new Vector3(0f, b.max.y - 0.30f, frontZ + 0.08f), new Vector3(cabW * 1.01f, 0.12f, 0.18f), new Vector3(14f, 0f, 0f), darkSteel);
                SpawnDetailPart(PrimitiveType.Cylinder, "Fuel_Tank_L", detailGroup.transform,
                    new Vector3(-cabW * 0.47f, 0.72f, frontZ - 3.35f), new Vector3(0.42f, 0.75f, 0.42f), new Vector3(90f, 0f, 0f), chrome);
            }
            else if (vType == VehicleType.Tractor)
            {
                float frontZ = b.max.z - 0.35f;
                // Slatted black radiator grille on hood nose + silver trim + twin headlights
                SpawnDetailPart(PrimitiveType.Cube, "Hood_Grille", detailGroup.transform,
                    new Vector3(0f, 1.52f, frontZ + 0.02f), new Vector3(0.84f, 0.62f, 0.06f), Vector3.zero, darkSteel);
                for (int s = 0; s < 4; s++)
                {
                    SpawnDetailPart(PrimitiveType.Cube, $"Hood_Slat_{s}", detailGroup.transform,
                        new Vector3(0f, 1.32f + s * 0.13f, frontZ + 0.05f), new Vector3(0.76f, 0.03f, 0.02f), Vector3.zero, chrome);
                }
                for (int side = -1; side <= 1; side += 2)
                {
                    SpawnDetailPart(PrimitiveType.Sphere, $"Tractor_Headlight_{side}", detailGroup.transform,
                        new Vector3(side * 0.34f, 1.24f, frontZ + 0.05f), new Vector3(0.18f, 0.14f, 0.10f), Vector3.zero, ledWhite);
                    SpawnDetailPart(PrimitiveType.Cube, $"Cab_WorkLight_F_{side}", detailGroup.transform,
                        new Vector3(side * 0.54f, 2.86f, -0.58f), new Vector3(0.16f, 0.10f, 0.08f), Vector3.zero, ledWhite);
                }
                // Cast-iron front suitcase ballast weight stack on front bracket
                for (int w = 0; w < 6; w++)
                {
                    float wx = (w - 2.5f) * 0.12f;
                    SpawnDetailPart(PrimitiveType.Cube, $"Ballast_Weight_{w}", detailGroup.transform,
                        new Vector3(wx, 0.92f, b.max.z - 0.10f), new Vector3(0.095f, 0.42f, 0.34f), Vector3.zero, darkSteel);
                }
                // Vertical exhaust stack + muffler shield right beside cab A-pillar & rooftop amber beacon
                SpawnDetailPart(PrimitiveType.Cylinder, "Exhaust_Pipe", detailGroup.transform,
                    new Vector3(0.56f, 2.15f, -0.35f), new Vector3(0.09f, 0.65f, 0.09f), Vector3.zero, chrome);
                SpawnDetailPart(PrimitiveType.Cylinder, "Exhaust_Shield", detailGroup.transform,
                    new Vector3(0.56f, 1.95f, -0.35f), new Vector3(0.14f, 0.34f, 0.14f), Vector3.zero, darkSteel);
                SpawnDetailPart(PrimitiveType.Cylinder, "Roof_AmberBeacon", detailGroup.transform,
                    new Vector3(0f, 2.98f, -1.25f), new Vector3(0.16f, 0.09f, 0.16f), Vector3.zero, amberGlow);
            }
            else if (vType == VehicleType.Harvester)
            {
                var harvGold = CreateSavedDetailMat(matDir, "Detail_HarvGold", new Color(0.84f, 0.54f, 0.05f), 0.38f, 0.80f, Color.black);
                float headerW = Mathf.Max(4.2f, b.size.x * 1.10f);
                float headerZ = b.max.z - 0.45f;

                // Engineered Combine Cutter Deck + Auger Trough + 16 Sickle Guards + Open 6-Bat Spoked Reel
                SpawnDetailPart(PrimitiveType.Cube, "Header_BackPlate", detailGroup.transform,
                    new Vector3(0f, 0.62f, headerZ - 0.15f), new Vector3(headerW, 0.58f, 0.14f), Vector3.zero, darkSteel);
                SpawnDetailPart(PrimitiveType.Cube, "Header_CutterFloor", detailGroup.transform,
                    new Vector3(0f, 0.30f, headerZ + 0.16f), new Vector3(headerW, 0.09f, 0.72f), Vector3.zero, darkSteel);
                SpawnDetailPart(PrimitiveType.Cylinder, "Header_AugerTube", detailGroup.transform,
                    new Vector3(0f, 0.58f, headerZ + 0.02f), new Vector3(0.32f, headerW * 0.47f, 0.32f), new Vector3(0f, 0f, 90f), chrome);

                // Pointed steel sickle guards across front cutting knife bar
                int guardCount = 16;
                for (int g = 0; g < guardCount; g++)
                {
                    float gx = Mathf.Lerp(-headerW * 0.47f, headerW * 0.47f, (float)g / (guardCount - 1));
                    SpawnDetailPart(PrimitiveType.Cube, $"Sickle_Guard_{g}", detailGroup.transform,
                        new Vector3(gx, 0.27f, headerZ + 0.54f), new Vector3(0.055f, 0.04f, 0.24f), new Vector3(0f, 45f, 0f), chrome);
                }

                // Side yellow crop dividers
                for (int side = -1; side <= 1; side += 2)
                {
                    SpawnDetailPart(PrimitiveType.Cube, $"Crop_Divider_{side}", detailGroup.transform,
                        new Vector3(side * (headerW * 0.50f), 0.44f, headerZ + 0.32f), new Vector3(0.14f, 0.36f, 1.05f), new Vector3(12f, 0f, 0f), harvGold);
                    SpawnDetailPart(PrimitiveType.Cube, $"Header_SupportArm_{side}", detailGroup.transform,
                        new Vector3(side * (headerW * 0.48f), 0.88f, headerZ + 0.18f), new Vector3(0.09f, 0.09f, 0.85f), new Vector3(-22f, 0f, 0f), harvGold);
                }

                // Open 6-Bat Spoked Steel Pick-up Reel (replaces old white marshmallow cylinder cleanly!)
                float reelY = 0.96f;
                float reelZ = headerZ + 0.36f;
                float reelR = 0.38f;
                SpawnDetailPart(PrimitiveType.Cylinder, "Reel_MainAxle", detailGroup.transform,
                    new Vector3(0f, reelY, reelZ), new Vector3(0.11f, headerW * 0.49f, 0.11f), new Vector3(0f, 0f, 90f), darkSteel);

                for (int k = 0; k < 6; k++)
                {
                    float ang = k * Mathf.PI / 3f;
                    float oy = Mathf.Sin(ang) * reelR;
                    float oz = Mathf.Cos(ang) * reelR;
                    SpawnDetailPart(PrimitiveType.Cylinder, $"Reel_BatBar_{k}", detailGroup.transform,
                        new Vector3(0f, reelY + oy, reelZ + oz), new Vector3(0.045f, headerW * 0.47f, 0.045f), new Vector3(0f, 0f, 90f), chrome);

                    // Steel radial spokes at Left, Center, Right
                    foreach (float sx in new[] { -headerW * 0.44f, 0f, headerW * 0.44f })
                    {
                        SpawnDetailPart(PrimitiveType.Cube, $"Reel_Spoke_{k}_{sx:F1}", detailGroup.transform,
                            new Vector3(sx, reelY + oy * 0.5f, reelZ + oz * 0.5f), new Vector3(0.025f, 0.03f, reelR),
                            new Vector3(-ang * Mathf.Rad2Deg, 0f, 0f), darkSteel);
                    }
                }

                // Roof beacon, 4 worklights, and side steel ladder railing
                SpawnDetailPart(PrimitiveType.Cylinder, "Harv_RoofBeacon", detailGroup.transform,
                    new Vector3(0f, b.max.y + 0.08f, headerZ - 1.25f), new Vector3(0.18f, 0.10f, 0.18f), Vector3.zero, amberGlow);
                for (int w = 0; w < 4; w++)
                {
                    float lx = -0.68f + w * 0.45f;
                    SpawnDetailPart(PrimitiveType.Cube, $"Harv_CabLight_{w}", detailGroup.transform,
                        new Vector3(lx, b.max.y - 0.14f, headerZ - 0.72f), new Vector3(0.14f, 0.09f, 0.08f), Vector3.zero, ledWhite);
                }
            }
        }

        private static Material CreateSavedDetailMat(string matDir, string name, Color col, float metallic, float smoothness, Color emissive)
        {
            string matPath = $"{matDir}/{name}.mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(matPath) != null)
                AssetDatabase.DeleteAsset(matPath);

            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            mat.SetColor("_BaseColor", col);
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smoothness);
            if (emissive.maxColorComponent > 0.01f)
            {
                mat.SetColor("_EmissionColor", emissive);
                mat.EnableKeyword("_EMISSION");
            }
            mat.enableInstancing = true;
            AssetDatabase.CreateAsset(mat, matPath);
            return AssetDatabase.LoadAssetAtPath<Material>(matPath);
        }

        private static void SpawnDetailPart(PrimitiveType prim, string name, Transform parent, Vector3 pos, Vector3 scale, Vector3 euler, Material mat)
        {
            var go = GameObject.CreatePrimitive(prim);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(euler);
            go.transform.localScale = scale;
            var col = go.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);
            var mr = go.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.On;
                mr.receiveShadows = true;
            }
        }

        private static void CleanupSceneTreePrototype(System.Text.StringBuilder report)
        {
            var oldTree = GameObject.Find("Prefab_Tree_Oak");
            if (oldTree != null)
            {
                Object.DestroyImmediate(oldTree);
                report.AppendLine("✅ Removed obsolete scene placeholder Prefab_Tree_Oak.");
            }

            var vs = Object.FindAnyObjectByType<HVW_VisualSystem>();
            var oakPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Environment/Oak_Tree.prefab");
            if (vs != null && oakPrefab != null)
            {
                vs.treePrototypePrefab = oakPrefab;
                EditorUtility.SetDirty(vs);
                report.AppendLine("✅ Assigned Oak_Tree.prefab to HVW_VisualSystem.treePrototypePrefab.");
            }
        }
    }
}
