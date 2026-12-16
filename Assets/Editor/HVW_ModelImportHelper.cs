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
            var modelChild = (GameObject)PrefabUtility.InstantiatePrefab(srcGo);
            modelChild.name = "ModelRoot";
            modelChild.transform.SetParent(bakeRoot.transform, false);

            float yaw = VehicleYawFixes.TryGetValue(vType, out float y) ? y : 0f;
            modelChild.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            modelChild.transform.localPosition = Vector3.zero;
            modelChild.transform.localScale = Vector3.one;

            foreach (var col in modelChild.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(col);

            // Center in XZ and rest lowest point cleanly at local Y = 0
            var rends = modelChild.GetComponentsInChildren<Renderer>(true);
            if (rends.Length > 0)
            {
                Bounds b = rends[0].bounds;
                for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
                modelChild.transform.position = new Vector3(-b.center.x, -b.min.y, -b.center.z);
            }

            UpgradeAndSaveMaterials(bakeRoot, matDir, enableInstancing: true, doubleSidedFoliage: false);

            string prefabPath = $"{outDir}/vehicle_body.prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) != null)
                AssetDatabase.DeleteAsset(prefabPath);

            PrefabUtility.SaveAsPrefabAsset(bakeRoot, prefabPath);
            Object.DestroyImmediate(bakeRoot);

            report.AppendLine($"✅ {vType}: Baked (+Z yaw={yaw}°) -> {prefabPath}");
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

        private static void UpgradeAndSaveMaterials(GameObject root, string matSaveDir, bool enableInstancing, bool doubleSidedFoliage)
        {
            var urpLit = Shader.Find("Universal Render Pipeline/Lit");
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
                    bool isValidUrpOrGltf = shaderName.Contains("Universal Render Pipeline") || shaderName.Contains("glTF");

                    if (isValidUrpOrGltf)
                    {
                        outMat = new Material(srcMat);
                    }
                    else
                    {
                        outMat = new Material(urpLit);
                        if (srcMat.HasProperty("_BaseColor")) outMat.SetColor("_BaseColor", srcMat.GetColor("_BaseColor"));
                        else if (srcMat.HasProperty("_Color")) outMat.SetColor("_BaseColor", srcMat.GetColor("_Color"));
                        if (srcMat.HasProperty("_BaseMap")) outMat.SetTexture("_BaseMap", srcMat.GetTexture("_BaseMap"));
                        else if (srcMat.HasProperty("_MainTex")) outMat.SetTexture("_BaseMap", srcMat.GetTexture("_MainTex"));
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
