using System.Collections.Generic;
using RubberbandRacing.Track;
using RubberbandRacing.Vehicle;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.Rendering;

namespace RubberbandRacing.Look
{
    /// <summary>Shared by shadow, indirect light, car and road rays. Refit moving parts every frame.</summary>
    internal sealed class CircuitRayTracing
    {
        static readonly int SceneId = Shader.PropertyToID("_RbrReflectionScene");
        static readonly int SurfacesId = Shader.PropertyToID("_RbrRaySurfaces");
        // The upper two of DXR's 24 instance bits select constant or foliage records.
        // Otherwise the ID is the first triangle in the surface buffer (CircuitRays.hlsl).
        const uint Constant = 0x800000, Foliage = 0xc00000;
        const uint Objects = 1, Pavement = 2;
        readonly List<Renderer> _moving = new List<Renderer>();
        RayTracingAccelerationStructure _scene;
        FoliageRenderer.RayCells _foliage;
        GraphicsBuffer _surfaces;
        TrackWorld _world;
        TrackArches _arches;
        int _carVersion;
        float _density;
        bool _full;

        // Snapshot while the floor is still visible. Prepare the geometry in small
        // batches during the swell and refit it once at its final height.
        readonly List<(Renderer part, uint mask, uint id, bool moving)> _parts = new();
        SurfaceTable _pending;
        int _nextPart;
        readonly List<Renderer> _rising = new();

        internal void WarmUp(TrackWorld world)
        {
            var mode = GraphicsOptions.RayTracing;
            if (mode == GraphicsOptions.RayMode.Off || !world || !world.Ready)
            {
                Release();
                return;
            }

            // Network cars may arrive over several frames. Finish an outstanding bake
            // before replacing it, without waiting on the render thread for each arrival.
            if (_pending != null && !_pending.Ready) return;
            bool full = mode == GraphicsOptions.RayMode.Full;
            if (_world != world || _arches != world.Arches || _carVersion != CarModel.ReflectionVersion || _full != full)
            {
                Release();
                _world = world;
                _arches = world.Arches;
                _carVersion = CarModel.ReflectionVersion;
                _full = full;
                _pending = new SurfaceTable();
                Collect(world, full, _pending);
                _pending.Schedule();
            }
            if (_pending != null && _pending.Ready)
            {
                _surfaces = _pending.Upload();
                _pending.Dispose();
                _pending = null;
            }
        }

        Camera _preview;

        // Exercise the real inline ray shaders on a tiny offscreen view during loading.
        // Use a single constant material record for all triangles of the preview mesh.
        internal void Prime(Camera camera, Renderer sample)
        {
            _preview = camera;
            using var table = new SurfaceTable();
            uint id = table.Flat(Color.gray);
            table.Schedule();
            _surfaces = table.Upload();
            _parts.Add((sample, Objects, id, false));
            BeginScene(1f);
            AddBatch(false);
        }

        public bool Prepare(Camera camera, float density)
        {
            if (camera != _preview)
            {
                var world = TrackWorld.Current;
                WarmUp(world);
                if (_surfaces == null || !world || !world.Visible) return false;
                if (!world.GridReady)
                {
                    // The stadium becomes active above 2% swell. Build mesh acceleration
                    // structures now, but never trace against the flattened scene.
                    if (world.transform.localScale.y > .03f)
                    {
                        if (_scene == null) BeginScene(density);
                        if (_nextPart < _parts.Count)
                        {
                            AddBatch(true);
                            if (_scene.GetInstanceCount() > 0) _scene.Build();
                        }
                    }
                    return false;
                }
                if (_scene == null || (_full && _density != density)) BeginScene(density);
                if (_nextPart < _parts.Count) AddBatch(false);
                if (_rising.Count != 0)
                {
                    foreach (var part in _rising) _scene.UpdateInstanceTransform(part);
                    _rising.Clear();
                }
                if (_full && world.Foliage)
                    _foliage ??= new FoliageRenderer.RayCells(world.Foliage, density, Foliage);
            }
            _foliage?.Update(_scene, camera);
            if (_scene.GetInstanceCount() == 0) return false;
            foreach (var part in _moving) _scene.UpdateInstanceTransform(part);
            _scene.Build();
            Shader.SetGlobalRayTracingAccelerationStructure(SceneId, _scene);
            Shader.SetGlobalBuffer(SurfacesId, _surfaces);
            return true;
        }

