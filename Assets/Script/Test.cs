using UnityEngine;
using System.Collections.Generic;

public class SimpleBuilding : MonoBehaviour
{
    public float width = 5f;
    public float depth = 5f;
    public float height = 5f;
    public Material material;

    void Start()
    {
        CreateBox();
    }

    void CreateBox()
    {
        GameObject obj = new GameObject("SimpleBox");
        obj.transform.parent = this.transform;

        MeshFilter mf = obj.AddComponent<MeshFilter>();
        MeshRenderer mr = obj.AddComponent<MeshRenderer>();

        Mesh mesh = new Mesh();

        List<Vector3> vertices = new List<Vector3>();
        List<int> triangles = new List<int>();
        List<Vector2> uvs = new List<Vector2>();

        float w = width / 2f;
        float d = depth / 2f;

        // ===== 6 mặt, mỗi mặt 4 vertex (không share để UV chuẩn) =====

        // FRONT
        AddFace(vertices, triangles, uvs,
            new Vector3(-w, 0, d),
            new Vector3(w, 0, d),
            new Vector3(-w, height, d),
            new Vector3(w, height, d)
        );

        // BACK
        AddFace(vertices, triangles, uvs,
            new Vector3(w, 0, -d),
            new Vector3(-w, 0, -d),
            new Vector3(w, height, -d),
            new Vector3(-w, height, -d)
        );

        // LEFT
        AddFace(vertices, triangles, uvs,
            new Vector3(-w, 0, -d),
            new Vector3(-w, 0, d),
            new Vector3(-w, height, -d),
            new Vector3(-w, height, d)
        );

        // RIGHT
        AddFace(vertices, triangles, uvs,
            new Vector3(w, 0, d),
            new Vector3(w, 0, -d),
            new Vector3(w, height, d),
            new Vector3(w, height, -d)
        );

        // TOP
        AddFace(vertices, triangles, uvs,
            new Vector3(-w, height, d),
            new Vector3(w, height, d),
            new Vector3(-w, height, -d),
            new Vector3(w, height, -d)
        );

        // BOTTOM
        AddFace(vertices, triangles, uvs,
            new Vector3(-w, 0, -d),
            new Vector3(w, 0, -d),
            new Vector3(-w, 0, d),
            new Vector3(w, 0, d)
        );

        mesh.SetVertices(vertices);
        mesh.SetTriangles(triangles, 0);
        mesh.SetUVs(0, uvs);

        mesh.RecalculateNormals();
        mesh.RecalculateBounds();

        mf.mesh = mesh;
        mr.material = material;
    }

    void AddFace(List<Vector3> v, List<int> t, List<Vector2> uv,
        Vector3 bl, Vector3 br, Vector3 tl, Vector3 tr)
    {
        int index = v.Count;
        // 3 - - - - - 4
        // |           |
        // |           |
        // |           |
        // 1 - - - - - 2    
        v.Add(bl); // 0
        v.Add(br); // 1
        v.Add(tl); // 2
        v.Add(tr); // 3

        // UV chuẩn (KHÔNG lệch)
        uv.Add(new Vector2(0.08333333333f, 0.08333333333f));
        uv.Add(new Vector2(1+0.08333333333f, 0.08333333333f));
        uv.Add(new Vector2(0.08333333333f, 1+0.08333333333f));
        uv.Add(new Vector2(1+0.08333333333f, 1+0.08333333333f));

        // 2 triangles
        t.Add(index + 0);
        t.Add(index + 1);
        t.Add(index + 2);

        t.Add(index + 2);
        t.Add(index + 1);
        t.Add(index + 3);
    }
}