using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using System.Threading.Tasks;
using OSMImporter.Traffic;

public class MapManager : MonoBehaviour 
{
    [Header("Dynamic Map Manager Reference")]
    public DynamicMapManager dynamicMapManager;

    [Header("UI Reference")]
    private bool _showLoadingUI = false;
    private string _loadingStatus = "";

    private void Start()
    {
        // Tìm hoặc tạo DynamicMapManager
        if (dynamicMapManager == null)
        {
            dynamicMapManager = FindFirstObjectByType<DynamicMapManager>();
        }

        if (dynamicMapManager == null)
        {
            Debug.LogWarning("[MapManager] DynamicMapManager not found! Dynamic tile generation will not work.");
        }
    }

    private void Update()
    {
        // DynamicMapManager xử lý logic sinh tile động
        // MapManager chỉ làm vai trò quản lý UI
    }

    // private async Task SpawnTileAsync(int tx, int tz, string key)
    // {
    //     // TODO: Implement tile spawning if needed
    // }

    // Hàm phụ trợ tính BBox (được dùng bởi DynamicMapManager)
    private (double minLat, double minLon, double maxLat, double maxLon) GetTileBBox(int tx, int tz)
    {
        return OSMImporter.Editor.OSMDownloader.BBoxFromCenter(0, 0, 500); 
    }

    private void OnGUI()
    {
        if (!_showLoadingUI) return;

        // Cấu hình Style
        GUIStyle labelStyle = new GUIStyle();
        labelStyle.fontSize = 18;
        labelStyle.fontStyle = FontStyle.Bold;
        labelStyle.alignment = TextAnchor.MiddleLeft;
        labelStyle.normal.textColor = Color.white;
        labelStyle.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        // Vẽ Nền nhỏ ở góc trên bên trái
        Texture2D whiteTex = Texture2D.whiteTexture;
        GUI.color = new Color(0.06f, 0.07f, 0.10f, 0.8f);
        Rect panelRect = new Rect(10, 10, 300, 60); 
        GUI.DrawTexture(panelRect, whiteTex);

        // Vẽ Vạch trang trí
        GUI.color = new Color(0.10f, 0.55f, 0.90f, 1.0f);
        GUI.DrawTexture(new Rect(20, 55, 200, 3), whiteTex);

        // Vẽ Chữ thông báo
        GUI.color = Color.white;
        Rect labelRect = new Rect(25, 10, 280, 50);
        GUI.Label(labelRect, "📡 " + _loadingStatus, labelStyle);
    }
}