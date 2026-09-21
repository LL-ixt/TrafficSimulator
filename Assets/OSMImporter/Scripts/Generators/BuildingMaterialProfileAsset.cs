using UnityEngine;

namespace OSMImporter.Generators
{
    [System.Serializable]
    public class MaterialGroup
    {
        public Material[] materials = new Material[0];

        public Material GetRandom()
        {
            if (materials == null || materials.Length == 0) return null;
            return materials[Random.Range(0, materials.Length)];
        }

        public Material Get(int index)
        {
            if (materials == null || materials.Length == 0) return null;
            return materials[Mathf.Clamp(index, 0, materials.Length - 1)];
        }
    }

    [System.Serializable]
    public class MaterialSettings
    {
        public MaterialGroup walls = new MaterialGroup();
        public MaterialGroup windows = new MaterialGroup();
        public MaterialGroup doors = new MaterialGroup();
        public MaterialGroup roofs = new MaterialGroup();
        public Material flatRoofMaterial;
    }

    /// <summary>
    /// ScriptableObject storing material profiles for textured buildings.
    /// Ported from TrafficSimulator/reduced (BuildingMaterialProfileAsset).
    /// Road texturing intentionally excluded — local RoadGenerator keeps
    /// its color + lane-marking approach.
    /// Create via: Create > OSM Importer > Building Material Profile
    /// </summary>
    [CreateAssetMenu(fileName = "BuildingMaterialProfile", menuName = "OSM Importer/Building Material Profile")]
    public class BuildingMaterialProfileAsset : ScriptableObject
    {
        public MaterialSettings vintageTubeHouse = new MaterialSettings();
        public MaterialSettings modernTubeHouse = new MaterialSettings();
        public MaterialSettings modernBuilding = new MaterialSettings();
        public MaterialSettings educational = new MaterialSettings();
        public MaterialSettings dormitory = new MaterialSettings();
        public MaterialSettings mallBuilding = new MaterialSettings();
        public Material roadMaterial;
        public Material flatRoofMaterial;
        public Material grassMaterial;
        public Material waterMaterial;
        public Material groundMaterial;
        public Material[] wallMaterials;
        public GameObject[] treesPrefab;
        public GameObject benchPrefab;
        public GameObject wallColumnPrefab;

        public MaterialSettings GetSettings(BuildingGenerator.BuildingType type)
        {
            return type switch
            {
                BuildingGenerator.BuildingType.VintageTubeHouse => vintageTubeHouse,
                BuildingGenerator.BuildingType.ModernTubeHouse => modernTubeHouse,
                BuildingGenerator.BuildingType.ModernBuilding => modernBuilding,
                BuildingGenerator.BuildingType.Educational => educational,
                BuildingGenerator.BuildingType.Dormitory => dormitory,
                BuildingGenerator.BuildingType.MallBuilding => mallBuilding,
                _ => vintageTubeHouse
            };
        }
    }
}
