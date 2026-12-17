using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using HeavyVehiclesWorld.Vehicles;
using HeavyVehiclesWorld.Systems;

namespace HeavyVehiclesWorld.Editor
{
    /// <summary>
    /// Batch-mode physics & UI verification suite for steering, ACC, STOP, and Front/Neutral/Rear gear controls.
    /// Does not modify or save any project scene/assets.
    /// </summary>
    public static class HVW_ControlsVerification
    {
        [MenuItem("HeavyVehiclesWorld/Verify - Controls & Gear Physics")]
        public static void RunAllChecks()
        {
            Debug.Log("[ControlsVerify] ===== Starting Controls & Gear Verification =====");

            var prevSimMode = Physics.simulationMode;
            var failures = new List<string>();
            Scene testScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            try
            {
                Physics.simulationMode = SimulationMode.Script;

                // 1. Verify UI Sprites & Controls HUD
                VerifyControlsHUD(failures);

                // 2. Verify Physics on all 6 vehicles
                VerifyWheeledVehicle<CarController>("Car", false, failures, (go, wcs) =>
                {
                    var c = go.GetComponent<CarController>();
                    c.frontLeft = wcs[0]; c.frontRight = wcs[1];
                    c.rearLeft = wcs[2];  c.rearRight = wcs[3];
                    c.wheelColliders = wcs;
                }, v => v.frontLeft);

                VerifyWheeledVehicle<TruckController>("Truck", false, failures, (go, wcs) =>
                {
                    var c = go.GetComponent<TruckController>();
                    c.frontLeft = wcs[0]; c.frontRight = wcs[1];
                    c.rearLeft = wcs[2];  c.rearRight = wcs[3];
                    c.wheelColliders = wcs;
                }, v => v.frontLeft);

                VerifyWheeledVehicle<TractorController>("Tractor", false, failures, (go, wcs) =>
                {
                    var c = go.GetComponent<TractorController>();
                    c.frontLeft = wcs[0]; c.frontRight = wcs[1];
                    c.rearLeft = wcs[2];  c.rearRight = wcs[3];
                    c.wheelColliders = wcs;
                }, v => v.frontLeft);

                VerifyWheeledVehicle<JCBController>("JCB", false, failures, (go, wcs) =>
                {
                    var c = go.GetComponent<JCBController>();
                    c.wheelFL = wcs[0]; c.wheelFR = wcs[1];
                    c.wheelRL = wcs[2]; c.wheelRR = wcs[3];
                    c.wheelColliders = wcs;
                }, v => v.wheelFL);

                VerifyWheeledVehicle<HarvesterController>("Harvester", true, failures, (go, wcs) =>
                {
                    var c = go.GetComponent<HarvesterController>();
                    c.wheelFL = wcs[0]; c.wheelFR = wcs[1];
                    c.wheelRL = wcs[2]; c.wheelRR = wcs[3];
                    c.wheelColliders = wcs;
                }, v => v.wheelFL);

                VerifyExcavator(failures);

                // 3. Verify only the active selected vehicle runs (unoccupied vehicles must NOT move in parallel)
                VerifyExclusiveActiveVehicle(failures);

                // 4. Verify Video Gameplay Parity (Trailers, Double-Tow, Weighbridge Money, High/Low Range, Garage/Mill/Powerlines/Furrows)
                VerifyVideoGameplaySystems(failures);
            }
            catch (Exception ex)
            {
                failures.Add($"Unhandled exception: {ex}");
            }
            finally
            {
                InputManagerProxy.MobileThrottle = 0f;
                InputManagerProxy.MobileBrake = 0f;
                InputManagerProxy.MobileSteer = 0f;
                InputManagerProxy.MobileHandBrake = 0f;
                Physics.simulationMode = prevSimMode;
            }

            if (failures.Count > 0)
            {
                foreach (var f in failures)
                    Debug.LogError($"[ControlsVerify] FAIL: {f}");
                throw new Exception($"[ControlsVerify] {failures.Count} check(s) failed!");
            }

            Debug.Log("[ControlsVerify] ===== ALL CONTROLS, STEERING, ACC/STOP & F/N/R GEAR CHECKS PASSED (6/6 vehicles + UI) =====");
        }

