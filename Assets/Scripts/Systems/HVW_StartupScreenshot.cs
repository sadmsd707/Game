using System.Collections;
using System.IO;
using UnityEngine;
using HeavyVehiclesWorld.Vehicles;

namespace HeavyVehiclesWorld.Systems
{
    /// <summary>
    /// Automatically takes proof screenshots on game start (Windows standalone only).
    ///
    /// Activated by command-line flag: -hvwScreenshots
    /// Screenshots are saved to <exeDir>/Screenshots/
    ///
    /// For each of the 6 vehicles: switches to it, orbits the photo camera to
    /// front-3/4, side, and rear angles, and captures a PNG at each angle.
    /// </summary>
    public class HVW_StartupScreenshot : MonoBehaviour
    {
        private static readonly string[] ANGLES_LABEL = { "front34", "side", "rear" };
        private static readonly float[]  ANGLES_AZ    = { 38f, 90f, 180f };

        private static HVW_StartupScreenshot _instance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            bool wantScreenshots = false;
            foreach (var arg in System.Environment.GetCommandLineArgs())
            {
                if (arg == "-hvwScreenshots") { wantScreenshots = true; break; }
            }
            if (!wantScreenshots || _instance != null) return;

            var go = new GameObject("HVW_StartupScreenshotRunner");
            _instance = go.AddComponent<HVW_StartupScreenshot>();
            DontDestroyOnLoad(go);
            Debug.Log("[Screenshot] AutoBootstrap started with -hvwScreenshots flag.");
        }

        private void Awake()
        {
            if (_instance != null && _instance != this) { Destroy(this); return; }
            _instance = this;
        }

        private void Start()
        {
#if UNITY_EDITOR
            return; // Only runs in standalone builds
#endif

            // Only activate when -hvwScreenshots flag is present
            bool wantScreenshots = false;
            foreach (var arg in System.Environment.GetCommandLineArgs())
                if (arg == "-hvwScreenshots") { wantScreenshots = true; break; }

            if (!wantScreenshots) return;

            StartCoroutine(TakeAllScreenshots());
        }

        private IEnumerator TakeAllScreenshots()
        {
            yield return new WaitForSeconds(5f); // Let world finish loading

            string exeDir = Path.GetDirectoryName(System.Environment.GetCommandLineArgs()[0]);
            string shotDir = Path.GetFullPath(Path.Combine(exeDir, "..", "Screenshots"));
            Directory.CreateDirectory(shotDir);
            Debug.Log($"[Screenshot] Saving to: {shotDir}");

            var initializer = HVW_WorldInitializer.Instance ?? FindAnyObjectByType<HVW_WorldInitializer>();
            float waitTimer = 10f;
            while (initializer == null && waitTimer > 0f)
            {
                yield return new WaitForSeconds(0.5f);
                waitTimer -= 0.5f;
                initializer = HVW_WorldInitializer.Instance ?? FindAnyObjectByType<HVW_WorldInitializer>();
            }

            if (initializer == null)
            {
                Debug.LogWarning("[Screenshot] HVW_WorldInitializer not found — using direct VehicleController discovery.");
            }

            var photoCamera = HVW_PhotoCamera.Instance ?? FindAnyObjectByType<HVW_PhotoCamera>();

            // Iterate over all vehicle types in order using PhotoCamera (orbit around vehicle front/side/rear)
            var mainCam = Camera.main;
            var followCam = mainCam != null ? mainCam.GetComponent<HVW_FollowCamera>() : null;
            if (followCam != null) followCam.enabled = false;
            if (mainCam != null && photoCamera != null) mainCam.enabled = false;

            var vehicleTypes = System.Enum.GetValues(typeof(Vehicles.VehicleType));
            foreach (Vehicles.VehicleType vType in vehicleTypes)
            {
                Transform activeTarget = null;
                if (initializer != null)
                {
                    initializer.SwitchToVehicle(vType);
                    activeTarget = initializer.ActiveVehicle != null ? initializer.ActiveVehicle.transform : null;
                }
                if (activeTarget == null)
                {
                    var allVehicles = FindObjectsByType<VehicleController>(FindObjectsSortMode.None);
                    foreach (var v in allVehicles)
                    {
                        if (v.vehicleType == vType) { activeTarget = v.transform; break; }
                    }
                }

                if (photoCamera == null)
                    photoCamera = HVW_PhotoCamera.Instance ?? FindAnyObjectByType<HVW_PhotoCamera>();

                if (photoCamera != null && activeTarget != null)
                {
                    photoCamera.orbitElevation = 18f;
                    photoCamera.Activate(activeTarget);
                }
                yield return new WaitForSeconds(0.8f);

                // For each camera angle
                for (int a = 0; a < ANGLES_AZ.Length; a++)
                {
                    if (photoCamera != null)
                    {
                        photoCamera.SetAzimuth(ANGLES_AZ[a]);
                        yield return new WaitForSeconds(0.45f);
                    }

                    string filename = $"Step4_{vType}_{ANGLES_LABEL[a]}.png";
                    string path     = Path.Combine(shotDir, filename);
                    ScreenCapture.CaptureScreenshot(path, 1);
                    yield return new WaitForEndOfFrame();
                    Debug.Log($"[Screenshot] Saved: {filename}");
                }
            }

            // Extra world overview shot from elevated panoramic hill vantage (use saved mainCam ref!)
            if (mainCam != null)
            {
                if (photoCamera != null) photoCamera.Deactivate();
                if (followCam != null) followCam.enabled = false;
                mainCam.enabled = true;
                mainCam.transform.position = new Vector3(-52f, 24f, -52f);
                mainCam.transform.LookAt(new Vector3(14f, 2f, 14f));
                yield return new WaitForSeconds(0.6f);
                string ovPath = Path.Combine(shotDir, "Step4_World_Overview.png");
                ScreenCapture.CaptureScreenshot(ovPath, 1);
                yield return new WaitForEndOfFrame();
                Debug.Log("[Screenshot] Saved: Step4_World_Overview.png");
            }

            Debug.Log("[Screenshot] All screenshots complete. Quitting.");
            yield return new WaitForSeconds(1f);
            Application.Quit();
        }
    }
}
