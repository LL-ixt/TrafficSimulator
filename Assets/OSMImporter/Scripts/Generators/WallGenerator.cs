using System.Collections.Generic;
using UnityEngine;
using OSMImporter.Data;
using OSMImporter.Geo;

namespace OSMImporter.Generators
{
    public static class WallGenerator
    {
        public static GameObject GenerateWall(OSMWay way, OSMMapData mapData, double originLat, double originLon, GameObject columnPrefab, Material wallMat, float wallHeight = 3f, float wallThickness = 0.2f)
        {
            if (way == null || way.NodeRefs.Count < 2) return null;

            GameObject wallParent = new GameObject($"Wall_{way.Id}");
            
            List<Vector3> footprint = new List<Vector3>();
            List<OSMNode> nodes = new List<OSMNode>();

            int nodeCount = way.NodeRefs.Count;
            for (int i = 0; i < nodeCount; i++)
            {
                if (mapData.Nodes.TryGetValue(way.NodeRefs[i], out OSMNode node))
                {
                    // Nếu là way khép kín, bỏ qua node cuối vì nó trùng tọa độ với node đầu
                    // để tránh sinh trụ cột 2 lần tại cùng 1 vị trí
                    if (i == nodeCount - 1 && way.IsClosed) break;

                    footprint.Add(MercatorProjection.LatLonToUnityCorrected(node.Latitude, node.Longitude, originLat, originLon));
                    nodes.Add(node);
                }
            }

            if (footprint.Count < 2) 
            {
                Object.DestroyImmediate(wallParent);
                return null;
            }

            // Cache barrier positions in Unity space for this wall to optimize distance checks
            List<OSMNode> barriers = mapData.GetBarriers();
            List<Vector3> barrierPositions = new List<Vector3>();
            
            double minLat = double.MaxValue, maxLat = double.MinValue;
            double minLon = double.MaxValue, maxLon = double.MinValue;
            foreach (var node in nodes)
            {
                if (node.Latitude < minLat) minLat = node.Latitude;
                if (node.Latitude > maxLat) maxLat = node.Latitude;
                if (node.Longitude < minLon) minLon = node.Longitude;
                if (node.Longitude > maxLon) maxLon = node.Longitude;
            }
            
            double padding = 0.0005; // ~50m padding to be safe
            minLat -= padding; maxLat += padding;
            minLon -= padding; maxLon += padding;

            foreach (var b in barriers)
            {
                if (b.Id != 6658027043) continue;
                
                if (b.Latitude >= minLat && b.Latitude <= maxLat && b.Longitude >= minLon && b.Longitude <= maxLon)
                {
                    barrierPositions.Add(MercatorProjection.LatLonToUnityCorrected(b.Latitude, b.Longitude, originLat, originLon));
                    Debug.Log($"Checking barrier node {b.Id} at {barrierPositions[barrierPositions.Count - 1]}");
                }
            }

            // Khoảng cách chừa ra mỗi bên của cổng (1.5m -> tổng lối đi rộng 3m)
            //float entranceGapRadius = 1.5f;

            // Generate columns and wall panels
            for (int i = 0; i < footprint.Count; i++)
            {
                Vector3 p1 = footprint[i];
                OSMNode n1 = nodes[i];
                
                // 1. Generate column at p1
                if (columnPrefab != null)
                {
                    GameObject col = Object.Instantiate(columnPrefab, p1, Quaternion.identity);
                    col.transform.localScale = new Vector3(1f, wallHeight, 1f);
                    col.transform.SetParent(wallParent.transform, false);
                }

                // 2. Generate wall panel to next point
                int nextIdx = i + 1;
                bool hasNext = nextIdx < footprint.Count;

                // Nếu là hình khép kín, từ điểm cuối cùng phải nối về lại điểm đầu tiên
                if (!hasNext && way.IsClosed)
                {
                    nextIdx = 0;
                    hasNext = true;
                }

                if (hasNext)
                {
                    Vector3 p2 = footprint[nextIdx];
                    OSMNode n2 = nodes[nextIdx];

                    Vector3 dir = p2 - p1;
                    float length = dir.magnitude;
                    
                    if (length < 0.01f) continue;
                    
                    Vector3 forward = dir.normalized;

                    // Xác định khoảng bắt đầu và kết thúc của Panel
                    Vector3 panelStart = p1;
                    Vector3 panelEnd = p2;

                    // Nếu node đầu là lối vào, lùi điểm bắt đầu của Panel lại 1.5m
                    if (n1.Tags.ContainsKey("barrier") || n1.Tags.ContainsKey("entrance"))
                    {
                        //Debug.Log($"Node {n1.Id} is an entrance. Adjusting panel start.");
                        //Debug.Log($"Position: {p1}");
                        continue;
                    }

                    // Nếu node đích là lối vào, kéo điểm kết thúc của Panel lại gần 1.5m
                    if (n2.Tags.ContainsKey("barrier") || n2.Tags.ContainsKey("entrance"))
                    {
                        //Debug.Log($"Node {n2.Id} is an entrance. Adjusting panel end.");
                        continue;
                    }

                    // Tính lại vector chỉ hướng và chiều dài Panel sau khi cắt chừa cổng
                    Vector3 finalDir = panelEnd - panelStart;
                    float finalLength = Vector3.Dot(finalDir, forward); // Dùng Dot product để tính đúng chiều dài và nhận biết giá trị âm

                    // Check if a barrier node is between p1 and p2
                    bool hasBarrierInBetween = false;
                    float sqrLen = (p2 - p1).sqrMagnitude;
                    if (sqrLen > 0)
                    {
                        foreach (Vector3 bPos in barrierPositions)
                        {
                            Debug.Log($"Checking barrier at {bPos} against wall segment from {p1} to {p2}");
                            Vector3 dirToB = bPos - p1;
                            float t = Vector3.Dot(dirToB, p2 - p1) / sqrLen;
                            if (t > 0 && t < 1)
                            {
                                Vector3 projection = p1 + t * (p2 - p1);
                                Debug.Log($"(bPos - projection).sqrMagnitude: {(bPos - projection).sqrMagnitude}");
                                if ((bPos - projection).sqrMagnitude < 6.0f) // distance < 1m
                                {
                                    hasBarrierInBetween = true;
                                    break;
                                }
                            }
                        }
                    }

                    // Chỉ vẽ nếu khoảng hở không lớn hơn cả chiều dài đoạn tường gốc (finalLength > 0) và không có barrier nằm giữa
                    if (finalLength > 0.01f && !hasBarrierInBetween)
                    {
                        GameObject panel = new GameObject($"WallPanel_{i}");
                        panel.transform.SetParent(wallParent.transform, false);
                        panel.transform.position = panelStart;
                        panel.transform.rotation = Quaternion.LookRotation(forward);

                        MeshFilter mf = panel.AddComponent<MeshFilter>();
                        MeshRenderer mr = panel.AddComponent<MeshRenderer>();
                        if (wallMat != null) mr.sharedMaterial = wallMat;
                        if (way.Id.ToString().Contains("landuse")) wallHeight = 0.5f;
                        Mesh mesh = CreatePanelMesh(finalLength, wallHeight, wallThickness);
                        mf.sharedMesh = mesh;
                    }
                }
            }

            return wallParent;
        }

