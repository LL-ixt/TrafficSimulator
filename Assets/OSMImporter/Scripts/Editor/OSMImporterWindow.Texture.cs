using UnityEngine;
using UnityEditor;
using System.IO;
using System.IO.Compression;

namespace OSMImporter.Editor
{
    public partial class OSMImporterWindow : EditorWindow
    {
        // ── Texture Settings tab ──────────────────────────────────────────────
        private string _zipFilePath = "";
        private string _textureStatus = "";

        // ── Texture Tab ───────────────────────────────────────────────────────
        private void DrawTextureTab()
        {
            EditorGUILayout.HelpBox(
                "Zip file should contain textures (.png/.jpg) for building facades.\n" +
                "Clicking 'Process' will extract them to Assets/OSMImporter/Textures and create Materials.",
                MessageType.Info);

            GUILayout.Space(6);
            EditorGUILayout.BeginHorizontal();
            _zipFilePath = EditorGUILayout.TextField("Zip File Path", _zipFilePath);
            if (GUILayout.Button("Browse", GUILayout.Width(70)))
            {
                string p = EditorUtility.OpenFilePanel("Select Texture ZIP", Application.dataPath, "zip");
                if (!string.IsNullOrEmpty(p)) 
                    _zipFilePath = p;
            }
            EditorGUILayout.EndHorizontal();

            GUILayout.Space(10);
            EditorGUI.BeginDisabledGroup(string.IsNullOrEmpty(_zipFilePath));
            if (GUILayout.Button("📦 Extract & Create Materials", GUILayout.Height(38)))
            {
                ProcessTextureZip(_zipFilePath);
            }
            EditorGUI.EndDisabledGroup();

            if (!string.IsNullOrEmpty(_textureStatus))
            {
                GUILayout.Space(10);
                EditorGUILayout.HelpBox(_textureStatus, MessageType.None);
            }
        }

        private void ProcessTextureZip(string zipPath)
        {
            // if (!File.Exists(zipPath)) return;

            // string targetFolder = Path.Combine(Application.dataPath, "OSMImporter", "Textures");

            // if (!Directory.Exists(targetFolder)) 
            //     Directory.CreateDirectory(targetFolder);

            // try
            // {
            //     EditorUtility.DisplayProgressBar("Texture Processor", "Extracting ZIP...", 0.2f);
                
            //     // Giải nén file
            //     using (ZipArchive archive = ZipFile.OpenRead(zipPath))
            //     {
            //         foreach (ZipArchiveEntry entry in archive.Entries)
            //         {
            //             if (string.IsNullOrEmpty(entry.Name)) continue; // Bỏ qua thư mục
            //             string outPath = Path.Combine(targetFolder, entry.Name);
            //             entry.ExtractToFile(outPath, true);
            //         }
            //     }

            //     AssetDatabase.Refresh();
            //     EditorUtility.DisplayProgressBar("Texture Processor", "Creating Materials...", 0.6f);

            //     // Quét thư mục Textures để tạo Materials
            //     string relativeTexFolder = "Assets/OSMImporter/Textures";
            //     string[] files = Directory.GetFiles(targetFolder);
            //     int count = 0;

            //     foreach (string file in files)
            //     {
            //         string ext = Path.GetExtension(file).ToLower();
            //         if (ext == ".png" || ext == ".jpg" || ext == ".jpeg")
            //         {
            //             string fileName = Path.GetFileNameWithoutExtension(file);
            //             string assetPath = $"{relativeTexFolder}/{Path.GetFileName(file)}";
                        
            //             // Load texture vừa import
            //             Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
            //             if (tex != null)
            //             {
            //                 // Tạo Material bằng hàm helper có sẵn
            //                 Material newMat = CreateMaterial($"Mat_{fileName}", Color.white);
                            
            //                 // Gán Texture vào Material (Hỗ trợ cả URP và Standard)
            //                 if (newMat.HasProperty("_BaseMap")) newMat.SetTexture("_BaseMap", tex);
            //                 else if (newMat.HasProperty("_MainTex")) newMat.SetTexture("_MainTex", tex);
                            
            //                 string lowerName = fileName.ToLower();

            //                 if (lowerName.Contains("apartment"))
            //                 {
            //                     _apartment = newMat;
            //                 }
            //                 else if (lowerName.Contains("dormitory") || lowerName.Contains("ktx"))
            //                 {
            //                     _dormitory = newMat;
            //                 }
            //                 else if (lowerName.Contains("school") || lowerName.Contains("edu"))
            //                 {
            //                     _educational = newMat;
            //                 }
            //                 else if (lowerName.Contains("vintagetubehouse"))
            //                 {
            //                     _vintageTubeHouse = newMat;
            //                 }
            //                 else if (lowerName.Contains("moderntubehouse"))
            //                 {
            //                     _modernTubeHouse = newMat;
            //                 }
            //                 else if (lowerName.Contains("mall"))
            //                 {
            //                     _mallBuilding = newMat;
            //                 }
            //                 else if (lowerName.Contains("redroof"))
            //                     _redRoofMaterial = newMat;
            //                 else if (lowerName.Contains("blueroof"))
            //                     _blueRoofMaterial = newMat;
            //                 else if (lowerName.Contains("concreteroof"))
            //                     _concreteRoofMaterial = newMat;
            //                 else if (lowerName.Contains("tiledroof"))
            //                     _tiledRoofMaterial = newMat;
            //                 else if (lowerName.Contains("sidewalk") || lowerName.Contains("pavement"))
            //                 {
            //                     _sidewalkMaterial = newMat;
            //                 }
            //                 else if (lowerName.Contains("grass") || lowerName.Contains("lawn"))
            //                 {
            //                     _grassMaterial = newMat;
            //                 }    
            //                 count++;
            //             }
            //         }
            //     }

            //     _textureStatus = $"Successfully processed {count} textures and materials.";
            //     AssetDatabase.SaveAssets();
            // }
            // catch (System.Exception e)
            // {
            //     Debug.LogError($"[Texture Processor] Error: {e.Message}");
            //     _textureStatus = "Error processing ZIP file. See console.";
            // }
            // finally
            // {
            //     EditorUtility.ClearProgressBar();
            // }
        }
    }
}
