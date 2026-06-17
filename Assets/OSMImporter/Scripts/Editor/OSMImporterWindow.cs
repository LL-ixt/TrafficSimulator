using UnityEngine;
using UnityEditor;
using System.IO;
using System.Threading.Tasks;
using OSMImporter.Data;
using OSMImporter.Navigation;
using OSMImporter.Generators;
using OSMImporter.Traffic;
namespace OSMImporter.Editor
{
    public partial class OSMImporterWindow : EditorWindow
    {
        // ── Tabs ──────────────────────────────────────────────────────────────
        private enum Tab { Download, File, Texture, Dynamic }
        private Tab _activeTab = Tab.Download;

        // ── Shared settings ───────────────────────────────────────────────────
        private float  _scale = 1f;
        private float  _roadWidthMultiplier = 1f;
        private bool   _generateRoads = true, _generateBuildings = true, _generateWaypoints = true;
        private bool   _generateGround = true, _generateTrees = true, _generateGrass = true;
        private float  _buildingMinHeight = 6f, _buildingMaxHeight = 20f;
        private Color  _roadColor     = new Color(0.2f, 0.2f, 0.2f, 1f);
        private Color  _buildingColor = new Color(0.7f, 0.7f, 0.65f, 1f);
        private Color  _groundColor   = new Color(0.35f, 0.48f, 0.35f, 1f);

        // ── Label settings ────────────────────────────────────────────────────
        private bool          _generateLabels  = true;
        private bool          _labelsFoldout   = true;
        private LabelSettings _labelSettings   = new LabelSettings();

        // ── Traffic settings ──────────────────────────────────────────────────
        private bool  _generateTraffic   = true;
        private bool  _trafficFoldout    = true;
        private int   _carCount          = 10;
        private int   _motoCount         = 12;
        private int   _busCount          = 2;
        private float _trafficSpeedScale = 1f;

        // ── Building settings ─────────────────────────────────────────────────
        [SerializeField]
        private BuildingMaterialProfileAsset _buildingMaterialProfileAsset;
        private Material _sidewalkMaterial;
        private Material _grassMaterial;
        // ── Tree settings ─────────────────────────────────────────────────────
        private GameObject _treePrefab;
        private bool       _fillTrees = true;
        private float      _treeSpacing = 10f;
        private float      _treeRoadMargin = 3f;
        private float      _treeBuildingMargin = 2f;

        // ── Runtime ───────────────────────────────────────────────────────────
        private GameObject _generatedRoot;
        private Vector2    _scrollPos;

        // ────────────────────────────────────────────────────────────────────
        [MenuItem("Tools/OSM Importer")]
        public static void ShowWindow() =>
            GetWindow<OSMImporterWindow>("OSM Importer").minSize = new Vector2(390, 660);

        // ────────────────────────────────────────────────────────────────────
        private void OnGUI()
        {
            _scrollPos = EditorGUILayout.BeginScrollView(_scrollPos);
            GUILayout.Space(8);

            // Header
            EditorGUILayout.LabelField("OSM Street Importer", EditorStyles.boldLabel);
            GUILayout.Space(4);

            // Tabs
            _activeTab = (Tab)GUILayout.Toolbar((int)_activeTab,
                new[] { "📡  Download from OSM", "📂  Load .osm File" , "Texture Settings", "Generate Dynamic Map"},
                GUILayout.Height(28));
            GUILayout.Space(10);

            switch (_activeTab)
            {
                case Tab.Download: DrawDownloadTab(); break;
                case Tab.File: DrawFileTab(); break;
                case Tab.Texture: DrawTextureTab(); break;
                case Tab.Dynamic: DrawDynamicTab(); break;
            }

            if (_activeTab != Tab.Texture && _activeTab != Tab.Dynamic)
            {
                GUILayout.Space(12);
                DrawSharedSettings();
                GUILayout.Space(12);
                DrawActionButtons();
                
                GUILayout.Space(12);
                DrawBuildingSettings();

                GUILayout.Space(12);
                DrawTreeSettings();
            }

            EditorGUILayout.EndScrollView();
        }

        private SerializedObject _so;