        private static Mesh CreatePanelMesh(float length, float height, float thickness)
        {
            Mesh mesh = new Mesh();
            mesh.name = "WallPanelMesh";
            float halfThick = thickness / 2f;

            // X is right (thickness), Y is up (height), Z is forward (length)
            Vector3[] vertices = new Vector3[]
            {
                // Front face (Z = length)
                new Vector3(-halfThick, 0, length),
                new Vector3(halfThick, 0, length),
                new Vector3(-halfThick, height, length),
                new Vector3(halfThick, height, length),

                // Back face (Z = 0)
                new Vector3(halfThick, 0, 0),
                new Vector3(-halfThick, 0, 0),
                new Vector3(halfThick, height, 0),
                new Vector3(-halfThick, height, 0),

                // Top face (Y = height)
                new Vector3(-halfThick, height, 0),
                new Vector3(halfThick, height, 0),
                new Vector3(-halfThick, height, length),
                new Vector3(halfThick, height, length),

                // Bottom face (Y = 0)
                new Vector3(-halfThick, 0, length),
                new Vector3(halfThick, 0, length),
                new Vector3(-halfThick, 0, 0),
                new Vector3(halfThick, 0, 0),

                // Left face (X = -halfThick)
                new Vector3(-halfThick, 0, 0),
                new Vector3(-halfThick, 0, length),
                new Vector3(-halfThick, height, 0),
                new Vector3(-halfThick, height, length),

                // Right face (X = halfThick)
                new Vector3(halfThick, 0, length),
                new Vector3(halfThick, 0, 0),
                new Vector3(halfThick, height, length),
                new Vector3(halfThick, height, 0)
            };

            int[] triangles = new int[]
            {
                0, 2, 1, 1, 2, 3, // Front
                4, 6, 5, 5, 6, 7, // Back
                8, 10, 9, 9, 10, 11, // Top
                12, 14, 13, 13, 14, 15, // Bottom
                16, 18, 17, 17, 18, 19, // Left
                20, 22, 21, 21, 22, 23 // Right
            };

           Vector2[] uvs = new Vector2[24];

            // 1. Mặt đầu hồi 1 (Z = length) -> Giữ nguyên tỉ lệ mộc
            // uvs[0] = new Vector2(0, 0);
            // uvs[1] = new Vector2(thickness, 0);
            // uvs[2] = new Vector2(0, 1); // Khóa đỉnh Y = 1
            // uvs[3] = new Vector2(thickness, 1); // Khóa đỉnh Y = 1

            // // 2. Mặt đầu hồi 2 (Z = 0)
            // uvs[4] = new Vector2(0, 0);
            // uvs[5] = new Vector2(thickness, 0);
            // uvs[6] = new Vector2(0, 1); // Khóa đỉnh Y = 1
            // uvs[7] = new Vector2(thickness, 1); // Khóa đỉnh Y = 1

            // // 3. Mặt phẳng đỉnh mái tường (Y = height)
            // uvs[8] = new Vector2(0, 0);
            // uvs[9] = new Vector2(thickness, 0);
            // uvs[10] = new Vector2(0, length);
            // uvs[11] = new Vector2(thickness, length);

            // // 4. Mặt đáy tường sát đất (Y = 0)
            // uvs[12] = new Vector2(0, length);
            // uvs[13] = new Vector2(thickness, length);
            // uvs[14] = new Vector2(0, 0);
            // uvs[15] = new Vector2(thickness, 0);

            // 🌟 5. MẶT TƯỜNG DÀI TRÁI (Bề mặt rào chính nhìn từ ngoài đường)
            // Trục X (ngang) tăng theo chiều dài thực 'length' để giữ khoảng cách song sắt đều nhau
            // Trục Y (dọc) khóa cứng từ 0 (đáy quần rêu) lên thẳng 1 (đỉnh rào sắt)
            uvs[16] = new Vector2(0, 0);        // Đáy trái
            uvs[17] = new Vector2(length/height, 0);   // Đáy phải
            uvs[18] = new Vector2(0, 1);        // Đỉnh trái (Ép bằng 1)
            uvs[19] = new Vector2(length/height, 1);   // Đỉnh phải (Ép bằng 1)

            // 🌟 6. MẶT TƯỜNG DÀI PHẢI (Bề mặt rào nhìn từ phía trong cơ quan)
            uvs[20] = new Vector2(length/height, 0);   // Đáy phải
            uvs[21] = new Vector2(0, 0);        // Đáy trái
            uvs[22] = new Vector2(length/height, 1);   // Đỉnh phải (Ép bằng 1)
            uvs[23] = new Vector2(0, 1);        // Đỉnh trái (Ép bằng 1)

            mesh.vertices = vertices;
            mesh.triangles = triangles;
            mesh.uv = uvs;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            return mesh;
        }
    }
}