using System.Collections.Generic;
using UnityEngine;
using OSMImporter.Data;
using OSMImporter.Geo;

namespace OSMImporter.Generators
{
    public static class BuildingGenerator
    {
        public enum BuildingType { ModernBuilding, VintageTubeHouse, ModernTubeHouse, Dormitory, Educational, MallBuilding }
        public enum RoofType { RedRoof, BlueRoof, ConcreteRoof, TiledRoof }
        public static List<GameObject> Generate(OSMMapData mapData, Transform parent, Material[] wallMaterials, 
            Material[] roofMaterials, float scale = 1f, float minHeight = 6f, float maxHeight = 20f, 
            double globalOriginLat = 181f, double globalOriginLon = 181f, bool globalOriginOverride = false)
        {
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

                float height = Random.Range(minHeight, maxHeight);
                if (way.Tags.TryGetValue("building:levels", out string levelsStr) && int.TryParse(levelsStr, out int levels) && levels > 0)
                    height = levels * 3f;
                else if (way.Tags.TryGetValue("height", out string heightStr) && int.TryParse(heightStr, out int height_val) && height_val > 0)
                    height = height_val;

                float area = CalculateArea(footprint);
                BuildingType type = GetBuildingType(way, area, height);
                // switch (type)
                // {
                //     case BuildingType.ModernBuilding:
                //         Debug.Log($"Building {way.Id} classified as ModernBuilding (Area: {area:F1}, Height: {height:F1})");
                //         break;
                //     case BuildingType.VintageTubeHouse:
                //         Debug.Log($"Building {way.Id} classified as VintageTubeHouse (Area: {area:F1}, Height: {height:F1})");
                //         break;
                //     case BuildingType.Educational:
                //         Debug.Log($"Building {way.Id} classified as Educational (Area: {area:F1}, Height: {height:F1})");
                //         break;
                // }
                GameObject buildingObj = CreateBuildingMesh(way.Id, footprint, height, wallMaterials, roofMaterials, type);
                
                buildingObj.transform.SetParent(parent, false);
                buildingObj.name = $"Building_{way.Id}";
                buildings.Add(buildingObj);
            }
            return buildings;
        }

