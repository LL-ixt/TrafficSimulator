using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using AggroBird.StraightSkeleton;
using Unity.Mathematics;
using OSMImporter.Data;
using OSMImporter.Geo;

namespace OSMImporter.Generators
{
    public static class BuildingGenerator
    {
        public enum BuildingType { ModernBuilding, VintageTubeHouse, ModernTubeHouse, Dormitory, Educational, MallBuilding }
        public enum RoofType { RedRoof, BlueRoof, ConcreteRoof, TiledRoof }

        // ── Legacy single-color path (fallback, keeps old scenes working) ─────
        public static List<GameObject> Generate(OSMMapData mapData, Transform parent, Material material, float scale = 1f, float minHeight = 6f, float maxHeight = 20f)
        {
            var buildings = new List<GameObject>();
            double originLat = mapData.Bounds.CenterLat, originLon = mapData.Bounds.CenterLon;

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

                GameObject buildingObj = CreateBuildingMesh(way.Id, footprint, height, material);
                buildingObj.transform.SetParent(parent, false);
                buildingObj.name = $"Building_{way.Id}";
                buildings.Add(buildingObj);
            }
            return buildings;
        }

        // ── Textured path via material profile (ported from reduced) ──────────
        // Road texturing intentionally excluded — only buildings get textures.
        public static List<GameObject> Generate(OSMMapData mapData, Transform parent, BuildingMaterialProfileAsset profile, float scale = 1f, float minHeight = 6f, float maxHeight = 20f, Material fallbackMaterial = null)
        {
            // Resolve wall/roof arrays from profile (union of all 6 styles).
            // Falls back to legacy single material when profile is missing/empty.
            var wallMats = new List<Material>();
            var roofMats = new List<Material>();
            if (profile != null)
            {
                foreach (var s in new[] { profile.vintageTubeHouse, profile.modernTubeHouse, profile.modernBuilding, profile.educational, profile.dormitory, profile.mallBuilding })
                {
                    if (s == null) continue;
                    if (s.walls?.materials != null) wallMats.AddRange(s.walls.materials);
                    if (s.roofs?.materials != null) roofMats.AddRange(s.roofs.materials);
                    if (s.flatRoofMaterial != null && !roofMats.Contains(s.flatRoofMaterial)) roofMats.Add(s.flatRoofMaterial);
                }
                if (profile.wallMaterials != null) foreach (var m in profile.wallMaterials) if (m != null && !wallMats.Contains(m)) wallMats.Add(m);
                if (profile.flatRoofMaterial != null && !roofMats.Contains(profile.flatRoofMaterial)) roofMats.Add(profile.flatRoofMaterial);
            }

            if (wallMats.Count >= 6 && roofMats.Count >= 4)
                return Generate(mapData, parent, wallMats.ToArray(), roofMats.ToArray(), scale, minHeight, maxHeight);

            // Per-type path: pick wall/roof from the matching style so each
            // building type keeps its own look even with few materials.
            if (profile != null && (wallMats.Count > 0 || roofMats.Count > 0))
                return GenerateWithProfile(mapData, parent, profile, scale, minHeight, maxHeight, fallbackMaterial);

            Debug.LogWarning("[BuildingGenerator] Profile has no usable wall/roof materials — using fallback color material.");
            return Generate(mapData, parent, fallbackMaterial, scale, minHeight, maxHeight);
        }

