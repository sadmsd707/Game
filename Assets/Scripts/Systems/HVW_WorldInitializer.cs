using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using HeavyVehiclesWorld.Vehicles;
using HeavyVehiclesWorld.Controls;

namespace HeavyVehiclesWorld.Systems
{
    /// <summary>
    /// Master runtime world initializer for HeavyVehiclesWorld.
    /// Ensures that even if the scene file was empty, the complete 3D world,
    /// all 6 vehicles, follow camera, and mobile touch UI are generated
    /// immediately upon launch on Android.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public class HVW_WorldInitializer : MonoBehaviour
    {
        public static HVW_WorldInitializer Instance { get; private set; }

        private List<VehicleController> _allVehicles = new List<VehicleController>();
        private VehicleController _activeVehicle;
        public VehicleController ActiveVehicle => _activeVehicle;
        private HVW_DiagnosticsOverlay _diagOverlay;
        private HVW_FollowCamera _followCamera;
        private HVW_PhotoCamera _photoCamera;
        private Canvas _mobileCanvas;
        private Text _speedometerText;
        private Text _gearText;
        private Text _vehicleNameText;
        private GameObject _actionButtonGo;
        private Text _actionButtonLabel;
        private GameObject _actionButtonGo2;
        private Text _actionButtonLabel2;
        private GameObject _settingsModalPanel;
        private Text _gfxQualityStatusText;
        private Text _fpsCapStatusText;

        private HVW_SteeringWheelControl _steeringWheelControl;
        private Image _gearFrontImg;
        private Image _gearNeutralImg;
        private Image _gearRearImg;
        private Text  _gearFrontTxt;
        private Text  _gearNeutralTxt;
        private Text  _gearRearTxt;
        private GearState _lastHudGear = (GearState)(-1);

        // Video HUD & Economy / Trailer / Hydraulics / Range controls
        private Text _moneyText;
        private Text _lcdSpeedRpmText;
        private Text _lcdDirRangeText;
        private Text _lcdSubStatusText;
        private Text _lcdVehicleTitleText;
        private GameObject _toastPanel;
        private Text _toastText;
        private float _toastHideTime;

        private GameObject _rangeButtonGo;
        private Image _rangeButtonImg;
        private Text _rangeButtonLabel;
        private Slider _handThrottleSlider;
        private float _handThrottle;

        private GameObject _trailerHitchBtnGo;
        private Image _trailerHitchBtnImg;
        private Text _trailerHitchBtnLabel;
        private GameObject _trailerTipBtnGo;
        private Text _trailerTipBtnLabel;

        private GameObject _hydSlidersPanel;
        private Slider _hydSlider1;
        private Slider _hydSlider2;
        private Text _hydLabel1;
        private Text _hydLabel2;

        private bool _steerLeftHeld;
        private bool _steerRightHeld;
        private bool _accelHeld;
        private bool _brakeHeld;
        private bool _handbrakeHeld;

        private float _currentSteer = 0f;
        private float _currentThrottle = 0f;
        private float _currentBrake = 0f;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            // Ensure Diagnostics Overlay is active
            _diagOverlay = GetComponent<HVW_DiagnosticsOverlay>();
            if (_diagOverlay == null)
                _diagOverlay = gameObject.AddComponent<HVW_DiagnosticsOverlay>();

            // Initialize Master Visual & PBR System safely (prefer component already on WorldInitializer or in scene)
            var vis = HVW_VisualSystem.Instance ?? GetComponent<HVW_VisualSystem>() ?? FindAnyObjectByType<HVW_VisualSystem>();
            if (vis == null)
            {
                var visGo = GameObject.Find("HVW_VisualSystem");
                if (visGo == null) visGo = new GameObject("HVW_VisualSystem");
                vis = visGo.AddComponent<HVW_VisualSystem>();
            }
            if (vis != null && HVW_VisualSystem.Instance == null)
            {
                vis.ApplyCalibratedLighting();
            }

            // Step 3 — Post-processing (Global Volume: ACES, Bloom, Color Grading, Vignette)
            if (FindAnyObjectByType<HVW_PostProcessing>() == null)
            {
                var ppGo = new GameObject("HVW_PostProcessing");
                ppGo.AddComponent<HVW_PostProcessing>();
            }

            BuildWorldEnvironment();
            SpawnAllVehicles();
            SetupFollowCamera();
            CurrencyManager.EnsureExists();
            BuildMobileUI();

            // Step 1 — activate any real imported models immediately, hiding placeholders cleanly
            var existingLoader = FindAnyObjectByType<HVW_ModelLoader>();
            if (existingLoader == null)
            {
                var loaderGo = new GameObject("HVW_ModelLoader");
                existingLoader = loaderGo.AddComponent<HVW_ModelLoader>();
            }
            existingLoader.LoadAllVehicleModelsNow();

            // Screenshot automation (activates only when -hvwScreenshots flag is passed)
            if (FindAnyObjectByType<HVW_StartupScreenshot>() == null)
                gameObject.AddComponent<HVW_StartupScreenshot>();

            // Set Car as default starting vehicle
            if (_allVehicles.Count > 0)
            {
                SelectVehicle(_allVehicles[0]);
            }
        }

        private void Start()
        {
            // Refresh world ReflectionProbe once terrain, roads, skybox, and forests are all in place
            var rpGo = GameObject.Find("ReflectionProbe_World");
            var rp = rpGo != null ? rpGo.GetComponent<ReflectionProbe>() : null;
            if (rp != null) rp.RenderProbe();
        }

        private void Update()
        {
            HandleMobileInputSmoothing();
            UpdateHUD();
        }

        // ══════════════════════════════════════════════════════════════════════
        // 1. WORLD ENVIRONMENT GENERATION
        // ══════════════════════════════════════════════════════════════════════
        private void BuildWorldEnvironment()
        {
            // EventSystem
            if (FindObjectOfType<EventSystem>() == null)
            {
                var esGo = new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
            }

            // Calibrated Lighting & Skybox managed by HVW_VisualSystem
            if (HVW_VisualSystem.Instance != null)
            {
                HVW_VisualSystem.Instance.ApplyCalibratedLighting();
            }
            else
            {
                var lightGo = GameObject.Find("Directional Light");
                if (lightGo == null)
                {
                    lightGo = new GameObject("Directional Light");
                    var l = lightGo.AddComponent<Light>();
                    l.type = LightType.Directional;
                }
                var dirLight = lightGo.GetComponent<Light>();
                dirLight.color = new Color(1.0f, 0.98f, 0.95f);
                dirLight.intensity = 1.0f;
                dirLight.shadows = LightShadows.Soft;
                dirLight.shadowStrength = 0.78f;
                lightGo.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
            }

            // Remove legacy Ground plane if present (obsolete built-in Standard plane)
            var oldGround = GameObject.Find("Ground");
            if (oldGround != null)
            {
                if (Application.isPlaying) Destroy(oldGround);
                else DestroyImmediate(oldGround);
            }

            // Ground Terrain System (4 PBR TerrainLayers: Grass, Dirt, Asphalt, Rock)
            var terrainGo = GameObject.Find("Terrain");
            if (terrainGo == null)
            {
                var terrainData = new TerrainData();
                terrainData.heightmapResolution = 257;
                terrainData.alphamapResolution = 512;
                terrainData.baseMapResolution = 1024;
                terrainData.size = new Vector3(800f, 60f, 800f);
                terrainData.SetDetailResolution(512, 16);

                if (HVW_VisualSystem.Instance != null)
                {
                    terrainData.terrainLayers = new TerrainLayer[]
                    {
                        HVW_VisualSystem.Instance.grassLayer,
                        HVW_VisualSystem.Instance.dirtLayer,
                        HVW_VisualSystem.Instance.asphaltLayer,
                        HVW_VisualSystem.Instance.rockLayer
                    };
                }

                terrainGo = Terrain.CreateTerrainGameObject(terrainData);
                terrainGo.name = "Terrain";
                terrainGo.transform.position = new Vector3(-400f, 0f, -400f);

                var terrainComp = terrainGo.GetComponent<Terrain>();
                terrainComp.drawTreesAndFoliage = true;
                terrainComp.treeDistance = 500f;
                terrainComp.detailObjectDistance = 80f;
                if (terrainGo.GetComponent<HeavyVehiclesWorld.World.TerrainDeformer>() == null)
                    terrainGo.AddComponent<HeavyVehiclesWorld.World.TerrainDeformer>();
            }

            // Road Circuit (Asphalt Loop)
            BuildRoadTrack();

            // Props (Trees with Colliders, Construction Zone, Farm Fields, Crates)
            BuildWorldProps();
        }

        private static Material CreateSafeMaterial(string name, Color color, float metallic = 0.1f, float smoothness = 0.3f, Texture2D normalMap = null)
        {
            var mat = new Material(HVW_VisualSystem.GetSafeShader()) { name = name };
            var tex = HVW_VisualSystem.CreateProceduralTexture(color, 32);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", smoothness);
            if (normalMap != null && mat.HasProperty("_BumpMap"))
            {
                mat.SetTexture("_BumpMap", normalMap);
                mat.SetFloat("_BumpScale", 0.35f);
                mat.EnableKeyword("_NORMALMAP");
            }
            return mat;
        }

        public static Material LoadOrSafeMaterial(string assetPath, string name, Color fallbackColor, float metallic = 0.05f, float smoothness = 0.2f)
        {
#if UNITY_EDITOR
            var mat = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (mat != null) return mat;
#endif
            return CreateSafeMaterial(name, fallbackColor, metallic, smoothness);
        }

        private void BuildRoadTrack()
        {
            var roadRoot = new GameObject("RoadNetwork");
            Material asphaltMat = CreateTiledAsphaltMaterial();
            Material stripeMat  = LoadOrSafeMaterial("Assets/Materials/M_PBR_Road_Stripe.mat", "M_Road_Stripe", new Color(0.92f, 0.90f, 0.84f), 0.0f, 0.35f);
            Material yellowLineMat = CreateSafeMaterial("M_Road_YellowLine", new Color(0.92f, 0.72f, 0.14f), 0.0f, 0.30f);
            Material curbMat    = CreateConcreteCurbMaterial();

            // Main Straight Highway (North-South) - 280m long (-140..140), 13m wide, UV-tiled PBR asphalt
            CreateTiledRoadSegment(roadRoot, "Road_MainStraight", new Vector3(0f, 0.015f, 0f), 13f, 280f, northSouth: true, asphaltMat, yellowLineMat, stripeMat, curbMat);

            // East-West Cross Road split cleanly on West and East of intersection (x=-130..-6.5 and +6.5..+130)
            CreateTiledRoadSegment(roadRoot, "Road_CrossRoad_West", new Vector3(-68.25f, 0.015f, 50f), 123.5f, 13f, northSouth: false, asphaltMat, yellowLineMat, stripeMat, curbMat);
            CreateTiledRoadSegment(roadRoot, "Road_CrossRoad_East", new Vector3( 68.25f, 0.015f, 50f), 123.5f, 13f, northSouth: false, asphaltMat, yellowLineMat, stripeMat, curbMat);

            // NOTE: Zone_ConstructionDirt, Zone_WheatField, Zone_QuarryGravel flat primitive cubes removed!
            // Terrain 512x512 organic PBR Dirt, Farm Soil, and Rock splatmaps render the ground naturally.

            // Crop Manager & Dense Realistic Wheat Crop Field
            var cropMgrGo = new GameObject("CropManager");
            cropMgrGo.transform.SetParent(roadRoot.transform);
            var cropMgr = cropMgrGo.AddComponent<CropManager>();

            var fieldGo = new GameObject("WheatField_Crops");
            fieldGo.transform.SetParent(roadRoot.transform);
            fieldGo.transform.position = new Vector3(45f, 0.02f, -40f);
            var cropField = fieldGo.AddComponent<CropField>();
            cropField.rows = 30;
            cropField.columns = 44;
            cropField.rowSpacing = 1.65f;
            cropField.columnSpacing = 1.25f;
            cropMgr.RegisterField(cropField);
        }

