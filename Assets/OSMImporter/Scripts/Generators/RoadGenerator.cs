using System.Collections.Generic;
using UnityEngine;
using Unity.AI.Navigation;
using UnityEngine.AI;
using OSMImporter.Data;
using OSMImporter.Geo;
using OSMImporter.Traffic;

namespace OSMImporter.Generators
{
    public static class RoadGenerator
    {
        // Kích thước chuẩn cho vạch kẻ đường (Road marking dimensions)
        private const float DashLength = 3.5f;
        private const float DashGap = 4.5f;
        private const float DashWidth = 0.35f;
        private const float EdgeLineWidth = 0.25f;
        private const float StopBarThickness = 0.45f;
        private const float RoadMarkingHeight = 0.06f;

        private static readonly HashSet<string> DrivableRoadTypes = new HashSet<string>
        {
            "motorway", "trunk", "primary", "secondary", "tertiary",
            "unclassified", "residential", "living_street", "motorway_link",
            "trunk_link", "primary_link", "secondary_link", "tertiary_link"
        };

        private static readonly Dictionary<string, float> DefaultRoadWidths = new Dictionary<string, float>
        {
            { "motorway",       12f }, { "trunk",          10f },
            { "primary",         8f }, { "secondary",       7f },
            { "tertiary",        6f }, { "residential",     5f },
            { "service",         3f }, { "footway",         2f },
            { "pedestrian",      3f }, { "path",            1.5f },
            { "cycleway",        2f }, { "living_street",   4f },
            { "unclassified",    5f },
            { "motorway_link",   6f }, { "trunk_link",      5.5f },
            { "primary_link",    5f }, { "secondary_link",  4.5f },
            { "tertiary_link",   4f }
        };

        #region Internal Data Structures

        private class BranchInfo
        {
            public long WayId;
            public string HighwayType;
            public bool IsWayStart;   // True if this branch starts at node 0 and goes forward
            public bool IsWayEnd;     // True if this branch ends at node N-1
            public bool IsInterior;   // True if node is an interior node along the way (0 < i < N-1)
            public bool IsGoingForward; // True if branch goes towards i+1, False if towards i-1
            public int NodeIndex;
            public Vector3 Direction; // Normalized direction pointing AWAY from junction
            public float RoadWidth;
            public float HalfWidth;
            public float SegmentLength;

            public float Azimuth;     // Polar angle in XZ plane: Atan2(Direction.z, Direction.x)

            public bool IsThroughCorridor = false;
            public float Setback = 0f;
            public Vector3 StopPoint;

            // Corner fillet info
            public bool HasLeftTurn = false;
            public Vector3 LeftTangentPoint;
            public float LeftCutoff = 0f;

            public bool HasRightTurn = false;
            public Vector3 RightTangentPoint;
            public float RightCutoff = 0f;

            public Vector3 RightDir => new Vector3(Direction.z, 0f, -Direction.x).normalized;
        }

        private class CornerFillet
        {
            public List<Vector3> Points = new List<Vector3>();
        }

        private class JunctionData
        {
            public long NodeId;
            public Vector3 Position;
            public List<BranchInfo> Branches = new List<BranchInfo>();
            public BranchInfo PrimaryThrough1 = null;
            public BranchInfo PrimaryThrough2 = null;
            public float MaxThroughWidth = 0f;
            public Vector3 ThroughDirection = Vector3.forward;

            public List<CornerFillet> Fillets = new List<CornerFillet>();
        }

        #endregion