        private static void VerifyControlsHUD(List<string> failures)
        {
            var swSpr = HVW_ControlArt.GetSteeringWheelSprite();
            var accSpr = HVW_ControlArt.GetAccelPedalSprite();
            var brkSpr = HVW_ControlArt.GetBrakePedalSprite();
            var gearSpr = HVW_ControlArt.GetGearPanelSprite();
            var pillSpr = HVW_ControlArt.GetPillSprite();
            var lcdSpr = HVW_ControlArt.GetDigitalLcdSprite();

            if (swSpr == null || accSpr == null || brkSpr == null || gearSpr == null || pillSpr == null || lcdSpr == null)
            {
                failures.Add("One or more HVW_ControlArt sprites returned null.");
                return;
            }

            CurrencyManager.EnsureExists();
            var host = new GameObject("TestWorldInitHost");
            var wi = host.AddComponent<HVW_WorldInitializer>();
            var buildUi = typeof(HVW_WorldInitializer).GetMethod("BuildMobileUI", BindingFlags.Instance | BindingFlags.NonPublic);
            if (buildUi == null)
            {
                failures.Add("BuildMobileUI method not found via reflection.");
                UnityEngine.Object.DestroyImmediate(host);
                return;
            }
            buildUi.Invoke(wi, null);

            // Ensure Canvas evaluates full 1920x1080 layout in batch EditMode before overlap measurement
            var canvas = FindInactiveOrActive("HVW_MobileCanvas")?.GetComponent<Canvas>();
            if (canvas != null)
            {
                var crt = canvas.GetComponent<RectTransform>();
                crt.sizeDelta = new Vector2(1920f, 1080f);
                Canvas.ForceUpdateCanvases();
            }

            string[] requiredNames =
            {
                "Ctrl_SteeringWheel", "Btn_SteerLeft", "Btn_SteerRight",
                "Btn_Gas", "Btn_Brake", "Panel_GearShifter",
                "Btn_GearFront", "Btn_GearNeutral", "Btn_GearRear",
                "Btn_Handbrake", "Btn_RangeToggle", "Slider_HandThrottle",
                "HUD_DigitalLCD", "HUD_MoneyPill", "Btn_QuickCam",
                "Btn_LightsToggle", "Btn_Horn", "Btn_TrailerHitch", "Panel_HydraulicSliders"
            };

            foreach (var n in requiredNames)
            {
                var found = FindInactiveOrActive(n);
                if (found == null)
                    failures.Add($"HUD element missing: {n}");
            }

            // Check no HUD control rects overlap inside each screen corner zone (evaluated against 1920x1080 reference layout)
            CheckNoOverlapGroup(failures, new[] { "Btn_Gas", "Btn_Brake", "Panel_GearShifter", "Btn_Handbrake", "Btn_RangeToggle", "Btn_VehicleAction", "Btn_VehicleAction2" });
            CheckNoOverlapGroup(failures, new[] { "Ctrl_SteeringWheel", "Btn_SteerLeft", "Btn_SteerRight", "Slider_HandThrottle", "Panel_HydraulicSliders" });
            CheckNoOverlapGroup(failures, new[] { "Btn_Select_Car", "Btn_Select_Harvester", "HUD_MoneyPill", "Btn_QuickCam", "Btn_LightsToggle", "Btn_Horn", "HUD_Dashboard", "HUD_DigitalLCD", "Btn_PhotoCam", "Btn_Settings", "Btn_CamView", "Btn_ResetVeh" });

            // Check steering wheel rotation helper
            var swGo = GameObject.Find("Ctrl_SteeringWheel");
            var swCtrl = swGo != null ? swGo.GetComponent<HVW_SteeringWheelControl>() : null;
            if (swCtrl == null)
            {
                failures.Add("Ctrl_SteeringWheel missing HVW_SteeringWheelControl component.");
            }
            else
            {
                swCtrl.SetVisualSteer(0.5f);
                float zAngle = Mathf.DeltaAngle(0f, swGo.transform.localEulerAngles.z);
                if (zAngle > -100f)
                    failures.Add($"Steering wheel visual rotation expected < -100deg for +0.5 steer, got {zAngle:F1}");
            }

            // Verify Gear HUD switching
            var dummyCarGo = new GameObject("DummyGearTestCar");
            var dummyCar = dummyCarGo.AddComponent<CarController>();
            wi.SelectVehicle(dummyCar);
            wi.SetActiveGear(GearState.Neutral);
            if (dummyCar.currentGear != GearState.Neutral)
                failures.Add("SetActiveGear(Neutral) did not update ActiveVehicle.currentGear.");
            wi.SetActiveGear(GearState.Reverse);
            if (dummyCar.currentGear != GearState.Reverse)
                failures.Add("SetActiveGear(Reverse) did not update ActiveVehicle.currentGear.");
            wi.SetActiveGear(GearState.Drive);
            if (dummyCar.currentGear != GearState.Drive)
                failures.Add("SetActiveGear(Drive) did not update ActiveVehicle.currentGear.");

            var txtGear = GameObject.Find("Txt_Gear")?.GetComponent<Text>();
            if (txtGear == null || !txtGear.text.Contains("FRONT"))
                failures.Add($"Txt_Gear text unexpected in Drive: '{txtGear?.text}'");

            var canvasGo = GameObject.Find("HVW_MobileCanvas");
            if (canvasGo != null) UnityEngine.Object.DestroyImmediate(canvasGo);
            UnityEngine.Object.DestroyImmediate(dummyCarGo);
            UnityEngine.Object.DestroyImmediate(host);
            Debug.Log("[ControlsVerify] UI HUD sprite/layout/gear checks complete.");
        }

