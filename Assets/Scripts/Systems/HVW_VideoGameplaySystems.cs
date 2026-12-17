using System;
using System.Collections.Generic;
using UnityEngine;
using HeavyVehiclesWorld.Vehicles;

namespace HeavyVehiclesWorld.Systems
{
    /// <summary>
    /// Towable agricultural & cargo trailer supporting Tractor and Truck hitching,
    /// multi-trailer chaining, hydraulic tipping bed, and dynamic cargo visual fill.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class HVW_TowableTrailer : MonoBehaviour
    {
        public static readonly List<HVW_TowableTrailer> AllTrailers = new List<HVW_TowableTrailer>();

        public string trailerName = "Sugarcane Trailer";
        public string cargoType = "Sugarcane";
        [Range(0f, 1f)] public float loadFill = 0.85f;
        public float maxCargoTons = 6.5f;

        public Transform frontHitchPoint;
        public Transform rearHitchPoint;
        public Transform bedPivot;
        public Transform tailgatePivot;
        public Transform cargoVisual;

        public WheelCollider[] wheels;
        public Transform[] wheelMeshes;

        public bool IsAttached { get; private set; }
        public bool IsTipping { get; private set; }
        public HVW_TowableTrailer ChainedTrailer { get; private set; }
        public VehicleController TowedByVehicle { get; private set; }
        public float CargoTons => loadFill * maxCargoTons;
        public float BedAngle => _bedAngle;

        private Rigidbody _rb;
        private Rigidbody Rb => _rb != null ? _rb : (_rb = GetComponent<Rigidbody>());
        private ConfigurableJoint _joint;
        private float _bedAngle;
        private float _lastWeighedTime = -999f;

        private void Awake()
        {
            Register();
            Rb.mass = 1850f + loadFill * 1200f;
            Rb.centerOfMass = new Vector3(0f, -0.35f, -0.1f);
            Rb.linearDamping = 0.12f;
            Rb.angularDamping = 1.6f;
            Rb.interpolation = RigidbodyInterpolation.Interpolate;
            UpdateCargoVisual();
        }

        public void Register()
        {
            if (!AllTrailers.Contains(this)) AllTrailers.Add(this);
        }

        private void OnDestroy()
        {
            AllTrailers.Remove(this);
        }

        private void FixedUpdate()
        {
            if (!IsAttached)
                ApplyHoldingBrakes(4500f);
            else
                ApplyHoldingBrakes(0f);

            UpdateWheels();
            UpdateTippingBed();
        }

        public bool CanBeHitchedBy(VehicleController vc, float maxDist = 7.5f)
        {
            if (IsAttached || vc == null) return false;
            if (vc.vehicleType != VehicleType.Tractor && vc.vehicleType != VehicleType.Truck) return false;
            Vector3 hitchAnchor = frontHitchPoint != null ? frontHitchPoint.position : transform.position + transform.forward * 2.1f;
            return Vector3.Distance(vc.transform.position, hitchAnchor) <= maxDist;
        }

        public static HVW_TowableTrailer FindNearestAttachable(VehicleController vc, float maxDist = 7.5f)
        {
            if (vc == null) return null;
            HVW_TowableTrailer best = null;
            float bestD = float.MaxValue;
            foreach (var tr in AllTrailers)
            {
                if (tr == null || tr.IsAttached) continue;
                Vector3 anchor = tr.frontHitchPoint != null ? tr.frontHitchPoint.position : tr.transform.position;
                float d = Vector3.Distance(vc.transform.position, anchor);
                if (d <= maxDist && d < bestD)
                {
                    bestD = d;
                    best = tr;
                }
            }
            return best;
        }

        public static List<HVW_TowableTrailer> GetAttachedChain(VehicleController vc)
        {
            var chain = new List<HVW_TowableTrailer>();
            if (vc == null) return chain;
            HVW_TowableTrailer head = null;
            foreach (var tr in AllTrailers)
            {
                if (tr != null && tr.IsAttached && tr.TowedByVehicle == vc)
                {
                    head = tr;
                    break;
                }
            }
            int safety = 0;
            while (head != null && safety++ < 6)
            {
                chain.Add(head);
                head = head.ChainedTrailer;
            }
            return chain;
        }

        public bool AttachToVehicle(VehicleController vc)
        {
            if (vc == null || IsAttached) return false;

            // Check if vehicle already has a lead trailer; if so, chain behind the last trailer in chain
            var existing = GetAttachedChain(vc);
            if (existing.Count > 0)
            {
                var tail = existing[existing.Count - 1];
                return AttachBehindTrailer(tail, vc);
            }

            Vector3 hitchWorld = vc.transform.TransformPoint(new Vector3(0f, 0.72f, vc.vehicleType == VehicleType.Truck ? -3.85f : -2.15f));
            return CoupleToBody(vc.rb, hitchWorld, vc.transform.rotation, vc);
        }

        public bool AttachBehindTrailer(HVW_TowableTrailer leadTrailer, VehicleController vc)
        {
            if (leadTrailer == null || leadTrailer == this || IsAttached || leadTrailer.ChainedTrailer != null) return false;
            Vector3 rearWorld = leadTrailer.rearHitchPoint != null
                ? leadTrailer.rearHitchPoint.position
                : leadTrailer.transform.TransformPoint(new Vector3(0f, 0.72f, -2.5f));
            if (CoupleToBody(leadTrailer.Rb, rearWorld, leadTrailer.transform.rotation, vc))
            {
                leadTrailer.ChainedTrailer = this;
                TowedByVehicle = vc;
                return true;
            }
            return false;
        }

        private bool CoupleToBody(Rigidbody targetBody, Vector3 hitchWorldPos, Quaternion alignRot, VehicleController vc)
        {
            if (targetBody == null) return false;

            // Align cleanly behind hitch before locking joint
            transform.rotation = Quaternion.LookRotation(alignRot * Vector3.forward, Vector3.up);
            Vector3 localFront = frontHitchPoint != null ? frontHitchPoint.localPosition : new Vector3(0f, 0.72f, 2.35f);
            Vector3 desiredWorldPos = hitchWorldPos - transform.TransformVector(localFront);
            desiredWorldPos.y = Mathf.Max(desiredWorldPos.y, 0.42f);
            transform.position = desiredWorldPos;

            _joint = gameObject.AddComponent<ConfigurableJoint>();
            _joint.connectedBody = targetBody;
            _joint.anchor = localFront;
            _joint.autoConfigureConnectedAnchor = false;
            _joint.connectedAnchor = targetBody.transform.InverseTransformPoint(hitchWorldPos);

            _joint.xMotion = ConfigurableJointMotion.Locked;
            _joint.yMotion = ConfigurableJointMotion.Locked;
            _joint.zMotion = ConfigurableJointMotion.Locked;
            _joint.angularXMotion = ConfigurableJointMotion.Limited;
            _joint.angularYMotion = ConfigurableJointMotion.Free;
            _joint.angularZMotion = ConfigurableJointMotion.Limited;
            var pitchLim = new SoftJointLimit { limit = 16f };
            _joint.lowAngularXLimit = new SoftJointLimit { limit = -16f };
            _joint.highAngularXLimit = pitchLim;
            _joint.angularZLimit = new SoftJointLimit { limit = 12f };

            IsAttached = true;
            TowedByVehicle = vc;
            if (Rb != null && Rb.IsSleeping()) Rb.WakeUp();
            if (vc is TractorController tc) tc.AttachImplement(AttachedImplement.Trailer);
            return true;
        }

        public void DetachAllFromHere()
        {
            if (ChainedTrailer != null)
            {
                ChainedTrailer.DetachSelf();
                ChainedTrailer = null;
            }
            DetachSelf();
        }

        public void DetachSelf()
        {
            if (!IsAttached) return;
            IsAttached = false;

            // Clear parent link if chained
            foreach (var other in AllTrailers)
            {
                if (other != null && other.ChainedTrailer == this)
                    other.ChainedTrailer = null;
            }

            if (TowedByVehicle is TractorController tc)
                tc.DetachImplement();
            TowedByVehicle = null;

            if (_joint != null)
            {
                Destroy(_joint);
                _joint = null;
            }
            ApplyHoldingBrakes(4500f);
        }

        public void ToggleTip() => IsTipping = !IsTipping;
        public void SetTipping(bool tipping) => IsTipping = tipping;

        public void AddCargo(float amount01, string typeName = "Sugarcane")
        {
            cargoType = typeName;
            loadFill = Mathf.Clamp01(loadFill + amount01);
            if (Rb != null) Rb.mass = 1850f + loadFill * 1200f;
            UpdateCargoVisual();
        }

        public int UnloadAndComputeReward()
        {
            if (loadFill <= 0.05f) return 0;
            if (Time.time - _lastWeighedTime < 4f) return 0;
            _lastWeighedTime = Time.time;

            int reward = Mathf.RoundToInt(loadFill * 1650f);
            loadFill = 0f;
            IsTipping = true;
            if (Rb != null) Rb.mass = 1850f;
            UpdateCargoVisual();
            return reward;
        }

        private void UpdateTippingBed()
        {
            if (bedPivot == null) return;
            float target = IsTipping ? -44f : 0f; // Tilts backward around X when local forward is +Z
            _bedAngle = Mathf.MoveTowards(_bedAngle, target, 28f * Time.fixedDeltaTime);
            bedPivot.localRotation = Quaternion.Euler(_bedAngle, 0f, 0f);
            if (tailgatePivot != null)
                tailgatePivot.localRotation = Quaternion.Euler(-_bedAngle * 0.8f, 0f, 0f);

            if (IsTipping && Mathf.Abs(_bedAngle) > 30f && loadFill > 0.01f)
            {
                loadFill = Mathf.MoveTowards(loadFill, 0f, 0.45f * Time.fixedDeltaTime);
                if (Rb != null) Rb.mass = 1850f + loadFill * 1200f;
                UpdateCargoVisual();
                if (loadFill <= 0.02f) IsTipping = false;
            }
        }

        private void UpdateCargoVisual()
        {
            if (cargoVisual == null) return;
            bool hasCargo = loadFill > 0.04f;
            cargoVisual.gameObject.SetActive(hasCargo);
            if (hasCargo)
            {
                float yScale = Mathf.Lerp(0.18f, 1.0f, loadFill);
                cargoVisual.localScale = new Vector3(1.86f, yScale * 0.92f, 3.65f);
                cargoVisual.localPosition = new Vector3(0f, 0.56f + (yScale * 0.42f), 0f);
            }
        }

        private void ApplyHoldingBrakes(float torque)
        {
            if (wheels == null) return;
            foreach (var wc in wheels)
            {
                if (wc == null) continue;
                wc.motorTorque = 0f;
                wc.brakeTorque = torque;
            }
        }

        private void UpdateWheels()
        {
            if (wheels == null || wheelMeshes == null) return;
            int n = Mathf.Min(wheels.Length, wheelMeshes.Length);
            for (int i = 0; i < n; i++)
                WheelPhysicsHelper.UpdateWheelPose(wheels[i], wheelMeshes[i]);
        }
    }

