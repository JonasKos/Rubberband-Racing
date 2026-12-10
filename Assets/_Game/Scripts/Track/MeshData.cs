using UnityEngine;
using UnityEngine.Rendering;

namespace RubberbandRacing.Track
{
    /// <summary>
    /// A mesh's arrays, built off the main thread (M6l: the race world is planned on a worker thread and only turned
    /// into Unity meshes on the main one). <see cref="ToMesh"/> must run on the main thread.
    /// </summary>
    public class MeshData
    {
        public string name;
        public Vector3[] vertices, normals;
        public Vector2[] uv;
        public Color32[] colors;
        public int[] triangles;

        public Mesh ToMesh()
        {
            var m = new Mesh { name = name, indexFormat = vertices.Length > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.vertices = vertices;
            if (normals != null) m.normals = normals;
            if (uv != null) m.uv = uv;
            if (colors != null) m.colors32 = colors;
            m.triangles = triangles;
            m.RecalculateBounds();
            return m;
        }
    }
}
