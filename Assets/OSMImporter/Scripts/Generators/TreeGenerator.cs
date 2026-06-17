using System.Collections.Generic;
using UnityEngine;
using OSMImporter.Data;
using Codice.CM.Common.Tree;
using OSMImporter.Geo;

namespace OSMImporter.Generators
{
    public class TreeGenerator
    {
        private static readonly Dictionary<string, float> DefaultRoadWidths = new Dictionary<string, float>
        {
            { "motorway",       12f }, { "trunk",          10f },
            { "primary",         8f }, { "secondary",       7f },
            { "tertiary",        6f }, { "residential",     5f },
            { "service",         3f }, { "footway",         2f },
            { "pedestrian",      3f }, { "path",            1.5f },
            { "cycleway",        2f }, { "living_street",   4f },
            { "unclassified",    5f },
        };

        private struct HighwaySegment
        {
            public Vector3 A;
            public Vector3 B;
            public float MinX, MaxX, MinZ, MaxZ;
            public float SafeDistance;
        }

        private struct BuildingPolygon
        {
            public List<Vector3> Polygon;
            public float MinX, MaxX, MinZ, MaxZ;
        }

        private static float DistanceToSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            float abX = b.x - a.x;
            float abZ = b.z - a.z;
            float apX = p.x - a.x;
            float apZ = p.z - a.z;

            float ab2 = abX * abX + abZ * abZ;
            if (ab2 < 0.0001f)
            {
                return Mathf.Sqrt(apX * apX + apZ * apZ);
            }

            float t = (apX * abX + apZ * abZ) / ab2;
            t = Mathf.Clamp01(t);

            float closestX = a.x + t * abX;
            float closestZ = a.z + t * abZ;

            float dx = p.x - closestX;
            float dz = p.z - closestZ;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        private static bool IsPointInPolygon(Vector3 point, List<Vector3> polygon)
        {
            if (polygon == null || polygon.Count < 3) return false;

            bool isInside = false;
            int j = polygon.Count - 1;

            for (int i = 0; i < polygon.Count; i++)
            {
                if (((polygon[i].z > point.z) != (polygon[j].z > point.z)) &&
                    (point.x < (polygon[j].x - polygon[i].x) * (point.z - polygon[i].z) / (polygon[j].z - polygon[i].z) + polygon[i].x))
                {
                    isInside = !isInside;
                }
                j = i;
            }

            return isInside;
        }

        /// <summary>
        /// Duyệt qua danh sách các Node, nếu là cây thì đặt Prefab vào vị trí WorldPosition
        /// </summary>
        public static void Generate(OSMMapData mapData, Transform parent, GameObject[] treesPrefab, float scale, 
            double globalOriginLat = 181f, double globalOriginLon = 181f, bool globalOriginOverride = false,
            bool fillTrees = false, float treeSpacing = 10f, float roadMargin = 3f, float buildingMargin = 2f,
            float roadWidthMultiplier = 1f)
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

                    // Tắt shadow và bật GPU Instancing cho tất cả renderer trong cây
                    ApplyTreeRenderSettings(tree);