        private static GameObject CreateBuildingMesh(long wayId, List<Vector3> footprint, float height, Material[] wallMaterials, Material[] roofMaterials, BuildingType type)
        {
            GameObject obj = new GameObject();
            MeshFilter mf = obj.AddComponent<MeshFilter>();
            MeshRenderer mr = obj.AddComponent<MeshRenderer>();
            MeshCollider mc = obj.AddComponent<MeshCollider>();
            Material selectedWallMat, selectedRoofMat;
            switch (type)
            {
                case BuildingType.ModernBuilding:    selectedWallMat = wallMaterials[0]; break;
                case BuildingType.Dormitory:        selectedWallMat = wallMaterials[1]; break;
                case BuildingType.Educational: selectedWallMat = wallMaterials[2]; break;
                case BuildingType.VintageTubeHouse:   selectedWallMat = wallMaterials[3]; break;
                case BuildingType.ModernTubeHouse:   selectedWallMat = wallMaterials[4]; break;
                case BuildingType.MallBuilding:   selectedWallMat = wallMaterials[5]; break;
                default:                       selectedWallMat = wallMaterials[0]; break;
            }
            RoofType roofType = GetRoofType(type);
            switch (roofType)
            {
                case RoofType.RedRoof: selectedRoofMat = roofMaterials[0]; break;
                case RoofType.BlueRoof: selectedRoofMat = roofMaterials[1]; break;
                case RoofType.ConcreteRoof: selectedRoofMat = roofMaterials[2]; break;
                case RoofType.TiledRoof: selectedRoofMat = roofMaterials[3]; break;
                default: selectedRoofMat = roofMaterials[0]; break;
            }
            mr.sharedMaterials = new Material[] { selectedWallMat, selectedRoofMat };
            //Debug.Log($"Creating building {wayId} with type {type}, wall material '{selectedWallMat.name}', roof material '{selectedRoofMat.name}'");
            int n = footprint.Count;
            Mesh mesh = new Mesh { name = $"BuildingMesh_{wayId}" };
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            var wallTriangles = new List<int>();
            var roofTriangles = new List<int>();
            EnsureCCW(footprint);

            // WALLS
            float accumulatedLength = 0f;
            float tileSize = 18f; // giống scale bạn đang dùng
            float padding = 0.001f;

            for (int i = 0; i < n; i++)
            {
                int next = (i + 1) % n;

                Vector3 bl = footprint[i];
                Vector3 br = footprint[next];
                Vector3 tl = bl + Vector3.up * height;
                Vector3 tr = br + Vector3.up * height;

                float wallWidth = Vector3.Distance(bl, br);

                // 👉 UV LIÊN TỤC THEO CHU VI
                float uMin = accumulatedLength / tileSize + padding;
                float uMax = (accumulatedLength + wallWidth) / tileSize - padding;

                float vMin = padding;
                float vMax = (height / tileSize) - padding;

                Vector2 uv0 = new Vector2(uMin, vMin);
                Vector2 uv1 = new Vector2(uMax, vMin);
                Vector2 uv2 = new Vector2(uMin, vMax);
                Vector2 uv3 = new Vector2(uMax, vMax);

                int fIdx = vertices.Count;

                vertices.Add(bl); // 0
                vertices.Add(br); // 1
                vertices.Add(tl); // 2
                vertices.Add(tr); // 3

                uvs.Add(uv0);
                uvs.Add(uv1);
                uvs.Add(uv2);
                uvs.Add(uv3);

                wallTriangles.Add(fIdx);
                wallTriangles.Add(fIdx + 2);
                wallTriangles.Add(fIdx + 1);

                wallTriangles.Add(fIdx + 1);
                wallTriangles.Add(fIdx + 2);
                wallTriangles.Add(fIdx + 3);

                // 👉 cập nhật chiều dài tích lũy
                accumulatedLength += wallWidth;
            }

            // ROOF
            int roofFrontIdx = vertices.Count;
            for (int i = 0; i < n; i++) { Vector3 v = footprint[i] + Vector3.up * height; vertices.Add(v); uvs.Add(new Vector2(v.x * 0.1f, v.z * 0.1f)); }
            int roofBackIdx = vertices.Count;
            for (int i = 0; i < n; i++) { Vector3 v = footprint[i] + Vector3.up * height; vertices.Add(v); uvs.Add(new Vector2(v.x * 0.1f, v.z * 0.1f)); }

            var polyTris = Triangulate(footprint);
            foreach (int idx in polyTris) roofTriangles.Add(roofFrontIdx + idx);
            for (int i = 0; i < polyTris.Count; i += 3) { roofTriangles.Add(roofBackIdx + polyTris[i + 2]); roofTriangles.Add(roofBackIdx + polyTris[i + 1]); roofTriangles.Add(roofBackIdx + polyTris[i]); }

            // FLOOR
            int floorIdx = vertices.Count;
            for (int i = 0; i < n; i++) { vertices.Add(footprint[i]); uvs.Add(new Vector2(footprint[i].x * 0.1f, footprint[i].z * 0.1f)); }
            for (int i = 0; i < polyTris.Count; i += 3) { triangles.Add(floorIdx + polyTris[i + 2]); triangles.Add(floorIdx + polyTris[i + 1]); triangles.Add(floorIdx + polyTris[i]); }

            mesh.SetVertices(vertices); mesh.SetUVs(0, uvs); 
            
            mesh.subMeshCount = 2;
            mesh.SetTriangles(wallTriangles, 0); // Wall dùng Material index 0
            mesh.SetTriangles(roofTriangles, 1); // Roof dùng Material index 1
            
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            mf.sharedMesh = mc.sharedMesh = mesh;
            return obj;
        }

        private static List<int> Triangulate(List<Vector3> polygon)
        {
            var indices = new List<int>();
            var remaining = new List<int>();
            for (int i = 0; i < polygon.Count; i++) remaining.Add(i);

            int safety = polygon.Count * 3;
            while (remaining.Count > 2 && safety > 0)
            {
                safety--; bool earFound = false;
                for (int i = 0; i < remaining.Count; i++)
                {
                    int prev = (i - 1 + remaining.Count) % remaining.Count, next = (i + 1) % remaining.Count;
                    Vector3 a = polygon[remaining[prev]], b = polygon[remaining[i]], c = polygon[remaining[next]];

                    if ((b.x - a.x) * (c.z - a.z) - (b.z - a.z) * (c.x - a.x) <= 0) continue;

                    bool containsPoint = false;
                    for (int j = 0; j < remaining.Count; j++)
                    {
                        if (j == prev || j == i || j == next) continue;
                        float d1 = Sign(polygon[remaining[j]], a, b), d2 = Sign(polygon[remaining[j]], b, c), d3 = Sign(polygon[remaining[j]], c, a);
                        if (!((d1 < 0 || d2 < 0 || d3 < 0) && (d1 > 0 || d2 > 0 || d3 > 0))) { containsPoint = true; break; }
                    }

                    if (!containsPoint)
                    {
                        indices.Add(remaining[prev]); indices.Add(remaining[i]); indices.Add(remaining[next]);
                        remaining.RemoveAt(i); earFound = true; break;
                    }
                }
                if (!earFound) break;
            }
            return indices;
        }

        private static float Sign(Vector3 p1, Vector3 p2, Vector3 p3) => (p1.x - p3.x) * (p2.z - p3.z) - (p2.x - p3.x) * (p1.z - p3.z);
        private static void EnsureCCW(List<Vector3> polygon)
        {
            float area = 0;
            for (int i = 0; i < polygon.Count; i++) area += polygon[i].x * polygon[(i + 1) % polygon.Count].z - polygon[(i + 1) % polygon.Count].x * polygon[i].z;
            if (area < 0) polygon.Reverse();
        }

