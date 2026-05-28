using UnityEngine;
using UnityEditor;
using System.Threading.Tasks;
using System.IO;
using System.Collections.Generic;
using OSMImporter.Runtime;
using OSMImporter.Navigation;
using UnityEngine.Tilemaps;
namespace OSMImporter.Editor
{
    public partial class OSMImporterWindow : EditorWindow
    {
        // ── Dynamic Map Settings ──────────────────────────────────────────────
        //private bool _isDynamicMode = false;
        private float _tileSize = 200f; // Kích thước mỗi Tile (mét)
        private int _viewDistance = 2;  // Số lượng Tile xung quanh xe (2 nghĩa là vùng 5x5)
        private double _originLat = 21.00469;
        private double _originLon = 105.84563;
        private Transform _playerTransform;
        // Lưu trữ các TileId đã được sinh ra để tránh vẽ chồng lên nhau
        private static HashSet<string> _generatedTileIds = new HashSet<string>();

        // Sử dụng HashSet tĩnh để lưu trữ ID các tòa nhà đã vẽ trên toàn bản đồ
        private static HashSet<long> _existedBuildingIds = new HashSet<long>();

        private static HashSet<long> _existedRoadIds = new HashSet<long>();
        
        // WaypointGraph cho toàn bộ bản đồ động
        private WaypointGraph _waypointGraph;
        private void DrawDynamicTab()
        {
            EditorGUILayout.HelpBox(
                "Dynamic Mode: Tự động tải và sinh bản đồ theo vị trí của xe.\n" +
                "Yêu cầu: Phải có WaypointGraph và vật liệu (Materials) đã được gán.", 
                MessageType.Info);

            GUILayout.Space(6);

            _tileSize = EditorGUILayout.Slider("Tile Size (m)", _tileSize, 100f, 1000f);
            _viewDistance = EditorGUILayout.IntSlider("View Distance (Tiles)", _viewDistance, 1, 3);
            _originLat = EditorGUILayout.DoubleField("Origin Latitude", _originLat);
            _originLon = EditorGUILayout.DoubleField("Origin Longitude", _originLon);
            
            GUILayout.Space(10);
            
            // Nút bấm kích hoạt tải 5x5
            EditorGUI.BeginDisabledGroup(_isDownloading);
            if (GUILayout.Button("📦 Create Initial 5x5 Tiles Map", GUILayout.Height(38)))
            {
                _ = CreateInitialTilesMapAsync();
            }
            EditorGUI.EndDisabledGroup();

            if (!string.IsNullOrEmpty(_downloadStatus))
            {
                GUILayout.Space(5);
                EditorGUILayout.HelpBox(_downloadStatus, _downloadFailed ? MessageType.Error : MessageType.None);
            }
        }

        private void StartDynamicSystem()
        {
            if (_playerTransform == null)
            {
                EditorUtility.DisplayDialog("Lỗi", "Vui lòng kéo xe ô tô (Transform) vào ô Vehicle!", "OK");
                //_isDynamicMode = false;
                return;
            }
        }

        private bool AllTilesExistInCache(string cacheDir)
        {
            // Kiểm tra 25 files tiles từ -2_-2 đến 2_2
            for (int z = 2; z >= -2; z--)
            {
                for (int x = -2; x <= 2; x++)
                {
                    string tileId = $"{x}_{z}";
                    string tileFilePath = Path.Combine(cacheDir, $"tile_{tileId}.osm");
                    
                    if (!File.Exists(tileFilePath))
                    {
                        return false; // Nếu thiếu file nào thì trả về false
                    }
                }
            }
            return true; // Tất cả files đều tồn tại
        }

        private void CreateWaypointGraph()
        {
            // Tìm hoặc tạo WaypointGraph mới với gốc tọa độ là _originLat, _originLon
            GameObject waypointGO = GameObject.Find("WaypointGraph");
            if (waypointGO == null)
            {
                waypointGO = new GameObject("WaypointGraph");
            }
            else
            {
                // Nếu đã có, xóa WaypointGraph cũ để reset
                if (waypointGO.TryGetComponent<WaypointGraph>(out var oldGraph))
                {
                    Object.DestroyImmediate(oldGraph);
                }
            }

            _waypointGraph = waypointGO.AddComponent<WaypointGraph>();
            Debug.Log($"[WaypointGraph] Created with origin: Lat={_originLat}, Lon={_originLon}");
        }

        private void SetupRuntimeTileManager()
        {
            // Get or create RuntimeTileManager and configure it
            // RuntimeTileManager tileManager = RuntimeTileManager.Instance;
            
            // tileManager.tileSize = _tileSize;
            // tileManager.originLat = _originLat;
            // tileManager.originLon = _originLon;
            // tileManager.scale = _scale;
            // tileManager.generateRoads = _generateRoads;
            // tileManager.generateBuildings = _generateBuildings;
            // tileManager.buildingMinHeight = _buildingMinHeight;
            // tileManager.buildingMaxHeight = _buildingMaxHeight;
            // tileManager.roadWidthMultiplier = _roadWidthMultiplier;
            // tileManager.roadMaterial = CreateMaterial("OSM_Road_Runtime", _roadColor);
            // tileManager.treePrefab = _treePrefab;
            // tileManager.grassMaterial = _grassMaterial;
            // tileManager.sidewalkMaterial = _sidewalkMaterial;
            // // Setup building materials
            // Material[] wallMats = {
            //     _apartment != null ? _apartment : _wallMaterial,
            //     _dormitory != null ? _dormitory : _wallMaterial,
            //     _educational != null ? _educational : _wallMaterial,
            //     _vintageTubeHouse != null ? _vintageTubeHouse : _wallMaterial,
            //     _modernTubeHouse != null ? _modernTubeHouse : _wallMaterial,
            //     _mallBuilding != null ? _mallBuilding : _wallMaterial
            // };
            // tileManager.buildingWallMaterials = wallMats;
            // tileManager.buildingRoofMaterials = new[] { _redRoofMaterial, _blueRoofMaterial, _concreteRoofMaterial, _tiledRoofMaterial };
            // tileManager.waypointGraph = _waypointGraph;
            
            // // Clear previous state for fresh 3x3 generation
            // tileManager.ClearState();
            
            // Debug.Log("[RuntimeTileManager] Configured from OSMImporterWindow");
        }