        private void OnEnable()
        {
            _so = new SerializedObject(this);

            // Auto-populate with the sample file if field is empty
            if (string.IsNullOrEmpty(_osmFilePath))
            {
                string sample = System.IO.Path.Combine(
                    UnityEngine.Application.dataPath,
                    "OSMImporter", "SampleData", "sample_hanoi.osm");
                if (System.IO.File.Exists(sample))
                    _osmFilePath = sample;
            }
        }
        
        // ── Shared Settings ───────────────────────────────────────────────────
        private void DrawSharedSettings()
        {
            EditorGUILayout.LabelField("Generation Settings", EditorStyles.boldLabel);
            _scale               = EditorGUILayout.Slider("Scale", _scale, 0.1f, 5f);
            _roadWidthMultiplier = EditorGUILayout.Slider("Road Width Multiplier", _roadWidthMultiplier, 0.5f, 3f);

            GUILayout.Space(4);
            _generateRoads     = EditorGUILayout.Toggle("Generate Roads",     _generateRoads);
            _generateBuildings = EditorGUILayout.Toggle("Generate Buildings", _generateBuildings);
            _generateWaypoints = EditorGUILayout.Toggle("Generate Waypoints", _generateWaypoints);
            _generateLabels    = EditorGUILayout.Toggle("Generate Labels",    _generateLabels);
            _generateGround    = EditorGUILayout.Toggle("Generate Ground Plane", _generateGround);
            _generateTrees     = EditorGUILayout.Toggle("Generate Trees",     _generateTrees);
            _generateGrass     = EditorGUILayout.Toggle("Generate Grass",     _generateGrass);

            if (_generateBuildings)
            {
                EditorGUILayout.LabelField("Building Settings", EditorStyles.boldLabel);
                _buildingMinHeight = EditorGUILayout.Slider("Min Height (m)", _buildingMinHeight, 3f, 15f);
                _buildingMaxHeight = EditorGUILayout.Slider("Max Height (m)", _buildingMaxHeight, 6f, 100f);
            }

            if (_generateLabels)
                DrawLabelSettings();

            EditorGUILayout.LabelField("Colors", EditorStyles.boldLabel);
            _roadColor     = EditorGUILayout.ColorField("Road Color",     _roadColor);
            _buildingColor = EditorGUILayout.ColorField("Building Color", _buildingColor);
            if (_generateGround)
                _groundColor = EditorGUILayout.ColorField("Ground Color", _groundColor);

            GUILayout.Space(8);
            DrawTrafficSettings();
        }

        private void DrawTrafficSettings()
        {
            _generateTraffic = EditorGUILayout.Toggle("Generate Traffic", _generateTraffic);
            if (!_generateTraffic) return;

            _trafficFoldout = EditorGUILayout.Foldout(_trafficFoldout, "Traffic Settings", true);
            if (!_trafficFoldout) return;

            EditorGUI.indentLevel++;
            EditorGUILayout.HelpBox("🚗 Vehicles spawn at runtime (Press Play). Add MapCameraController to Camera for smooth navigation.", MessageType.Info);
            _carCount          = EditorGUILayout.IntSlider("🚗  Cars",        _carCount,          0, 50);
            _motoCount         = EditorGUILayout.IntSlider("🚴  Motorbikes",  _motoCount,         0, 80);
            _busCount          = EditorGUILayout.IntSlider("🚌  Buses",       _busCount,          0, 10);
            _trafficSpeedScale = EditorGUILayout.Slider("Speed ×",            _trafficSpeedScale, 0.1f, 5f);
            EditorGUI.indentLevel--;
        }