    /// <summary>
    /// Sugar Mill hydraulic drive-on weighbridge & cargo delivery platform.
    /// Weighs trucks/trailers and pays MONEY for delivered crops or freight.
    /// </summary>
    public class HVW_WeighbridgeZone : MonoBehaviour
    {
        public string stationName = "Sugar Mill Weighbridge";
        private readonly Dictionary<VehicleController, float> _cooldowns = new Dictionary<VehicleController, float>();
        private BoxCollider _trigger;

        private void Awake()
        {
            _trigger = GetComponent<BoxCollider>();
            if (_trigger == null) _trigger = gameObject.AddComponent<BoxCollider>();
            _trigger.isTrigger = true;
            _trigger.size = new Vector3(7.2f, 3.5f, 14f);
            _trigger.center = new Vector3(0f, 1.4f, 0f);
        }

        private void OnTriggerStay(Collider other)
        {
            var vc = other.GetComponentInParent<VehicleController>();
            if (vc == null || !vc.isOccupied) return;
            if (_cooldowns.TryGetValue(vc, out float nextAllowed) && Time.time < nextAllowed) return;

            ProcessDelivery(vc);
        }

        public int ProcessDelivery(VehicleController vc)
        {
            if (vc == null) return 0;

            int totalReward = 0;
            float totalTons = 0f;

            // Check any attached farm trailers first
            var trailers = HVW_TowableTrailer.GetAttachedChain(vc);
            foreach (var tr in trailers)
            {
                if (tr != null && tr.loadFill > 0.05f)
                {
                    totalTons += tr.CargoTons;
                    totalReward += tr.UnloadAndComputeReward();
                }
            }

            // Check Truck bed payload
            if (vc is TruckController tk && tk.currentPayload > 10f)
            {
                totalTons += tk.currentPayload / 1000f;
                totalReward += Mathf.RoundToInt(tk.currentPayload * 0.25f);
                tk.currentPayload = 0f;
                tk.StartDumping();
            }

            // Check Harvester grain tank
            if (vc is HarvesterController hc && hc.grainLevel > 5f)
            {
                totalTons += hc.grainLevel * 0.08f;
                totalReward += Mathf.RoundToInt(hc.grainLevel * 22f);
                hc.grainLevel = 0f;
            }

            // Baseline weighbridge scale fee if driving onto scale empty with Truck/Tractor
            if (totalReward <= 0 && (vc is TruckController || vc is TractorController))
            {
                totalReward = 250;
                totalTons = vc is TruckController ? 8.2f : 4.1f;
            }

            if (totalReward > 0)
            {
                _cooldowns[vc] = Time.time + 8f;
                CurrencyManager.EnsureExists().AddCoins(totalReward, $"{stationName} ({totalTons:F1}t)");
            }
            return totalReward;
        }
    }

