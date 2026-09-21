using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.AI;
using Unity.AI.Navigation;
using OSMImporter.Data;
using OSMImporter.Navigation;
using OSMImporter.Traffic;
using OSMImporter.Traffic.NativeSumo;
using OSMImporter.Traffic.NativeSumo.Graph;

namespace OSMImporter.Generators
{
    [System.Serializable]
    public class RuntimeImporterSettings
    {
        [Header("General")]
        public float scale = 1f;
        public float roadWidthMultiplier = 1f;

        [Header("Toggles")]
        public bool generateRoads = true;
        public bool generateBuildings = true;
        public bool useBuildingTextures = true;
        public bool generateWater = true;
        public bool generateDecorations = true;
        public bool generateWaypoints = true;
        public bool generateLabels = true;
        public bool generateGround = true;
        public bool generateTraffic = true;
        public bool useMSBuildings = true;

        [Header("Buildings")]
        public float buildingMinHeight = 6f;
        public float buildingMaxHeight = 20f;

        [Header("Traffic")]
        public int carCount = 10;
        public int motoCount = 12;
        public int busCount = 2;
        public float trafficSpeedScale = 1f;
        public bool useSumoNative = true;

        [Header("Colors")]
        public Color roadColor = new Color(0.2f, 0.2f, 0.2f, 1f);
        public Color markerDashedColor = new Color(1f, 0.85f, 0f, 1f);
        public Color markerEdgeColor = Color.white;
        public Color buildingColor = new Color(0.7f, 0.7f, 0.65f, 1f);
        public Color waterColor = new Color(0.3f, 0.6f, 0.8f, 1f);
        public Color groundColor = new Color(0.35f, 0.48f, 0.35f, 1f);

        [Header("Labels")]
        public LabelSettings labelSettings = new LabelSettings();
    }

    /// <summary>
    /// Coordinates procedural generation of 3D OSM maps at runtime, replicating OSMImporterWindow logic 100%.
    /// </summary>
    public class RuntimeOSMImporter : MonoBehaviour
    {
        public static RuntimeOSMImporter Instance { get; private set; }

        [Header("Default Assets")]
        public BuildingMaterialProfileAsset buildingMaterialProfile;
        public Material roadMaterial;
        public Material roadMarkerDashedMaterial;
        public Material roadMarkerEdgeMaterial;
        public Material buildingMaterial;
        public Material waterMaterial;
        public Material groundMaterial;

        private GameObject _generatedRoot;
        private Coroutine _generationCoroutine;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        /// <summary>
        /// Xóa sạch các đối tượng map cũ trong scene nếu có.
        /// </summary>
        public void ClearCurrentMap()
        {
            if (_generatedRoot != null)
            {
                Destroy(_generatedRoot);
                _generatedRoot = null;
            }

            DestroyIfExists("OSM_Map");
            DestroyIfExists("OSM_Traffic");
            DestroyIfExists("SUMO_Simulation");
            DestroyIfExists("OSMAreaRegistry");
            DestroyIfExists("OSM_AreaPanel");
            DestroyIfExists("SUMO_Native_Preview");

            Debug.Log("[RuntimeOSMImporter] Old map cleared successfully.");
        }

        private void DestroyIfExists(string gameObjectName)
        {
            var go = GameObject.Find(gameObjectName);
            if (go != null)
            {
                Destroy(go);
            }
        }