        private void DrawLabelSettings()
        {
            _labelsFoldout = EditorGUILayout.Foldout(_labelsFoldout, "Label Settings", true);
            if (!_labelsFoldout) return;

            EditorGUI.indentLevel++;

            // ── Street names (flat, aligned to road)
            _labelSettings.ShowStreetNames = EditorGUILayout.Toggle("Street Names", _labelSettings.ShowStreetNames);
            if (_labelSettings.ShowStreetNames)
            {
                EditorGUI.indentLevel++;
                _labelSettings.StreetLabelColor = EditorGUILayout.ColorField("Color",    _labelSettings.StreetLabelColor);
                _labelSettings.StreetFontSize   = EditorGUILayout.Slider("Font Size",    _labelSettings.StreetFontSize, 1f, 30f);
                _labelSettings.StreetYOffset    = EditorGUILayout.Slider("Y Offset (m)", _labelSettings.StreetYOffset, 0f, 20f);
                EditorGUI.indentLevel--;
            }

            GUILayout.Space(3);

            // ── Area / building names (floating billboard, Google Maps style)
            _labelSettings.ShowAreaNames = EditorGUILayout.Toggle("Area / Building Names", _labelSettings.ShowAreaNames);
            if (_labelSettings.ShowAreaNames)
            {
                EditorGUI.indentLevel++;
                _labelSettings.AreaLabelColor  = EditorGUILayout.ColorField("Color",           _labelSettings.AreaLabelColor);
                _labelSettings.AreaFontSize    = EditorGUILayout.Slider("Font Size",            _labelSettings.AreaFontSize,  1f, 30f);
                _labelSettings.AreaYOffset     = EditorGUILayout.Slider("Float Height (m)",     _labelSettings.AreaYOffset,   0f, 100f);
                _labelSettings.AreaLabelScale  = EditorGUILayout.Slider("Screen Size (px)",    _labelSettings.AreaLabelScale, 10f, 200f);
                EditorGUILayout.HelpBox("🌐 Billboard style: floats above area and always faces camera (Google Maps style). Registered in Area Panel.", MessageType.Info);
                EditorGUI.indentLevel--;
            }

            GUILayout.Space(3);

            // ── Place node names
            _labelSettings.ShowPlaceNames = EditorGUILayout.Toggle("Place Names (nodes)", _labelSettings.ShowPlaceNames);
            if (_labelSettings.ShowPlaceNames)
            {
                EditorGUI.indentLevel++;
                _labelSettings.PlaceLabelColor = EditorGUILayout.ColorField("Color",          _labelSettings.PlaceLabelColor);
                _labelSettings.PlaceFontSize   = EditorGUILayout.Slider("Font Size",          _labelSettings.PlaceFontSize,  1f, 20f);
                _labelSettings.PlaceYOffset    = EditorGUILayout.Slider("Y Offset (m)",       _labelSettings.PlaceYOffset,   0f, 30f);
                _labelSettings.PlaceLabelScale = EditorGUILayout.Slider("Screen Size (px)",  _labelSettings.PlaceLabelScale, 10f, 150f);
                EditorGUI.indentLevel--;
            }

            EditorGUI.indentLevel--;
        }

        // ── Action Buttons ───────────────────────────────────────────────────
        private void DrawActionButtons()
        {
            if (_activeTab == Tab.File)
            {
                EditorGUI.BeginDisabledGroup(string.IsNullOrEmpty(_osmFilePath));
                if (GUILayout.Button("Generate", GUILayout.Height(38)))
                    GenerateFromFile(_osmFilePath);
                EditorGUI.EndDisabledGroup();
            }
            GUILayout.Space(10);
            GUI.color = Color.cyan; // Đổi màu nút cho nổi bật
            if (GUILayout.Button("🚗 Spawn Traffic", GUILayout.Height(30)))
            {
                OnSpawnTrafficClicked();
            }
            GUI.color = Color.white;
            GUILayout.Space(4);
            if (GUILayout.Button("Clear Generated Objects", GUILayout.Height(28)))
                ClearGenerated();
        }

        // ── Building Settings ─────────────────────────────────────────────────
        private void DrawBuildingSettings()
        {
            EditorGUILayout.LabelField("Building Materials", EditorStyles.boldLabel);
            if (_so != null)
            {
                _so.Update();
                EditorGUILayout.PropertyField(_so.FindProperty("_buildingMaterialProfileAsset"), true);
                _so.ApplyModifiedProperties();
                
                // Show asset selection help
                if (_buildingMaterialProfileAsset == null)
                {
                    EditorGUILayout.HelpBox("⚠ Drag BuildingMaterialProfile.asset here, or create one via: Create > OSM Importer > Building Material Profile", MessageType.Warning);
                }
            }
        }