    /// <summary>
    /// Farm Crop Depot trigger near WheatField/Garage that refills trailers & trucks with fresh sugarcane/grain.
    /// </summary>
    public class HVW_FarmLoadingZone : MonoBehaviour
    {
        private readonly Dictionary<VehicleController, float> _cooldowns = new Dictionary<VehicleController, float>();

        private void Awake()
        {
            var col = GetComponent<BoxCollider>() ?? gameObject.AddComponent<BoxCollider>();
            col.isTrigger = true;
            col.size = new Vector3(8.5f, 3.5f, 8.5f);
            col.center = new Vector3(0f, 1.4f, 0f);
        }

        private void OnTriggerStay(Collider other)
        {
            var vc = other.GetComponentInParent<VehicleController>();
            if (vc == null || !vc.isOccupied) return;
            if (_cooldowns.TryGetValue(vc, out float nextAllowed) && Time.time < nextAllowed) return;

            bool loadedAny = false;
            foreach (var tr in HVW_TowableTrailer.GetAttachedChain(vc))
            {
                if (tr != null && tr.loadFill < 0.85f)
                {
                    tr.SetTipping(false);
                    tr.AddCargo(1.0f, "Sugarcane");
                    loadedAny = true;
                }
            }

            if (vc is TruckController tk && tk.currentPayload < 5000f)
            {
                tk.StopDumping();
                tk.currentPayload = 6500f;
                loadedAny = true;
            }

            if (loadedAny)
            {
                _cooldowns[vc] = Time.time + 6f;
                CurrencyManager.EnsureExists().OnMoneyEarned?.Invoke(0, "LOADED FARM SUGARCANE -> DRIVE TO SUGAR MILL WEIGHBRIDGE");
            }
        }
    }

    /// <summary>
    /// Stylized 3D seated operator figure inside open-cab vehicles (Tractor, JCB, Excavator, Harvester)
    /// matching real driver presence in 3rd-person view and automatically hidden in 1st-person Cockpit cam.
    /// </summary>
    public class HVW_SeatedDriver : MonoBehaviour
    {
        private GameObject _visualRoot;

        public static HVW_SeatedDriver AttachTo(GameObject vehicleGo, VehicleType type)
        {
            // Only open / clear-glass operator cabs render a visible external driver (enclosed Car/Truck/Harvester stay internal)
            if (vehicleGo == null || type == VehicleType.Car || type == VehicleType.Truck || type == VehicleType.Harvester)
                return null;
            var existing = vehicleGo.GetComponent<HVW_SeatedDriver>();
            if (existing != null) return existing;

            var comp = vehicleGo.AddComponent<HVW_SeatedDriver>();
            comp.BuildDriverMesh(type);
            return comp;
        }

        private void BuildDriverMesh(VehicleType type)
        {
            _visualRoot = new GameObject("SeatedDriverVisual");
            Transform attachParent = transform;
            if (type == VehicleType.Excavator)
            {
                var exc = GetComponent<ExcavatorController>();
                if (exc != null && exc.cabinTransform != null)
                    attachParent = exc.cabinTransform;
            }
            _visualRoot.transform.SetParent(attachParent, false);

            Vector3 seatPos = type switch
            {
                VehicleType.Tractor   => new Vector3(0f, 1.22f, -0.36f),
                VehicleType.JCB       => new Vector3(0f, 0.94f, -0.22f),
                VehicleType.Excavator => attachParent != transform ? new Vector3(-0.32f, 0.50f, -0.20f) : new Vector3(-0.32f, 0.96f, -0.20f),
                _                     => new Vector3(0f, 1.15f, 0f)
            };
            _visualRoot.transform.localPosition = seatPos;

            Shader sh = HVW_VisualSystem.GetSafeShader();
            Material shirtMat = MakeMat(sh, "M_DriverShirt", new Color(0.18f, 0.42f, 0.72f), 0.15f);
            Material skinMat  = MakeMat(sh, "M_DriverSkin",  new Color(0.76f, 0.56f, 0.42f), 0.10f);
            Material capMat   = MakeMat(sh, "M_DriverCap",   new Color(0.86f, 0.22f, 0.14f), 0.22f);
            Material darkMat  = MakeMat(sh, "M_DriverPants", new Color(0.14f, 0.16f, 0.20f), 0.12f);

            Part("Torso", PrimitiveType.Capsule, new Vector3(0f, 0.18f, 0f), new Vector3(0.32f, 0.24f, 0.22f), Quaternion.Euler(8f, 0f, 0f), shirtMat);
            Part("Head",  PrimitiveType.Sphere,  new Vector3(0f, 0.48f, 0.04f), new Vector3(0.22f, 0.24f, 0.22f), Quaternion.identity, skinMat);
            Part("Cap",   PrimitiveType.Cylinder,new Vector3(0f, 0.57f, 0.03f), new Vector3(0.23f, 0.055f, 0.24f), Quaternion.identity, capMat);
            Part("Brim",  PrimitiveType.Cube,    new Vector3(0f, 0.54f, 0.14f), new Vector3(0.18f, 0.02f, 0.13f), Quaternion.identity, capMat);
            Part("ArmL",  PrimitiveType.Capsule, new Vector3(-0.18f, 0.20f, 0.18f), new Vector3(0.09f, 0.20f, 0.09f), Quaternion.Euler(65f, 0f, 12f), shirtMat);
            Part("ArmR",  PrimitiveType.Capsule, new Vector3( 0.18f, 0.20f, 0.18f), new Vector3(0.09f, 0.20f, 0.09f), Quaternion.Euler(65f, 0f, -12f), shirtMat);
            Part("LegL",  PrimitiveType.Capsule, new Vector3(-0.09f, 0.00f, 0.14f), new Vector3(0.11f, 0.18f, 0.11f), Quaternion.Euler(78f, 0f, 0f), darkMat);
            Part("LegR",  PrimitiveType.Capsule, new Vector3( 0.09f, 0.00f, 0.14f), new Vector3(0.11f, 0.18f, 0.11f), Quaternion.Euler(78f, 0f, 0f), darkMat);
        }

        public void SetCabVisible(bool visible)
        {
            if (_visualRoot != null && _visualRoot.activeSelf != visible)
                _visualRoot.SetActive(visible);
        }