        private async Task CreateInitialTilesMapAsync()
        {
            string cacheDir = Path.Combine(Application.dataPath, "OSMImporter", "Cache");
            if (!Directory.Exists(cacheDir)) Directory.CreateDirectory(cacheDir);

            _isDownloading = true;
            _downloadStatus = "Preparing 3x3 Grid Download...";
            Repaint();

            ClearGenerated();
            
            // Tạo WaypointGraph mới cho toàn bộ bản đồ động
            CreateWaypointGraph();
            
            // Setup RuntimeTileManager với các thiết lập từ Editor Window
            SetupRuntimeTileManager();

            // Kiểm tra xem 25 file tiles có tồn tại trong cache không
            if (AllTilesExistInCache(cacheDir))
            {
                _downloadStatus = "✔ Found cached tiles! Generating from cache...";
                Repaint();
                Debug.Log("All 5x5 tiles found in cache. Generating from cached files.");
                
                // Generate từ cache ngay mà không download
                int count = 0;
                for (int z = 2; z >= -2; z--)
                {
                    for (int x = -2; x <= 2; x++)
                    {
                        string tileId = $"{x}_{z}";
                        string filePath = Path.Combine(cacheDir, $"tile_{tileId}.osm");
                        
                        _downloadStatus = $"Generating Tile {tileId} ({++count}/9)...";
                        Repaint();

                        if (Mathf.Abs(x) <= 1 && Mathf.Abs(z) <= 1)
                        {
                            RuntimeTileManager.Instance.GenerateTile(filePath, tileId);
                        }
                    }
                }

                _isDownloading = false;
                _downloadStatus = "✔ Initial 3x3 Tiles Generated from Cache.";
                AssetDatabase.Refresh();
                Repaint();
                OnSpawnTrafficClicked();
                return;
            }

            // Nếu chưa có cache, tiến hành download
            int downloadCount = 0;
            // Vòng lặp 5x5 quanh tâm (x: -1 to 1, z: -1 to 1)
            for (int z = 2; z >= -2; z--)
            {
                for (int x = -2; x <= 2; x++)
                {
                    var bbox = GetTileBBox(_originLat, _originLon, x, z, _tileSize);
                    string tileId = $"{x}_{z}";
                    
                    _downloadStatus = $"Downloading Tile {tileId} ({++downloadCount}/25)...";
                    Repaint();

                    string filePath = await OSMDownloader.DownloadAsync(
                        bbox.minLat, bbox.minLon, bbox.maxLat, bbox.maxLon,
                        null, err => Debug.LogError($"Tile {tileId} failed: {err}"));

                    if (filePath != null && File.Exists(filePath))
                    {
                        // Di chuyển từ Temp sang thư mục Assets Cache
                        string finalPath = Path.Combine(cacheDir, $"tile_{tileId}.osm");
                        File.Copy(filePath, finalPath, true);
                        
                        // Sinh mesh ngay lập tức để người dùng thấy kết quả
                        RuntimeTileManager.Instance.GenerateTile(finalPath, tileId);
                    }
                }
            }

            _isDownloading = false;
            _downloadStatus = "✔ Initial 3x3 Tiles Created and Cached.";
            AssetDatabase.Refresh();
            Repaint();
            OnSpawnTrafficClicked();
        }

        private (double minLat, double minLon, double maxLat, double maxLon) GetTileBBox(double originLat, double originLon, int tx, int tz, float tileSize)
        {
            const double EarthRadius = 6378137.0; // Bán kính Trái Đất theo mét

            // 1. Tính độ lệch (Offset) từ tâm Origin đến tâm của Tile (tx, tz) theo mét
            double offsetX = tx * tileSize;
            double offsetZ = tz * tileSize;

            // 2. Chuyển đổi Offset mét sang độ Lat/Lon
            // Lat: 1 độ Lat tương đương ~111km
            double deltaLat = offsetZ / EarthRadius * (180.0 / Mathf.PI);
            // Lon: 1 độ Lon phụ thuộc vào vĩ độ (càng gần cực càng hẹp)
            double deltaLon = offsetX / (EarthRadius * Mathf.Cos((float)(originLat * Mathf.PI / 180f))) * (180.0 / Mathf.PI);

            // 3. Tọa độ tâm của ô Tile (tx, tz)
            double tileCenterLat = originLat + deltaLat;
            double tileCenterLon = originLon + deltaLon;

            // 4. Sử dụng BBoxFromCenter để lấy khung bao quanh tâm Tile này với bán kính = _tileSize
            // Lưu ý: Bán kính truyền vào phải là _tileSize/2 để lấy đúng kích thước ô vuông.
            return OSMDownloader.BBoxFromCenter(tileCenterLat, tileCenterLon, tileSize * 0.5f);
        }
    }
    
    

}