        void BeginScene(float density)
        {
            _scene?.Dispose();
            _moving.Clear();
            _scene = new RayTracingAccelerationStructure(new RayTracingAccelerationStructure.Settings
            {
                managementMode = RayTracingAccelerationStructure.ManagementMode.Manual,
                rayTracingModeMask = RayTracingAccelerationStructure.RayTracingModeMask.Everything,
                layerMask = ~0
            });
            _density = density;
            _foliage = null;
            _nextPart = 0;
            _rising.Clear();
        }

        void AddBatch(bool rising)
        {
            int budget = 60000;
            while (_nextPart < _parts.Count)
            {
                var (part, mask, id, moving) = _parts[_nextPart++];
                if (!part || !part.enabled || !part.gameObject.activeInHierarchy) continue;
                var mesh = part.GetComponent<MeshFilter>().sharedMesh;
                var flags = new RayTracingSubMeshFlags[mesh.subMeshCount];
                System.Array.Fill(flags, RayTracingSubMeshFlags.Enabled | RayTracingSubMeshFlags.ClosestHitOnly);
                int handle = _scene.AddInstance(part, flags, enableTriangleCulling: false, mask: mask, id: id);
                if (handle == 0) continue;
                if (moving) _moving.Add(part);
                else if (rising) _rising.Add(part);
                if (rising && (budget -= (int)mesh.GetIndexCount(0) / 3) <= 0) break;
            }
        }

        void Collect(TrackWorld world, bool full, SurfaceTable surfaces)
        {
            foreach (var part in world.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (part.gameObject == world.Road.gameObject)
                {
                    if (full) Add(part, surfaces, new Color(.105f, .125f, .16f), Pavement);
                }
                else if (part.shadowCastingMode == ShadowCastingMode.On)
                    Add(part, surfaces, new Color(.16f, .18f, .22f));
                else if (full && part.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh)
                {
                    // The ground tiles carry biome weights in vertex colours, not albedo.
                    switch (filter.sharedMesh.name)
                    {
                        case "TrackGroundFine":
                        case "TrackGroundCoarse":
                            Add(part, surfaces, new Color(.12f, .25f, .045f), Pavement);
                            break;
                        case "TrackRunoff":
                            Add(part, surfaces, new Color(.41f, .32f, .21f), Pavement);
                            break;
                    }
                }
            }
            foreach (var car in Object.FindObjectsByType<CarModel>())
            {
                var parts = full ? car.LightingParts : car.ReflectionParts;
                if (!car.isActiveAndEnabled || parts == null) continue;
                for (int i = 0; i < parts.Length; i++)
                {
                    var part = parts[i];
                    var tint = i == 0 ? car.PrimaryColor.linear : new Color(.017f, .017f, .022f);
                    Add(part, surfaces, tint, Objects, car);
                }
            }
        }

        void Add(Renderer part, SurfaceTable surfaces, Color tint, uint mask = Objects, CarModel car = null)
        {
            if (!part || !part.TryGetComponent<MeshFilter>(out var filter)) return;
            var mesh = filter.sharedMesh;
            if (!mesh || mesh.vertexCount == 0) return;
            var id = _full && mask == Objects && mesh.subMeshCount == 1
                ? surfaces.AddMesh(mesh, tint, car) : surfaces.Flat(tint);
            _parts.Add((part, mask, id, car != null));
        }

        // Eight bytes per triangle for secondary hits, including objects behind the camera.
        // The generated stadium and car meshes store their paints in linear vertex colours.
        sealed class SurfaceTable : System.IDisposable
        {
            struct Paint
            {
                public int offset;
                public byte car;
                public Color primary, accent;
            }

            readonly List<Mesh> _meshes = new();
            readonly List<Paint> _paint = new();
            readonly List<(int index, int rgb)> _flat = new();
            int _count;
            Bake _bake;
            JobHandle _job;
            public bool Ready => _job.IsCompleted;

            static int Pack(Color32 c) => c.r | c.g << 8 | c.b << 16;

            public uint Flat(Color tint)
            {
                _flat.Add((_count, Pack(tint)));
                return Constant | (uint)_count++;
            }

