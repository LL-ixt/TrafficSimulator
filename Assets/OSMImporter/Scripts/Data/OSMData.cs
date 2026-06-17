using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace OSMImporter.Data
{
    [System.Serializable]
    public class OSMNode
    {
        public long Id;
        public double Latitude;
        public double Longitude;
        public Vector3 WorldPosition;
        public bool IsTree => Tags.ContainsKey("natural") && Tags["natural"] == "tree";
        public Dictionary<string, string> Tags = new Dictionary<string, string>();
    }

    [System.Serializable]
    public class OSMWay
    {
        public long Id;
        public List<long> NodeRefs = new List<long>();
        public Dictionary<string, string> Tags = new Dictionary<string, string>();

        public bool IsClosed => NodeRefs.Count > 2 && NodeRefs[0] == NodeRefs[NodeRefs.Count - 1];
        public bool IsHighway => Tags.ContainsKey("highway");
        public bool IsBuilding => Tags.ContainsKey("building");

        public string HighwayType
        {
            get
            {
                string val;
                Tags.TryGetValue("highway", out val);
                return val ?? "";
            }
        }
    }

    [System.Serializable]
    public class OSMRelation
    {
        public long Id;
        public List<OSMRelationMember> Members = new List<OSMRelationMember>();
        public Dictionary<string, string> Tags = new Dictionary<string, string>();
    }

    [System.Serializable]
    public class OSMRelationMember
    {
        public string Type; // "way", "node", "relation"
        public long Ref;
        public string Role;
    }

    [System.Serializable]
    public class OSMBounds
    {
        public double MinLat;
        public double MaxLat;
        public double MinLon;
        public double MaxLon;

        public double CenterLat => (MinLat + MaxLat) / 2.0;
        public double CenterLon => (MinLon + MaxLon) / 2.0;
    }

    public class OSMMapData
    {
        public OSMBounds Bounds = new OSMBounds();
        public Dictionary<long, OSMNode> Nodes = new Dictionary<long, OSMNode>();
        public List<OSMWay> Ways = new List<OSMWay>();
        public List<OSMRelation> Relations = new List<OSMRelation>();

        public List<OSMWay> GetHighways()
        {
            var highways = new List<OSMWay>();
            foreach (var way in Ways) if (way.IsHighway) highways.Add(way);
            return highways;
        }

        public List<OSMWay> GetBuildings()
        {
            var buildings = new List<OSMWay>();
            foreach (var way in Ways) if (way.IsBuilding) buildings.Add(way);
            return buildings;
        }

        public List<OSMWay> GetBuildingParts()
        {
            var buildingParts = new List<OSMWay>();
            foreach (var way in Ways)
            {
                if (way.Tags.ContainsKey("building:part") && way.Tags["building:part"] == "yes")
                {
                    buildingParts.Add(way);
                }
            }
            return buildingParts;
        }

        public List<OSMWay> GetWalls()
        {
            var walls = new List<OSMWay>();
            foreach (var rel in Relations)
            {
                if (rel.Tags.TryGetValue("type", out string val) && val == "multipolygon")
                {
                    //Thử loại bỏ các multipolygon
                    //if (rel.Tags.ContainsKey("highway")) continue;
                    foreach (var member in rel.Members)
                    {
                        if (member.Type == "way")
                        {
                            var way = Ways.Find(w => w.Id == member.Ref);
                            if (way != null && !walls.Contains(way))
                            {
                                walls.Add(way);
                            }
                        }
                    }
                }
            }
            return walls;
        }
        private List<OSMNode> _barriers;
        public List<OSMNode> GetBarriers()
        {
            if (_barriers != null) return _barriers;
            _barriers = new List<OSMNode>();
            foreach (var node in Nodes.Values)
            {
                if (node.Tags.ContainsKey("barrier"))
                {
                    _barriers.Add(node);
                }
            }
            return _barriers;
        }

        public List<OSMNode> GetTrees()
        {
            var treeNodes = new List<OSMNode>();
            foreach (var node in Nodes.Values) 
            {
                if (node.IsTree) 
                {
                    treeNodes.Add(node);
                }
            }
            return treeNodes;
        }

        public List<OSMWay> GetGrass()
        {
            var grass = new List<OSMWay>();
            foreach (var way in Ways) 
            {
                if (way.Tags.ContainsKey("landuse") && way.Tags["landuse"] == "grass") 
                {
                    grass.Add(way);
                }
            }
            return grass;
        }

        public List<OSMWay> GetWater()
        {
            var water = new List<OSMWay>();
            //Debug.Log($"Finding water");
            
            // Check ways with water tags
            foreach (var way in Ways) 
            {
                if ((way.Tags.ContainsKey("natural") && way.Tags["natural"] == "water") || 
                    (way.Tags.ContainsKey("water") && way.Tags["water"] == "lake"))
                {
                    Debug.Log($"Found water way: {way.Id}");
                    water.Add(way);
                }
            }
            
            // Check relations with water tags (multipolygon lakes/rivers)
            foreach (var relation in Relations)
            {
                if ((relation.Tags.ContainsKey("natural") && relation.Tags["natural"] == "water") || 
                    (relation.Tags.ContainsKey("water") && relation.Tags["water"] == "lake"))
                {
                    Debug.Log($"Found water relation: {relation.Id} (multipolygon)");
                    // Add outer ways from the multipolygon
                    foreach (var member in relation.Members)
                    {
                        if (member.Type == "way" && member.Role == "outer")
                        {
                            var wayId = member.Ref;
                            // Find and add the corresponding way
                            var matchingWay = Ways.FirstOrDefault(w => w.Id == wayId);
                            if (matchingWay != null && !water.Contains(matchingWay))
                            {
                                water.Add(matchingWay);
                            }
                        }
                    }
                }
            }
            
            return water;
        }
    }
}
