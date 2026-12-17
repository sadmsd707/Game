using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEngine.Rendering;
using HeavyVehiclesWorld.Vehicles;

namespace HeavyVehiclesWorld.Editor
{
    /// <summary>
    /// Surgical post-bake rig & geometry builder for JCB Backhoe Loader and Tracked Excavator.
    /// Fixes inverted/pancake buckets, replaces splayed thin matchstick JCB stabilizer struts with
    /// heavy vertical hydraulic JCB 3DX sideshift outrigger jack-legs, adds curved multi-rib steel
    /// rock/trench buckets with forged teeth + H-links + exposed chrome cylinders, and organizes
    /// meshes under real articulated pivot transforms bound by HVW_ModelLoader.
    /// </summary>
    public static class HVW_HeavyMachineryRigBuilder
    {
        public static void PrepareBeforeBounds(Transform modelRoot, VehicleType vType)
        {
            if (vType == VehicleType.JCB)
            {
                // Remove skinny splayed GLB stabilizer struts & inverted upside-down backhoe bucket
                DestroyMatching(modelRoot,
                    "Rear stabilizer arm",
                    "Stabilizer foot",
                    "Stabilizer hydraulic ram",
                    "Stabilizer root",
                    "Backhoe rear mounting crossframe",
                    "Rear digging bucket",
                    "Rear bucket curl lug",
                    "Backhoe bucket curl cylinder",
                    "Backhoe bucket wrist");
            }
            else if (vType == VehicleType.Excavator)
            {
                // Remove shallow flat pancake bucket & tiny quick coupler so we replace with true deep curved bucket + linkage
                DestroyMatching(modelRoot,
                    "Excavator bucket",
                    "Bucket quick coupler");
            }
        }

        public static void RigAndEnhanceAfterCenter(GameObject bakeRoot, GameObject modelChild, Bounds b, VehicleType vType, string matDir)
        {
            if (vType == VehicleType.JCB)
                BuildRealisticJCB(bakeRoot, modelChild, b, matDir);
            else if (vType == VehicleType.Excavator)
                BuildRealisticExcavator(bakeRoot, modelChild, b, matDir);
        }

