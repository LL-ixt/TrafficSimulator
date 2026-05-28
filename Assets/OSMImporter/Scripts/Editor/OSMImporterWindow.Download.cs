using UnityEngine;
using UnityEditor;
using OSMImporter.Generators;

namespace OSMImporter.Editor
{
    public partial class OSMImporterWindow : EditorWindow
    {
        // ── Download tab ──────────────────────────────────────────────────────
        private enum InputMode { Center, BoundingBox }
        private InputMode _inputMode = InputMode.Center;

        // Center + radius
        private double _centerLat = 21.0285;   // Hanoi default
        private double _centerLon = 105.8542;
        private float  _radiusMeters = 500f;

        // Bounding box
        private double _minLat = 21.0245, _minLon = 105.8488;
        private double _maxLat = 21.0320, _maxLon = 105.8600;

        // Download state
        private bool   _isDownloading = false;
        private string _downloadStatus = "";
        private bool   _downloadFailed = false;

        // ── Download Tab ─────────────────────────────────────────────────────
        private void DrawDownloadTab()
        {
            EditorGUILayout.HelpBox(
                "Fetch map data directly from OpenStreetMap via the Overpass API.\n" +
                "Choose a center point + radius, or specify an exact bounding box.",
                MessageType.Info);
            GUILayout.Space(6);

            // Input mode toggle
            _inputMode = (InputMode)EditorGUILayout.EnumPopup("Input Mode", _inputMode);
            GUILayout.Space(4);

            if (_inputMode == InputMode.Center)
            {
                _centerLat    = EditorGUILayout.DoubleField("Center Latitude",  _centerLat);
                _centerLon    = EditorGUILayout.DoubleField("Center Longitude", _centerLon);
                _radiusMeters = EditorGUILayout.Slider("Radius (m)", _radiusMeters, 100f, 5000f);

                // Preview bbox
                var (mn, mw, mx, me) = OSMDownloader.BBoxFromCenter(_centerLat, _centerLon, _radiusMeters);
                EditorGUI.BeginDisabledGroup(true);
                EditorGUILayout.LabelField("→ BBox",
                    $"{mn:F5},{mw:F5}  →  {mx:F5},{me:F5}",
                    EditorStyles.miniLabel);
                EditorGUI.EndDisabledGroup();
            }
            else
            {
                EditorGUILayout.LabelField("South-West corner", EditorStyles.boldLabel);
                _minLat = EditorGUILayout.DoubleField("  Min Lat (South)", _minLat);
                _minLon = EditorGUILayout.DoubleField("  Min Lon (West)",  _minLon);
                EditorGUILayout.LabelField("North-East corner", EditorStyles.boldLabel);
                _maxLat = EditorGUILayout.DoubleField("  Max Lat (North)", _maxLat);
                _maxLon = EditorGUILayout.DoubleField("  Max Lon (East)",  _maxLon);
            }

            GUILayout.Space(8);

            // Status area
            if (_isDownloading)
            {
                EditorGUILayout.HelpBox(_downloadStatus, MessageType.None);
                Repaint();
            }
            else if (_downloadFailed)
                EditorGUILayout.HelpBox(_downloadStatus, MessageType.Error);
            else if (!string.IsNullOrEmpty(_downloadStatus))
                EditorGUILayout.HelpBox(_downloadStatus, MessageType.None);

            GUILayout.Space(4);

            // Download + Generate button
            EditorGUI.BeginDisabledGroup(_isDownloading);
            if (GUILayout.Button(_isDownloading ? "⏳  Downloading..." : "⬇  Download & Generate", GUILayout.Height(38)))
                _ = DownloadAndGenerateAsync();
            EditorGUI.EndDisabledGroup();

            GUILayout.Space(4);
            EditorGUILayout.LabelField(
                "💡 Tip: Keep the area small (< 1 km²) to stay within Overpass limits.",
                EditorStyles.wordWrappedMiniLabel);

            // Quick preset buttons
            GUILayout.Space(6);
            EditorGUILayout.LabelField("Quick Presets", EditorStyles.boldLabel);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Hanoi Center")) SetCenter(21.0285, 105.8542);
            if (GUILayout.Button("Ho Chi Minh")) SetCenter(10.7769, 106.7009);
            if (GUILayout.Button("Da Nang"))     SetCenter(16.0544, 108.2022);
            EditorGUILayout.EndHorizontal();
        }

        private void SetCenter(double lat, double lon)
        {
            _centerLat = lat;
            _centerLon = lon;
            _inputMode = InputMode.Center;
        }
    }
}