        private static float CalculateArea(List<Vector3> footprint)
        {
            if (footprint == null || footprint.Count < 3) return 0f;

            float area = 0f;
            int n = footprint.Count;

            for (int i = 0; i < n; i++)
            {
                Vector3 p1 = footprint[i];
                Vector3 p2 = footprint[(i + 1) % n]; // Điểm kế tiếp (vòng lề điểm cuối về điểm đầu)

                // Công thức Shoelace: (x1*z2 - x2*z1)
                area += (p1.x * p2.z) - (p2.x * p1.z);
            }

            // Lấy giá trị tuyệt đối và chia 2
            return Mathf.Abs(area) * 0.5f;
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
                return Random.value < 0.5f ? BuildingType.VintageTubeHouse : BuildingType.ModernTubeHouse;
            }

            if (area > 250f && height > 20f) return BuildingType.ModernBuilding;
            
            return BuildingType.VintageTubeHouse;
        }

        private static RoofType GetRoofType(BuildingType buildingType)
        {
            return buildingType switch
            {
                BuildingType.ModernBuilding => RoofType.ConcreteRoof,
                BuildingType.Educational => RoofType.ConcreteRoof,
                BuildingType.VintageTubeHouse => Random.value < 0.5f ? RoofType.RedRoof : (Random.value < 0.8f ? RoofType.BlueRoof : RoofType.TiledRoof),
                BuildingType.ModernTubeHouse => Random.value < 0.5f ? RoofType.RedRoof : (Random.value < 0.8f ? RoofType.BlueRoof : RoofType.TiledRoof),
                BuildingType.MallBuilding => RoofType.ConcreteRoof,
                BuildingType.Dormitory =>Random.value < 0.5f ? RoofType.RedRoof : (Random.value < 0.8f ? RoofType.BlueRoof : RoofType.ConcreteRoof),
                _ => RoofType.ConcreteRoof,
            };
        }

        public static void CombineBuildingsMultiMaterial(GameObject parentObject)
        {
            if (parentObject == null) return;

            // 1. Dùng Dictionary để nhóm các MeshFilter theo Material
            var materialGroup = new Dictionary<Material, List<CombineInstance>>();
            MeshFilter[] meshFilters = parentObject.GetComponentsInChildren<MeshFilter>();

            foreach (var mf in meshFilters)
            {
                if (mf.transform == parentObject.transform) continue;

                MeshRenderer mr = mf.GetComponent<MeshRenderer>();
                if (mr == null || mf.sharedMesh == null) continue;

                Material[] sharedMats = mr.sharedMaterials;
                for (int sub = 0; sub < mf.sharedMesh.subMeshCount; sub++)
                {
                    Material m = (sub < sharedMats.Length) ? sharedMats[sub] : sharedMats[0];
                    if (m == null) continue;

                    if (!materialGroup.ContainsKey(m))
                        materialGroup[m] = new List<CombineInstance>();

                    CombineInstance ci = new CombineInstance
                    {
                        mesh = mf.sharedMesh,
                        subMeshIndex = sub,
                        transform = parentObject.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix
                    };

                    materialGroup[m].Add(ci);
                }

                mf.gameObject.SetActive(false); // Ẩn các nhà đơn lẻ
            }

            if (materialGroup.Count == 0)
                return;

            // 2. Tạo Mesh mới và gộp theo từng nhóm Material
            Mesh combinedMesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            var finalMaterials = new List<Material>();
            var finalCombine = new CombineInstance[materialGroup.Count];

            int i = 0;
            foreach (var kvp in materialGroup)
            {
                Mesh subMeshCombined = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                subMeshCombined.CombineMeshes(kvp.Value.ToArray(), true, true);

                finalCombine[i] = new CombineInstance
                {
                    mesh = subMeshCombined,
                    transform = Matrix4x4.identity
                };
                finalMaterials.Add(kvp.Key);
                i++;
            }

            combinedMesh.CombineMeshes(finalCombine, false, false);
            combinedMesh.RecalculateNormals();
            combinedMesh.RecalculateBounds();

            MeshFilter parentMF = parentObject.GetComponent<MeshFilter>();
            if (parentMF == null)
                parentMF = parentObject.AddComponent<MeshFilter>();

            MeshRenderer parentMR = parentObject.GetComponent<MeshRenderer>();
            if (parentMR == null)
                parentMR = parentObject.AddComponent<MeshRenderer>();

            if (parentMF == null || parentMR == null)
            {
                Debug.LogError("CombineBuildingsMultiMaterial failed: could not add MeshFilter or MeshRenderer to parent object.");
                return;
            }

            parentMF.sharedMesh = combinedMesh;
            parentMR.sharedMaterials = finalMaterials.ToArray();
            parentObject.SetActive(true);
        }
    }
}