        // ─────────────────────────────────────────────────────────────────────
        // 1. REAL JCB 3DX BACKHOE LOADER
        // ─────────────────────────────────────────────────────────────────────
        private static void BuildRealisticJCB(GameObject bakeRoot, GameObject modelChild, Bounds b, string matDir)
        {
            var jcbYellow = CreateMat(matDir, "JCB_DetailYellow", new Color(0.95f, 0.72f, 0.05f), 0.36f, 0.76f, clearcoat: true);
            var darkSteel = CreateMat(matDir, "JCB_WearSteel",    new Color(0.11f, 0.115f, 0.125f), 0.24f, 0.24f);
            var chrome    = CreateMat(matDir, "JCB_ChromeRod",    new Color(0.84f, 0.87f, 0.91f), 0.96f, 0.94f);
            var hoseMat   = CreateMat(matDir, "JCB_HydHose",      new Color(0.07f, 0.07f, 0.08f), 0.05f, 0.25f);
            var ledGlow   = CreateMat(matDir, "JCB_WorkLED",      new Color(0.95f, 0.98f, 1.00f), 0.15f, 0.95f, emissive: new Color(1f, 0.98f, 0.90f) * 1.2f);
            var rubberMat = CreateMat(matDir, "JCB_PadRubber",    new Color(0.09f, 0.09f, 0.10f), 0.04f, 0.22f);

            // Recolor raw silver front loader teeth to forged heavy carbon-black steel
            foreach (var r in modelChild.GetComponentsInChildren<MeshRenderer>(true))
            {
                string nl = r.name.ToLowerInvariant();
                if (nl.Contains("front loader bucket finite tooth") || nl.Contains("bolted cutting edge"))
                    r.sharedMaterial = darkSteel;
            }

            // A. Re-parent Front Loader Arms & Front Bucket into live pivots
            Vector3 loaderShoulder = FindBoundsCenter(bakeRoot, modelChild.transform, "Loader main lift joint");
            if (loaderShoulder == Vector3.zero) loaderShoulder = new Vector3(0f, 1.70f, 0.75f);

            var loaderBoomPivot = MakePivotAtRootPos(bakeRoot, "JCB_LoaderBoomPivot", bakeRoot.transform, loaderShoulder);
            ReparentMatching(modelChild.transform, loaderBoomPivot,
                "Loader swept lift arm",
                "Loader arm transverse crossshaft",
                "Loader lift hydraulic cylinder",
                "Bucket tilt rocker",
                "Central bucket tilt",
                "Loader bucket hinge",
                "Front loader bucket");

            Vector3 loaderWrist = FindBoundsCenter(bakeRoot, loaderBoomPivot, "Loader bucket hinge");
            if (loaderWrist == Vector3.zero) loaderWrist = loaderShoulder + new Vector3(0f, -1.00f, 2.18f);

            var loaderBucketPivot = MakePivotAtRootPos(bakeRoot, "JCB_LoaderBucketPivot", loaderBoomPivot, loaderWrist);
            ReparentMatching(loaderBoomPivot, loaderBucketPivot, "Front loader bucket", "Bucket rear attachment lug", "Central bucket tilt lug");

            // Pose Front Loader cleanly at realistic ground-clear travel carry stance (+11 deg up, bucket curled +14 deg back/up)
            loaderBoomPivot.localRotation = Quaternion.Euler(-11f, 0f, 0f);
            loaderBucketPivot.localRotation = Quaternion.Euler(-14f, 0f, 0f);

            // Add heavy front loader cutting edge gussets & visible spill-guard rail on bucket top
            Bounds fb = GetSubtreeBounds(bakeRoot, loaderBucketPivot);
            if (fb.size.z > 0.2f)
            {
                Vector3 bCenterLocal = RootToLocal(bakeRoot, loaderBucketPivot, fb.center);
                float halfW = fb.extents.x;
                Part(PrimitiveType.Cube, "Loader_SpillGuard", loaderBucketPivot,
                    new Vector3(0f, bCenterLocal.y + fb.extents.y * 0.85f, bCenterLocal.z - fb.extents.z * 0.35f),
                    new Vector3(halfW * 1.96f, 0.14f, 0.08f), Vector3.zero, darkSteel);
                for (int side = -1; side <= 1; side += 2)
                {
                    Part(PrimitiveType.Cube, $"Loader_CheekWear_{side}", loaderBucketPivot,
                        new Vector3(side * (halfW - 0.02f), bCenterLocal.y, bCenterLocal.z),
                        new Vector3(0.06f, fb.size.y * 0.85f, fb.size.z * 0.82f), Vector3.zero, darkSteel);
                }
            }

            // B. Build Heavy JCB 3DX Rear Cast Sideshift H-Frame + Vertical Telescopic Stabilizer Stand ("back stant")
            Bounds mainFrameB = GetBoundsMatching(bakeRoot, modelChild.transform, "Closed backhoe main frame");
            Bounds swingPostB = GetBoundsMatching(bakeRoot, modelChild.transform, "Rear backhoe slew kingpost");
            float rearFrameZ = swingPostB.size.z > 0.1f ? swingPostB.center.z + 0.18f : (mainFrameB.min.z - 0.05f);
            float trackW = 2.08f;

            var hFrame = MakePivotAtRootPos(bakeRoot, "JCB_RearSideshiftHFrame", bakeRoot.transform, new Vector3(0f, 0f, rearFrameZ));
            Part(PrimitiveType.Cube, "HFrame_TopRail", hFrame, new Vector3(0f, 1.44f, 0f), new Vector3(trackW + 0.14f, 0.18f, 0.24f), Vector3.zero, darkSteel);
            Part(PrimitiveType.Cube, "HFrame_BotRail", hFrame, new Vector3(0f, 0.72f, 0f), new Vector3(trackW + 0.14f, 0.18f, 0.24f), Vector3.zero, darkSteel);
            Part(PrimitiveType.Cube, "HFrame_CenterSlideCarriage", hFrame, new Vector3(0f, 1.08f, -0.04f), new Vector3(0.56f, 0.88f, 0.28f), Vector3.zero, darkSteel);
            for (int side = -1; side <= 1; side += 2)
            {
                Part(PrimitiveType.Cylinder, $"HFrame_ClampBolt_{side}", hFrame, new Vector3(side * 0.42f, 1.08f, -0.14f), new Vector3(0.11f, 0.12f, 0.11f), new Vector3(90f, 0f, 0f), chrome);
                Part(PrimitiveType.Cube, $"Stab_OuterHousing_{side}", hFrame, new Vector3(side * (trackW * 0.5f), 1.08f, 0f), new Vector3(0.24f, 0.94f, 0.26f), Vector3.zero, jcbYellow);
                Part(PrimitiveType.Cube, $"Stab_CollarPlate_{side}", hFrame, new Vector3(side * (trackW * 0.5f), 0.62f, 0f), new Vector3(0.27f, 0.06f, 0.29f), Vector3.zero, darkSteel);
            }

            // Left & Right Vertical Telescopic Hydraulic Jack-Legs (retracted UP in driving pose)
            for (int side = -1; side <= 1; side += 2)
            {
                string legName = side < 0 ? "JCB_StabLeft" : "JCB_StabRight";
                float lx = side * (trackW * 0.5f);
                var legPivot = MakePivotLocal(legName, hFrame, new Vector3(lx, 1.08f, 0f));

                Part(PrimitiveType.Cube, "InnerJackLeg", legPivot, new Vector3(0f, -0.34f, 0f), new Vector3(0.16f, 0.66f, 0.17f), Vector3.zero, darkSteel);
                Part(PrimitiveType.Cylinder, "JackRamCylinder", legPivot, new Vector3(0f, 0.12f, -0.10f), new Vector3(0.08f, 0.34f, 0.08f), Vector3.zero, chrome);
                Part(PrimitiveType.Cube, "StabilizerFootHinge", legPivot, new Vector3(0f, -0.66f, 0f), new Vector3(0.22f, 0.08f, 0.22f), Vector3.zero, darkSteel);
                Part(PrimitiveType.Cube, "StabilizerPadSteel", legPivot, new Vector3(0f, -0.71f, 0f), new Vector3(0.36f, 0.06f, 0.44f), Vector3.zero, jcbYellow);
                Part(PrimitiveType.Cube, "StabilizerPadRubber", legPivot, new Vector3(0f, -0.74f, 0f), new Vector3(0.34f, 0.03f, 0.42f), Vector3.zero, rubberMat);
            }

            // C. Re-parent Backhoe Swing -> Boom -> Dipper -> Newly Sculpted REAL JCB Curved Trenching Bucket!
            Vector3 swingPos = swingPostB.size.z > 0.05f ? swingPostB.center : new Vector3(0f, 1.12f, rearFrameZ - 0.14f);
            var bhSwing = MakePivotAtRootPos(bakeRoot, "JCB_BackhoeSwingPivot", bakeRoot.transform, swingPos);
            ReparentMatching(modelChild.transform, bhSwing,
                "Rear backhoe slew kingpost",
                "Backhoe main boom",
                "Backhoe boom",
                "Backhoe dipper",
                "Dipper cylinder",
                "Shaped rear excavator");

            Vector3 boomPin = FindBoundsCenter(bakeRoot, bhSwing, "Backhoe boom lower pivot spindle");
            if (boomPin == Vector3.zero) boomPin = swingPos + new Vector3(0f, 0.12f, -0.10f);
            var bhBoom = MakePivotAtRootPos(bakeRoot, "JCB_BackhoeBoomPivot", bhSwing, boomPin);
            ReparentMatching(bhSwing, bhBoom,
                "Shaped rear excavator main boom",
                "Backhoe main boom lift cylinder rod",
                "Backhoe boom elbow",
                "Backhoe dipper",
                "Dipper cylinder",
                "Shaped rear excavator dipper");

            Vector3 elbowPin = FindBoundsCenter(bakeRoot, bhBoom, "Backhoe boom elbow pivot spindle");
            if (elbowPin == Vector3.zero) elbowPin = boomPin + new Vector3(0f, 1.98f, -0.58f);

            var bhDipper = MakePivotAtRootPos(bakeRoot, "JCB_BackhoeDipperPivot", bhBoom, elbowPin);
            ReparentMatching(bhBoom, bhDipper, "Shaped rear excavator dipper", "Dipper cylinder rod", "Dipper cylinder lower pin");

            // Exact bottom tip of JCB dipper in bakeRoot space
            Bounds dipB = GetBoundsMatching(bakeRoot, bhDipper, "Shaped rear excavator dipper");
            Vector3 wristPos = dipB.size.y > 0.2f
                ? new Vector3(dipB.center.x, dipB.min.y + 0.08f, dipB.min.z + 0.12f)
                : elbowPin + new Vector3(0f, -1.78f, -0.78f);

            var bhBucket = MakePivotAtRootPos(bakeRoot, "JCB_BackhoeBucketPivot", bhDipper, wristPos);

            // Bucket Curl Hydraulic Cylinder + Chrome Piston along back of JCB Dipper
            Vector3 wristLocal = RootToLocal(bakeRoot, bhDipper, wristPos);
            BuildStickBucketHydraulics(bhDipper, wristLocal + new Vector3(0f, 1.05f, 0.12f), wristLocal + new Vector3(0f, 0.14f, -0.10f), jcbYellow, darkSteel, chrome, hoseMat);

            // Build TRUE JCB Curved Trenching Bucket (curved back out rear, open deep mouth & 4 forged teeth curled INWARD/DOWN toward rear axle!)
            BuildSculptedDiggingBucket(
                bhBucket, "JCB_BackhoeBucket", matDir,
                width: 0.62f, bowlRadius: 0.38f, bowlDepth: 0.56f, toothCount: 4,
                shellMat: darkSteel, trimMat: jcbYellow, toothMat: darkSteel, pinMat: chrome,
                restingCurlEuler: new Vector3(-22f, 0f, 0f),
                pointingRear: true);

            // Dig Tip marker local to bucket wrist
            var tip = MakePivotLocal("JCB_BackhoeTip", bhBucket, new Vector3(0f, -0.56f, 0.32f));
            tip.localRotation = Quaternion.identity;

            // Tuck dipper slightly forward/inward cleanly above ground
            bhBoom.localRotation = Quaternion.Euler(0f, 0f, 0f);
            bhDipper.localRotation = Quaternion.Euler(-8f, 0f, 0f);

            // Front hood worklamps
            for (int side = -1; side <= 1; side += 2)
            {
                Part(PrimitiveType.Cube, $"JCB_NoseWorklamp_{side}", bakeRoot.transform,
                    new Vector3(side * 0.42f, 1.56f, 2.28f), new Vector3(0.14f, 0.09f, 0.06f), Vector3.zero, ledGlow);
            }
        }