        private static GameObject CreateTestGround()
        {
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.name = "TestGround";
            ground.transform.position = new Vector3(0f, -0.5f, 0f);
            ground.transform.localScale = new Vector3(300f, 1f, 300f);
            return ground;
        }

        private static WheelCollider[] CreateWheelRig(Transform parent)
        {
            Vector3[] offsets =
            {
                new Vector3(-0.95f, 0.55f,  1.45f),
                new Vector3( 0.95f, 0.55f,  1.45f),
                new Vector3(-0.95f, 0.55f, -1.45f),
                new Vector3( 0.95f, 0.55f, -1.45f)
            };

            var wcs = new WheelCollider[4];
            for (int i = 0; i < 4; i++)
            {
                var wGo = new GameObject($"W_{i}");
                wGo.transform.SetParent(parent, false);
                wGo.transform.localPosition = offsets[i];
                var wc = wGo.AddComponent<WheelCollider>();
                wc.radius = 0.45f;
                wc.suspensionDistance = 0.25f;
                wc.mass = 35f;
                var spring = wc.suspensionSpring;
                spring.spring = 35000f;
                spring.damper = 4500f;
                spring.targetPosition = 0.5f;
                wc.suspensionSpring = spring;
                wcs[i] = wc;
            }
            return wcs;
        }

        private static void InvokeStart(MonoBehaviour mb)
        {
            var startMethod = mb.GetType().GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            startMethod?.Invoke(mb, null);
        }

