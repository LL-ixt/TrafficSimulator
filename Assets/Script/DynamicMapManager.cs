using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using OSMImporter.Traffic;
using OSMImporter.Runtime;
/// <summary>
/// Runtime manager for dynamic tile generation around the vehicle.
/// Delegates actual tile generation to RuntimeTileManager (singleton).
/// </summary>
public class DynamicMapManager : MonoBehaviour
{
    [Header("References")]
    public Transform vehicleTarget;

    [Header("Tile Settings")]
    public float tileSize = 200f;

    // Runtime state
    private string _currentTileKey = "0_0";
    private bool _isGenerating = false;
    private RuntimeTileManager _tileManager;

    private void Start()
    {
        if (vehicleTarget == null)
            vehicleTarget = FindFirstObjectByType<VehicleAgent>()?.transform;

        // Get singleton instance
        _tileManager = RuntimeTileManager.Instance;

        if (_tileManager == null)
            Debug.LogError("[DynamicMapManager] Failed to get RuntimeTileManager instance!");
    }

    private void Update()
    {
        if (vehicleTarget == null || _isGenerating) return;

        // Tính Tile hiện tại của xe
        int x = Mathf.FloorToInt(vehicleTarget.position.x / tileSize);
        int z = Mathf.FloorToInt(vehicleTarget.position.z / tileSize);
        string newKey = $"{x}_{z}";

        // Nếu xe vào tile mới
        if (newKey != _currentTileKey)
        {
            Debug.Log($"[DynamicMapManager] Vehicle moved to new tile: {newKey}, old tile: {_currentTileKey}");
            _currentTileKey = newKey;
            _ = UpdateTileGridAsync(x, z);
        }
    }

    
    private async Task UpdateTileGridAsync(int centerX, int centerZ)
    {
        _isGenerating = true;
        SetVehicleAgentEnabled(false);

        try 
        {
            // 1. Xác định tập hợp 3x3 tile cần phải có
            HashSet<string> requiredTiles = new HashSet<string>();
            List<Task<bool>> generateTasks = new List<Task<bool>>();

            for (int x = -1; x <= 1; x++)
            {
                for (int z = -1; z <= 1; z++)
                {
                    int tileX = centerX + x;
                    int tileZ = centerZ + z;
                    string tileId = $"{tileX}_{tileZ}";
                    requiredTiles.Add(tileId);

                    // Chỉ sinh nếu thực sự chưa có trong State của Manager
                    if (!_tileManager.GeneratedTileIds.Contains(tileId))
                    {
                        generateTasks.Add(_tileManager.GenerateTileFromBBoxAsync(tileId, tileX, tileZ));
                    }
                }
            }

            // 2. Chờ sinh các tile mới xong
            if (generateTasks.Count > 0)
            {
                await Task.WhenAll(generateTasks);
            }

            // 3. Xóa các tile cũ KHÔNG nằm trong danh sách requiredTiles (3x3 mới)
            // Tạo một list tạm để tránh lỗi "collection modified" khi đang duyệt HashSet
            List<string> toRemove = new List<string>();
            foreach (var existingId in _tileManager.GeneratedTileIds)
            {
                if (!requiredTiles.Contains(existingId))
                {
                    toRemove.Add(existingId);
                }
            }

            foreach (var idToRemove in toRemove)
            {
                // Xóa object trong Scene
                GameObject tileObj = GameObject.Find($"Tile_{idToRemove}");
                if (tileObj != null) Destroy(tileObj);

                // XÓA KHỎI STATE - Quan trọng nhất
                _tileManager.GeneratedTileIds.Remove(idToRemove);
                Debug.Log($"[DynamicMapManager] Cleanup: Removed out-of-range tile {idToRemove}");
            }
        }
        finally 
        {
            SetVehicleAgentEnabled(true);
            _isGenerating = false;
        }
    }

    private void SetVehicleAgentEnabled(bool enabled)
    {
        if (vehicleTarget == null) return;

        var agent = vehicleTarget.GetComponent<FollowRoute>();
        if (agent != null) agent.enabled = enabled;

        var rb = vehicleTarget.GetComponent<Rigidbody>();
        if (rb != null) rb.isKinematic = !enabled;
    }
}
