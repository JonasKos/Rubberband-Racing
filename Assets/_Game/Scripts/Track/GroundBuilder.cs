using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace RubberbandRacing.Track
{
    /// <summary>
    /// Builds the ground meshes (with colliders) from a <see cref="GroundSurface"/>: a fine grid (5 m) over the
    /// track plus a margin, and a coarse ring (40 m) out to the horizon plain, both in chunks. A skirt hangs from
    /// the fine grid's border so the resolution change can't open cracks, and a level plain beyond to the horizon.
    /// Vertex colours carry the terrain zones for the ground shader (M6g): r = mown stadium lawn, g = outer grass.
    /// (Chunked meshes rather than a Unity Terrain: the dive's swell scales the world, which Terrain ignores.)
    /// </summary>
    public static class GroundBuilder
    {
        public const float FineCell = 5f, CoarseCell = 40f, Margin = 400f, OuterHalf = 7000f;
        const int FineChunk = 64, CoarseChunk = 50;

        /// <summary>The ground's meshes as arrays (pure, so it can run on a worker thread; M6l).</summary>
        public class Plan
        {
            public readonly List<(string objectName, MeshData mesh)> chunks = new List<(string, MeshData)>();
            public MeshData skirt;
            /// <summary>The lakes' water surfaces (null without lakes; M6m).</summary>
            public MeshData water;
            /// <summary>Lowest ground height built (the horizon plain goes under it).</summary>
            public float minHeight;
            internal float[] fine;
            internal Vector2 origin;
            internal int stride;

            // Match the two rendered triangles in AddChunk. The analytic field can
            // differ from their interpolation by more than the height of a blade.
            public float MeshHeight(Vector3 p)
            {
                float x = (p.x - origin.x) / FineCell, z = (p.z - origin.y) / FineCell;
                int i = Mathf.FloorToInt(x), j = Mathf.FloorToInt(z);
                int k = i + stride * j;
                x -= i;
                z -= j;
                float b = fine[k+1], c = fine[k+stride];
                return x + z <= 1
                    ? fine[k]*(1-x-z) + b*x + c*z
                    : fine[k+stride+1]*(x+z-1) + b*(1-z) + c*(1-x);
            }
        }

        /// <param name="minHeight">Lowest ground height built (the horizon plain goes under it).</param>
        public static GameObject Build(Transform parent, GroundSurface g, Material material, out float minHeight, bool colliders = true)
        {
            var plan = MakePlan(g);
            minHeight = plan.minHeight;
            var root = CreateRoot(parent);
            foreach (var c in plan.chunks)
            {
                var go = AddPart(root.transform, c.objectName, c.mesh.ToMesh(), material);
                if (colliders) go.AddComponent<MeshCollider>().sharedMesh = go.GetComponent<MeshFilter>().sharedMesh;
            }
            if (plan.skirt != null) AddPart(root.transform, "Skirt", plan.skirt.ToMesh(), material);
            return root;
        }

        public static GameObject CreateRoot(Transform parent)
        {
            var root = new GameObject("Ground");
            root.transform.SetParent(parent, false);
            return root;
        }

        /// <summary>The ground's heights, zones and chunk meshes (thread-safe: no Unity objects).</summary>
        public static Plan MakePlan(GroundSurface g)
        {
            var plan = new Plan();
            // Fine region: the track plus a margin, snapped to the coarse grid.
            Rect tr = g.TrackRect;
            float x0 = Snap(tr.xMin - Margin, false), z0 = Snap(tr.yMin - Margin, false);
            float x1 = Snap(tr.xMax + Margin, true), z1 = Snap(tr.yMax + Margin, true);
            int fx = Mathf.RoundToInt((x1 - x0) / FineCell), fz = Mathf.RoundToInt((z1 - z0) / FineCell);
            var fine = new float[(fx + 1) * (fz + 1)];
            plan.fine = fine;
            plan.origin = new Vector2(x0, z0);
            plan.stride = fx+1;
            var fineZones = new Color32[fine.Length];
            Vector2 woodsOff = FoliagePlacer.WoodsOffset(g);
            for (int j = 0; j <= fz; j++)
                for (int i = 0; i <= fx; i++)
                {
                    int k = j * (fx + 1) + i;
                    fine[k] = g.HeightAt(x0 + i * FineCell, z0 + j * FineCell, out float d);
                    fineZones[k] = ZoneColour(d, FoliagePlacer.WoodsAt(x0 + i * FineCell, z0 + j * FineCell, woodsOff, d));
                }
            for (int cj = 0; cj < fz; cj += FineChunk)
                for (int ci = 0; ci < fx; ci += FineChunk)
                    AddChunk(plan, "Fine", fine, fineZones, fx, fz, x0, z0, FineCell, ci, cj, FineChunk, null);
            plan.skirt = Skirt(fine, fineZones, fx, fz, x0, z0);

            // Coarse ring around it, centred on the track.
            Vector2 c = new Vector2(Mathf.Round(g.Centre.x / CoarseCell) * CoarseCell, Mathf.Round(g.Centre.y / CoarseCell) * CoarseCell);
            float ox = c.x - OuterHalf, oz = c.y - OuterHalf;
            int cn = Mathf.RoundToInt(2f * OuterHalf / CoarseCell);
            var coarse = new float[(cn + 1) * (cn + 1)];
            var coarseZones = new Color32[coarse.Length];
            for (int j = 0; j <= cn; j++)
                for (int i = 0; i <= cn; i++)
                {
                    float x = ox + i * CoarseCell, z = oz + j * CoarseCell;
                    int k = j * (cn + 1) + i;
                    coarse[k] = g.FieldAt(x, z);
                    float cd = g.Distance.At(x, z);
                    coarseZones[k] = ZoneColour(cd, FoliagePlacer.WoodsAt(x, z, woodsOff, cd));
                }
            float minHeight = float.MaxValue;
            foreach (var v in fine) minHeight = Mathf.Min(minHeight, v);
            foreach (var v in coarse) minHeight = Mathf.Min(minHeight, v);
            plan.minHeight = minHeight;
            System.Func<float, float, bool> hole = (cx, cz) => cx >= x0 - 0.1f && cx + CoarseCell <= x1 + 0.1f && cz >= z0 - 0.1f && cz + CoarseCell <= z1 + 0.1f;
            for (int cj = 0; cj < cn; cj += CoarseChunk)
                for (int ci = 0; ci < cn; ci += CoarseChunk)
                    AddChunk(plan, "Coarse", coarse, coarseZones, cn, cn, ox, oz, CoarseCell, ci, cj, CoarseChunk, hole);
            plan.water = Water(g.Lakes);
            return plan;
        }

        /// <summary>Water rings out to just past the shore, so its edge tucks under the bank.</summary>
        static readonly float[] WaterRings = { 0f, 0.3f, 0.55f, 0.72f, 0.84f, 0.92f, 0.97f, 1f, 1.06f };
        const int WaterSegments = 72;

        /// <summary>
        /// One flat polar mesh per lake at its level. Vertex colour r = nearness to the shore (0 in open water, 1 at
        /// the shore), for the shallows' tint.
        /// </summary>
        public static MeshData Water(GroundLakes lakes)
        {
            if (lakes == null || lakes.lakes.Count == 0) return null;
            int rings = WaterRings.Length, per = 1 + (rings - 1) * WaterSegments;
            var verts = new List<Vector3>(per * lakes.lakes.Count);
            var cols = new List<Color32>(verts.Capacity);
            var tris = new List<int>();
            foreach (var l in lakes.lakes)
            {
                int b = verts.Count;
                verts.Add(new Vector3(l.centre.x, l.level, l.centre.y));
                cols.Add(new Color32(0, 0, 0, 255));
                for (int r = 1; r < rings; r++)
                {
                    float s = WaterRings[r];
                    byte shore = (byte)Mathf.RoundToInt(Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.6f, 1f, s)) * 255f);
                    for (int a = 0; a < WaterSegments; a++)
                    {
                        var p = l.Point(a * Mathf.PI * 2f / WaterSegments, s);
                        verts.Add(new Vector3(p.x, l.level, p.y));
                        cols.Add(new Color32(shore, 0, 0, 255));
                    }
                }
                // Centre fan, then quads between rings (wound to face up).
                for (int a = 0; a < WaterSegments; a++)
                {
                    int a1 = (a + 1) % WaterSegments;
                    tris.Add(b); tris.Add(b + 1 + a1); tris.Add(b + 1 + a);
                }
                for (int r = 1; r < rings - 1; r++)
                {
                    int i0 = b + 1 + (r - 1) * WaterSegments, i1 = i0 + WaterSegments;
                    for (int a = 0; a < WaterSegments; a++)
                    {
                        int a1 = (a + 1) % WaterSegments;
                        tris.Add(i0 + a); tris.Add(i0 + a1); tris.Add(i1 + a1);
                        tris.Add(i0 + a); tris.Add(i1 + a1); tris.Add(i1 + a);
                    }
                }
            }
            var normals = new Vector3[verts.Count];
            for (int k = 0; k < normals.Length; k++) normals[k] = Vector3.up;
            return new MeshData { name = "TrackLakes", vertices = verts.ToArray(), normals = normals, colors = cols.ToArray(), triangles = tris.ToArray() };
        }

        /// <summary>One ground mesh under the ground root, not casting shadows.</summary>
        public static GameObject AddPart(Transform parent, string name, Mesh mesh, Material material)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = material;
            // Gentle hills under a high sun barely shade themselves; skipping the ground saves the 600 m cascades a lot.
            mr.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        /// <summary>Terrain zones (see <see cref="GroundSurface.Zones"/>) as a vertex colour.</summary>
        public static Color32 ZoneColour(float roadDistance, float woods = 0f)
        {
            Vector2 z = GroundSurface.Zones(roadDistance);
            // b = woods cover (M6m): the forest floor under the trees.
            return new Color32((byte)Mathf.RoundToInt(z.x * 255f), (byte)Mathf.RoundToInt(z.y * 255f), (byte)Mathf.RoundToInt(Mathf.Clamp01(woods) * 255f), 255);
        }

        /// <summary>
        /// The level plain to the horizon: one big quad at <see cref="GroundSurface.PlainHeight"/>, just under the
        /// ground ring's outer edge (which flattens to that height), in the outer-grass zone.
        /// </summary>
        public static GameObject BuildPlain(Transform parent, GroundSurface g, Material material, float size)
        {
            float h = size * 0.5f, y = g.PlainHeight - 0.3f;
            Vector2 c = g.Centre;
            var mesh = new Mesh
            {
                name = "TrackGroundPlain",
                vertices = new[] { new Vector3(c.x - h, y, c.y - h), new Vector3(c.x - h, y, c.y + h), new Vector3(c.x + h, y, c.y + h), new Vector3(c.x + h, y, c.y - h) },
                normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up },
                colors32 = new[] { ZoneColour(1e5f), ZoneColour(1e5f), ZoneColour(1e5f), ZoneColour(1e5f) },
                triangles = new[] { 0, 1, 2, 0, 2, 3 },
            };
            mesh.RecalculateBounds();
            var go = new GameObject("Plain", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        static float Snap(float v, bool up) => (up ? Mathf.Ceil(v / CoarseCell) : Mathf.Floor(v / CoarseCell)) * CoarseCell;

        static void AddChunk(Plan plan, string name, float[] h, Color32[] zones, int nx, int nz, float ox, float oz, float cell,
            int ci, int cj, int size, System.Func<float, float, bool> hole)
        {
            int w = Mathf.Min(size, nx - ci), d = Mathf.Min(size, nz - cj);
            var verts = new Vector3[(w + 1) * (d + 1)];
            var normals = new Vector3[verts.Length];
            var uvs = new Vector2[verts.Length];
            var cols = new Color32[verts.Length];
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
                    cols[v] = zones[gj * stride + gi];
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
            plan.chunks.Add(($"{name} {ci}/{cj}", new MeshData
            {
                name = "TrackGround" + name, vertices = verts, normals = normals, uv = uvs, colors = cols, triangles = tris.ToArray(),
            }));
        }

        /// <summary>A 6 m curtain hanging from the fine grid's outer edge, hiding any gap to the coarse ring.</summary>
        static MeshData Skirt(float[] h, Color32[] zones, int nx, int nz, float ox, float oz)
        {
            var edge = new List<(int i, int j)>();
            for (int i = 0; i < nx; i++) edge.Add((i, 0));
            for (int j = 0; j < nz; j++) edge.Add((nx, j));
            for (int i = nx; i > 0; i--) edge.Add((i, nz));
            for (int j = nz; j > 0; j--) edge.Add((0, j));
            int m = edge.Count;
            var verts = new Vector3[m * 2];
            var normals = new Vector3[m * 2];
            var cols = new Color32[m * 2];
            for (int k = 0; k < m; k++)
            {
                var (i, j) = edge[k];
                float x = ox + i * FineCell, z = oz + j * FineCell, y = h[j * (nx + 1) + i];
                verts[k * 2] = new Vector3(x, y - 0.05f, z);
                verts[k * 2 + 1] = new Vector3(x, y - 6f, z);
                normals[k * 2] = normals[k * 2 + 1] = Vector3.up;
                cols[k * 2] = cols[k * 2 + 1] = zones[j * (nx + 1) + i];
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
            return new MeshData { name = "TrackGroundSkirt", vertices = verts, normals = normals, colors = cols, triangles = tris };
        }
    }
}
