using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using AggroBird.StraightSkeleton;
using Unity.Mathematics;
using OSMImporter.Data;
using OSMImporter.Geo;
using OSMImporter.Generators;

public enum BuildingType
{
    VintageTubeHouse,
    ModernTubeHouse,
    ModernBuilding,
    Educational,
    Dormitory,
    MallBuilding
}
public static class BuildingMaker
{

    private static Mesh m_wallMesh;
    private static Mesh m_windowMesh;
    private static Mesh m_doorMesh;

    // Default building parameters
    private static float m_roofHeight = 2f;
    private static int m_windowDistribution = 2;
    private static int m_doorDistribution = 2;
    private static int m_maxDoors = 10;
    private static int m_numFloors = 3;

    private static float CalculateArea(List<Vector3> footprint)
    {
        if (footprint == null || footprint.Count < 3) return 0f;
        float area = 0f;
        int n = footprint.Count;
        for (int i = 0; i < n; i++)
        {
            Vector3 p1 = footprint[i];
            Vector3 p2 = footprint[(i + 1) % n];
            area += (p1.x * p2.z) - (p2.x * p1.z);
        }
        return Mathf.Abs(area * 0.5f);
    }

    private static void CreateMesh()    {
        if (m_wallMesh != null) return; // Already created

        m_wallMesh = new Mesh
        {
            name = "WallMesh"
        };

        // 1. Định nghĩa các thông số kích thước
        float x = UnityEngine.Random.Range(3f, 3.5f); // Độ dày
        float y = x;  // Chiều cao
        float z = 0.06f;  // Chiều rộng (dọc theo spline)

        // 2. Danh sách 8 đỉnh của hình hộp chữ nhật
        Vector3[] vertices = new Vector3[]
        {
            new Vector3(0, 0, 0), new Vector3(x, 0, 0), new Vector3(x, y, 0), new Vector3(0, y, 0), // Mặt trước
            new Vector3(0, y, z), new Vector3(x, y, z), new Vector3(x, 0, z), new Vector3(0, 0, z)  // Mặt sau
        };
        Vector2[] uvs = new Vector2[]
        {
            // Gán tọa độ phẳng XY cho mặt trước
            new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1), 
            // Gán tọa độ phẳng XY cho mặt sau (đảo chiều X một chút để mặt sau không bị lật ngược ảnh)
            new Vector2(1, 1), new Vector2(0, 1), new Vector2(0, 0), new Vector2(1, 0)
        };
        // 3. Định nghĩa các mặt (mỗi mặt 2 tam giác = 6 chỉ số)
        int[] triangles = new int[]
        {
            0, 2, 1, 0, 3, 2, // Mặt dưới (Bottom)
            2, 3, 4, 2, 4, 5, // Mặt trên (Top)
            1, 2, 5, 1, 5, 6, // Mặt phải (Right)
            0, 7, 4, 0, 4, 3, // Mặt trái (Left)
            5, 4, 7, 5, 7, 6, // Mặt trước (Front)
            0, 6, 7, 0, 1, 6  // Mặt sau (Back)
        };

        // 4. Gán dữ liệu vào Mesh
        m_wallMesh.vertices = vertices;
        m_wallMesh.triangles = triangles;
        m_wallMesh.uv = uvs;
        // Tự động tính toán hướng bề mặt để đổ bóng và UV cơ bản
        m_wallMesh.RecalculateNormals();
        m_wallMesh.RecalculateBounds();

