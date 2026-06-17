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
    /// ScriptableObject để lưu trữ material profile cho buildings.
    /// Dữ liệu sẽ được lưu persistent và không mất khi đóng editor.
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
        public MaterialSettings GetSettings(BuildingType type)
        {
            return type switch
            {
                BuildingType.VintageTubeHouse => vintageTubeHouse,
                BuildingType.ModernTubeHouse => modernTubeHouse,
                BuildingType.ModernBuilding => modernBuilding,
                BuildingType.Educational => educational,
                BuildingType.Dormitory => dormitory,
                BuildingType.MallBuilding => mallBuilding,
                _ => vintageTubeHouse
            };
        }
    }
}
