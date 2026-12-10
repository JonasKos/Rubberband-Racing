using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace RubberbandRacing.Track
{
    /// <summary>
    /// Builds the road ribbon from the samples, with side skirts under raised sections (embankment edges; bridge
    /// decks get their own structure from <see cref="TrackDetailBuilder"/>). No MonoBehaviour.
    /// </summary>
    public static class TrackMeshBuilder
    {
        public const float RoadLift = 0.02f;

        /// <summary>
        /// Road surface as submesh 0, skirts as submesh 1: walls from the road edge down to the ground wherever the
        /// road is raised above it (bridge decks, embankment edges). Without a ground, down to y = -0.5.
        /// </summary>
        public static Mesh BuildRoad(TrackSamples t, float width, GroundSurface ground = null, bool[] deck = null)
            => RoadBufs(t, width, ground, deck).ToMesh();

        /// <summary>The road's arrays (pure, thread-safe; M6l). <see cref="RoadBuffers.ToMesh"/> and <see cref="RoadBuffers.ToColliderMesh"/> on the main thread.</summary>
        public class RoadBuffers
        {
            public List<Vector3> verts, normals;
            public List<Vector2> uvs;
            public List<int> road, skirts;
            /// <summary>The road surface's vertices come first (two per ring).</summary>
            public int surfaceVertices;

            public Mesh ToMesh()
            {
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
            public Mesh ToColliderMesh()
            {
                var mesh = new Mesh { name = "TrackRoadCollider", indexFormat = IndexFormat.UInt32 };
                mesh.SetVertices(verts, 0, surfaceVertices);
                mesh.SetTriangles(road, 0);
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        public static RoadBuffers RoadBufs(TrackSamples t, float width, GroundSurface ground = null, bool[] deck = null)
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
            int surfaceVertices = verts.Count;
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
                if (deck != null && deck[kI] && deck[kJ]) continue; // the bridge deck has its own sides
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

            return new RoadBuffers { verts = verts, normals = normals, uvs = uvs, road = road, skirts = skirts, surfaceVertices = surfaceVertices };
        }

        /// <summary>Road surface only (no skirts), for the MeshCollider the wheels drive on.</summary>
        public static Mesh BuildRoadCollider(TrackSamples t, float width) => RoadBufs(t, width).ToColliderMesh();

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
    }
}