        // ── Tree Settings ─────────────────────────────────────────────────────
        private void DrawTreeSettings()
        {
            EditorGUILayout.LabelField("Tree Settings", EditorStyles.boldLabel);
            _treePrefab = (GameObject)EditorGUILayout.ObjectField("Tree Prefab", _treePrefab, typeof(GameObject), false);
            
            _fillTrees = EditorGUILayout.Toggle("Fill Empty Spaces", _fillTrees);
            if (_fillTrees)
            {
                EditorGUI.indentLevel++;
                _treeSpacing = EditorGUILayout.Slider("Min Spacing (m)", _treeSpacing, 2f, 50f);
                _treeRoadMargin = EditorGUILayout.Slider("Road Safety Margin (m)", _treeRoadMargin, 0f, 20f);
                _treeBuildingMargin = EditorGUILayout.Slider("Building Safety Margin (m)", _treeBuildingMargin, 0f, 20f);
                EditorGUI.indentLevel--;
            }
        }
    
        // ── Download & Generate ───────────────────────────────────────────────
        private async Task DownloadAndGenerateAsync()
        {
            _isDownloading  = true;
            _downloadFailed = false;
            _downloadStatus = "Starting download...";
            Repaint();

            double mn, mw, mx, me;
            if (_inputMode == InputMode.Center)
                (mn, mw, mx, me) = OSMDownloader.BBoxFromCenter(_centerLat, _centerLon, _radiusMeters);
            else
                (mn, mw, mx, me) = (_minLat, _minLon, _maxLat, _maxLon);

            string filePath = await OSMDownloader.DownloadAsync(
                mn, mw, mx, me,
                progress =>
                {
                    _downloadStatus = progress;
                    Repaint();
                },
                error =>
                {
                    _downloadStatus = error;
                    _downloadFailed = true;
                    Repaint();
                });

            _isDownloading = false;

            if (filePath != null)
            {
                _downloadStatus = $"✔ Downloaded → {Path.GetFileName(filePath)}";
                GenerateFromFile(filePath);
            }

            Repaint();
        }

