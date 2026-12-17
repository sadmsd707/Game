using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;
using HeavyVehiclesWorld.Vehicles;

namespace HeavyVehiclesWorld.Systems
{
    /// <summary>
    /// Step 1 — Real Vehicle Model Loader.
    ///
    /// Scans Assets/Models/Vehicles/<VehicleType>/ for vehicle_body.glb files at runtime,
    /// loads them via UnityWebRequest (GLB is a valid glTF binary the Unity runtime can
    /// load through the built-in glTF loader on Android), parents the mesh under the
    /// VehicleModelSlot.modelSlot transform, and hides the placeholder visuals.
    ///
    /// If no model file is found the placeholder visuals stay visible and a warning
    /// is shown in the diagnostics overlay.
    ///
    /// IMPORTANT: Unity's runtime does NOT have a built-in arbitrary-GLB importer for
    /// play mode — GLB files must be imported as Assets in the Editor first. This script
    /// therefore works at EDIT TIME (via HVW_ModelImportHelper in the Editor folder) and
    /// simply activates/deactivates the already-imported GameObjects at runtime.
    ///
    /// At runtime this script:
    ///   1. Looks for a child named "ImportedModel" under the vehicle root.
    ///   2. If found: activates it, hides placeholder.
    ///   3. If not found: keeps placeholder, logs a warning to DiagnosticsOverlay.
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public class HVW_ModelLoader : MonoBehaviour
    {
        public static HVW_ModelLoader Instance { get; private set; }

        private bool _loadedAll;

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
        }

        private void Start()
        {
            if (!_loadedAll) LoadAllVehicleModelsNow();
        }

        public void LoadAllVehicleModelsNow()
        {
            _loadedAll = true;
            var slots = FindObjectsByType<VehicleModelSlot>(FindObjectsSortMode.None);
            int loaded   = 0;
            int missing  = 0;

            foreach (var slot in slots)
            {
                var root = slot.transform;
                Transform modelSlotT = slot.modelSlot != null ? slot.modelSlot : root;

                // Check if already placed in modelSlot or directly under root
                var importedGo = modelSlotT.Find("ImportedModel") ?? root.Find("ImportedModel");

                // If not found in hierarchy, load baked URP prefab from Resources/Vehicles/<Type>/vehicle_body
                if (importedGo == null)
                {
                    var ctrl = slot.GetComponent<VehicleController>();
                    if (ctrl != null)
                    {
                        string vTypeStr = ctrl.vehicleType.ToString();
                        var prefab = Resources.Load<GameObject>($"Vehicles/{vTypeStr}/vehicle_body");
                        if (prefab != null)
                        {
                            var instance = Instantiate(prefab, modelSlotT);
                            instance.name = "ImportedModel";
                            FitModelToCollider(instance.transform, root, ctrl.vehicleType);
                            foreach (var col in instance.GetComponentsInChildren<Collider>())
                            {
                                if (!(col is WheelCollider)) Destroy(col);
                            }
                            ApplyURPMaterials(instance, ctrl.vehicleType);
                            importedGo = instance.transform;
                        }
                    }
                }

                if (importedGo != null)
                {
                    if (importedGo.parent != modelSlotT)
                        importedGo.SetParent(modelSlotT, true);

                    importedGo.gameObject.SetActive(true);

                    // Hide placeholder cleanly & ensure slot validates real model presence
                    if (slot.placeholderVisuals != null)
                        slot.placeholderVisuals.SetActive(false);

                    // Clear any leftover primitive placeholder renderers inside VehicleModelSlot
                    slot.ValidateModelPresence();

                    // Bind wheels & heavy-machinery articulated arm/bucket/stabilizer pivots cleanly
                    BindImportedWheels(slot, importedGo);
                    BindHeavyMachineryPivots(slot.GetComponent<VehicleController>(), importedGo);

                    loaded++;
                    Debug.Log($"[ModelLoader] {root.name}: real model active.");
                }
                else
                {
                    missing++;
                    string msg = $"[ModelLoader] {root.name}: no ImportedModel child — placeholder active.";
                    Debug.LogWarning(msg);
                    HVW_DiagnosticsOverlay.AddWarning(msg);
                }
            }

            Debug.Log($"[ModelLoader] Done — {loaded} real models, {missing} placeholders.");
        }

