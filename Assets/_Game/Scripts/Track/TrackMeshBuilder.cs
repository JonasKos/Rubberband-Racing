using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace RubberbandRacing.Track
{
    /// <summary>
    /// Builds placeholder track meshes from the samples: road ribbon (with side skirts under raised
    /// sections so bridges read as bridges) and red/white kerbs on tight bends. No MonoBehaviour.
    /// The proper art pass (run-off, barriers, dressing) is M6.
    /// </summary>
    public static class TrackMeshBuilder
    {
        public const float RoadLift = 0.02f;

        /// <summary>
        /// Road surface as submesh 0, skirts as submesh 1: walls from the road edge down to the ground wherever the
        /// road is raised above it (bridge decks, embankment edges). Without a ground, down to y = -0.5.
        /// </summary>
        public static Mesh BuildRoad(TrackSamples t, float width, GroundSurface ground = null)
        {
            int n = t.Count;
            var verts = new List<Vector3>(n * 2 + 8);
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var road = new List<int>(n * 6);
            var skirts = new List<int>();
            float half = width * 0.5f;

            // n + 1 rings so the UVs don't jump at the seam.
            for (int i = 0; i <= n; i++)
            {
                int k = i % n;
                Vector3 p = t.positions[k] + Vector3.up * RoadLift, r = t.rights[k];
                Vector3 up = Vector3.Cross(t.tangents[k], r).normalized;
                if (up.y < 0f) up = -up;
                float v = i * t.spacing / width;
                verts.Add(p - r * half); normals.Add(up); uvs.Add(new Vector2(0f, v));
                verts.Add(p + r * half); normals.Add(up); uvs.Add(new Vector2(1f, v));
            }
            for (int i = 0; i < n; i++)
            {
                int a = i * 2, b = a + 2;
                road.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
            }

            // Skirts: vertical walls from each road edge down to the ground where the road is above it,
            // except right above another (lower) section, so the road underneath stays open.
            var overRoad = OverLowerRoad(t, width);
            var edgeGround = new float[2 * n];
            for (int i = 0; i < n; i++)
                for (int side = 0; side < 2; side++)
                {
                    Vector3 e = t.positions[i] + t.rights[i] * half * (side == 0 ? -1f : 1f);
                    edgeGround[i * 2 + side] = ground != null ? ground.HeightAt(e.x, e.z) - 0.1f : -0.5f;
                }
            for (int i = 0; i < n; i++)
            {
                int kI = i, kJ = (i + 1) % n;
                if (overRoad[kI] || overRoad[kJ]) continue;
                for (int side = -1; side <= 1; side += 2)
                {
                    int sIdx = side < 0 ? 0 : 1;
                    Vector3 eI = t.positions[kI] + t.rights[kI] * half * side;
                    Vector3 eJ = t.positions[kJ] + t.rights[kJ] * half * side;
                    float gI = edgeGround[kI * 2 + sIdx], gJ = edgeGround[kJ * 2 + sIdx];
                    if (eI.y - gI < 0.4f && eJ.y - gJ < 0.4f) continue;
                    Vector3 nrm = t.rights[kI] * side;
                    int baseIndex = verts.Count;
                    verts.Add(eI); verts.Add(eJ);
                    verts.Add(new Vector3(eI.x, Mathf.Min(gI, eI.y), eI.z)); verts.Add(new Vector3(eJ.x, Mathf.Min(gJ, eJ.y), eJ.z));
                    for (int q = 0; q < 4; q++) { normals.Add(nrm); uvs.Add(Vector2.zero); }
                    if (side < 0) skirts.AddRange(new[] { baseIndex, baseIndex + 2, baseIndex + 1, baseIndex + 1, baseIndex + 2, baseIndex + 3 });
                    else skirts.AddRange(new[] { baseIndex, baseIndex + 1, baseIndex + 2, baseIndex + 1, baseIndex + 3, baseIndex + 2 });
                }
            }

            var mesh = new Mesh { name = "TrackRoad", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(road, 0);
            mesh.SetTriangles(skirts, 1);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Road surface only (no skirts), for the MeshCollider the wheels drive on.</summary>
        public static Mesh BuildRoadCollider(TrackSamples t, float width)
        {
            var full = BuildRoad(t, width);
            var mesh = new Mesh { name = "TrackRoadCollider", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(full.vertices);
            mesh.SetTriangles(full.GetTriangles(0), 0);
            mesh.RecalculateBounds();
            if (Application.isPlaying) Object.Destroy(full); else Object.DestroyImmediate(full);
            return mesh;
        }

        /// <summary>Samples that pass over another, lower section of road (within its width plus a little).</summary>
        static bool[] OverLowerRoad(TrackSamples t, float width)
        {
            int n = t.Count;
            var over = new bool[n];
            float reach = width + 4f, reachSq = reach * reach;
            for (int i = 0; i < n; i++)
            {
                Vector3 p = t.positions[i];
                for (int j = 0; j < n; j++)
                {
                    Vector3 q = t.positions[j];
                    if (q.y > p.y - 3f) continue;
                    float dx = p.x - q.x, dz = p.z - q.z;
                    if (dx * dx + dz * dz < reachSq) { over[i] = true; break; }
                }
            }
            return over;
        }

        /// <summary>Kerbs along both edges where the bend is tighter than <paramref name="kerbRadius"/>; submesh 0 red, 1 white.</summary>
        public const float KerbRadius = 150f, KerbWidth = 1.2f;

        /// <summary>Samples that get kerbs: corners tighter than <paramref name="kerbRadius"/>, padded a little so
        /// kerbs start before / end after the apex region. A segment i→i+1 is kerbed when both ends are.</summary>
        public static bool[] KerbedSamples(TrackSamples t, float kerbRadius = KerbRadius)
        {
            int n = t.Count;
            var kerbed = new bool[n];
            int pad = Mathf.CeilToInt(10f / t.spacing);
            for (int i = 0; i < n; i++)
                if (Mathf.Abs(t.curvature[i]) > 1f / kerbRadius)
                    for (int k = -pad; k <= pad; k++) kerbed[(i + k + n) % n] = true;
            return kerbed;
        }

        public static Mesh BuildKerbs(TrackSamples t, float width, float kerbRadius = KerbRadius, float kerbWidth = KerbWidth, float stripe = 4f)
        {
            int n = t.Count;
            var verts = new List<Vector3>();
            var red = new List<int>();
            var white = new List<int>();
            float inner = width * 0.5f, outer = inner + kerbWidth;
            var kerbed = KerbedSamples(t, kerbRadius);

            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                if (!kerbed[i] || !kerbed[j]) continue;
                bool isRed = Mathf.FloorToInt(i * t.spacing / stripe) % 2 == 0;
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 lift = Vector3.up * (RoadLift + 0.04f);
                    int b = verts.Count;
                    verts.Add(t.positions[i] + t.rights[i] * inner * side + lift);
                    verts.Add(t.positions[i] + t.rights[i] * outer * side + lift);
                    verts.Add(t.positions[j] + t.rights[j] * inner * side + lift);
                    verts.Add(t.positions[j] + t.rights[j] * outer * side + lift);
                    var list = isRed ? red : white;
                    if (side > 0) list.AddRange(new[] { b, b + 2, b + 1, b + 1, b + 2, b + 3 });
                    else list.AddRange(new[] { b, b + 1, b + 2, b + 1, b + 3, b + 2 });
                }
            }

            var mesh = new Mesh { name = "TrackKerbs", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(verts);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(red, 0);
            mesh.SetTriangles(white, 1);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
