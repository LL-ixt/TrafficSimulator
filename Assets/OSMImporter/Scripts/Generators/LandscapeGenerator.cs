using System.Collections.Generic;
using UnityEngine;
using OSMImporter.Data;
using OSMImporter.Geo;

namespace OSMImporter.Generators
{
    public static class LandscapeGenerator
    {
        public static List<GameObject> Generate(OSMMapData mapData, Transform parent, BuildingMaterialProfileAsset asset, 
            double globalOriginLat = 181f, double globalOriginLon = 181f, bool globalOriginOverride = false)
        {
            var landscapes = new List<GameObject>();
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

            // Generate grass areas
            foreach (var way in mapData.GetGrass())
            {
                var footprint = BuildFootprint(mapData, way, originLat, originLon);
                if (footprint.Count < 3) continue;

                GameObject landscapeObj = CreateLandscapeMesh(way.Id, footprint, asset.grassMaterial, "Grass");
                landscapeObj.transform.SetParent(parent, false);
                landscapes.Add(landscapeObj);
            }

            // Generate water areas
            foreach (var way in mapData.GetWater())
            {
                var footprint = BuildFootprint(mapData, way, originLat, originLon);
                if (footprint.Count < 3) continue;

                GameObject landscapeObj = CreateLandscapeMesh(way.Id, footprint, asset.waterMaterial, "Water");
                landscapeObj.transform.SetParent(parent, false);
                landscapes.Add(landscapeObj);
            }

            // Generate walls
            // foreach (var way in mapData.GetWalls())
            // {
            //     Material wallMat = asset.wallMaterials[Random.Range(0, asset.wallMaterials.Length)];
            //     GameObject wallObj = WallGenerator.GenerateWall(way, mapData, originLat, originLon, asset.wallColumnPrefab, wallMat);
            //     if (wallObj != null)
            //     {
            //         wallObj.transform.SetParent(parent, false);
            //         landscapes.Add(wallObj);
            //     }
            // }

            // Generate benches
            // if (asset.benchPrefab != null)
            // {
            //     foreach (var node in mapData.Nodes.Values)
            //     {
            //         if (node.Tags.TryGetValue("amenity", out string amenity) && amenity == "bench")
            //         {
            //             Vector3 position = MercatorProjection.LatLonToUnityCorrected(node.Latitude, node.Longitude, originLat, originLon);
            //             GameObject benchObj = Object.Instantiate(asset.benchPrefab, position, Quaternion.identity);
            //             benchObj.name = $"Bench_{node.Id}";
            //             benchObj.transform.SetParent(parent, false);
                        
            //             // Apply direction if available
            //             if (node.Tags.TryGetValue("direction", out string dirStr) && float.TryParse(dirStr, out float dir))
            //             {
            //                 benchObj.transform.rotation = Quaternion.Euler(0, dir, 0);
            //             }

            //             landscapes.Add(benchObj);
            //         }
            //     }
            // }

            return landscapes;
        }