        public static List<GameObject> GenerateWithProfile(OSMMapData mapData, Transform parent, BuildingMaterialProfileAsset profile, float scale = 1f, float minHeight = 6f, float maxHeight = 20f, Material fallbackMaterial = null)
        {
            var buildings = new List<GameObject>();
            double originLat = mapData.Bounds.CenterLat, originLon = mapData.Bounds.CenterLon;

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
                else if (way.Tags.TryGetValue("height", out string heightStr) && float.TryParse(heightStr, out float hVal) && hVal > 0)
                    height = hVal;

                float area = CalculateArea(footprint);
                BuildingType type = GetBuildingType(way, area, height);
                var settings = profile.GetSettings(type);
                bool useFlatRoof = IsFlatRoof(area);
                Material wallMat = settings?.walls?.GetRandom() ?? fallbackMaterial;
                Material roofMat = useFlatRoof
                    ? (settings?.flatRoofMaterial ?? settings?.roofs?.GetRandom() ?? fallbackMaterial)
                    : (settings?.roofs?.GetRandom() ?? settings?.flatRoofMaterial ?? fallbackMaterial);
                if (wallMat == null || roofMat == null)
                {
                    if (fallbackMaterial == null) continue;
                    wallMat ??= fallbackMaterial;
                    roofMat ??= fallbackMaterial;
                }
                float roofHeight = UnityEngine.Random.Range(1f, 10f);

                GameObject buildingObj = CreateBuildingMeshTextured(way.Id, footprint, height, wallMat, roofMat, roofHeight, useFlatRoof);
                buildingObj.transform.SetParent(parent, false);
                buildingObj.name = $"Building_{way.Id}_{type}";
                buildings.Add(buildingObj);
            }
            return buildings;
        }

        // ── Textured path via explicit wall/roof arrays (ported from reduced) ─
        public static List<GameObject> Generate(OSMMapData mapData, Transform parent, Material[] wallMaterials,
            Material[] roofMaterials, float scale = 1f, float minHeight = 6f, float maxHeight = 20f)
        {
            var buildings = new List<GameObject>();
            double originLat = mapData.Bounds.CenterLat, originLon = mapData.Bounds.CenterLon;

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
                else if (way.Tags.TryGetValue("height", out string heightStr) && int.TryParse(heightStr, out int heightVal) && heightVal > 0)
                    height = heightVal;

                float area = CalculateArea(footprint);
                BuildingType type = GetBuildingType(way, area, height);
                GameObject buildingObj = CreateBuildingMesh(way.Id, footprint, height, wallMaterials, roofMaterials, type);

                buildingObj.transform.SetParent(parent, false);
                buildingObj.name = $"Building_{way.Id}_{type}";
                buildings.Add(buildingObj);
            }
            return buildings;
        }

        private static GameObject CreateBuildingMesh(long wayId, List<Vector3> footprint, float height, Material material)
        {
            GameObject obj = new GameObject();
            MeshFilter mf = obj.AddComponent<MeshFilter>();
            MeshRenderer mr = obj.AddComponent<MeshRenderer>();
            MeshCollider mc = obj.AddComponent<MeshCollider>();
            mr.sharedMaterial = material;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            mr.receiveShadows = true;

            int n = footprint.Count;
            Mesh mesh = new Mesh { name = $"BuildingMesh_{wayId}" };
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();

            EnsureCCW(footprint);

            // WALLS
            for (int i = 0; i < n; i++)
            {
                int next = (i + 1) % n;
                Vector3 bl = footprint[i], br = footprint[next];
                Vector3 tl = bl + Vector3.up * height, tr = br + Vector3.up * height;
                float wallWidth = Vector3.Distance(bl, br);
                Vector2 uv0 = new Vector2(0, 0), uv1 = new Vector2(wallWidth / 5f, 0), uv2 = new Vector2(0, height / 3f), uv3 = new Vector2(wallWidth / 5f, height / 3f);

                int fIdx = vertices.Count;
                vertices.Add(bl); vertices.Add(br); vertices.Add(tl); vertices.Add(tr);
                uvs.Add(uv0); uvs.Add(uv1); uvs.Add(uv2); uvs.Add(uv3);
                triangles.Add(fIdx); triangles.Add(fIdx + 2); triangles.Add(fIdx + 1);
                triangles.Add(fIdx + 1); triangles.Add(fIdx + 2); triangles.Add(fIdx + 3);

                int bIdx = vertices.Count;
                vertices.Add(bl); vertices.Add(br); vertices.Add(tl); vertices.Add(tr);
                uvs.Add(uv0); uvs.Add(uv1); uvs.Add(uv2); uvs.Add(uv3);
                triangles.Add(bIdx); triangles.Add(bIdx + 1); triangles.Add(bIdx + 2);
                triangles.Add(bIdx + 1); triangles.Add(bIdx + 3); triangles.Add(bIdx + 2);
            }

            // ROOF
            int roofFrontIdx = vertices.Count;
            for (int i = 0; i < n; i++) { Vector3 v = footprint[i] + Vector3.up * height; vertices.Add(v); uvs.Add(new Vector2(v.x * 0.1f, v.z * 0.1f)); }
            int roofBackIdx = vertices.Count;
            for (int i = 0; i < n; i++) { Vector3 v = footprint[i] + Vector3.up * height; vertices.Add(v); uvs.Add(new Vector2(v.x * 0.1f, v.z * 0.1f)); }

            var polyTris = Triangulate(footprint);
            foreach (int idx in polyTris) triangles.Add(roofFrontIdx + idx);
            for (int i = 0; i < polyTris.Count; i += 3) { triangles.Add(roofBackIdx + polyTris[i + 2]); triangles.Add(roofBackIdx + polyTris[i + 1]); triangles.Add(roofBackIdx + polyTris[i]); }

            // FLOOR
            int floorIdx = vertices.Count;
            for (int i = 0; i < n; i++) { vertices.Add(footprint[i]); uvs.Add(new Vector2(footprint[i].x * 0.1f, footprint[i].z * 0.1f)); }
            for (int i = 0; i < polyTris.Count; i += 3) { triangles.Add(floorIdx + polyTris[i + 2]); triangles.Add(floorIdx + polyTris[i + 1]); triangles.Add(floorIdx + polyTris[i]); }

            mesh.SetVertices(vertices); mesh.SetUVs(0, uvs); mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            mf.sharedMesh = mc.sharedMesh = mesh;
            ApplyBuildingTint(mr, wayId);
            return obj;
        }

        // Two-material variant: submesh 0 = walls, submesh 1 = roof.
        private static GameObject CreateBuildingMesh(long wayId, List<Vector3> footprint, float height, Material[] wallMaterials, Material[] roofMaterials, BuildingType type)
        {
            Material selectedWallMat = wallMaterials != null && wallMaterials.Length > 0 ? wallMaterials[0] : null;
            Material selectedRoofMat = roofMaterials != null && roofMaterials.Length > 0 ? roofMaterials[0] : null;
            if (wallMaterials != null && wallMaterials.Length >= 6)
            {
                selectedWallMat = type switch
                {
                    BuildingType.ModernBuilding => wallMaterials[0],
                    BuildingType.Dormitory => wallMaterials[1],
                    BuildingType.Educational => wallMaterials[2],
                    BuildingType.VintageTubeHouse => wallMaterials[3],
                    BuildingType.ModernTubeHouse => wallMaterials[4],
                    BuildingType.MallBuilding => wallMaterials[5],
                    _ => wallMaterials[0],
                };
            }
            if (roofMaterials != null && roofMaterials.Length >= 4)
            {
                RoofType roofType = GetRoofType(type);
                selectedRoofMat = roofType switch
                {
                    RoofType.RedRoof => roofMaterials[0],
                    RoofType.BlueRoof => roofMaterials[1],
                    RoofType.ConcreteRoof => roofMaterials[2],
                    RoofType.TiledRoof => roofMaterials[3],
                    _ => roofMaterials[0],
                };
            }
            float area = CalculateArea(footprint);
            return CreateBuildingMeshTextured(wayId, footprint, height, selectedWallMat, selectedRoofMat, UnityEngine.Random.Range(1f, 10f), IsFlatRoof(area));
        }

        private static GameObject CreateBuildingMeshTextured(long wayId, List<Vector3> footprint, float height, Material wallMat, Material roofMat, float roofHeight = 2f, bool useFlatRoof = true)
        {
            GameObject obj = new GameObject();
            MeshFilter mf = obj.AddComponent<MeshFilter>();
            MeshRenderer mr = obj.AddComponent<MeshRenderer>();
            MeshCollider mc = obj.AddComponent<MeshCollider>();
            mr.sharedMaterials = new Material[] { wallMat, roofMat };
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            mr.receiveShadows = true;

            int n = footprint.Count;
            Mesh mesh = new Mesh { name = $"BuildingMesh_{wayId}" };
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var wallTriangles = new List<int>();
            var roofTriangles = new List<int>();
            EnsureCCW(footprint);

            // WALLS — continuous UV along perimeter so brick courses don't break at corners
            float accumulatedLength = 0f;
            float tileSize = 18f;
            float padding = 0.001f;

            for (int i = 0; i < n; i++)
            {
                int next = (i + 1) % n;

                Vector3 bl = footprint[i];
                Vector3 br = footprint[next];
                Vector3 tl = bl + Vector3.up * height;
                Vector3 tr = br + Vector3.up * height;

                float wallWidth = Vector3.Distance(bl, br);

                float uMin = accumulatedLength / tileSize + padding;
                float uMax = (accumulatedLength + wallWidth) / tileSize - padding;

                float vMin = padding;
                float vMax = (height / tileSize) - padding;

                Vector2 uv0 = new Vector2(uMin, vMin);
                Vector2 uv1 = new Vector2(uMax, vMin);
                Vector2 uv2 = new Vector2(uMin, vMax);
                Vector2 uv3 = new Vector2(uMax, vMax);

                int fIdx = vertices.Count;

                vertices.Add(bl);
                vertices.Add(br);
                vertices.Add(tl);
                vertices.Add(tr);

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

                accumulatedLength += wallWidth;
            }

            // ROOF — pitched skeleton roof (reduced/BuildingMaker) or flat cap for big footprints.
            // Skeleton verts are world-XZ with y = 0 at eaves .. roofHeight at ridges; lift by wall height.
            var polyTris = Triangulate(footprint);
            Mesh skeletonRoof = !useFlatRoof ? GenerateRoofMesh(footprint, roofHeight) : null;
            if (skeletonRoof != null)
            {
                int baseIdx = vertices.Count;
                foreach (Vector3 v in skeletonRoof.vertices)
                {
                    vertices.Add(new Vector3(v.x, v.y + height, v.z));
                }
                foreach (Vector2 uv in skeletonRoof.uv) uvs.Add(uv);
                foreach (int t in skeletonRoof.triangles) roofTriangles.Add(baseIdx + t);
                Object.DestroyImmediate(skeletonRoof);
            }
            else
            {
                int roofFrontIdx = vertices.Count;
                for (int i = 0; i < n; i++) { Vector3 v = footprint[i] + Vector3.up * height; vertices.Add(v); uvs.Add(new Vector2(v.x * 0.1f, v.z * 0.1f)); }
                int roofBackIdx = vertices.Count;
                for (int i = 0; i < n; i++) { Vector3 v = footprint[i] + Vector3.up * height; vertices.Add(v); uvs.Add(new Vector2(v.x * 0.1f, v.z * 0.1f)); }

                foreach (int idx in polyTris) roofTriangles.Add(roofFrontIdx + idx);
                for (int i = 0; i < polyTris.Count; i += 3) { roofTriangles.Add(roofBackIdx + polyTris[i + 2]); roofTriangles.Add(roofBackIdx + polyTris[i + 1]); roofTriangles.Add(roofBackIdx + polyTris[i]); }
            }

            // FLOOR (merged into roof submesh — invisible from outside)
            int floorIdx = vertices.Count;
            for (int i = 0; i < n; i++) { vertices.Add(footprint[i]); uvs.Add(new Vector2(footprint[i].x * 0.1f, footprint[i].z * 0.1f)); }
            for (int i = 0; i < polyTris.Count; i += 3) { roofTriangles.Add(floorIdx + polyTris[i + 2]); roofTriangles.Add(floorIdx + polyTris[i + 1]); roofTriangles.Add(floorIdx + polyTris[i]); }

            mesh.SetVertices(vertices); mesh.SetUVs(0, uvs);

            mesh.subMeshCount = 2;
            mesh.SetTriangles(wallTriangles, 0);
            mesh.SetTriangles(roofTriangles, 1);

            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            mf.sharedMesh = mc.sharedMesh = mesh;
            ApplyBuildingTint(mr, wayId);
            return obj;
        }

        // ── Architectural Wall Tints & Edge Differentiation ───────────────────
        private static readonly Color[] WALL_TINTS = new Color[]
        {
            new Color(1.00f, 1.00f, 1.00f), // Crisp White
            new Color(0.93f, 0.91f, 0.86f), // Warm Off-White / Cream
            new Color(0.89f, 0.87f, 0.82f), // Pale Sandstone / Beige
            new Color(0.87f, 0.89f, 0.92f), // Architectural Light Gray
            new Color(0.94f, 0.90f, 0.82f), // Soft Ochre / Pale Yellow
            new Color(0.84f, 0.86f, 0.88f), // Modern Concrete Cool Tint
            new Color(0.95f, 0.92f, 0.89f), // Ivory
            new Color(0.88f, 0.85f, 0.81f)  // Light Warm Stone
        };

        private static void ApplyBuildingTint(MeshRenderer mr, long wayId)
        {
            if (mr == null) return;
            int tintIndex = (int)((ulong)System.Math.Abs(wayId) % (ulong)WALL_TINTS.Length);
            Color tint = WALL_TINTS[tintIndex];

            var mpb = new MaterialPropertyBlock();
            mr.GetPropertyBlock(mpb, 0); // Apply to Submesh 0 (Walls)
            mpb.SetColor("_BaseColor", tint);
            mpb.SetColor("_Color", tint);
            mr.SetPropertyBlock(mpb, 0);
        }

        // ── Pitched skeleton roofs (ported from reduced/BuildingMaker) ─────────
        // Straight-skeleton over the footprint: eaves at y=0, ridges up to roofHeight.
        private static bool IsFlatRoof(float area)
        {
            // Big footprints (mall/school blocks) keep a flat cap like the reference.
            return area > 300f;
        }

        private static Mesh GenerateRoofMesh(List<Vector3> footprint, float roofHeight)
        {
            if (footprint == null || footprint.Count < 3) return null;

            try
            {
                List<Vector3> cleanPoints = SimplifyPolygon(footprint);
                if (cleanPoints == null || cleanPoints.Count < 3) return null;
                if (!IsClockwise(cleanPoints)) cleanPoints.Reverse();
                if (cleanPoints.Count < 3) return null;

                float2[] footprint2D = cleanPoints.Select(p => new float2(p.x, p.z)).ToArray();

                var generator = new StraightSkeletonGenerator();
                var output = new StraightSkeletonOutput();
                generator.Generate(footprint2D, output, roofHeight);

                return BuildMeshFromOutput(output);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[BuildingGenerator] Skeleton roof failed, using flat cap: {e.Message}");
                return null;
            }
        }

        private static Mesh BuildMeshFromOutput(StraightSkeletonOutput output)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            var uvs = new List<Vector2>();

            float uvScale = 0.5f;

            for (int i = 0; i < output.TotalPolygonCount; i++)
            {
                var poly = output[i];
                int startIdx = verts.Count;

                var polyVerts = new List<Vector3>();
                for (int v = 0; v < poly.Length; v++)
                {
                    // x -> x, depth(z) -> height(y), y -> z
                    Vector3 pos = new Vector3(poly[v].x, poly[v].z, poly[v].y);
                    verts.Add(pos);
                    polyVerts.Add(pos);
                    uvs.Add(new Vector2(pos.x * uvScale, pos.z * uvScale));
                }

                List<int> localTris = TriangulatePolygon(polyVerts);
                foreach (int triIdx in localTris) tris.Add(startIdx + triIdx);
            }

            if (verts.Count < 3 || tris.Count < 3) return null;

            Mesh roofMesh = new Mesh { name = "RoofMesh" };
            roofMesh.vertices = verts.ToArray();
            roofMesh.triangles = tris.ToArray();
            roofMesh.uv = uvs.ToArray();
            roofMesh.RecalculateNormals();
            roofMesh.RecalculateBounds();
            return roofMesh;
        }

        private static List<Vector3> SimplifyPolygon(List<Vector3> points)
        {
            if (points.Count < 3) return points;
            var simplified = new List<Vector3>();

            for (int i = 0; i < points.Count; i++)
            {
                Vector3 prev = points[(i + points.Count - 1) % points.Count];
                Vector3 curr = points[i];
                Vector3 next = points[(i + 1) % points.Count];

                Vector3 dir1 = (curr - prev).normalized;
                Vector3 dir2 = (next - curr).normalized;

                if (Vector3.Angle(dir1, dir2) > 0.1f) simplified.Add(curr);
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

        // Winding-aware ear clipping (handles skeleton faces of either winding).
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

                        if (!(has_neg && has_pos)) { containsPoint = true; break; }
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
                Vector3 p2 = footprint[(i + 1) % n];
                area += (p1.x * p2.z) - (p2.x * p1.z);
            }
            return Mathf.Abs(area) * 0.5f;
        }

        private static BuildingType GetBuildingType(OSMWay way, float area, float height)
        {
            if (way.Tags.ContainsKey("building") && way.Tags["building"].Contains("university")) return BuildingType.Educational;
            if (way.Tags.ContainsKey("building") && way.Tags["building"].Contains("dormitory")) return BuildingType.Dormitory;
            if (way.Tags.ContainsKey("building") && way.Tags["building"].Contains("commercial")) return BuildingType.MallBuilding;
            if (way.Tags.ContainsKey("building") && way.Tags["building"].Contains("restaurant")) return BuildingType.MallBuilding;
            if (way.Tags.ContainsKey("building") && way.Tags["building"].Contains("museum")) return BuildingType.MallBuilding;

            if (area < 120f && height > 9f)
                return UnityEngine.Random.value < 0.5f ? BuildingType.VintageTubeHouse : BuildingType.ModernTubeHouse;

            if (area > 250f && height > 20f) return BuildingType.ModernBuilding;

            return BuildingType.VintageTubeHouse;
        }

        private static RoofType GetRoofType(BuildingType buildingType)
        {
            return buildingType switch
            {
                BuildingType.ModernBuilding => RoofType.ConcreteRoof,
                BuildingType.Educational => RoofType.ConcreteRoof,
                BuildingType.VintageTubeHouse => UnityEngine.Random.value < 0.5f ? RoofType.RedRoof : (UnityEngine.Random.value < 0.8f ? RoofType.BlueRoof : RoofType.TiledRoof),
                BuildingType.ModernTubeHouse => UnityEngine.Random.value < 0.5f ? RoofType.RedRoof : (UnityEngine.Random.value < 0.8f ? RoofType.BlueRoof : RoofType.TiledRoof),
                BuildingType.MallBuilding => RoofType.ConcreteRoof,
                BuildingType.Dormitory => UnityEngine.Random.value < 0.5f ? RoofType.RedRoof : (UnityEngine.Random.value < 0.8f ? RoofType.BlueRoof : RoofType.ConcreteRoof),
                _ => RoofType.ConcreteRoof,
            };
        }

        public static void CombineBuildingsMultiMaterial(GameObject parentObject)
        {
            if (parentObject == null) return;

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

                mf.gameObject.SetActive(false);
            }

            if (materialGroup.Count == 0)
                return;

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