        private static Material CreateTiledAsphaltMaterial()
        {
            var mat = new Material(HVW_VisualSystem.GetSafeShader()) { name = "M_Road_TiledAsphalt" };
            var diff = Resources.Load<Texture2D>("Terrain/asphalt_diff_1k");
            var nor  = Resources.Load<Texture2D>("Terrain/asphalt_nor_1k");

            if (diff != null)
            {
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", diff);
                if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", diff);
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(0.88f, 0.88f, 0.90f));
            }
            else
            {
                var tex = HVW_VisualSystem.CreateProceduralTexture(new Color(0.19f, 0.20f, 0.22f), 64);
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(0.19f, 0.20f, 0.22f));
            }

            if (nor != null && mat.HasProperty("_BumpMap"))
            {
                mat.SetTexture("_BumpMap", nor);
                if (mat.HasProperty("_BumpScale")) mat.SetFloat("_BumpScale", 0.9f);
                mat.EnableKeyword("_NORMALMAP");
            }

            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.0f);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.22f);
            return mat;
        }

        private static Material CreateConcreteCurbMaterial()
        {
            var mat = new Material(HVW_VisualSystem.GetSafeShader()) { name = "M_Road_ConcreteCurb" };
            var diff = Resources.Load<Texture2D>("Terrain/rock_diff_1k");
            if (diff != null && mat.HasProperty("_BaseMap"))
            {
                mat.SetTexture("_BaseMap", diff);
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(0.74f, 0.73f, 0.70f));
            }
            else if (mat.HasProperty("_BaseColor"))
            {
                mat.SetColor("_BaseColor", new Color(0.66f, 0.65f, 0.62f));
            }
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.15f);
            return mat;
        }

        private static Mesh BuildTiledQuadMesh(float width, float length, float tileMeters)
        {
            float hw = width * 0.5f;
            float hl = length * 0.5f;
            float u = width / tileMeters;
            float v = length / tileMeters;

            var mesh = new Mesh { name = $"RoadQuad_{width}x{length}" };
            mesh.SetVertices(new Vector3[]
            {
                new Vector3(-hw, 0f, -hl),
                new Vector3(-hw, 0f,  hl),
                new Vector3( hw, 0f,  hl),
                new Vector3( hw, 0f, -hl)
            });
            mesh.SetNormals(new Vector3[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up });
            mesh.SetUVs(0, new Vector2[]
            {
                new Vector2(0f, 0f),
                new Vector2(0f, v),
                new Vector2(u, v),
                new Vector2(u, 0f)
            });
            mesh.SetTriangles(new int[] { 0, 1, 2, 0, 2, 3 }, 0);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        private void CreateTiledRoadSegment(GameObject parent, string name, Vector3 pos, float width, float length, bool northSouth,
            Material roadMat, Material centerStripeMat, Material edgeStripeMat, Material curbMat)
        {
            var road = new GameObject(name);
            road.transform.SetParent(parent.transform);
            road.transform.position = pos;

            var mf = road.AddComponent<MeshFilter>();
            mf.sharedMesh = BuildTiledQuadMesh(width, length, 6.5f);
            var mr = road.AddComponent<MeshRenderer>();
            mr.sharedMaterial = roadMat;
            mr.receiveShadows = true;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            float majorLen = northSouth ? length : width;
            float minorWidth = northSouth ? width : length;
            float halfMinor = minorWidth * 0.5f;

            // Crisp white edge shoulder lines
            for (int side = -1; side <= 1; side += 2)
            {
                float offset = side * (halfMinor - 0.35f);
                var edge = GameObject.CreatePrimitive(PrimitiveType.Quad);
                edge.name = name + (side < 0 ? "_EdgeL" : "_EdgeR");
                edge.transform.SetParent(road.transform, false);
                edge.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                if (northSouth)
                {
                    edge.transform.localPosition = new Vector3(offset, 0.004f, 0f);
                    edge.transform.localScale = new Vector3(0.14f, majorLen, 1f);
                }
                else
                {
                    edge.transform.localPosition = new Vector3(0f, 0.004f, offset);
                    edge.transform.localScale = new Vector3(majorLen, 0.14f, 1f);
                }
                edge.GetComponent<Renderer>().sharedMaterial = edgeStripeMat;
                SafeDestroy(edge.GetComponent<Collider>());
            }

            // Dashed yellow center markings (skip intersection interior on NS highway)
            float step = 8.0f;
            float dashLen = 3.2f;
            int count = Mathf.FloorToInt(majorLen / step);
            float start = -majorLen * 0.5f + step * 0.5f;
            for (int i = 0; i < count; i++)
            {
                float d = start + i * step;
                if (northSouth && Mathf.Abs(d - 50f) < 9f) continue; // Keep intersection clear

                var dash = GameObject.CreatePrimitive(PrimitiveType.Quad);
                dash.name = $"{name}_Dash_{i}";
                dash.transform.SetParent(road.transform, false);
                dash.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                if (northSouth)
                {
                    dash.transform.localPosition = new Vector3(0f, 0.005f, d);
                    dash.transform.localScale = new Vector3(0.18f, dashLen, 1f);
                }
                else
                {
                    dash.transform.localPosition = new Vector3(d, 0.005f, 0f);
                    dash.transform.localScale = new Vector3(dashLen, 0.18f, 1f);
                }
                dash.GetComponent<Renderer>().sharedMaterial = centerStripeMat;
                SafeDestroy(dash.GetComponent<Collider>());
            }
        }

        private void BuildWorldProps()
        {
            var propsRoot = new GameObject("WorldProps");

            // Baked realistic environment prefabs (Assets/Resources/Environment/)
            var oakPrefab      = Resources.Load<GameObject>("Environment/Oak_Tree");
            var birchPrefab    = Resources.Load<GameObject>("Environment/Birch_Tree");
            var barrierPrefab  = Resources.Load<GameObject>("Environment/concrete_barrier");
            var barrelPrefab   = Resources.Load<GameObject>("Environment/Barrel_01");
            var cratePrefab    = Resources.Load<GameObject>("Environment/wooden_crate_01");
            var boulderPrefab  = Resources.Load<GameObject>("Environment/boulder_01");
            var rockPrefab     = Resources.Load<GameObject>("Environment/rock_07");
            var tyrePrefab     = Resources.Load<GameObject>("Environment/old_tyre");
            var shrubAPrefab   = Resources.Load<GameObject>("Environment/shrub_02");
            var shrubBPrefab   = Resources.Load<GameObject>("Environment/shrub_03");
            var grassPrefab    = Resources.Load<GameObject>("Environment/grass_medium_01");

            var treeWoodMat   = CreateSafeMaterial("M_TreeWood", new Color(0.32f, 0.22f, 0.13f), 0f, 0.1f);
            var treeLeavesMat = CreateSafeMaterial("M_TreeLeaves", new Color(0.19f, 0.42f, 0.14f), 0f, 0.15f);

            var rng = new System.Random(101);

            // Roadside realistic Oak & Birch trees within the flat 280m highway corridor (z in [-125, 125])
            for (int i = -5; i <= 5; i++)
            {
                if (i == 0 || i == 1 || i == 2) continue; // Keep intersection + spawn panorama open
                for (int side = -1; side <= 1; side += 2)
                {
                    float xOff = side * (13.5f + (float)rng.NextDouble() * 3.5f);
                    float zPos = i * 24f + ((float)rng.NextDouble() - 0.5f) * 4f;
                    var treeP = ((i + side) % 2 == 0 && birchPrefab != null) ? birchPrefab : oakPrefab;
                    if (treeP != null)
                    {
                        float yaw = (float)(rng.NextDouble() * 360.0);
                        float scl = 0.85f + (float)rng.NextDouble() * 0.35f;
                        SpawnGroundedProp(treeP, propsRoot.transform, $"Tree_Road_{i}_{side}",
                            new Vector3(xOff, 0f, zPos), Quaternion.Euler(0f, yaw, 0f), scl, addCapsuleTrunkCollider: true);
                    }
                    else
                    {
                        CreateTree(propsRoot.transform, new Vector3(xOff, 0f, zPos), treeWoodMat, treeLeavesMat);
                    }

                    // Natural shrubs & tall grass tufts near tree bases
                    var shP = (i % 2 == 0) ? shrubAPrefab : shrubBPrefab;
                    if (shP != null)
                    {
                        SpawnGroundedProp(shP, propsRoot.transform, $"Shrub_Road_{i}_{side}",
                            new Vector3(xOff + side * 1.4f, 0f, zPos + 1.2f), Quaternion.Euler(0f, yawRandom(rng), 0f), 1.0f, addBoxCollider: false);
                    }
                    if (grassPrefab != null)
                    {
                        SpawnGroundedProp(grassPrefab, propsRoot.transform, $"GrassClump_{i}_{side}",
                            new Vector3(xOff - side * 1.6f, 0f, zPos - 0.8f), Quaternion.Euler(0f, yawRandom(rng), 0f), 1.15f, addBoxCollider: false);
                    }
                }
            }

            // Cross-road perimeter trees + scenic background groves behind Farm/Quarry
            Vector3[] groveSpots =
            {
                new Vector3( 88f, 0f, -68f), new Vector3( 90f, 0f, -45f), new Vector3( 89f, 0f, -20f),
                new Vector3( 75f, 0f,   8f), new Vector3( 74f, 0f,  68f), new Vector3(-72f, 0f,  66f),
                new Vector3(-76f, 0f, -25f), new Vector3(-48f, 0f, -45f), new Vector3( 25f, 0f,  84f),
                new Vector3(-30f, 0f,  86f),
            };
            for (int i = 0; i < groveSpots.Length; i++)
            {
                var tp = (i % 2 == 0 || birchPrefab == null) ? oakPrefab : birchPrefab;
                if (tp != null)
                    SpawnGroundedProp(tp, propsRoot.transform, $"Tree_Grove_{i}", groveSpots[i], Quaternion.Euler(0f, i * 47f, 0f), 1.05f, addCapsuleTrunkCollider: true);
            }

            // 2. Construction Zone: Concrete Road Barriers, Fuel Barrels, Textured Dirt Mounds & Tyres
            for (int i = 0; i < 6; i++)
            {
                Vector3 bPos = new Vector3(11.5f + i * 3.8f, 0f, 16f);
                if (barrierPrefab != null)
                    SpawnGroundedProp(barrierPrefab, propsRoot.transform, $"Barrier_Constr_{i}", bPos, Quaternion.identity, 1.0f, addBoxCollider: true);
            }
            for (int i = 0; i < 5; i++)
            {
                Vector3 barrelPos = new Vector3(14f + (i % 3) * 1.2f, 0f, 22f + (i / 3) * 1.3f);
                if (barrelPrefab != null)
                    SpawnGroundedProp(barrelPrefab, propsRoot.transform, $"Barrel_Constr_{i}", barrelPos, Quaternion.Euler(0f, i * 37f, 0f), 1.0f, addCapsuleTrunkCollider: true);
            }
            if (tyrePrefab != null)
            {
                SpawnGroundedProp(tyrePrefab, propsRoot.transform, "Tyre_Constr_0", new Vector3(20f, 0f, 20f), Quaternion.Euler(0f, 25f, 0f), 1.1f, addBoxCollider: true);
                SpawnGroundedProp(tyrePrefab, propsRoot.transform, "Tyre_Constr_1", new Vector3(21.1f, 0f, 20.5f), Quaternion.Euler(0f, 110f, 0f), 1.1f, addBoxCollider: true);
            }

            // Soil stockpiles cleanly inside Construction Zone (away from z=50 CrossRoad)
            var moundMat = CreateDirtMoundMaterial();
            for (int i = 0; i < 3; i++)
            {
                if (boulderPrefab != null)
                {
                    Vector3 mPos = new Vector3(26f + i * 7.5f, 0f, 34f + (i % 2) * 4f);
                    var mound = Instantiate(boulderPrefab, mPos, Quaternion.Euler(0f, i * 75f, 0f), propsRoot.transform);
                    mound.name = $"EarthMound_{i}";
                    mound.transform.localScale = new Vector3(2.2f, 0.72f, 2.0f);
                    foreach (var r in mound.GetComponentsInChildren<Renderer>()) r.sharedMaterial = moundMat;
                    mound.AddComponent<BoxCollider>();
                }
            }

            // 3. Quarry Zone: Real 3D Boulders & Rocks framed around perimeter
            Vector3[] boulderSpots =
            {
                new Vector3(-38f, 0f, 22f), new Vector3(-44f, 0f, 38f), new Vector3(-24f, 0f, 44f),
                new Vector3(-50f, 0f, 28f), new Vector3(-40f, 0f, 16f), new Vector3(-46f, 0f, 44f)
            };
            for (int i = 0; i < boulderSpots.Length; i++)
            {
                var rp = (i % 2 == 0 || rockPrefab == null) ? boulderPrefab : rockPrefab;
                if (rp != null)
                    SpawnGroundedProp(rp, propsRoot.transform, $"QuarryBoulder_{i}", boulderSpots[i], Quaternion.Euler(0f, i * 63f, 0f), 1.25f + (i % 3) * 0.35f, addBoxCollider: true);
                if (shrubAPrefab != null && i % 2 == 0)
                    SpawnGroundedProp(shrubAPrefab, propsRoot.transform, $"QuarryShrub_{i}", boulderSpots[i] + new Vector3(1.8f, 0f, -1.2f), Quaternion.Euler(0f, i * 40f, 0f), 0.9f);
            }

            // 4. Freight Crates near Truck Depot (real wooden_crate_01 models)
            for (int i = 0; i < 4; i++)
            {
                Vector3 cPos = new Vector3(-18f - (i / 2) * 1.6f, 0f, -10f + (i % 2) * 1.6f);
                if (cratePrefab != null)
                {
                    SpawnGroundedProp(cratePrefab, propsRoot.transform, $"FreightCrate_{i}", cPos, Quaternion.Euler(0f, i * 18f, 0f), 1.1f, addBoxCollider: true);
                }
            }

            // 5. Highway Guardrails, Street Light Poles & Landmarks (Farm Barn/Silos + Construction Depot)
            BuildRoadsideInfrastructure(propsRoot.transform);
            BuildWorldLandmarks(propsRoot.transform);

            // 5B. Video-Matched World: TRACTOR GARAGE, SUGAR MILL & WEIGHBRIDGE, 3 Towable Trailers, Plough, Overhead Powerlines
            HVW_VideoWorldBuilder.BuildAll(propsRoot.transform);

            // 6. Rich 3D Grass Tufts & Wild Shrubs scattered across embankments, pastures & ridges
            var grassRng = new System.Random(777);
            for (int i = 0; i < 240; i++)
            {
                float wx = (float)(grassRng.NextDouble() * 260.0 - 130.0);
                float wz = (float)(grassRng.NextDouble() * 260.0 - 130.0);
                if (Mathf.Abs(wx) < 11.5f || Mathf.Abs(wz - 50f) < 9.5f) continue; // Keep asphalt + powerlines open
                if (Mathf.Abs(wx - 45f) < 28f && Mathf.Abs(wz + 40f) < 26f) continue; // Keep wheat field neat
                if (Mathf.Abs(wx - 28f) < 12f && Mathf.Abs(wz - 28f) < 12f) continue; // Keep JCB spawn clear
                if (Mathf.Abs(wx + 28f) < 12f && Mathf.Abs(wz - 32f) < 12f) continue; // Keep Excavator clear
                if (Mathf.Abs(wx + 18f) < 10f && Mathf.Abs(wz - 15f) < 10f) continue; // Keep Truck clear
                if (Mathf.Abs(wx + 28f) < 22f && Mathf.Abs(wz + 30f) < 24f) continue; // Keep Sugar Mill & Weighbridge clear
                if (Mathf.Abs(wx - 24f) < 15f && Mathf.Abs(wz + 2f) < 15f) continue; // Keep Tractor Garage & Trailer yard clear

                GameObject gp = (i % 5 == 0 && shrubBPrefab != null) ? shrubBPrefab
                              : (i % 9 == 0 && shrubAPrefab != null) ? shrubAPrefab
                              : grassPrefab;
                if (gp != null)
                {
                    float scl = gp == grassPrefab
                        ? (1.65f + (float)grassRng.NextDouble() * 0.95f)
                        : (0.90f + (float)grassRng.NextDouble() * 0.55f);
                    SpawnGroundedProp(gp, propsRoot.transform, $"FoliagePatch_{i}",
                        new Vector3(wx, 0f, wz), Quaternion.Euler(0f, yawRandom(grassRng), 0f), scl, addBoxCollider: false);
                }
            }
        }

        private static void BuildRoadsideInfrastructure(Transform parent)
        {
            var metalNor = Resources.Load<Texture2D>("PBR/PBR_BrushedMetal_Nor");
            var steelRailMat = CreateSafeMaterial("M_Guardrail_Galv", new Color(0.56f, 0.59f, 0.63f), 0.85f, 0.62f, metalNor);
            var darkPoleMat  = CreateSafeMaterial("M_LightPole_Dark", new Color(0.18f, 0.20f, 0.23f), 0.72f, 0.55f, metalNor);
            var bulbGlowMat  = CreateSafeMaterial("M_StreetLamp_Glow", new Color(1.0f, 0.94f, 0.80f), 0.05f, 0.90f);
            if (bulbGlowMat.HasProperty("_EmissionColor"))
            {
                bulbGlowMat.SetColor("_EmissionColor", new Color(1.0f, 0.92f, 0.75f) * 1.35f);
                bulbGlowMat.EnableKeyword("_EMISSION");
            }

            // W-beam steel guardrails along outer segments of NS highway (away from crossroad & spawn bays)
            float[] railCentersZ = { -96f, -68f, -40f, 76f, 104f };
            foreach (float cz in railCentersZ)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    float rx = side * 7.25f;
                    var rail = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    rail.name = $"Guardrail_{side}_{cz:F0}";
                    rail.transform.SetParent(parent, false);
                    rail.transform.position = new Vector3(rx, 0.62f, cz);
                    rail.transform.localScale = new Vector3(0.08f, 0.28f, 22f);
                    rail.GetComponent<Renderer>().sharedMaterial = steelRailMat;

                    for (int p = -2; p <= 2; p++)
                    {
                        var post = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        post.name = $"RailPost_{side}_{cz:F0}_{p}";
                        post.transform.SetParent(parent, false);
                        post.transform.position = new Vector3(rx + side * 0.07f, 0.36f, cz + p * 5f);
                        post.transform.localScale = new Vector3(0.10f, 0.72f, 0.12f);
                        post.GetComponent<Renderer>().sharedMaterial = darkPoleMat;
                        SafeDestroy(post.GetComponent<Collider>());
                    }
                }
            }

            // Tall highway light standards
            float[] lampZ = { -92f, -52f, -20f, 24f, 68f, 108f };
            foreach (float lz in lampZ)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    float px = side * 7.65f;
                    var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    pole.name = $"StreetLamp_{side}_{lz:F0}";
                    pole.transform.SetParent(parent, false);
                    pole.transform.position = new Vector3(px, 3.6f, lz);
                    pole.transform.localScale = new Vector3(0.16f, 3.6f, 0.16f);
                    pole.GetComponent<Renderer>().sharedMaterial = darkPoleMat;

                    var arm = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    arm.name = $"LampArm_{side}_{lz:F0}";
                    arm.transform.SetParent(parent, false);
                    arm.transform.position = new Vector3(px - side * 0.9f, 7.1f, lz);
                    arm.transform.localScale = new Vector3(2.0f, 0.10f, 0.12f);
                    arm.GetComponent<Renderer>().sharedMaterial = darkPoleMat;
                    SafeDestroy(arm.GetComponent<Collider>());

                    var head = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    head.name = $"LampHead_{side}_{lz:F0}";
                    head.transform.SetParent(parent, false);
                    head.transform.position = new Vector3(px - side * 1.7f, 6.98f, lz);
                    head.transform.localScale = new Vector3(0.55f, 0.12f, 0.30f);
                    head.GetComponent<Renderer>().sharedMaterial = bulbGlowMat;
                    SafeDestroy(head.GetComponent<Collider>());
                }
            }
        }

        private static void BuildWorldLandmarks(Transform parent)
        {
            var metalNor = Resources.Load<Texture2D>("PBR/PBR_BrushedMetal_Nor");
            var woodTex  = Resources.Load<Texture2D>("Terrain/dirt_diff_1k");
            var woodNor  = Resources.Load<Texture2D>("Terrain/dirt_nor_1k");
            var barnRedMat   = CreateSafeMaterial("M_Barn_Red", new Color(0.56f, 0.16f, 0.12f), 0.08f, 0.32f, woodNor);
            if (woodTex != null && barnRedMat.HasProperty("_BaseMap"))
            {
                barnRedMat.SetTexture("_BaseMap", woodTex);
                barnRedMat.SetTextureScale("_BaseMap", new Vector2(4f, 2f));
            }
            var roofTinMat   = CreateSafeMaterial("M_Tin_Galv", new Color(0.62f, 0.65f, 0.68f), 0.86f, 0.62f, metalNor);
            var cargoBlueMat = CreateSafeMaterial("M_Depot_Blue", new Color(0.14f, 0.30f, 0.50f), 0.45f, 0.52f, metalNor);
            var darkTrimMat  = CreateSafeMaterial("M_Depot_Dark", new Color(0.16f, 0.18f, 0.20f), 0.65f, 0.45f, metalNor);

            // Farm Barn + Twin Grain Silos behind Harvester/Wheat Field (SE quadrant)
            var farmRoot = new GameObject("Landmark_FarmBarn");
            farmRoot.transform.SetParent(parent, false);
            farmRoot.transform.position = new Vector3(78f, 0f, -66f);

            var barnBody = GameObject.CreatePrimitive(PrimitiveType.Cube);
            barnBody.transform.SetParent(farmRoot.transform, false);
            barnBody.transform.localPosition = new Vector3(0f, 3.0f, 0f);
            barnBody.transform.localScale = new Vector3(11f, 6.0f, 16f);
            barnBody.GetComponent<Renderer>().sharedMaterial = barnRedMat;

            var barnRoof = GameObject.CreatePrimitive(PrimitiveType.Cube);
            barnRoof.transform.SetParent(farmRoot.transform, false);
            barnRoof.transform.localPosition = new Vector3(0f, 6.45f, 0f);
            barnRoof.transform.localScale = new Vector3(12.0f, 1.1f, 16.8f);
            barnRoof.GetComponent<Renderer>().sharedMaterial = roofTinMat;

            var barnDoor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            barnDoor.transform.SetParent(farmRoot.transform, false);
            barnDoor.transform.localPosition = new Vector3(-5.52f, 2.1f, 0f);
            barnDoor.transform.localScale = new Vector3(0.18f, 4.2f, 5.2f);
            barnDoor.GetComponent<Renderer>().sharedMaterial = darkTrimMat;
            SafeDestroy(barnDoor.GetComponent<Collider>());

            for (int s = 0; s < 2; s++)
            {
                var silo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                silo.name = $"GrainSilo_{s}";
                silo.transform.SetParent(farmRoot.transform, false);
                silo.transform.localPosition = new Vector3(-9.5f, 5.2f, -3.5f + s * 6.8f);
                silo.transform.localScale = new Vector3(4.8f, 5.2f, 4.8f);
                silo.GetComponent<Renderer>().sharedMaterial = roofTinMat;
            }

            // Construction Site Office Container + Steel Equipment Shelter behind JCB (NE quadrant)
            var depotRoot = new GameObject("Landmark_ConstructionDepot");
            depotRoot.transform.SetParent(parent, false);
            depotRoot.transform.position = new Vector3(48f, 0f, 68f);

            var container = GameObject.CreatePrimitive(PrimitiveType.Cube);
            container.transform.SetParent(depotRoot.transform, false);
            container.transform.localPosition = new Vector3(0f, 1.4f, 0f);
            container.transform.localScale = new Vector3(7.2f, 2.8f, 2.8f);
            container.GetComponent<Renderer>().sharedMaterial = cargoBlueMat;

            var canopy = GameObject.CreatePrimitive(PrimitiveType.Cube);
            canopy.transform.SetParent(depotRoot.transform, false);
            canopy.transform.localPosition = new Vector3(-11f, 4.4f, 0f);
            canopy.transform.localScale = new Vector3(9.5f, 0.35f, 7.5f);
            canopy.GetComponent<Renderer>().sharedMaterial = roofTinMat;

            for (int cx = -1; cx <= 1; cx += 2)
            for (int cz = -1; cz <= 1; cz += 2)
            {
                var leg = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                leg.transform.SetParent(depotRoot.transform, false);
                leg.transform.localPosition = new Vector3(-11f + cx * 4.2f, 2.2f, cz * 3.2f);
                leg.transform.localScale = new Vector3(0.28f, 2.2f, 0.28f);
                leg.GetComponent<Renderer>().sharedMaterial = darkTrimMat;
            }
        }

        private static float yawRandom(System.Random rng) => (float)(rng.NextDouble() * 360.0);

        private static Material CreateDirtMoundMaterial()
        {
            var mat = new Material(HVW_VisualSystem.GetSafeShader()) { name = "M_DirtMound_PBR" };
            var diff = Resources.Load<Texture2D>("Terrain/dirt_diff_1k");
            var nor  = Resources.Load<Texture2D>("Terrain/dirt_nor_1k");
            if (diff != null && mat.HasProperty("_BaseMap"))
            {
                mat.SetTexture("_BaseMap", diff);
                mat.SetTextureScale("_BaseMap", new Vector2(3f, 3f));
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            }
            else if (mat.HasProperty("_BaseColor"))
            {
                mat.SetColor("_BaseColor", new Color(0.42f, 0.31f, 0.19f));
            }
            if (nor != null && mat.HasProperty("_BumpMap"))
            {
                mat.SetTexture("_BumpMap", nor);
                mat.SetTextureScale("_BumpMap", new Vector2(3f, 3f));
                mat.EnableKeyword("_NORMALMAP");
            }
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.10f);
            return mat;
        }

        private static void SpawnGroundedProp(GameObject prefab, Transform parent, string name, Vector3 worldPos, Quaternion rot, float scaleMultiplier,
            bool addBoxCollider = false, bool addCapsuleTrunkCollider = false)
        {
            var inst = Instantiate(prefab, worldPos, rot, parent);
            inst.name = name;
            inst.transform.localScale = Vector3.one * scaleMultiplier;

            float groundY = Terrain.activeTerrain != null
                ? Terrain.activeTerrain.SampleHeight(worldPos) + Terrain.activeTerrain.transform.position.y
                : 0f;

            var rends = inst.GetComponentsInChildren<Renderer>();
            if (rends.Length > 0)
            {
                Bounds b = rends[0].bounds;
                for (int r = 1; r < rends.Length; r++) b.Encapsulate(rends[r].bounds);
                float dy = groundY - b.min.y;
                inst.transform.position += new Vector3(0f, dy, 0f);

                if (addCapsuleTrunkCollider && inst.GetComponentInChildren<Collider>() == null)
                {
                    var cap = inst.AddComponent<CapsuleCollider>();
                    Vector3 localCenter = inst.transform.InverseTransformPoint(b.center);
                    Vector3 ext = b.size / Mathf.Max(0.01f, scaleMultiplier);
                    cap.center = new Vector3(localCenter.x, ext.y * 0.5f, localCenter.z);
                    cap.height = ext.y;
                    cap.radius = Mathf.Clamp(Mathf.Min(ext.x, ext.z) * 0.18f, 0.25f, 0.65f);
                }
                else if (addBoxCollider && inst.GetComponentInChildren<Collider>() == null)
                {
                    var box = inst.AddComponent<BoxCollider>();
                    Vector3 localCenter = inst.transform.InverseTransformPoint(b.center);
                    box.center = localCenter;
                    box.size = b.size / Mathf.Max(0.01f, scaleMultiplier);
                }
            }
        }

        private void CreateTree(Transform parent, Vector3 pos, Material woodMat, Material leavesMat)
        {
            var tree = new GameObject("Tree");
            tree.transform.SetParent(parent);
            tree.transform.position = pos;

            var trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            trunk.name = "Trunk";
            trunk.transform.SetParent(tree.transform, false);
            trunk.transform.localPosition = new Vector3(0, 2f, 0);
            trunk.transform.localScale = new Vector3(0.6f, 2f, 0.6f);
            trunk.GetComponent<Renderer>().sharedMaterial = woodMat;

            // Ensure tree trunk has solid CapsuleCollider for vehicle collision
            var capCol = trunk.GetComponent<CapsuleCollider>();
            if (capCol == null) capCol = trunk.AddComponent<CapsuleCollider>();
            capCol.radius = 0.45f;
            capCol.height = 4.0f;
            capCol.center = Vector3.zero;

            var leaves = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            leaves.name = "Leaves";
            leaves.transform.SetParent(tree.transform, false);
            leaves.transform.localPosition = new Vector3(0, 4.8f, 0);
            leaves.transform.localScale = new Vector3(3.5f, 3.5f, 3.5f);
            leaves.GetComponent<Renderer>().sharedMaterial = leavesMat;
            var leafCol = leaves.GetComponent<Collider>();
            if (leafCol) SafeDestroy(leafCol);
        }

        // ══════════════════════════════════════════════════════════════════════
        // 2. VEHICLE SPAWNING & RIGGING (ALL 6 VEHICLES)
        // ══════════════════════════════════════════════════════════════════════
        private void SpawnAllVehicles()
        {
            _allVehicles.Clear();

            // 1. CAR (SUV) - Start position (0, 0.55, 0)
            var carColor = new Color(0.12f, 0.45f, 0.85f); // Cobalt Blue
            var carSize  = new Vector3(2.0f, 1.4f, 4.4f);
            var car = CreateVehicleEntity("Car_SUV", VehicleType.Car, new Vector3(0f, 0.55f, 0f), Quaternion.identity, carColor, carSize, 1500f);
            var carCtrl = car.AddComponent<CarController>();
            carCtrl.vehicleType = VehicleType.Car;
            SetupVehiclePhysicsAndWheels(car, carCtrl, 0.38f, 1500f, carColor, carSize);
            _allVehicles.Add(carCtrl);

            // 2. TRACTOR - Farm path (20, 0.65, -10)
            var tracColor = new Color(0.18f, 0.65f, 0.22f); // Farm Green
            var tracSize  = new Vector3(2.2f, 2.4f, 3.8f);
            var tractor = CreateVehicleEntity("Tractor_Agri", VehicleType.Tractor, new Vector3(20f, 0.65f, -10f), Quaternion.Euler(0f, 180f, 0f), tracColor, tracSize, 4000f);
            var tractorCtrl = tractor.AddComponent<TractorController>();
            tractorCtrl.vehicleType = VehicleType.Tractor;
            SetupVehiclePhysicsAndWheels(tractor, tractorCtrl, 0.5f, 4000f, tracColor, tracSize);
            _allVehicles.Add(tractorCtrl);

            // 3. TRUCK (Heavy Tipper) - (-18, 0.75, 15)
            var truckColor = new Color(0.85f, 0.85f, 0.88f); // Industrial White
            var truckSize  = new Vector3(2.6f, 2.8f, 7.5f);
            var truck = CreateVehicleEntity("Truck_Tipper", VehicleType.Truck, new Vector3(-18f, 0.75f, 15f), Quaternion.Euler(0, -30, 0), truckColor, truckSize, 8000f);
            var truckCtrl = truck.AddComponent<TruckController>();
            truckCtrl.vehicleType = VehicleType.Truck;
            SetupVehiclePhysicsAndWheels(truck, truckCtrl, 0.6f, 8000f, truckColor, truckSize);
            _allVehicles.Add(truckCtrl);

            // 4. JCB (Backhoe Loader) - (28, 0.70, 28)
            var jcbColor = new Color(0.98f, 0.78f, 0.05f); // JCB Yellow
            var jcbSize  = new Vector3(2.4f, 2.6f, 5.2f);
            var jcb = CreateVehicleEntity("JCB_Backhoe", VehicleType.JCB, new Vector3(28f, 0.70f, 28f), Quaternion.Euler(0, 90, 0), jcbColor, jcbSize, 7500f);
            var jcbCtrl = jcb.AddComponent<JCBController>();
            jcbCtrl.vehicleType = VehicleType.JCB;
            SetupVehiclePhysicsAndWheels(jcb, jcbCtrl, 0.55f, 7500f, jcbColor, jcbSize);
            _allVehicles.Add(jcbCtrl);

            // 5. EXCAVATOR - (-28, 0.70, 32)
            var excColor = new Color(0.95f, 0.45f, 0.08f); // Construction Orange
            var excSize  = new Vector3(3.0f, 3.0f, 5.5f);
            var excavator = CreateVehicleEntity("Excavator_Tracked", VehicleType.Excavator, new Vector3(-28f, 0.70f, 32f), Quaternion.Euler(0, -90, 0), excColor, excSize, 12000f);
            var excCtrl = excavator.AddComponent<ExcavatorController>();
            excCtrl.vehicleType = VehicleType.Excavator;
            SetupVehiclePhysicsAndWheels(excavator, excCtrl, 0.55f, 12000f, excColor, excSize);
            _allVehicles.Add(excCtrl);

            // 6. HARVESTER - (42, 0.80, -25)
            var harvColor = new Color(0.12f, 0.55f, 0.18f); // Combine Green
            var harvSize  = new Vector3(3.2f, 3.4f, 7.0f);
            var harvester = CreateVehicleEntity("Harvester_Combine", VehicleType.Harvester, new Vector3(42f, 0.80f, -25f), Quaternion.Euler(0, 180, 0), harvColor, harvSize, 11000f);
            var harvCtrl = harvester.AddComponent<HarvesterController>();
            harvCtrl.vehicleType = VehicleType.Harvester;
            SetupVehiclePhysicsAndWheels(harvester, harvCtrl, 0.65f, 11000f, harvColor, harvSize);
            _allVehicles.Add(harvCtrl);
        }

        private GameObject CreateVehicleEntity(string name, VehicleType type, Vector3 pos, Quaternion rot, Color bodyColor, Vector3 bodySize, float mass)
        {
            var root = new GameObject(name);
            root.transform.position = new Vector3(pos.x, Mathf.Max(pos.y, 0.75f), pos.z);
            root.transform.rotation = rot;

            // Rigidbody
            var rb = root.AddComponent<Rigidbody>();
            rb.mass = mass;
            rb.linearDamping = 0.08f;
            rb.angularDamping = 1.5f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.Continuous;

            // AudioSource
            var audio = root.AddComponent<AudioSource>();
            audio.playOnAwake = false;
            audio.loop = true;

            // Attach seated operator driver figure cleanly in cab (auto-hidden in Cockpit camera)
            HVW_SeatedDriver.AttachTo(root, type);
            audio.spatialBlend = 0.5f;

            // Main Chassis Physics Collider (elevated off the ground so it never drags against road/terrain)
            var rootCol = root.AddComponent<BoxCollider>();
            rootCol.size = new Vector3(bodySize.x * 0.85f, bodySize.y * 0.55f, bodySize.z * 0.88f);
            rootCol.center = new Vector3(0f, bodySize.y * 0.35f, 0f);

            // Empty "Model" child slot for imported 3D asset (FBX/OBJ/GLTF)
            var modelGo = new GameObject("Model");
            modelGo.transform.SetParent(root.transform, false);

            var slot = root.AddComponent<VehicleModelSlot>();
            slot.modelSlot = modelGo.transform;
            slot.vehicleType = type;

            // Step 3 — Headlights, brake lights, wheel dust
            root.AddComponent<HVW_VehicleLights>();

            return root;
        }

        private void SetupVehiclePhysicsAndWheels(GameObject root, VehicleController ctrl, float wheelRadius, float mass, Color bodyColor, Vector3 bodySize)
        {
            float halfW = bodySize.x * 0.45f;
            float halfL = bodySize.z * 0.38f;

            Vector3[] wheelOffsets = new[]
            {
                new Vector3(-halfW, 0f,  halfL), // FL
                new Vector3( halfW, 0f,  halfL), // FR
                new Vector3(-halfW, 0f, -halfL), // RL
                new Vector3( halfW, 0f, -halfL)  // RR
            };

            var wcs = new WheelCollider[4];
            var bindings = new VehicleModelSlot.WheelBinding[4];

            for (int i = 0; i < 4; i++)
            {
                var wGo = new GameObject($"WheelCollider_{i}");
                wGo.transform.SetParent(root.transform, false);
                wGo.transform.localPosition = wheelOffsets[i];

                var wc = wGo.AddComponent<WheelCollider>();
                float actualRadius = (ctrl.vehicleType == VehicleType.Tractor) ? ((i >= 2) ? 0.65f : 0.45f) : wheelRadius;
                wc.radius = actualRadius;
                wc.suspensionDistance = 0.25f;

                var spring = wc.suspensionSpring;
                spring.spring = mass * 12f;
                spring.damper = mass * 1.2f;
                spring.targetPosition = 0.5f;
                wc.suspensionSpring = spring;

                wcs[i] = wc;

                bindings[i] = new VehicleModelSlot.WheelBinding
                {
                    name = $"Wheel_{i}",
                    collider = wc,
                    mesh = null,
                    isSteer = (i < 2),
                    isDriven = (i >= 2)
                };
            }

            var slot = root.GetComponent<VehicleModelSlot>();
            if (slot != null)
            {
                slot.wheels = bindings;
            }

            ctrl.wheelColliders = wcs;
            ctrl.engineRunning = false;
            ctrl.isOccupied = false;
            ctrl.currentGear = GearState.Drive;

            if (ctrl is CarController cc)
            {
                cc.frontLeft = wcs[0];
                cc.frontRight = wcs[1];
                cc.rearLeft = wcs[2];
                cc.rearRight = wcs[3];
            }
            else if (ctrl is TruckController tk)
            {
                tk.frontLeft = wcs[0];
                tk.frontRight = wcs[1];
                tk.rearLeft = wcs[2];
                tk.rearRight = wcs[3];
            }
            else if (ctrl is TractorController tc)
            {
                tc.frontLeft = wcs[0];
                tc.frontRight = wcs[1];
                tc.rearLeft = wcs[2];
                tc.rearRight = wcs[3];
            }
            else if (ctrl is JCBController jcb)
            {
                jcb.wheelFL = wcs[0];
                jcb.wheelFR = wcs[1];
                jcb.wheelRL = wcs[2];
                jcb.wheelRR = wcs[3];
            }
            else if (ctrl is ExcavatorController exc)
            {
                exc.leftTrackWheels = new[] { wcs[0], wcs[2] };
                exc.rightTrackWheels = new[] { wcs[1], wcs[3] };
            }
            else if (ctrl is HarvesterController hc)
            {
                hc.wheelFL = wcs[0];
                hc.wheelFR = wcs[1];
                hc.wheelRL = wcs[2];
                hc.wheelRR = wcs[3];
            }

            // Build visible fallback placeholder geometry for chassis, cabin, and wheels
            BuildPlaceholderBody(root, ctrl.vehicleType, bodyColor, bodySize, slot, ctrl, wcs, wheelRadius);
        }

        private void BuildPlaceholderBody(GameObject root, VehicleType type, Color bodyColor, Vector3 bodySize, VehicleModelSlot slot, VehicleController ctrl, WheelCollider[] wcs, float wheelRadius)
        {
            var placeholderGo = new GameObject("PlaceholderVisuals");
            placeholderGo.transform.SetParent(root.transform, false);

            var vis = HVW_VisualSystem.Instance;
            Material bodyMat = new Material(HVW_VisualSystem.GetSafeShader()) { name = $"M_Placeholder_{type}" };
            var bodyTex = HVW_VisualSystem.CreateProceduralTexture(bodyColor, 32);
            if (bodyMat.HasProperty("_MainTex")) bodyMat.SetTexture("_MainTex", bodyTex);
            if (bodyMat.HasProperty("_BaseMap")) bodyMat.SetTexture("_BaseMap", bodyTex);
            if (bodyMat.HasProperty("_Color")) bodyMat.SetColor("_Color", bodyColor);
            if (bodyMat.HasProperty("_BaseColor")) bodyMat.SetColor("_BaseColor", bodyColor);

            Material darkMat = new Material(HVW_VisualSystem.GetSafeShader()) { name = "M_Placeholder_Dark" };
            var darkTex = HVW_VisualSystem.CreateProceduralTexture(new Color(0.14f, 0.16f, 0.20f), 32);
            if (darkMat.HasProperty("_MainTex")) darkMat.SetTexture("_MainTex", darkTex);
            if (darkMat.HasProperty("_BaseMap")) darkMat.SetTexture("_BaseMap", darkTex);
            if (darkMat.HasProperty("_Color")) darkMat.SetColor("_Color", new Color(0.14f, 0.16f, 0.20f));
            if (darkMat.HasProperty("_BaseColor")) darkMat.SetColor("_BaseColor", new Color(0.14f, 0.16f, 0.20f));

            Material steelMat = new Material(HVW_VisualSystem.GetSafeShader()) { name = "M_Placeholder_Steel" };
            var steelTex = HVW_VisualSystem.CreateProceduralTexture(new Color(0.25f, 0.26f, 0.28f), 32);
            if (steelMat.HasProperty("_MainTex")) steelMat.SetTexture("_MainTex", steelTex);
            if (steelMat.HasProperty("_BaseMap")) steelMat.SetTexture("_BaseMap", steelTex);
            if (steelMat.HasProperty("_Color")) steelMat.SetColor("_Color", new Color(0.25f, 0.26f, 0.28f));
            if (steelMat.HasProperty("_BaseColor")) steelMat.SetColor("_BaseColor", new Color(0.25f, 0.26f, 0.28f));

            // 1. Vehicle-specific body assemblies
            switch (type)
            {
                case VehicleType.Car:
                    CreateBox("Car_Chassis", placeholderGo.transform, new Vector3(0f, bodySize.y * 0.35f, 0f), new Vector3(bodySize.x, bodySize.y * 0.5f, bodySize.z), bodyMat);
                    CreateBox("Car_Cabin", placeholderGo.transform, new Vector3(0f, bodySize.y * 0.8f, -bodySize.z * 0.08f), new Vector3(bodySize.x * 0.85f, bodySize.y * 0.45f, bodySize.z * 0.55f), darkMat);
                    break;

                case VehicleType.Tractor:
                    CreateBox("Tractor_Hood", placeholderGo.transform, new Vector3(0f, bodySize.y * 0.38f, bodySize.z * 0.15f), new Vector3(bodySize.x * 0.65f, bodySize.y * 0.55f, bodySize.z * 0.55f), bodyMat);
                    CreateBox("Tractor_Cabin", placeholderGo.transform, new Vector3(0f, bodySize.y * 0.78f, -bodySize.z * 0.22f), new Vector3(bodySize.x * 0.82f, bodySize.y * 0.6f, bodySize.z * 0.4f), darkMat);

                    var hitchPivot = new GameObject("Hitch_Pivot");
                    hitchPivot.transform.SetParent(placeholderGo.transform, false);
                    hitchPivot.transform.localPosition = new Vector3(0f, 0.45f, -bodySize.z * 0.48f);
                    CreateBox("Hitch_Bar", hitchPivot.transform, new Vector3(0f, 0f, -0.35f), new Vector3(0.8f, 0.15f, 0.7f), steelMat);

                    // Working Plough Implement attached to Hitch
                    var ploughGo = new GameObject("Plough_Assembly");
                    ploughGo.transform.SetParent(hitchPivot.transform, false);
                    ploughGo.transform.localPosition = new Vector3(0f, 0f, -0.55f);
                    CreateBox("Plough_Beam", ploughGo.transform, new Vector3(0f, 0.05f, -0.35f), new Vector3(1.2f, 0.12f, 0.7f), steelMat);
                    for (int p = -1; p <= 1; p++)
                    {
                        CreateBox($"Plough_Blade_{p + 2}", ploughGo.transform, new Vector3(p * 0.42f, -0.28f, -0.35f - p * 0.15f), new Vector3(0.12f, 0.45f, 0.32f), steelMat);
                    }

                    slot.threePointHitch = hitchPivot.transform;
                    if (ctrl is TractorController tc)
                    {
                        tc.rearHitch = hitchPivot.transform;
                        tc.hitchArmTransform = hitchPivot.transform;
                        var ploughComp = ploughGo.AddComponent<PloughImplement>();
                        ploughComp.AttachToTractor(tc);
                    }
                    break;

                case VehicleType.Truck:
                    CreateBox("Truck_Frame", placeholderGo.transform, new Vector3(0f, bodySize.y * 0.25f, 0f), new Vector3(bodySize.x * 0.7f, bodySize.y * 0.25f, bodySize.z), steelMat);
                    CreateBox("Truck_Cab", placeholderGo.transform, new Vector3(0f, bodySize.y * 0.7f, bodySize.z * 0.32f), new Vector3(bodySize.x * 0.95f, bodySize.y * 0.65f, bodySize.z * 0.32f), bodyMat);

                    var tipperPivot = new GameObject("Tipper_Pivot");
                    tipperPivot.transform.SetParent(placeholderGo.transform, false);
                    tipperPivot.transform.localPosition = new Vector3(0f, bodySize.y * 0.42f, -bodySize.z * 0.44f);
                    CreateBox("Tipper_Bed", tipperPivot.transform, new Vector3(0f, bodySize.y * 0.28f, bodySize.z * 0.32f), new Vector3(bodySize.x, bodySize.y * 0.5f, bodySize.z * 0.62f), bodyMat);
                    slot.tipperBed = tipperPivot.transform;
                    if (ctrl is TruckController tk)
                    {
                        tk.tipperBed = tipperPivot.transform;
                    }
                    break;

                case VehicleType.JCB:
                    CreateBox("JCB_Cab", placeholderGo.transform, new Vector3(0f, bodySize.y * 0.62f, 0f), new Vector3(bodySize.x * 0.85f, bodySize.y * 0.62f, bodySize.z * 0.65f), bodyMat);

                    // Front Loader Boom & Bucket
                    var loaderBoomPivot = new GameObject("Loader_Boom_Pivot");
                    loaderBoomPivot.transform.SetParent(placeholderGo.transform, false);
                    loaderBoomPivot.transform.localPosition = new Vector3(0f, bodySize.y * 0.45f, bodySize.z * 0.35f);
                    CreateBox("Loader_Arm", loaderBoomPivot.transform, new Vector3(0f, 0f, 0.65f), new Vector3(bodySize.x * 0.8f, 0.2f, 1.3f), bodyMat);

                    var loaderBucketPivot = new GameObject("Loader_Bucket_Pivot");
                    loaderBucketPivot.transform.SetParent(loaderBoomPivot.transform, false);
                    loaderBucketPivot.transform.localPosition = new Vector3(0f, -0.05f, 1.3f);
                    CreateBox("Loader_Bucket", loaderBucketPivot.transform, new Vector3(0f, 0f, 0.15f), new Vector3(bodySize.x * 1.05f, 0.55f, 0.65f), steelMat);

                    slot.frontLoaderBoom = loaderBoomPivot.transform;
                    slot.frontLoaderBucket = loaderBucketPivot.transform;

                    // Rear Backhoe Swing, Boom, Dipper & Bucket
                    var backhoeSwingPivot = new GameObject("Backhoe_Swing_Pivot");
                    backhoeSwingPivot.transform.SetParent(placeholderGo.transform, false);
                    backhoeSwingPivot.transform.localPosition = new Vector3(0f, bodySize.y * 0.45f, -bodySize.z * 0.45f);

                    var backhoeBoomPivot = new GameObject("Backhoe_Boom_Pivot");
                    backhoeBoomPivot.transform.SetParent(backhoeSwingPivot.transform, false);
                    backhoeBoomPivot.transform.localPosition = new Vector3(0f, 0.1f, 0f);
                    CreateBox("Backhoe_Boom_Mesh", backhoeBoomPivot.transform, new Vector3(0f, 0.4f, -0.6f), new Vector3(0.35f, 0.35f, 1.3f), bodyMat);

                    var backhoeDipperPivot = new GameObject("Backhoe_Dipper_Pivot");
                    backhoeDipperPivot.transform.SetParent(backhoeBoomPivot.transform, false);
                    backhoeDipperPivot.transform.localPosition = new Vector3(0f, 0.8f, -1.2f);
                    CreateBox("Backhoe_Dipper_Mesh", backhoeDipperPivot.transform, new Vector3(0f, -0.3f, -0.4f), new Vector3(0.28f, 0.28f, 1.0f), bodyMat);

                    var backhoeBucketPivot = new GameObject("Backhoe_Bucket_Pivot");
                    backhoeBucketPivot.transform.SetParent(backhoeDipperPivot.transform, false);
                    backhoeBucketPivot.transform.localPosition = new Vector3(0f, -0.7f, -0.8f);
                    CreateBox("Backhoe_Bucket_Mesh", backhoeBucketPivot.transform, new Vector3(0f, -0.1f, 0.1f), new Vector3(0.55f, 0.45f, 0.55f), steelMat);

                    var backhoeTip = new GameObject("Bucket_Tip");
                    backhoeTip.transform.SetParent(backhoeBucketPivot.transform, false);
                    backhoeTip.transform.localPosition = new Vector3(0f, -0.3f, 0.3f);

                    slot.boomArm = backhoeBoomPivot.transform;
                    slot.stickArm = backhoeDipperPivot.transform;
                    slot.bucket = backhoeBucketPivot.transform;

                    // Stabilizer Legs
                    var stabL = new GameObject("Stabilizer_L");
                    stabL.transform.SetParent(placeholderGo.transform, false);
                    stabL.transform.localPosition = new Vector3(-bodySize.x * 0.48f, bodySize.y * 0.35f, -bodySize.z * 0.32f);
                    CreateBox("Stab_L_Leg", stabL.transform, new Vector3(0f, -0.4f, 0f), new Vector3(0.18f, 0.8f, 0.18f), steelMat);

                    var stabR = new GameObject("Stabilizer_R");
                    stabR.transform.SetParent(placeholderGo.transform, false);
                    stabR.transform.localPosition = new Vector3(bodySize.x * 0.48f, bodySize.y * 0.35f, -bodySize.z * 0.32f);
                    CreateBox("Stab_R_Leg", stabR.transform, new Vector3(0f, -0.4f, 0f), new Vector3(0.18f, 0.8f, 0.18f), steelMat);

                    if (ctrl is JCBController jcb)
                    {
                        jcb.loaderBoomTransform = loaderBoomPivot.transform;
                        jcb.loaderBucketTransform = loaderBucketPivot.transform;
                        jcb.backhoeSwingTransform = backhoeSwingPivot.transform;
                        jcb.backhoeBoomTransform = backhoeBoomPivot.transform;
                        jcb.backhoeDipperTransform = backhoeDipperPivot.transform;
                        jcb.backhoeBucketTransform = backhoeBucketPivot.transform;
                        jcb.backhoeBucketTip = backhoeTip.transform;
                        jcb.stabilizerLeft = stabL.transform;
                        jcb.stabilizerRight = stabR.transform;
                    }
                    break;

                case VehicleType.Excavator:
                    CreateBox("Excavator_Tracks", placeholderGo.transform, new Vector3(0f, bodySize.y * 0.22f, 0f), new Vector3(bodySize.x, bodySize.y * 0.32f, bodySize.z), steelMat);

                    // 360-degree Rotating Turret / Cabin
                    var cabinPivot = new GameObject("RotatingCabin_Pivot");
                    cabinPivot.transform.SetParent(placeholderGo.transform, false);
                    cabinPivot.transform.localPosition = new Vector3(0f, bodySize.y * 0.38f, 0f);
                    CreateBox("Excavator_CabinBody", cabinPivot.transform, new Vector3(0f, bodySize.y * 0.35f, -bodySize.z * 0.08f), new Vector3(bodySize.x * 0.85f, bodySize.y * 0.6f, bodySize.z * 0.75f), bodyMat);

                    // Multi-joint Articulated Excavator Arm Chain
                    var excBoomPivot = new GameObject("Excavator_Boom_Pivot");
                    excBoomPivot.transform.SetParent(cabinPivot.transform, false);
                    excBoomPivot.transform.localPosition = new Vector3(0.45f, bodySize.y * 0.42f, 0.75f);
                    CreateBox("Boom_Bar", excBoomPivot.transform, new Vector3(0f, 0.7f, 1.1f), new Vector3(0.35f, 0.35f, 2.4f), bodyMat);

                    var excStickPivot = new GameObject("Excavator_Stick_Pivot");
                    excStickPivot.transform.SetParent(excBoomPivot.transform, false);
                    excStickPivot.transform.localPosition = new Vector3(0f, 1.4f, 2.2f);
                    CreateBox("Stick_Bar", excStickPivot.transform, new Vector3(0f, -0.6f, 0.7f), new Vector3(0.30f, 0.30f, 1.6f), bodyMat);

                    var excBucketPivot = new GameObject("Excavator_Bucket_Pivot");
                    excBucketPivot.transform.SetParent(excStickPivot.transform, false);
                    excBucketPivot.transform.localPosition = new Vector3(0f, -1.2f, 1.4f);
                    CreateBox("Bucket_Tool", excBucketPivot.transform, new Vector3(0f, -0.1f, 0.2f), new Vector3(0.75f, 0.65f, 0.75f), steelMat);

                    var excBucketTip = new GameObject("Excavator_Bucket_Tip");
                    excBucketTip.transform.SetParent(excBucketPivot.transform, false);
                    excBucketTip.transform.localPosition = new Vector3(0f, -0.4f, 0.5f);

                    slot.rotatingCabin = cabinPivot.transform;
                    slot.boomArm = excBoomPivot.transform;
                    slot.stickArm = excStickPivot.transform;
                    slot.bucket = excBucketPivot.transform;

                    if (ctrl is ExcavatorController ec)
                    {
                        ec.cabinTransform = cabinPivot.transform;
                        ec.boomTransform = excBoomPivot.transform;
                        ec.stickTransform = excStickPivot.transform;
                        ec.bucketTransform = excBucketPivot.transform;
                        ec.bucketTip = excBucketTip.transform;
                    }
                    break;

                case VehicleType.Harvester:
                    CreateBox("Harvester_Body", placeholderGo.transform, new Vector3(0f, bodySize.y * 0.62f, 0f), new Vector3(bodySize.x * 0.85f, bodySize.y * 0.68f, bodySize.z * 0.85f), bodyMat);
                    CreateBox("Harvester_Cab", placeholderGo.transform, new Vector3(0f, bodySize.y * 0.95f, bodySize.z * 0.25f), new Vector3(bodySize.x * 0.7f, bodySize.y * 0.45f, bodySize.z * 0.35f), darkMat);

                    var headerPivot = new GameObject("CutterHeader_Pivot");
                    headerPivot.transform.SetParent(placeholderGo.transform, false);
                    headerPivot.transform.localPosition = new Vector3(0f, 0.4f, bodySize.z * 0.48f);
                    CreateBox("Cutter_Bar", headerPivot.transform, new Vector3(0f, 0f, 0.6f), new Vector3(bodySize.x * 1.35f, 0.5f, 0.85f), new Color(0.85f, 0.25f, 0.25f));

                    // Revolving Reel Assembly on cutting header
                    var reelPivot = new GameObject("Cutter_Reel_Pivot");
                    reelPivot.transform.SetParent(headerPivot.transform, false);
                    reelPivot.transform.localPosition = new Vector3(0f, 0.35f, 0.6f);

                    var reelAxle = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    reelAxle.name = "Reel_Axle";
                    reelAxle.transform.SetParent(reelPivot.transform, false);
                    reelAxle.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                    reelAxle.transform.localScale = new Vector3(0.12f, bodySize.x * 0.65f, 0.12f);
                    DestroyImmediate(reelAxle.GetComponent<Collider>());
                    reelAxle.GetComponent<Renderer>().sharedMaterial = steelMat;

                    for (int b = 0; b < 4; b++)
                    {
                        float angle = b * 90f;
                        var bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        bar.name = $"Reel_Paddle_{b}";
                        bar.transform.SetParent(reelPivot.transform, false);
                        float rad = angle * Mathf.Deg2Rad;
                        bar.transform.localPosition = new Vector3(0f, Mathf.Sin(rad) * 0.28f, Mathf.Cos(rad) * 0.28f);
                        bar.transform.localScale = new Vector3(bodySize.x * 1.30f, 0.04f, 0.10f);
                        DestroyImmediate(bar.GetComponent<Collider>());
                        bar.GetComponent<Renderer>().sharedMaterial = steelMat;
                    }

                    slot.cutterHeader = headerPivot.transform;
                    if (ctrl is HarvesterController hc)
                    {
                        hc.headerTransform = headerPivot.transform;
                        hc.reelTransform = reelPivot.transform;
                    }

                    // 90-Degree Swing-out Unloading Auger Pipe
                    var augerPivot = new GameObject("Auger_Pivot");
                    augerPivot.transform.SetParent(placeholderGo.transform, false);
                    augerPivot.transform.localPosition = new Vector3(-bodySize.x * 0.45f, bodySize.y * 0.88f, -0.4f);
                    CreateBox("Auger_Pipe", augerPivot.transform, new Vector3(0f, 0f, -1.5f), new Vector3(0.25f, 0.25f, 3.0f), steelMat);
                    CreateBox("Auger_Spout", augerPivot.transform, new Vector3(0f, -0.2f, -2.9f), new Vector3(0.22f, 0.35f, 0.22f), darkMat);
                    slot.unloadAuger = augerPivot.transform;
                    if (ctrl is HarvesterController hc2)
                    {
                        hc2.augerTransform = augerPivot.transform;
                    }
                    break;
            }

            // 2. Placeholder Cylinder Wheels
            var wheelsContainer = new GameObject("PlaceholderWheels");
            wheelsContainer.transform.SetParent(placeholderGo.transform, false);

            Material tireMat = (vis != null && vis.rubberTiresPBR != null)
                ? vis.rubberTiresPBR
                : new Material(HVW_VisualSystem.GetSafeShader()) { color = new Color(0.12f, 0.12f, 0.12f) };

            for (int i = 0; i < wcs.Length; i++)
            {
                var wc = wcs[i];
                if (wc == null) continue;

                float r = (type == VehicleType.Tractor) ? ((i >= 2) ? 0.65f : 0.45f) : wheelRadius;
                float width = (type == VehicleType.Truck || type == VehicleType.Harvester) ? 0.45f : 0.32f;

                // Dedicated wheel root transform synced to WheelCollider.GetWorldPose
                var wHolder = new GameObject($"PlaceholderWheel_{i}");
                wHolder.transform.SetParent(wheelsContainer.transform, false);
                wHolder.transform.localPosition = wc.transform.localPosition;

                // Cylinder mesh oriented along local wheel axle (Z=90 deg)
                var cyl = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                cyl.name = "WheelTireMesh";
                cyl.transform.SetParent(wHolder.transform, false);
                cyl.transform.localPosition = Vector3.zero;
                cyl.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                cyl.transform.localScale = new Vector3(r * 2f, width * 0.5f, r * 2f);
                cyl.GetComponent<Renderer>().sharedMaterial = tireMat;

                var c = cyl.GetComponent<Collider>();
                if (c) SafeDestroy(c);

                if (slot != null && i < slot.wheels.Length)
                {
                    slot.wheels[i].mesh = wHolder.transform;
                }

                if (ctrl is CarController cc)
                {
                    if (i == 0) cc.frontLeftMesh = wHolder.transform;
                    else if (i == 1) cc.frontRightMesh = wHolder.transform;
                    else if (i == 2) cc.rearLeftMesh = wHolder.transform;
                    else if (i == 3) cc.rearRightMesh = wHolder.transform;
                }
                else if (ctrl is TruckController tk)
                {
                    if (i == 0) tk.frontLeftMesh = wHolder.transform;
                    else if (i == 1) tk.frontRightMesh = wHolder.transform;
                    else if (i == 2) tk.rearLeftMesh = wHolder.transform;
                    else if (i == 3) tk.rearRightMesh = wHolder.transform;
                }
                else if (ctrl is TractorController tc)
                {
                    if (i == 0) tc.frontLeftMesh = wHolder.transform;
                    else if (i == 1) tc.frontRightMesh = wHolder.transform;
                    else if (i == 2) tc.rearLeftMesh = wHolder.transform;
                    else if (i == 3) tc.rearRightMesh = wHolder.transform;
                }
                else if (ctrl is JCBController jcb)
                {
                    if (i == 0) jcb.meshFL = wHolder.transform;
                    else if (i == 1) jcb.meshFR = wHolder.transform;
                    else if (i == 2) jcb.meshRL = wHolder.transform;
                    else if (i == 3) jcb.meshRR = wHolder.transform;
                }
                else if (ctrl is HarvesterController hc)
                {
                    if (i == 0) hc.meshFL = wHolder.transform;
                    else if (i == 1) hc.meshFR = wHolder.transform;
                    else if (i == 2) hc.meshRL = wHolder.transform;
                    else if (i == 3) hc.meshRR = wHolder.transform;
                }
            }

            slot.placeholderVisuals = placeholderGo;
            slot.ValidateModelPresence();

            // Strip any rogue non-wheel colliders that might have leaked into child visual components
            var rootCol = root.GetComponent<BoxCollider>();
            foreach (var col in root.GetComponentsInChildren<Collider>())
            {
                if (col != rootCol && !(col is WheelCollider))
                {
                    SafeDestroy(col);
                }
            }
        }

        private static void SafeDestroy(UnityEngine.Object obj)
        {
            if (obj == null) return;
            DestroyImmediate(obj);
        }

        private GameObject CreateBox(string name, Transform parent, Vector3 localPos, Vector3 localScale, Color color)
        {
            Material mat = new Material(HVW_VisualSystem.GetSafeShader()) { name = $"M_{name}" };
            var tex = HVW_VisualSystem.CreateProceduralTexture(color, 32);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            return CreateBox(name, parent, localPos, localScale, mat);
        }

        private GameObject CreateBox(string name, Transform parent, Vector3 localPos, Vector3 localScale, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            var c = go.GetComponent<Collider>();
            if (c) SafeDestroy(c);
            return go;
        }

        // ══════════════════════════════════════════════════════════════════════
        // 3. SMOOTH FOLLOW CAMERA SETUP
        // ══════════════════════════════════════════════════════════════════════
        private void SetupFollowCamera()
        {
            var camGo = GameObject.Find("Main Camera");
            if (camGo == null)
            {
                camGo = new GameObject("Main Camera");
                camGo.AddComponent<Camera>();
                camGo.AddComponent<AudioListener>();
            }

            _followCamera = camGo.GetComponent<HVW_FollowCamera>();
            if (_followCamera == null)
            {
                _followCamera = camGo.AddComponent<HVW_FollowCamera>();
            }

            var cam = camGo.GetComponent<Camera>();
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.fieldOfView = 60f;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 1000f;
            var mainUrp = camGo.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            if (mainUrp != null)
            {
                mainUrp.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.FastApproximateAntialiasing;
                mainUrp.renderPostProcessing = true;
            }

            // Setup Photo Camera on a separate GameObject.
            var photoCamGo  = new GameObject("PhotoCamera");
            var photoCam    = photoCamGo.AddComponent<Camera>();
            photoCam.enabled      = false;
            photoCam.clearFlags   = CameraClearFlags.Skybox;
            photoCam.fieldOfView  = 52f;
            photoCam.nearClipPlane = 0.3f;
            photoCam.farClipPlane  = 1000f;
            var photoUrp = photoCamGo.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            photoUrp.renderPostProcessing = true;
            photoUrp.renderShadows = true;
            photoUrp.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.FastApproximateAntialiasing;
            _photoCamera = photoCamGo.AddComponent<HVW_PhotoCamera>();
        }

        // ══════════════════════════════════════════════════════════════════════
        // 4. MOBILE TOUCH CONTROLS UI CANVAS
        // ══════════════════════════════════════════════════════════════════════
        private void BuildMobileUI()
        {
            var canvasGo = new GameObject("HVW_MobileCanvas");
            _mobileCanvas = canvasGo.AddComponent<Canvas>();
            _mobileCanvas.renderMode = RenderMode.ScreenSpaceOverlay;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;

            canvasGo.AddComponent<GraphicRaycaster>();

            // ── Left: Interactive Steering Wheel & Left/Right Steer Pads ──────
            var wheelGo = new GameObject("Ctrl_SteeringWheel");
            wheelGo.transform.SetParent(canvasGo.transform, false);
            var wheelRect = wheelGo.AddComponent<RectTransform>();
            wheelRect.anchorMin = new Vector2(0f, 0f);
            wheelRect.anchorMax = new Vector2(0f, 0f);
            wheelRect.anchoredPosition = new Vector2(205f, 195f);
            wheelRect.sizeDelta = new Vector2(224f, 224f);
            var wheelImg = wheelGo.AddComponent<Image>();
            wheelImg.sprite = HVW_ControlArt.GetSteeringWheelSprite();
            wheelImg.preserveAspect = true;
            wheelImg.color = Color.white;
            _steeringWheelControl = wheelGo.AddComponent<HVW_SteeringWheelControl>();

            CreateTouchButton(canvasGo, "Btn_SteerLeft", "◀ LEFT",
                new Vector2(0f, 0f), new Vector2(122f, 50f), new Vector2(124f, 48f),
                new Color(0.14f, 0.18f, 0.24f, 0.94f),
                () => { _steerLeftHeld = true; HVW_DiagnosticsOverlay.IsSteerLeftPointerDown = true; },
                () => { _steerLeftHeld = false; HVW_DiagnosticsOverlay.IsSteerLeftPointerDown = false; },
                HVW_ControlArt.GetPillSprite(), 0.94f, 16);

            CreateTouchButton(canvasGo, "Btn_SteerRight", "RIGHT ▶",
                new Vector2(0f, 0f), new Vector2(288f, 50f), new Vector2(124f, 48f),
                new Color(0.14f, 0.18f, 0.24f, 0.94f),
                () => { _steerRightHeld = true; HVW_DiagnosticsOverlay.IsSteerRightPointerDown = true; },
                () => { _steerRightHeld = false; HVW_DiagnosticsOverlay.IsSteerRightPointerDown = false; },
                HVW_ControlArt.GetPillSprite(), 0.94f, 16);

            // ── Right: ACC Pedal, STOP Pedal, Gear Shifter (F/N/R), & Park ─────
            // ACC Accelerator Pedal (far right)
            CreateTouchButton(canvasGo, "Btn_Gas", "ACC",
                new Vector2(1f, 0f), new Vector2(-96f, 130f), new Vector2(122f, 196f),
                new Color(0.90f, 0.94f, 0.90f, 0.98f),
                () => { _accelHeld = true; HVW_DiagnosticsOverlay.IsGasPointerDown = true; },
                () => { _accelHeld = false; HVW_DiagnosticsOverlay.IsGasPointerDown = false; },
                HVW_ControlArt.GetAccelPedalSprite(), 0.93f, 22);

            // STOP Service Brake Pedal
            CreateTouchButton(canvasGo, "Btn_Brake", "STOP",
                new Vector2(1f, 0f), new Vector2(-240f, 118f), new Vector2(138f, 172f),
                new Color(0.92f, 0.88f, 0.88f, 0.98f),
                () => { _brakeHeld = true; HVW_DiagnosticsOverlay.IsBrakePointerDown = true; },
                () => { _brakeHeld = false; HVW_DiagnosticsOverlay.IsBrakePointerDown = false; },
                HVW_ControlArt.GetBrakePedalSprite(), 0.93f, 22);

            // Front / Neutral / Rear Gear Shifter Gate
            BuildGearShifterPanel(canvasGo);

            // Park / Handbrake Hold Button
            CreateTouchButton(canvasGo, "Btn_Handbrake", "P\nPARK",
                new Vector2(1f, 0f), new Vector2(-494f, 68f), new Vector2(78f, 76f),
                new Color(0.75f, 0.45f, 0.10f, 0.94f),
                () => { _handbrakeHeld = true; },
                () => { _handbrakeHeld = false; },
                HVW_ControlArt.GetPillSprite(), 0.94f, 15);

            // High / Low Range Toggle Button (directly above Park button)
            _rangeButtonGo = CreateClickButton(canvasGo, "Btn_RangeToggle", "RANGE\nHIGH",
                new Vector2(1f, 0f), new Vector2(-494f, 162f), new Vector2(78f, 88f),
                new Color(0.14f, 0.56f, 0.34f, 0.96f),
                () => { ToggleActiveRange(); },
                HVW_ControlArt.GetPillSprite());
            _rangeButtonImg = _rangeButtonGo.GetComponent<Image>();
            _rangeButtonLabel = _rangeButtonGo.GetComponentInChildren<Text>();

            // Hand Throttle Vertical Slider (beside Steering Wheel)
            BuildHandThrottleSlider(canvasGo);

            // Trailer Hitch & Tip Contextual Buttons (above Steering Wheel)
            BuildTrailerHudButtons(canvasGo);

            // Dual Hydraulic Sliders (visible for JCB / Excavator boom & bucket live control)
            BuildHydraulicSlidersPanel(canvasGo);

            // Vehicle Action Button 1 (Dump Bed / Loader / Plough / Header)
            _actionButtonGo = CreateClickButton(canvasGo, "Btn_VehicleAction", "ACTION",
                new Vector2(1f, 0f), new Vector2(-96f, 286f), new Vector2(144f, 52f),
                new Color(0.92f, 0.45f, 0.12f, 0.94f),
                () => { TriggerVehicleAction(1); },
                HVW_ControlArt.GetPillSprite());
            _actionButtonLabel = _actionButtonGo.GetComponentInChildren<Text>();

            // Vehicle Action Button 2 (Digging / Slew / Auger)
            _actionButtonGo2 = CreateClickButton(canvasGo, "Btn_VehicleAction2", "ACTION 2",
                new Vector2(1f, 0f), new Vector2(-96f, 348f), new Vector2(144f, 52f),
                new Color(0.15f, 0.65f, 0.95f, 0.94f),
                () => { TriggerVehicleAction(2); },
                HVW_ControlArt.GetPillSprite());
            _actionButtonLabel2 = _actionButtonGo2.GetComponentInChildren<Text>();

            // ── Top Toolbar: Vehicle Switcher (Row 1: Y = -22f) ────────────────
            var vehicleDefs = new (string label, VehicleType type)[]
            {
                ("CAR", VehicleType.Car),
                ("TRACTOR", VehicleType.Tractor),
                ("TRUCK", VehicleType.Truck),
                ("JCB", VehicleType.JCB),
                ("EXCAV", VehicleType.Excavator),
                ("HARVEST", VehicleType.Harvester)
            };

            for (int i = 0; i < vehicleDefs.Length; i++)
            {
                int idx = i;
                float xPos = 46f + (i * 88f);
                CreateClickButton(canvasGo, $"Btn_Select_{vehicleDefs[i].type}", vehicleDefs[i].label,
                    new Vector2(0f, 1f), new Vector2(xPos, -22f), new Vector2(82f, 30f),
                    new Color(0.12f, 0.45f, 0.78f, 0.90f),
                    () => { SwitchToVehicleIndex(idx); });
            }

            // Diagnostics Button (Top-Right, Row 1, left of Settings)
            var dbgBtn = CreateClickButton(canvasGo, "Btn_ToggleDBG", "DBG",
                new Vector2(1f, 1f), new Vector2(-286f, -22f), new Vector2(56f, 30f),
                new Color(0.35f, 0.15f, 0.55f, 0.90f),
                () => { if (_diagOverlay != null) _diagOverlay.Toggle(); });
#if !DEVELOPMENT_BUILD && !UNITY_EDITOR
            // For production release, hide the DBG button by default so HUD is clean
            dbgBtn.SetActive(false);
#endif

            // Settings Button (Top-Right, Row 1)
            CreateClickButton(canvasGo, "Btn_Settings", "SETTINGS",
                new Vector2(1f, 1f), new Vector2(-212f, -22f), new Vector2(76f, 30f),
                new Color(0.25f, 0.35f, 0.45f, 0.90f),
                () => { ToggleSettingsPanel(); });

            // Camera Toggle Button (Top-Right, Row 1)
            CreateClickButton(canvasGo, "Btn_CamView", "VIEW",
                new Vector2(1f, 1f), new Vector2(-130f, -22f), new Vector2(76f, 30f),
                new Color(0.25f, 0.25f, 0.30f, 0.90f),
                () => { if (_followCamera) _followCamera.ToggleCameraMode(); });

            // Reset Vehicle Button (Top-Right, Row 1)
            CreateClickButton(canvasGo, "Btn_ResetVeh", "RESET",
                new Vector2(1f, 1f), new Vector2(-48f, -22f), new Vector2(76f, 30f),
                new Color(0.35f, 0.35f, 0.40f, 0.90f),
                () => { ResetActiveVehicle(); });

            // Top-Left Row 2: Money Economy Badge + Quick Camera + Lights (L) + Horn (H)
            var moneyPanel = new GameObject("HUD_MoneyPill");
            moneyPanel.transform.SetParent(canvasGo.transform, false);
            var moneyRect = moneyPanel.AddComponent<RectTransform>();
            moneyRect.anchorMin = new Vector2(0f, 1f);
            moneyRect.anchorMax = new Vector2(0f, 1f);
            moneyRect.anchoredPosition = new Vector2(106f, -62f);
            moneyRect.sizeDelta = new Vector2(196f, 34f);
            var moneyBg = moneyPanel.AddComponent<Image>();
            moneyBg.sprite = HVW_ControlArt.GetPillSprite();
            moneyBg.color = new Color(0.08f, 0.22f, 0.12f, 0.92f);
            int startCoins = CurrencyManager.Instance != null ? CurrencyManager.Instance.CurrentCoins : CurrencyManager.DefaultStartingMoney;
            _moneyText = CreateText(moneyPanel, "Txt_Money", $"MONEY: ₹ {startCoins:N0}", 15, TextAnchor.MiddleCenter,
                Vector2.zero, new Vector2(182f, 30f), new Color(1.0f, 0.88f, 0.25f));
            _moneyText.fontStyle = FontStyle.Bold;

            CreateClickButton(canvasGo, "Btn_QuickCam", "CAM",
                new Vector2(0f, 1f), new Vector2(246f, -62f), new Vector2(68f, 32f),
                new Color(0.18f, 0.34f, 0.56f, 0.92f),
                () => { if (_followCamera) _followCamera.ToggleCameraMode(); },
                HVW_ControlArt.GetPillSprite());

            CreateClickButton(canvasGo, "Btn_LightsToggle", "L",
                new Vector2(0f, 1f), new Vector2(316f, -62f), new Vector2(56f, 32f),
                new Color(0.86f, 0.62f, 0.14f, 0.94f),
                () => { ToggleActiveLights(); },
                HVW_ControlArt.GetPillSprite());

            CreateClickButton(canvasGo, "Btn_Horn", "H",
                new Vector2(0f, 1f), new Vector2(378f, -62f), new Vector2(56f, 32f),
                new Color(0.74f, 0.24f, 0.16f, 0.94f),
                () => { HonkActiveVehicle(); },
                HVW_ControlArt.GetPillSprite());

            // Top-Right Green Digital Status LCD Panel (matching reference gameplay HUD)
            var lcdPanel = new GameObject("HUD_DigitalLCD");
            lcdPanel.transform.SetParent(canvasGo.transform, false);
            var lcdRect = lcdPanel.AddComponent<RectTransform>();
            lcdRect.anchorMin = new Vector2(1f, 1f);
            lcdRect.anchorMax = new Vector2(1f, 1f);
            lcdRect.anchoredPosition = new Vector2(-172f, -104f);
            lcdRect.sizeDelta = new Vector2(320f, 108f);
            var lcdImg = lcdPanel.AddComponent<Image>();
            lcdImg.sprite = HVW_ControlArt.GetDigitalLcdSprite();
            lcdImg.color = Color.white;

            _lcdVehicleTitleText = CreateText(lcdPanel, "Txt_LcdTitle", "CAR (SUV)", 13, TextAnchor.MiddleLeft,
                new Vector2(0f, 37f), new Vector2(292f, 20f), new Color(0.68f, 1f, 0.62f));
            _lcdVehicleTitleText.fontStyle = FontStyle.Bold;
            _lcdSpeedRpmText = CreateText(lcdPanel, "Txt_LcdSpeedRpm", "SPEED: 00 KM/H   |   RPM: 850", 14, TextAnchor.MiddleLeft,
                new Vector2(0f, 14f), new Vector2(292f, 22f), new Color(0.42f, 1f, 0.48f));
            _lcdSpeedRpmText.fontStyle = FontStyle.Bold;
            _lcdDirRangeText = CreateText(lcdPanel, "Txt_LcdDirRange", "DIR: FORWARD   |   RANGE: HIGH", 13, TextAnchor.MiddleLeft,
                new Vector2(0f, -11f), new Vector2(292f, 22f), new Color(0.82f, 0.98f, 0.64f));
            _lcdSubStatusText = CreateText(lcdPanel, "Txt_LcdStatus", "DRIVE TO FIELD, GARAGE OR SUGAR MILL", 11, TextAnchor.MiddleLeft,
                new Vector2(0f, -35f), new Vector2(292f, 20f), new Color(0.65f, 0.92f, 0.72f));

            // Photo Camera Button cleanly left of Digital LCD
            CreateClickButton(canvasGo, "Btn_PhotoCam", "PHOTO",
                new Vector2(1f, 1f), new Vector2(-378f, -22f), new Vector2(76f, 30f),
                new Color(0.20f, 0.65f, 0.35f, 0.90f),
                () => { TogglePhotoCamera(); });

            // Reward / Status Toast Banner
            _toastPanel = new GameObject("HUD_Toast");
            _toastPanel.transform.SetParent(canvasGo.transform, false);
            var toastRect = _toastPanel.AddComponent<RectTransform>();
            toastRect.anchorMin = new Vector2(0.5f, 1f);
            toastRect.anchorMax = new Vector2(0.5f, 1f);
            toastRect.anchoredPosition = new Vector2(0f, -134f);
            toastRect.sizeDelta = new Vector2(460f, 36f);
            var toastImg = _toastPanel.AddComponent<Image>();
            toastImg.sprite = HVW_ControlArt.GetPillSprite();
            toastImg.color = new Color(0.10f, 0.45f, 0.22f, 0.95f);
            _toastText = CreateText(_toastPanel, "Txt_Toast", "", 15, TextAnchor.MiddleCenter,
                Vector2.zero, new Vector2(440f, 32f), new Color(1f, 0.95f, 0.55f));
            _toastText.fontStyle = FontStyle.Bold;
            _toastPanel.SetActive(false);

            if (CurrencyManager.Instance != null)
            {
                CurrencyManager.Instance.OnCoinsChanged += HandleMoneyChanged;
                CurrencyManager.Instance.OnMoneyEarned += HandleMoneyToast;
            }

            // ── Speedometer & Dashboard HUD (Row 2: Y = -76f, strictly below Row 1) ───
            var hudPanel = new GameObject("HUD_Dashboard");
            hudPanel.transform.SetParent(canvasGo.transform, false);
            var hudRect = hudPanel.AddComponent<RectTransform>();
            hudRect.anchorMin = new Vector2(0.5f, 1f);
            hudRect.anchorMax = new Vector2(0.5f, 1f);
            hudRect.anchoredPosition = new Vector2(0f, -76f);
            hudRect.sizeDelta = new Vector2(300f, 68f);
            var hudImg = hudPanel.AddComponent<Image>();
            hudImg.color = new Color(0.08f, 0.08f, 0.10f, 0.85f);

            _speedometerText = CreateText(hudPanel, "Txt_Speed", "0 KM/H", 20, TextAnchor.MiddleCenter, new Vector2(0f, 16f), new Vector2(280f, 24f), Color.white);
            _gearText        = CreateText(hudPanel, "Txt_Gear", "GEAR: D1", 12, TextAnchor.MiddleCenter, new Vector2(-75f, -6f), new Vector2(110f, 18f), new Color(0.4f, 0.85f, 1f));
            _vehicleNameText = CreateText(hudPanel, "Txt_VehName", "Car (SUV)", 12, TextAnchor.MiddleCenter, new Vector2(75f, -6f), new Vector2(145f, 20f), new Color(1f, 0.85f, 0.3f));
            var stampText = CreateText(hudPanel, "Txt_BuildStamp", HVW_BuildInfo.FullStamp, 10, TextAnchor.MiddleCenter, new Vector2(0f, -24f), new Vector2(290f, 16f), new Color(0.75f, 0.75f, 0.75f));
            var stampBtn = stampText.gameObject.AddComponent<Button>();
            stampBtn.transition = Selectable.Transition.None;
            stampBtn.onClick.AddListener(() => { if (_diagOverlay != null) _diagOverlay.Toggle(); });

            // Initialize Diagnostics Overlay UI
            if (_diagOverlay != null)
            {
                _diagOverlay.InitializeUI(canvasGo);
            }

            // Build Settings Modal Dialog
            BuildSettingsModal(canvasGo);
        }

        private void BuildSettingsModal(GameObject canvasGo)
        {
            _settingsModalPanel = new GameObject("Panel_SettingsModal");
            _settingsModalPanel.transform.SetParent(canvasGo.transform, false);
            var rect = _settingsModalPanel.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(560f, 380f);

            var bgImg = _settingsModalPanel.AddComponent<Image>();
            bgImg.color = new Color(0.10f, 0.12f, 0.16f, 0.96f);

            // Title
            CreateText(_settingsModalPanel, "Txt_SettingsTitle", "⚙️ GRAPHICS & PERFORMANCE SETTINGS", 20, TextAnchor.MiddleCenter, new Vector2(0f, 150f), new Vector2(520f, 36f), Color.white);

            // Graphics Quality Section
            CreateText(_settingsModalPanel, "Lbl_GfxQuality", "GRAPHICS QUALITY:", 16, TextAnchor.MiddleLeft, new Vector2(-120f, 95f), new Vector2(260f, 28f), new Color(0.4f, 0.85f, 1f));
            int curQIdx = QualitySettings.GetQualityLevel();
            string qName = (curQIdx >= 0 && curQIdx < QualitySettings.names.Length) ? QualitySettings.names[curQIdx] : $"Tier {curQIdx}";
            _gfxQualityStatusText = CreateText(_settingsModalPanel, "Txt_QualityStatus", $"CURRENT: {qName}", 14, TextAnchor.MiddleRight, new Vector2(140f, 95f), new Vector2(220f, 28f), new Color(1f, 0.85f, 0.3f));

            CreateClickButton(_settingsModalPanel, "Btn_Quality_Low", "LOW", new Vector2(0.5f, 0.5f), new Vector2(-180f, 50f), new Vector2(110f, 38f), new Color(0.20f, 0.45f, 0.25f, 0.90f), () => SetGraphicsQuality(0));
            CreateClickButton(_settingsModalPanel, "Btn_Quality_Medium", "MEDIUM", new Vector2(0.5f, 0.5f), new Vector2(-60f, 50f), new Vector2(110f, 38f), new Color(0.20f, 0.40f, 0.65f, 0.90f), () => SetGraphicsQuality(1));
            CreateClickButton(_settingsModalPanel, "Btn_Quality_High", "HIGH", new Vector2(0.5f, 0.5f), new Vector2(60f, 50f), new Vector2(110f, 38f), new Color(0.25f, 0.35f, 0.70f, 0.90f), () => SetGraphicsQuality(2));
            CreateClickButton(_settingsModalPanel, "Btn_Quality_Ultra", "ULTRA", new Vector2(0.5f, 0.5f), new Vector2(180f, 50f), new Vector2(110f, 38f), new Color(0.55f, 0.25f, 0.55f, 0.90f), () => SetGraphicsQuality(3));

            // FPS Cap Section
            CreateText(_settingsModalPanel, "Lbl_FPSCap", "FRAME RATE CAP:", 16, TextAnchor.MiddleLeft, new Vector2(-120f, -10f), new Vector2(260f, 28f), new Color(0.4f, 0.85f, 1f));
            string curFpsText = Application.targetFrameRate > 0 ? $"{Application.targetFrameRate} FPS" : "UNCAPPED";
            _fpsCapStatusText = CreateText(_settingsModalPanel, "Txt_FPSStatus", $"CURRENT: {curFpsText}", 14, TextAnchor.MiddleRight, new Vector2(140f, -10f), new Vector2(220f, 28f), new Color(1f, 0.85f, 0.3f));

            CreateClickButton(_settingsModalPanel, "Btn_FPS_30", "30 FPS (Battery)", new Vector2(0.5f, 0.5f), new Vector2(-160f, -55f), new Vector2(140f, 38f), new Color(0.20f, 0.45f, 0.25f, 0.90f), () => SetFPSCap(30));
            CreateClickButton(_settingsModalPanel, "Btn_FPS_60", "60 FPS (Smooth)", new Vector2(0.5f, 0.5f), new Vector2(0f, -55f), new Vector2(140f, 38f), new Color(0.20f, 0.40f, 0.65f, 0.90f), () => SetFPSCap(60));
            CreateClickButton(_settingsModalPanel, "Btn_FPS_Uncapped", "UNCAPPED", new Vector2(0.5f, 0.5f), new Vector2(160f, -55f), new Vector2(140f, 38f), new Color(0.55f, 0.35f, 0.15f, 0.90f), () => SetFPSCap(-1));

            // Close Button
            CreateClickButton(_settingsModalPanel, "Btn_CloseSettings", "✕ CLOSE", new Vector2(0.5f, 0.5f), new Vector2(0f, -135f), new Vector2(180f, 42f), new Color(0.75f, 0.20f, 0.20f, 0.95f), () => ToggleSettingsPanel());

            _settingsModalPanel.SetActive(false);
        }

        public void ToggleSettingsPanel()
        {
            if (_settingsModalPanel != null)
            {
                bool active = !_settingsModalPanel.activeSelf;
                _settingsModalPanel.SetActive(active);
                if (active) UpdateSettingsLabels();
            }
        }

        public void SetGraphicsQuality(int level)
        {
            var mgr = GraphicsSettingsManager.Instance;
            if (mgr != null)
            {
                mgr.ApplyQuality((HeavyVehiclesWorld.Systems.QualityLevel)level);
            }
            else
            {
                int targetQuality = level switch
                {
                    0 => 1, // Low
                    1 => 2, // Medium
                    2 => 3, // High
                    3 => 5, // Ultra
                    _ => 3
                };
                QualitySettings.SetQualityLevel(targetQuality, true);
                PlayerPrefs.SetInt("Settings_GraphicsQuality", level);
            }

            PlayerPrefs.SetInt("GFX_Quality_UserOverride", 1);
            PlayerPrefs.Save();

            UpdateSettingsLabels();
            Debug.Log($"[Settings] Graphics Quality changed to tier {level} (QualityLevel: {QualitySettings.names[QualitySettings.GetQualityLevel()]})");
        }

        public void SetFPSCap(int fps)
        {
            Application.targetFrameRate = fps;
            var mgr = GraphicsSettingsManager.Instance;
            if (mgr != null)
            {
                FPSCap cap = fps switch
                {
                    30 => FPSCap.Cap30,
                    60 => FPSCap.Cap60,
                    _  => FPSCap.Uncapped
                };
                mgr.SetFPSCap(cap);
            }
            else
            {
                PlayerPrefs.SetInt("Settings_FPSCap", fps);
                PlayerPrefs.Save();
            }

            UpdateSettingsLabels();
            Debug.Log($"[Settings] Target frame rate changed to: {(fps > 0 ? fps + " FPS" : "Uncapped")}");
        }

        private void UpdateSettingsLabels()
        {
            if (_gfxQualityStatusText != null)
            {
                int qIdx = QualitySettings.GetQualityLevel();
                string qName = (qIdx >= 0 && qIdx < QualitySettings.names.Length) ? QualitySettings.names[qIdx] : $"Tier {qIdx}";
                _gfxQualityStatusText.text = $"CURRENT: {qName}";
            }
            if (_fpsCapStatusText != null)
            {
                string fpsText = Application.targetFrameRate > 0 ? $"{Application.targetFrameRate} FPS" : "UNCAPPED";
                _fpsCapStatusText.text = $"CURRENT: {fpsText}";
            }
        }

        private Text CreateText(GameObject parent, string name, string text, int fontSize, TextAnchor alignment, Vector2 pos, Vector2 size, Color col)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent.transform, false);
            var rect = go.AddComponent<RectTransform>();
            rect.anchoredPosition = pos;
            rect.sizeDelta = size;
            var t = go.AddComponent<Text>();
            t.text = text;
            t.fontSize = fontSize;
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = 8;
            t.resizeTextMaxSize = fontSize;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            t.alignment = alignment;
            t.color = col;
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (t.font == null) t.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            return t;
        }

        private void BuildGearShifterPanel(GameObject canvasGo)
        {
            var panelGo = new GameObject("Panel_GearShifter");
            panelGo.transform.SetParent(canvasGo.transform, false);
            var panelRect = panelGo.AddComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(1f, 0f);
            panelRect.anchorMax = new Vector2(1f, 0f);
            panelRect.anchoredPosition = new Vector2(-384f, 132f);
            panelRect.sizeDelta = new Vector2(118f, 212f);

            var panelImg = panelGo.AddComponent<Image>();
            panelImg.sprite = HVW_ControlArt.GetGearPanelSprite();
            panelImg.color = Color.white;

            CreateText(panelGo, "Txt_GearHeader", "GEAR", 12, TextAnchor.MiddleCenter,
                new Vector2(0f, 88f), new Vector2(100f, 20f), new Color(0.68f, 0.78f, 0.90f));

            var frontGo = CreateClickButton(panelGo, "Btn_GearFront", "F  FRONT",
                new Vector2(0.5f, 0.5f), new Vector2(0f, 50f), new Vector2(100f, 50f),
                new Color(0.14f, 0.74f, 0.42f, 0.98f),
                () => { SetActiveGear(GearState.Drive); },
                HVW_ControlArt.GetPillSprite());
            _gearFrontImg = frontGo.GetComponent<Image>();
            _gearFrontTxt = frontGo.GetComponentInChildren<Text>();

            var neutralGo = CreateClickButton(panelGo, "Btn_GearNeutral", "N  NEUTRAL",
                new Vector2(0.5f, 0.5f), new Vector2(0f, -6f), new Vector2(100f, 46f),
                new Color(0.16f, 0.20f, 0.26f, 0.92f),
                () => { SetActiveGear(GearState.Neutral); },
                HVW_ControlArt.GetPillSprite());
            _gearNeutralImg = neutralGo.GetComponent<Image>();
            _gearNeutralTxt = neutralGo.GetComponentInChildren<Text>();

            var rearGo = CreateClickButton(panelGo, "Btn_GearRear", "R  REAR",
                new Vector2(0.5f, 0.5f), new Vector2(0f, -62f), new Vector2(100f, 50f),
                new Color(0.16f, 0.20f, 0.26f, 0.92f),
                () => { SetActiveGear(GearState.Reverse); },
                HVW_ControlArt.GetPillSprite());
            _gearRearImg = rearGo.GetComponent<Image>();
            _gearRearTxt = rearGo.GetComponentInChildren<Text>();

            RefreshGearButtonsUI();
        }

        public void SetActiveGear(GearState gear)
        {
            if (_activeVehicle == null) return;
            _activeVehicle.SetGear(gear);
            if (_activeVehicle.rb != null && _activeVehicle.rb.IsSleeping())
                _activeVehicle.rb.WakeUp();
            RefreshGearButtonsUI();
            UpdateHUD();
        }

        private void RefreshGearButtonsUI()
        {
            GearState active = _activeVehicle != null ? _activeVehicle.currentGear : GearState.Drive;
            _lastHudGear = active;

            ApplyGearPillStyle(_gearFrontImg, _gearFrontTxt, active == GearState.Drive,
                new Color(0.12f, 0.72f, 0.38f, 0.98f));
            ApplyGearPillStyle(_gearNeutralImg, _gearNeutralTxt, active == GearState.Neutral,
                new Color(0.88f, 0.58f, 0.10f, 0.98f));
            ApplyGearPillStyle(_gearRearImg, _gearRearTxt, active == GearState.Reverse,
                new Color(0.86f, 0.22f, 0.20f, 0.98f));
        }

        private static void ApplyGearPillStyle(Image img, Text txt, bool selected, Color activeCol)
        {
            Color inactiveCol = new Color(0.16f, 0.20f, 0.26f, 0.92f);
            if (img != null) img.color = selected ? activeCol : inactiveCol;
            if (txt != null) txt.color = selected ? Color.white : new Color(0.68f, 0.74f, 0.82f, 0.90f);
        }

        private void CreateTouchButton(GameObject parent, string name, string label, Vector2 anchor, Vector2 pos, Vector2 size, Color col, System.Action onDown, System.Action onUp, Sprite customSprite = null, float pressScale = 0.94f, int fontSize = 20)
        {
            var btnGo = new GameObject(name);
            btnGo.transform.SetParent(parent.transform, false);
            var rect = btnGo.AddComponent<RectTransform>();
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.anchoredPosition = pos;
            rect.sizeDelta = size;

            var img = btnGo.AddComponent<Image>();
            if (customSprite != null) img.sprite = customSprite;
            img.color = col;

            var txtGo = new GameObject("Label");
            txtGo.transform.SetParent(btnGo.transform, false);
            var txtRect = txtGo.AddComponent<RectTransform>();
            txtRect.anchorMin = Vector2.zero;
            txtRect.anchorMax = Vector2.one;
            txtRect.offsetMin = Vector2.zero;
            txtRect.offsetMax = Vector2.zero;
            var t = txtGo.AddComponent<Text>();
            t.text = label;
            t.fontSize = fontSize;
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = 10;
            t.resizeTextMaxSize = fontSize;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            t.fontStyle = FontStyle.Bold;
            t.alignment = TextAnchor.MiddleCenter;
            t.color = Color.white;
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (t.font == null) t.font = Resources.GetBuiltinResource<Font>("Arial.ttf");

            var outline = txtGo.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.75f);
            outline.effectDistance = new Vector2(1.4f, -1.4f);

            var trigger = btnGo.AddComponent<EventTrigger>();

            Color pressedCol = new Color(Mathf.Min(1f, col.r * 1.25f), Mathf.Min(1f, col.g * 1.25f), Mathf.Min(1f, col.b * 1.25f), 1f);

            var entryDown = new EventTrigger.Entry { eventID = EventTriggerType.PointerDown };
            entryDown.callback.AddListener((data) => { onDown(); img.color = pressedCol; rect.localScale = Vector3.one * pressScale; });
            trigger.triggers.Add(entryDown);

            var entryUp = new EventTrigger.Entry { eventID = EventTriggerType.PointerUp };
            entryUp.callback.AddListener((data) => { onUp(); img.color = col; rect.localScale = Vector3.one; });
            trigger.triggers.Add(entryUp);

            var entryExit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
            entryExit.callback.AddListener((data) => { onUp(); img.color = col; rect.localScale = Vector3.one; });
            trigger.triggers.Add(entryExit);
        }

        private GameObject CreateClickButton(GameObject parent, string name, string label, Vector2 anchor, Vector2 pos, Vector2 size, Color col, System.Action onClick, Sprite customSprite = null)
        {
            var btnGo = new GameObject(name);
            btnGo.transform.SetParent(parent.transform, false);
            var rect = btnGo.AddComponent<RectTransform>();
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.anchoredPosition = pos;
            rect.sizeDelta = size;

            var img = btnGo.AddComponent<Image>();
            if (customSprite != null) img.sprite = customSprite;
            img.color = col;

            var btn = btnGo.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(() => onClick());

            var txtGo = new GameObject("Label");
            txtGo.transform.SetParent(btnGo.transform, false);
            var txtRect = txtGo.AddComponent<RectTransform>();
            txtRect.anchorMin = Vector2.zero;
            txtRect.anchorMax = Vector2.one;
            txtRect.offsetMin = Vector2.zero;
            txtRect.offsetMax = Vector2.zero;
            var t = txtGo.AddComponent<Text>();
            t.text = label;
            t.fontSize = 15;
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = 9;
            t.resizeTextMaxSize = 15;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            t.fontStyle = FontStyle.Bold;
            t.alignment = TextAnchor.MiddleCenter;
            t.color = Color.white;
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (t.font == null) t.font = Resources.GetBuiltinResource<Font>("Arial.ttf");

            return btnGo;
        }

        // ══════════════════════════════════════════════════════════════════════
        // 5. INPUT & HUD UPDATE
        // ══════════════════════════════════════════════════════════════════════
        private void HandleMobileInputSmoothing()
        {
            float dt = Time.deltaTime > 0.0001f ? Time.deltaTime : Time.fixedDeltaTime;
            if (dt <= 0.0001f) dt = 0.02f;

            // Combine interactive steering wheel drag + left/right steer pads cleanly
            float targetSteer = 0f;
            bool wheelHeld = _steeringWheelControl != null && _steeringWheelControl.IsHeld;
            if (wheelHeld) targetSteer += _steeringWheelControl.SteerOutput;
            if (_steerLeftHeld) targetSteer -= 1f;
            if (_steerRightHeld) targetSteer += 1f;
            targetSteer = Mathf.Clamp(targetSteer, -1f, 1f);

            float steerSpeed = wheelHeld ? 14f : ((_steerLeftHeld || _steerRightHeld) ? 5.5f : 6.5f);
            _currentSteer = Mathf.MoveTowards(_currentSteer, targetSteer, dt * steerSpeed);

            // Sync visual steering wheel rotation with touch OR keyboard steering
            float visualSteer = (Mathf.Abs(_currentSteer) > 0.01f || wheelHeld || _steerLeftHeld || _steerRightHeld)
                ? _currentSteer
                : InputManagerProxy.Steer;
            if (_steeringWheelControl != null)
            {
                _steeringWheelControl.SetVisualSteer(visualSteer);
            }

            // Throttle & Brake smoothing (supports both foot pedal AND Cruise Hand Throttle slider)
            float pedalThrottle = _accelHeld ? 1f : 0f;
            _currentThrottle = Mathf.MoveTowards(_currentThrottle, pedalThrottle, dt * 6f);
            float effectiveThrottle = _brakeHeld ? 0f : Mathf.Clamp01(Mathf.Max(_currentThrottle, _handThrottle));
            float targetBrake = _brakeHeld ? 1f : 0f;
            _currentBrake = Mathf.MoveTowards(_currentBrake, targetBrake, dt * 8f);

            float hb = _handbrakeHeld ? 1f : 0f;

            // Push into InputManagerProxy
            InputManagerProxy.MobileThrottle = effectiveThrottle;
            InputManagerProxy.MobileBrake = _currentBrake;
            InputManagerProxy.MobileSteer = _currentSteer;
            InputManagerProxy.MobileHandBrake = hb;

            // Push into InputManager if present
            if (InputManager.Instance != null)
            {
                InputManager.Instance.MobileThrottle = effectiveThrottle;
                InputManager.Instance.MobileBrake = _currentBrake;
                InputManager.Instance.MobileSteer = _currentSteer;
                InputManager.Instance.MobileHandbrake = hb;
                InputManager.Instance.MobileLeftJoystick = new Vector2(_currentSteer, effectiveThrottle - _currentBrake);
            }
        }

        private void UpdateHUD()
        {
            if (_activeVehicle == null) return;

            float speedKmh = 0f;
            if (_activeVehicle.rb != null)
                speedKmh = _activeVehicle.rb.linearVelocity.magnitude * 3.6f;

            if (_speedometerText != null)
                _speedometerText.text = $"{Mathf.RoundToInt(speedKmh)} KM/H";

            if (_activeVehicle.currentGear != _lastHudGear)
            {
                RefreshGearButtonsUI();
            }

            if (_gearText != null)
            {
                if (_activeVehicle.currentGear == GearState.Reverse)
                {
                    _gearText.text = "GEAR: REAR (R)";
                    _gearText.color = new Color(1.0f, 0.36f, 0.32f);
                }
                else if (_activeVehicle.currentGear == GearState.Neutral)
                {
                    _gearText.text = "GEAR: NEUTRAL";
                    _gearText.color = new Color(1.0f, 0.78f, 0.22f);
                }
                else
                {
                    string gearSuffix = "";
                    if (_activeVehicle is CarController cc && cc.currentGearIndex >= 2)
                        gearSuffix = $" D{cc.currentGearIndex - 1}";
                    else if (_activeVehicle is TruckController tk && tk.currentGearIndex >= 2)
                        gearSuffix = $" D{tk.currentGearIndex - 1}";
                    _gearText.text = $"GEAR: FRONT{gearSuffix}";
                    _gearText.color = new Color(0.28f, 0.92f, 0.56f);
                }
            }

            if (_vehicleNameText != null)
            {
                string baseName = _activeVehicle.vehicleType switch
                {
                    VehicleType.Car => "Car (SUV)",
                    VehicleType.Tractor => "Tractor (Agri)",
                    VehicleType.Truck => "Truck (Tipper)",
                    VehicleType.JCB => "JCB (Backhoe)",
                    VehicleType.Excavator => "Excavator",
                    VehicleType.Harvester => "Harvester",
                    _ => _activeVehicle.VehicleName
                };

                if (_activeVehicle is HarvesterController hc)
                    _vehicleNameText.text = $"{baseName} | {hc.grainLevel:F0}%";
                else if (_activeVehicle is ExcavatorController ec)
                    _vehicleNameText.text = $"{baseName} | {ec.currentSoilVolume:P0}";
                else if (_activeVehicle is JCBController jcb)
                    _vehicleNameText.text = $"{baseName} | {jcb.soilPayload:P0}";
                else if (_activeVehicle is TruckController tk)
                    _vehicleNameText.text = $"{baseName} | {tk.currentPayload:F0}kg";
                else
                    _vehicleNameText.text = baseName;
            }

            // Update Green Digital LCD Monitor (Top-Right)
            if (_lcdVehicleTitleText != null)
                _lcdVehicleTitleText.text = _activeVehicle.vehicleType.ToString().ToUpperInvariant();
            if (_lcdSpeedRpmText != null)
            {
                int rpm = Mathf.Max(650, Mathf.RoundToInt(_activeVehicle.engineRPM));
                _lcdSpeedRpmText.text = $"SPEED: {Mathf.RoundToInt(speedKmh):00} KM/H   |   RPM: {rpm}";
            }
            if (_lcdDirRangeText != null)
                _lcdDirRangeText.text = $"DIR: {_activeVehicle.DirectionLabel}   |   RANGE: {_activeVehicle.RangeLabel}";

            if (_lcdSubStatusText != null)
            {
                var attached = HVW_TowableTrailer.GetAttachedChain(_activeVehicle);
                if (attached.Count > 0)
                {
                    float tons = 0f;
                    foreach (var tr in attached) if (tr != null) tons += tr.CargoTons;
                    _lcdSubStatusText.text = $"TOWING {attached.Count}x TRAILER ({tons:F1}t) -> SUGAR MILL";
                }
                else if (HVW_TowableTrailer.FindNearestAttachable(_activeVehicle) != null)
                {
                    _lcdSubStatusText.text = "TRAILER NEARBY — TAP HITCH BUTTON";
                }
                else if (_activeVehicle is HarvesterController hvc)
                {
                    _lcdSubStatusText.text = $"HARVEST GRAIN TANK: {hvc.grainLevel:F0}%";
                }
                else
                {
                    _lcdSubStatusText.text = "DRIVE TO FIELD, GARAGE OR SUGAR MILL";
                }
            }

            // Refresh Range button color/label + contextual Trailer Hitch/Tip buttons + Toast timeout
            RefreshRangeButtonUI();
            RefreshTrailerHudButtons();

            if (_toastPanel != null && _toastPanel.activeSelf && Time.time > _toastHideTime)
                _toastPanel.SetActive(false);
        }

        public void SelectVehicle(VehicleController vc)
        {
            if (vc == null) return;

            // Safely park and silence ALL other vehicles so only the driven vehicle runs
            foreach (var v in _allVehicles)
            {
                if (v == null || v == vc) continue;
                v.isOccupied = false;
                v.engineRunning = false;
                v.throttleInput = 0f;
                v.brakeInput = 0f;
                if (v.wheelColliders != null)
                {
                    foreach (var wc in v.wheelColliders)
                    {
                        if (wc == null) continue;
                        wc.motorTorque = 0f;
                        wc.steerAngle  = 0f;
                        wc.brakeTorque = 15000f;
                    }
                }
                foreach (var src in v.GetComponentsInChildren<AudioSource>())
                {
                    if (src != null && src.isPlaying) src.Stop();
                }
            }

            _activeVehicle = vc;
            _activeVehicle.engineRunning = true;
            _activeVehicle.isOccupied = true;
            _activeVehicle.currentGear = GearState.Drive;
            _activeVehicle.throttleInput = 0f;
            _activeVehicle.brakeInput = 0f;

            if (_activeVehicle is JCBController jcbCtrl)
            {
                jcbCtrl.RetractStabilizers();
            }

            if (_activeVehicle.rb != null && _activeVehicle.rb.IsSleeping())
            {
                _activeVehicle.rb.WakeUp();
            }

            if (_followCamera != null)
            {
                _followCamera.SetTarget(_activeVehicle.transform);
                _followCamera.currentMode = HVW_FollowCamera.ViewMode.ThirdPerson;
            }

            // If photo camera is active, re-target it to new vehicle
            if (_photoCamera != null && _photoCamera.IsActive)
            {
                _photoCamera.Activate(_activeVehicle.transform);
            }

            // Reset touch input state so new vehicle starts clean
            _currentSteer = 0f;
            _currentThrottle = 0f;
            _currentBrake = 0f;
            _handThrottle = 0f;
            if (_handThrottleSlider != null) _handThrottleSlider.SetValueWithoutNotify(0f);
            _steerLeftHeld = false;
            _steerRightHeld = false;
            _accelHeld = false;
            _brakeHeld = false;
            _handbrakeHeld = false;
            if (_steeringWheelControl != null)
                _steeringWheelControl.ForceReset();

            if (GameManager.Instance != null)
            {
                GameManager.Instance.SwitchVehicle(_activeVehicle);
            }

            UpdateActionUI();
            RefreshGearButtonsUI();
            RefreshRangeButtonUI();
            RefreshHydraulicSlidersVisibility();
            RefreshTrailerHudButtons();
            UpdateHUD();
        }

        private void TriggerVehicleAction(int buttonIndex = 1)
        {
            if (_activeVehicle == null) return;
            if (_activeVehicle is TruckController tk)
            {
                tk.ToggleDumping();
                UpdateActionUI();
            }
            else if (_activeVehicle is TractorController tc)
            {
                tc.ToggleHitch();
                UpdateActionUI();
            }
            else if (_activeVehicle is JCBController jcb)
            {
                if (buttonIndex == 1)
                {
                    jcb.ToggleFrontLoader();
                }
                else
                {
                    jcb.TriggerDigStroke();
                }
                UpdateActionUI();
            }
            else if (_activeVehicle is ExcavatorController ec)
            {
                if (buttonIndex == 1)
                {
                    if (ec.currentSoilVolume > 0.05f)
                        ec.DumpSoil();
                    else
                        ec.TriggerDigStroke();
                }
                else
                {
                    ec.SlewCabinStep(1f);
                }
                UpdateActionUI();
            }
            else if (_activeVehicle is HarvesterController hc)
            {
                if (buttonIndex == 1)
                {
                    hc.RaiseLowerHeader(!hc.headerLowered);
                }
                else
                {
                    hc.ToggleAuger();
                }
                UpdateActionUI();
            }
        }

        private void UpdateActionUI()
        {
            if (_actionButtonGo == null || _activeVehicle == null) return;

            if (_activeVehicle is TruckController tk)
            {
                _actionButtonGo.SetActive(true);
                if (_actionButtonLabel != null)
                    _actionButtonLabel.text = tk.isDumping ? "🚛 LOWER\nBED" : "🚛 DUMP\nBED";
                if (_actionButtonGo2 != null) _actionButtonGo2.SetActive(false);
            }
            else if (_activeVehicle is TractorController tc)
            {
                _actionButtonGo.SetActive(true);
                if (_actionButtonLabel != null)
                    _actionButtonLabel.text = (tc.hitchPosition < 0.5f) ? "🚜 RAISE\nPLOUGH" : "🚜 LOWER\nPLOUGH";
                if (_actionButtonGo2 != null) _actionButtonGo2.SetActive(false);
            }
            else if (_activeVehicle is JCBController jcb)
            {
                _actionButtonGo.SetActive(true);
                if (_actionButtonLabel != null)
                    _actionButtonLabel.text = jcb.isLoaderRaised ? "🏗️ LOWER\nLOADER" : "🏗️ RAISE\nLOADER";

                if (_actionButtonGo2 != null)
                {
                    _actionButtonGo2.SetActive(true);
                    if (_actionButtonLabel2 != null)
                        _actionButtonLabel2.text = "⛏️ DIG\nSTROKE";
                }
            }
            else if (_activeVehicle is ExcavatorController ec)
            {
                _actionButtonGo.SetActive(true);
                if (_actionButtonLabel != null)
                    _actionButtonLabel.text = (ec.currentSoilVolume > 0.05f) ? "🪣 DUMP\nSOIL" : "⛏️ DIG\nSTROKE";

                if (_actionButtonGo2 != null)
                {
                    _actionButtonGo2.SetActive(true);
                    if (_actionButtonLabel2 != null)
                        _actionButtonLabel2.text = "🔄 SLEW\nCABIN";
                }
            }
            else if (_activeVehicle is HarvesterController hc)
            {
                _actionButtonGo.SetActive(true);
                if (_actionButtonLabel != null)
                    _actionButtonLabel.text = hc.headerLowered ? "🌾 RAISE\nHEADER" : "🌾 LOWER\nHEADER";

                if (_actionButtonGo2 != null)
                {
                    _actionButtonGo2.SetActive(true);
                    if (_actionButtonLabel2 != null)
                    {
                        if (!hc.augerExtended)
                            _actionButtonLabel2.text = "🚜 EXTEND\nAUGER";
                        else if (hc.isUnloading)
                            _actionButtonLabel2.text = "⏹️ STOP\nUNLOAD";
                        else
                            _actionButtonLabel2.text = "🌾 UNLOAD\nGRAIN";
                    }
                }
            }
            else
            {
                _actionButtonGo.SetActive(false);
                if (_actionButtonGo2 != null) _actionButtonGo2.SetActive(false);
            }
        }

        public void SwitchToVehicleIndex(int index)
        {
            if (index >= 0 && index < _allVehicles.Count)
            {
                SelectVehicle(_allVehicles[index]);
            }
        }

        /// <summary>Switch to the first vehicle of the given type. Used by screenshot automation.</summary>
        public void SwitchToVehicle(Vehicles.VehicleType type)
        {
            var vc = _allVehicles.Find(v => v.vehicleType == type);
            if (vc != null) SelectVehicle(vc);
        }

        public void ResetActiveVehicle()
        {
            if (_activeVehicle == null || _activeVehicle.rb == null) return;
            var rb = _activeVehicle.rb;
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            Vector3 curPos = _activeVehicle.transform.position;
            _activeVehicle.transform.position = new Vector3(curPos.x, curPos.y + 1.2f, curPos.z);
            _activeVehicle.transform.rotation = Quaternion.Euler(0f, _activeVehicle.transform.eulerAngles.y, 0f);
        }

        /// <summary>
        /// Toggle the debug photo orbit camera on/off.
        /// When active, the follow camera is disabled so only one camera renders.
        /// </summary>
        private void TogglePhotoCamera()
        {
            if (_photoCamera == null) return;

            if (_photoCamera.IsActive)
            {
                _photoCamera.Deactivate();
                // Re-enable the follow camera
                if (_followCamera != null) _followCamera.enabled = true;
            }
            else
            {
                if (_activeVehicle == null) return;
                // Disable follow camera while photo mode is active
                if (_followCamera != null) _followCamera.enabled = false;
                _photoCamera.Activate(_activeVehicle.transform);
            }
        }

        // ── Video HUD Helpers: Money, Range, Hand-Throttle, Lights/Horn, Trailers, Hydraulics ──

        private void HandleMoneyChanged(int total)
        {
            if (_moneyText != null)
                _moneyText.text = $"MONEY: ₹ {total:N0}";
        }

        private void HandleMoneyToast(int delta, string reason)
        {
            if (_toastPanel == null || _toastText == null) return;
            _toastText.text = delta > 0 ? $"+₹ {delta:N0}  {reason}" : reason;
            _toastPanel.SetActive(true);
            _toastHideTime = Time.time + 3.5f;
        }

        public void ToggleActiveRange()
        {
            if (_activeVehicle == null) return;
            _activeVehicle.ToggleSpeedRange();
            RefreshRangeButtonUI();
            UpdateHUD();
        }

        private void RefreshRangeButtonUI()
        {
            if (_rangeButtonImg == null || _rangeButtonLabel == null || _activeVehicle == null) return;
            bool isLow = _activeVehicle.speedRange == SpeedRange.Low;
            _rangeButtonLabel.text = isLow ? "RANGE\nLOW" : "RANGE\nHIGH";
            _rangeButtonImg.color = isLow
                ? new Color(0.86f, 0.48f, 0.10f, 0.96f)
                : new Color(0.14f, 0.56f, 0.34f, 0.96f);
        }

        private void ToggleActiveLights()
        {
            if (_activeVehicle == null) return;
            var lights = _activeVehicle.GetComponent<HVW_VehicleLights>();
            if (lights != null) lights.ToggleHeadlights();
        }

        private void HonkActiveVehicle()
        {
            if (_activeVehicle == null) return;
            var lights = _activeVehicle.GetComponent<HVW_VehicleLights>();
            if (lights != null) lights.PlayHorn();
        }

        private void BuildHandThrottleSlider(GameObject canvasGo)
        {
            var holder = new GameObject("Slider_HandThrottle");
            holder.transform.SetParent(canvasGo.transform, false);
            var hRect = holder.AddComponent<RectTransform>();
            hRect.anchorMin = new Vector2(0f, 0f);
            hRect.anchorMax = new Vector2(0f, 0f);
            hRect.anchoredPosition = new Vector2(362f, 178f);
            hRect.sizeDelta = new Vector2(44f, 198f);

            var bg = holder.AddComponent<Image>();
            bg.sprite = HVW_ControlArt.GetPillSprite();
            bg.color = new Color(0.10f, 0.13f, 0.18f, 0.88f);

            _handThrottleSlider = CreateVerticalSlider(holder, new Vector2(32f, 152f), new Vector2(0f, 10f),
                new Color(0.18f, 0.78f, 0.38f), v => { _handThrottle = v; });

            CreateText(holder, "Txt_HandRpm", "RPM", 11, TextAnchor.MiddleCenter,
                new Vector2(0f, -84f), new Vector2(44f, 20f), new Color(0.75f, 0.95f, 0.80f));
        }

        private void BuildTrailerHudButtons(GameObject canvasGo)
        {
            _trailerHitchBtnGo = CreateClickButton(canvasGo, "Btn_TrailerHitch", "HITCH\nTRAILER",
                new Vector2(0f, 0f), new Vector2(132f, 342f), new Vector2(132f, 46f),
                new Color(0.16f, 0.66f, 0.32f, 0.95f),
                () => { OnTrailerHitchPressed(); },
                HVW_ControlArt.GetPillSprite());
            _trailerHitchBtnImg = _trailerHitchBtnGo.GetComponent<Image>();
            _trailerHitchBtnLabel = _trailerHitchBtnGo.GetComponentInChildren<Text>();

            _trailerTipBtnGo = CreateClickButton(canvasGo, "Btn_TrailerTip", "TIP BED\n/ DETACH",
                new Vector2(0f, 0f), new Vector2(274f, 342f), new Vector2(132f, 46f),
                new Color(0.84f, 0.44f, 0.12f, 0.95f),
                () => { OnTrailerTipPressed(); },
                HVW_ControlArt.GetPillSprite());
            _trailerTipBtnLabel = _trailerTipBtnGo.GetComponentInChildren<Text>();

            _trailerHitchBtnGo.SetActive(false);
            _trailerTipBtnGo.SetActive(false);
        }

        private void OnTrailerHitchPressed()
        {
            if (_activeVehicle == null) return;
            var near = HVW_TowableTrailer.FindNearestAttachable(_activeVehicle, 8.5f);
            if (near != null)
            {
                if (near.AttachToVehicle(_activeVehicle))
                    HandleMoneyToast(0, $"HITCHED {near.trailerName.ToUpperInvariant()}!");
            }
            else
            {
                var chain = HVW_TowableTrailer.GetAttachedChain(_activeVehicle);
                if (chain.Count > 0)
                {
                    chain[0].DetachAllFromHere();
                    HandleMoneyToast(0, "TRAILER DETACHED");
                }
            }
            RefreshTrailerHudButtons();
        }

        private void OnTrailerTipPressed()
        {
            if (_activeVehicle == null) return;
            var chain = HVW_TowableTrailer.GetAttachedChain(_activeVehicle);
            if (chain.Count == 0) return;
            foreach (var tr in chain)
                if (tr != null) tr.ToggleTip();
            RefreshTrailerHudButtons();
        }

        private void RefreshTrailerHudButtons()
        {
            if (_trailerHitchBtnGo == null || _activeVehicle == null) return;
            bool supportsTow = _activeVehicle.vehicleType == VehicleType.Tractor || _activeVehicle.vehicleType == VehicleType.Truck;
            if (!supportsTow)
            {
                _trailerHitchBtnGo.SetActive(false);
                if (_trailerTipBtnGo != null) _trailerTipBtnGo.SetActive(false);
                return;
            }

            var chain = HVW_TowableTrailer.GetAttachedChain(_activeVehicle);
            var near = HVW_TowableTrailer.FindNearestAttachable(_activeVehicle, 8.5f);

            if (near != null)
            {
                _trailerHitchBtnGo.SetActive(true);
                if (_trailerHitchBtnLabel != null)
                    _trailerHitchBtnLabel.text = chain.Count > 0 ? "🔗 CHAIN\nTRAILER" : "🔗 HITCH\nTRAILER";
                if (_trailerHitchBtnImg != null)
                    _trailerHitchBtnImg.color = new Color(0.14f, 0.72f, 0.34f, 0.96f);
            }
            else if (chain.Count > 0)
            {
                _trailerHitchBtnGo.SetActive(true);
                if (_trailerHitchBtnLabel != null)
                    _trailerHitchBtnLabel.text = "⛓ DETACH\nTRAILER";
                if (_trailerHitchBtnImg != null)
                    _trailerHitchBtnImg.color = new Color(0.76f, 0.24f, 0.18f, 0.96f);
            }
            else
            {
                _trailerHitchBtnGo.SetActive(false);
            }

            if (_trailerTipBtnGo != null)
            {
                _trailerTipBtnGo.SetActive(chain.Count > 0);
                if (chain.Count > 0 && _trailerTipBtnLabel != null)
                    _trailerTipBtnLabel.text = chain[0].IsTipping ? "🔽 LOWER\nTRAILER" : "🔼 TIP\nTRAILER";
            }
        }

        private void BuildHydraulicSlidersPanel(GameObject canvasGo)
        {
            _hydSlidersPanel = new GameObject("Panel_HydraulicSliders");
            _hydSlidersPanel.transform.SetParent(canvasGo.transform, false);
            var pRect = _hydSlidersPanel.AddComponent<RectTransform>();
            pRect.anchorMin = new Vector2(0f, 0f);
            pRect.anchorMax = new Vector2(0f, 0f);
            pRect.anchoredPosition = new Vector2(452f, 178f);
            pRect.sizeDelta = new Vector2(106f, 198f);

            var bg = _hydSlidersPanel.AddComponent<Image>();
            bg.sprite = HVW_ControlArt.GetPillSprite();
            bg.color = new Color(0.08f, 0.11f, 0.16f, 0.88f);

            _hydSlider1 = CreateVerticalSlider(_hydSlidersPanel, new Vector2(32f, 152f), new Vector2(-24f, 10f),
                new Color(0.95f, 0.65f, 0.12f), v => ApplyHydraulicSlider(1, v));
            _hydSlider2 = CreateVerticalSlider(_hydSlidersPanel, new Vector2(32f, 152f), new Vector2(24f, 10f),
                new Color(0.22f, 0.68f, 0.95f), v => ApplyHydraulicSlider(2, v));

            _hydLabel1 = CreateText(_hydSlidersPanel, "Txt_Hyd1", "BOOM", 10, TextAnchor.MiddleCenter,
                new Vector2(-24f, -84f), new Vector2(48f, 20f), new Color(1f, 0.84f, 0.35f));
            _hydLabel2 = CreateText(_hydSlidersPanel, "Txt_Hyd2", "BCKT", 10, TextAnchor.MiddleCenter,
                new Vector2(24f, -84f), new Vector2(48f, 20f), new Color(0.55f, 0.88f, 1f));

            _hydSlidersPanel.SetActive(false);
        }

        private void ApplyHydraulicSlider(int idx, float val01)
        {
            if (_activeVehicle is JCBController jcb)
            {
                if (idx == 1) jcb.SetLoaderBoomAngle(Mathf.Lerp(8f, -38f, val01));
                else jcb.SetLoaderBucketAngle(Mathf.Lerp(-28f, 45f, val01));
            }
            else if (_activeVehicle is ExcavatorController exc)
            {
                float boom = idx == 1 ? Mathf.Lerp(24f, -24f, val01) : exc.boomAngle;
                float stick = idx == 2 ? Mathf.Lerp(42f, -26f, val01) : exc.stickAngle;
                exc.SetArmAngles(boom, stick, exc.bucketAngle);
            }
        }

        private void RefreshHydraulicSlidersVisibility()
        {
            if (_hydSlidersPanel == null || _activeVehicle == null) return;
            bool show = _activeVehicle is JCBController || _activeVehicle is ExcavatorController;
            _hydSlidersPanel.SetActive(show);
            if (show)
            {
                if (_hydLabel1 != null) _hydLabel1.text = _activeVehicle is JCBController ? "LOAD" : "BOOM";
                if (_hydLabel2 != null) _hydLabel2.text = _activeVehicle is JCBController ? "BCKT" : "STCK";
                if (_hydSlider1 != null) _hydSlider1.SetValueWithoutNotify(0.25f);
                if (_hydSlider2 != null) _hydSlider2.SetValueWithoutNotify(0.35f);
            }
        }

        private Slider CreateVerticalSlider(GameObject parent, Vector2 size, Vector2 pos, Color fillCol, UnityEngine.Events.UnityAction<float> onChanged)
        {
            var sGo = new GameObject("Slider");
            sGo.transform.SetParent(parent.transform, false);
            var sRect = sGo.AddComponent<RectTransform>();
            sRect.anchoredPosition = pos;
            sRect.sizeDelta = size;

            var trackImg = sGo.AddComponent<Image>();
            trackImg.color = new Color(0.20f, 0.24f, 0.30f, 0.92f);

            var fillArea = new GameObject("Fill Area");
            fillArea.transform.SetParent(sGo.transform, false);
            var faRect = fillArea.AddComponent<RectTransform>();
            faRect.anchorMin = Vector2.zero; faRect.anchorMax = Vector2.one;
            faRect.offsetMin = new Vector2(4f, 6f); faRect.offsetMax = new Vector2(-4f, -6f);

            var fill = new GameObject("Fill");
            fill.transform.SetParent(fillArea.transform, false);
            var fRect = fill.AddComponent<RectTransform>();
            fRect.anchorMin = Vector2.zero; fRect.anchorMax = Vector2.one;
            fRect.offsetMin = Vector2.zero; fRect.offsetMax = Vector2.zero;
            var fImg = fill.AddComponent<Image>();
            fImg.color = fillCol;

            var handleArea = new GameObject("Handle Slide Area");
            handleArea.transform.SetParent(sGo.transform, false);
            var haRect = handleArea.AddComponent<RectTransform>();
            haRect.anchorMin = Vector2.zero; haRect.anchorMax = Vector2.one;
            haRect.offsetMin = new Vector2(0f, 8f); haRect.offsetMax = new Vector2(0f, -8f);

            var handle = new GameObject("Handle");
            handle.transform.SetParent(handleArea.transform, false);
            var hRect = handle.AddComponent<RectTransform>();
            hRect.sizeDelta = new Vector2(36f, 22f);
            var hImg = handle.AddComponent<Image>();
            hImg.sprite = HVW_ControlArt.GetPillSprite();
            hImg.color = Color.white;

            var slider = sGo.AddComponent<Slider>();
            slider.direction = Slider.Direction.BottomToTop;
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.value = 0f;
            slider.fillRect = fRect;
            slider.handleRect = hRect;
            slider.targetGraphic = hImg;
            slider.onValueChanged.AddListener(onChanged);
            return slider;
        }
    }
}
