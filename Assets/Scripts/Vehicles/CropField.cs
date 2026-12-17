using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace HeavyVehiclesWorld.Vehicles
{
    /// <summary>
    /// One crop field: spawns a grid of crop GameObjects, tracks harvested state,
    /// and can regrow for the next season.
    /// Works with HarvesterController and CropManager.
    /// </summary>
    public class CropField : MonoBehaviour
    {
        [Header("Field Layout")]
        public int rows    = 20;
        public int columns = 40;
        public float rowSpacing    = 0.75f;
        public float columnSpacing = 0.5f;

        [Header("Crop Prefabs")]
        [SerializeField] private GameObject[] cropStagePrefabs;
        // Index 0 = seedling, 1 = half-grown, 2 = mature (harvestable)
        [SerializeField] private int currentStage = 2;  // start mature

        [Header("State")]
        [SerializeField] private bool[] harvestedMask;   // length = rows*columns
        public float HarvestProgress => GetHarvestProgress();

        // ── Runtime ───────────────────────────────────────────────────────
        private GameObject[,] _cropInstances;
        private bool _fieldSpawned;

        // ── Lifecycle ─────────────────────────────────────────────────────
        private void Start()
        {
            SpawnField();
        }

        // ── Spawn ─────────────────────────────────────────────────────────
        public void SpawnField()
        {
            ClearField();
            GameObject prefab = (cropStagePrefabs != null && cropStagePrefabs.Length > 0 && currentStage < cropStagePrefabs.Length)
                ? cropStagePrefabs[currentStage]
                : null;

            harvestedMask   = new bool[rows * columns];
            _cropInstances  = new GameObject[rows, columns];

            // Build raised plowed dark-soil crop furrows beneath each crop row
            EnsureSharedWheatAssets();
            for (int r = 0; r < rows; r++)
            {
                float rowZ = r * rowSpacing - (rows * rowSpacing) * 0.5f;
                var ridge = GameObject.CreatePrimitive(PrimitiveType.Cube);
                ridge.name = $"CropFurrow_{r}";
                ridge.transform.SetParent(transform, false);
                ridge.transform.localPosition = new Vector3(0f, 0.04f, rowZ);
                ridge.transform.localScale = new Vector3(columns * columnSpacing + 0.8f, 0.14f, Mathf.Max(0.45f, rowSpacing * 0.56f));
                ridge.GetComponent<Renderer>().sharedMaterial = _sharedFurrowMat;
                var rc = ridge.GetComponent<Collider>();
                if (rc != null)
                {
                    if (Application.isPlaying) Destroy(rc);
                    else DestroyImmediate(rc);
                }

                for (int c = 0; c < columns; c++)
                {
                    Vector3 localPos = new Vector3(
                        c * columnSpacing - (columns * columnSpacing) * 0.5f,
                        0.09f,
                        rowZ);

                    GameObject crop;
                    if (prefab != null)
                    {
                        crop = Instantiate(prefab, transform);
                    }
                    else
                    {
                        crop = CreateProceduralWheatStalk();
                        crop.transform.SetParent(transform, false);
                    }
                    crop.transform.localPosition = localPos;
                    crop.tag = "Crop";
                    _cropInstances[r, c] = crop;
                }
            }
            _fieldSpawned = true;
        }

        private static Mesh _sharedWheatMesh;
        private static Material _sharedWheatMat;
        private static Material _sharedFurrowMat;

        private GameObject CreateProceduralWheatStalk()
        {
            EnsureSharedWheatAssets();

            var stalk = new GameObject("Wheat_Stalk");
            var mf = stalk.AddComponent<MeshFilter>();
            mf.sharedMesh = _sharedWheatMesh;
            var mr = stalk.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _sharedWheatMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            mr.receiveShadows = true;

            // Subtle natural rotation and height variation per wheat tuft
            stalk.transform.localRotation = Quaternion.Euler(
                Random.Range(-4f, 4f),
                Random.Range(0f, 360f),
                Random.Range(-4f, 4f));
            stalk.transform.localScale = Vector3.one * Random.Range(0.88f, 1.16f);

            var col = stalk.AddComponent<BoxCollider>();
            col.isTrigger = true;
            col.size = new Vector3(0.4f, 1.0f, 0.4f);
            col.center = new Vector3(0f, 0.5f, 0f);

            return stalk;
        }

        private static void EnsureSharedWheatAssets()
        {
            if (_sharedWheatMesh == null)
            {
                // Multi-stalk tufted wheat sheaf (5 thin tapered golden stalks + ears) in a single shared instanced mesh
                var verts = new List<Vector3>();
                var norms = new List<Vector3>();
                var uvs = new List<Vector2>();
                var tris = new List<int>();

                Vector2[] offsets =
                {
                    new Vector2( 0.00f,  0.00f),
                    new Vector2(-0.14f,  0.10f),
                    new Vector2( 0.14f,  0.09f),
                    new Vector2(-0.10f, -0.14f),
                    new Vector2( 0.12f, -0.11f),
                };

                for (int s = 0; s < offsets.Length; s++)
                {
                    float ox = offsets[s].x;
                    float oz = offsets[s].y;
                    float h = 1.25f + (s % 3) * 0.16f;
                    float tiltX = ox * 0.45f;
                    float tiltZ = oz * 0.45f;
                    float baseR = 0.022f;
                    float headR = 0.056f;
                    int segs = 3; // triangular prism stalk + lush ear/leaf canopy -> crisp agricultural sugarcane/wheat silhouette

                    int baseStart = verts.Count;
                    float[] ringH = { 0f, h * 0.68f, h * 0.82f, h };
                    float[] ringR = { baseR, baseR * 0.85f, headR, baseR * 0.35f };

                    for (int r = 0; r < ringH.Length; r++)
                    {
                        float t = ringH[r] / h;
                        float cx = ox + tiltX * t * t;
                        float cz = oz + tiltZ * t * t;
                        for (int k = 0; k < segs; k++)
                        {
                            float ang = (k / (float)segs) * Mathf.PI * 2f + s * 0.7f;
                            Vector3 dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                            verts.Add(new Vector3(cx, ringH[r], cz) + dir * ringR[r]);
                            norms.Add((dir + Vector3.up * 0.25f).normalized);
                            uvs.Add(new Vector2((float)k / segs, t));
                        }
                    }

                    for (int r = 0; r < ringH.Length - 1; r++)
                    {
                        int r0 = baseStart + r * segs;
                        int r1 = r0 + segs;
                        for (int k = 0; k < segs; k++)
                        {
                            int kNext = (k + 1) % segs;
                            tris.Add(r0 + k);     tris.Add(r1 + k);     tris.Add(r1 + kNext);
                            tris.Add(r0 + k);     tris.Add(r1 + kNext); tris.Add(r0 + kNext);
                        }
                    }
                }

                _sharedWheatMesh = new Mesh { name = "WheatTuft_Mesh" };
                _sharedWheatMesh.SetVertices(verts);
                _sharedWheatMesh.SetNormals(norms);
                _sharedWheatMesh.SetUVs(0, uvs);
                _sharedWheatMesh.SetTriangles(tris, 0);
                _sharedWheatMesh.RecalculateBounds();
            }

            if (_sharedWheatMat == null)
            {
                Shader safeShader = Shader.Find("Universal Render Pipeline/Lit")
                                 ?? Shader.Find("Universal Render Pipeline/Simple Lit")
                                 ?? Shader.Find("Standard");
                _sharedWheatMat = new Material(safeShader)
                {
                    name = "M_RealisticWheat",
                    enableInstancing = true
                };

                // Vertical rich emerald sugarcane/stalk stem -> golden-green mature canopy gradient
                int th = 32;
                var grad = new Texture2D(1, th, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < th; y++)
                {
                    float t = y / (float)(th - 1);
                    Color c = Color.Lerp(new Color(0.20f, 0.38f, 0.12f), new Color(0.68f, 0.66f, 0.22f), Mathf.SmoothStep(0.15f, 0.90f, t));
                    grad.SetPixel(0, y, c);
                }
                grad.Apply();

                if (_sharedWheatMat.HasProperty("_BaseMap")) _sharedWheatMat.SetTexture("_BaseMap", grad);
                if (_sharedWheatMat.HasProperty("_MainTex")) _sharedWheatMat.SetTexture("_MainTex", grad);
                if (_sharedWheatMat.HasProperty("_BaseColor")) _sharedWheatMat.SetColor("_BaseColor", Color.white);
                if (_sharedWheatMat.HasProperty("_Smoothness")) _sharedWheatMat.SetFloat("_Smoothness", 0.18f);
                if (_sharedWheatMat.HasProperty("_Metallic")) _sharedWheatMat.SetFloat("_Metallic", 0f);
            }

            if (_sharedFurrowMat == null)
            {
                Shader safeShader = Shader.Find("Universal Render Pipeline/Lit")
                                 ?? Shader.Find("Universal Render Pipeline/Simple Lit")
                                 ?? Shader.Find("Standard");
                _sharedFurrowMat = new Material(safeShader)
                {
                    name = "M_PlowedFurrowSoil",
                    enableInstancing = true
                };
                var dirtDiff = Resources.Load<Texture2D>("Terrain/dirt_diff_1k");
                var dirtNor  = Resources.Load<Texture2D>("Terrain/dirt_nor_1k");
                if (dirtDiff != null && _sharedFurrowMat.HasProperty("_BaseMap"))
                {
                    _sharedFurrowMat.SetTexture("_BaseMap", dirtDiff);
                    _sharedFurrowMat.SetTextureScale("_BaseMap", new Vector2(18f, 1.2f));
                }
                if (dirtNor != null && _sharedFurrowMat.HasProperty("_BumpMap"))
                {
                    _sharedFurrowMat.SetTexture("_BumpMap", dirtNor);
                    _sharedFurrowMat.SetTextureScale("_BumpMap", new Vector2(18f, 1.2f));
                    _sharedFurrowMat.EnableKeyword("_NORMALMAP");
                }
                if (_sharedFurrowMat.HasProperty("_BaseColor")) _sharedFurrowMat.SetColor("_BaseColor", new Color(0.36f, 0.25f, 0.16f));
                if (_sharedFurrowMat.HasProperty("_Smoothness")) _sharedFurrowMat.SetFloat("_Smoothness", 0.08f);
            }
        }

        // ── Harvest ───────────────────────────────────────────────────────
        /// <summary>Cuts all crops whose world position falls inside 'area'.</summary>
        public int CutCropsInArea(Bounds area)
        {
            if (!_fieldSpawned) return 0;
            int cut = 0;

            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < columns; c++)
                {
                    int idx = r * columns + c;
                    if (harvestedMask[idx]) continue;

                    GameObject crop = _cropInstances[r, c];
                    if (crop == null) continue;
                    if (!area.Contains(crop.transform.position)) continue;

                    // Knock the crop down: scale to near zero, disable collider
                    StartCoroutine(CropCutAnimation(crop, idx));
                    cut++;
                }
            }
            return cut;
        }

        private IEnumerator CropCutAnimation(GameObject crop, int idx)
        {
            harvestedMask[idx] = true;
            float t = 0f;
            Vector3 originalScale = crop.transform.localScale;

            while (t < 0.3f)
            {
                t += Time.deltaTime;
                float s = Mathf.Lerp(1f, 0.05f, t / 0.3f);
                crop.transform.localScale = originalScale * s;
                yield return null;
            }
            crop.SetActive(false);
        }

        // ── Regrow ────────────────────────────────────────────────────────
        public void RegrowField(int stage = 2)
        {
            currentStage = Mathf.Clamp(stage, 0, cropStagePrefabs.Length - 1);
            SpawnField();
        }

        // ── Progress ──────────────────────────────────────────────────────
        private float GetHarvestProgress()
        {
            if (harvestedMask == null || harvestedMask.Length == 0) return 0f;
            int count = 0;
            foreach (bool h in harvestedMask) if (h) count++;
            return (float)count / harvestedMask.Length;
        }

        // ── Cleanup ───────────────────────────────────────────────────────
        public void ClearField()
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var child = transform.GetChild(i).gameObject;
                if (Application.isPlaying)
                    Destroy(child);
                else
                    DestroyImmediate(child);
            }
            _cropInstances = null;
            _fieldSpawned = false;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0f, 1f, 0f, 0.15f);
            Vector3 size = new Vector3(columns * columnSpacing, 0.5f, rows * rowSpacing);
            Gizmos.DrawCube(transform.position, size);
            Gizmos.color = Color.green;
            Gizmos.DrawWireCube(transform.position, size);
        }
    }
}