        private void OnSpawnTrafficClicked()
        {
            // Tìm đối tượng TrafficSpawner trong Scene
            TrafficSpawner spawner = FindFirstObjectByType<TrafficSpawner>();

            if (spawner == null)
            {
                // Nếu chưa có script trong Scene, tự động tạo một GameObject mới
                GameObject go = new GameObject("TrafficManager");
                spawner = go.AddComponent<TrafficSpawner>();
                
                // Gán các thông số mặc định nếu cần
                spawner.CarCount = 15;
                spawner.MotoCount = 20;
            }

            // Thực hiện Spawn
            spawner.ManualSpawn();
            
            Debug.Log("Traffic spawned successfully from Editor!");
        }
        // ── Generate from a file path ─────────────────────────────────────────
        private void GenerateFromFile(string filePath)
        {
            if (!File.Exists(filePath))
            {
                Debug.LogError($"[OSM Importer] File not found: {filePath}");
                return;
            }

            EditorUtility.DisplayProgressBar("OSM Import", "Parsing OSM data...", 0.1f);
            try
            {
                var mapData = OSMParser.Parse(filePath);
                if (mapData.Nodes.Count == 0)
                {
                    EditorUtility.ClearProgressBar();
                    EditorUtility.DisplayDialog("OSM Importer",
                        "No nodes found in the downloaded data.\nTry a larger area or different location.", "OK");
                    return;
                }

                ClearGenerated();
                _generatedRoot = new GameObject("OSM_Map");
                Undo.RegisterCreatedObjectUndo(_generatedRoot, "Generate OSM Map");

                if (_generateRoads)
                {
                    EditorUtility.DisplayProgressBar("OSM Import", "Generating roads...", 0.35f);
                    var p = new GameObject("Roads");
                    p.transform.SetParent(_generatedRoot.transform, false);
                    RoadGenerator.Generate(mapData, p.transform, _buildingMaterialProfileAsset.roadMaterial, _scale, _roadWidthMultiplier);
                }

                if (_generateBuildings)
                {
                    EditorUtility.DisplayProgressBar("OSM Import", "Generating buildings...", 0.65f);
                    var p = new GameObject("Buildings");
                    p.transform.SetParent(_generatedRoot.transform, false);

                    if (_buildingMaterialProfileAsset != null)
                    {
                        BuildingMaker.Generate(mapData, p.transform, _buildingMaterialProfileAsset, _scale, _buildingMinHeight, _buildingMaxHeight);
                    }
                    else
                    {
                        Debug.LogWarning("[OSM Importer] No BuildingMaterialProfileAsset assigned. Skipping building generation.");
                    }
                    //BuildingGenerator.CombineBuildingsMultiMaterial(p);

                }

                if (_generateWaypoints)
                {
                    EditorUtility.DisplayProgressBar("OSM Import", "Building waypoint graph...", 0.85f);
                    var p = new GameObject("WaypointGraph");
                    p.transform.SetParent(_generatedRoot.transform, false);
                    var graph = p.AddComponent<WaypointGraph>();
                    graph.BuildFromOSM(mapData, _scale);
                    // Persist data so it survives entering Play mode
                    graph.SaveToEntries();
                    UnityEditor.EditorUtility.SetDirty(p);
                }

                if (_generateLabels)
                {
                    EditorUtility.DisplayProgressBar("OSM Import", "Generating labels...", 0.93f);
                    var p = new GameObject("Labels");
                    p.transform.SetParent(_generatedRoot.transform, false);
                    LabelGenerator.Generate(mapData, p.transform, _labelSettings, _scale);

                    // Spawn MapAreaPanel if not already in scene
                    if (UnityEngine.Object.FindFirstObjectByType<OSMImporter.Map.MapAreaPanel>() == null)
                    {
                        var uiGO = new GameObject("OSM_AreaPanel");
                        uiGO.AddComponent<OSMImporter.Map.MapAreaPanel>();
                        Undo.RegisterCreatedObjectUndo(uiGO, "Spawn OSM Area Panel");
                    }

                    // Auto-attach MapCameraController to Main Camera if not present
                    // Camera mainCam = Camera.main;
                    // if (mainCam != null && mainCam.GetComponent<OSMImporter.MapCameraController>() == null)
                    // {
                    //     var ctrl = mainCam.gameObject.AddComponent<OSMImporter.MapCameraController>();
                    //     // Position camera top-down over the map centre
                    //     mainCam.transform.position = new Vector3(0, 150f * _scale, 0);
                    //     mainCam.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                    //     Undo.RegisterCreatedObjectUndo(ctrl, "Add MapCameraController");
                    //     Debug.Log("[OSM] MapCameraController added to Main Camera. WASD/scroll/middle-drag to navigate.");
                    // }
                }

                if (_generateGround)
                {
                    EditorUtility.DisplayProgressBar("OSM Import", "Creating ground plane...", 0.96f);
                    CreateGroundPlane(_generatedRoot.transform, mapData, _scale);
                }

                if (_generateTraffic)
                {
                    EditorUtility.DisplayProgressBar("OSM Import", "Setting up traffic...", 0.97f);
                    // Clean up old spawner
                    if (GameObject.Find("OSM_Traffic") is GameObject oldTraffic)
                        Undo.DestroyObjectImmediate(oldTraffic);

                    var trafficGO = new GameObject("OSM_Traffic");
                    Undo.RegisterCreatedObjectUndo(trafficGO, "Generate OSM Traffic");
                    var spawner          = trafficGO.AddComponent<TrafficSpawner>();
                    spawner.CarCount     = _carCount;
                    spawner.MotoCount    = _motoCount;
                    spawner.BusCount     = _busCount;
                    spawner.SpeedScale   = _trafficSpeedScale;
                    Debug.Log($"[OSM] TrafficSpawner added — {_carCount} cars, {_motoCount} motos, {_busCount} buses. Press Play to start traffic.");
                }

                if (_generateTrees)
                {
                    EditorUtility.DisplayProgressBar("OSM Import", "Generating trees...", 0.75f);
                    var p = new GameObject("Trees");
                    p.transform.SetParent(_generatedRoot.transform, false);
                    // Gọi TreeGenerator để tạo cây dựa trên dữ liệu bản đồ và prefab[cite: 3]
                    TreeGenerator.Generate(mapData, p.transform, _buildingMaterialProfileAsset.treesPrefab, _scale, 
                        fillTrees: _fillTrees, treeSpacing: _treeSpacing, roadMargin: _treeRoadMargin, buildingMargin: _treeBuildingMargin,
                        roadWidthMultiplier: _roadWidthMultiplier);
                }

                if (_generateGrass)
                {
                    
                    EditorUtility.DisplayProgressBar("OSM Import", "Generating landscape...", 0.80f);
                    var p = new GameObject("Landscape");
                    p.transform.SetParent(_generatedRoot.transform, false);
                    // Gọi LandscapeGenerator để tạo cỏ và nước dựa trên dữ liệu bản đồ và material
                    LandscapeGenerator.Generate(mapData, p.transform, _buildingMaterialProfileAsset, _scale);
                    
                }

                if (SceneView.lastActiveSceneView != null)
                    SceneView.lastActiveSceneView.LookAt(Vector3.zero, Quaternion.Euler(60, 0, 0), 500f * _scale);
            }
            finally { EditorUtility.ClearProgressBar(); }
        }

