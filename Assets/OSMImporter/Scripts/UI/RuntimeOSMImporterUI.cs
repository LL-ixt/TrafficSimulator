using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using OSMImporter.Data;
using OSMImporter.Generators;

namespace OSMImporter.UI
{
    /// <summary>
    /// Runtime User Interface replicating OSMImporterWindow.cs 100% in appearance, tabs, fields, and logic.
    /// </summary>
    public class RuntimeOSMImporterUI : MonoBehaviour
    {
        [Header("References")]
        public RuntimeOSMImporter Importer;

        // Unity Dark Theme Color Palette
        private static readonly Color COL_WINDOW_BG   = new Color(0.22f, 0.22f, 0.22f, 1.00f); // #383838
        private static readonly Color COL_TITLEBAR     = new Color(0.14f, 0.14f, 0.14f, 1.00f); // #242424
        private static readonly Color COL_TAB_ACTIVE   = new Color(0.23f, 0.35f, 0.48f, 1.00f); // Unity selected toolbar blue
        private static readonly Color COL_TAB_INACTIVE = new Color(0.18f, 0.18f, 0.18f, 1.00f); // #2E2E2E
        private static readonly Color COL_HELPBOX_BG   = new Color(0.16f, 0.16f, 0.16f, 1.00f); // #292929
        private static readonly Color COL_INPUT_BG     = new Color(0.16f, 0.16f, 0.16f, 1.00f); // #292929
        private static readonly Color COL_BTN_NORMAL   = new Color(0.33f, 0.33f, 0.33f, 1.00f); // #545454
        private static readonly Color COL_BTN_HOVER    = new Color(0.40f, 0.40f, 0.40f, 1.00f);
        private static readonly Color COL_BTN_PRESS    = new Color(0.25f, 0.25f, 0.25f, 1.00f);
        private static readonly Color COL_TEXT_MAIN    = new Color(0.88f, 0.88f, 0.88f, 1.00f); // #E0E0E0
        private static readonly Color COL_TEXT_MUTED   = new Color(0.60f, 0.60f, 0.60f, 1.00f); // #999999
        private static readonly Color COL_TEXT_WARN    = new Color(0.95f, 0.75f, 0.25f, 1.00f);
        private static readonly Color COL_CHECK_TICK   = new Color(0.88f, 0.88f, 0.88f, 1.00f);
        private static readonly Color COL_BACKDROP     = new Color(0.08f, 0.08f, 0.08f, 0.85f);

        // State matching OSMImporterWindow
        private enum Tab { Download, File }
        private Tab _activeTab = Tab.Download;

        private enum InputMode { Center, BoundingBox }
        private InputMode _inputMode = InputMode.Center;

        // Center + radius
        private double _centerLat = 21.0285;
        private double _centerLon = 105.8542;
        private float  _radiusMeters = 500f;

        // Bounding box
        private double _minLat = 21.0245, _minLon = 105.8488;
        private double _maxLat = 21.0320, _maxLon = 105.8600;

        // Download state
        private bool   _isDownloading = false;
        private string _downloadStatus = "";

        // File path
        private string _osmFilePath = "";

        // Shared settings
        private readonly RuntimeImporterSettings _settings = new RuntimeImporterSettings();

        // UI References
        private GameObject _backdrop;
        private GameObject _window;
        private GameObject _downloadTabContent;
        private GameObject _fileTabContent;
        private Image      _tabDownloadBg;
        private Image      _tabFileBg;
        private Text       _bboxPreviewText;
        private Text       _downloadStatusText;
        private GameObject _downloadStatusBox;
        private InputField _centerLatInput;
        private InputField _centerLonInput;
        private InputField _filePathInput;
        private Button     _btnDownloadGenerate;
        private Button     _btnFileGenerate;
        private GameObject _hudButton;

        private void Start()
        {
            if (Importer == null)
                Importer = FindFirstObjectByType<RuntimeOSMImporter>();

            // Default sample file path
            _osmFilePath = Path.Combine(Application.dataPath, "..", "Builds", "Maps", "sample_hanoi.osm");
            if (!File.Exists(_osmFilePath))
            {
                string inAssets = Path.Combine(Application.dataPath, "OSMImporter", "SampleData", "sample_hanoi.osm");
                if (File.Exists(inAssets)) _osmFilePath = inAssets;
            }

            EnsureEventSystem();
            BuildUI();
            SwitchTab(Tab.Download);
            UpdateBBoxPreview();
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                ToggleWindow();
            }
        }

        private void EnsureEventSystem()
        {
            if (FindFirstObjectByType<EventSystem>() == null)
            {
                var es = new GameObject("EventSystem");
                es.AddComponent<EventSystem>();
                es.AddComponent<StandaloneInputModule>();
            }
        }

        public void ToggleWindow()
        {
            if (_isDownloading) return;
            bool show = !_window.activeSelf;
            _window.SetActive(show);
            _backdrop.SetActive(show);
        }

        // ══════════════════════════════════════════════════════════════════
        // UI CONSTRUCTION (Exact OSMImporterWindow Replica)
        // ══════════════════════════════════════════════════════════════════