        private void Part(string n, PrimitiveType t, Vector3 lp, Vector3 ls, Quaternion lr, Material mat)
        {
            var g = GameObject.CreatePrimitive(t);
            g.name = n;
            g.transform.SetParent(_visualRoot.transform, false);
            g.transform.localPosition = lp;
            g.transform.localRotation = lr;
            g.transform.localScale = ls;
            g.GetComponent<Renderer>().sharedMaterial = mat;
            var col = g.GetComponent<Collider>();
            if (col != null) UnityEngine.Object.DestroyImmediate(col);
        }

        private static Material MakeMat(Shader sh, string n, Color c, float smooth)
        {
            var m = new Material(sh) { name = n };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            return m;
        }
    }

    /// <summary>
    /// Builds the video-inspired world landmarks cleanly around existing roads & spawns:
    /// - TRACTOR GARAGE Shed + Cobble Apron + Plough + 3 Towable Trailers
    /// - SUGAR MILL & WEIGHBRIDGE Compound + Smoking Stacks + Striped Barrier Walls + Blue Steel Scale
    /// - Rural Overhead Utility Poles & Hanging Powerlines along the highway
    /// </summary>
    public static class HVW_VideoWorldBuilder
    {
        public static void BuildAll(Transform propsRoot)
        {
            if (propsRoot == null) return;
            Shader safeShader = HVW_VisualSystem.GetSafeShader();
            var metalNor = Resources.Load<Texture2D>("PBR/PBR_BrushedMetal_Nor");
            var concreteTex = Resources.Load<Texture2D>("Terrain/gravel_diff_1k");

            Material redWallMat   = Mat(safeShader, "M_GarageRed", new Color(0.72f, 0.14f, 0.12f), 0.25f, 0.45f, metalNor);
            Material blueSteelMat = Mat(safeShader, "M_WeighbridgeBlue", new Color(0.14f, 0.36f, 0.68f), 0.65f, 0.62f, metalNor);
            Material tinRoofMat   = Mat(safeShader, "M_MillTinRoof", new Color(0.66f, 0.68f, 0.72f), 0.75f, 0.52f, metalNor);
            Material steelDarkMat = Mat(safeShader, "M_MillSteelDark", new Color(0.20f, 0.22f, 0.25f), 0.70f, 0.48f, metalNor);
            Material concreteMat  = Mat(safeShader, "M_ApronConcrete", new Color(0.62f, 0.60f, 0.56f), 0.05f, 0.22f, null, concreteTex, new Vector2(4f, 4f));
            Material stripeWallMat = CreateStripedBarrierMaterial(safeShader);
            Material brickMat     = Mat(safeShader, "M_MillBrick", new Color(0.58f, 0.26f, 0.18f), 0.05f, 0.18f, null, Resources.Load<Texture2D>("Terrain/dirt_diff_1k"), new Vector2(6f, 2f));

            // 1. TRACTOR GARAGE Shed (East side at x=27.5, z=2.5, opening onto tractor yard & clear of JCB at z=28)
            BuildTractorGarage(propsRoot, GroundPos(27.5f, 0f, 2.5f), redWallMat, tinRoofMat, steelDarkMat, concreteMat, safeShader);

            // 2. SUGAR MILL & DRIVE-ON WEIGHBRIDGE (West side: Scale at (-18,0,-26), Mill Hall at (-40,0,-34))
            BuildSugarMillAndWeighbridge(propsRoot, blueSteelMat, tinRoofMat, steelDarkMat, concreteMat, brickMat, stripeWallMat, safeShader);

            // 3. FARM CROP LOADER ZONE (beside Tractor & WheatField edge at (13.2, 0, -21))
            BuildFarmLoaderZone(propsRoot, concreteMat, redWallMat, safeShader);

            // 4. TOWABLE TRAILERS (2 chainable Sugarcane trailers beside/behind Tractor + 1 Freight trailer behind Truck)
            var t1 = SpawnTrailer(propsRoot, "Trailer_Sugarcane_01", GroundPos(20.0f, 0.52f, -3.8f), Quaternion.Euler(0f, 180f, 0f),
                new Color(0.92f, 0.72f, 0.10f), new Color(0.75f, 0.18f, 0.12f), 0.90f, "Sugarcane", safeShader);
            SpawnTrailer(propsRoot, "Trailer_Sugarcane_02", GroundPos(15.6f, 0.52f, -10.0f), Quaternion.Euler(0f, 180f, 0f),
                new Color(0.90f, 0.50f, 0.08f), new Color(0.18f, 0.54f, 0.20f), 0.85f, "Sugarcane", safeShader);
            SpawnTrailer(propsRoot, "Trailer_Freight_03", GroundPos(-18.0f, 0.52f, 4.5f), Quaternion.Euler(0f, 0f, 0f),
                new Color(0.16f, 0.42f, 0.74f), new Color(0.88f, 0.76f, 0.18f), 0.95f, "Harvested Crop", safeShader);
            SpawnPloughNearTractor(propsRoot, GroundPos(24.8f, 0.36f, -10.0f), safeShader);

            // 5. RURAL OVERHEAD UTILITY POLES & POWERLINES along NS Highway
            BuildUtilityPowerlines(propsRoot, safeShader);

            if (t1 != null)
                Debug.Log("[HVW_VideoWorldBuilder] Built Tractor Garage, Sugar Mill Weighbridge, 3 Towable Trailers, Utility Powerlines & Furrows.");
        }

        private static Vector3 GroundPos(float x, float yOffset, float z)
        {
            float baseY = Terrain.activeTerrain != null
                ? Terrain.activeTerrain.SampleHeight(new Vector3(x, 0f, z)) + Terrain.activeTerrain.transform.position.y
                : 0f;
            return new Vector3(x, baseY + yOffset, z);
        }

        private static void BuildTractorGarage(Transform parent, Vector3 pos, Material wallMat, Material roofMat, Material trimMat, Material floorMat, Shader safeShader)
        {
            var root = new GameObject("Landmark_TractorGarage");
            root.transform.SetParent(parent, false);
            root.transform.position = pos;

            // Concrete cobble apron
            Box(root.transform, "Garage_Apron", new Vector3(0f, 0.03f, -4f), new Vector3(12.5f, 0.08f, 16f), floorMat, keepCollider: true);
            // Side walls + back wall (open to South toward Tractor_Agri)
            Box(root.transform, "Garage_WallBack", new Vector3(0f, 2.4f, 4.2f), new Vector3(10.8f, 4.8f, 0.35f), wallMat, keepCollider: true);
            Box(root.transform, "Garage_WallEast", new Vector3(5.2f, 2.4f, 0f), new Vector3(0.35f, 4.8f, 8.6f), wallMat, keepCollider: true);
            Box(root.transform, "Garage_WallWest", new Vector3(-5.2f, 2.4f, 0f), new Vector3(0.35f, 4.8f, 8.6f), wallMat, keepCollider: true);
            Box(root.transform, "Garage_Roof", new Vector3(0f, 5.0f, 0f), new Vector3(11.6f, 0.38f, 9.4f), roofMat, keepCollider: true);

            // Overhead TRACTOR GARAGE Signboard facing South (-Z, toward Tractor yard)
            var signMat = CreateSignMaterial(safeShader, "SIGN_TRACTOR_GARAGE", "TRACTOR GARAGE", new Color(0.10f, 0.36f, 0.16f), new Color(1f, 0.90f, 0.25f));
            Box(root.transform, "Garage_Signboard", new Vector3(0f, 5.55f, -4.55f), new Vector3(8.2f, 1.35f, 0.22f), trimMat, keepCollider: false);
            var signFace = GameObject.CreatePrimitive(PrimitiveType.Quad);
            signFace.name = "Garage_SignText";
            signFace.transform.SetParent(root.transform, false);
            signFace.transform.localPosition = new Vector3(0f, 5.55f, -4.68f);
            signFace.transform.localRotation = Quaternion.identity;
            signFace.transform.localScale = new Vector3(7.9f, 1.15f, 1f);
            signFace.GetComponent<Renderer>().sharedMaterial = signMat;
            UnityEngine.Object.DestroyImmediate(signFace.GetComponent<Collider>());
        }