        m_windowMesh = Object.Instantiate(m_wallMesh);
        m_windowMesh.name = "WindowMesh";
        m_doorMesh = Object.Instantiate(m_wallMesh);
        m_doorMesh.name = "DoorMesh";
    }

    public static List<GameObject> Generate(OSMMapData mapData, Transform parent, BuildingMaterialProfileAsset profile, float scale = 1f, float minHeight = 6f, float maxHeight = 20f, double globalOriginLat = 181f, double globalOriginLon = 181f, bool globalOriginOverride = false)
    {
        CreateMesh();
        
        var buildings = new List<GameObject>();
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

        foreach (var way in mapData.GetBuildings())
        {
            if (!way.IsClosed) continue;
            var footprint = new List<Vector3>();
            for (int i = 0; i < way.NodeRefs.Count - 1; i++)
            {
                if (mapData.Nodes.TryGetValue(way.NodeRefs[i], out OSMNode node))
                    footprint.Add(MercatorProjection.LatLonToUnityCorrected(node.Latitude, node.Longitude, originLat, originLon, scale));
            }
            if (footprint.Count < 3) continue;

            float height = UnityEngine.Random.Range(minHeight, maxHeight);
            if (way.Tags.TryGetValue("building:levels", out string levelsStr) && int.TryParse(levelsStr, out int levels) && levels > 0)
                height = levels * 3f;
            else if (way.Tags.TryGetValue("height", out string heightStr) && int.TryParse(heightStr, out int height_val) && height_val > 0)
                height = height_val;

            float area = CalculateArea(footprint);
            BuildingType bType = GetBuildingType(way, area, height);
            MaterialSettings settings = profile.GetSettings(bType);

            GameObject buildingObj = GenerateMesh(footprint, settings, way.Id);
            if (buildingObj != null)
            {
                buildingObj.transform.SetParent(parent, false);
                buildings.Add(buildingObj);
            }
        }
        return buildings;
    }

    private static List<Vector3> DiscretizeFootprint(List<Vector3> corners, float distance)
    {
        List<Vector3> points = new List<Vector3>();
        if (corners == null || corners.Count < 2 || distance <= 0.001f) return points;

        for (int i = 0; i < corners.Count; i++)
        {
            Vector3 p1 = corners[i];
            Vector3 p2 = corners[(i + 1) % corners.Count];
            
            float edgeLength = Vector3.Distance(p1, p2);
            Vector3 dir = (p2 - p1).normalized;
            
            int numFullWalls = Mathf.FloorToInt(edgeLength / distance);
            float remainder = edgeLength - (numFullWalls * distance);
            
            for (int j = 0; j < numFullWalls; j++)
            {
                points.Add(p1 + dir * (j * distance));
            }
            
            if (remainder > 0.01f)
            {
                points.Add(p1 + dir * (numFullWalls * distance));
            }
        }
        return points;
    }

    private static GameObject GenerateMesh(List<Vector3> points, MaterialSettings settings, long wayId)
    {
        if (points == null || points.Count < 3)
        {
            return null;
        }

        // Ensure footprint is Counter-Clockwise so that wall normals (lookDir) point inwards.
        // This pushes windows and doors outwards, making them visible.
        if (IsClockwise(points))
        {
            points.Reverse();
        }

        GameObject childMesh = new GameObject($"Building_{wayId}", typeof(MeshRenderer), typeof(MeshFilter));

        Dictionary<(int type, int matIndex), (List<CombineInstance> instances, Material material)> materialGroups = new();

        Vector3 position;
        Matrix4x4 offsetMatrix;
        CombineInstance combineInstance;

        Mesh wallInstance = m_wallMesh;
        Mesh windowInstance = m_windowMesh;
        Mesh doorInstance = m_doorMesh;
        //Mesh m;
        //int materialType = 0; // 0=wall, 1=window, 2=door
        //int materialIndex = 0;
        //Material selectedMaterial;

        List<Vector3> wallPoints = DiscretizeFootprint(points, wallInstance.bounds.size.x);

        //float floorHeight = buildingHeight / m_numFloors;
        int doorCount = 0;
        m_roofHeight = UnityEngine.Random.Range(1f, 10f);
        m_numFloors = Mathf.Clamp(Mathf.RoundToInt(UnityEngine.Random.Range(1f, 10f)), 1, 10);
        m_doorDistribution = Mathf.Clamp(Mathf.RoundToInt(UnityEngine.Random.Range(1f, 3f)), 1, 3); // 0=none, 1=random, >1=every N walls
        m_windowDistribution = 3; // 0=none, 1=random, >1=every N walls
        
        Material buildingWallMat = settings.walls.GetRandom();
        Material buildingWindowMat = settings.windows.GetRandom();
        Material buildingDoorMat = settings.doors.GetRandom();
        int buildingWallMatIdx = GetMaterialIndex(buildingWallMat, 0, settings);
        int buildingWindowMatIdx = GetMaterialIndex(buildingWindowMat, 1, settings);
        int buildingDoorMatIdx = GetMaterialIndex(buildingDoorMat, 2, settings);

        for (int floor = 0; floor < m_numFloors; floor++)
        {
            for (int i = 0; i < wallPoints.Count; i++)
            {
                Vector3 currentPoint = wallPoints[i];
                Vector3 nextPoint = (i < wallPoints.Count - 1) ? wallPoints[i + 1] : wallPoints[0];
                
                float dist = Vector3.Distance(currentPoint, nextPoint);
                if (dist < 0.01f) continue;
                
                Vector3 dir = currentPoint - nextPoint;
                Vector3 scale = Vector3.one;
                scale.x = dist / wallInstance.bounds.size.x;

                position = currentPoint + new Vector3(0, floor * wallInstance.bounds.size.y, 0);

                // Check direction length to avoid zero vector
                if (dir.sqrMagnitude < 0.0001f) continue;
                Vector3 lookDir = new Vector3(dir.z, dir.y, -dir.x);
                Quaternion rotation = Quaternion.LookRotation(lookDir);
                offsetMatrix = Matrix4x4.TRS(position, rotation, scale);

                // Always draw the base wall
                AddMeshToCombineGroup(wallInstance, offsetMatrix, 0, buildingWallMatIdx, buildingWallMat, materialGroups);

                // Determine if we need an overlay (window or door)
                bool isOverlay = false;
                Mesh overlayMesh = null;
                int overlayMaterialType = 0;
                Material overlayMaterial = null;
                int overlayMatIndex = 0;

                if (scale.x >= 0.9)
                {
                    if (floor == 0 && ((m_doorDistribution > 1 && i % m_doorDistribution == 0) ||
                        (m_doorDistribution == 1 && UnityEngine.Random.Range(0f, 1f) > 0.5f))
                        && doorCount < m_maxDoors)
                    {
                        isOverlay = true;
                        overlayMesh = doorInstance;
                        overlayMaterialType = 2;
                        overlayMaterial = buildingDoorMat;
                        overlayMatIndex = buildingDoorMatIdx;
                        doorCount++;
                    }
                    else if (m_windowDistribution > 0 && ((m_windowDistribution > 1 && i % m_windowDistribution == 0) ||
                        (m_windowDistribution == 1 && UnityEngine.Random.Range(0f, 1f) > 0.5f)
                        || (m_windowDistribution == 3 && (i + floor) % 2 == 0)))
                    {
                        isOverlay = true;
                        overlayMesh = windowInstance;
                        overlayMaterialType = 1;
                        overlayMaterial = buildingWindowMat;
                        overlayMatIndex = buildingWindowMatIdx;
                    }
                }

                // Draw overlay if needed
                if (isOverlay)
                {
                    // Push out slightly to avoid z-fighting
                    Vector3 overlayPosition = position - lookDir.normalized * 0.02f;
                    Matrix4x4 overlayOffsetMatrix = Matrix4x4.TRS(overlayPosition, rotation, scale);
                    AddMeshToCombineGroup(overlayMesh, overlayOffsetMatrix, overlayMaterialType, overlayMatIndex, overlayMaterial, materialGroups);
                }
            }
        }

        // Generate and add roof mesh
        Mesh roofMesh = GenerateRoofMesh(points);
        if (roofMesh != null)
        {
            float topY = m_numFloors * wallInstance.bounds.size.y;
            Matrix4x4 roofMatrix = Matrix4x4.Translate(new Vector3(0, topY, 0));
            
            Material roofMaterial = settings.roofs.GetRandom();
            int roofMatIndex = GetMaterialIndex(roofMaterial, 3, settings); // 3=roof type
            
            for (int s = 0; s < roofMesh.subMeshCount; s++)
            {
                combineInstance = new CombineInstance
                {
                    mesh = roofMesh,
                    subMeshIndex = s,
                    transform = roofMatrix
                };

                var key = (3, roofMatIndex); // 3=roof type
                if (!materialGroups.ContainsKey(key))
                {
                    materialGroups[key] = (new List<CombineInstance>(), roofMaterial);
                }
                materialGroups[key].instances.Add(combineInstance);
            }
        }

        // Combine each material group
        List<CombineInstance> finalInstances = new();
        List<Material> finalMaterials = new();

        foreach (var kvp in materialGroups)
        {
            if (kvp.Value.instances.Count == 0) continue;

            Mesh groupMesh = new Mesh
            {
                indexFormat = UnityEngine.Rendering.IndexFormat.UInt32
            };
            groupMesh.CombineMeshes(kvp.Value.instances.ToArray(), true);

            finalInstances.Add(new CombineInstance
            {
                mesh = groupMesh,
                transform = Matrix4x4.identity
            });
            finalMaterials.Add(kvp.Value.material);
        }

        // Create final mesh with all submeshes
        Mesh finalMesh = new Mesh();
        finalMesh.name = $"BuildingMesh_{wayId}";
        finalMesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        finalMesh.CombineMeshes(finalInstances.ToArray(), false);

        MeshFilter filter = childMesh.GetComponent<MeshFilter>();
        filter.sharedMesh = finalMesh;

        MeshRenderer renderer = childMesh.GetComponent<MeshRenderer>();
        renderer.sharedMaterials = finalMaterials.ToArray();

        return childMesh;
    }

    private static void AddMeshToCombineGroup(Mesh mesh, Matrix4x4 matrix, int type, int matIndex, Material mat, 
        Dictionary<(int type, int matIndex), (List<CombineInstance> instances, Material material)> groups)
    {
        var key = (type, matIndex);
        if (!groups.ContainsKey(key))
        {
            groups[key] = (new List<CombineInstance>(), mat);
        }

        for (int s = 0; s < mesh.subMeshCount; s++)
        {
            groups[key].instances.Add(new CombineInstance
            {
                mesh = mesh,
                subMeshIndex = s,
                transform = matrix
            });
        }
    }

    private static int GetMaterialIndex(Material material, int materialType, MaterialSettings settings)
    {
        if (material == null) return 0;

        Material[] materials = materialType == 0 ? settings.walls.materials :
                              materialType == 1 ? settings.windows.materials :
                              materialType == 2 ? settings.doors.materials :
                              settings.roofs.materials; // type 3 = roof

        if (materials == null) return 0;

        for (int i = 0; i < materials.Length; i++)
        {
            if (materials[i] == material) return i;
        }
        return 0;
    }

    private static Mesh GenerateRoofMesh(List<Vector3> footprint)
    {
        if (footprint == null || footprint.Count < 3)
        {
            return null;
        }
        
        // 1. Lấy và làm sạch dữ liệu
        List<Vector3> cleanPoints = SimplifyPolygon(footprint);
        if (!IsClockwise(cleanPoints)) 
        {
            cleanPoints.Reverse();
        }
        if (cleanPoints.Count < 3)
        {
            return null;
        }

        // 2. Chuyển sang float2 (XZ của Unity tương ứng với mặt phẳng đa giác)
        float2[] footprint2D = cleanPoints.Select(p => new float2(p.x, p.z)).ToArray();

        // 3. Khởi tạo Generator và Output
        StraightSkeletonGenerator generator = new StraightSkeletonGenerator();
        StraightSkeletonOutput output = new StraightSkeletonOutput();

        // 4. Chạy thuật toán (m_roofHeight là chiều cao tối đa của mái)
        generator.Generate(footprint2D, output, m_roofHeight);

        // 5. Chuyển đổi Output sang Unity Mesh
        return BuildMeshFromOutput(output);
    }

    private static List<Vector3> SimplifyPolygon(List<Vector3> points)
    {
        if (points.Count < 3) return points;
        List<Vector3> simplified = new List<Vector3>();

        for (int i = 0; i < points.Count; i++)
        {
            Vector3 prev = points[(i + points.Count - 1) % points.Count];
            Vector3 curr = points[i];
            Vector3 next = points[(i + 1) % points.Count];

            // Tính hướng của 2 cạnh liên tiếp
            Vector3 dir1 = (curr - prev).normalized;
            Vector3 dir2 = (next - curr).normalized;

            // Nếu hướng thay đổi đáng kể (không thẳng hàng) thì mới giữ điểm
            if (Vector3.Angle(dir1, dir2) > 0.1f) 
            {
                simplified.Add(curr);
            }
        }
        return simplified;
    }

    private static bool IsClockwise(List<Vector3> points)
    {
        float sum = 0;
        for (int i = 0; i < points.Count; i++)
        {
            Vector3 v1 = points[i];
            Vector3 v2 = points[(i + 1) % points.Count];
            sum += (v2.x - v1.x) * (v2.z + v1.z);
        }
        return sum > 0;
    }

    private static Mesh BuildMeshFromOutput(StraightSkeletonOutput output)
    {
        List<Vector3> verts = new List<Vector3>();
        List<int> tris = new List<int>();
        List<Vector2> uvs = new List<Vector2>();

        float uvScale = 0.5f; // Hệ số scale UV cho mái nhà

        for (int i = 0; i < output.TotalPolygonCount; i++)
        {
            // Lấy Span các đỉnh của đa giác thứ i
            var poly = output[i];
            int startIdx = verts.Count;

            for (int v = 0; v < poly.Length; v++)
            {
                // Chuyển đổi: x -> x, z(depth) -> y(height), y -> z
                Vector3 pos = new Vector3(poly[v].x, poly[v].z, poly[v].y);
                verts.Add(pos);
                // Dán UV dạng Planar Mapping dựa trên trục X và Z
                uvs.Add(new Vector2(pos.x * uvScale, pos.z * uvScale));
            }

            // Triangulate đa giác đơn giản (Triangle Fan)
            for (int v = 1; v < poly.Length - 1; v++)
            {
                tris.Add(startIdx);
                tris.Add(startIdx + v);
                tris.Add(startIdx + v+1);
            }
        }

        if (verts.Count < 3 || tris.Count < 3)
        {
            return null;
        }

        Mesh roofMesh = new Mesh();
        roofMesh.name = "RoofMesh";
        roofMesh.vertices = verts.ToArray();
        roofMesh.triangles = tris.ToArray();
        roofMesh.uv = uvs.ToArray();
        roofMesh.RecalculateNormals();
        roofMesh.RecalculateBounds();

        return roofMesh;
    }

    private static BuildingType GetBuildingType(OSMWay way, float area, float height)
    {
        // 1. Kiểm tra Tag đặc biệt
        if (way.Tags.ContainsKey("building") && way.Tags["building"].Contains("university")) return BuildingType.Educational;
        if (way.Tags.ContainsKey("building") && way.Tags["building"].Contains("dormitory")) return BuildingType.Dormitory;
        if (way.Tags.ContainsKey("building") && way.Tags["building"].Contains("commercial")) return BuildingType.MallBuilding;
        if (way.Tags.ContainsKey("building") && way.Tags["building"].Contains("restaurant")) return BuildingType.MallBuilding;
        if (way.Tags.ContainsKey("building") && way.Tags["building"].Contains("museum")) return BuildingType.MallBuilding;
        // 2. Phân loại theo kích thước
        if (area < 120f && height > 9f) 
        {
            return UnityEngine.Random.Range(0f, 1f) < 0.5f ? BuildingType.VintageTubeHouse : BuildingType.ModernTubeHouse;
        }

        if (area > 250f && height > 20f) return BuildingType.ModernBuilding;
        
        return BuildingType.VintageTubeHouse;
    }
}
