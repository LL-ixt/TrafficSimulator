using UnityEngine;
using UnityEditor;

namespace OSMImporter.Editor
{
    public partial class OSMImporterWindow : EditorWindow
    {
        // ── File tab ──────────────────────────────────────────────────────────
        private string _osmFilePath = "";

        // ── File Tab ──────────────────────────────────────────────────────────
        private void DrawFileTab()
        {
            EditorGUILayout.HelpBox(
                "1. Export a .osm file from openstreetmap.org\n" +
                "2. Place it anywhere on disk\n" +
                "3. Select it below and click Generate",
                MessageType.Info);
            GUILayout.Space(6);
            EditorGUILayout.BeginHorizontal();
            _osmFilePath = EditorGUILayout.TextField("File Path", _osmFilePath);
            if (GUILayout.Button("Browse", GUILayout.Width(70)))
            {
                string p = EditorUtility.OpenFilePanel("Select OSM File", Application.dataPath, "osm");
                if (!string.IsNullOrEmpty(p)) 
                    _osmFilePath = p;
            }
            EditorGUILayout.EndHorizontal();
        }
    }
}