        private void BuildUI()
        {
            // Canvas
            var canvasGO = new GameObject("OSMImporter_Canvas");
            canvasGO.transform.SetParent(transform, false);
            var canvas = canvasGO.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 200;

            var scaler = canvasGO.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;

            canvasGO.AddComponent<GraphicRaycaster>();

            // Dark Backdrop
            _backdrop = MakeRect(canvasGO.transform, "Backdrop", COL_BACKDROP);
            var bdRT = _backdrop.GetComponent<RectTransform>();
            bdRT.anchorMin = Vector2.zero; bdRT.anchorMax = Vector2.one;
            bdRT.offsetMin = bdRT.offsetMax = Vector2.zero;

            // In-game HUD Button (top-left button to reopen window)
            BuildHudButton(canvasGO.transform);

            // Floating Window (Width: 460, Height: 780)
            _window = MakeRect(canvasGO.transform, "OSMImporter_Window", COL_WINDOW_BG);
            var winRT = _window.GetComponent<RectTransform>();
            winRT.anchorMin = winRT.anchorMax = new Vector2(0.5f, 0.5f);
            winRT.pivot = new Vector2(0.5f, 0.5f);
            winRT.sizeDelta = new Vector2(460, 780);

            // Title Bar
            BuildTitleBar(_window.transform);

            // Tab Bar ("OSM Importer" Tab + "⋮" menu)
            BuildEditorTabBar(_window.transform);

            // Scrollable Content View
            var scrollView = BuildScrollView(_window.transform);
            var content = scrollView.transform.Find("Viewport/Content");

            // Header: "OSM Street Importer"
            var headerLbl = MakeLabel(content, "OSM Street Importer", 14, Color.white, TextAnchor.MiddleLeft);
            headerLbl.fontStyle = FontStyle.Bold;
            var hLE = headerLbl.gameObject.AddComponent<LayoutElement>();
            hLE.preferredHeight = 24;
            hLE.minHeight = 24;

            // Tabs Toolbar: [ 📡 Download from OSM ] [ 📂 Load .osm File ]
            BuildTabsToolbar(content);

            // Content for Download Tab
            _downloadTabContent = new GameObject("DownloadTabContent");
            _downloadTabContent.transform.SetParent(content, false);
            _downloadTabContent.AddComponent<RectTransform>();
            var dtVLG = _downloadTabContent.AddComponent<VerticalLayoutGroup>();
            dtVLG.spacing = 6;
            dtVLG.childControlWidth = true;
            dtVLG.childControlHeight = true;
            dtVLG.childForceExpandWidth = true;
            dtVLG.childForceExpandHeight = false;
            BuildDownloadTab(_downloadTabContent.transform);

            // Content for File Tab
            _fileTabContent = new GameObject("FileTabContent");
            _fileTabContent.transform.SetParent(content, false);
            _fileTabContent.AddComponent<RectTransform>();
            var ftVLG = _fileTabContent.AddComponent<VerticalLayoutGroup>();
            ftVLG.spacing = 6;
            ftVLG.childControlWidth = true;
            ftVLG.childControlHeight = true;
            ftVLG.childForceExpandWidth = true;
            ftVLG.childForceExpandHeight = false;
            BuildFileTab(_fileTabContent.transform);

            // Shared Settings
            BuildSharedSettings(content);

            // Action Buttons
            BuildActionButtons(content);

            // Force layout pass
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(content.GetComponent<RectTransform>());
        }

        private void BuildHudButton(Transform parent)
        {
            _hudButton = MakeRect(parent, "HUD_OSM_Button", COL_TITLEBAR);
            var rt = _hudButton.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0, 1);
            rt.sizeDelta = new Vector2(170, 36);
            rt.anchoredPosition = new Vector2(12, -12);

            var btn = _hudButton.AddComponent<Button>();
            btn.targetGraphic = _hudButton.GetComponent<Image>();
            var bc = btn.colors;
            bc.normalColor = COL_TITLEBAR;
            bc.highlightedColor = COL_TAB_ACTIVE;
            bc.pressedColor = COL_BTN_PRESS;
            btn.colors = bc;
            btn.onClick.AddListener(ToggleWindow);

