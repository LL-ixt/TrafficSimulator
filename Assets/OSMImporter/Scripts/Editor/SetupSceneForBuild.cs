using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using OSMImporter.Generators;
using OSMImporter.UI;

namespace OSMImporter.Editor
{
    [InitializeOnLoad]
    public static class SetupSceneForBuild
    {
        static SetupSceneForBuild()
        {
            EditorApplication.delayCall += CheckAutoBuild;
            EditorApplication.update -= CheckAutoBuild;
            EditorApplication.update += CheckAutoBuild;
        }

        private static void CheckAutoBuild()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string triggerFile = Path.Combine(projectRoot, "Library", "trigger_build.txt");
            if (File.Exists(triggerFile))
            {
                try
                {
                    File.Delete(triggerFile);
                }
                catch { }

                Debug.Log("[AutoBuild] Trigger file detected! Starting BuildStandalonePlayer...");
                BuildStandalonePlayer();
            }
        }

        [MenuItem("Tools/Setup Build Scene & Config")]
        public static void SetupScene()
        {
            string scenePath = "Assets/Scenes/SampleScene.unity";
            Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);

            // 1. Kiểm tra hoặc tạo GameObject OSM_Runtime_Manager
            var managerGO = GameObject.Find("OSM_Runtime_Manager");
            if (managerGO == null)
            {
                managerGO = new GameObject("OSM_Runtime_Manager");
                Undo.RegisterCreatedObjectUndo(managerGO, "Create OSM_Runtime_Manager");
            }

            var importer = managerGO.GetComponent<RuntimeOSMImporter>();
            if (importer == null)
            {
                importer = managerGO.AddComponent<RuntimeOSMImporter>();
            }

            // Gán các Asset & Material
            importer.buildingMaterialProfile = AssetDatabase.LoadAssetAtPath<BuildingMaterialProfileAsset>(
                "Assets/OSMImporter/Materials/BuildingMaterialProfile.asset");
            importer.roadMaterial = AssetDatabase.LoadAssetAtPath<Material>(
                "Assets/OSMImporter/Materials/OSM_Road.mat");
            importer.roadMarkerDashedMaterial = AssetDatabase.LoadAssetAtPath<Material>(
                "Assets/OSMImporter/Materials/OSM_Road_Marker_Dashed.mat");
            importer.roadMarkerEdgeMaterial = AssetDatabase.LoadAssetAtPath<Material>(
                "Assets/OSMImporter/Materials/OSM_Road_Marker_Edge.mat");
            importer.buildingMaterial = AssetDatabase.LoadAssetAtPath<Material>(
                "Assets/OSMImporter/Materials/OSM_Building.mat");
            importer.waterMaterial = AssetDatabase.LoadAssetAtPath<Material>(
                "Assets/OSMImporter/Materials/OSM_Water.mat");
            importer.groundMaterial = AssetDatabase.LoadAssetAtPath<Material>(
                "Assets/OSMImporter/Materials/OSM_Ground.mat");

            // Thêm UI
            var ui = managerGO.GetComponent<RuntimeOSMImporterUI>();
            if (ui == null)
            {
                ui = managerGO.AddComponent<RuntimeOSMImporterUI>();
            }
            ui.Importer = importer;

            // 2. Kiểm tra Main Camera
            Camera mainCam = Camera.main;
            if (mainCam == null)
            {
                var camGO = new GameObject("Main Camera");
                mainCam = camGO.AddComponent<Camera>();
                camGO.tag = "MainCamera";
                camGO.AddComponent<AudioListener>();
            }

            var camCtrl = mainCam.GetComponent<MapCameraController>();
            if (camCtrl == null)
            {
                camCtrl = mainCam.gameObject.AddComponent<MapCameraController>();
            }
            mainCam.transform.position = new Vector3(0, 150f, 0);
            mainCam.transform.rotation = Quaternion.Euler(65f, 0f, 0f);

            // 3. Kiểm tra & Cấu hình Directional Light với Soft Shadows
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

            // Cấu hình Ambient Lighting tự nhiên để các mặt khuất có tương phản rõ rệt
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.72f, 0.78f, 0.86f);
            RenderSettings.ambientEquatorColor = new Color(0.60f, 0.63f, 0.66f);
            RenderSettings.ambientGroundColor = new Color(0.40f, 0.42f, 0.40f);

            // 4. Lưu Scene
            EditorUtility.SetDirty(managerGO);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            // 5. Cập nhật Build Settings Scene List
            EditorBuildSettingsScene[] scenes = new EditorBuildSettingsScene[]
            {
                new EditorBuildSettingsScene(scenePath, true)
            };
            EditorBuildSettings.scenes = scenes;

            // 6. Tạo thư mục Maps mẫu
            PrepareSampleMaps();

            Debug.Log("[SetupSceneForBuild] ✅ Scene và Build Settings đã được cấu hình hoàn tất!");
        }

        [MenuItem("Tools/Build Standalone EXE")]
        public static void BuildStandalonePlayer()
        {
            SetupScene();

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string buildPath = Path.Combine(projectRoot, "Builds", "3DStreetMap.exe");

            BuildPlayerOptions buildPlayerOptions = new BuildPlayerOptions();
            buildPlayerOptions.scenes = new[] { "Assets/Scenes/SampleScene.unity" };
            buildPlayerOptions.locationPathName = buildPath;
            buildPlayerOptions.target = BuildTarget.StandaloneWindows64;
            buildPlayerOptions.options = BuildOptions.None;

            var report = BuildPipeline.BuildPlayer(buildPlayerOptions);
            Debug.Log($"[Build] Result: {report.summary.result}, Total size: {report.summary.totalSize} bytes, Output: {buildPath}");
        }

        private static void PrepareSampleMaps()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string buildsMapsDir = Path.Combine(projectRoot, "Builds", "Maps");
            string streamingMapsDir = Path.Combine(Application.streamingAssetsPath, "Maps");

            if (!Directory.Exists(buildsMapsDir)) Directory.CreateDirectory(buildsMapsDir);
            if (!Directory.Exists(streamingMapsDir)) Directory.CreateDirectory(streamingMapsDir);

            string sampleFile = Path.Combine(Application.dataPath, "OSMImporter", "SampleData", "sample_hanoi.osm");
            if (File.Exists(sampleFile))
            {
                File.Copy(sampleFile, Path.Combine(buildsMapsDir, "sample_hanoi.osm"), true);
                File.Copy(sampleFile, Path.Combine(streamingMapsDir, "sample_hanoi.osm"), true);
                Debug.Log("[SetupSceneForBuild] Copied sample_hanoi.osm to Builds/Maps and StreamingAssets/Maps");
            }
        }
    }
}
