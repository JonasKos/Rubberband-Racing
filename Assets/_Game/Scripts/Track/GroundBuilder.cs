using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace RubberbandRacing.Track
{
    /// <summary>
    /// Builds the ground meshes (with colliders) from a <see cref="GroundSurface"/>: a fine grid (5 m) over the
    /// track plus a margin, and a coarse ring (40 m) out to the horizon plain, both in chunks. A skirt hangs from
    /// the fine grid's border so the resolution change can't open cracks. Placeholder for the M6g terrain.
    /// </summary>
    public static class GroundBuilder
    {
        public const float FineCell = 5f, CoarseCell = 40f, Margin = 400f, OuterHalf = 7000f;
        const int FineChunk = 64, CoarseChunk = 50;

        /// <param name="minHeight">Lowest ground height built (the horizon plain goes under it).</param>
        public static GameObject Build(Transform parent, GroundSurface g, Material material, out float minHeight, bool colliders = true)
        {
            var root = new GameObject("Ground");
            root.transform.SetParent(parent, false);

            // Fine region: the track plus a margin, snapped to the coarse grid.
            Rect tr = g.TrackRect;
            float x0 = Snap(tr.xMin - Margin, false), z0 = Snap(tr.yMin - Margin, false);
            float x1 = Snap(tr.xMax + Margin, true), z1 = Snap(tr.yMax + Margin, true);
            int fx = Mathf.RoundToInt((x1 - x0) / FineCell), fz = Mathf.RoundToInt((z1 - z0) / FineCell);
            var fine = new float[(fx + 1) * (fz + 1)];
            for (int j = 0; j <= fz; j++)
                for (int i = 0; i <= fx; i++)
                    fine[j * (fx + 1) + i] = g.HeightAt(x0 + i * FineCell, z0 + j * FineCell);
            for (int cj = 0; cj < fz; cj += FineChunk)
                for (int ci = 0; ci < fx; ci += FineChunk)
                    AddChunk(root.transform, "Fine", fine, fx, fz, x0, z0, FineCell, ci, cj, FineChunk, null, material, colliders);
            AddSkirt(root.transform, fine, fx, fz, x0, z0, material);

            // Coarse ring around it, centred on the track.
            Vector2 c = new Vector2(Mathf.Round(g.Centre.x / CoarseCell) * CoarseCell, Mathf.Round(g.Centre.y / CoarseCell) * CoarseCell);
            float ox = c.x - OuterHalf, oz = c.y - OuterHalf;
            int cn = Mathf.RoundToInt(2f * OuterHalf / CoarseCell);
            var coarse = new float[(cn + 1) * (cn + 1)];
            for (int j = 0; j <= cn; j++)
                for (int i = 0; i <= cn; i++)
                    coarse[j * (cn + 1) + i] = g.FieldAt(ox + i * CoarseCell, oz + j * CoarseCell);
            minHeight = float.MaxValue;
            foreach (var v in fine) minHeight = Mathf.Min(minHeight, v);
            foreach (var v in coarse) minHeight = Mathf.Min(minHeight, v);
            System.Func<float, float, bool> hole = (cx, cz) => cx >= x0 - 0.1f && cx + CoarseCell <= x1 + 0.1f && cz >= z0 - 0.1f && cz + CoarseCell <= z1 + 0.1f;
            for (int cj = 0; cj < cn; cj += CoarseChunk)
                for (int ci = 0; ci < cn; ci += CoarseChunk)
                    AddChunk(root.transform, "Coarse", coarse, cn, cn, ox, oz, CoarseCell, ci, cj, CoarseChunk, hole, material, colliders);
            return root;
        }

        static float Snap(float v, bool up) => (up ? Mathf.Ceil(v / CoarseCell) : Mathf.Floor(v / CoarseCell)) * CoarseCell;

        static void AddChunk(Transform parent, string name, float[] h, int nx, int nz, float ox, float oz, float cell,
            int ci, int cj, int size, System.Func<float, float, bool> hole, Material material, bool collider)
        {
            int w = Mathf.Min(size, nx - ci), d = Mathf.Min(size, nz - cj);
            var verts = new Vector3[(w + 1) * (d + 1)];
            var normals = new Vector3[verts.Length];
            var uvs = new Vector2[verts.Length];
            int stride = nx + 1;
            for (int j = 0; j <= d; j++)
                for (int i = 0; i <= w; i++)
                {
                    int gi = ci + i, gj = cj + j;
                    float x = ox + gi * cell, z = oz + gj * cell;
                    float y = h[gj * stride + gi];
                    int v = j * (w + 1) + i;
                    verts[v] = new Vector3(x, y, z);
                    float hl = h[gj * stride + Mathf.Max(gi - 1, 0)], hr = h[gj * stride + Mathf.Min(gi + 1, nx)];
                    float hd = h[Mathf.Max(gj - 1, 0) * stride + gi], hu = h[Mathf.Min(gj + 1, nz) * stride + gi];
                    normals[v] = new Vector3(hl - hr, 2f * cell, hd - hu).normalized;
                    uvs[v] = new Vector2(x, z) / 8f;
                }
            var tris = new List<int>(w * d * 6);
            for (int j = 0; j < d; j++)
                for (int i = 0; i < w; i++)
                {
                    if (hole != null && hole(ox + (ci + i) * cell, oz + (cj + j) * cell)) continue;
                    int a = j * (w + 1) + i, b = a + 1, c = a + w + 1, e = c + 1;
                    tris.Add(a); tris.Add(c); tris.Add(b);
                    tris.Add(b); tris.Add(c); tris.Add(e);
                }
            if (tris.Count == 0) return;
            var mesh = new Mesh { name = "TrackGround" + name, indexFormat = verts.Length > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.vertices = verts;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();

            var go = new GameObject($"{name} {ci}/{cj}", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            if (collider) go.AddComponent<MeshCollider>().sharedMesh = mesh;
        }

        /// <summary>A 6 m curtain hanging from the fine grid's outer edge, hiding any gap to the coarse ring.</summary>
        static void AddSkirt(Transform parent, float[] h, int nx, int nz, float ox, float oz, Material material)
        {
            var edge = new List<(int i, int j)>();
            for (int i = 0; i < nx; i++) edge.Add((i, 0));
            for (int j = 0; j < nz; j++) edge.Add((nx, j));
            for (int i = nx; i > 0; i--) edge.Add((i, nz));
            for (int j = nz; j > 0; j--) edge.Add((0, j));
            int m = edge.Count;
            var verts = new Vector3[m * 2];
            var normals = new Vector3[m * 2];
            for (int k = 0; k < m; k++)
            {
                var (i, j) = edge[k];
                float x = ox + i * FineCell, z = oz + j * FineCell, y = h[j * (nx + 1) + i];
                verts[k * 2] = new Vector3(x, y - 0.05f, z);
                verts[k * 2 + 1] = new Vector3(x, y - 6f, z);
                normals[k * 2] = normals[k * 2 + 1] = Vector3.up;
            }
            var tris = new int[m * 12];
            for (int k = 0; k < m; k++)
            {
                int a = k * 2, b = ((k + 1) % m) * 2, t = k * 12;
                // Both faces, so it hides the gap from either side.
                tris[t] = a; tris[t + 1] = b; tris[t + 2] = a + 1;
                tris[t + 3] = a + 1; tris[t + 4] = b; tris[t + 5] = b + 1;
                tris[t + 6] = a; tris[t + 7] = a + 1; tris[t + 8] = b;
                tris[t + 9] = a + 1; tris[t + 10] = b + 1; tris[t + 11] = b;
            }
            var mesh = new Mesh { name = "TrackGroundSkirt", indexFormat = IndexFormat.UInt32, vertices = verts, normals = normals, triangles = tris };
            mesh.RecalculateBounds();
            var go = new GameObject("Skirt", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
        }
    }
}