        /// <summary>
        /// Download từ Overpass API và sinh map trực tiếp.
        /// </summary>
        public async Task DownloadAndGenerateAsync(
            double centerLat, double centerLon, float radiusMeters,
            bool isCenterMode, double minLat, double minLon, double maxLat, double maxLon,
            bool useMSBuildings, RuntimeImporterSettings settings,
            Action<string> onStatus, Action<bool> onComplete)
        {
            onStatus?.Invoke("Starting Overpass download...");

            double mn, mw, mx, me;
            if (isCenterMode)
                (mn, mw, mx, me) = OSMDownloader.BBoxFromCenter(centerLat, centerLon, radiusMeters);
            else
                (mn, mw, mx, me) = (minLat, minLon, maxLat, maxLon);

            string filePath = await OSMDownloader.DownloadAsync(
                mn, mw, mx, me,
                progress => onStatus?.Invoke(progress),
                error => onStatus?.Invoke($"Error: {error}"));

            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
            {
                onStatus?.Invoke("Download failed or empty.");
                onComplete?.Invoke(false);
                return;
            }

            onStatus?.Invoke($"✔ Downloaded → {Path.GetFileName(filePath)}");

            List<BuildingFootprint> msBuildings = null;
            if (useMSBuildings)
            {
                onStatus?.Invoke("Downloading Microsoft Building Footprints...");
                msBuildings = await MSBuildingDownloader.DownloadBuildingsForBBox(
                    mn, mw, mx, me,
                    progress => onStatus?.Invoke(progress),
                    error => Debug.LogWarning($"[MS Buildings] {error}"));
                onStatus?.Invoke($"✔ MS Buildings: {msBuildings?.Count ?? 0} footprints");
            }

            StartGenerateMap(filePath, settings, msBuildings, (prog, msg) => onStatus?.Invoke(msg), onComplete);
        }

        /// <summary>
        /// Parse file .osm cục bộ và sinh map (kèm tải MS Buildings nếu bật).
        /// </summary>
        public async Task GenerateFromFileAsync(
            string filePath, bool useMSBuildings, RuntimeImporterSettings settings,
            Action<string> onStatus, Action<bool> onComplete)
        {
            if (!File.Exists(filePath))
            {
                onStatus?.Invoke($"File not found: {filePath}");
                onComplete?.Invoke(false);
                return;
            }

            List<BuildingFootprint> msBuildings = null;
            if (useMSBuildings)
            {
                onStatus?.Invoke("Parsing .osm file for bounding box...");
                try
                {
                    var tempData = OSMParser.Parse(filePath);
                    double mn = tempData.Bounds.MinLat, mw = tempData.Bounds.MinLon;
                    double mx = tempData.Bounds.MaxLat, me = tempData.Bounds.MaxLon;

                    onStatus?.Invoke("Downloading Microsoft Building Footprints...");
                    msBuildings = await MSBuildingDownloader.DownloadBuildingsForBBox(
                        mn, mw, mx, me,
                        progress => onStatus?.Invoke(progress),
                        error => Debug.LogWarning($"[MS Buildings] {error}"));
                    onStatus?.Invoke($"✔ MS Buildings: {msBuildings?.Count ?? 0} footprints");
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[MS Buildings] Failed to parse bbox: {ex.Message}");
                }
            }

            StartGenerateMap(filePath, settings, msBuildings, (prog, msg) => onStatus?.Invoke(msg), onComplete);
        }

        /// <summary>
        /// Bắt đầu quá trình sinh bản đồ từ file .osm với thanh tiến trình.
        /// </summary>
        public void StartGenerateMap(string osmFilePath, RuntimeImporterSettings settings,
            List<BuildingFootprint> msBuildings,
            Action<float, string> onProgress, Action<bool> onComplete)
        {
            if (_generationCoroutine != null)
            {
                StopCoroutine(_generationCoroutine);
            }

            _generationCoroutine = StartCoroutine(GenerateMapRoutine(osmFilePath, settings, msBuildings, onProgress, onComplete));
        }