        // ─────────────────────────────────────────────────────────────────────
        // 2. REAL TRACKED EXCAVATOR (360 Slew + Deep Curved Rock Bucket + Hydraulics)
        // ─────────────────────────────────────────────────────────────────────
        private static void BuildRealisticExcavator(GameObject bakeRoot, GameObject modelChild, Bounds b, string matDir)
        {
            var excYellow = CreateMat(matDir, "Exc_DetailOchre",  new Color(0.92f, 0.62f, 0.06f), 0.36f, 0.78f, clearcoat: true);
            var darkSteel = CreateMat(matDir, "Exc_WearSteel",    new Color(0.06f, 0.065f, 0.075f), 0.22f, 0.18f);
            var chrome    = CreateMat(matDir, "Exc_ChromeRod",    new Color(0.84f, 0.87f, 0.91f), 0.96f, 0.94f);
            var hoseMat   = CreateMat(matDir, "Exc_HydHose",      new Color(0.06f, 0.06f, 0.07f), 0.05f, 0.25f);
            var hazardMat = CreateHazardStripeMat(matDir);

            // A. Split Undercarriage (stationary) vs Upperstructure House+Cab+Arm (Exc_CabinPivot)
            Bounds slewB = GetBoundsMatching(bakeRoot, modelChild.transform, "Slewing bearing");
            Vector3 cabinPivotPos = slewB.size.x > 0.1f ? new Vector3(slewB.center.x, slewB.max.y + 0.02f, slewB.center.z) : new Vector3(0f, 0.72f, 0f);
            var excCabinPivot = MakePivotAtRootPos(bakeRoot, "Exc_CabinPivot", bakeRoot.transform, cabinPivotPos);

            // Reparent EVERY upperstructure / cab / counterweight / boom / dipper node under Exc_CabinPivot, keeping Tracks & Grading Blade on static root!
            var toMoveToCabin = new List<Transform>();
            if (modelChild.transform.childCount == 1)
            {
                var wrapper = modelChild.transform.GetChild(0);
                for (int i = 0; i < wrapper.childCount; i++)
                {
                    var ch = wrapper.GetChild(i);
                    string nl = ch.name.ToLowerInvariant();
                    bool isUndercarriage = nl.Contains("track") || nl.Contains("roadwheel") || nl.Contains("sprocket")
                                        || nl.Contains("grouser") || nl.Contains("grading blade") || nl.Contains("blade lift")
                                        || nl.Contains("slewing bearing") || nl.Contains("idler");
                    if (!isUndercarriage)
                        toMoveToCabin.Add(ch);
                }
            }
            else
            {
                for (int i = 0; i < modelChild.transform.childCount; i++)
                {
                    var ch = modelChild.transform.GetChild(i);
                    string nl = ch.name.ToLowerInvariant();
                    bool isUndercarriage = nl.Contains("track") || nl.Contains("roadwheel") || nl.Contains("sprocket")
                                        || nl.Contains("grouser") || nl.Contains("grading blade") || nl.Contains("blade lift")
                                        || nl.Contains("slewing bearing") || nl.Contains("idler");
                    if (!isUndercarriage)
                        toMoveToCabin.Add(ch);
                }
            }
            foreach (var ch in toMoveToCabin)
                ch.SetParent(excCabinPivot, true);

            // Add twin visible front dozer blade hydraulic lift cylinders on undercarriage
            Bounds bladeB = GetBoundsMatching(bakeRoot, modelChild.transform, "Curved grading blade");
            if (bladeB.size.x > 0.2f)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    Part(PrimitiveType.Cylinder, $"Blade_CylBarrel_{side}", bakeRoot.transform,
                        new Vector3(side * 0.42f, bladeB.center.y + 0.14f, bladeB.max.z - 0.18f),
                        new Vector3(0.08f, 0.20f, 0.08f), new Vector3(52f, 0f, 0f), darkSteel);
                    Part(PrimitiveType.Cylinder, $"Blade_CylRod_{side}", bakeRoot.transform,
                        new Vector3(side * 0.42f, bladeB.center.y + 0.02f, bladeB.max.z - 0.05f),
                        new Vector3(0.045f, 0.16f, 0.045f), new Vector3(52f, 0f, 0f), chrome);
                }
            }