        private static void FitModelToCollider(Transform modelT, Transform vehicleRoot, VehicleType vType)
        {
            // Ideal visual extents (width, height, length) per vehicle class
            Vector3 desiredSize = vType switch
            {
                VehicleType.Car       => new Vector3(2.05f, 1.75f, 4.55f),
                VehicleType.Truck     => new Vector3(2.75f, 3.45f, 8.60f),
                VehicleType.Tractor   => new Vector3(2.35f, 2.95f, 4.40f),
                VehicleType.JCB       => new Vector3(2.45f, 3.20f, 6.80f),
                VehicleType.Excavator => new Vector3(2.15f, 2.70f, 4.30f),
                VehicleType.Harvester => new Vector3(4.60f, 3.85f, 7.60f),
                _                     => new Vector3(2.20f, 2.00f, 4.60f)
            };

            // Measure unrotated axis-aligned bounds so vehicles spawned at non-90° yaw (like Truck at -30°) don't shrink
            Quaternion savedRootRot = vehicleRoot.rotation;
            vehicleRoot.rotation = Quaternion.identity;

            modelT.localPosition = Vector3.zero;
            modelT.localRotation = Quaternion.identity;
            modelT.localScale    = Vector3.one;

            var renderers = modelT.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
            {
                vehicleRoot.rotation = savedRootRot;
                return;
            }

            Bounds localBounds = new Bounds();
            bool hasBounds = false;
            Matrix4x4 rootInv = vehicleRoot.worldToLocalMatrix;
            foreach (var r in renderers)
            {
                if (r is ParticleSystemRenderer) continue;
                Bounds rb = r.bounds;
                Vector3 c = rootInv.MultiplyPoint3x4(rb.center);
                Bounds lb = new Bounds(c, rb.size);
                if (!hasBounds) { localBounds = lb; hasBounds = true; }
                else localBounds.Encapsulate(lb);
            }
            if (!hasBounds)
            {
                vehicleRoot.rotation = savedRootRot;
                return;
            }

            Vector3 modelSize = localBounds.size;
            if (modelSize.x < 0.001f || modelSize.y < 0.001f || modelSize.z < 0.001f)
            {
                vehicleRoot.rotation = savedRootRot;
                return;
            }

            // Preserve aspect ratio while matching realistic vehicle length & width
            float scaleX = desiredSize.x / modelSize.x;
            float scaleZ = desiredSize.z / modelSize.z;
            float uniformScale = Mathf.Min(scaleX, scaleZ);
            if (modelSize.y * uniformScale > desiredSize.y * 1.45f)
                uniformScale = (desiredSize.y * 1.45f) / modelSize.y;

            modelT.localScale = Vector3.one * uniformScale;

            // Compute exact local ground plane from WheelColliders so tires sit flush on asphalt/terrain
            float tireBottomLocalY = -0.50f;
            var wcs = vehicleRoot.GetComponentsInChildren<WheelCollider>(true);
            if (wcs != null && wcs.Length > 0)
            {
                float lowest = float.MaxValue;
                foreach (var wc in wcs)
                {
                    float wBottom = wc.transform.localPosition.y - wc.radius - wc.suspensionDistance * (1f - wc.suspensionSpring.targetPosition);
                    if (wBottom < lowest) lowest = wBottom;
                }
                if (lowest < float.MaxValue) tireBottomLocalY = lowest + 0.02f;
            }

            float scaledMinY = localBounds.min.y * uniformScale;
            float scaledCenterX = localBounds.center.x * uniformScale;
            float scaledCenterZ = localBounds.center.z * uniformScale;

            modelT.localPosition = new Vector3(-scaledCenterX, tireBottomLocalY - scaledMinY, -scaledCenterZ);
            vehicleRoot.rotation = savedRootRot;
        }