        private static List<Vector3> BuildFootprint(OSMMapData mapData, OSMWay way, double originLat, double originLon)
        {
            var footprint = new List<Vector3>();
            for (int i = 0; i < way.NodeRefs.Count - 1; i++)
            {
                if (mapData.Nodes.TryGetValue(way.NodeRefs[i], out OSMNode node))
                    footprint.Add(MercatorProjection.LatLonToUnityCorrected(node.Latitude, node.Longitude, originLat, originLon));
            }
            return footprint;
        }
        private static GameObject CreateLandscapeMesh(long wayId, List<Vector3> footprint, Material landscapeMaterial, string type)
        {
            // ... (Giữ nguyên phần tạo GameObject, Vertices và UV như cũ) ...
            GameObject obj = new GameObject($"{type}_{wayId}");
            MeshFilter mf = obj.AddComponent<MeshFilter>();
            MeshRenderer mr = obj.AddComponent<MeshRenderer>();
            mr.sharedMaterial = landscapeMaterial;

            Mesh mesh = new Mesh { name = $"{type}Mesh_{wayId}" };

            int count = footprint.Count;
            Vector3[] vertices = new Vector3[count];
            Vector2[] uvs = new Vector2[count];
            
            float minX = float.MaxValue, minZ = float.MaxValue;
            float maxX = float.MinValue, maxZ = float.MinValue;
            
            for (int i = 0; i < count; i++)
            {
                vertices[i] = footprint[i];
                if (vertices[i].x < minX) minX = vertices[i].x;
                if (vertices[i].z < minZ) minZ = vertices[i].z;
                if (vertices[i].x > maxX) maxX = vertices[i].x;
                if (vertices[i].z > maxZ) maxZ = vertices[i].z;
            }

            float grassTextureSizeInMetres = 5f; 

            for (int i = 0; i < count; i++)
            {
                uvs[i] = new Vector2(vertices[i].x / grassTextureSizeInMetres, 
                    vertices[i].z / grassTextureSizeInMetres);
            }
            // --- THAY THẾ PHẦN TẠO TRIANGLES BẰNG EAR CLIPPING ---
            List<int> triangles = new List<int>();
            List<int> indexList = new List<int>();
            for (int i = 0; i < count; i++) indexList.Add(i);

            // 1. Luôn ép đa giác về một hướng cố định (ví dụ: Counter-Clockwise) để IsEar hoạt động ổn định
            float area = 0;
            for (int i = 0; i < count; i++)
            {
                Vector3 p1 = vertices[i];
                Vector3 p2 = vertices[(i + 1) % count];
                area += (p2.x - p1.x) * (p2.z + p1.z);
            }

            // Trong Unity XZ plane, nếu area > 0 là Clockwise. 
            // Ta mặc định dùng CCW (area < 0) cho logic IsEar bên dưới.
            bool isClockwise = area > 0; 

            // 2. Vòng lặp cắt "tai"
            while (indexList.Count > 2)
            {
                bool earFound = false;
                for (int i = 0; i < indexList.Count; i++)
                {
                    int prev = indexList[(i + indexList.Count - 1) % indexList.Count];
                    int curr = indexList[i];
                    int next = indexList[(i + 1) % indexList.Count];

                    // Truyền isClockwise vào để hàm IsEar biết hướng lồi
                    if (IsEar(prev, curr, next, indexList, vertices, isClockwise))
                    {
                        // Để mặt hướng lên trên trong Unity:
                        // Nếu là Clockwise, nạp theo thứ tự (prev, curr, next)
                        // Nếu là Counter-Clockwise, nạp (next, curr, prev) để đảo mặt lên
                        if (isClockwise) {
                            triangles.Add(prev);
                            triangles.Add(curr);
                            triangles.Add(next);
                        } else {
                            triangles.Add(next);
                            triangles.Add(curr);
                            triangles.Add(prev);
                        }

                        indexList.RemoveAt(i);
                        earFound = true;
                        break;
                    }
                }
                if (!earFound) {
                    // Nếu không tìm thấy tai, đa giác có thể bị lỗi hoặc tự cắt (self-intersecting)
                    // Cứ cố nối nốt để không bị mất hình hoàn toàn
                    triangles.Add(indexList[0]);
                    triangles.Add(indexList[1]);
                    triangles.Add(indexList[2]);
                    break;
                }
            }
            // ----------------------------------------------------

            mesh.vertices = vertices;
            mesh.triangles = triangles.ToArray();
            mesh.uv = uvs;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            mf.sharedMesh = mesh;
            obj.transform.position = new Vector3(0, 0.01f, 0); 
            return obj;
        }

        // Hàm bổ trợ kiểm tra xem 3 đỉnh có tạo thành một "tai" hợp lệ không
        private static bool IsEar(int p, int c, int n, List<int> indexes, Vector3[] verts, bool clockwise)
        {
            Vector2 a = new Vector2(verts[p].x, verts[p].z);
            Vector2 b = new Vector2(verts[c].x, verts[c].z);
            Vector2 d = new Vector2(verts[n].x, verts[n].z);

            // Kiểm tra góc nhọn/tù
            float crossProduct = (b.x - a.x) * (d.y - a.y) - (b.y - a.y) * (d.x - a.x);
            if (clockwise && crossProduct > 0) return false;
            if (!clockwise && crossProduct < 0) return false;

            // Kiểm tra xem có đỉnh nào khác nằm trong tam giác này không
            for (int i = 0; i < indexes.Count; i++)
            {
                int vi = indexes[i];
                if (vi == p || vi == c || vi == n) continue;
                if (IsPointInTriangle(new Vector2(verts[vi].x, verts[vi].z), a, b, d)) return false;
            }
            return true;
        }

        private static bool IsPointInTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = Sign(p, a, b);
            float d2 = Sign(p, b, c);
            float d3 = Sign(p, c, a);
            bool has_neg = (d1 < 0) || (d2 < 0) || (d3 < 0);
            bool has_pos = (d1 > 0) || (d2 > 0) || (d3 > 0);
            return !(has_neg && has_pos);
        }

        private static float Sign(Vector2 p1, Vector2 p2, Vector2 p3)
        {
            return (p1.x - p3.x) * (p2.y - p3.y) - (p2.x - p3.x) * (p1.y - p3.y);
        }
    }
}