            // B. Build Upperstructure Industrial Details on Exc_CabinPivot (root -> Exc_CabinPivot local)
            Bounds houseB = GetBoundsMatching(bakeRoot, excCabinPivot, "Sculpted cast counterweight");
            if (houseB.size.x > 0.2f)
            {
                Vector3 hCenterLocal = RootToLocal(bakeRoot, excCabinPivot, houseB.center);
                float rearZ = RootToLocal(bakeRoot, excCabinPivot, houseB.min).z;
                float topY  = RootToLocal(bakeRoot, excCabinPivot, houseB.max).y;

                Part(PrimitiveType.Cylinder, "Exc_ExhaustStack", excCabinPivot,
                    new Vector3(0.18f, topY + 0.22f, rearZ + 0.34f), new Vector3(0.085f, 0.26f, 0.085f), new Vector3(-8f, 0f, 0f), darkSteel);
                Part(PrimitiveType.Cylinder, "Exc_ExhaustTip", excCabinPivot,
                    new Vector3(0.18f, topY + 0.46f, rearZ + 0.30f), new Vector3(0.07f, 0.08f, 0.07f), new Vector3(-35f, 0f, 0f), chrome);
                Part(PrimitiveType.Cylinder, "Exc_AirIntakeCap", excCabinPivot,
                    new Vector3(-0.08f, topY + 0.12f, rearZ + 0.42f), new Vector3(0.14f, 0.10f, 0.14f), Vector3.zero, darkSteel);

                Part(PrimitiveType.Cube, "Exc_CounterweightStripe", excCabinPivot,
                    new Vector3(0f, hCenterLocal.y - houseB.extents.y * 0.42f, rearZ - 0.01f),
                    new Vector3(houseB.size.x * 0.88f, 0.11f, 0.04f), Vector3.zero, hazardMat);

                Part(PrimitiveType.Cylinder, "Exc_DeckRailTop", excCabinPivot,
                    new Vector3(houseB.extents.x * 0.92f, topY + 0.22f, hCenterLocal.z),
                    new Vector3(0.032f, houseB.size.z * 0.42f, 0.032f), new Vector3(90f, 0f, 0f), excYellow);
                for (int p = -1; p <= 1; p += 2)
                {
                    Part(PrimitiveType.Cylinder, $"Exc_DeckRailPost_{p}", excCabinPivot,
                        new Vector3(houseB.extents.x * 0.92f, topY + 0.10f, hCenterLocal.z + p * houseB.extents.z * 0.34f),
                        new Vector3(0.032f, 0.12f, 0.032f), Vector3.zero, excYellow);
                }
            }

            // C. Re-parent Boom -> Stick -> Deep Sculpted Bucket + Chrome Hydraulics!
            Bounds boomPinB = GetBoundsMatching(bakeRoot, excCabinPivot, "Boom articulation pin");
            Bounds boomB    = GetBoundsMatching(bakeRoot, excCabinPivot, "Shaped excavator boom");
            Vector3 boomRoot = boomPinB.size.y > 0.02f
                ? boomPinB.center
                : (boomB.size.y > 0.1f ? new Vector3(boomB.center.x, boomB.min.y + 0.16f, boomB.min.z + 0.12f) : new Vector3(0.29f, 1.04f, 0.36f));

            var excBoomPivot = MakePivotAtRootPos(bakeRoot, "Exc_BoomPivot", excCabinPivot, boomRoot);
            ReparentMatching(excCabinPivot, excBoomPivot,
                "Shaped excavator boom",
                "Boom",
                "Dipper actuator",
                "Shaped excavator dipper",
                "Bucket curl");

            Bounds boomAfterB = GetBoundsMatching(bakeRoot, excBoomPivot, "Shaped excavator boom");
            Bounds dipperRawB = GetBoundsMatching(bakeRoot, excBoomPivot, "Shaped excavator dipper");
            Vector3 elbowPos = (boomAfterB.size.y > 0.1f && dipperRawB.size.y > 0.1f)
                ? new Vector3(boomAfterB.center.x, boomAfterB.max.y - 0.14f, boomAfterB.max.z - 0.12f)
                : boomRoot + new Vector3(0f, 1.15f, 0.78f);