        private static void ApplyURPMaterials(GameObject model, VehicleType vType)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");

            Color bodyColor = vType switch
            {
                VehicleType.Car       => new Color(0.20f, 0.40f, 0.80f),
                VehicleType.Truck     => new Color(0.80f, 0.30f, 0.10f),
                VehicleType.Tractor   => new Color(0.10f, 0.55f, 0.15f),
                VehicleType.JCB       => new Color(1.00f, 0.75f, 0.00f),
                VehicleType.Excavator => new Color(1.00f, 0.65f, 0.00f),
                VehicleType.Harvester => new Color(0.85f, 0.20f, 0.10f),
                _                     => Color.grey
            };

            foreach (var r in model.GetComponentsInChildren<Renderer>())
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] != null && mats[i].shader != null && mats[i].shader.isSupported)
                    {
                        string sn = mats[i].shader.name;
                        if (sn.Contains("Universal") || sn.Contains("Lit") || sn.Contains("glTF") || sn.Contains("Shader Graphs"))
                            continue;
                    }

                    var newMat = new Material(shader)
                    {
                        color = bodyColor,
                        name = $"{model.name}_URP_{i}"
                    };
                    if (newMat.HasProperty("_Smoothness")) newMat.SetFloat("_Smoothness", 0.5f);
                    if (newMat.HasProperty("_Metallic"))   newMat.SetFloat("_Metallic", 0.1f);
                    mats[i] = newMat;
                }
                r.sharedMaterials = mats;
            }
        }

        /// <summary>
        /// Attempts to bind wheel mesh transforms from an imported model by name convention.
        /// Wheels must be named: Wheel_FL, Wheel_FR, Wheel_RL, Wheel_RR (case-insensitive).
        /// </summary>
        private void BindImportedWheels(VehicleModelSlot slot, Transform modelRoot)
        {
            if (slot == null || modelRoot == null) return;

            var ctrl = slot.GetComponent<VehicleController>();
            if (ctrl == null) return;

            // Search for wheel transforms (exact node names first, e.g. WheelFrontL on CarConcept.glb)
            Transform fl = FindExactOrPattern(modelRoot, "wheelfrontl", "wheel_fl", "wheelf_l", "front_left", "fl_wheel");
            Transform fr = FindExactOrPattern(modelRoot, "wheelfrontr", "wheel_fr", "wheelf_r", "front_right", "fr_wheel");
            Transform rl = FindExactOrPattern(modelRoot, "wheelrearl",  "wheel_rl", "wheelr_l", "rear_left",  "rl_wheel");
            Transform rr = FindExactOrPattern(modelRoot, "wheelrearr",  "wheel_rr", "wheelr_r", "rear_right", "rr_wheel");

            if (ctrl is CarController car)
            {
                AlignWheelColliderXZ(car.transform, car.frontLeft, fl);
                AlignWheelColliderXZ(car.transform, car.frontRight, fr);
                AlignWheelColliderXZ(car.transform, car.rearLeft, rl);
                AlignWheelColliderXZ(car.transform, car.rearRight, rr);
                if (fl) car.frontLeftMesh  = fl;
                if (fr) car.frontRightMesh = fr;
                if (rl) car.rearLeftMesh   = rl;
                if (rr) car.rearRightMesh  = rr;
            }
            else if (ctrl is TruckController truck)
            {
                if (fl) truck.frontLeftMesh  = fl;
                if (fr) truck.frontRightMesh = fr;
                if (rl) truck.rearLeftMesh   = rl;
                if (rr) truck.rearRightMesh  = rr;
            }
            else if (ctrl is TractorController tractor)
            {
                if (fl) tractor.frontLeftMesh  = fl;
                if (fr) tractor.frontRightMesh = fr;
                if (rl) tractor.rearLeftMesh   = rl;
                if (rr) tractor.rearRightMesh  = rr;
            }
        }

        private static void BindHeavyMachineryPivots(VehicleController ctrl, Transform modelRoot)
        {
            if (ctrl == null || modelRoot == null) return;

            Transform FindExact(string nodeName)
            {
                foreach (var t in modelRoot.GetComponentsInChildren<Transform>(true))
                    if (t.name == nodeName) return t;
                return null;
            }

            if (ctrl is JCBController jcb)
            {
                var lBoom   = FindExact("JCB_LoaderBoomPivot");
                var lBucket = FindExact("JCB_LoaderBucketPivot");
                var swing   = FindExact("JCB_BackhoeSwingPivot");
                var bBoom   = FindExact("JCB_BackhoeBoomPivot");
                var bDip    = FindExact("JCB_BackhoeDipperPivot");
                var bBucket = FindExact("JCB_BackhoeBucketPivot");
                var bTip    = FindExact("JCB_BackhoeTip");
                var sLeft   = FindExact("JCB_StabLeft");
                var sRight  = FindExact("JCB_StabRight");

                if (lBoom   != null) jcb.loaderBoomTransform    = lBoom;
                if (lBucket != null) jcb.loaderBucketTransform  = lBucket;
                if (swing   != null) jcb.backhoeSwingTransform  = swing;
                if (bBoom   != null) jcb.backhoeBoomTransform   = bBoom;
                if (bDip    != null) jcb.backhoeDipperTransform = bDip;
                if (bBucket != null) jcb.backhoeBucketTransform = bBucket;
                if (bTip    != null) jcb.backhoeBucketTip       = bTip;
                if (sLeft   != null) jcb.stabilizerLeft         = sLeft;
                if (sRight  != null) jcb.stabilizerRight        = sRight;
            }
            else if (ctrl is ExcavatorController exc)
            {
                var cabin  = FindExact("Exc_CabinPivot");
                var boom   = FindExact("Exc_BoomPivot");
                var stick  = FindExact("Exc_StickPivot");
                var bucket = FindExact("Exc_BucketPivot");
                var bTip   = FindExact("Exc_BucketTip");

                if (cabin  != null) exc.cabinTransform  = cabin;
                if (boom   != null) exc.boomTransform   = boom;
                if (stick  != null) exc.stickTransform  = stick;
                if (bucket != null) exc.bucketTransform = bucket;
                if (bTip   != null) exc.bucketTip       = bTip;

                // Ensure seated driver follows 360-degree cabin slew rotation
                var drv = exc.transform.Find("SeatedDriverVisual");
                if (drv != null && cabin != null)
                    drv.SetParent(cabin, true);
            }
        }

        private static void AlignWheelColliderXZ(Transform carRoot, WheelCollider wc, Transform mesh)
        {
            if (carRoot == null || wc == null || mesh == null) return;
            Vector3 localCenter = carRoot.InverseTransformPoint(mesh.position);
            Vector3 wp = wc.transform.localPosition;
            wc.transform.localPosition = new Vector3(localCenter.x, wp.y, localCenter.z);
        }

        private Transform FindExactOrPattern(Transform root, params string[] patterns)
        {
            var all = root.GetComponentsInChildren<Transform>(true);
            foreach (var p in patterns)
            {
                string pl = p.ToLowerInvariant();
                foreach (Transform t in all)
                {
                    if (t.name.ToLowerInvariant().Replace("-", "_").Replace(" ", "_") == pl)
                        return t;
                }
            }
            foreach (Transform t in all)
            {
                string nameLower = t.name.ToLowerInvariant().Replace("-", "_").Replace(" ", "_");
                foreach (var p in patterns)
                {
                    if (nameLower.Contains(p.ToLowerInvariant()))
                        return t;
                }
            }
            return null;
        }
    }
}