            public uint AddMesh(Mesh mesh, Color fallback, CarModel car)
            {
                if (!mesh.isReadable || !mesh.HasVertexAttribute(VertexAttribute.Color) ||
                    !mesh.HasVertexAttribute(VertexAttribute.Normal)) return Flat(fallback);
                int offset = _count;
                _meshes.Add(mesh);
                _paint.Add(new Paint { offset = offset,
                    car = (byte)(car && mesh.HasVertexAttribute(VertexAttribute.TexCoord1) ? 1 : 0),
                    primary = car ? car.PrimaryColor.linear : default, accent = car ? car.AccentColor.linear : default });
                _count += (int)mesh.GetIndexCount(0) / 3;
                return (uint)offset;
            }

            // Mesh snapshots remain valid if a round ends while work is in flight.
            // The job only touches native data, never renderers or other scene objects.
            struct Bake : IJob
            {
                [ReadOnly] public Mesh.MeshDataArray meshes;
                [ReadOnly] public NativeArray<Paint> paint;
                [WriteOnly] public NativeArray<Vector2Int> records;

                public void Execute()
                {
                    for (int i = 0; i < paint.Length; ++i) Encode(meshes[i], paint[i]);
                }

                void Encode(Mesh.MeshData mesh, Paint p)
                {
                    // Stands can contain millions of indices. Keep scratch storage
                    // out of the small per-job Temp arena and release it per mesh.
                    using var indices = new NativeArray<int>(mesh.GetSubMesh(0).indexCount, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
                    using var colors = new NativeArray<Color32>(mesh.vertexCount, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
                    using var normals = new NativeArray<Vector3>(mesh.vertexCount, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
                    mesh.GetIndices(indices, 0);
                    mesh.GetColors(colors);
                    mesh.GetNormals(normals);
                    using var uv = new NativeArray<Vector4>(p.car != 0 ? mesh.vertexCount : 0, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
                    if (p.car != 0) mesh.GetUVs(1, uv);
                    for (int j = 0; j < indices.Length; j += 3)
                    {
                        int v = indices[j];
                        var n = normals[v];
                        Color32 tint = colors[v];
                        if (p.car != 0)
                        {
                            var mask = uv[v];
                            Color c = tint;
                            c *= Color.Lerp(Color.white, p.primary, mask.x);
                            c *= Color.Lerp(Color.white, p.accent, mask.y);
                            tint = mask.w == 4 ? p.primary : c;
                        }
                        records[p.offset + j / 3] = new Vector2Int(Pack(tint), Pack(new Color(
                            n.x * .5f + .5f, n.y * .5f + .5f, n.z * .5f + .5f)));
                    }
                }
            }

            public void Schedule()
            {
                if (_count == 0) Flat(Color.gray);
                _bake.records = new NativeArray<Vector2Int>(_count, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
                foreach (var (index, rgb) in _flat) _bake.records[index] = new Vector2Int(rgb, 0);
                if (_meshes.Count == 0) return;
                _bake.meshes = Mesh.AcquireReadOnlyMeshData(_meshes.ToArray());
                _bake.paint = new NativeArray<Paint>(_paint.ToArray(), Allocator.Persistent);
                _job = _bake.Schedule();
                JobHandle.ScheduleBatchedJobs();
            }

            public void Dispose()
            {
                _job.Complete();
                if (_bake.paint.IsCreated)
                {
                    _bake.meshes.Dispose();
                    _bake.paint.Dispose();
                }
                if (_bake.records.IsCreated) _bake.records.Dispose();
            }

            public GraphicsBuffer Upload()
            {
                _job.Complete();
                // Do not stage a whole circuit's triangle records through the shared
                // D3D12 scratch allocator at grid entry. Map a dedicated upload buffer
                // once, then keep the read-heavy material table in device memory.
                using var upload = new GraphicsBuffer(GraphicsBuffer.Target.CopySource,
                    GraphicsBuffer.UsageFlags.LockBufferForWrite, _count, 8);
                var mapped = upload.LockBufferForWrite<Vector2Int>(0, _count);
                mapped.CopyFrom(_bake.records);
                upload.UnlockBufferAfterWrite<Vector2Int>(_count);
                var buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured | GraphicsBuffer.Target.CopyDestination,
                    _count, 8);
                Graphics.CopyBuffer(upload, buffer);
                return buffer;
            }
        }

        public void Release()
        {
            _preview = null;
            _pending?.Dispose();
            _pending = null;
            _parts.Clear();
            _rising.Clear();
            _scene?.Dispose();
            _scene = null;
            _foliage = null;
            _surfaces?.Dispose();
            _surfaces = null;
            _moving.Clear();
            _world = null;
            _arches = null;
        }
    }
}