        private IEnumerator GenerateMapRoutine(string osmFilePath, RuntimeImporterSettings settings,
            List<BuildingFootprint> msBuildings,
            Action<float, string> onProgress, Action<bool> onComplete)
        {
            if (string.IsNullOrEmpty(osmFilePath) || !File.Exists(osmFilePath))
            {
                Debug.LogError($"[RuntimeOSMImporter] File not found: {osmFilePath}");
                onProgress?.Invoke(0f, "Error: File not found!");
                onComplete?.Invoke(false);
                yield break;
            }

            // ── Phase 1: Xóa map cũ & Parse dữ liệu ───────────────────────────
            onProgress?.Invoke(0.05f, "Cleaning previous map...");
            ClearCurrentMap();
            yield return null;

            onProgress?.Invoke(0.12f, "Parsing OpenStreetMap data...");
            yield return null;

            OSMMapData mapData = null;
            try
            {
                mapData = OSMParser.Parse(osmFilePath);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[RuntimeOSMImporter] Parse error: {ex.Message}");
                onProgress?.Invoke(0f, $"Parse error: {ex.Message}");
                onComplete?.Invoke(false);
                yield break;
            }

            if (mapData == null || mapData.Nodes.Count == 0)
            {
                Debug.LogError("[RuntimeOSMImporter] No nodes found in OSM data.");
                onProgress?.Invoke(0f, "Error: No nodes found in OSM file.");
                onComplete?.Invoke(false);
                yield break;
            }

            // Merge MS Building Footprints nếu có
            if (msBuildings != null && msBuildings.Count > 0)
            {
                onProgress?.Invoke(0.20f, $"Merging {msBuildings.Count} MS Buildings...");
                MergeMSBuildings(mapData, msBuildings);
                yield return null;
            }

            _generatedRoot = new GameObject("OSM_Map");
            float scale = settings.scale;

            yield return null;

            // ── Phase 2: Sinh đường (Roads) ──────────────────────────────────
            if (settings.generateRoads)
            {
                onProgress?.Invoke(0.35f, "Generating roads & lane markers...");
                var roadsGO = new GameObject("Roads");
                roadsGO.transform.SetParent(_generatedRoot.transform, false);

                Material rMat = roadMaterial ?? CreateRuntimeMaterial("OSM_Road", settings.roadColor);
                Material dMat = roadMarkerDashedMaterial ?? CreateRuntimeMaterial("OSM_Road_Marker_Dashed", settings.markerDashedColor, true);
                Material eMat = roadMarkerEdgeMaterial ?? CreateRuntimeMaterial("OSM_Road_Marker_Edge", settings.markerEdgeColor, true);

                RoadGenerator.Generate(mapData, roadsGO.transform, rMat, scale, settings.roadWidthMultiplier, dMat, eMat);
                yield return null;
            }

            // ── Phase 3: Sinh tòa nhà (Buildings) ────────────────────────────
            if (settings.generateBuildings)
            {
                onProgress?.Invoke(0.55f, "Generating 3D buildings & textures...");
                var bldGO = new GameObject("Buildings");
                bldGO.transform.SetParent(_generatedRoot.transform, false);

                Material bMat = buildingMaterial ?? CreateRuntimeMaterial("OSM_Building", settings.buildingColor);

                if (settings.useBuildingTextures && buildingMaterialProfile != null)
                {
                    BuildingGenerator.Generate(mapData, bldGO.transform, buildingMaterialProfile,
                        scale, settings.buildingMinHeight, settings.buildingMaxHeight, bMat);
                }
                else
                {
                    BuildingGenerator.Generate(mapData, bldGO.transform, bMat,
                        scale, settings.buildingMinHeight, settings.buildingMaxHeight);
                }
                yield return null;
            }

            // ── Phase 4: Sinh mặt nước (Water) ──────────────────────────────
            if (settings.generateWater)
            {
                onProgress?.Invoke(0.65f, "Generating water & rivers...");
                var waterGO = new GameObject("Water");
                waterGO.transform.SetParent(_generatedRoot.transform, false);

                Material wMat = waterMaterial ?? CreateRuntimeMaterial("OSM_Water", settings.waterColor);
                WaterGenerator.Generate(mapData, waterGO.transform, wMat, scale);
                yield return null;
            }

            // ── Phase 5: Sinh trang trí & biển báo (Decorations) ─────────────
            if (settings.generateDecorations)
            {
                onProgress?.Invoke(0.72f, "Generating decorations & signals...");
                var decGO = new GameObject("Decorations");
                decGO.transform.SetParent(_generatedRoot.transform, false);

                DecorationGenerator.Generate(mapData, decGO.transform, scale);
                yield return null;
            }

            // ── Phase 6: Waypoint Graph ──────────────────────────────────────
            if (settings.generateWaypoints)
            {
                onProgress?.Invoke(0.78f, "Building waypoint graph...");
                var wpGO = new GameObject("WaypointGraph");
                wpGO.transform.SetParent(_generatedRoot.transform, false);

                var graph = wpGO.AddComponent<WaypointGraph>();
                graph.RoadWidthMultiplier = settings.roadWidthMultiplier;
                graph.BuildFromOSM(mapData, scale);
                graph.SaveToEntries();
                yield return null;
            }

            // ── Phase 7: NavMesh Baking ─────────────────────────────────────
            onProgress?.Invoke(0.85f, "Baking NavMesh at runtime...");
            var navSurface = _generatedRoot.AddComponent<NavMeshSurface>();
            navSurface.collectObjects = CollectObjects.Children;
            navSurface.useGeometry = NavMeshCollectGeometry.RenderMeshes;
            navSurface.BuildNavMesh();
            yield return null;

            // ── Phase 8: Sinh Nhãn tên & Bảng danh sách khu vực ─────────────
            if (settings.generateLabels)
            {
                onProgress?.Invoke(0.90f, "Generating labels & Area Panel...");
                var labelsGO = new GameObject("Labels");
                labelsGO.transform.SetParent(_generatedRoot.transform, false);

                LabelGenerator.Generate(mapData, labelsGO.transform, settings.labelSettings, scale);

                if (FindFirstObjectByType<MapAreaPanel>() == null)
                {
                    var uiGO = new GameObject("OSM_AreaPanel");
                    uiGO.AddComponent<MapAreaPanel>();
                }
                yield return null;
            }

            // ── Phase 9: Mặt đất (Ground Plane) ─────────────────────────────
            if (settings.generateGround)
            {
                onProgress?.Invoke(0.93f, "Creating ground plane...");
                CreateGroundPlane(_generatedRoot.transform, mapData, scale, settings.groundColor);
                yield return null;
            }

            // ── Phase 10: Giao thông (Traffic & SUMO) ────────────────────────
            if (settings.generateTraffic)
            {
                onProgress?.Invoke(0.96f, "Setting up traffic simulation...");

                var trafficGO = new GameObject("OSM_Traffic");
                var spawner = trafficGO.AddComponent<TrafficSpawner>();
                spawner.CarCount = settings.carCount;
                spawner.MotoCount = settings.motoCount;
                spawner.BusCount = settings.busCount;
                spawner.SpeedScale = settings.trafficSpeedScale;

                if (settings.useSumoNative)
                {
                    var sumoNetwork = OSMToSumoConverter.ConvertFromOSMData(mapData, scale);
                    if (sumoNetwork != null && sumoNetwork.Edges.Count > 0)
                    {
                        var sumoGO = new GameObject("SUMO_Simulation");
                        var engine = sumoGO.AddComponent<SimulationEngine>();
                        engine.network = sumoNetwork;
                    }
                }
                yield return null;
            }

            // ── Phase 11: Setup Camera & Lighting ───────────────────────────
            onProgress?.Invoke(1.0f, "Configuring lighting & camera...");
            EnsureSceneLighting();
            SetupCamera(scale);

            yield return new WaitForSeconds(0.2f);
            onComplete?.Invoke(true);
        }