        // ── Helpers ───────────────────────────────────────────────────────────
        private void ClearGenerated()
        {
            if (_generatedRoot != null) Undo.DestroyObjectImmediate(_generatedRoot);
            if (GameObject.Find("OSM_Map")        is GameObject e)   Undo.DestroyObjectImmediate(e);
            if (GameObject.Find("OSM_AreaPanel")  is GameObject ui)  Undo.DestroyObjectImmediate(ui);
            if (GameObject.Find("OSMAreaRegistry") is GameObject reg) Undo.DestroyObjectImmediate(reg);
            if (GameObject.Find("OSM_Traffic")    is GameObject tr)  Undo.DestroyObjectImmediate(tr);
        }

        /// <summary>
        /// Creates a flat ground quad sized to the OSM bounding box so the map
        /// rests on a clearly visible coloured surface during Play mode.
        /// </summary>
        public void CreateGroundPlane(Transform parent, OSMMapData mapData, float scale)
        {
            // Estimate world-space extents from the OSM bounds
            double latSpan = mapData.Bounds.MaxLat - mapData.Bounds.MinLat;
            double lonSpan = mapData.Bounds.MaxLon - mapData.Bounds.MinLon;
            const double MetersPerDeg = 111320.0;
            float width  = (float)(lonSpan * MetersPerDeg * scale) * 3.5f;
            float depth  = (float)(latSpan * MetersPerDeg * scale) * 3.5f;
            // Ensure a sensible minimum
            width = Mathf.Max(width, 800f * scale);
            depth = Mathf.Max(depth, 800f * scale);

            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "GroundPlane";
            go.transform.SetParent(parent, false);
            go.transform.localPosition    = new Vector3(0f, -0.05f, 0f);
            go.transform.localRotation    = Quaternion.Euler(90f, 0f, 0f);
            go.transform.localScale       = new Vector3(width, depth, 1f);

            // Remove collider — it's purely cosmetic
            Object.DestroyImmediate(go.GetComponent<MeshCollider>());

            // Apply ground material
            //var mat = CreateMaterial("OSM_Ground", _groundColor);
            // Make it slightly rougher / unlit so it doesn't wash out under directional light
            var mat = _buildingMaterialProfileAsset != null ? _buildingMaterialProfileAsset.groundMaterial : CreateMaterial("OSM_Ground", _groundColor);

            float tileSize = 2.0f; 
            float tilingX = width / tileSize;
            float tilingZ = depth / tileSize;

            // Thiết lập độ lặp lại của Texture
            if (mat.HasProperty("_BaseMap"))
            {
                mat.SetTextureScale("_BaseMap", new Vector2(tilingX, tilingZ));
            }
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.05f);
            if (mat.HasProperty("_Metallic"))   mat.SetFloat("_Metallic",   0f);
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;

            Undo.RegisterCreatedObjectUndo(go, "Generate Ground Plane");
        }

        private Material CreateMaterial(string name, Color color)
        {
            Debug.Log("called");
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            bool isUrp = shader != null;
            if (!isUrp) shader = Shader.Find("Standard");

            Material mat = new Material(shader) { name = name };
            if (isUrp) mat.SetColor("_BaseColor", color); else mat.color = color;

            string matsDir = "Assets/OSMImporter/Materials";
            if (!AssetDatabase.IsValidFolder(matsDir))
            {
                if (!AssetDatabase.IsValidFolder("Assets/OSMImporter"))
                    AssetDatabase.CreateFolder("Assets", "OSMImporter");
                AssetDatabase.CreateFolder("Assets/OSMImporter", "Materials");
            }

            string path = $"{matsDir}/{name}.mat";
            Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
            {
                if (isUrp) existing.SetColor("_BaseColor", color); else existing.color = color;
                return existing;
            }
            AssetDatabase.CreateAsset(mat, path);
            AssetDatabase.SaveAssets();
            return mat;
        }
    }
}