            var excStickPivot = MakePivotAtRootPos(bakeRoot, "Exc_StickPivot", excBoomPivot, elbowPos);
            ReparentMatching(excBoomPivot, excStickPivot,
                "Shaped excavator dipper",
                "Bucket curl");

            Bounds stickAfterB = GetBoundsMatching(bakeRoot, excStickPivot, "Shaped excavator dipper");
            Vector3 wristPos = stickAfterB.size.y > 0.1f
                ? new Vector3(stickAfterB.center.x, stickAfterB.min.y + 0.09f, stickAfterB.max.z - 0.10f)
                : elbowPos + new Vector3(0f, -1.52f, 0.45f);

            var excBucketPivot = MakePivotAtRootPos(bakeRoot, "Exc_BucketPivot", excStickPivot, wristPos);

            // Exposed Twin Main Boom Cylinders
            Vector3 boomMidRoot = Vector3.Lerp(boomRoot, elbowPos, 0.56f) + new Vector3(0f, -0.14f, 0.08f);
            for (int side = -1; side <= 1; side += 2)
            {
                BuildCylinderBetween(excCabinPivot, "Exc_MainLiftCyl_" + side,
                    RootToLocal(bakeRoot, excCabinPivot, boomRoot + new Vector3(side * 0.15f, -0.16f, -0.04f)),
                    RootToLocal(bakeRoot, excCabinPivot, boomMidRoot + new Vector3(side * 0.15f, 0f, 0f)),
                    0.048f, darkSteel, chrome);
            }
            // Top Stick Cylinder neatly along Boom back spine into Dipper upper horn (never poking past elbow)
            BuildCylinderBetween(excBoomPivot, "Exc_StickTopCyl",
                RootToLocal(bakeRoot, excBoomPivot, Vector3.Lerp(boomRoot, elbowPos, 0.22f) + new Vector3(0f, 0.24f, -0.10f)),
                RootToLocal(bakeRoot, excBoomPivot, elbowPos + new Vector3(0f, 0.04f, -0.14f)),
                0.042f, darkSteel, chrome);

            // Bucket Curl Hydraulic Cylinder welded flush onto Dipper Stick spine down into H-Link
            Vector3 dipMidTop   = Vector3.Lerp(elbowPos, wristPos, 0.26f) + new Vector3(0f, -0.04f, -0.22f);
            Vector3 dipTopLocal = RootToLocal(bakeRoot, excStickPivot, dipMidTop);
            Vector3 wristLocal  = RootToLocal(bakeRoot, excStickPivot, wristPos);
            BuildStickBucketHydraulics(excStickPivot, dipTopLocal, wristLocal + new Vector3(0f, 0.14f, 0.04f), excYellow, darkSteel, chrome, hoseMat);

            // TRUE Deep Curved Heavy-Duty Excavator Rock Bucket (teeth curled INWARD toward cab/tracks, lifted cleanly off ground!)
            BuildSculptedDiggingBucket(
                excBucketPivot, "Exc_RockBucket", matDir,
                width: 0.66f, bowlRadius: 0.40f, bowlDepth: 0.58f, toothCount: 5,
                shellMat: darkSteel, trimMat: excYellow, toothMat: darkSteel, pinMat: chrome,
                restingCurlEuler: new Vector3(34f, 0f, 0f),
                pointingRear: false);

            var excTip = MakePivotLocal("Exc_BucketTip", excBucketPivot, new Vector3(0f, -0.54f, -0.30f));
            excTip.localRotation = Quaternion.identity;