                    count++;
                }
            }

            if (fillTrees)
            {
                // 1. Precalculate highway segments and their bounds
                List<HighwaySegment> highwaySegments = new List<HighwaySegment>();
                var highways = mapData.GetHighways();
                foreach (var way in highways)
                {
                    var positions = new List<Vector3>();
                    foreach (long nodeRef in way.NodeRefs)
                    {
                        if (mapData.Nodes.TryGetValue(nodeRef, out OSMNode node))
                        {
                            positions.Add(MercatorProjection.LatLonToUnityCorrected(
                                node.Latitude, node.Longitude, originLat, originLon, scale));
                        }
                    }
                    if (positions.Count < 2) continue;

                    float width = DefaultRoadWidths.TryGetValue(way.HighwayType, out float w) ? w : 4f;
                    float halfWidth = (width * roadWidthMultiplier) / 2f;
                    float safeDistance = halfWidth + roadMargin;

                    for (int i = 0; i < positions.Count - 1; i++)
                    {
                        Vector3 a = positions[i];
                        Vector3 b = positions[i + 1];
                        highwaySegments.Add(new HighwaySegment
                        {
                            A = a,
                            B = b,
                            MinX = Mathf.Min(a.x, b.x) - safeDistance,
                            MaxX = Mathf.Max(a.x, b.x) + safeDistance,
                            MinZ = Mathf.Min(a.z, b.z) - safeDistance,
                            MaxZ = Mathf.Max(a.z, b.z) + safeDistance,
                            SafeDistance = safeDistance
                        });
                    }
                }

                // 2. Precalculate building polygons and their bounds
                List<BuildingPolygon> buildingPolygons = new List<BuildingPolygon>();
                
                System.Action<OSMWay> addBuildingPolygon = (way) =>
                {
                    if (!way.IsClosed) return;
                    var footprint = new List<Vector3>();
                    for (int i = 0; i < way.NodeRefs.Count - 1; i++)
                    {
                        if (mapData.Nodes.TryGetValue(way.NodeRefs[i], out OSMNode node))
                        {
                            footprint.Add(MercatorProjection.LatLonToUnityCorrected(
                                node.Latitude, node.Longitude, originLat, originLon, scale));
                        }
                    }
                    if (footprint.Count < 3) return;

                    float minX = float.MaxValue, maxX = float.MinValue;
                    float minZ = float.MaxValue, maxZ = float.MinValue;
                    foreach (var pt in footprint)
                    {
                        if (pt.x < minX) minX = pt.x;
                        if (pt.x > maxX) maxX = pt.x;
                        if (pt.z < minZ) minZ = pt.z;
                        if (pt.z > maxZ) maxZ = pt.z;
                    }

                    // Inflate bounding box slightly by buildingMargin
                    minX -= buildingMargin;
                    maxX += buildingMargin;
                    minZ -= buildingMargin;
                    maxZ += buildingMargin;

                    buildingPolygons.Add(new BuildingPolygon
                    {
                        Polygon = footprint,
                        MinX = minX,
                        MaxX = maxX,
                        MinZ = minZ,
                        MaxZ = maxZ
                    });
                };

                foreach (var way in mapData.GetBuildings())
                {
                    addBuildingPolygon(way);
                }
                foreach (var way in mapData.GetBuildingParts())
                {
                    addBuildingPolygon(way);
                }

                // 3. Grid-based placement with jitter
                Vector3 minCorner = MercatorProjection.LatLonToUnityCorrected(mapData.Bounds.MinLat, mapData.Bounds.MinLon, originLat, originLon, scale);
                Vector3 maxCorner = MercatorProjection.LatLonToUnityCorrected(mapData.Bounds.MaxLat, mapData.Bounds.MaxLon, originLat, originLon, scale);

                float minX = Mathf.Min(minCorner.x, maxCorner.x);
                float maxX = Mathf.Max(minCorner.x, maxCorner.x);
                float minZ = Mathf.Min(minCorner.z, maxCorner.z);
                float maxZ = Mathf.Max(minCorner.z, maxCorner.z);

                int maxFilledTrees = 2000;
                int filledCount = 0;

                // Validate if candidate position is not on highways or buildings
                System.Func<Vector3, bool> isPositionValid = (p) =>
                {
                    // Check highway segments
                    foreach (var segment in highwaySegments)
                    {
                        if (p.x >= segment.MinX && p.x <= segment.MaxX && p.z >= segment.MinZ && p.z <= segment.MaxZ)
                        {
                            if (DistanceToSegment(p, segment.A, segment.B) < segment.SafeDistance)
                            {
                                return false;
                            }
                        }
                    }

                    // Check building polygons
                    foreach (var b in buildingPolygons)
                    {
                        if (p.x >= b.MinX && p.x <= b.MaxX && p.z >= b.MinZ && p.z <= b.MaxZ)
                        {
                            if (IsPointInPolygon(p, b.Polygon))
                            {
                                return false;
                            }

                            // Also check distance to building edge segments
                            int countPoly = b.Polygon.Count;
                            for (int i = 0; i < countPoly; i++)
                            {
                                Vector3 a = b.Polygon[i];
                                Vector3 bPt = b.Polygon[(i + 1) % countPoly];
                                if (DistanceToSegment(p, a, bPt) < buildingMargin)
                                {
                                    return false;
                                }
                            }
                        }
                    }

                    return true;
                };

                for (float x = minX; x <= maxX; x += treeSpacing)
                {
                    if (filledCount >= maxFilledTrees)
                    {
                        Debug.LogWarning($"[TreeGenerator] Reached limit of {maxFilledTrees} filled trees. Stopping generation to prevent lag.");
                        break;
                    }

                    for (float z = minZ; z <= maxZ; z += treeSpacing)
                    {
                        if (filledCount >= maxFilledTrees) break;

                        float jitterX = Random.Range(-treeSpacing * 0.4f, treeSpacing * 0.4f);
                        float jitterZ = Random.Range(-treeSpacing * 0.4f, treeSpacing * 0.4f);

                        Vector3 candidatePos = new Vector3(x + jitterX, 0f, z + jitterZ);

                        if (isPositionValid(candidatePos))
                        {
                            GameObject tree = Object.Instantiate(treesPrefab[Random.Range(0, treesPrefab.Length)], parent);
                            tree.name = $"FilledTree_{filledCount}";
                            tree.transform.position = candidatePos;
                            RandomizeTree(tree.transform, scale);

                            // Tắt shadow và bật GPU Instancing cho tất cả renderer trong cây
                            ApplyTreeRenderSettings(tree);

                            filledCount++;
                            count++;
                        }
                    }
                }

                Debug.Log($"[TreeGenerator] Successfully filled {filledCount} additional trees in empty areas.");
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
            float randomScale = Random.Range(3f, 4f) * scale;
            t.localScale = new Vector3(randomScale, randomScale, randomScale);
        }

        /// <summary>
        /// Tắt shadow và bật GPU Instancing trên tất cả Renderer của một cây (kể cả child objects).
        /// Dùng sharedMaterial thay vì material để không tạo bản copy riêng — việc dùng .material
        /// sẽ phá vỡ GPU Instancing vì mỗi object cần dùng cùng một material instance.
        /// </summary>
        private static void ApplyTreeRenderSettings(GameObject tree)
        {
            foreach (var renderer in tree.GetComponentsInChildren<Renderer>())
            {
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;

                // Bật GPU Instancing trên sharedMaterial để không tạo bản copy
                if (renderer.sharedMaterial != null)
                {
                    renderer.sharedMaterial.enableInstancing = true;
                }
            }
        }
    }
}