        private static void VerifyWheeledVehicle<T>(
            string label, bool requiresOccupied, List<string> failures,
            Action<GameObject, WheelCollider[]> wireWheels,
            Func<T, WheelCollider> getSteerWheel) where T : VehicleController
        {
            var ground = CreateTestGround();
            var root = new GameObject($"Test_{label}");
            root.transform.position = new Vector3(0f, 0.2f, 0f);
            var body = root.AddComponent<BoxCollider>();
            body.center = new Vector3(0f, 0.9f, 0f);
            body.size = new Vector3(2.0f, 1.0f, 3.6f);

            var ctrl = root.AddComponent<T>();
            ctrl.engineRunning = true;
            ctrl.isOccupied = true;

            var wcs = CreateWheelRig(root.transform);
            wireWheels(root, wcs);
            InvokeStart(ctrl);
            ctrl.engineRunning = true;
            ctrl.isOccupied = true;
            if (ctrl.rb != null)
            {
                ctrl.rb.useGravity = true;
                ctrl.rb.isKinematic = false;
                ctrl.rb.centerOfMass = new Vector3(0f, -0.35f, 0f);
            }

            // Settle onto ground
            InputManagerProxy.MobileThrottle = 0f;
            InputManagerProxy.MobileBrake = 0f;
            InputManagerProxy.MobileSteer = 0f;
            for (int s = 0; s < 25; s++)
            {
                ctrl.ApplyDriving();
                ctrl.ApplySteering();
                Physics.Simulate(0.02f);
            }

            // A: FRONT (Drive) + ACC -> must accelerate forward (+forward)
            ctrl.SetGear(GearState.Drive);
            InputManagerProxy.MobileThrottle = 1f;
            InputManagerProxy.MobileBrake = 0f;
            for (int s = 0; s < 40; s++)
            {
                ctrl.ApplyDriving();
                ctrl.ApplySteering();
                Physics.Simulate(0.02f);
            }
            float fwdVel = Vector3.Dot(ctrl.rb.linearVelocity, ctrl.transform.forward);
            if (fwdVel <= 0.4f)
                failures.Add($"{label}: FRONT + ACC failed to drive forward (fwdVel={fwdVel:F2} m/s).");

            // B: STOP while in FRONT -> must brake & NEVER auto-shift to Reverse
            InputManagerProxy.MobileThrottle = 0f;
            InputManagerProxy.MobileBrake = 1f;
            for (int s = 0; s < 60; s++)
            {
                ctrl.ApplyDriving();
                Physics.Simulate(0.02f);
            }
            float afterBrakeVel = ctrl.rb.linearVelocity.magnitude;
            if (ctrl.currentGear != GearState.Drive)
                failures.Add($"{label}: STOP button incorrectly auto-shifted gear to {ctrl.currentGear}!");
            if (afterBrakeVel > fwdVel * 0.45f && afterBrakeVel > 0.4f)
                failures.Add($"{label}: STOP failed to decelerate (before={fwdVel:F2}, after={afterBrakeVel:F2}).");

            // C: NEUTRAL + ACC -> must apply ZERO motorTorque & stay stopped
            ctrl.rb.linearVelocity = Vector3.zero;
            ctrl.rb.angularVelocity = Vector3.zero;
            ctrl.SetGear(GearState.Neutral);
            InputManagerProxy.MobileThrottle = 1f;
            InputManagerProxy.MobileBrake = 0f;
            for (int s = 0; s < 30; s++)
            {
                ctrl.ApplyDriving();
                Physics.Simulate(0.02f);
            }
            foreach (var wc in wcs)
            {
                if (Mathf.Abs(wc.motorTorque) > 0.1f)
                    failures.Add($"{label}: NEUTRAL still had motorTorque={wc.motorTorque:F1}!");
            }
            if (ctrl.rb.linearVelocity.magnitude > 0.15f)
                failures.Add($"{label}: NEUTRAL moved when pressing ACC (speed={ctrl.rb.linearVelocity.magnitude:F2} m/s).");

            // D: REAR (Reverse) + ACC -> must drive backward (-forward)
            ctrl.rb.linearVelocity = Vector3.zero;
            ctrl.rb.angularVelocity = Vector3.zero;
            ctrl.SetGear(GearState.Reverse);
            InputManagerProxy.MobileThrottle = 1f;
            InputManagerProxy.MobileBrake = 0f;
            for (int s = 0; s < 40; s++)
            {
                ctrl.ApplyDriving();
                Physics.Simulate(0.02f);
            }
            float revVel = Vector3.Dot(ctrl.rb.linearVelocity, ctrl.transform.forward);
            if (revVel >= -0.4f)
                failures.Add($"{label}: REAR + ACC failed to accelerate backward (dot={revVel:F2} m/s).");

            // E: Proportional Steering check (half right + full left)
            ctrl.rb.linearVelocity = Vector3.zero;
            ctrl.SetGear(GearState.Drive);
            InputManagerProxy.MobileThrottle = 0f;
            InputManagerProxy.MobileBrake = 0f;
            InputManagerProxy.MobileSteer = 0.35f;
            for (int s = 0; s < 40; s++)
            {
                ctrl.ApplySteering();
                Physics.Simulate(0.02f);
            }
            var swc = getSteerWheel(ctrl);
            float rightPartial = swc.steerAngle;
            if (rightPartial < 2f || rightPartial > 22f)
                failures.Add($"{label}: +0.35 steer angle should be proportional (2..22°), got {rightPartial:F2}°.");

            InputManagerProxy.MobileSteer = -1.0f;
            for (int s = 0; s < 50; s++)
            {
                ctrl.ApplySteering();
                Physics.Simulate(0.02f);
            }
            float leftFull = swc.steerAngle;
            if (leftFull > -10f)
                failures.Add($"{label}: -1.0 steer angle expected < -10°, got {leftFull:F2}°.");

            Debug.Log($"[ControlsVerify] {label}: fwd={fwdVel:F2}m/s, braked={afterBrakeVel:F2}m/s, rev={revVel:F2}m/s, steer(+0.35)={rightPartial:F1}°, steer(-1)={leftFull:F1}° -> OK");

            UnityEngine.Object.DestroyImmediate(root);
            UnityEngine.Object.DestroyImmediate(ground);
        }