            // Slight forward poise so boom, stick & curved rock bucket stay cleanly above ground
            excBoomPivot.localRotation = Quaternion.Euler(-8f, 0f, 0f);
            excStickPivot.localRotation = Quaternion.Euler(-6f, 0f, 0f);
        }

        // ─────────────────────────────────────────────────────────────────────
        // 3. PROCEDURAL SCULPTED CURVED DIGGING BUCKET + H-LINKAGE + CYLINDER
        // ─────────────────────────────────────────────────────────────────────
        private static void BuildSculptedDiggingBucket(
            Transform wristPivot, string rootName, string matDir,
            float width, float bowlRadius, float bowlDepth, int toothCount,
            Material shellMat, Material trimMat, Material toothMat, Material pinMat,
            Vector3 restingCurlEuler, bool pointingRear)
        {
            var bucketRoot = MakePivotLocal(rootName, wristPivot, Vector3.zero);
            bucketRoot.localRotation = Quaternion.Euler(restingCurlEuler);

            float dirSign = pointingRear ? -1f : 1f;

            // Top Coupler Mount & Hinge Ears + Pin
            Part(PrimitiveType.Cube, "Coupler_Plate", bucketRoot,
                new Vector3(0f, 0.02f, 0f), new Vector3(width * 0.66f, 0.08f, 0.30f), Vector3.zero, trimMat);
            for (int side = -1; side <= 1; side += 2)
            {
                Part(PrimitiveType.Cube, $"HingeEar_{side}", bucketRoot,
                    new Vector3(side * 0.14f, 0.04f, 0f), new Vector3(0.04f, 0.22f, 0.26f), Vector3.zero, trimMat);
            }
            Part(PrimitiveType.Cylinder, "WristPin", bucketRoot,
                Vector3.zero, new Vector3(0.06f, 0.20f, 0.06f), new Vector3(0f, 0f, 90f), pinMat);

            // True C-Curved Deep Bucket Bowl Mesh (radial curved floor + side cheek walls + spill guard lip)
            Mesh bowlMesh = CreateCurvedBucketMesh($"{rootName}_BowlMesh", width, bowlRadius, bowlDepth, dirSign);
            string meshAssetPath = $"{matDir}/{rootName}_BowlMesh.asset";
            if (AssetDatabase.LoadAssetAtPath<Mesh>(meshAssetPath) != null)
                AssetDatabase.DeleteAsset(meshAssetPath);
            AssetDatabase.CreateAsset(bowlMesh, meshAssetPath);
            Mesh savedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshAssetPath);

            var bowlGo = new GameObject("Bucket_CurvedShell");
            bowlGo.transform.SetParent(bucketRoot, false);
            var mf = bowlGo.AddComponent<MeshFilter>();
            mf.sharedMesh = savedMesh;
            var mr = bowlGo.AddComponent<MeshRenderer>();
            if (shellMat.HasProperty("_Cull")) shellMat.SetFloat("_Cull", 0f);
            mr.sharedMaterial = shellMat;
            mr.shadowCastingMode = ShadowCastingMode.On;
            mr.receiveShadows = true;

            // Left & Right Heavy Side-Cutter Wear Plates + Top Spill Bar
            for (int side = -1; side <= 1; side += 2)
            {
                Part(PrimitiveType.Cube, $"SideCutter_{side}", bucketRoot,
                    new Vector3(side * (width * 0.50f + 0.015f), -bowlDepth * 0.55f, -dirSign * bowlRadius * 0.20f),
                    new Vector3(0.038f, bowlDepth * 0.72f, 0.16f),
                    new Vector3(dirSign * 22f, 0f, 0f), trimMat);
            }

            // Hardened Cutting Lip Edge + Forged Tapered Cone-Wedge Digging Teeth curving toward machine (-dirSign along Z at bottom lip!)
            Vector3 lipPos = new Vector3(0f, -bowlDepth * 0.88f, -dirSign * (bowlRadius * 0.52f));
            Vector3 lipRot = new Vector3(dirSign * 28f, 0f, 0f);
            Part(PrimitiveType.Cube, "Hardened_CuttingEdge", bucketRoot, lipPos, new Vector3(width * 1.03f, 0.055f, 0.14f), lipRot, shellMat);

            for (int t = 0; t < toothCount; t++)
            {
                float tx = (toothCount == 1) ? 0f : Mathf.Lerp(-width * 0.41f, width * 0.41f, (float)t / (toothCount - 1));
                Vector3 toothBase = lipPos + new Vector3(tx, -0.02f, -dirSign * 0.10f);
                Part(PrimitiveType.Cube, $"ToothAdapter_{t}", bucketRoot,
                    toothBase + new Vector3(0f, 0.01f, dirSign * 0.04f), new Vector3(0.075f, 0.065f, 0.11f), lipRot, trimMat);
                Part(PrimitiveType.Cube, $"ForgedTooth_{t}", bucketRoot,
                    toothBase + new Vector3(0f, -0.02f, -dirSign * 0.08f), new Vector3(0.058f, 0.042f, 0.18f),
                    new Vector3(lipRot.x + dirSign * 8f, 0f, 0f), toothMat);
            }

            // H-Link & Tipping Dogbone Link connecting top coupler forward ear up toward dipper curl rod
            Part(PrimitiveType.Cube, "Bucket_HLink_L", bucketRoot,
                new Vector3(-0.11f, 0.18f, dirSign * 0.12f), new Vector3(0.04f, 0.28f, 0.07f), new Vector3(-dirSign * 18f, 0f, 0f), trimMat);
            Part(PrimitiveType.Cube, "Bucket_HLink_R", bucketRoot,
                new Vector3( 0.11f, 0.18f, dirSign * 0.12f), new Vector3(0.04f, 0.28f, 0.07f), new Vector3(-dirSign * 18f, 0f, 0f), trimMat);
        }

        private static Mesh CreateCurvedBucketMesh(string name, float width, float radius, float depth, float dirSign)
        {
            // Sweeps a true thick double-sided U/C-shaped steel bucket profile + closed side cheeks
            var verts = new List<Vector3>();
            var uvs   = new List<Vector2>();
            var tris  = new List<int>();

            float hw = width * 0.5f;
            float wall = 0.042f;
            int segs = 10;

            // Inner + outer C-arc points in (Y, Z) from rear top -> heel curve -> front cutting lip
            var innerPts = new List<Vector2>();
            var outerPts = new List<Vector2>();
            for (int i = 0; i <= segs; i++)
            {
                float u = (float)i / segs; // 0 = top back mount, 0.5 = curved bottom heel, 1 = bottom cutting lip
                float ang = Mathf.Lerp(-0.35f, Mathf.PI * 0.78f, u);
                float cy = -depth * 0.45f;
                float cz = dirSign * radius * 0.15f;

                float y = cy + Mathf.Cos(ang) * (depth * 0.52f);
                float z = cz + dirSign * Mathf.Sin(ang) * radius * 0.95f;
                if (u > 0.65f)
                {
                    // Flatten and curve mouth forward toward cutting teeth (-dirSign)
                    float mu = (u - 0.65f) / 0.35f;
                    z = Mathf.Lerp(z, -dirSign * (radius * 0.54f), mu);
                    y = Mathf.Lerp(y, -depth * 0.88f, mu);
                }

                innerPts.Add(new Vector2(z, y));
                Vector2 dirOut = (new Vector2(z - cz, y - cy)).normalized;
                if (dirOut.sqrMagnitude < 0.01f) dirOut = Vector2.up;
                outerPts.Add(new Vector2(z, y) + dirOut * wall);
            }

            void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int idx = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
                uvs.Add(Vector2.zero); uvs.Add(Vector2.right); uvs.Add(Vector2.one); uvs.Add(Vector2.up);
                tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 2);
                tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 3);
            }

            for (int i = 0; i < segs; i++)
            {
                Vector2 i0 = innerPts[i], i1 = innerPts[i + 1];
                Vector2 o0 = outerPts[i], o1 = outerPts[i + 1];

                // Outer & inner shell across width
                AddQuad(new Vector3(-hw, o0.y, o0.x), new Vector3(hw, o0.y, o0.x), new Vector3(hw, o1.y, o1.x), new Vector3(-hw, o1.y, o1.x));
                AddQuad(new Vector3(hw, i0.y, i0.x), new Vector3(-hw, i0.y, i0.x), new Vector3(-hw, i1.y, i1.x), new Vector3(hw, i1.y, i1.x));

                // Left & right thick curved cheek rims
                AddQuad(new Vector3(-hw, o0.y, o0.x), new Vector3(-hw, o1.y, o1.x), new Vector3(-hw, i1.y, i1.x), new Vector3(-hw, i0.y, i0.x));
                AddQuad(new Vector3( hw, i0.y, i0.x), new Vector3( hw, i1.y, i1.x), new Vector3( hw, o1.y, o1.x), new Vector3( hw, o0.y, o0.x));
            }

            // Solid Left & Right Side Cheek Plates closing the curved bucket ends cleanly
            Vector2 centerYZ = new Vector2(-dirSign * radius * 0.12f, -depth * 0.45f);
            for (int i = 0; i < segs; i++)
            {
                Vector2 p0 = innerPts[i], p1 = innerPts[i + 1];
                // Left exterior + interior cheek
                AddQuad(new Vector3(-hw, centerYZ.y, centerYZ.x), new Vector3(-hw, p0.y, p0.x), new Vector3(-hw, p1.y, p1.x), new Vector3(-hw, centerYZ.y, centerYZ.x));
                AddQuad(new Vector3(-hw + wall, centerYZ.y, centerYZ.x), new Vector3(-hw + wall, p1.y, p1.x), new Vector3(-hw + wall, p0.y, p0.x), new Vector3(-hw + wall, centerYZ.y, centerYZ.x));
                // Right exterior + interior cheek
                AddQuad(new Vector3(hw, centerYZ.y, centerYZ.x), new Vector3(hw, p1.y, p1.x), new Vector3(hw, p0.y, p0.x), new Vector3(hw, centerYZ.y, centerYZ.x));
                AddQuad(new Vector3(hw - wall, centerYZ.y, centerYZ.x), new Vector3(hw - wall, p0.y, p0.x), new Vector3(hw - wall, p1.y, p1.x), new Vector3(hw - wall, centerYZ.y, centerYZ.x));
            }

            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void BuildStickBucketHydraulics(Transform stickPivot, Vector3 topLocal, Vector3 bottomLocal, Material bracketMat, Material barrelMat, Material pistonMat, Material hoseMat)
        {
            Part(PrimitiveType.Cube, "Stick_CylMountEar", stickPivot, topLocal, new Vector3(0.11f, 0.14f, 0.14f), Vector3.zero, bracketMat);
            BuildCylinderBetween(stickPivot, "Bucket_CurlHydCyl", topLocal, bottomLocal, 0.044f, barrelMat, pistonMat);
            // Black rubber hose loop
            Part(PrimitiveType.Cylinder, "Stick_HoseLine", stickPivot,
                Vector3.Lerp(topLocal, bottomLocal, 0.5f) + new Vector3(-0.08f, 0.05f, 0f),
                new Vector3(0.024f, Vector3.Distance(topLocal, bottomLocal) * 0.45f, 0.024f),
                Quaternion.FromToRotation(Vector3.up, (bottomLocal - topLocal).normalized).eulerAngles, hoseMat);
        }

        private static void BuildCylinderBetween(Transform parent, string name, Vector3 a, Vector3 b, float radius, Material barrelMat, Material chromeMat)
        {
            Vector3 diff = b - a;
            float len = diff.magnitude;
            if (len < 0.05f) return;
            Quaternion rot = Quaternion.FromToRotation(Vector3.up, diff.normalized);
            Vector3 midBarrel = Vector3.Lerp(a, b, 0.30f);
            Vector3 midRod    = Vector3.Lerp(a, b, 0.72f);

            Part(PrimitiveType.Cylinder, $"{name}_Barrel", parent, midBarrel, new Vector3(radius * 2f, len * 0.30f, radius * 2f), rot.eulerAngles, barrelMat);
            Part(PrimitiveType.Cylinder, $"{name}_Gland",  parent, Vector3.Lerp(a, b, 0.56f), new Vector3(radius * 2.25f, 0.04f, radius * 2.25f), rot.eulerAngles, barrelMat);
            Part(PrimitiveType.Cylinder, $"{name}_Chrome", parent, midRod,    new Vector3(radius * 1.15f, len * 0.28f, radius * 1.15f), rot.eulerAngles, chromeMat);
        }

        // ─────────────────────────────────────────────────────────────────────
        // HELPERS
        // ─────────────────────────────────────────────────────────────────────
        private static void DestroyMatching(Transform root, params string[] prefixes)
        {
            var victims = new List<GameObject>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t == root) continue;
                string nl = t.name.ToLowerInvariant();
                foreach (var p in prefixes)
                {
                    if (nl.StartsWith(p.ToLowerInvariant()))
                    {
                        victims.Add(t.gameObject);
                        break;
                    }
                }
            }
            foreach (var v in victims)
                if (v != null) Object.DestroyImmediate(v);
        }

        private static void ReparentMatching(Transform searchRoot, Transform targetParent, params string[] prefixes)
        {
            var matches = new List<Transform>();
            foreach (var t in searchRoot.GetComponentsInChildren<Transform>(true))
            {
                if (t == searchRoot || t == targetParent || t.IsChildOf(targetParent)) continue;
                string nl = t.name.ToLowerInvariant();
                foreach (var p in prefixes)
                {
                    if (nl.StartsWith(p.ToLowerInvariant()))
                    {
                        matches.Add(t);
                        break;
                    }
                }
            }
            foreach (var t in matches)
            {
                if (t != null && !t.IsChildOf(targetParent))
                    t.SetParent(targetParent, true);
            }
        }

        private static Bounds GetBoundsMatching(GameObject bakeRoot, Transform searchRoot, params string[] prefixes)
        {
            Bounds combined = new Bounds();
            bool has = false;
            Matrix4x4 inv = bakeRoot.transform.worldToLocalMatrix;
            foreach (var r in searchRoot.GetComponentsInChildren<Renderer>(true))
            {
                string nl = r.name.ToLowerInvariant();
                bool ok = false;
                foreach (var p in prefixes) if (nl.StartsWith(p.ToLowerInvariant())) { ok = true; break; }
                if (!ok) continue;

                Vector3 c = inv.MultiplyPoint3x4(r.bounds.center);
                var lb = new Bounds(c, r.bounds.size);
                if (!has) { combined = lb; has = true; }
                else combined.Encapsulate(lb);
            }
            return combined;
        }

        private static Bounds GetSubtreeBounds(GameObject bakeRoot, Transform subRoot)
        {
            Bounds combined = new Bounds();
            bool has = false;
            Matrix4x4 inv = bakeRoot.transform.worldToLocalMatrix;
            foreach (var r in subRoot.GetComponentsInChildren<Renderer>(true))
            {
                Vector3 c = inv.MultiplyPoint3x4(r.bounds.center);
                var lb = new Bounds(c, r.bounds.size);
                if (!has) { combined = lb; has = true; }
                else combined.Encapsulate(lb);
            }
            return combined;
        }

        private static Vector3 FindBoundsCenter(GameObject bakeRoot, Transform searchRoot, string prefix)
        {
            Bounds b = GetBoundsMatching(bakeRoot, searchRoot, prefix);
            return b.size.sqrMagnitude > 0.0001f ? b.center : Vector3.zero;
        }

        private static Transform MakePivotLocal(string name, Transform parent, Vector3 localPos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.identity;
            return go.transform;
        }

        private static Transform MakePivotAtRootPos(GameObject bakeRoot, string name, Transform parent, Vector3 rootPos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = bakeRoot.transform.TransformPoint(rootPos);
            go.transform.rotation = bakeRoot.transform.rotation;
            return go.transform;
        }

        private static Vector3 RootToLocal(GameObject bakeRoot, Transform targetParent, Vector3 rootPos)
        {
            return targetParent.InverseTransformPoint(bakeRoot.transform.TransformPoint(rootPos));
        }

        private static void Part(PrimitiveType prim, string name, Transform parent, Vector3 pos, Vector3 scale, Vector3 euler, Material mat)
        {
            var g = GameObject.CreatePrimitive(prim);
            g.name = name;
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localRotation = Quaternion.Euler(euler);
            g.transform.localScale = scale;
            var col = g.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);
            var mr = g.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.On;
                mr.receiveShadows = true;
            }
        }

        private static Material CreateMat(string matDir, string name, Color col, float met, float smooth, bool clearcoat = false, Color emissive = default)
        {
            string matPath = $"{matDir}/{name}.mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(matPath) != null)
                AssetDatabase.DeleteAsset(matPath);
            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            var px = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            px.SetPixels(new[] { col, col, col, col });
            px.Apply();
            string texPath = $"{matDir}/{name}_Tex.png";
            System.IO.File.WriteAllBytes(texPath, px.EncodeToPNG());
            AssetDatabase.ImportAsset(texPath, ImportAssetOptions.ForceSynchronousImport);
            var savedTex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            mat.SetTexture("_BaseMap", savedTex);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Metallic", met);
            mat.SetFloat("_Smoothness", smooth);
            if (clearcoat)
            {
                if (mat.HasProperty("_ClearCoat")) mat.SetFloat("_ClearCoat", 1f);
                if (mat.HasProperty("_ClearCoatMask")) mat.SetFloat("_ClearCoatMask", 1f);
                if (mat.HasProperty("_ClearCoatSmoothness")) mat.SetFloat("_ClearCoatSmoothness", 0.92f);
                mat.EnableKeyword("_CLEARCOAT");
            }
            if (emissive.maxColorComponent > 0.01f)
            {
                mat.SetColor("_EmissionColor", emissive);
                mat.EnableKeyword("_EMISSION");
            }
            mat.enableInstancing = true;
            AssetDatabase.CreateAsset(mat, matPath);
            return AssetDatabase.LoadAssetAtPath<Material>(matPath);
        }

        private static Material CreateHazardStripeMat(string matDir)
        {
            const int w = 128, h = 32;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat };
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                bool yellow = ((x + y) / 18) % 2 == 0;
                tex.SetPixel(x, y, yellow ? new Color(0.95f, 0.72f, 0.05f) : new Color(0.09f, 0.09f, 0.10f));
            }
            tex.Apply();
            string texPath = $"{matDir}/Exc_HazardTex.png";
            System.IO.File.WriteAllBytes(texPath, tex.EncodeToPNG());
            AssetDatabase.ImportAsset(texPath, ImportAssetOptions.ForceSynchronousImport);
            var savedTex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);

            string matPath = $"{matDir}/Exc_HazardStripe.mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(matPath) != null) AssetDatabase.DeleteAsset(matPath);
            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Exc_HazardStripe" };
            mat.SetTexture("_BaseMap", savedTex);
            mat.SetTextureScale("_BaseMap", new Vector2(4f, 1f));
            mat.SetFloat("_Smoothness", 0.45f);
            AssetDatabase.CreateAsset(mat, matPath);
            return AssetDatabase.LoadAssetAtPath<Material>(matPath);
        }
    }
}
