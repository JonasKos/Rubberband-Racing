using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace RubberbandRacing.Track
{
    /// <summary>
    /// Draws the park's trees and bushes (plan M6h) with GPU instancing: instances are binned into square cells, and
    /// for every camera that renders, each cell in view (or close enough to cast shadows into it) draws each kind with one instanced
    /// call, the near mesh close to the camera and the far mesh beyond. Matrices are
    /// rebuilt only when the world moves (the dive's swell) or the trees grow.
    /// <para>The dive: <see cref="SetGrow"/> grows the trees in a wave outward from the start point as the world
    /// swells, so nothing pops in at the swap.</para>
    /// <para>The graphics preset (M6l, <see cref="Look.GraphicsQuality"/>) sets the share of instances drawn (a fixed
    /// random subset per instance, so lowering it only removes trees), how far cells are drawn, the near-mesh distance
    /// and the shadow range.</para>
    /// </summary>
    public class FoliageRenderer : MonoBehaviour
    {
        /// <summary>Cell size (m): small enough for tight culling, LOD and shadow ranges, big enough to keep draw calls few (M6l: was 500).</summary>
        public const float CellSize = 250f;
        const int MaxBatch = 1023;
        const int Kinds = 4;

        internal sealed class Cell
        {
            public Bounds localBounds;
            public readonly List<Matrix4x4>[] local = new List<Matrix4x4>[Kinds];
            public int revision;
            public readonly Matrix4x4[][] matrices = new Matrix4x4[Kinds][];
            public readonly int[] count = new int[Kinds];
        }

        List<Cell> _cells;
        // Per frame and camera: the visible instances per kind × LOD × shadow mode.
        const int Groups = Kinds * 2 * 2;
        readonly Matrix4x4[][] _groupMatrices = new Matrix4x4[Groups][];
        readonly int[] _groupCount = new int[Groups];
        readonly Bounds[] _groupBounds = new Bounds[Groups];
        readonly bool[] _groupHas = new bool[Groups];
        Material _material;
        TrackWorld _world;
        Matrix4x4 _builtFor;
        float _grow = 1f, _builtGrow = -1f, _builtDensity = -1f;
        Vector2 _origin;
        int _revision;
        float _front, _width;
        readonly Plane[] _planes = new Plane[6];

        public int InstanceCount { get; private set; }
        /// <summary>Instanced draw calls issued this frame so far, over all cameras (for profiling).</summary>
        public int LastDrawCalls { get; private set; }
        /// <summary>Instances and triangles submitted for the main camera's last render, and the CPU time it took (ms).</summary>
        public int LastInstances { get; private set; }
        public long LastTriangles { get; private set; }
        public double LastDrawMs { get; private set; }

        static readonly int LeafCardsId = Shader.PropertyToID("_RbrLeafCards");

        public static FoliageRenderer Create(Transform parent, List<FoliageInstance> plan, Material material, TrackWorld world)
        {
            return Create(parent, Bin(plan), material, world);
        }

        internal static FoliageRenderer Create(Transform parent, List<Cell> cells, Material material, TrackWorld world)
        {
            var go = new GameObject("Foliage");
            go.transform.SetParent(parent, false);
            var r = go.AddComponent<FoliageRenderer>();
            r._material = material;
            // The near meshes' leaf cards (M6m round 8); a global so the shared material asset stays unchanged.
            Shader.SetGlobalTexture(LeafCardsId, FoliageMeshes.LeafTexture());
            r._world = world;
            r._cells = cells;
            foreach (var c in cells)
                foreach (var group in c.local) r.InstanceCount += group.Count;
            return r;
        }

        // Run alongside procedural placement. No Unity objects are created on the worker.
        internal static List<Cell> Bin(List<FoliageInstance> plan)
        {
            var cells = new List<Cell>();
            var byKey = new Dictionary<long, Cell>();
            foreach (var f in plan)
            {
                int cx = Mathf.FloorToInt(f.position.x / CellSize), cz = Mathf.FloorToInt(f.position.z / CellSize);
                long key = ((long)cx << 32) ^ (uint)cz;
                if (!byKey.TryGetValue(key, out var cell))
                {
                    cell = new Cell { localBounds = new Bounds(f.position, Vector3.zero) };
                    for (int k = 0; k < Kinds; k++) cell.local[k] = new List<Matrix4x4>();
                    byKey[key] = cell;
                    cells.Add(cell);
                }
                float y = f.scale * (f.stretch > 0f ? f.stretch : 1f);
                cell.local[(int)f.kind].Add(Matrix4x4.TRS(f.position, Quaternion.Euler(0f, f.yaw, 0f),
                    new Vector3(f.scale, y, f.scale)));
                float h = FoliagePlacer.Heights[(int)f.kind] * f.scale * Mathf.Max(1f, f.stretch) * 1.15f, r = FoliagePlacer.Radii[(int)f.kind] * f.scale;
                cell.localBounds.Encapsulate(new Bounds(f.position + Vector3.up * (h * 0.5f - FoliageMeshes.Sink * 0.5f), new Vector3(2f * r, h + FoliageMeshes.Sink, 2f * r)));
            }
            foreach (var c in cells)
                for (int k = 0; k < Kinds; k++)
                    c.matrices[k] = new Matrix4x4[c.local[k].Count];
            return cells;
        }

        public void SetGrow(float amount, Vector3 origin)
        {
            var o = new Vector2(origin.x, origin.z);
            if (o != _origin) { _origin = o; _builtGrow = -1f; }
            _grow = Mathf.Clamp01(amount);
        }

        /// <summary>The wave's growth at a distance from the start point for a grow amount (0…1).</summary>
        public static float GrowAt(float amount, float distance)
        {
            if (amount >= 1f) return 1f;
            if (amount <= 0f) return 0f;
            float front = 40f * Mathf.Pow(12000f / 40f, amount);
            return Growth(front, .4f * front + 30f, distance);
        }

        static float Growth(float front, float width, float distance)
        {
            float g = Mathf.Clamp01((front - distance) / width);
            return g * g * (3f - 2f * g);
        }

        void BeginMatrices(Matrix4x4 toWorld, float density)
        {
            if (toWorld == _builtFor && density == _builtDensity && _grow == _builtGrow) return;
            _builtFor = toWorld;
            _builtGrow = _grow;
            _builtDensity = density;
            _front = 40f * Mathf.Pow(12000f / 40f, _grow);
            _width = .4f * _front + 30f;
            _revision++;
        }

        // During the swell, touch only cells needed by this view. Share the result with other
        // cameras and ray queries, including off-camera shadow casters. Mature cells stay cached.
        void EnsureMatrices(Cell c)
        {
            if (c.revision == _revision) return;
            c.revision = _revision;
            bool wave = _builtGrow < 1f;
            for (int k = 0; k < Kinds; k++)
            {
                var items = c.local[k];
                var output = c.matrices[k];
                int n = 0;
                for (int i = 0; i < items.Count; i++)
                {
                    var m = items[i];
                    var pos = new Vector3(m.m03, m.m13, m.m23);
                    if (_builtDensity < 1f && Keep(pos) >= _builtDensity) continue;
                    if (wave)
                    {
                        float dx = pos.x - _origin.x, dz = pos.z - _origin.y;
                        float g = Growth(_front, _width, Mathf.Sqrt(dx * dx + dz * dz));
                        if (g <= .01f) continue;
                        // Yaw only. Scale the tree, never its translation or the homogeneous row.
                        m.m00 *= g; m.m02 *= g; m.m11 *= g; m.m20 *= g; m.m22 *= g;
                    }
                    var p = _builtFor.MultiplyPoint3x4(pos);
                    m.m03 = p.x; m.m13 = p.y; m.m23 = p.z;
                    output[n++] = m;
                }
                c.count[k] = n;
            }
        }

        // Share the raster transforms, but only keep batches within reach of a lighting
        // or reflection ray. Keep off-camera blockers and avoid a full scene rebuild
        // when crossing a cell boundary. Handles belong to one acceleration structure.
        internal sealed class RayCells
        {
            readonly FoliageRenderer _source;
            readonly uint _firstId;
            readonly List<int>[] _handles;
            readonly Bounds[] _bounds;
            Vector3 _centre;
            float _radius;

            internal RayCells(FoliageRenderer source, float density, uint firstId)
            {
                _source = source;
                _firstId = firstId;
                var toWorld = source.transform.localToWorldMatrix;
                source.BeginMatrices(toWorld, density);
                _handles = new List<int>[source._cells.Count];
                _bounds = new Bounds[source._cells.Count];
                for (int i = 0; i < _bounds.Length; i++)
                    _bounds[i] = TransformBounds(toWorld, source._cells[i].localBounds);
            }

            internal void Update(RayTracingAccelerationStructure scene, Camera camera)
            {
                // Include the corners on ultrawide screens. TraceLighting uses 180 m
                // of eye depth, the road 110 m plus a 130 m reflection, and both
                // can launch a secondary 250 m sun ray from the hit.
                float halfHeight = Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * .5f);
                float corner = Mathf.Sqrt(1 + halfHeight * halfHeight * (1 + camera.aspect * camera.aspect));
                float reach = Mathf.Max(180 * corner, 110 * corner + 130) + 250;
                var position = camera.transform.position;
                if ((position - _centre).magnitude + reach <= _radius) return;
                _centre = position;
                _radius = reach + 50;
                float leave = _radius + 100;
                for (int i = 0; i < _bounds.Length; i++)
                {
                    float d2 = _bounds[i].SqrDistance(position);
                    var handles = _handles[i];
                    if (handles != null && handles.Count != 0)
                    {
                        if (d2 <= leave * leave) continue;
                        foreach (int handle in handles) scene.RemoveInstance(handle);
                        handles.Clear();
                    }
                    else if (d2 <= _radius * _radius)
                    {
                        _handles[i] ??= new List<int>(Kinds);
                        AddCell(scene, _source._cells[i], _handles[i]);
                    }
                }
            }

            void AddCell(RayTracingAccelerationStructure scene, Cell cell, List<int> handles)
            {
                _source.EnsureMatrices(cell);
                for (int k = 0; k < Kinds; k++)
                {
                    if (cell.count[k] == 0) continue;
                    var config = new RayTracingMeshInstanceConfig(FoliageMeshes.Get((FoliageKind)k, 1), 0, _source._material)
                    {
                        enableTriangleCulling = false
                    };
                    for (int start = 0; start < cell.count[k]; start += MaxBatch)
                    {
                        int count = Mathf.Min(MaxBatch, cell.count[k] - start);
                        // IDs in the foliage range all resolve to the same canopy material.
                        int handle = scene.AddInstances(config, cell.matrices[k], count, start, _firstId);
                        if (handle != 0) handles.Add(handle);
                    }
                }
            }
        }

        /// <summary>A fixed random number (0..1) per instance: those below the preset's density are drawn.</summary>
        static float Keep(Vector3 p)
        {
            unchecked
            {
                uint h = (uint)Mathf.RoundToInt(p.x * 8f) * 73856093u ^ (uint)Mathf.RoundToInt(p.z * 8f) * 19349663u;
                h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;
                return (h & 0xffffff) / 16777216f;
            }
        }

        // Drawn per camera as it starts rendering, so every camera gets its own culling and LODs, including ones
        // rendered by hand (look shots, reflection probes) and the Scene view.
        void OnEnable() => RenderPipelineManager.beginCameraRendering += Draw;
        void OnDisable() => RenderPipelineManager.beginCameraRendering -= Draw;

        void LateUpdate() => LastDrawCalls = 0;

        void Draw(ScriptableRenderContext ctx, Camera cam)
        {
            if (!_material || _cells.Count == 0 || !cam) return;
            if (cam.cameraType == CameraType.Preview) return;
            if (_world && !_world.Visible) return;
            if (_grow <= 0f) return;
            var toWorld = transform.localToWorldMatrix;
            var q = Look.GraphicsQuality.Current;
            float density = Mathf.Clamp01(q.foliageDensity);
            BeginMatrices(toWorld, density);
            float shadowDistance = Mathf.Min(q.foliageShadowDistance, q.shadowDistance);

            var sw = System.Diagnostics.Stopwatch.StartNew();
            int instances = 0;
            long tris = 0;
            Vector3 camPos = cam.transform.position;
            GeometryUtility.CalculateFrustumPlanes(cam, _planes);
            bool reflection = cam.cameraType == CameraType.Reflection;

            // The visible cells' instances are gathered per kind, LOD and shadow mode into contiguous buffers, so each
            // group is drawn with a few big instanced calls (M6l: one call per cell and kind cost ~3 ms of render thread
            // over the main, depth and shadow passes).
            for (int g = 0; g < Groups; g++) { _groupCount[g] = 0; _groupHas[g] = false; }
            foreach (var c in _cells)
            {
                Bounds wb = TransformBounds(toWorld, c.localBounds);
                float dist = Mathf.Sqrt(wb.SqrDistance(camPos));
                if (dist > q.foliageDistance) continue;
                bool inView = reflection || GeometryUtility.TestPlanesAABB(_planes, wb);
                bool shadows = !reflection && dist < shadowDistance;
                if (!inView && !shadows) continue;
                EnsureMatrices(c);
                int lod = dist < q.foliageNearLod && !reflection ? 0 : 1;
                for (int k = 0; k < Kinds; k++)
                {
                    int n = c.count[k];
                    if (n == 0) continue;
                    // Bushes cast no shadows: under the woods and at their edge, theirs fall where nobody sees them.
                    bool cast = shadows && k != (int)FoliageKind.Bush;
                    if (!inView && !cast) continue;
                    int g = (k * 2 + lod) * 2 + (cast ? 1 : 0);
                    int at = _groupCount[g];
                    if (_groupMatrices[g] == null || _groupMatrices[g].Length < at + n)
                        System.Array.Resize(ref _groupMatrices[g], Mathf.Max(at + n, (_groupMatrices[g]?.Length ?? 0) * 2, 256));
                    System.Array.Copy(c.matrices[k], 0, _groupMatrices[g], at, n);
                    _groupCount[g] = at + n;
                    if (_groupHas[g]) _groupBounds[g].Encapsulate(wb);
                    else { _groupBounds[g] = wb; _groupHas[g] = true; }
                }
            }
            var rp = new RenderParams(_material) { receiveShadows = true, layer = gameObject.layer, camera = cam };
            for (int g = 0; g < Groups; g++)
            {
                int n = _groupCount[g];
                if (n == 0) continue;
                int k = g / 4, lod = (g / 2) % 2;
                var mesh = FoliageMeshes.Get((FoliageKind)k, lod);
                rp.worldBounds = _groupBounds[g];
                rp.shadowCastingMode = (g & 1) == 1 ? ShadowCastingMode.On : ShadowCastingMode.Off;
                for (int s = 0; s < n; s += MaxBatch)
                {
                    int batch = Mathf.Min(MaxBatch, n - s);
                    Graphics.RenderMeshInstanced(rp, mesh, 0, _groupMatrices[g], batch, s);
                    LastDrawCalls++;
                    instances += batch;
                    tris += (long)batch * TriangleCount(mesh);
                }
            }
            if (cam == Camera.main)
            {
                LastInstances = instances;
                LastTriangles = tris;
                LastDrawMs = sw.Elapsed.TotalMilliseconds;
            }
        }

        static readonly Dictionary<Mesh, int> _tris = new Dictionary<Mesh, int>();
        static int TriangleCount(Mesh m)
        {
            if (!_tris.TryGetValue(m, out int t)) _tris[m] = t = (int)(m.GetIndexCount(0) / 3);
            return t;
        }

        static Bounds TransformBounds(Matrix4x4 m, Bounds b)
        {
            Vector3 c = m.MultiplyPoint3x4(b.center);
            Vector3 e = b.extents;
            Vector3 ax = m.MultiplyVector(new Vector3(e.x, 0, 0)), ay = m.MultiplyVector(new Vector3(0, e.y, 0)), az = m.MultiplyVector(new Vector3(0, 0, e.z));
            var ext = new Vector3(
                Mathf.Abs(ax.x) + Mathf.Abs(ay.x) + Mathf.Abs(az.x),
                Mathf.Abs(ax.y) + Mathf.Abs(ay.y) + Mathf.Abs(az.y),
                Mathf.Abs(ax.z) + Mathf.Abs(ay.z) + Mathf.Abs(az.z));
            // Squashed in the swell, the trees still stand at full height (they only grow): keep the cell tall enough.
            ext.y = Mathf.Max(ext.y, e.y);
            return new Bounds(c, ext * 2f);
        }
    }
}