        private static void VerifyExcavator(List<string> failures)
        {
            var ground = CreateTestGround();
            var root = new GameObject("Test_Excavator");
            root.transform.position = new Vector3(0f, 0.2f, 0f);
            var body = root.AddComponent<BoxCollider>();
            body.center = new Vector3(0f, 0.9f, 0f);
            body.size = new Vector3(2.2f, 1.0f, 3.6f);

            var exc = root.AddComponent<ExcavatorController>();
            exc.engineRunning = true;
            exc.isOccupied = true;

            var wcs = CreateWheelRig(root.transform);
            exc.leftTrackWheels = new[] { wcs[0], wcs[2] };
            exc.rightTrackWheels = new[] { wcs[1], wcs[3] };
            exc.wheelColliders = wcs;
            InvokeStart(exc);
            exc.engineRunning = true;
            exc.isOccupied = true;

            for (int s = 0; s < 20; s++) Physics.Simulate(0.02f);

            // A: Drive + ACC
            exc.SetGear(GearState.Drive);
            InputManagerProxy.MobileThrottle = 1f;
            InputManagerProxy.MobileBrake = 0f;
            InputManagerProxy.MobileSteer = 0f;
            for (int s = 0; s < 40; s++)
            {
                exc.ReadTrackInput();
                exc.ApplyTrackTorques();
                Physics.Simulate(0.02f);
            }
            float fwdVel = Vector3.Dot(exc.rb.linearVelocity, exc.transform.forward);
            if (fwdVel <= 0.3f)
                failures.Add($"Excavator: FRONT + ACC failed (fwdVel={fwdVel:F2}).");

            // B: STOP
            InputManagerProxy.MobileThrottle = 0f;
            InputManagerProxy.MobileBrake = 1f;
            for (int s = 0; s < 50; s++)
            {
                exc.ReadTrackInput();
                exc.ApplyTrackTorques();
                Physics.Simulate(0.02f);
            }
            if (exc.currentGear != GearState.Drive)
                failures.Add("Excavator: STOP changed gear!");
            if (exc.rb.linearVelocity.magnitude > 0.4f)
                failures.Add($"Excavator: STOP failed to stop tracks ({exc.rb.linearVelocity.magnitude:F2} m/s).");

            // C: Neutral + ACC
            exc.rb.linearVelocity = Vector3.zero;
            exc.SetGear(GearState.Neutral);
            InputManagerProxy.MobileThrottle = 1f;
            InputManagerProxy.MobileBrake = 0f;
            for (int s = 0; s < 25; s++)
            {
                exc.ReadTrackInput();
                exc.ApplyTrackTorques();
                Physics.Simulate(0.02f);
            }
            if (Mathf.Abs(wcs[0].motorTorque) > 0.1f || Mathf.Abs(wcs[1].motorTorque) > 0.1f)
                failures.Add("Excavator: Neutral still applied track motorTorque!");

            // D: Reverse + ACC
            exc.rb.linearVelocity = Vector3.zero;
            exc.SetGear(GearState.Reverse);
            InputManagerProxy.MobileThrottle = 1f;
            InputManagerProxy.MobileBrake = 0f;
            for (int s = 0; s < 40; s++)
            {
                exc.ReadTrackInput();
                exc.ApplyTrackTorques();
                Physics.Simulate(0.02f);
            }
            float revVel = Vector3.Dot(exc.rb.linearVelocity, exc.transform.forward);
            if (revVel >= -0.3f)
                failures.Add($"Excavator: REAR + ACC failed (revVel={revVel:F2}).");

            // E: Track counter-rotation steer
            exc.SetGear(GearState.Drive);
            InputManagerProxy.MobileThrottle = 0f;
            InputManagerProxy.MobileSteer = 1f;
            exc.ReadTrackInput();
            exc.ApplyTrackTorques();
            if (!(exc.leftTrackWheels[0].motorTorque > 0f && exc.rightTrackWheels[0].motorTorque < 0f))
                failures.Add($"Excavator: counter-rotation steer wrong (L={exc.leftTrackWheels[0].motorTorque}, R={exc.rightTrackWheels[0].motorTorque}).");

            Debug.Log($"[ControlsVerify] Excavator: fwd={fwdVel:F2}m/s, rev={revVel:F2}m/s, spinL={exc.leftTrackWheels[0].motorTorque:F0}, spinR={exc.rightTrackWheels[0].motorTorque:F0} -> OK");

            UnityEngine.Object.DestroyImmediate(root);
            UnityEngine.Object.DestroyImmediate(ground);
        }