        private static void BuildSugarMillAndWeighbridge(Transform parent, Material blueMat, Material roofMat, Material darkMat, Material concMat, Material brickMat, Material stripeMat, Shader safeShader)
        {
            // Drive-On Steel Weighbridge Platform at (-18, ground, -26)
            var wbRoot = new GameObject("SugarMill_Weighbridge");
            wbRoot.transform.SetParent(parent, false);
            wbRoot.transform.position = GroundPos(-18f, 0f, -26f);

            // Steel platform deck (drivable collider) + beveled entry/exit ramps
            Box(wbRoot.transform, "Weighbridge_Deck", new Vector3(0f, 0.16f, 0f), new Vector3(5.6f, 0.32f, 12.5f), blueMat, keepCollider: true);
            Box(wbRoot.transform, "Weighbridge_RailL", new Vector3(-2.65f, 0.42f, 0f), new Vector3(0.24f, 0.45f, 12.5f), darkMat, keepCollider: false);
            Box(wbRoot.transform, "Weighbridge_RailR", new Vector3( 2.65f, 0.42f, 0f), new Vector3(0.24f, 0.45f, 12.5f), darkMat, keepCollider: false);

            var rampN = GameObject.CreatePrimitive(PrimitiveType.Cube);
            rampN.name = "Weighbridge_RampN";
            rampN.transform.SetParent(wbRoot.transform, false);
            rampN.transform.localPosition = new Vector3(0f, 0.06f, 7.65f);
            rampN.transform.localRotation = Quaternion.Euler(7f, 0f, 0f);
            rampN.transform.localScale = new Vector3(5.6f, 0.24f, 3.2f);
            rampN.GetComponent<Renderer>().sharedMaterial = darkMat;

            var rampS = GameObject.CreatePrimitive(PrimitiveType.Cube);
            rampS.name = "Weighbridge_RampS";
            rampS.transform.SetParent(wbRoot.transform, false);
            rampS.transform.localPosition = new Vector3(0f, 0.06f, -7.65f);
            rampS.transform.localRotation = Quaternion.Euler(-7f, 0f, 0f);
            rampS.transform.localScale = new Vector3(5.6f, 0.24f, 3.2f);
            rampS.GetComponent<Renderer>().sharedMaterial = darkMat;

            // Scale Booth + Sign beside platform
            Box(wbRoot.transform, "Weighbridge_Booth", new Vector3(-4.8f, 1.45f, 0f), new Vector3(2.8f, 2.9f, 3.6f), brickMat, keepCollider: true);
            Box(wbRoot.transform, "Weighbridge_BoothRoof", new Vector3(-4.8f, 3.05f, 0f), new Vector3(3.3f, 0.3f, 4.1f), roofMat, keepCollider: false);
            var scaleSignMat = CreateSignMaterial(safeShader, "SIGN_WEIGHBRIDGE", "WEIGHBRIDGE", new Color(0.08f, 0.16f, 0.34f), new Color(0.35f, 1f, 0.55f));
            var scaleQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            scaleQuad.name = "Weighbridge_Display";
            scaleQuad.transform.SetParent(wbRoot.transform, false);
            scaleQuad.transform.localPosition = new Vector3(-3.38f, 2.25f, 0f);
            scaleQuad.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
            scaleQuad.transform.localScale = new Vector3(2.8f, 0.85f, 1f);
            scaleQuad.GetComponent<Renderer>().sharedMaterial = scaleSignMat;
            UnityEngine.Object.DestroyImmediate(scaleQuad.GetComponent<Collider>());

            // Active Trigger Zone on Deck
            var trigGo = new GameObject("Weighbridge_Trigger");
            trigGo.transform.SetParent(wbRoot.transform, false);
            trigGo.transform.localPosition = Vector3.zero;
            trigGo.AddComponent<HVW_WeighbridgeZone>();

            // Sugar Mill Factory Compound behind Weighbridge at (-40, ground, -34)
            var millRoot = new GameObject("Landmark_SugarMill");
            millRoot.transform.SetParent(parent, false);
            millRoot.transform.position = GroundPos(-40f, 0f, -34f);

            Box(millRoot.transform, "Mill_Courtyard", new Vector3(8f, 0.02f, 4f), new Vector3(32f, 0.06f, 36f), concMat, keepCollider: true);
            Box(millRoot.transform, "Mill_MainHall", new Vector3(0f, 4.5f, 0f), new Vector3(14f, 9f, 22f), roofMat, keepCollider: true);
            Box(millRoot.transform, "Mill_LowerBrick", new Vector3(0f, 1.8f, 0f), new Vector3(14.2f, 3.6f, 22.2f), brickMat, keepCollider: false);
            Box(millRoot.transform, "Mill_SignBacking", new Vector3(7.2f, 7.2f, 0f), new Vector3(0.3f, 1.8f, 11.5f), darkMat, keepCollider: false);

            var millSignMat = CreateSignMaterial(safeShader, "SIGN_SUGAR_MILL", "SUGAR MILL", new Color(0.55f, 0.14f, 0.10f), Color.white);
            var millQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            millQuad.name = "Mill_SignText";
            millQuad.transform.SetParent(millRoot.transform, false);
            millQuad.transform.localPosition = new Vector3(7.37f, 7.2f, 0f);
            millQuad.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
            millQuad.transform.localScale = new Vector3(11.0f, 1.55f, 1f);
            millQuad.GetComponent<Renderer>().sharedMaterial = millSignMat;
            UnityEngine.Object.DestroyImmediate(millQuad.GetComponent<Collider>());

            // Twin tall smokestacks + steam plumes
            for (int i = 0; i < 2; i++)
            {
                var stack = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                stack.name = $"Mill_Smokestack_{i}";
                stack.transform.SetParent(millRoot.transform, false);
                stack.transform.localPosition = new Vector3(-3.5f, 10.5f, -5.5f + i * 11f);
                stack.transform.localScale = new Vector3(1.8f, 6.5f, 1.8f);
                stack.GetComponent<Renderer>().sharedMaterial = brickMat;

                var steamGo = new GameObject($"Mill_Steam_{i}");
                steamGo.transform.SetParent(stack.transform, false);
                steamGo.transform.localPosition = new Vector3(0f, 1.05f, 0f);
                var ps = steamGo.AddComponent<ParticleSystem>();
                var main = ps.main;
                main.startLifetime = 2.8f;
                main.startSpeed = 1.6f;
                main.startSize = new ParticleSystem.MinMaxCurve(0.65f, 1.35f);
                main.startColor = new Color(0.86f, 0.88f, 0.90f, 0.40f);
                main.gravityModifier = -0.05f;
                main.maxParticles = 24;
                var em = ps.emission;
                em.rateOverTime = 4.5f;
                var sh = ps.shape;
                sh.shapeType = ParticleSystemShapeType.Cone;
                sh.angle = 12f;
                sh.radius = 0.25f;
                var sol = ps.sizeOverLifetime;
                sol.enabled = true;
                sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                    new Keyframe(0f, 0.50f), new Keyframe(0.6f, 1.15f), new Keyframe(1f, 1.60f)));
                var colLife = ps.colorOverLifetime;
                colLife.enabled = true;
                var grad = new Gradient();
                grad.SetKeys(
                    new[] { new GradientColorKey(new Color(0.86f, 0.88f, 0.90f), 0f), new GradientColorKey(new Color(0.94f, 0.95f, 0.96f), 1f) },
                    new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.45f, 0.25f), new GradientAlphaKey(0f, 1f) });
                colLife.color = grad;
                var mr = steamGo.GetComponent<ParticleSystemRenderer>();
                mr.sharedMaterial = HVW_VehicleLights.CreateSoftSmokeParticleMaterial("M_MillSteam_Soft", new Color(0.88f, 0.90f, 0.92f, 0.45f));
            }

            // Striped Factory Compound Perimeter Barriers (leaving N & S weighbridge gates wide open)
            Box(millRoot.transform, "Mill_BarrierW", new Vector3(-9.5f, 0.75f, 0f), new Vector3(0.5f, 1.5f, 36f), stripeMat, keepCollider: true);
            Box(millRoot.transform, "Mill_BarrierS", new Vector3(7f, 0.75f, -15f), new Vector3(30f, 1.5f, 0.5f), stripeMat, keepCollider: true);
        }

        private static void BuildFarmLoaderZone(Transform parent, Material concMat, Material redMat, Shader safeShader)
        {
            var go = new GameObject("Farm_CropLoaderDepot");
            go.transform.SetParent(parent, false);
            go.transform.position = GroundPos(13.2f, 0f, -21f);

            Box(go.transform, "Loader_Pad", Vector3.up * 0.03f, new Vector3(7.5f, 0.06f, 7.5f), concMat, keepCollider: false);
            Box(go.transform, "Loader_Hopper", new Vector3(3.2f, 2.2f, 0f), new Vector3(2.4f, 4.4f, 3.2f), redMat, keepCollider: true);
            var trig = new GameObject("Loader_Trigger");
            trig.transform.SetParent(go.transform, false);
            trig.AddComponent<HVW_FarmLoadingZone>();
        }

        private static HVW_TowableTrailer SpawnTrailer(Transform parent, string name, Vector3 pos, Quaternion rot, Color tubColor, Color chassisColor, float fill, string cargo, Shader safeShader)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.position = pos;
            root.transform.rotation = rot;

            var rb = root.AddComponent<Rigidbody>();
            rb.mass = 2200f;
            var box = root.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, 1.25f, -0.1f);
            box.size = new Vector3(2.15f, 1.15f, 4.2f);

            var tubMat     = Mat(safeShader, $"M_{name}_Tub", tubColor, 0.35f, 0.55f);
            var chassisMat = Mat(safeShader, $"M_{name}_Chassis", chassisColor, 0.55f, 0.48f);
            var steelMat   = Mat(safeShader, $"M_{name}_Steel", new Color(0.24f, 0.26f, 0.29f), 0.72f, 0.55f);
            var tireMat    = Mat(safeShader, $"M_{name}_Tire", new Color(0.11f, 0.11f, 0.12f), 0.04f, 0.22f);
            var caneMat    = Mat(safeShader, $"M_{name}_Cargo", new Color(0.45f, 0.58f, 0.20f), 0.02f, 0.18f);

            // Chassis & Drawbar Tongue
            Box(root.transform, "Frame_RailL", new Vector3(-0.62f, 0.62f, 0.15f), new Vector3(0.14f, 0.18f, 4.3f), chassisMat, false);
            Box(root.transform, "Frame_RailR", new Vector3( 0.62f, 0.62f, 0.15f), new Vector3(0.14f, 0.18f, 4.3f), chassisMat, false);
            Box(root.transform, "Drawbar_L", new Vector3(-0.28f, 0.65f, 2.25f), new Vector3(0.10f, 0.12f, 1.35f), steelMat, false, Quaternion.Euler(0f, 20f, 0f));
            Box(root.transform, "Drawbar_R", new Vector3( 0.28f, 0.65f, 2.25f), new Vector3(0.10f, 0.12f, 1.35f), steelMat, false, Quaternion.Euler(0f, -20f, 0f));
            Box(root.transform, "RearBumper", new Vector3(0f, 0.58f, -2.28f), new Vector3(2.1f, 0.24f, 0.14f), steelMat, false);

            var frontHitch = new GameObject("FrontHitch");
            frontHitch.transform.SetParent(root.transform, false);
            frontHitch.transform.localPosition = new Vector3(0f, 0.68f, 2.82f);

            var rearHitch = new GameObject("RearHitch");
            rearHitch.transform.SetParent(root.transform, false);
            rearHitch.transform.localPosition = new Vector3(0f, 0.68f, -2.42f);

            // Tipping Cargo Bed Pivot
            var bedPivot = new GameObject("BedPivot");
            bedPivot.transform.SetParent(root.transform, false);
            bedPivot.transform.localPosition = new Vector3(0f, 0.78f, -1.75f);

            var bedBody = new GameObject("BedBody");
            bedBody.transform.SetParent(bedPivot.transform, false);
            bedBody.transform.localPosition = new Vector3(0f, 0f, 1.75f);

            Box(bedBody.transform, "BedFloor", new Vector3(0f, 0.08f, 0f), new Vector3(2.16f, 0.14f, 4.05f), tubMat, false);
            Box(bedBody.transform, "BedSideL", new Vector3(-1.02f, 0.64f, 0f), new Vector3(0.12f, 1.12f, 4.05f), tubMat, false);
            Box(bedBody.transform, "BedSideR", new Vector3( 1.02f, 0.64f, 0f), new Vector3(0.12f, 1.12f, 4.05f), tubMat, false);
            Box(bedBody.transform, "BedFront", new Vector3(0f, 0.64f, 1.96f), new Vector3(2.16f, 1.12f, 0.12f), tubMat, false);

            var tgPivot = new GameObject("TailgatePivot");
            tgPivot.transform.SetParent(bedBody.transform, false);
            tgPivot.transform.localPosition = new Vector3(0f, 1.12f, -1.96f);
            Box(tgPivot.transform, "Tailgate", new Vector3(0f, -0.52f, 0f), new Vector3(2.04f, 1.02f, 0.10f), chassisMat, false);

            var cargoBox = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cargoBox.name = "CargoMound";
            cargoBox.transform.SetParent(bedBody.transform, false);
            cargoBox.GetComponent<Renderer>().sharedMaterial = caneMat;
            UnityEngine.Object.DestroyImmediate(cargoBox.GetComponent<Collider>());

            // 4 WheelColliders + Tires (tandem agricultural axles)
            var wcs = new WheelCollider[4];
            var wms = new Transform[4];
            Vector3[] wPos =
            {
                new Vector3(-1.05f, 0.44f,  0.48f), new Vector3(1.05f, 0.44f,  0.48f),
                new Vector3(-1.05f, 0.44f, -0.82f), new Vector3(1.05f, 0.44f, -0.82f)
            };
            for (int i = 0; i < 4; i++)
            {
                var wGo = new GameObject($"TrailerWC_{i}");
                wGo.transform.SetParent(root.transform, false);
                wGo.transform.localPosition = wPos[i];
                var wc = wGo.AddComponent<WheelCollider>();
                wc.radius = 0.42f;
                wc.mass = 65f;
                wc.suspensionDistance = 0.22f;
                wc.suspensionSpring = new JointSpring { spring = 45000f, damper = 4500f, targetPosition = 0.5f };
                wcs[i] = wc;

                var mGo = new GameObject($"TrailerWheelMesh_{i}");
                mGo.transform.SetParent(root.transform, false);
                mGo.transform.localPosition = wPos[i];
                var cyl = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                cyl.transform.SetParent(mGo.transform, false);
                cyl.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                cyl.transform.localScale = new Vector3(0.84f, 0.19f, 0.84f);
                cyl.GetComponent<Renderer>().sharedMaterial = tireMat;
                UnityEngine.Object.DestroyImmediate(cyl.GetComponent<Collider>());
                wms[i] = mGo.transform;
            }

            var comp = root.AddComponent<HVW_TowableTrailer>();
            comp.trailerName = name;
            comp.cargoType = cargo;
            comp.loadFill = fill;
            comp.frontHitchPoint = frontHitch.transform;
            comp.rearHitchPoint = rearHitch.transform;
            comp.bedPivot = bedPivot.transform;
            comp.tailgatePivot = tgPivot.transform;
            comp.cargoVisual = cargoBox.transform;
            comp.wheels = wcs;
            comp.wheelMeshes = wms;
            comp.Register();
            return comp;
        }

        private static void SpawnPloughNearTractor(Transform parent, Vector3 pos, Shader safeShader)
        {
            var go = new GameObject("Implement_DiscPlough");
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var orangeMat = Mat(safeShader, "M_PloughOrange", new Color(0.88f, 0.34f, 0.08f), 0.45f, 0.52f);
            var steelMat  = Mat(safeShader, "M_PloughSteel", new Color(0.32f, 0.34f, 0.38f), 0.85f, 0.72f);

            Box(go.transform, "PloughBeam", new Vector3(0f, 0.35f, 0f), new Vector3(2.4f, 0.16f, 0.22f), orangeMat, true);
            for (int b = -2; b <= 2; b++)
            {
                var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                disc.transform.SetParent(go.transform, false);
                disc.transform.localPosition = new Vector3(b * 0.48f, 0.12f, -0.35f);
                disc.transform.localRotation = Quaternion.Euler(0f, 15f, 78f);
                disc.transform.localScale = new Vector3(0.46f, 0.03f, 0.46f);
                disc.GetComponent<Renderer>().sharedMaterial = steelMat;
                UnityEngine.Object.DestroyImmediate(disc.GetComponent<Collider>());
            }
        }

        private static void BuildUtilityPowerlines(Transform parent, Shader safeShader)
        {
            var polesRoot = new GameObject("UtilityPowerlines");
            polesRoot.transform.SetParent(parent, false);
            var poleMat = Mat(safeShader, "M_UtilityPoleWood", new Color(0.36f, 0.26f, 0.17f), 0.04f, 0.18f);
            var wireMat = Mat(safeShader, "M_PowerWireBlack", new Color(0.06f, 0.06f, 0.07f), 0.1f, 0.2f);
            var insulMat = Mat(safeShader, "M_InsulatorWhite", new Color(0.88f, 0.90f, 0.92f), 0.15f, 0.85f);

            float[] poleZ = { -96f, -64f, -32f, 0f, 32f, 64f, 96f };
            float[] sides = { -10.4f, 10.4f };

            foreach (float px in sides)
            {
                for (int i = 0; i < poleZ.Length; i++)
                {
                    float pz = poleZ[i];
                    float gY = GroundPos(px, 0f, pz).y;
                    var p = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    p.name = $"UtilityPole_{(px > 0 ? "E" : "W")}_{i}";
                    p.transform.SetParent(polesRoot.transform, false);
                    p.transform.position = new Vector3(px, gY + 4.7f, pz);
                    p.transform.localScale = new Vector3(0.24f, 4.7f, 0.24f);
                    p.GetComponent<Renderer>().sharedMaterial = poleMat;

                    Box(polesRoot.transform, $"CrossArm_{px:F0}_{i}", new Vector3(px, gY + 8.95f, pz), new Vector3(2.2f, 0.14f, 0.14f), poleMat, false);
                    for (int w = -1; w <= 1; w++)
                    {
                        Box(polesRoot.transform, $"Insulator_{w}", new Vector3(px + w * 0.85f, gY + 9.10f, pz), new Vector3(0.10f, 0.18f, 0.10f), insulMat, false);
                    }

                    // Span 3 overhead power wires cleanly to next pole
                    if (i < poleZ.Length - 1)
                    {
                        float nextZ = poleZ[i + 1];
                        float nextGY = GroundPos(px, 0f, nextZ).y;
                        for (int w = -1; w <= 1; w++)
                        {
                            float wx = px + w * 0.85f;
                            var lrGo = new GameObject($"Wire_{w}_{i}");
                            lrGo.transform.SetParent(polesRoot.transform, false);
                            var lr = lrGo.AddComponent<LineRenderer>();
                            lr.useWorldSpace = true;
                            lr.sharedMaterial = wireMat;
                            lr.startWidth = 0.04f;
                            lr.endWidth = 0.04f;
                            lr.positionCount = 7;
                            for (int s = 0; s < 7; s++)
                            {
                                float t = s / 6f;
                                float sag = Mathf.Sin(t * Mathf.PI) * 0.85f;
                                lr.SetPosition(s, new Vector3(wx, Mathf.Lerp(gY, nextGY, t) + 9.15f - sag, Mathf.Lerp(pz, nextZ, t)));
                            }
                        }
                    }
                }
            }
        }

        private static GameObject Box(Transform parent, string name, Vector3 pos, Vector3 scale, Material mat, bool keepCollider, Quaternion? rot = null)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.name = name;
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            if (rot.HasValue) g.transform.localRotation = rot.Value;
            g.transform.localScale = scale;
            g.GetComponent<Renderer>().sharedMaterial = mat;
            if (!keepCollider)
            {
                var c = g.GetComponent<Collider>();
                if (c != null) UnityEngine.Object.DestroyImmediate(c);
            }
            return g;
        }

        private static Material Mat(Shader sh, string name, Color col, float met, float smooth, Texture2D nor = null, Texture2D diff = null, Vector2? tile = null)
        {
            var m = new Material(sh) { name = name };
            if (diff != null && m.HasProperty("_BaseMap"))
            {
                m.SetTexture("_BaseMap", diff);
                if (tile.HasValue) m.SetTextureScale("_BaseMap", tile.Value);
            }
            if (nor != null && m.HasProperty("_BumpMap"))
            {
                m.SetTexture("_BumpMap", nor);
                if (tile.HasValue) m.SetTextureScale("_BumpMap", tile.Value);
                m.EnableKeyword("_NORMALMAP");
            }
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
            if (m.HasProperty("_Color")) m.SetColor("_Color", col);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", met);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            return m;
        }

        private static Material CreateStripedBarrierMaterial(Shader sh)
        {
            const int w = 128, h = 64;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat };
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                bool whiteStripe = ((x + y) / 24) % 2 == 0;
                tex.SetPixel(x, y, whiteStripe ? new Color(0.92f, 0.92f, 0.92f) : new Color(0.14f, 0.14f, 0.16f));
            }
            tex.Apply();
            var m = new Material(sh) { name = "M_StripedBarrier" };
            if (m.HasProperty("_BaseMap")) { m.SetTexture("_BaseMap", tex); m.SetTextureScale("_BaseMap", new Vector2(8f, 1f)); }
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.25f);
            return m;
        }

        private static Material CreateSignMaterial(Shader sh, string name, string text, Color bgCol, Color fgCol)
        {
            // Sharp bitmap 5x7 dot-matrix banner texture so signs look crisp on both PC & Android
            const int w = 512, h = 128;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                bool border = x < 8 || x > w - 8 || y < 8 || y > h - 8;
                tex.SetPixel(x, y, border ? fgCol : bgCol);
            }

            DrawBitmapText(tex, text, w, h, fgCol);
            tex.Apply();
            var m = new Material(sh) { name = name };
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.35f);
            if (m.HasProperty("_EmissionMap")) m.SetTexture("_EmissionMap", tex);
            if (m.HasProperty("_EmissionColor"))
            {
                m.SetColor("_EmissionColor", Color.white * 0.28f);
                m.EnableKeyword("_EMISSION");
            }
            return m;
        }

        private static void DrawBitmapText(Texture2D tex, string msg, int w, int h, Color fg)
        {
            if (string.IsNullOrEmpty(msg)) return;
            msg = msg.ToUpperInvariant();
            int charCount = msg.Length;
            int pxScale = Mathf.Max(4, Mathf.Min((w - 48) / Mathf.Max(1, charCount * 6), (h - 32) / 7));
            int totalW = charCount * 6 * pxScale;
            int startX = (w - totalW) / 2;
            int startY = (h - 7 * pxScale) / 2;

            for (int ci = 0; ci < charCount; ci++)
            {
                string[] rows = Glyph5x7(msg[ci]);
                int cx = startX + ci * 6 * pxScale;
                for (int r = 0; r < 7; r++)
                {
                    int pyBase = startY + (6 - r) * pxScale;
                    for (int c = 0; c < 5; c++)
                    {
                        if (rows[r][c] != '#') continue;
                        for (int dy = 0; dy < pxScale; dy++)
                        for (int dx = 0; dx < pxScale; dx++)
                            tex.SetPixel(Mathf.Clamp(cx + c * pxScale + dx, 0, w - 1), Mathf.Clamp(pyBase + dy, 0, h - 1), fg);
                    }
                }
            }
        }

        private static string[] Glyph5x7(char ch) => ch switch
        {
            'A' => new[] { " ### ", "#   #", "#   #", "#####", "#   #", "#   #", "#   #" },
            'B' => new[] { "#### ", "#   #", "#   #", "#### ", "#   #", "#   #", "#### " },
            'C' => new[] { " ####", "#    ", "#    ", "#    ", "#    ", "#    ", " ####" },
            'D' => new[] { "#### ", "#   #", "#   #", "#   #", "#   #", "#   #", "#### " },
            'E' => new[] { "#####", "#    ", "#    ", "#### ", "#    ", "#    ", "#####" },
            'G' => new[] { " ####", "#    ", "#    ", "# ###", "#   #", "#   #", " ####" },
            'H' => new[] { "#   #", "#   #", "#   #", "#####", "#   #", "#   #", "#   #" },
            'I' => new[] { "#####", "  #  ", "  #  ", "  #  ", "  #  ", "  #  ", "#####" },
            'L' => new[] { "#    ", "#    ", "#    ", "#    ", "#    ", "#    ", "#####" },
            'M' => new[] { "#   #", "## ##", "# # #", "#   #", "#   #", "#   #", "#   #" },
            'O' => new[] { " ### ", "#   #", "#   #", "#   #", "#   #", "#   #", " ### " },
            'R' => new[] { "#### ", "#   #", "#   #", "#### ", "# #  ", "#  # ", "#   #" },
            'S' => new[] { " ####", "#    ", "#    ", " ### ", "    #", "    #", "#### " },
            'T' => new[] { "#####", "  #  ", "  #  ", "  #  ", "  #  ", "  #  ", "  #  " },
            'U' => new[] { "#   #", "#   #", "#   #", "#   #", "#   #", "#   #", " ### " },
            'W' => new[] { "#   #", "#   #", "#   #", "# # #", "# # #", "## ##", "#   #" },
            _   => new[] { "     ", "     ", "     ", "     ", "     ", "     ", "     " },
        };
    }
}
