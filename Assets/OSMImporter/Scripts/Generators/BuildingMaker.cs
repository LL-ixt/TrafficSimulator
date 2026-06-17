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
    private static int m_maxDoors = 0;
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

    private static List<Vector3> ConvertWayToFootprint(OSMWay way, OSMMapData mapData, double originLat, double originLon, float scale)
    {
        var footprint = new List<Vector3>();
        for (int i = 0; i < way.NodeRefs.Count - 1; i++)
        {
            if (mapData.Nodes.TryGetValue(way.NodeRefs[i], out OSMNode node))
                footprint.Add(MercatorProjection.LatLonToUnityCorrected(node.Latitude, node.Longitude, originLat, originLon, scale));
        }
        return footprint;
    }

    private static List<OSMWay> FindBuildingPartGroup(OSMWay mainBuilding, IEnumerable<OSMWay> allBuildingParts, OSMMapData mapData, double originLat, double originLon, float scale)
    {
        Debug.Log($"Tìm kiếm building:part cho tòa nhà chính {mainBuilding.Id}...");
        var group = new List<OSMWay>();
        
        // 1. Lấy footprint của tòa nhà lớn (Đa giác bao quanh ngoài)
        var mainFootprint = ConvertWayToFootprint(mainBuilding, mapData, originLat, originLon, scale);
        if (mainFootprint.Count < 3) return group;

        // 2. Duyệt qua danh sách các Part
        foreach (var part in allBuildingParts)
        {
            if (part.Id == mainBuilding.Id) continue;
            if (!part.IsClosed) continue;
            
            var partFootprint = ConvertWayToFootprint(part, mapData, originLat, originLon, scale);
            if (partFootprint.Count < 3) continue;
            
            // 3. KIỂM TRA CHUẨN WIKI: Thằng Part phải nằm trong thằng Main
            bool isPartInsideMain = true;
            foreach (var vertex in partFootprint)
            {
                // Nếu có dù chỉ 1 đỉnh của Part nằm ngoài tòa nhà chính -> Không phải part của tòa này
                if (!IsPointInPolygon(vertex, mainFootprint))
                {
                    isPartInsideMain = false;
                    break;
                }
            }
            
            if (isPartInsideMain)
            {
                group.Add(part);
            }
        }
        
        return group;
    }

    private static GameObject GenerateComplexBuilding(long mainBuildingId, List<OSMWay> buildingParts, OSMMapData mapData, MaterialSettings sharedSettings, double originLat, double originLon, float scale, float minHeight, float maxHeight, BuildingType bType)
    {
        if (buildingParts.Count == 0) return null;

        GameObject parentBuilding = new GameObject($"ComplexBuilding_{mainBuildingId}");
        
        // Tạo một danh sách để kiểm tra tránh vẽ các khối footprint trùng khít nhau 100%
        HashSet<string> generatedFootprints = new HashSet<string>();

        foreach (var part in buildingParts)
        {
            var footprint = ConvertWayToFootprint(part, mapData, originLat, originLon, scale);
            if (footprint.Count < 3) continue;

            // 👉 Mẹo chặn trùng lặp dữ liệu: Nếu các part trùng khít tọa độ đáy, chỉ lấy thằng có nhiều tầng nhất
            string footprintKey = $"{footprint[0].x:F2}_{footprint[0].z:F2}_{footprint.Count}";
            if (generatedFootprints.Contains(footprintKey)) {
                Debug.LogWarning($"Bỏ qua part trùng footprint: {part.Id}");
                continue; 
            }
            generatedFootprints.Add(footprintKey);

            
            // Tính toán chiều cao đỉnh (Max Height)
            float partHeight = UnityEngine.Random.Range(minHeight, maxHeight);

            int levels = part.Tags.TryGetValue("building:levels", out string levelsStr2) 
                && int.TryParse(levelsStr2, out int levelsVal) && levelsVal > 0 ? levelsVal : Mathf.RoundToInt(partHeight / 3f);

            // 🌟 CẢI TIẾN: Đọc tầng bắt đầu (min_level hoặc min_height) từ OpenStreetMap
            float startHeightY = 0f;
            if (part.Tags.TryGetValue("min_level", out string minLevelStr) && int.TryParse(minLevelStr, out int minLevel))
            {
                startHeightY = minLevel * 3f; // Mỗi tầng cao 3m
            }
            else if (part.Tags.TryGetValue("min_height", out string minHeightStr) && float.TryParse(minHeightStr, out float minH))
            {
                startHeightY = minH;
            }
            // Tạo Mesh cho part này sử dụng bộ material dùng chung của tòa nhà chính
            GameObject partObj = GenerateMesh(footprint, sharedSettings, part.Id, levels, bType, isPart: true);
            if (partObj != null)
            {
                partObj.transform.SetParent(parentBuilding.transform, false);
                
                // 🌟 ĐẨY KHỐI MESH LÊN ĐÚNG ĐỘ CAO TẦNG CỦA NÓ 
                // Thay vì để nó nằm bệt dưới đất đè lên tầng 1
                partObj.transform.localPosition = new Vector3(0, startHeightY, 0);
            }
        }

        if (parentBuilding.transform.childCount == 0)
        {
            Object.Destroy(parentBuilding);
            return null;
        }

        return parentBuilding;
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
        double originLat, originLon = globalOriginOverride ? globalOriginLon : mapData.Bounds.CenterLon;
        originLat = globalOriginOverride ? globalOriginLat : mapData.Bounds.CenterLat;

        // 1. Lấy 2 danh sách tách biệt rõ ràng từ file OSM của bạn
        var allMainBuildings = mapData.GetBuildings();   // Chỉ chứa các tòa nhà gốc (building=yes)
        var allBuildingParts = mapData.GetBuildingParts(); // Chỉ chứa các mảnh thành phần (building:part=yes)
        
        var processedParts = new HashSet<long>(); // Quản lý các Part đã được vẽ tránh trùng lặp

        // 2. DUYỆT QUA CÁC TÒA NHÀ CHÍNH
        foreach (var mainBuilding in allMainBuildings)
        {
            if (!mainBuilding.IsClosed) continue;

            // Tính toán footprint và settings chung cho tòa nhà chính để dùng chung material cho các part
            var mainFootprint = ConvertWayToFootprint(mainBuilding, mapData, originLat, originLon, scale);
            if (mainFootprint.Count < 3) continue;

            float height = UnityEngine.Random.Range(minHeight, maxHeight);
            int levels = mainBuilding.Tags.TryGetValue("building:levels", out string levelsStr) 
                && int.TryParse(levelsStr, out int levelsVal) && levelsVal > 0 ? levelsVal : Mathf.RoundToInt(height / 3f);

            float area = CalculateArea(mainFootprint);
            BuildingType bType = GetBuildingType(mainBuilding, area, levels);
            MaterialSettings sharedSettings = profile.GetSettings(bType);

            // Tìm xem xung quanh tòa nhà chính này có các khối "building:part" nào thuộc về nó không
            var partWays = FindBuildingPartGroup(mainBuilding, allBuildingParts, mapData, originLat, originLon, scale);

            if (partWays.Count > 0)
            {
                Debug.Log($"Tòa nhà {mainBuilding.Id} có {partWays.Count} part liên quan. Đang tạo cụm nhà phức hợp...");
                var validPartsToGenerate = partWays.Where(part => !processedParts.Contains(part.Id)).ToList();

                if (validPartsToGenerate.Count > 0)
                {
                    // Đánh dấu các Part này đã xử lý để vòng lặp sau không vẽ đè lên nữa
                    foreach (var partWay in validPartsToGenerate)
                    {
                        processedParts.Add(partWay.Id);
                    }
                    
                    // Vẽ cụm nhà phức hợp từ các mảnh Part tìm được, DÙNG CHUNG MATERIAL
                    GameObject complexBuildingObj = GenerateComplexBuilding(mainBuilding.Id, validPartsToGenerate, mapData, sharedSettings, originLat, originLon, scale, minHeight, maxHeight, bType);
                    if (complexBuildingObj != null)
                    {
                        complexBuildingObj.transform.SetParent(parent, false);
                        buildings.Add(complexBuildingObj);
                    }
                }
                // Nếu partWays > 0 nhưng validPartsToGenerate = 0 thì không vẽ mainBuilding nữa để tránh trùng lặp
            }
            // KỊCH BẢN B: Tòa nhà đơn giản bình thường (Không tìm thấy bất kỳ building:part nào xung quanh)
            else
            {
                Debug.Log($"Tòa nhà {mainBuilding.Id} không có part liên quan. Đang tạo tòa nhà đơn giản...");
                GameObject buildingObj = GenerateMesh(mainFootprint, sharedSettings, mainBuilding.Id, levels, bType);
                if (buildingObj != null)
                {
                    buildingObj.transform.SetParent(parent, false);
                    buildings.Add(buildingObj);
                }
            }
        }

        // 3. BƯỚC QUÉT VÉT (AN TOÀN): 
        // Trong OSM, đôi khi người ta chỉ vẽ các "building:part" mà quên không vẽ đường bao tòa nhà chính "building".
        // Đoạn code này đảm bảo không bỏ sót bất kỳ khối nhà part mồ côi nào.
        foreach (var part in allBuildingParts)
        {
            if (processedParts.Contains(part.Id)) continue; // Đã vẽ ở trên rồi thì bỏ qua
            if (!part.IsClosed) continue;

            processedParts.Add(part.Id);
            var footprint = ConvertWayToFootprint(part, mapData, originLat, originLon, scale);
            if (footprint.Count < 3) continue;

            int levels = part.Tags.TryGetValue("building:levels", out string levelsStr2) 
                && int.TryParse(levelsStr2, out int levelsVal) && levelsVal > 0 ? levelsVal : Mathf.RoundToInt(UnityEngine.Random.Range(minHeight, maxHeight) / 3f);

            float area = CalculateArea(footprint);
            BuildingType bType = GetBuildingType(part, area, levels);
            MaterialSettings settings = profile.GetSettings(bType);

            GameObject buildingObj = GenerateMesh(footprint, settings, part.Id, levels, bType);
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

    private static GameObject GenerateMesh(List<Vector3> points, MaterialSettings settings, long wayId, int levels, BuildingType bType, bool isPart = false)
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

        // Tìm OSMWay và lấy chiều cao tầng nếu có

        m_numFloors = levels > 0 ? levels : UnityEngine.Random.Range(2, 6);
        m_doorDistribution = Mathf.Clamp(Mathf.RoundToInt(UnityEngine.Random.Range(1f, 3f)), 1, 3); // 0=none, 1=random, >1=every N walls
        m_windowDistribution = GetWindowDistribution(bType); // 0=none, 1=random, >1=every N walls
        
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
                        (m_doorDistribution == 1 && UnityEngine.Random.Range(0f, 1f) > 0.9f))
                        && doorCount < m_maxDoors)
                    {
                        isOverlay = true;
                        overlayMesh = doorInstance;
                        overlayMaterialType = 2;
                        overlayMaterial = buildingDoorMat;
                        overlayMatIndex = buildingDoorMatIdx;
                        doorCount++;
                    }
                    else if (m_windowDistribution != 0 && ((m_windowDistribution == 3) ||
                        (m_windowDistribution == 1 && (i+floor)%2 == 0) || (m_windowDistribution == -1 && i%2 == 0)
                        || (m_windowDistribution == 2 && (i%4 != 0))))                    {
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

        float area = CalculateArea(points);
        bool useFlatRoof = IsFlatRoof(area, isPart);

        Mesh roofMesh = useFlatRoof ? GenerateFlatRoofMesh(points) : GenerateRoofMesh(points);
        if (roofMesh != null)
        {
            float topY = m_numFloors * wallInstance.bounds.size.y;
            Matrix4x4 roofMatrix = Matrix4x4.Translate(new Vector3(0, topY, 0));
            
            Material roofMaterial = useFlatRoof && settings.flatRoofMaterial != null ? settings.flatRoofMaterial : settings.roofs.GetRandom();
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

    private static int GetWindowDistribution(BuildingType bType)
    {
        if (bType == BuildingType.VintageTubeHouse) return (UnityEngine.Random.Range(-5, 5) > 0) ? 1 : -1; // random
        if (bType == BuildingType.ModernTubeHouse) return (UnityEngine.Random.Range(-5, 5) > 0) ? 1 : -1; // Random
        if (bType == BuildingType.ModernBuilding) return 3; // all
        if (bType == BuildingType.Educational) return 2; //có cấu trúc
        if (bType == BuildingType.Dormitory) return 2; // Every 2 walls
        if (bType == BuildingType.MallBuilding) return 3; // all
        return 1; // Default to random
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

            List<Vector3> polyVerts = new List<Vector3>();

            for (int v = 0; v < poly.Length; v++)
            {
                // Chuyển đổi: x -> x, z(depth) -> y(height), y -> z
                Vector3 pos = new Vector3(poly[v].x, poly[v].z, poly[v].y);
                verts.Add(pos);
                polyVerts.Add(pos);
                // Dán UV dạng Planar Mapping dựa trên trục X và Z
                uvs.Add(new Vector2(pos.x * uvScale, pos.z * uvScale));
            }

            // Triangulate đa giác (Hỗ trợ đa giác lõm bằng Ear Clipping)
            List<int> localTris = TriangulatePolygon(polyVerts);
            foreach (int triIdx in localTris)
            {
                tris.Add(startIdx + triIdx);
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

    private static List<int> TriangulatePolygon(List<Vector3> polygon)
    {
        var indices = new List<int>();
        if (polygon.Count < 3) return indices;

        var remaining = new List<int>();
        for (int i = 0; i < polygon.Count; i++) remaining.Add(i);

        float area = 0;
        for (int i = 0; i < polygon.Count; i++)
        {
            Vector3 v1 = polygon[i];
            Vector3 v2 = polygon[(i + 1) % polygon.Count];
            area += (v2.x - v1.x) * (v2.z + v1.z);
        }
        bool isCW = area > 0;

        int safety = polygon.Count * 3;
        while (remaining.Count > 2 && safety > 0)
        {
            safety--; bool earFound = false;
            for (int i = 0; i < remaining.Count; i++)
            {
                int prev = (i - 1 + remaining.Count) % remaining.Count;
                int next = (i + 1) % remaining.Count;
                Vector3 a = polygon[remaining[prev]];
                Vector3 b = polygon[remaining[i]];
                Vector3 c = polygon[remaining[next]];

                float cross = (b.x - a.x) * (c.z - a.z) - (b.z - a.z) * (c.x - a.x);
                if (isCW && cross >= 0) continue;
                if (!isCW && cross <= 0) continue;

                bool containsPoint = false;
                for (int j = 0; j < remaining.Count; j++)
                {
                    if (j == prev || j == i || j == next) continue;
                    Vector3 p = polygon[remaining[j]];
                    
                    float d1 = Sign(p, a, b);
                    float d2 = Sign(p, b, c);
                    float d3 = Sign(p, c, a);
                    
                    bool has_neg = (d1 < 0) || (d2 < 0) || (d3 < 0);
                    bool has_pos = (d1 > 0) || (d2 > 0) || (d3 > 0);
                    
                    if (!(has_neg && has_pos)) 
                    { 
                        containsPoint = true; 
                        break; 
                    }
                }

                if (!containsPoint)
                {
                    indices.Add(remaining[prev]);
                    indices.Add(remaining[i]);
                    indices.Add(remaining[next]);
                    remaining.RemoveAt(i);
                    earFound = true; 
                    break;
                }
            }
            if (!earFound) 
            {
                // Fallback in case of degenerate polygons
                for (int i = 1; i < remaining.Count - 1; i++)
                {
                    indices.Add(remaining[0]);
                    indices.Add(remaining[i]);
                    indices.Add(remaining[i + 1]);
                }
                break;
            }
        }
        return indices;
    }

    private static float Sign(Vector3 p1, Vector3 p2, Vector3 p3) 
    {
        return (p1.x - p3.x) * (p2.z - p3.z) - (p2.x - p3.x) * (p1.z - p3.z);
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

    private static bool IsFlatRoof(float area, bool isPart) {
        // Nếu diện tích quá lớn hoặc tạo bởi nhiều part
        return isPart || area > 300f;
    }

    private static Mesh GenerateFlatRoofMesh(List<Vector3> footprint)
    {
        if (footprint == null || footprint.Count < 3) return null;

        List<Vector3> cleanPoints = SimplifyPolygon(footprint);
        if (cleanPoints.Count < 3) return null;

        if (IsClockwise(cleanPoints))
        {
            cleanPoints.Reverse();
        }

        List<int> tris = TriangulatePolygon(cleanPoints);
        if (tris.Count < 3) return null;

        List<Vector3> verts = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        float uvScale = 0.5f;

        for (int i = 0; i < cleanPoints.Count; i++)
        {
            verts.Add(new Vector3(cleanPoints[i].x, 0, cleanPoints[i].z));
            uvs.Add(new Vector2(cleanPoints[i].x * uvScale, cleanPoints[i].z * uvScale));
        }

        Mesh flatRoof = new Mesh();
        flatRoof.name = "FlatRoofMesh";
        flatRoof.vertices = verts.ToArray();
        flatRoof.triangles = tris.ToArray();
        flatRoof.uv = uvs.ToArray();
        flatRoof.RecalculateNormals();
        
        if (flatRoof.normals.Length > 0 && flatRoof.normals[0].y < 0)
        {
            int[] t = flatRoof.triangles;
            for (int i = 0; i < t.Length; i += 3)
            {
                int temp = t[i];
                t[i] = t[i + 2];
                t[i + 2] = temp;
            }
            flatRoof.triangles = t;
            flatRoof.RecalculateNormals();
        }

        flatRoof.RecalculateBounds();
        return flatRoof;
    }

    private static bool IsPointInPolygon(Vector3 point, List<Vector3> polygon)
    {
        if (polygon == null || polygon.Count < 3) return false;

        bool isInside = false;
        int j = polygon.Count - 1;
        
        // Sai số làm tròn cho số float trong Unity để tránh lỗi toán học khi tính toán tọa độ lớn
        const float epsilon = 0.001f; 

        for (int i = 0; i < polygon.Count; i++)
        {
            Vector3 a = polygon[i];
            Vector3 b = polygon[j];

            // 🌟 1. BƯỚC BỔ SUNG: KIỂM TRA ĐIỂM NẰM TRÊN BIÊN (Cạnh AB)
            // Kiểm tra xem point có nằm trong khung giới hạn (Bounding Box) của đoạn AB trên mặt phẳng XZ không
            if (point.z >= Mathf.Min(a.z, b.z) - epsilon && point.z <= Mathf.Max(a.z, b.z) + epsilon &&
                point.x >= Mathf.Min(a.x, b.x) - epsilon && point.x <= Mathf.Max(a.x, b.x) + epsilon)
            {
                // Tính khoảng cách toán học từ điểm tới đoạn thẳng trên mặt phẳng XZ (Sử dụng Cross Product)
                float crossProduct = (point.z - a.z) * (b.x - a.x) - (point.x - a.x) * (b.z - a.z);
                
                // Nếu khoảng cách gần như bằng 0 -> Điểm này nằm CHÍNH XÁC trên biên đa giác
                if (Mathf.Abs(crossProduct) < epsilon)
                {
                    return true; // Ép trả về true ngay lập tức theo yêu cầu!
                }
            }

            // 2. THUẬT TOÁN RAY-CASTING NGUYÊN BẢN (Giữ nguyên cho các điểm nằm hoàn toàn bên trong/ngoài)
            if ((a.z > point.z) != (b.z > point.z) &&
                (point.x < (b.x - a.x) * (point.z - a.z) / (b.z - a.z) + a.x))
            {
                isInside = !isInside;
            }
            
            j = i;
        }
        
        return isInside;
    }
}