        private void MergeMSBuildings(OSMMapData mapData, List<BuildingFootprint> msBuildings)
        {
            var existingCentroids = new List<Vector2>();
            foreach (var way in mapData.GetBuildings())
            {
                double cx = 0, cy = 0;
                int count = 0;
                foreach (var nodeId in way.NodeRefs)
                {
                    if (mapData.Nodes.TryGetValue(nodeId, out var n))
                    {
                        cx += n.Latitude;
                        cy += n.Longitude;
                        count++;
                    }
                }
                if (count > 0)
                    existingCentroids.Add(new Vector2((float)(cx / count), (float)(cy / count)));
            }

            long nextId = 9_000_000_000L;
            float threshold = 0.00015f;

            foreach (var fp in msBuildings)
            {
                if (fp.Coordinates == null || fp.Coordinates.Count < 3) continue;

                double fpCx = 0, fpCy = 0;
                foreach (var coord in fp.Coordinates) { fpCx += coord[0]; fpCy += coord[1]; }
                fpCx /= fp.Coordinates.Count;
                fpCy /= fp.Coordinates.Count;

                bool duplicate = false;
                foreach (var ec in existingCentroids)
                {
                    if (Mathf.Abs(ec.x - (float)fpCx) < threshold && Mathf.Abs(ec.y - (float)fpCy) < threshold)
                    {
                        duplicate = true;
                        break;
                    }
                }
                if (duplicate) continue;

                var way = new OSMWay { Id = nextId++ };
                way.Tags["building"] = "yes";
                way.Tags["source"] = "Microsoft";
                if (fp.Height > 0f)
                    way.Tags["building:levels"] = Mathf.Max(1, Mathf.RoundToInt(fp.Height / 3f)).ToString();

                for (int i = 0; i < fp.Coordinates.Count; i++)
                {
                    long nodeId = nextId++;
                    var node = new OSMNode
                    {
                        Id = nodeId,
                        Latitude = fp.Coordinates[i][0],
                        Longitude = fp.Coordinates[i][1]
                    };
                    mapData.Nodes[nodeId] = node;
                    way.NodeRefs.Add(nodeId);
                }
                if (way.NodeRefs.Count > 0 && way.NodeRefs[0] != way.NodeRefs[way.NodeRefs.Count - 1])
                    way.NodeRefs.Add(way.NodeRefs[0]);

                mapData.Ways.Add(way);
            }
        }

