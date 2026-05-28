using System.Collections.Generic;
using System.IO;
using OSMImporter.Geo;
using UnityEngine;

public class FollowRoute : MonoBehaviour
{
    public string routeFile = "route.txt"; // Kéo file route vào đây
    public float originLat, originLon, speed = 5f; // Tọa độ gốc để chuyển đổi lat/lon sang x/z
    public List<Vector3> nodeList = new(); // Danh sách nodes đã parse từ file route
    private int targetNodeIndex = 0;
    void Start()
    {
        string filePath = Path.Combine(Application.streamingAssetsPath, routeFile);
        nodeList = GetNodeListFromFile(filePath);

        if (nodeList.Count > 0)
        {
            transform.position = nodeList[0];
            targetNodeIndex = 1;
        }
    }

    // Update is called once per frame
    void Update()
    {
        if (targetNodeIndex < nodeList.Count)
        {
            MoveToNextNode();
        }
    }

    void MoveToNextNode()
    {
        Vector3 targetPos = nodeList[targetNodeIndex];
        transform.position = Vector3.MoveTowards(transform.position, targetPos, speed * Time.deltaTime);
        //thay đổi rotation để hướng về targetPos
        Vector3 direction = (targetPos - transform.position).normalized;
        if (direction != Vector3.zero)      {
            Quaternion targetRotation = Quaternion.LookRotation(direction);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, Time.deltaTime * 5f);
        }
        if (Vector3.Distance(transform.position, targetPos) < 0.1f)
        {
            targetNodeIndex++;
        }
    }

    List<Vector3> GetNodeListFromFile(string path)
    {
        List<Vector3> list = new();
        if (File.Exists(path))
        {
            string[] lines = File.ReadAllLines(path);
            foreach (string line in lines)
            {
                if (string.IsNullOrEmpty(line)) continue;
                string[] parts = line.Split(',');
                if (parts.Length == 2 &&
                    double.TryParse(parts[0], out double lat) &&
                    double.TryParse(parts[1], out double lon))
                {
                    // Chuyển lat/lon sang x/z dựa trên originLat/originLon
                    Vector3 position = MercatorProjection.LatLonToUnityCorrected(lat, lon, originLat, originLon);
                    list.Add(position);
                }
            }
        }
        return list;
    }
}