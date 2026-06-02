using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using OSMImporter.Data;
using OSMImporter.Generators;
using OSMImporter.Navigation;
/// <summary>
/// Manages dynamic tile generation for runtime and editor use.
/// Maintains shared state (generated tiles, buildings, roads) to avoid duplicates across tiles.
/// This is the single source of truth for tile generation logic.
/// </summary>
namespace OSMImporter.Runtime {
    public class RuntimeTileManager : MonoBehaviour
    {
        [Header("Tile Settings")]
        public float tileSize = 200f;
        public double originLat = 21.00469;
        public double originLon = 105.84563;
        public float scale = 1f;

        [Header("Generation Settings")]
        public bool generateRoads = true;
        public bool generateBuildings = true;
        public bool generateTrees = true;
        public bool generateGrass = true;
        public bool generateGround = true;
        public float buildingMinHeight = 6f;
        public float buildingMaxHeight = 20f;
        public float roadWidthMultiplier = 1f;

        [Header("Materials")]
        public Material roadMaterial;
        public GameObject treePrefab;
        public Material grassMaterial;
        public Material sidewalkMaterial;
        public Material[] buildingWallMaterials;
        public Material[] buildingRoofMaterials;

        [Header("WaypointGraph")]
        public WaypointGraph waypointGraph;

        // Singleton
        private static RuntimeTileManager _instance;
        public static RuntimeTileManager Instance
        {
            get
            {
                if (_instance == null)
                    _instance = FindFirstObjectByType<RuntimeTileManager>();

                if (_instance == null)
                {
                    GameObject go = new GameObject("RuntimeTileManager");
                    _instance = go.AddComponent<RuntimeTileManager>();
                }

                return _instance;
            }
        }

        // State - shared across all tile generations
        [System.NonSerialized]
        public HashSet<string> GeneratedTileIds = new HashSet<string>();

        [System.NonSerialized]
        public HashSet<long> ExistedBuildingIds = new HashSet<long>();

        [System.NonSerialized]
        public HashSet<long> ExistedRoadIds = new HashSet<long>();

        // Root object for all generated tiles
        private GameObject _generatedRoot;
        private string _cacheDir;

        private void Awake()
        {
            // Singleton pattern
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;
            DontDestroyOnLoad(gameObject);

            _cacheDir = Path.Combine(Application.dataPath, "OSMImporter", "Cache");
            if (!Directory.Exists(_cacheDir)) Directory.CreateDirectory(_cacheDir);

            if (waypointGraph == null)
                waypointGraph = FindFirstObjectByType<WaypointGraph>();

            Debug.Log($"[RuntimeTileManager] Initialized with cache dir: {_cacheDir}");

            // Check for existing tiles in the scene then add to generated list (important for editor use)
            var existingTiles = GameObject.Find("OSM_Dynamic_Map")?.GetComponentsInChildren<Transform>(false);
            if (existingTiles != null)
            {
                foreach (var tile in existingTiles)
                {
                    if (tile.name.StartsWith("Tile_"))
                    {
                        var tileId = tile.name.Replace("Tile_", "");
                        GeneratedTileIds.Add(tileId);
                    }
                }
            }
        }

        /// <summary>
        /// Clear all runtime state. Call this when starting fresh (e.g., creating new 3x3 grid).
        /// </summary>
        public void ClearState()
        {
            GeneratedTileIds.Clear();
            ExistedBuildingIds.Clear();
            ExistedRoadIds.Clear();

            if (_generatedRoot != null)
                Destroy(_generatedRoot);

            _generatedRoot = null;
            Debug.Log("[RuntimeTileManager] State cleared. Ready for new generation.");
        }