        private static void VerifyExclusiveActiveVehicle(List<string> failures)
        {
            var ground = CreateTestGround();
            var vehicles = new List<VehicleController>();
            var roots = new List<GameObject>();

            VehicleController SpawnPair<TV>(string name, float xPos, Action<TV, WheelCollider[]> wire) where TV : VehicleController
            {
                var r = new GameObject($"Iso_{name}");
                r.transform.position = new Vector3(xPos, 0.2f, 0f);
                var box = r.AddComponent<BoxCollider>();
                box.center = new Vector3(0f, 0.9f, 0f);
                box.size = new Vector3(2.0f, 1.0f, 3.6f);
                var ctrl = r.AddComponent<TV>();
                var wcs = CreateWheelRig(r.transform);
                ctrl.wheelColliders = wcs;
                wire(ctrl, wcs);
                InvokeStart(ctrl);
                ctrl.SetGear(GearState.Drive);
                roots.Add(r);
                vehicles.Add(ctrl);
                return ctrl;
            }

            var activeCar = SpawnPair<CarController>("Car", 0f, (c, w) => { c.frontLeft = w[0]; c.frontRight = w[1]; c.rearLeft = w[2]; c.rearRight = w[3]; });
            SpawnPair<TruckController>("Truck", 12f, (c, w) => { c.frontLeft = w[0]; c.frontRight = w[1]; c.rearLeft = w[2]; c.rearRight = w[3]; });
            SpawnPair<TractorController>("Tractor", 24f, (c, w) => { c.frontLeft = w[0]; c.frontRight = w[1]; c.rearLeft = w[2]; c.rearRight = w[3]; });
            SpawnPair<JCBController>("JCB", 36f, (c, w) => { c.wheelFL = w[0]; c.wheelFR = w[1]; c.wheelRL = w[2]; c.wheelRR = w[3]; });
            SpawnPair<HarvesterController>("Harvester", 48f, (c, w) => { c.wheelFL = w[0]; c.wheelFR = w[1]; c.wheelRL = w[2]; c.wheelRR = w[3]; });
            SpawnPair<ExcavatorController>("Excavator", 60f, (c, w) => { c.leftTrackWheels = new[] { w[0], w[2] }; c.rightTrackWheels = new[] { w[1], w[3] }; });

            // Mimic SelectVehicle: only Car is occupied & running
            foreach (var v in vehicles)
            {
                bool active = (v == activeCar);
                v.isOccupied = active;
                v.engineRunning = active;
            }

            InputManagerProxy.MobileThrottle = 0f;
            InputManagerProxy.MobileBrake = 0f;
            InputManagerProxy.MobileSteer = 0f;

            // Settle suspension onto ground first so vertical gravity settle does not skew velocity check
            for (int s = 0; s < 30; s++)
                Physics.Simulate(0.02f);

            var startXz = new Dictionary<VehicleController, Vector3>();
            foreach (var v in vehicles)
            {
                v.rb.linearVelocity = Vector3.zero;
                v.rb.angularVelocity = Vector3.zero;
                startXz[v] = new Vector3(v.transform.position.x, 0f, v.transform.position.z);
            }

            InputManagerProxy.MobileThrottle = 1f;
            InputManagerProxy.MobileBrake = 0f;
            InputManagerProxy.MobileSteer = 0.65f;

            for (int s = 0; s < 40; s++)
            {
                foreach (var v in vehicles)
                {
                    var fu = v.GetType().GetMethod("FixedUpdate", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                    fu?.Invoke(v, null);
                }
                Physics.Simulate(0.02f);
            }

            float carHorizSpeed = new Vector3(activeCar.rb.linearVelocity.x, 0f, activeCar.rb.linearVelocity.z).magnitude;
            if (carHorizSpeed < 0.5f)
                failures.Add($"ExclusiveDrive: active Car failed to drive horizontally ({carHorizSpeed:F2} m/s).");

            foreach (var v in vehicles)
            {
                if (v == activeCar) continue;
                float horizSpeed = new Vector3(v.rb.linearVelocity.x, 0f, v.rb.linearVelocity.z).magnitude;
                float xzDelta = Vector3.Distance(new Vector3(v.transform.position.x, 0f, v.transform.position.z), startXz[v]);
                if (horizSpeed > 0.05f || xzDelta > 0.05f)
                    failures.Add($"ExclusiveDrive: inactive {v.GetType().Name} moved horizontally (speed={horizSpeed:F2} m/s, dXZ={xzDelta:F2} m)!");
                foreach (var wc in v.wheelColliders)
                {
                    if (Mathf.Abs(wc.motorTorque) > 0.1f || Mathf.Abs(wc.steerAngle) > 0.1f)
                        failures.Add($"ExclusiveDrive: inactive {v.GetType().Name} had motor={wc.motorTorque:F1}, steer={wc.steerAngle:F1}!");
                }
            }

            Debug.Log($"[ControlsVerify] ExclusiveActiveVehicle: activeCar={carHorizSpeed:F2}m/s, 5 inactive vehicles stationary (0 torque/steer/XZ drift) -> OK");

            foreach (var r in roots) UnityEngine.Object.DestroyImmediate(r);
            UnityEngine.Object.DestroyImmediate(ground);
        }

        private static GameObject FindInactiveOrActive(string name)
        {
            var objs = Resources.FindObjectsOfTypeAll<GameObject>();
            foreach (var o in objs)
            {
                if (o != null && o.name == name && o.scene.IsValid())
                    return o;
            }
            return null;
        }

        private static void CheckNoOverlapGroup(List<string> failures, string[] names)
        {
            var rects = new List<(string name, Rect r)>();
            foreach (var n in names)
            {
                var go = FindInactiveOrActive(n);
                if (go == null) continue;
                var rt = go.GetComponent<RectTransform>();
                if (rt == null) continue;
                Vector2 center = new Vector2(rt.anchorMin.x * 1920f, rt.anchorMin.y * 1080f) + rt.anchoredPosition;
                Vector2 half = rt.sizeDelta * 0.5f;
                rects.Add((n, new Rect(center.x - half.x + 2f, center.y - half.y + 2f,
                    Mathf.Max(0f, rt.sizeDelta.x - 4f),
                    Mathf.Max(0f, rt.sizeDelta.y - 4f))));
            }
            for (int i = 0; i < rects.Count; i++)
            for (int j = i + 1; j < rects.Count; j++)
            {
                if (rects[i].r.Overlaps(rects[j].r))
                    failures.Add($"HUD overlap between {rects[i].name} ({rects[i].r}) and {rects[j].name} ({rects[j].r})!");
            }
        }

        private static void VerifyVideoGameplaySystems(List<string> failures)
        {
            var ground = CreateTestGround();
            var propsRoot = new GameObject("VerifyVideoPropsRoot");
            HVW_VideoWorldBuilder.BuildAll(propsRoot.transform);

            string[] requiredLandmarks =
            {
                "Landmark_TractorGarage", "SugarMill_Weighbridge", "Landmark_SugarMill",
                "UtilityPowerlines", "Trailer_Sugarcane_01", "Trailer_Sugarcane_02", "Trailer_Freight_03"
            };
            foreach (var lm in requiredLandmarks)
            {
                if (GameObject.Find(lm) == null)
                    failures.Add($"Video world landmark missing: {lm}");
            }

            // Verify furrow ridge generation inside CropField
            var cropGo = new GameObject("VerifyCropField");
            var cf = cropGo.AddComponent<CropField>();
            cf.rows = 3; cf.columns = 4;
            cf.SpawnField();
            if (cropGo.transform.Find("CropFurrow_0") == null)
                failures.Add("CropField failed to generate raised CropFurrow_0 soil ridge.");

            // Verify Tractor High/Low range + Double Trailer Hitching + Weighbridge Money Payout
            var tractorGo = new GameObject("VerifyTractor");
            tractorGo.transform.position = new Vector3(20f, 0.4f, -10f);
            tractorGo.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            var box = tractorGo.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, 0.9f, 0f);
            box.size = new Vector3(2.0f, 1.0f, 3.6f);
            var tractor = tractorGo.AddComponent<TractorController>();
            var wcs = CreateWheelRig(tractorGo.transform);
            tractor.frontLeft = wcs[0]; tractor.frontRight = wcs[1];
            tractor.rearLeft = wcs[2]; tractor.rearRight = wcs[3];
            tractor.wheelColliders = wcs;
            tractor.isOccupied = true;
            tractor.engineRunning = true;
            InvokeStart(tractor);
            var driver = HVW_SeatedDriver.AttachTo(tractorGo, VehicleType.Tractor);
            if (driver == null || tractorGo.transform.Find("SeatedDriverVisual") == null)
                failures.Add("HVW_SeatedDriver failed to attach SeatedDriverVisual onto Tractor.");

            tractor.ToggleSpeedRange();
            if (tractor.speedRange != SpeedRange.Low || tractor.RangeLabel != "LOW")
                failures.Add("Tractor ToggleSpeedRange failed to enter LOW range.");
            tractor.ToggleSpeedRange();
            if (tractor.speedRange != SpeedRange.High || tractor.RangeLabel != "HIGH")
                failures.Add("Tractor ToggleSpeedRange failed to return to HIGH range.");

            var t1 = GameObject.Find("Trailer_Sugarcane_01")?.GetComponent<HVW_TowableTrailer>();
            var t2 = GameObject.Find("Trailer_Sugarcane_02")?.GetComponent<HVW_TowableTrailer>();
            if (t1 == null || t2 == null)
            {
                failures.Add("Towable trailers missing HVW_TowableTrailer component.");
            }
            else
            {
                bool ok1 = t1.AttachToVehicle(tractor);
                bool ok2 = t2.AttachToVehicle(tractor);
                var chain = HVW_TowableTrailer.GetAttachedChain(tractor);
                if (!ok1 || !ok2 || chain.Count != 2)
                    failures.Add($"Double trailer hitch failed (ok1={ok1}, ok2={ok2}, chainCount={chain.Count}).");

                var cm = CurrencyManager.EnsureExists();
                int beforeCoins = cm.CurrentCoins;
                var wb = GameObject.Find("Weighbridge_Trigger")?.GetComponent<HVW_WeighbridgeZone>();
                int earned = wb != null ? wb.ProcessDelivery(tractor) : 0;
                if (earned <= 0 || cm.CurrentCoins != beforeCoins + earned)
                    failures.Add($"Sugar Mill Weighbridge payout failed (earned={earned}, before={beforeCoins}, after={cm.CurrentCoins}).");

                t1.DetachAllFromHere();
            }

            Debug.Log("[ControlsVerify] VerifyVideoGameplaySystems (Garage, Mill Weighbridge, Double Trailers, Furrows, Range, Driver) -> OK");

            VerifyJCBAndExcavatorBakedRigs(failures);

            UnityEngine.Object.DestroyImmediate(tractorGo);
            UnityEngine.Object.DestroyImmediate(cropGo);
            UnityEngine.Object.DestroyImmediate(propsRoot);
            UnityEngine.Object.DestroyImmediate(ground);
        }