        public static List<GameObject> Generate(
            OSMMapData mapData,
            Transform parent,
            Material material,
            float scale = 1f,
            float widthMultiplier = 1f,
            Material dashedCenterMaterial = null,
            Material whiteEdgeMaterial = null)
        {
            var roads = new List<GameObject>();
            var highways = mapData.GetHighways();
            double originLat = mapData.Bounds.CenterLat;
            double originLon = mapData.Bounds.CenterLon;

            dashedCenterMaterial ??= CreateRoadMarkingMaterial(new Color(1f, 0.85f, 0f, 1f));
            whiteEdgeMaterial ??= CreateRoadMarkingMaterial(Color.white);

            // 1. Phân tích tọa độ và độ rộng từng way
            var wayPositionsMap = new Dictionary<long, List<Vector3>>();
            var wayWidthMap = new Dictionary<long, float>();

            foreach (var way in highways)
            {
                var positions = new List<Vector3>();
                foreach (long nodeRef in way.NodeRefs)
                {
                    if (mapData.Nodes.TryGetValue(nodeRef, out OSMNode node))
                        positions.Add(MercatorProjection.LatLonToUnityCorrected(node.Latitude, node.Longitude, originLat, originLon, scale));
                }
                if (positions.Count < 2) continue;

                float width = DefaultRoadWidths.TryGetValue(way.HighwayType, out float w) ? w : 4f;
                float baseW = width * widthMultiplier;

                wayPositionsMap[way.Id] = positions;
                wayWidthMap[way.Id] = baseW;
            }

            // 2. Phân tích mạng lưới giao lộ theo kiến trúc RoadArchitect
            var junctionMap = AnalyzeJunctions(highways, mapData, wayPositionsMap, wayWidthMap, originLat, originLon, scale);

            // 3. Sinh mesh mặt đường (Road Mesh) và vạch kẻ (Road Markings)
            var stopBarVertices = new List<Vector3>();
            var stopBarUVs = new List<Vector2>();
            var stopBarTriangles = new List<int>();

            foreach (var way in highways)
            {
                if (!wayPositionsMap.TryGetValue(way.Id, out var positions) || positions.Count < 2)
                    continue;

                float baseW = wayWidthMap[way.Id];
                float sidewalkW = baseW * RoadUtility.SidewalkRatio;
                float halfMeshWidth = (baseW + 2f * sidewalkW) / 2f;

                // Tạo mesh mặt đường nhựa
                GameObject roadObj = CreateRoadMesh(way.Id, positions, halfMeshWidth, material);
                roadObj.transform.SetParent(parent, false);
                roadObj.name = $"Road_{way.Id}_{way.HighwayType}";
                roads.Add(roadObj);

                // Vẽ vạch kẻ đường cho đường có độ rộng >= 4m
                if (baseW >= 4f)
                {
                    // Lấy polyline đã cắt lùi tại các điểm dừng trước ngã tư
                    var markingPoints = PrepareMarkingPoints(way, positions, junctionMap, stopBarVertices, stopBarUVs, stopBarTriangles);

                    if (markingPoints != null && markingPoints.Count >= 2)
                    {
                        // Vạch tim đường nét đứt (vàng)
                        GameObject centerLine = CreateDashedRoadMarkers(
                            way.Id, markingPoints, 0f, DashWidth, DashLength, DashGap, dashedCenterMaterial);
                        if (centerLine != null)
                        {
                            centerLine.transform.SetParent(roadObj.transform, false);
                            centerLine.transform.localPosition = new Vector3(0f, RoadMarkingHeight, 0f);
                        }

                        // Vạch mép đường (trắng nét liền) hai bên lề đường:
                        // Tự động mở miệng giao lộ (không chắn ngang họng rẽ) và nối vào các góc bo cua
                        float edgeOffset = baseW * 0.5f;
                        var leftSegments = BuildEdgeLineSegments(way, positions, -edgeOffset, junctionMap, isLeftEdge: true);
                        var rightSegments = BuildEdgeLineSegments(way, positions, edgeOffset, junctionMap, isLeftEdge: false);

                        if (leftSegments != null && leftSegments.Count > 0)
                        {
                            GameObject leftEdge = CreateSolidRoadMarkers($"EdgeLineL_{way.Id}", leftSegments, EdgeLineWidth, whiteEdgeMaterial);
                            if (leftEdge != null)
                            {
                                leftEdge.transform.SetParent(roadObj.transform, false);
                                leftEdge.transform.localPosition = new Vector3(0f, RoadMarkingHeight, 0f);
                            }
                        }

                        if (rightSegments != null && rightSegments.Count > 0)
                        {
                            GameObject rightEdge = CreateSolidRoadMarkers($"EdgeLineR_{way.Id}", rightSegments, EdgeLineWidth, whiteEdgeMaterial);
                            if (rightEdge != null)
                            {
                                rightEdge.transform.SetParent(roadObj.transform, false);
                                rightEdge.transform.localPosition = new Vector3(0f, RoadMarkingHeight, 0f);
                            }
                        }
                    }
                }
            }

            // 4. Sinh cụm Corner Fillets (Bo góc lượn cong mềm mại quanh các góc cua ngã ba, ngã tư)
            var allFilletSegments = new List<List<Vector3>>();
            foreach (var jData in junctionMap.Values)
            {
                foreach (var f in jData.Fillets)
                {
                    if (f.Points != null && f.Points.Count >= 2)
                    {
                        allFilletSegments.Add(f.Points);
                    }
                }
            }

            if (allFilletSegments.Count > 0)
            {
                GameObject filletsObj = CreateSolidRoadMarkers("Road_CornerFillets", allFilletSegments, EdgeLineWidth, whiteEdgeMaterial);
                if (filletsObj != null)
                {
                    filletsObj.transform.SetParent(parent, false);
                    filletsObj.transform.localPosition = new Vector3(0f, RoadMarkingHeight + 0.02f, 0f);
                }
            }

            // 5. Sinh cụm Stop Bars (Vạch dừng xe vuông góc ngang lối vào ngã tư)
            if (stopBarVertices.Count > 0)
            {
                GameObject stopBarsObj = new GameObject("Road_StopBars");
                stopBarsObj.transform.SetParent(parent, false);
                stopBarsObj.transform.localPosition = new Vector3(0f, RoadMarkingHeight + 0.02f, 0f);

                MeshFilter mf = stopBarsObj.AddComponent<MeshFilter>();
                MeshRenderer mr = stopBarsObj.AddComponent<MeshRenderer>();
                mr.sharedMaterial = whiteEdgeMaterial;
                mr.receiveShadows = false;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

                Mesh mesh = new Mesh { name = "Road_StopBars" };
                mesh.SetVertices(stopBarVertices);
                mesh.SetUVs(0, stopBarUVs);
                mesh.SetTriangles(stopBarTriangles, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                mf.sharedMesh = mesh;
            }

            // 5. Nướng NavMesh bề mặt
            GameObject navObj = new GameObject("Road_NavMeshSurface");
            navObj.transform.SetParent(parent, false);
            NavMeshSurface surface = navObj.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.Children;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.BuildNavMesh();

            return roads;
        }

        #region Junction Analysis & RoadArchitect Logic

        private static Dictionary<long, JunctionData> AnalyzeJunctions(
            List<OSMWay> highways,
            OSMMapData mapData,
            Dictionary<long, List<Vector3>> wayPositionsMap,
            Dictionary<long, float> wayWidthMap,
            double originLat,
            double originLon,
            float scale)
        {
            var rawBranches = new Dictionary<long, List<BranchInfo>>();

            foreach (var way in highways)
            {
                if (!DrivableRoadTypes.Contains(way.HighwayType))
                    continue;

                if (!wayPositionsMap.TryGetValue(way.Id, out var positions) || positions.Count < 2)
                    continue;

                float roadW = wayWidthMap[way.Id];
                float halfW = roadW * 0.5f;
                int count = way.NodeRefs.Count;

                for (int i = 0; i < count; i++)
                {
                    long nodeId = way.NodeRefs[i];
                    if (!rawBranches.TryGetValue(nodeId, out var list))
                    {
                        list = new List<BranchInfo>();
                        rawBranches[nodeId] = list;
                    }

                    bool isStart = (i == 0);
                    bool isEnd = (i == count - 1);
                    bool isInterior = (!isStart && !isEnd);

                    if (i > 0)
                    {
                        Vector3 dir = (positions[i - 1] - positions[i]);
                        float len = dir.magnitude;
                        if (len > 0.05f)
                        {
                            list.Add(new BranchInfo
                            {
                                WayId = way.Id,
                                HighwayType = way.HighwayType,
                                IsWayStart = false,
                                IsWayEnd = isEnd,
                                IsInterior = isInterior,
                                IsGoingForward = false,
                                NodeIndex = i,
                                Direction = dir / len,
                                RoadWidth = roadW,
                                HalfWidth = halfW,
                                SegmentLength = len
                            });
                        }
                    }

                    if (i < count - 1)
                    {
                        Vector3 dir = (positions[i + 1] - positions[i]);
                        float len = dir.magnitude;
                        if (len > 0.05f)
                        {
                            list.Add(new BranchInfo
                            {
                                WayId = way.Id,
                                HighwayType = way.HighwayType,
                                IsWayStart = isStart,
                                IsWayEnd = false,
                                IsInterior = isInterior,
                                IsGoingForward = true,
                                NodeIndex = i,
                                Direction = dir / len,
                                RoadWidth = roadW,
                                HalfWidth = halfW,
                                SegmentLength = len
                            });
                        }
                    }
                }
            }

            var junctions = new Dictionary<long, JunctionData>();

            foreach (var kvp in rawBranches)
            {
                var branches = kvp.Value;
                if (branches.Count < 2) continue;

                // Nút giao thực sự: có >= 3 nhánh, hoặc 2 nhánh gặp nhau ở góc rẽ
                bool isJunction = false;
                if (branches.Count >= 3)
                {
                    isJunction = true;
                }
                else if (branches.Count == 2)
                {
                    if (Vector3.Dot(branches[0].Direction, branches[1].Direction) > -0.75f)
                    {
                        isJunction = true;
                    }
                }

                if (!isJunction) continue;
                if (!mapData.Nodes.TryGetValue(kvp.Key, out OSMNode osmNode)) continue;

                Vector3 junctionPos = MercatorProjection.LatLonToUnityCorrected(
                    osmNode.Latitude, osmNode.Longitude, originLat, originLon, scale);

                var jData = new JunctionData
                {
                    NodeId = kvp.Key,
                    Position = junctionPos,
                    Branches = branches
                };

                // Xác định trục đường chính chạy thẳng qua nút giao (Through Corridor)
                // Ưu tiên 1: Cách đường đi qua nút với vai trò là điểm giữa (IsInterior)
                BranchInfo through1 = null;
                BranchInfo through2 = null;

                for (int i = 0; i < branches.Count; i++)
                {
                    if (branches[i].IsInterior)
                    {
                        for (int j = i + 1; j < branches.Count; j++)
                        {
                            if (branches[j].WayId == branches[i].WayId)
                            {
                                through1 = branches[i];
                                through2 = branches[j];
                                break;
                            }
                        }
                        if (through1 != null) break;
                    }
                }

                // Ưu tiên 2: Nếu các đường gặp nhau đầu-cuối nhưng tạo thành trục thẳng (dot < -0.85)
                if (through1 == null)
                {
                    float bestDot = 0f;
                    for (int i = 0; i < branches.Count; i++)
                    {
                        for (int j = i + 1; j < branches.Count; j++)
                        {
                            float dot = Vector3.Dot(branches[i].Direction, branches[j].Direction);
                            if (dot < -0.85f && dot < bestDot)
                            {
                                bestDot = dot;
                                through1 = branches[i];
                                through2 = branches[j];
                            }
                        }
                    }
                }

                if (through1 != null && through2 != null)
                {
                    through1.IsThroughCorridor = true;
                    through2.IsThroughCorridor = true;
                    jData.PrimaryThrough1 = through1;
                    jData.PrimaryThrough2 = through2;
                    jData.MaxThroughWidth = Mathf.Max(through1.RoadWidth, through2.RoadWidth);
                    jData.ThroughDirection = (through2.Direction - through1.Direction).normalized;
                }
                else
                {
                    // Nếu không có trục thẳng rõ ràng, tìm độ rộng lớn nhất
                    float maxW = 0f;
                    foreach (var b in branches)
                        if (b.RoadWidth > maxW) maxW = b.RoadWidth;
                    jData.MaxThroughWidth = maxW;
                }

                // Tính toán khoảng dừng (Setback) cho các nhánh tiếp cận
                foreach (var b in branches)
                {
                    if (b.IsThroughCorridor)
                    {
                        // Trục đường chính chạy thẳng: KHÔNG lùi, chạy thẳng liên tục qua nút
                        b.Setback = 0f;
                        b.StopPoint = junctionPos;
                    }
                    else
                    {
                        // Nhánh rẽ / nhánh phụ kết thúc tại nút:
                        // Lùi ra ngoài ranh giới mép của đường chính
                        float clearDist;
                        if (jData.PrimaryThrough1 != null)
                        {
                            // Tính góc giữa hướng nhánh và hướng đường chính
                            float sinAlpha = Mathf.Abs(b.Direction.x * jData.ThroughDirection.z - b.Direction.z * jData.ThroughDirection.x);
                            sinAlpha = Mathf.Max(sinAlpha, 0.30f); // Giới hạn góc hẹp tránh chia số quá nhỏ
                            clearDist = (jData.MaxThroughWidth * 0.5f) / sinAlpha + 0.8f;
                        }
                        else
                        {
                            clearDist = (jData.MaxThroughWidth * 0.5f) + 1.2f;
                        }

                        // Giới hạn khoảng lùi không vượt quá 45% chiều dài nhánh
                        b.Setback = Mathf.Clamp(clearDist, 3.0f, Mathf.Min(18.0f, b.SegmentLength * 0.45f));
                        b.StopPoint = junctionPos + b.Direction * b.Setback;
                    }
                }

                // Tính toán bo góc cua (Corner Fillet Arcs) giữa các nhánh kề nhau xung quanh nút
                int K = branches.Count;
                for (int i = 0; i < K; i++)
                {
                    branches[i].Azimuth = Mathf.Atan2(branches[i].Direction.z, branches[i].Direction.x);
                }
                branches.Sort((a, b) => a.Azimuth.CompareTo(b.Azimuth));

                for (int k = 0; k < K; k++)
                {
                    var bA = branches[k];
                    var bB = branches[(k + 1) % K];

                    float dTheta = bB.Azimuth - bA.Azimuth;
                    if (dTheta <= 0f) dTheta += Mathf.PI * 2f;

                    float dot = Vector3.Dot(bA.Direction, bB.Direction);
                    // Nếu 2 nhánh thẳng hàng hoặc gần như thẳng hàng đối diện nhau (qua nút giao)
                    // thì mép đường tiếp tục thẳng, không tạo góc rẽ
                    if (dot < -0.85f)
                    {
                        bA.HasLeftTurn = false;
                        bB.HasRightTurn = false;
                        continue;
                    }

                    // Góc cua giữa bA và bB: Tạo fillet bo góc
                    bA.HasLeftTurn = true;
                    bB.HasRightTurn = true;

                    Vector3 dirA = bA.Direction;
                    Vector3 dirB = bB.Direction;

                    // Left normal của A trong mặt phẳng XZ (quay dirA 90 độ CCW: (-z, 0, x))
                    Vector3 normalLeftA = new Vector3(-dirA.z, 0f, dirA.x).normalized;
                    // Right normal của B trong mặt phẳng XZ (quay dirB 90 độ CW: (z, 0, -x))
                    Vector3 normalRightB = new Vector3(dirB.z, 0f, -dirB.x).normalized;

                    Vector3 edgePtA = junctionPos + normalLeftA * bA.HalfWidth;
                    Vector3 edgePtB = junctionPos + normalRightB * bB.HalfWidth;

                    Vector3 delta = edgePtB - edgePtA;
                    float cross = dirA.x * dirB.z - dirA.z * dirB.x;

                    Vector3 cornerVertex;
                    float distA = 0f;
                    float distB = 0f;

                    if (Mathf.Abs(cross) > 0.05f)
                    {
                        float t = (delta.x * dirB.z - delta.z * dirB.x) / cross;
                        float u = (dirA.z * delta.x - dirA.x * delta.z) / cross;

                        t = Mathf.Clamp(t, -bA.HalfWidth, bA.SegmentLength * 0.45f);
                        u = Mathf.Clamp(u, -bB.HalfWidth, bB.SegmentLength * 0.45f);

                        cornerVertex = edgePtA + dirA * t;
                        distA = t;
                        distB = u;
                    }
                    else
                    {
                        cornerVertex = (edgePtA + edgePtB) * 0.5f;
                        distA = 0f;
                        distB = 0f;
                    }

                    // Bán kính góc bo tiêu chuẩn R = 3.0m
                    float R = 3.0f;
                    float halfCornerAngle = (Mathf.PI - dTheta) * 0.5f;
                    halfCornerAngle = Mathf.Clamp(halfCornerAngle, 0.15f, 1.35f);
                    float dTangent = R * Mathf.Tan(halfCornerAngle);

                    float maxTangentA = Mathf.Max(0.5f, bA.SegmentLength * 0.35f);
                    float maxTangentB = Mathf.Max(0.5f, bB.SegmentLength * 0.35f);
                    dTangent = Mathf.Clamp(dTangent, 0.8f, Mathf.Min(maxTangentA, maxTangentB));

                    float finalDistA = Mathf.Max(0.5f, distA + dTangent);
                    float finalDistB = Mathf.Max(0.5f, distB + dTangent);

                    Vector3 ptA = edgePtA + dirA * finalDistA;
                    Vector3 ptB = edgePtB + dirB * finalDistB;

                    bA.LeftTangentPoint = ptA;
                    bA.LeftCutoff = finalDistA;

                    bB.RightTangentPoint = ptB;
                    bB.RightCutoff = finalDistB;

                    var curve = new List<Vector3>();
                    int segs = 6;
                    for (int s = 0; s <= segs; s++)
                    {
                        float tau = (float)s / segs;
                        float omt = 1f - tau;
                        Vector3 p = omt * omt * ptA + 2f * omt * tau * cornerVertex + tau * tau * ptB;
                        curve.Add(p);
                    }
                    jData.Fillets.Add(new CornerFillet { Points = curve });
                }

                // Cập nhật vị trí StopPoint để luôn nằm sau các góc bo fillet
                foreach (var b in branches)
                {
                    if (!b.IsThroughCorridor)
                    {
                        float maxCutoff = Mathf.Max(b.LeftCutoff, b.RightCutoff);
                        if (maxCutoff > 0.5f)
                        {
                            b.Setback = Mathf.Max(b.Setback, maxCutoff + 0.3f);
                            b.StopPoint = junctionPos + b.Direction * b.Setback;
                        }
                    }
                }

                junctions[kvp.Key] = jData;
            }

            return junctions;
        }

        /// <summary>
        /// Chuẩn bị các điểm vẽ vạch kẻ đường cho một con đường:
        /// - Trục đường chính chạy thẳng: Giữ nguyên toàn bộ điểm, không bị ngắt quãng.
        /// - Nhánh rẽ tiếp cận: Cắt lùi đầu/đuôi đúng tại điểm dừng StopPoint và sinh Stop Bar.
        /// </summary>
        private static List<Vector3> PrepareMarkingPoints(
            OSMWay way,
            List<Vector3> positions,
            Dictionary<long, JunctionData> junctionMap,
            List<Vector3> stopBarVerts,
            List<Vector2> stopBarUVs,
            List<int> stopBarTris)
        {
            int count = positions.Count;
            if (count < 2) return null;

            var points = new List<Vector3>(positions);

            long startNodeId = way.NodeRefs[0];
            long endNodeId = way.NodeRefs[count - 1];

            // 1. Xử lý đầu đường (Start node)
            if (junctionMap.TryGetValue(startNodeId, out var startJunction))
            {
                var branch = startJunction.Branches.Find(b => b.WayId == way.Id && b.IsWayStart);
                if (branch != null && !branch.IsThroughCorridor && branch.Setback > 0.1f)
                {
                    // Lùi điểm đầu về StopPoint
                    points[0] = branch.StopPoint;

                    // Sinh Stop Bar vuông góc ngang đầu nhánh
                    AddStopBarQuad(stopBarVerts, stopBarUVs, stopBarTris, branch);
                }
            }

            // 2. Xử lý đuôi đường (End node)
            if (junctionMap.TryGetValue(endNodeId, out var endJunction))
            {
                var branch = endJunction.Branches.Find(b => b.WayId == way.Id && b.IsWayEnd);
                if (branch != null && !branch.IsThroughCorridor && branch.Setback > 0.1f)
                {
                    // Lùi điểm cuối về StopPoint
                    points[points.Count - 1] = branch.StopPoint;

                    // Sinh Stop Bar vuông góc ngang đuôi nhánh
                    AddStopBarQuad(stopBarVerts, stopBarUVs, stopBarTris, branch);
                }
            }

            // Kiểm tra tổng chiều dài
            float len = 0f;
            for (int i = 1; i < points.Count; i++)
                len += Vector3.Distance(points[i], points[i - 1]);

            if (len < 0.5f) return null;

            return points;
        }

        private static void AddStopBarQuad(
            List<Vector3> verts,
            List<Vector2> uvs,
            List<int> tris,
            BranchInfo branch)
        {
            // Stop Bar trải ngang toàn bộ bề rộng của nhánh rẽ tại điểm StopPoint
            Vector3 center = branch.StopPoint;
            Vector3 right = branch.RightDir;
            float halfW = branch.HalfWidth - 0.15f;
            if (halfW < 0.5f) halfW = branch.HalfWidth;

            Vector3 startPt = center - right * halfW;
            Vector3 endPt = center + right * halfW;

            AddMarkerQuad(verts, uvs, tris, startPt, endPt, branch.Direction, StopBarThickness);
        }

        #endregion

        #region Geometry & Marker Mesh Creation

        /// <summary>Offset polyline sang trái (âm) hoặc phải (dương) theo perpendicular.</summary>
        private static List<Vector3> OffsetPolyline(List<Vector3> points, float offset)
        {
            var result = new List<Vector3>(points.Count);
            for (int i = 0; i < points.Count; i++)
            {
                Vector3 forward = (i == 0) ? (points[1] - points[0]).normalized :
                                  (i == points.Count - 1) ? (points[i] - points[i - 1]).normalized :
                                  ((points[i + 1] - points[i]).normalized + (points[i] - points[i - 1]).normalized).normalized;
                Vector3 right = new Vector3(forward.z, 0f, -forward.x).normalized;
                result.Add(points[i] + right * offset);
            }
            return result;
        }

        /// <summary>
        /// Tạo các vạch nét đứt theo chiều dài của một polyline.
        /// </summary>
        private static GameObject CreateDashedRoadMarkers(
            long wayId, List<Vector3> points, float lateralOffset, float markerWidth,
            float dashLength, float dashGap, Material material)
        {
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            float patternLength = dashLength + dashGap;
            float distanceAlongRoad = 0f;

            for (int segmentIndex = 0; segmentIndex < points.Count - 1; segmentIndex++)
            {
                Vector3 segment = points[segmentIndex + 1] - points[segmentIndex];
                float segmentLength = segment.magnitude;
                if (segmentLength <= Mathf.Epsilon)
                    continue;

                Vector3 forward = segment / segmentLength;
                Vector3 right = new Vector3(forward.z, 0f, -forward.x).normalized;
                float segmentStart = distanceAlongRoad;
                float segmentEnd = segmentStart + segmentLength;
                float nextDashStart = Mathf.Ceil(segmentStart / patternLength) * patternLength;

                if (nextDashStart > segmentStart)
                    nextDashStart -= patternLength;

                for (float dashStart = nextDashStart; dashStart < segmentEnd; dashStart += patternLength)
                {
                    float clippedStart = Mathf.Max(dashStart, segmentStart);
                    float clippedEnd = Mathf.Min(dashStart + dashLength, segmentEnd);
                    if (clippedEnd <= clippedStart)
                        continue;

                    Vector3 start = points[segmentIndex] + forward * (clippedStart - segmentStart) + right * lateralOffset;
                    Vector3 end = points[segmentIndex] + forward * (clippedEnd - segmentStart) + right * lateralOffset;
                    AddMarkerQuad(vertices, uvs, triangles, start, end, right, markerWidth);
                }

                distanceAlongRoad = segmentEnd;
            }

            if (vertices.Count == 0) return null;

            GameObject markerObject = new GameObject($"Markers_{wayId}_CenterDashed");
            MeshFilter meshFilter = markerObject.AddComponent<MeshFilter>();
            MeshRenderer meshRenderer = markerObject.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = material;
            meshRenderer.receiveShadows = false;
            meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            Mesh mesh = new Mesh { name = $"RoadMarkers_{wayId}" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            meshFilter.sharedMesh = mesh;
            return markerObject;
        }

        /// <summary>
        /// Tạo vạch kẻ liền gồm một hoặc nhiều phân đoạn rời nhau (như vạch mép đường đứt quãng tại họng ngã tư).
        /// </summary>
        private static GameObject CreateSolidRoadMarkers(
            string name, List<List<Vector3>> segments, float width, Material material)
        {
            if (segments == null || segments.Count == 0) return null;

            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();

            float halfW = width * 0.5f;

            foreach (var points in segments)
            {
                if (points == null || points.Count < 2) continue;
                int pointCount = points.Count;

                float totalLength = 0f;
                var lengths = new float[pointCount];
                for (int i = 1; i < pointCount; i++)
                {
                    totalLength += Vector3.Distance(points[i], points[i - 1]);
                    lengths[i] = totalLength;
                }

                if (totalLength <= 0.01f) continue;

                int baseVertIdx = vertices.Count;

                for (int i = 0; i < pointCount; i++)
                {
                    Vector3 forward = (i == 0) ? (points[1] - points[0]).normalized :
                                      (i == pointCount - 1) ? (points[i] - points[i - 1]).normalized :
                                      (((points[i + 1] - points[i]).normalized + (points[i] - points[i - 1]).normalized).normalized);

                    Vector3 right = new Vector3(forward.z, 0, -forward.x).normalized;
                    Vector3 leftPos = points[i] - right * halfW;
                    Vector3 rightPos = points[i] + right * halfW;
                    float v = lengths[i] / totalLength;

                    vertices.Add(leftPos);
                    vertices.Add(rightPos);
                    uvs.Add(new Vector2(0f, v));
                    uvs.Add(new Vector2(1f, v));
                }

                for (int i = 0; i < pointCount - 1; i++)
                {
                    int vi = baseVertIdx + i * 2;
                    triangles.Add(vi);
                    triangles.Add(vi + 2);
                    triangles.Add(vi + 1);

                    triangles.Add(vi + 1);
                    triangles.Add(vi + 2);
                    triangles.Add(vi + 3);
                }
            }

            if (vertices.Count == 0) return null;

            GameObject obj = new GameObject(name);
            MeshFilter mf = obj.AddComponent<MeshFilter>();
            MeshRenderer mr = obj.AddComponent<MeshRenderer>();
            mr.sharedMaterial = material;
            mr.receiveShadows = false;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            Mesh mesh = new Mesh { name = name };
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mf.sharedMesh = mesh;

            return obj;
        }

        /// <summary>
        /// Xây dựng các phân đoạn vạch mép lề đường (Left/Right edge) cho một con đường:
        /// - Tự động tách đoạn tại các họng giao lộ có nhánh rẽ kết nối (mở toang miệng họng).
        /// - Điểm kết thúc và bắt đầu của vạch mép khớp chính xác với điểm tiếp tuyến của Corner Fillet Arcs.
        /// - Trên các đoạn thẳng xuyên suốt (không có đường rẽ), vạch mép chạy thẳng liên tục.
        /// </summary>
        private static List<List<Vector3>> BuildEdgeLineSegments(
            OSMWay way,
            List<Vector3> positions,
            float offset,
            Dictionary<long, JunctionData> junctionMap,
            bool isLeftEdge)
        {
            int count = positions.Count;
            if (count < 2) return null;

            var edgePoints = OffsetPolyline(positions, offset);
            var segments = new List<List<Vector3>>();
            var current = new List<Vector3>();

            for (int i = 0; i < count; i++)
            {
                long nodeId = way.NodeRefs[i];
                bool hasJunction = junctionMap.TryGetValue(nodeId, out var jData);

                if (i == 0)
                {
                    Vector3 startPt = edgePoints[0];
                    if (hasJunction)
                    {
                        var fBranch = jData.Branches.Find(b => b.WayId == way.Id && b.IsWayStart);
                        if (fBranch != null)
                        {
                            if (isLeftEdge && fBranch.HasLeftTurn)
                            {
                                startPt = fBranch.LeftTangentPoint;
                            }
                            else if (!isLeftEdge && fBranch.HasRightTurn)
                            {
                                startPt = fBranch.RightTangentPoint;
                            }
                            else if (!fBranch.IsThroughCorridor && fBranch.Setback > 0.1f)
                            {
                                startPt = fBranch.StopPoint + fBranch.RightDir * offset;
                            }
                        }
                    }
                    AddPointSafe(current, startPt);
                }
                else if (i == count - 1)
                {
                    Vector3 endPt = edgePoints[count - 1];
                    if (hasJunction)
                    {
                        var bBranch = jData.Branches.Find(b => b.WayId == way.Id && b.IsWayEnd);
                        if (bBranch != null)
                        {
                            if (isLeftEdge && bBranch.HasRightTurn)
                            {
                                endPt = bBranch.RightTangentPoint;
                            }
                            else if (!isLeftEdge && bBranch.HasLeftTurn)
                            {
                                endPt = bBranch.LeftTangentPoint;
                            }
                            else if (!bBranch.IsThroughCorridor && bBranch.Setback > 0.1f)
                            {
                                endPt = bBranch.StopPoint + bBranch.RightDir * (-offset);
                            }
                        }
                    }
                    AddPointSafe(current, endPt);
                    if (current.Count >= 2)
                    {
                        segments.Add(current);
                    }
                    current = null;
                }
                else
                {
                    if (hasJunction)
                    {
                        var bBranch = jData.Branches.Find(b => b.WayId == way.Id && !b.IsGoingForward && b.NodeIndex == i);
                        var fBranch = jData.Branches.Find(b => b.WayId == way.Id && b.IsGoingForward && b.NodeIndex == i);

                        bool hasTurnBreak = isLeftEdge
                            ? (bBranch != null && bBranch.HasRightTurn)
                            : (bBranch != null && bBranch.HasLeftTurn);

                        if (hasTurnBreak)
                        {
                            // Kết thúc phân đoạn trước họng giao lộ tại điểm tiếp tuyến
                            Vector3 breakEndPt = isLeftEdge ? bBranch.RightTangentPoint : bBranch.LeftTangentPoint;
                            AddPointSafe(current, breakEndPt);
                            if (current.Count >= 2)
                            {
                                segments.Add(current);
                            }

                            // Bắt đầu phân đoạn mới sau họng giao lộ tại điểm tiếp tuyến
                            current = new List<Vector3>();
                            Vector3 resumeStartPt = isLeftEdge
                                ? (fBranch != null && fBranch.HasLeftTurn ? fBranch.LeftTangentPoint : edgePoints[i])
                                : (fBranch != null && fBranch.HasRightTurn ? fBranch.RightTangentPoint : edgePoints[i]);

                            AddPointSafe(current, resumeStartPt);
                        }
                        else
                        {
                            AddPointSafe(current, edgePoints[i]);
                        }
                    }
                    else
                    {
                        AddPointSafe(current, edgePoints[i]);
                    }
                }
            }

            if (current != null && current.Count >= 2)
            {
                segments.Add(current);
            }

            return segments;
        }

        private static void AddPointSafe(List<Vector3> list, Vector3 pt)
        {
            if (list.Count == 0 || Vector3.Distance(list[list.Count - 1], pt) > 0.05f)
            {
                list.Add(pt);
            }
        }

        private static void AddMarkerQuad(
            List<Vector3> vertices, List<Vector2> uvs, List<int> triangles,
            Vector3 start, Vector3 end, Vector3 heading, float width)
        {
            int firstVertex = vertices.Count;
            Vector3 halfThickness = heading.normalized * (width * 0.5f);

            vertices.Add(start - halfThickness);
            vertices.Add(start + halfThickness);
            vertices.Add(end - halfThickness);
            vertices.Add(end + halfThickness);

            uvs.Add(new Vector2(0f, 0f));
            uvs.Add(new Vector2(0f, 1f));
            uvs.Add(new Vector2(1f, 0f));
            uvs.Add(new Vector2(1f, 1f));

            triangles.Add(firstVertex);
            triangles.Add(firstVertex + 2);
            triangles.Add(firstVertex + 1);

            triangles.Add(firstVertex + 1);
            triangles.Add(firstVertex + 2);
            triangles.Add(firstVertex + 3);
        }

        private static Material CreateRoadMarkingMaterial(Color color)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit")
                         ?? Shader.Find("Universal Render Pipeline/Lit")
                         ?? Shader.Find("Unlit/Color")
                         ?? Shader.Find("Standard");
            Material material = new Material(shader) { color = color };
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color"))
                material.SetColor("_Color", color);
            // Render sau Geometry để triệt tiêu hoàn toàn Z-fighting khi nhìn từ khoảng cách xa
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Geometry + 50;
            return material;
        }

        private static GameObject CreateRoadMesh(long wayId, List<Vector3> points, float halfWidth, Material material)
        {
            GameObject obj = new GameObject();
            MeshFilter mf = obj.AddComponent<MeshFilter>();
            MeshRenderer mr = obj.AddComponent<MeshRenderer>();
            mr.sharedMaterial = material;
            mr.receiveShadows = false;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            MeshCollider mc = obj.AddComponent<MeshCollider>();

            Mesh mesh = new Mesh { name = $"RoadMesh_{wayId}" };
            int pointCount = points.Count;
            // 2 verts per point for front, 2 for back
            var vertices = new Vector3[pointCount * 4];
            var uvs = new Vector2[pointCount * 4];
            var triangles = new int[(pointCount - 1) * 12];

            float totalLength = 0f;
            var lengths = new float[pointCount];
            for (int i = 1; i < pointCount; i++)
            {
                totalLength += Vector3.Distance(points[i], points[i - 1]);
                lengths[i] = totalLength;
            }

            for (int i = 0; i < pointCount; i++)
            {
                Vector3 forward = (i == 0) ? (points[1] - points[0]).normalized :
                                  (i == pointCount - 1) ? (points[i] - points[i - 1]).normalized :
                                  (((points[i + 1] - points[i]).normalized + (points[i] - points[i - 1]).normalized).normalized);

                Vector3 right = new Vector3(forward.z, 0, -forward.x).normalized;

                Vector3 leftPos = points[i] - right * halfWidth;
                Vector3 rightPos = points[i] + right * halfWidth;
                float v = (totalLength > 0) ? lengths[i] / totalLength : 0;

                // Front face vertices
                vertices[i * 2] = leftPos;
                vertices[i * 2 + 1] = rightPos;
                uvs[i * 2] = new Vector2(0f, v);
                uvs[i * 2 + 1] = new Vector2(1f, v);

                // Back face vertices
                int bIdx = pointCount * 2 + i * 2;
                vertices[bIdx] = leftPos;
                vertices[bIdx + 1] = rightPos;
                uvs[bIdx] = new Vector2(0f, v);
                uvs[bIdx + 1] = new Vector2(1f, v);
            }

            for (int i = 0; i < pointCount - 1; i++)
            {
                int idx = i * 12;
                int vi = i * 2;
                // Front face
                triangles[idx] = vi; triangles[idx + 1] = vi + 2; triangles[idx + 2] = vi + 1;
                triangles[idx + 3] = vi + 1; triangles[idx + 4] = vi + 2; triangles[idx + 5] = vi + 3;

                // Back face (reversed winding, distinct vertices)
                int bvi = pointCount * 2 + vi;
                triangles[idx + 6] = bvi; triangles[idx + 7] = bvi + 1; triangles[idx + 8] = bvi + 2;
                triangles[idx + 9] = bvi + 1; triangles[idx + 10] = bvi + 3; triangles[idx + 11] = bvi + 2;
            }

            mesh.vertices = vertices; mesh.uv = uvs; mesh.triangles = triangles;
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            mf.sharedMesh = mesh;
            mc.sharedMesh = mesh;
            obj.transform.position = new Vector3(0, 0.02f, 0);
            return obj;
        }

        #endregion
    }
}
