using System.Collections.Generic;
using UnityEngine;
using OSMImporter.Data;
using Codice.CM.Common.Tree;
using OSMImporter.Geo;

namespace OSMImporter.Generators
{
    public class TreeGenerator
    {
        /// <summary>
        /// Duyệt qua danh sách các Node, nếu là cây thì đặt Prefab vào vị trí WorldPosition
        /// </summary>
        public static void Generate(OSMMapData mapData, Transform parent, GameObject[] treesPrefab, float scale, 
        double globalOriginLat = 181f, double globalOriginLon = 181f, bool globalOriginOverride = false)
        {
            if (treesPrefab == null || treesPrefab.Length == 0)
            {
                Debug.LogWarning("TreeGenerator: Tree Prefab is null. Skipping tree generation.");
                return;
            }
            double originLat, originLon;
            if (globalOriginOverride)
            {
                originLat = globalOriginLat;
                originLon = globalOriginLon;
            }
            else
            {
                originLat = mapData.Bounds.CenterLat;
                originLon = mapData.Bounds.CenterLon;
            }

            
            List<OSMNode> treeNodes = mapData.GetTrees();
            int count = 0;
            foreach (var node in treeNodes)
            {
                // Chỉ tạo cây nếu Node đó được đánh dấu là IsTree
                if (node.IsTree)
                {
                    Vector3 pos = MercatorProjection.LatLonToUnityCorrected(
                        node.Latitude, 
                        node.Longitude, 
                        originLat, 
                        originLon, 
                        scale
                    );

                    // Tạo thực thể cây từ Prefab
                    GameObject tree = Object.Instantiate(treesPrefab[Random.Range(0, treesPrefab.Length)], parent);
                    
                    // Đặt tên theo ID để dễ quản lý trong Hierarchy
                    tree.name = $"Tree_{node.Id}";

                    // Gán vị trí dựa trên WorldPosition đã được tính toán từ tọa độ Lat/Lon
                    tree.transform.position = pos;

                    // Thêm một chút ngẫu nhiên về xoay và tỉ lệ để rừng cây trông tự nhiên hơn
                    RandomizeTree(tree.transform, scale);

                    count++;
                }
            }

            Debug.Log($"[TreeGenerator] Successfully spawned {count} trees.");
        }

        /// <summary>
        /// Giúp các cây không bị giống hệt nhau chán ngắt
        /// </summary>
        private static void RandomizeTree(Transform t, float scale)
        {
            // Xoay ngẫu nhiên quanh trục Y (0 - 360 độ)
            t.rotation = Quaternion.Euler(0, Random.Range(0f, 360f), 0);

            // Tỉ lệ ngẫu nhiên nhẹ (khoảng 80% đến 120% so với scale gốc)
            float randomScale = Random.Range(2f, 3f) * scale;
            t.localScale = new Vector3(randomScale, randomScale, randomScale);
        }
    }
}