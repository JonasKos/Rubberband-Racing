using UnityEngine;
using UnityEngine.Rendering;

namespace RubberbandRacing.Vehicle
{
    /// <summary>
    /// All tyre marks of the scene in one dynamic mesh: a ring buffer of quads, each joining a wheel's previous
    /// mark to its new one, so the oldest marks are overwritten first. Alpha (vertex colour) = how hard the tyre slid.
    /// Lives under the race world when there is one, so it hides and goes away with it.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class Skidmarks : MonoBehaviour
    {
        public const int MaxMarks = 4096;
        const float MinSpacing = 0.4f, MaxGap = 3f, Lift = 0.015f;

        struct Mark
        {
            public Vector3 pos, left, right;
            public bool live;
        }

        static Skidmarks s_instance;

        readonly Mark[] _marks = new Mark[MaxMarks];
        Vector3[] _verts;
        Color32[] _colors;
        Vector2[] _uvs;
        Mesh _mesh;
        int _next;
        bool _dirty;

        /// <summary>The scene's skidmark layer, created on first use (under <paramref name="parent"/>).</summary>
        public static Skidmarks Get(Material material, Transform parent)
        {
            if (s_instance) return s_instance;
            var go = new GameObject("Skidmarks", typeof(MeshFilter), typeof(MeshRenderer), typeof(Skidmarks));
            if (parent) go.transform.SetParent(parent, false);
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            s_instance = go.GetComponent<Skidmarks>();
            return s_instance;
        }

        /// <summary>Removes every mark (e.g. a new time trial).</summary>
        public static void ClearAll()
        {
            if (s_instance) Destroy(s_instance.gameObject);
            s_instance = null;
        }

        void Awake()
        {
            _verts = new Vector3[MaxMarks * 4];
            _colors = new Color32[MaxMarks * 4];
            _uvs = new Vector2[MaxMarks * 4];
            var tris = new int[MaxMarks * 6];
            for (int i = 0; i < MaxMarks; i++)
            {
                int v = i * 4, t = i * 6;
                tris[t] = v; tris[t + 1] = v + 2; tris[t + 2] = v + 1;
                tris[t + 3] = v + 2; tris[t + 4] = v + 3; tris[t + 5] = v + 1;
                _uvs[v] = new Vector2(0, 0); _uvs[v + 1] = new Vector2(1, 0); _uvs[v + 2] = new Vector2(0, 1); _uvs[v + 3] = new Vector2(1, 1);
            }
            _mesh = new Mesh { name = "Skidmarks", indexFormat = IndexFormat.UInt32 };
            _mesh.MarkDynamic();
            _mesh.vertices = _verts;
            _mesh.colors32 = _colors;
            _mesh.uv = _uvs;
            _mesh.triangles = tris;
            _mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 100000f);
            GetComponent<MeshFilter>().sharedMesh = _mesh;
        }

        /// <summary>
        /// Lays a mark at a wheel's contact point. <paramref name="last"/> is the index this wheel returned last time
        /// (-1 = start a new streak). Returns the index to pass next time.
        /// </summary>
        public int Add(Vector3 point, Vector3 normal, Vector3 direction, float width, float intensity, int last)
        {
            if (intensity <= 0f) return -1;
            ref var prev = ref _marks[last >= 0 ? last : 0];
            bool joined = last >= 0 && prev.live;
            if (joined)
            {
                float d = (point - prev.pos).sqrMagnitude;
                if (d < MinSpacing * MinSpacing) return last;
                if (d > MaxGap * MaxGap) joined = false;
            }

            Vector3 side = Vector3.Cross(direction, normal).normalized * (width * 0.5f);
            Vector3 p = point + normal * Lift;
            int idx = _next;
            _next = (_next + 1) % MaxMarks;
            // A joined streak shares the previous mark's edge.
            if (joined && last == idx) joined = false;
            Vector3 pl = joined ? _marks[last].left : p + side, pr = joined ? _marks[last].right : p - side;
            _marks[idx] = new Mark { pos = point, left = p + side, right = p - side, live = true };

            int v = idx * 4;
            byte a = (byte)(Mathf.Clamp01(intensity) * 255f);
            _verts[v] = pl; _verts[v + 1] = pr; _verts[v + 2] = p + side; _verts[v + 3] = p - side;
            var c = new Color32(255, 255, 255, joined ? a : (byte)0);
            _colors[v] = c; _colors[v + 1] = c;
            _colors[v + 2] = new Color32(255, 255, 255, a); _colors[v + 3] = new Color32(255, 255, 255, a);
            _dirty = true;
            return idx;
        }

        void LateUpdate()
        {
            if (!_dirty) return;
            _dirty = false;
            _mesh.vertices = _verts;
            _mesh.colors32 = _colors;
        }

        void OnDestroy()
        {
            if (s_instance == this) s_instance = null;
            if (_mesh) Destroy(_mesh);
        }
    }
}