        private void SetupCamera(float scale)
        {
            Camera mainCam = Camera.main;
            if (mainCam == null)
            {
                var camGO = new GameObject("Main Camera");
                mainCam = camGO.AddComponent<Camera>();
                camGO.tag = "MainCamera";
                camGO.AddComponent<AudioListener>();
            }

            var ctrl = mainCam.GetComponent<MapCameraController>();
            if (ctrl == null)
            {
                ctrl = mainCam.gameObject.AddComponent<MapCameraController>();
            }

            mainCam.transform.position = new Vector3(0, Mathf.Max(120f, 150f * scale), 0);
            mainCam.transform.rotation = Quaternion.Euler(65f, 0f, 0f);
        }

        private void EnsureSceneLighting()
        {
            var light = UnityEngine.Object.FindFirstObjectByType<Light>();
            if (light == null)
            {
                var lightGO = new GameObject("Directional Light");
                light = lightGO.AddComponent<Light>();
            }
            light.type = LightType.Directional;
            light.color = new Color(1f, 0.96f, 0.88f);
            light.intensity = 1.3f;
            light.shadows = LightShadows.Soft;
            light.shadowStrength = 0.85f;
            light.shadowBias = 0.05f;
            light.shadowNormalBias = 0.4f;
            light.transform.rotation = Quaternion.Euler(50f, -35f, 0f);

            QualitySettings.shadowDistance = 800f;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.72f, 0.78f, 0.86f);
            RenderSettings.ambientEquatorColor = new Color(0.60f, 0.63f, 0.66f);
            RenderSettings.ambientGroundColor = new Color(0.40f, 0.42f, 0.40f);
        }

        private void CreateGroundPlane(Transform parent, OSMMapData mapData, float scale, Color gColor)
        {
            double latSpan = (mapData.Bounds.MaxLat - mapData.Bounds.MinLat);
            double lonSpan = (mapData.Bounds.MaxLon - mapData.Bounds.MinLon);
            const double MetersPerDeg = 111320.0;
            float width = (float)(lonSpan * MetersPerDeg * scale) * 3.5f;
            float depth = (float)(latSpan * MetersPerDeg * scale) * 3.5f;

            width = Mathf.Max(width, 800f * scale);
            depth = Mathf.Max(depth, 800f * scale);

            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "GroundPlane";
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, -0.05f, 0f);
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            go.transform.localScale = new Vector3(width, depth, 1f);

            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);

            Material mat = groundMaterial ?? CreateRuntimeMaterial("OSM_Ground", gColor);
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        }

        public static Material CreateRuntimeMaterial(string name, Color color, bool isUnlit = false)
        {
            Shader shader = isUnlit
                ? (Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"))
                : (Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));

            if (shader == null)
                shader = Shader.Find("Diffuse");

            var mat = new Material(shader) { name = name };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            else mat.color = color;

            if (isUnlit) mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Geometry + 50;
            return mat;
        }
    }
}