        private static void VerifyJCBAndExcavatorBakedRigs(List<string> failures)
        {
            var jcbPrefab = Resources.Load<GameObject>("Vehicles/JCB/vehicle_body");
            if (jcbPrefab == null)
            {
                failures.Add("Baked JCB prefab missing at Resources/Vehicles/JCB/vehicle_body.");
            }
            else
            {
                var jcbGo = UnityEngine.Object.Instantiate(jcbPrefab);
                string[] requiredJcb =
                {
                    "JCB_LoaderBoomPivot", "JCB_LoaderBucketPivot", "JCB_RearSideshiftHFrame",
                    "JCB_StabLeft", "JCB_StabRight", "JCB_BackhoeSwingPivot",
                    "JCB_BackhoeBoomPivot", "JCB_BackhoeDipperPivot", "JCB_BackhoeBucketPivot",
                    "JCB_BackhoeBucket"
                };
                foreach (var n in requiredJcb)
                {
                    if (FindInHierarchy(jcbGo.transform, n) == null)
                        failures.Add($"JCB baked rig missing required pivot/part: {n}");
                }
                if (FindInHierarchy(jcbGo.transform, "Rear stabilizer arm 1") != null)
                    failures.Add("JCB baked rig still contains legacy skinny Rear stabilizer arm 1!");
                if (FindInHierarchy(jcbGo.transform, "Rear digging bucket curved finite floor and back") != null)
                    failures.Add("JCB baked rig still contains inverted legacy Rear digging bucket!");
                var jcbB = GetRendererBounds(jcbGo);
                if (jcbB.size.z > 10.5f || jcbB.size.y > 6.0f)
                    failures.Add($"JCB baked rig bounds blown out (floating bucket/part!): size={jcbB.size}");
                UnityEngine.Object.DestroyImmediate(jcbGo);
            }

            var excPrefab = Resources.Load<GameObject>("Vehicles/Excavator/vehicle_body");
            if (excPrefab == null)
            {
                failures.Add("Baked Excavator prefab missing at Resources/Vehicles/Excavator/vehicle_body.");
            }
            else
            {
                var excGo = UnityEngine.Object.Instantiate(excPrefab);
                string[] requiredExc = { "Exc_CabinPivot", "Exc_BoomPivot", "Exc_StickPivot", "Exc_BucketPivot", "Exc_RockBucket" };
                foreach (var n in requiredExc)
                {
                    if (FindInHierarchy(excGo.transform, n) == null)
                        failures.Add($"Excavator baked rig missing required pivot/part: {n}");
                }
                var shell = FindInHierarchy(excGo.transform, "Exc_RockBucket")?.Find("Bucket_CurvedShell");
                var mf = shell != null ? shell.GetComponent<MeshFilter>() : null;
                if (mf == null || mf.sharedMesh == null || mf.sharedMesh.vertexCount < 40)
                    failures.Add("Excavator curved rock bucket shell mesh missing or invalid!");
                if (FindInHierarchy(excGo.transform, "Excavator bucket curved floor segment") != null)
                    failures.Add("Excavator baked rig still contains shallow pancake Excavator bucket!");
                var excB = GetRendererBounds(excGo);
                if (excB.size.z > 4.5f || excB.size.y > 4.0f)
                    failures.Add($"Excavator baked rig bounds blown out (floating bucket/part!): size={excB.size}");
                UnityEngine.Object.DestroyImmediate(excGo);
            }
            Debug.Log("[ControlsVerify] VerifyJCBAndExcavatorBakedRigs -> OK");
        }

        private static Bounds GetRendererBounds(GameObject go)
        {
            var rends = go.GetComponentsInChildren<Renderer>(true);
            if (rends.Length == 0) return new Bounds();
            Bounds b = rends[0].bounds;
            for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
            return b;
        }

        private static Transform FindInHierarchy(Transform root, string exactName)
        {
            if (root == null) return null;
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == exactName) return t;
            return null;
        }
    }
}