            MakeLabel(_hudButton.transform, "OSM Importer (Esc)", 12, COL_TEXT_MAIN, TextAnchor.MiddleCenter);
        }

        private void BuildTitleBar(Transform parent)
        {
            var bar = MakeRect(parent, "TitleBar", COL_TITLEBAR);
            var rt = bar.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(0.5f, 1);
            rt.sizeDelta = new Vector2(0, 28);
            rt.anchoredPosition = Vector2.zero;

            // Icon + Title
            var title = MakeLabel(bar.transform, "  OSM Importer", 11, COL_TEXT_MUTED, TextAnchor.MiddleLeft);
            var tRT = title.GetComponent<RectTransform>();
            tRT.anchorMin = Vector2.zero; tRT.anchorMax = Vector2.one;
            tRT.offsetMin = new Vector2(10, 0); tRT.offsetMax = new Vector2(-80, 0);

            // Close button (✕)
            var closeBtn = MakeRect(bar.transform, "CloseBtn", Color.clear);
            var cRT = closeBtn.GetComponent<RectTransform>();
            cRT.anchorMin = cRT.anchorMax = new Vector2(1, 0.5f);
            cRT.pivot = new Vector2(1, 0.5f);
            cRT.sizeDelta = new Vector2(28, 24);
            cRT.anchoredPosition = new Vector2(-4, 0);
            var cb = closeBtn.AddComponent<Button>();
            MakeLabel(closeBtn.transform, "✕", 12, COL_TEXT_MUTED, TextAnchor.MiddleCenter);
            cb.onClick.AddListener(ToggleWindow);
        }

        private void BuildEditorTabBar(Transform parent)
        {
            var tabBar = MakeRect(parent, "EditorTabBar", COL_TITLEBAR);
            var rt = tabBar.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(0.5f, 1);
            rt.sizeDelta = new Vector2(0, 24);
            rt.anchoredPosition = new Vector2(0, -28);

            // Tab Item
            var tabItem = MakeRect(tabBar.transform, "TabItem", COL_WINDOW_BG);
            var tRT = tabItem.GetComponent<RectTransform>();
            tRT.anchorMin = new Vector2(0, 0); tRT.anchorMax = new Vector2(0, 1);
            tRT.pivot = new Vector2(0, 0.5f);
            tRT.sizeDelta = new Vector2(120, 0);
            tRT.anchoredPosition = new Vector2(8, 0);

            var tLbl = MakeLabel(tabItem.transform, "OSM Importer", 11, COL_TEXT_MAIN, TextAnchor.MiddleCenter);
            tLbl.fontStyle = FontStyle.Bold;

            // Triple dots icon on right
            var dots = MakeLabel(tabBar.transform, "⋮", 14, COL_TEXT_MUTED, TextAnchor.MiddleRight);
            var dRT = dots.GetComponent<RectTransform>();
            dRT.anchorMin = new Vector2(1, 0); dRT.anchorMax = new Vector2(1, 1);
            dRT.pivot = new Vector2(1, 0.5f);
            dRT.sizeDelta = new Vector2(24, 0);
            dRT.anchoredPosition = new Vector2(-8, 0);
        }

        private GameObject BuildScrollView(Transform parent)
        {
            var sv = new GameObject("ScrollView");
            sv.transform.SetParent(parent, false);
            var rt = sv.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(8, 8);
            rt.offsetMax = new Vector2(-8, -54);

            var sr = sv.AddComponent<ScrollRect>();
            sr.horizontal = false;
            sr.vertical = true;
            sr.scrollSensitivity = 25f;

            // Viewport with RectMask2D (proper runtime clipping without stencil/alpha bugs)
            var vp = new GameObject("Viewport"); vp.transform.SetParent(sv.transform, false);
            var vpRT = vp.AddComponent<RectTransform>();
            vpRT.anchorMin = Vector2.zero; vpRT.anchorMax = Vector2.one;
            vpRT.offsetMin = Vector2.zero; vpRT.offsetMax = new Vector2(-10, 0);
            vp.AddComponent<RectMask2D>();
            sr.viewport = vpRT;

            // Content
            var content = new GameObject("Content"); content.transform.SetParent(vp.transform, false);
            var cRT = content.AddComponent<RectTransform>();
            cRT.anchorMin = new Vector2(0, 1); cRT.anchorMax = new Vector2(1, 1);
            cRT.pivot = new Vector2(0.5f, 1);
            cRT.offsetMin = cRT.offsetMax = Vector2.zero;

            var vlg = content.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 8;
            vlg.padding = new RectOffset(4, 4, 6, 6);
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            var csf = content.AddComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            sr.content = cRT;

            // Scrollbar Vertical
            var sbGO = MakeRect(sv.transform, "ScrollbarVertical", new Color(0.16f, 0.16f, 0.16f, 0.6f));
            var sbRT = sbGO.GetComponent<RectTransform>();
            sbRT.anchorMin = new Vector2(1, 0); sbRT.anchorMax = new Vector2(1, 1);
            sbRT.pivot = new Vector2(1, 0.5f);
            sbRT.sizeDelta = new Vector2(8, 0);
            sbRT.anchoredPosition = Vector2.zero;

            var slidingArea = new GameObject("Sliding Area"); slidingArea.transform.SetParent(sbGO.transform, false);
            var saRT = slidingArea.AddComponent<RectTransform>();
            saRT.anchorMin = Vector2.zero; saRT.anchorMax = Vector2.one;
            saRT.sizeDelta = Vector2.zero;

            var handle = MakeRect(slidingArea.transform, "Handle", new Color(0.45f, 0.45f, 0.45f, 1f));
            var hRT = handle.GetComponent<RectTransform>();
            hRT.sizeDelta = Vector2.zero;

            var sb = sbGO.AddComponent<Scrollbar>();
            sb.direction = Scrollbar.Direction.BottomToTop;
            sb.handleRect = hRT;
            sb.targetGraphic = handle.GetComponent<Image>();

            sr.verticalScrollbar = sb;
            sr.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHideAndExpandViewport;

            return sv;
        }

        private void BuildTabsToolbar(Transform parent)
        {
            var row = CreateRow(parent, 28);

            // Tab 1: Download from OSM
            var tab1 = MakeRect(row.transform, "TabDownload", COL_TAB_ACTIVE);
            var le1 = tab1.AddComponent<LayoutElement>();
            le1.flexibleWidth = 1;
            _tabDownloadBg = tab1.GetComponent<Image>();
            var btn1 = tab1.AddComponent<Button>();
            btn1.onClick.AddListener(() => SwitchTab(Tab.Download));
            MakeLabel(tab1.transform, "📡  Download from OSM", 11, Color.white, TextAnchor.MiddleCenter);

            // Tab 2: Load .osm File
            var tab2 = MakeRect(row.transform, "TabFile", COL_TAB_INACTIVE);
            var le2 = tab2.AddComponent<LayoutElement>();
            le2.flexibleWidth = 1;
            _tabFileBg = tab2.GetComponent<Image>();
            var btn2 = tab2.AddComponent<Button>();
            btn2.onClick.AddListener(() => SwitchTab(Tab.File));
            MakeLabel(tab2.transform, "📁  Load .osm File", 11, COL_TEXT_MAIN, TextAnchor.MiddleCenter);
        }

        private void SwitchTab(Tab tab)
        {
            _activeTab = tab;
            if (_tabDownloadBg != null) _tabDownloadBg.color = (_activeTab == Tab.Download) ? COL_TAB_ACTIVE : COL_TAB_INACTIVE;
            if (_tabFileBg != null)     _tabFileBg.color     = (_activeTab == Tab.File)     ? COL_TAB_ACTIVE : COL_TAB_INACTIVE;

            if (_downloadTabContent != null) _downloadTabContent.SetActive(_activeTab == Tab.Download);
            if (_fileTabContent != null)     _fileTabContent.SetActive(_activeTab == Tab.File);

            var cRT = _window.transform.Find("ScrollView/Viewport/Content") as RectTransform;
            if (cRT != null)
            {
                Canvas.ForceUpdateCanvases();
                LayoutRebuilder.ForceRebuildLayoutImmediate(cRT);
            }
        }

        // ── Tab 1: Download from OSM ─────────────────────────────────────────

        private void BuildDownloadTab(Transform parent)
        {
            // Info HelpBox
            BuildHelpBox(parent,
                "Fetch map data directly from OpenStreetMap via the Overpass API.\nChoose a center point + radius, or specify an exact bounding box.",
                48);

            // Input Mode Dropdown (Center / BoundingBox)
            var modeRow = CreateRow(parent, 22);
            MakeLabel(modeRow.transform, "Input Mode", 11, COL_TEXT_MAIN, TextAnchor.MiddleLeft, 140);
            CreateDropdown(modeRow.transform, new[] { "Center", "BoundingBox" }, 0, val =>
            {
                _inputMode = (val == 0) ? InputMode.Center : InputMode.BoundingBox;
                UpdateBBoxPreview();
            });

            // Center Latitude
            _centerLatInput = CreateInputFieldRow(parent, "Center Latitude", _centerLat.ToString("F4"), val =>
            {
                if (double.TryParse(val, out double d)) { _centerLat = d; UpdateBBoxPreview(); }
            });

            // Center Longitude
            _centerLonInput = CreateInputFieldRow(parent, "Center Longitude", _centerLon.ToString("F4"), val =>
            {
                if (double.TryParse(val, out double d)) { _centerLon = d; UpdateBBoxPreview(); }
            });

            // Radius Slider
            CreateSliderRow(parent, "Radius (m)", 100f, 5000f, _radiusMeters, "F0", val =>
            {
                _radiusMeters = val;
                UpdateBBoxPreview();
            });

            // BBox Preview Label
            var bboxRow = CreateRow(parent, 18);
            MakeLabel(bboxRow.transform, "→ BBox", 10, COL_TEXT_MUTED, TextAnchor.MiddleLeft, 70);
            _bboxPreviewText = MakeLabel(bboxRow.transform, "", 10, COL_TEXT_MUTED, TextAnchor.MiddleLeft);
            var bbLE = _bboxPreviewText.gameObject.AddComponent<LayoutElement>();
            bbLE.flexibleWidth = 1;

            // Status Box
            _downloadStatusBox = BuildHelpBox(parent, "Ready", 36);
            _downloadStatusText = _downloadStatusBox.GetComponentInChildren<Text>();
            _downloadStatusBox.SetActive(false);

            // Download & Generate Button
            var btnGO = MakeRect(parent, "BtnDownloadGenerate", COL_BTN_NORMAL);
            var bLE = btnGO.AddComponent<LayoutElement>(); bLE.preferredHeight = 36;
            _btnDownloadGenerate = btnGO.AddComponent<Button>();
            _btnDownloadGenerate.targetGraphic = btnGO.GetComponent<Image>();
            SetupButtonColors(_btnDownloadGenerate);
            _btnDownloadGenerate.onClick.AddListener(OnDownloadAndGenerateClicked);
            MakeLabel(btnGO.transform, "⬇  Download & Generate", 12, Color.white, TextAnchor.MiddleCenter);

            // Tip Label
            var tip = MakeLabel(parent, "💡 Tip: Keep the area small (< 1 km²) to stay within Overpass limits.", 10, COL_TEXT_WARN, TextAnchor.MiddleLeft);
            var tLE = tip.gameObject.AddComponent<LayoutElement>();
            tLE.preferredHeight = 18;

            // Quick Presets
            var pLbl = MakeLabel(parent, "Quick Presets", 11, Color.white, TextAnchor.MiddleLeft);
            pLbl.fontStyle = FontStyle.Bold;
            var plLE = pLbl.gameObject.AddComponent<LayoutElement>();
            plLE.preferredHeight = 20;

            var presetRow = CreateRow(parent, 24);
            CreatePresetButton(presetRow.transform, "Hanoi Center", 21.0285, 105.8542);
            CreatePresetButton(presetRow.transform, "Bách Khoa HN", 21.0048, 105.8455);
            CreatePresetButton(presetRow.transform, "Ho Chi Minh", 10.7769, 106.7009);
            CreatePresetButton(presetRow.transform, "Da Nang", 16.0544, 108.2022);
        }

        private void CreatePresetButton(Transform parent, string label, double lat, double lon)
        {
            var btnGO = MakeRect(parent, label, COL_BTN_NORMAL);
            var le = btnGO.AddComponent<LayoutElement>();
            le.flexibleWidth = 1;
            var b = btnGO.AddComponent<Button>();
            b.targetGraphic = btnGO.GetComponent<Image>();
            SetupButtonColors(b);
            b.onClick.AddListener(() =>
            {
                _centerLat = lat;
                _centerLon = lon;
                _inputMode = InputMode.Center;
                if (_centerLatInput != null) _centerLatInput.text = lat.ToString("F4");
                if (_centerLonInput != null) _centerLonInput.text = lon.ToString("F4");
                UpdateBBoxPreview();
            });
            MakeLabel(btnGO.transform, label, 10, COL_TEXT_MAIN, TextAnchor.MiddleCenter);
        }

        private void UpdateBBoxPreview()
        {
            var (mn, mw, mx, me) = OSMDownloader.BBoxFromCenter(_centerLat, _centerLon, _radiusMeters);
            if (_bboxPreviewText != null)
                _bboxPreviewText.text = $"{mn:F5},{mw:F5}  →  {mx:F5},{me:F5}";
        }

        // ── Tab 2: Load .osm File ─────────────────────────────────────────────

        private void BuildFileTab(Transform parent)
        {
            // Info HelpBox
            BuildHelpBox(parent,
                "1. Export a .osm file from openstreetmap.org\n" +
                "2. Place it anywhere on disk\n" +
                "3. Select it below and click Generate",
                50);

            // File Path Row: TextField + [ Browse ] button
            var row = CreateRow(parent, 24);
            MakeLabel(row.transform, "File Path", 11, COL_TEXT_MAIN, TextAnchor.MiddleLeft, 75);

            _filePathInput = CreateInputField(row.transform, _osmFilePath, val => _osmFilePath = val);

            var browseBtn = MakeRect(row.transform, "BrowseBtn", COL_BTN_NORMAL);
            var bbLE = browseBtn.AddComponent<LayoutElement>(); bbLE.preferredWidth = 70;
            var b = browseBtn.AddComponent<Button>();
            b.targetGraphic = browseBtn.GetComponent<Image>();
            SetupButtonColors(b);
            b.onClick.AddListener(OnBrowseFileClicked);
            MakeLabel(browseBtn.transform, "Browse", 11, Color.white, TextAnchor.MiddleCenter);

            // Action Button: [ Generate ]
            var genBtnGO = MakeRect(parent, "BtnGenerateFile", COL_BTN_NORMAL);
            var gLE = genBtnGO.AddComponent<LayoutElement>(); gLE.preferredHeight = 36;
            _btnFileGenerate = genBtnGO.AddComponent<Button>();
            _btnFileGenerate.targetGraphic = genBtnGO.GetComponent<Image>();
            SetupButtonColors(_btnFileGenerate);
            _btnFileGenerate.onClick.AddListener(OnGenerateFromFileClicked);
            MakeLabel(genBtnGO.transform, "Generate", 12, Color.white, TextAnchor.MiddleCenter);
        }

        private void OnBrowseFileClicked()
        {
            string p = WindowsDialogUtils.OpenOsmFileDialog(Path.GetDirectoryName(_osmFilePath));
            if (!string.IsNullOrEmpty(p))
            {
                _osmFilePath = p;
                if (_filePathInput != null) _filePathInput.text = p;
            }
        }

        // ── Shared Settings ───────────────────────────────────────────────────

        private void BuildSharedSettings(Transform parent)
        {
            // Section: Generation Settings
            var gLbl = MakeLabel(parent, "Generation Settings", 12, Color.white, TextAnchor.MiddleLeft);
            gLbl.fontStyle = FontStyle.Bold;
            var glLE = gLbl.gameObject.AddComponent<LayoutElement>();
            glLE.preferredHeight = 22;

            CreateSliderRow(parent, "Scale", 0.1f, 5.0f, _settings.scale, "F1", v => _settings.scale = v);
            CreateSliderRow(parent, "Road Width Multiplier", 0.5f, 3.0f, _settings.roadWidthMultiplier, "F3", v => _settings.roadWidthMultiplier = v);

            // Toggles
            CreateToggleRow(parent, "Generate Roads", _settings.generateRoads, v => _settings.generateRoads = v);
            CreateToggleRow(parent, "Generate Buildings", _settings.generateBuildings, v => _settings.generateBuildings = v);
            CreateToggleRow(parent, "Generate Water", _settings.generateWater, v => _settings.generateWater = v);
            CreateToggleRow(parent, "Generate Decorations", _settings.generateDecorations, v => _settings.generateDecorations = v);
            CreateToggleRow(parent, "Generate Waypoints", _settings.generateWaypoints, v => _settings.generateWaypoints = v);
            CreateToggleRow(parent, "Generate Labels", _settings.generateLabels, v => _settings.generateLabels = v);
            CreateToggleRow(parent, "Generate Ground Plane", _settings.generateGround, v => _settings.generateGround = v);

            // MS Building Footprints
            CreateToggleRow(parent, "🏘 MS Building Footprints", _settings.useMSBuildings, v => _settings.useMSBuildings = v);
            BuildHelpBox(parent,
                "Bổ sung nhà nhỏ từ Microsoft AI Building Footprints.\nDữ liệu vệ tinh AI phủ toàn bộ VN, bao gồm nhà dân/nhà ống.",
                38);

            // Building Settings
            var bLbl = MakeLabel(parent, "Building Settings", 12, Color.white, TextAnchor.MiddleLeft);
            bLbl.fontStyle = FontStyle.Bold;
            var blLE = bLbl.gameObject.AddComponent<LayoutElement>();
            blLE.preferredHeight = 22;

            CreateSliderRow(parent, "Min Height (m)", 3f, 15f, _settings.buildingMinHeight, "F0", v => _settings.buildingMinHeight = v);
            CreateSliderRow(parent, "Max Height (m)", 6f, 100f, _settings.buildingMaxHeight, "F0", v => _settings.buildingMaxHeight = v);
            CreateToggleRow(parent, "🧱 Textured Buildings", _settings.useBuildingTextures, v => _settings.useBuildingTextures = v);
            BuildHelpBox(parent,
                "Walls/roofs textured per building type (tube house / modern / school / mall). Road keeps lane-marking colors.",
                36);

            // Traffic Settings
            var tLbl = MakeLabel(parent, "Traffic Settings", 12, Color.white, TextAnchor.MiddleLeft);
            tLbl.fontStyle = FontStyle.Bold;
            var tlLE = tLbl.gameObject.AddComponent<LayoutElement>();
            tlLE.preferredHeight = 22;

            BuildHelpBox(parent,
                "🚗 Vehicles spawn at runtime (Press Play). Use MapCameraController for smooth navigation.",
                36);

            CreateSliderRow(parent, "🚗  Cars", 0, 50, _settings.carCount, "F0", v => _settings.carCount = Mathf.RoundToInt(v));
            CreateSliderRow(parent, "🚴  Motorbikes", 0, 80, _settings.motoCount, "F0", v => _settings.motoCount = Mathf.RoundToInt(v));
            CreateSliderRow(parent, "🚌  Buses", 0, 10, _settings.busCount, "F0", v => _settings.busCount = Mathf.RoundToInt(v));
            CreateSliderRow(parent, "Speed ×", 0.1f, 5.0f, _settings.trafficSpeedScale, "F1", v => _settings.trafficSpeedScale = v);

            CreateToggleRow(parent, "🚦 SUMO Native Simulation", _settings.useSumoNative, v => _settings.useSumoNative = v);
            BuildHelpBox(parent,
                "Krauss car-following + LC2013 lane-changing.\nMạng lưới SUMO được tự động tạo từ dữ liệu OSM API.",
                38);
        }

        private void BuildActionButtons(Transform parent)
        {
            var clearBtnGO = MakeRect(parent, "BtnClear", COL_BTN_NORMAL);
            var cLE = clearBtnGO.AddComponent<LayoutElement>(); cLE.preferredHeight = 32;
            var cb = clearBtnGO.AddComponent<Button>();
            cb.targetGraphic = clearBtnGO.GetComponent<Image>();
            SetupButtonColors(cb);
            cb.onClick.AddListener(OnClearClicked);
            MakeLabel(clearBtnGO.transform, "Clear Generated Objects", 11, COL_TEXT_MAIN, TextAnchor.MiddleCenter);
        }

        // ══════════════════════════════════════════════════════════════════
        // ACTIONS & HANDLERS
        // ══════════════════════════════════════════════════════════════════

        private async void OnDownloadAndGenerateClicked()
        {
            if (_isDownloading) return;
            _isDownloading = true;
            SetStatus("Downloading from OSM Overpass API...");

            await Importer.DownloadAndGenerateAsync(
                _centerLat, _centerLon, _radiusMeters,
                _inputMode == InputMode.Center, _minLat, _minLon, _maxLat, _maxLon,
                _settings.useMSBuildings, _settings,
                status => SetStatus(status),
                success =>
                {
                    _isDownloading = false;
                    if (success)
                    {
                        SetStatus("✔ Hoàn thành! Chuyển vào game screen...");
                        Invoke(nameof(HideWindowOnSuccess), 0.5f);
                    }
                    else
                    {
                        SetStatus("✖ Lỗi trong quá trình tạo map!");
                    }
                });
        }

        private async void OnGenerateFromFileClicked()
        {
            if (_isDownloading) return;
            if (string.IsNullOrEmpty(_osmFilePath) || !File.Exists(_osmFilePath))
            {
                SetStatus($"File không tồn tại: {_osmFilePath}");
                return;
            }

            _isDownloading = true;
            SetStatus("Loading from file...");

            await Importer.GenerateFromFileAsync(
                _osmFilePath, _settings.useMSBuildings, _settings,
                status => SetStatus(status),
                success =>
                {
                    _isDownloading = false;
                    if (success)
                    {
                        SetStatus("✔ Hoàn thành! Chuyển vào game screen...");
                        Invoke(nameof(HideWindowOnSuccess), 0.5f);
                    }
                    else
                    {
                        SetStatus("✖ Lỗi trong quá trình tạo map!");
                    }
                });
        }

        private void OnClearClicked()
        {
            Importer.ClearCurrentMap();
            SetStatus("Cleared generated objects.");
        }

        private void HideWindowOnSuccess()
        {
            _window.SetActive(false);
            _backdrop.SetActive(false);
        }

        private void SetStatus(string msg)
        {
            _downloadStatus = msg;
            if (_downloadStatusText != null)
            {
                _downloadStatusText.text = msg;
                if (_downloadStatusBox != null) _downloadStatusBox.SetActive(true);
            }
        }

        // ══════════════════════════════════════════════════════════════════
        // UI HELPERS (Unity Editor Styling)
        // ══════════════════════════════════════════════════════════════════

        private static GameObject MakeRect(Transform parent, string name, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<RectTransform>();
            var img = go.AddComponent<Image>();
            img.color = color;
            return go;
        }

        private static Font _cachedFont;
        private static Font GetDefaultFont()
        {
            if (_cachedFont != null) return _cachedFont;
            _cachedFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")
                       ?? Resources.GetBuiltinResource<Font>("Arial.ttf")
                       ?? Font.CreateDynamicFontFromOSFont(new[] { "Segoe UI", "Arial", "Tahoma" }, 12);
            return _cachedFont;
        }

        private static Text MakeLabel(Transform parent, string text, int size, Color color, TextAnchor anchor, float width = -1)
        {
            var go = new GameObject("Lbl");
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            if (width > 0)
            {
                var le = go.AddComponent<LayoutElement>();
                le.preferredWidth = width;
                le.minWidth = width;
                le.flexibleWidth = 0;
            }
            var t = go.AddComponent<Text>();
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = anchor;
            t.font = GetDefaultFont();
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        private static GameObject CreateRow(Transform parent, float height)
        {
            var row = new GameObject("Row");
            row.transform.SetParent(parent, false);
            row.AddComponent<RectTransform>();
            var le = row.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;

            var hlg = row.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 6;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;

            return row;
        }

        private static GameObject BuildHelpBox(Transform parent, string message, float height)
        {
            var box = MakeRect(parent, "HelpBox", COL_HELPBOX_BG);
            var le = box.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;

            var hlg = box.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(8, 8, 4, 4);
            hlg.spacing = 8;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandHeight = true;
            hlg.childForceExpandWidth = false;

            MakeLabel(box.transform, "ℹ", 13, COL_TEXT_MUTED, TextAnchor.MiddleCenter, 18);
            var txt = MakeLabel(box.transform, message, 10, COL_TEXT_MAIN, TextAnchor.MiddleLeft);
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Truncate;
            var txtLE = txt.gameObject.AddComponent<LayoutElement>();
            txtLE.flexibleWidth = 1;

            return box;
        }

        private static void CreateSliderRow(Transform parent, string label, float min, float max, float initVal, string format, Action<float> onChanged)
        {
            var row = CreateRow(parent, 22);
            MakeLabel(row.transform, label, 11, COL_TEXT_MAIN, TextAnchor.MiddleLeft, 140);

            var sliderGO = MakeRect(row.transform, "Slider", COL_INPUT_BG);
            var sLE = sliderGO.AddComponent<LayoutElement>();
            sLE.flexibleWidth = 1;

            var slider = sliderGO.AddComponent<Slider>();
            slider.minValue = min;
            slider.maxValue = max;

            var fillArea = new GameObject("Fill Area"); fillArea.transform.SetParent(sliderGO.transform, false);
            var faRT = fillArea.AddComponent<RectTransform>();
            faRT.anchorMin = Vector2.zero; faRT.anchorMax = Vector2.one;
            faRT.offsetMin = new Vector2(4, 3); faRT.offsetMax = new Vector2(-4, -3);

            var fill = MakeRect(fillArea.transform, "Fill", COL_TAB_ACTIVE);
            var fRT = fill.GetComponent<RectTransform>();
            fRT.anchorMin = new Vector2(0, 0); fRT.anchorMax = new Vector2(0, 1);
            fRT.pivot = new Vector2(0, 0.5f);
            fRT.offsetMin = Vector2.zero; fRT.offsetMax = Vector2.zero;
            slider.fillRect = fRT;

            var handleArea = new GameObject("Handle Slide Area"); handleArea.transform.SetParent(sliderGO.transform, false);
            var haRT = handleArea.AddComponent<RectTransform>();
            haRT.anchorMin = Vector2.zero; haRT.anchorMax = Vector2.one;
            haRT.offsetMin = new Vector2(4, 0); haRT.offsetMax = new Vector2(-4, 0);

            var handle = MakeRect(handleArea.transform, "Handle", new Color(0.7f, 0.7f, 0.7f, 1f));
            var hRT = handle.GetComponent<RectTransform>();
            hRT.sizeDelta = new Vector2(10, 16);
            slider.handleRect = hRT;
            slider.targetGraphic = handle.GetComponent<Image>();

            slider.value = initVal;

            var valLbl = MakeLabel(row.transform, initVal.ToString(format), 10, COL_TEXT_MUTED, TextAnchor.MiddleRight, 45);

            slider.onValueChanged.AddListener(v =>
            {
                valLbl.text = v.ToString(format);
                onChanged?.Invoke(v);
            });
        }

        private static void CreateToggleRow(Transform parent, string label, bool initVal, Action<bool> onChanged)
        {
            var row = CreateRow(parent, 20);
            var togGO = new GameObject("Toggle");
            togGO.transform.SetParent(row.transform, false);
            togGO.AddComponent<RectTransform>();
            var le = togGO.AddComponent<LayoutElement>();
            le.preferredHeight = 20;
            le.preferredWidth = 20;
            le.flexibleWidth = 0;

            var checkBg = MakeRect(togGO.transform, "CheckBg", COL_INPUT_BG);
            var cbRT = checkBg.GetComponent<RectTransform>();
            cbRT.anchorMin = cbRT.anchorMax = new Vector2(0.5f, 0.5f);
            cbRT.sizeDelta = new Vector2(14, 14);

            var checkMark = MakeLabel(checkBg.transform, "✓", 11, COL_CHECK_TICK, TextAnchor.MiddleCenter);
            checkMark.gameObject.SetActive(initVal);

            var tog = togGO.AddComponent<Toggle>();
            tog.isOn = initVal;
            tog.graphic = checkMark;
            tog.targetGraphic = checkBg.GetComponent<Image>();

            var lbl = MakeLabel(row.transform, label, 11, COL_TEXT_MAIN, TextAnchor.MiddleLeft);
            var lblLE = lbl.gameObject.AddComponent<LayoutElement>();
            lblLE.flexibleWidth = 1;

            tog.onValueChanged.AddListener(v =>
            {
                checkMark.gameObject.SetActive(v);
                onChanged?.Invoke(v);
            });
        }

        private static InputField CreateInputFieldRow(Transform parent, string label, string initVal, Action<string> onChanged)
        {
            var row = CreateRow(parent, 22);
            MakeLabel(row.transform, label, 11, COL_TEXT_MAIN, TextAnchor.MiddleLeft, 140);
            return CreateInputField(row.transform, initVal, onChanged);
        }

        private static InputField CreateInputField(Transform parent, string initVal, Action<string> onChanged)
        {
            var go = MakeRect(parent, "InputField", COL_INPUT_BG);
            var le = go.AddComponent<LayoutElement>();
            le.flexibleWidth = 1;

            var inf = go.AddComponent<InputField>();
            inf.targetGraphic = go.GetComponent<Image>();
            inf.selectionColor = new Color(0.23f, 0.35f, 0.48f, 0.65f);
            inf.caretColor = Color.white;
            inf.caretWidth = 2;

            var textGO = new GameObject("Text"); textGO.transform.SetParent(go.transform, false);
            var tRT = textGO.AddComponent<RectTransform>();
            tRT.anchorMin = Vector2.zero; tRT.anchorMax = Vector2.one;
            tRT.offsetMin = new Vector2(6, 0); tRT.offsetMax = new Vector2(-6, 0);
            var t = textGO.AddComponent<Text>();
            t.text = initVal;
            t.fontSize = 11;
            t.color = COL_TEXT_MAIN;
            t.alignment = TextAnchor.MiddleLeft;
            t.font = GetDefaultFont();
            t.supportRichText = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Truncate;

            inf.textComponent = t;
            inf.text = initVal;
            inf.lineType = InputField.LineType.SingleLine;
            inf.onValueChanged.AddListener(v => onChanged?.Invoke(v));
            return inf;
        }

        private static Dropdown CreateDropdown(Transform parent, string[] options, int defaultIdx, Action<int> onChanged)
        {
            var ddGO = MakeRect(parent, "Dropdown", COL_INPUT_BG);
            var ddLE = ddGO.AddComponent<LayoutElement>();
            ddLE.flexibleWidth = 1;

            var dd = ddGO.AddComponent<Dropdown>();
            dd.targetGraphic = ddGO.GetComponent<Image>();

            var capGO = new GameObject("CaptionText"); capGO.transform.SetParent(ddGO.transform, false);
            var capRT = capGO.AddComponent<RectTransform>();
            capRT.anchorMin = Vector2.zero; capRT.anchorMax = Vector2.one;
            capRT.offsetMin = new Vector2(8, 0); capRT.offsetMax = new Vector2(-20, 0);
            var capTxt = capGO.AddComponent<Text>();
            capTxt.fontSize = 11;
            capTxt.color = COL_TEXT_MAIN;
            capTxt.alignment = TextAnchor.MiddleLeft;
            capTxt.font = GetDefaultFont();
            dd.captionText = capTxt;

            var arr = MakeLabel(ddGO.transform, "▾", 10, COL_TEXT_MUTED, TextAnchor.MiddleCenter);
            var aRT = arr.GetComponent<RectTransform>();
            aRT.anchorMin = aRT.anchorMax = new Vector2(1, 0.5f);
            aRT.pivot = new Vector2(1, 0.5f);
            aRT.sizeDelta = new Vector2(18, 18);
            aRT.anchoredPosition = new Vector2(-4, 0);

            // Dropdown list popup template
            var tmpl = MakeRect(ddGO.transform, "Template", COL_WINDOW_BG);
            tmpl.SetActive(false);
            var tmplRT = tmpl.GetComponent<RectTransform>();
            tmplRT.anchorMin = new Vector2(0, 0); tmplRT.anchorMax = new Vector2(1, 0);
            tmplRT.pivot = new Vector2(0.5f, 1);
            tmplRT.sizeDelta = new Vector2(0, 100);

            var sr = tmpl.AddComponent<ScrollRect>();
            sr.horizontal = false;

            var vp = new GameObject("Viewport"); vp.transform.SetParent(tmpl.transform, false);
            var vpRT = vp.AddComponent<RectTransform>();
            vpRT.anchorMin = Vector2.zero; vpRT.anchorMax = Vector2.one;
            vpRT.offsetMin = vpRT.offsetMax = Vector2.zero;
            vp.AddComponent<RectMask2D>();
            sr.viewport = vpRT;

            var content = new GameObject("Content"); content.transform.SetParent(vp.transform, false);
            var cRT = content.AddComponent<RectTransform>();
            cRT.anchorMin = new Vector2(0, 1); cRT.anchorMax = new Vector2(1, 1);
            cRT.pivot = new Vector2(0.5f, 1);
            cRT.sizeDelta = new Vector2(0, 24);
            sr.content = cRT;

            var item = MakeRect(content.transform, "Item", COL_INPUT_BG);
            var itemRT = item.GetComponent<RectTransform>();
            itemRT.sizeDelta = new Vector2(0, 24);
            var tog = item.AddComponent<Toggle>();
            tog.targetGraphic = item.GetComponent<Image>();

            var itemTxtGO = new GameObject("Item Text"); itemTxtGO.transform.SetParent(item.transform, false);
            var itRT = itemTxtGO.AddComponent<RectTransform>();
            itRT.anchorMin = Vector2.zero; itRT.anchorMax = Vector2.one;
            itRT.offsetMin = new Vector2(8, 0); itRT.offsetMax = new Vector2(-8, 0);
            var itemTxt = itemTxtGO.AddComponent<Text>();
            itemTxt.fontSize = 11;
            itemTxt.color = COL_TEXT_MAIN;
            itemTxt.alignment = TextAnchor.MiddleLeft;
            itemTxt.font = GetDefaultFont();

            dd.template = tmplRT;
            dd.itemText = itemTxt;

            var opts = new List<string>(options);
            dd.ClearOptions();
            dd.AddOptions(opts);
            dd.value = defaultIdx;
            dd.onValueChanged.AddListener(i => onChanged?.Invoke(i));
            return dd;
        }

        private static void SetupButtonColors(Button btn)
        {
            var bc = btn.colors;
            bc.normalColor = COL_BTN_NORMAL;
            bc.highlightedColor = COL_BTN_HOVER;
            bc.pressedColor = COL_BTN_PRESS;
            btn.colors = bc;
        }
    }
}