        /// <summary>
        /// Generate a tile from an OSM file.
        /// Filters buildings and roads that already exist in other tiles.
        /// </summary>
        public void GenerateTile(string filePath, string tileId)
        {
            if (GeneratedTileIds.Contains(tileId))
            {
                Debug.LogWarning($"[RuntimeTileManager] Tile {tileId} already generated, skipping.");
                return;
            }
            Debug.Log($"GeneratedTileIds doesn't contain {tileId}, proceeding to generate.");
            if (!File.Exists(filePath))
            {
                Debug.LogError($"[RuntimeTileManager] File not found: {filePath}");
                return;
            }

            try
            {
                var mapData = OSMParser.Parse(filePath);

                // Filter roads that already exist
                //FilterExistingRoads(mapData);

                // Filter buildings that already exist
                FilterExistingBuildings(mapData);

                if (mapData.Nodes.Count == 0)
                {
                    Debug.LogWarning($"[RuntimeTileManager] No nodes in tile {tileId}");
                    return;
                }

                // Create root if needed
                if (_generatedRoot == null)
                {
                    _generatedRoot = GameObject.Find("OSM_Dynamic_Map") ?? new GameObject("OSM_Dynamic_Map");
                }

                // Create tile container
                GameObject tileRoot = new GameObject($"Tile_{tileId}");
                tileRoot.transform.SetParent(_generatedRoot.transform, false);

                // Generate roads
                if (generateRoads)
                {
                    var roadContainer = new GameObject("Roads");
                    roadContainer.transform.SetParent(tileRoot.transform, false);
                    RoadGenerator.Generate(mapData, roadContainer.transform,
                        roadMaterial ?? new Material(Shader.Find("Standard")),
                        scale, roadWidthMultiplier, originLat, originLon, true);
                }

                // Generate buildings
                if (generateBuildings && buildingWallMaterials != null && buildingWallMaterials.Length > 0)
                {
                    var buildContainer = new GameObject("Buildings");
                    buildContainer.transform.SetParent(tileRoot.transform, false);

                    BuildingGenerator.Generate(mapData, buildContainer.transform,
                        buildingWallMaterials, buildingRoofMaterials,
                        scale, buildingMinHeight, buildingMaxHeight,
                        globalOriginLat: originLat, globalOriginLon: originLon, globalOriginOverride: true);

                    BuildingGenerator.CombineBuildingsMultiMaterial(buildContainer);
                }

                if (generateTrees && treePrefab != null)
                {
                    var treeContainer = new GameObject("Trees");
                    treeContainer.transform.SetParent(tileRoot.transform, false);

                    // TreeGenerator.Generate(mapData, treeContainer.transform, _buildingMaterialProfileAsset.treesPrefab,
                    //     scale, originLat, originLon, true);
                }

                if (generateGrass && grassMaterial != null)
                {
                    var landscapeContainer = new GameObject("Landscape");
                    landscapeContainer.transform.SetParent(tileRoot.transform, false);

                    //LandscapeGenerator.Generate(mapData, landscapeContainer.transform, grassMaterial,
                    //    originLat, originLon, true);
                }

                if (generateGround && sidewalkMaterial != null)
                {
                    var groundContainer = new GameObject("Ground");
                    groundContainer.transform.SetParent(tileRoot.transform, false);

                    float actualTileSize = tileSize;

                    GameObject go = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    go.name = "GroundPlane";
                    go.transform.SetParent(groundContainer.transform, false);

                    // --- ĐÂY LÀ PHẦN QUAN TRỌNG ---
                    // Tính toán vị trí Local dựa trên tọa độ Tile so với tâm của TileRoot
                    // Nếu tileRoot của bạn đang ở (0,0,0) thế giới, dùng công thức này:
                    float tileX = int.Parse(tileId.Split('_')[0]);
                    float tileZ = int.Parse(tileId.Split('_')[1]);
                    float worldX = tileX * actualTileSize;
                    float worldZ = tileZ * actualTileSize;
                    
                    // Vì miếng đất là con của tileRoot, ta phải đưa nó về vị trí tuyệt đối trong lưới
                    // Nếu tileRoot đã được đặt ở (worldX, 0, worldZ) thì localPosition mới là Vector3.zero
                    // Nếu tileRoot ở (0,0,0), bạn set như sau:
                    go.transform.position = new Vector3(worldX + (actualTileSize / 2f), -0.05f, worldZ + (actualTileSize / 2f));
                    
                    // Lưu ý: Unity Quad mặc định tâm ở giữa, nên ta cộng thêm nửa tileSize 
                    // để (worldX, worldZ) là góc dưới bên trái của Tile.
                    // ------------------------------

                    go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                    go.transform.localScale = new Vector3(actualTileSize, actualTileSize, 1f);

                    // 3. Xóa Collider (Dùng Destroy thay cho DestroyImmediate ở Runtime)
                    MeshCollider col = go.GetComponent<MeshCollider>();
                    if (col != null) Object.Destroy(col);

                    // 4. Xử lý Material
                    // Ở Runtime, chúng ta nên tạo một thực thể (instance) mới của material 
                    // để SetTextureScale không làm hỏng file Material gốc trong Assets.
                    Material runtimeMat;
                    if (sidewalkMaterial != null)
                    {
                        runtimeMat = new Material(sidewalkMaterial); // Tạo bản sao
                    }
                    else
                    {
                        runtimeMat = new Material(Shader.Find("Universal Render Pipeline/Lit"))
                        {
                            color = Color.white
                        }; // Hoặc "Standard" nếu dùng Built-in
                    }

                        // 5. Thiết lập Tiling cho Texture
                        float textureDensity = 2.0f; // 2 mét lặp lại 1 lần texture
                        float tiling = actualTileSize / textureDensity;

                        // Kiểm tra tên thuộc tính texture (URP dùng _BaseMap, Standard dùng _MainTex)
                        string textureProp = runtimeMat.HasProperty("_BaseMap") ? "_BaseMap" : "_MainTex";
                        runtimeMat.SetTextureScale(textureProp, new Vector2(tiling, tiling));
                        // Gán material vào Renderer
                        go.GetComponent<MeshRenderer>().material = runtimeMat;
                }
                if (generateTrees && treePrefab != null)
                {
                    var treeContainer = new GameObject("Trees");
                    treeContainer.transform.SetParent(tileRoot.transform, false);

                    // TreeGenerator.Generate(mapData, treeContainer.transform, _buildingMaterialProfileAsset.treesPrefab,
                    //     scale, originLat, originLon, true);
                }
                // Append to WaypointGraph
                // if (waypointGraph != null)
                // {
                //     waypointGraph.AppendFromOSM(mapData, scale, originLat, originLon);
                //     Debug.Log($"[RuntimeTileManager] WaypointGraph appended tile {tileId}");
                // }

                // Mark as generated
                GeneratedTileIds.Add(tileId);
                Debug.Log($"[RuntimeTileManager] Generated tile {tileId}");
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[RuntimeTileManager] Error generating tile {tileId}: {ex.Message}\n{ex.StackTrace}");
            }
        }

        /// <summary>
        /// Generate a tile by downloading from OSM API (or from cache).
        /// </summary>
        public async Task<bool> GenerateTileFromBBoxAsync(string tileId, int tileX, int tileZ)
        {
            // Check cache first
            string cachePath = Path.Combine(_cacheDir, $"tile_{tileId}.osm");
            string filePath = cachePath;

            if (!File.Exists(cachePath))
            {
                // Download
                var bbox = GetTileBBox(tileX, tileZ);
                Debug.Log($"[RuntimeTileManager] Downloading tile {tileId}...");

                filePath = await OSMImporter.Editor.OSMDownloader.DownloadAsync(
                    bbox.minLat, bbox.minLon, bbox.maxLat, bbox.maxLon,
                    null, err => Debug.LogError($"[RuntimeTileManager] Tile {tileId} download failed: {err}"));

                if (filePath == null || !File.Exists(filePath))
                {
                    Debug.LogError($"[RuntimeTileManager] Failed to download tile {tileId}");
                    return false;
                }

                // Save to cache
                try
                {
                    File.Copy(filePath, cachePath, true);
                }
                catch (System.Exception ex)
                {
                    Debug.LogError($"[RuntimeTileManager] Failed to cache tile {tileId}: {ex.Message}");
                }
            }

            // Generate from file
            GenerateTile(filePath, tileId);
            return true;
        }

        /// <summary>
        /// Filter out roads that already exist in other tiles.
        /// </summary>
        private void FilterExistingRoads(OSMMapData mapData)
        {
            mapData.Ways.RemoveAll(way =>
            {
                bool isRoad = way.Tags.ContainsKey("highway");

                if (isRoad)
                {
                    if (ExistedRoadIds.Contains(way.Id))
                        return true; // Remove - already generated
                    else
                    {
                        ExistedRoadIds.Add(way.Id); // Mark as processed
                        return false; // Keep - will generate
                    }
                }

                return false;
            });
        }

        /// <summary>
        /// Filter out buildings that already exist in other tiles.
        /// </summary>
        private void FilterExistingBuildings(OSMMapData mapData)
        {
            mapData.Ways.RemoveAll(way =>
            {
                if (way.IsBuilding && ExistedBuildingIds.Contains(way.Id))
                    return true; // Remove - already generated

                if (way.IsBuilding)
                    ExistedBuildingIds.Add(way.Id); // Mark as processed

                return false;
            });
        }

        private (double minLat, double minLon, double maxLat, double maxLon) GetTileBBox(int tileX, int tileZ)
        {
            const double EarthRadius = 6378137.0;

            double offsetX = tileX * tileSize;
            double offsetZ = tileZ * tileSize;

            double deltaLat = offsetZ / EarthRadius * (180.0 / Mathf.PI);
            double deltaLon = offsetX / (EarthRadius * Mathf.Cos((float)(originLat * Mathf.PI / 180f))) * (180.0 / Mathf.PI);

            double tileCenterLat = originLat + deltaLat;
            double tileCenterLon = originLon + deltaLon;

            return OSMImporter.Editor.OSMDownloader.BBoxFromCenter(tileCenterLat, tileCenterLon, tileSize * 0.5f);
        }
    }
}