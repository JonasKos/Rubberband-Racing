using UnityEngine;

namespace RubberbandRacing.Band
{
    /// <summary>
    /// Draws a band as a flat rubber ribbon (elliptical cross-section) through the simulation nodes.
    /// The ribbon thins visibly where it is stretched.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class BandRenderer : MonoBehaviour
    {
        [Tooltip("Visual width of the rubber strip (m). Wider than the physical strand so it reads on screen.")]
        public float width = 0.0045f;
        public float thickness = 0.0008f;
        [Tooltip("Height of a resting physics node above the floor (the simulation's strand radius).")]
        public float contactHeight = 0.0012f;

        [Header("Roll (strip twisting onto its edge)")]
        [Tooltip("Max roll in the tightest bends (deg).")]
        [Range(0f, 90f)] public float maxRoll = 72f;
        [Tooltip("In-plane curvature (1/m) where the strip starts to roll. A relaxed 24 cm band is ~26.")]
        public float rollCurvatureStart = 30f;
        [Tooltip("Curvature (1/m) at which the roll reaches its maximum.")]
        public float rollCurvatureFull = 170f;
        [Tooltip("Random unevenness so the band never lies perfectly flat (deg).")]
        public float rollNoise = 14f;
        [Tooltip("Noise cycles around the band.")]
        public float rollNoiseFrequency = 5f;
        [Tooltip("How quickly the roll follows shape changes (1/s).")]
        public float rollResponse = 14f;

        float[] _roll, _rollTarget, _rollTmp;
        float _noiseSeed;
        [Range(4, 12)] public int sides = 8;
        [Tooltip("How strongly stretch thins the strip (1 = volume conserving).")]
        public float thinning = 1.6f;

        [Header("Contact shadow (M6k)")]
        [Tooltip("Width of the soft shadow under the band, × the band's width.")]
        public float shadowWidth = 3.2f;
        [Tooltip("Height above the floor (m) at which the shadow has faded out.")]
        public float shadowFadeHeight = 0.02f;
        /// <summary>Set by the bedroom: the multiply material for the contact shadow (none = no contact shadow).</summary>
        public static Material ContactShadowMaterial;

        Mesh _mesh, _shadow;
        Vector3[] _curve;
        Vector3[] _shadowVerts;
        Color[] _shadowColors;
        MeshRenderer _shadowRenderer;
        Vector3[] _verts;
        Vector3[] _normals;
        int[] _tris;
        int _nodeCount;
        MaterialPropertyBlock _mpb;
        MeshRenderer _renderer;
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        void Awake()
        {
            _mesh = new Mesh { name = "BandRibbon" };
            _mesh.MarkDynamic();
            GetComponent<MeshFilter>().sharedMesh = _mesh;
            _renderer = GetComponent<MeshRenderer>();
            _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            _mpb = new MaterialPropertyBlock();
        }

        public void SetColor(Color c)
        {
            if (_renderer == null) Awake();
            _renderer.GetPropertyBlock(_mpb);
            _mpb.SetColor(BaseColorId, c);
            _renderer.SetPropertyBlock(_mpb);
        }

        /// <summary>
        /// Target roll per node from the signed in-plane curvature (smoothed along the band), plus noise.
        /// The sign follows the bend direction, so the strip passes through flat where a curve reverses.
        /// </summary>
        void UpdateRoll(Vector3[] nodes)
        {
            int n = nodes.Length;
            for (int i = 0; i < n; i++)
            {
                Vector3 a = nodes[(i - 1 + n) % n], b = nodes[i], c = nodes[(i + 1) % n];
                Vector3 d1 = b - a, d2 = c - b;
                d1.y = 0f; d2.y = 0f;
                float len = (d1.magnitude + d2.magnitude) * 0.5f;
                float turn = len > 1e-6f ? Vector3.SignedAngle(d1, d2, Vector3.up) * Mathf.Deg2Rad : 0f;
                _rollTmp[i] = len > 1e-6f ? turn / len : 0f; // signed curvature, 1/m
            }
            // Smooth curvature along the band (a strip can't roll over a single point).
            for (int pass = 0; pass < 3; pass++)
            {
                for (int i = 0; i < n; i++)
                    _rollTarget[i] = (_rollTmp[(i - 1 + n) % n] + 2f * _rollTmp[i] + _rollTmp[(i + 1) % n]) * 0.25f;
                (_rollTmp, _rollTarget) = (_rollTarget, _rollTmp);
            }

            float k = 1f - Mathf.Exp(-rollResponse * Time.deltaTime);
            if (!Application.isPlaying) k = 1f;
            for (int i = 0; i < n; i++)
            {
                float kappa = _rollTmp[i];
                float amount = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(rollCurvatureStart, rollCurvatureFull, Mathf.Abs(kappa)));
                float u = (float)i / n;
                float noise = (Mathf.PerlinNoise(_noiseSeed + Mathf.Cos(u * 2f * Mathf.PI) * rollNoiseFrequency * 0.16f,
                                                 _noiseSeed + Mathf.Sin(u * 2f * Mathf.PI) * rollNoiseFrequency * 0.16f) - 0.5f) * 2f;
                float target = (Mathf.Sign(kappa) * amount * maxRoll + noise * rollNoise) * Mathf.Deg2Rad;
                _roll[i] = Mathf.Lerp(_roll[i], target, k);
            }
        }

        void Allocate(int nodes)
        {
            _nodeCount = nodes;
            _roll = new float[nodes];
            _rollTarget = new float[nodes];
            _rollTmp = new float[nodes];
            _noiseSeed = Random.Range(0f, 100f);
            nodes *= 2; // one interpolated ring halfway between each pair of physics samples
            _curve = new Vector3[nodes];
            _verts = new Vector3[nodes * sides];
            _normals = new Vector3[nodes * sides];
            _tris = new int[nodes * sides * 6];
            int t = 0;
            for (int i = 0; i < nodes; i++)
            {
                int i2 = (i + 1) % nodes;
                for (int s = 0; s < sides; s++)
                {
                    int s2 = (s + 1) % sides;
                    int a = i * sides + s, b = i * sides + s2, c = i2 * sides + s, d = i2 * sides + s2;
                    _tris[t++] = a; _tris[t++] = b; _tris[t++] = c;
                    _tris[t++] = b; _tris[t++] = d; _tris[t++] = c;
                }
            }
            _mesh.Clear();
            _mesh.vertices = _verts;
            _mesh.normals = _normals;
            _mesh.triangles = _tris;
            AllocateShadow(nodes);
        }

        void AllocateShadow(int nodes)
        {
            if (!ContactShadowMaterial) return;
            if (!_shadowRenderer)
            {
                var go = new GameObject("ContactShadow", typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(transform, false);
                _shadow = new Mesh { name = "BandContactShadow" };
                _shadow.MarkDynamic();
                go.GetComponent<MeshFilter>().sharedMesh = _shadow;
                _shadowRenderer = go.GetComponent<MeshRenderer>();
                _shadowRenderer.sharedMaterial = ContactShadowMaterial;
                _shadowRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _shadowRenderer.receiveShadows = false;
            }
            _shadowVerts = new Vector3[nodes * 4];
            _shadowColors = new Color[nodes * 4];
            var uv = new Vector2[nodes * 4];
            var tris = new int[nodes * 6];
            for (int i = 0; i < nodes; i++)
            {
                int a = i * 4;
                uv[a] = Vector2.zero;
                uv[a + 1] = Vector2.right;
                uv[a + 2] = Vector2.up;
                uv[a + 3] = Vector2.one;
                tris[i * 6] = a; tris[i * 6 + 1] = a + 2; tris[i * 6 + 2] = a + 1;
                tris[i * 6 + 3] = a + 1; tris[i * 6 + 4] = a + 2; tris[i * 6 + 5] = a + 3;
            }
            _shadow.Clear();
            _shadow.vertices = _shadowVerts;
            _shadow.uv = uv;
            _shadow.colors = _shadowColors;
            _shadow.triangles = tris;
        }

        // Integrate a soft circular footprint along the strand. Weight by local length so
        // doubled samples and tight hairpins don't produce dark seams or folded triangles.
        void UpdateShadow(Vector3[] nodes, Vector3 origin)
        {
            int n = nodes.Length;
            if (_shadowVerts == null || _shadowVerts.Length != n * 4) return;
            float radius = Mathf.Max(.0001f, width * shadowWidth * .5f);
            var right = Vector3.right * radius;
            var front = Vector3.forward * radius;
            for (int i = 0; i < n; i++)
            {
                Vector3 p = new Vector3(nodes[i].x, .0002f, nodes[i].z) - origin;
                int v = i * 4;
                _shadowVerts[v] = p - right - front;
                _shadowVerts[v + 1] = p + right - front;
                _shadowVerts[v + 2] = p - right + front;
                _shadowVerts[v + 3] = p + right + front;
                Vector3 span = nodes[(i + 1) % n] - nodes[(i + n - 1) % n];
                span.y = 0;
                float a = Mathf.Clamp01(1f - (nodes[i].y - contactHeight) / shadowFadeHeight);
                float weight = Mathf.Min(1f, span.magnitude * .5f / radius);
                var color = new Color(0, 0, 0, a * a * weight);
                _shadowColors[v] = _shadowColors[v + 1] = _shadowColors[v + 2] = _shadowColors[v + 3] = color;
            }
            _shadow.vertices = _shadowVerts;
            _shadow.colors = _shadowColors;
            _shadow.RecalculateBounds();
        }

        void OnDestroy()
        {
            if (_mesh) Destroy(_mesh);
            if (_shadow) Destroy(_shadow);
        }

        void LateUpdate()
        {
            // The contact shadow follows the band's own renderer (hidden for the dive, the vote's hidden bands…).
            if (_shadowRenderer && _renderer) _shadowRenderer.enabled = _renderer.enabled && _renderer.gameObject.activeInHierarchy;
        }

        // Closed Catmull-Rom midpoints retain every grip and crossing. Bound the offset
        // at a compressed fold and prevent the interpolated strip from dipping into the rug.
        void SampleCurve(Vector3[] nodes)
        {
            int n = nodes.Length;
            for (int i = 0; i < n; i++)
            {
                Vector3 a = nodes[(i + n - 1) % n], b = nodes[i], c = nodes[(i + 1) % n], d = nodes[(i + 2) % n];
                var offset = ((b - a) + (c - d)) * .0625f;
                var mid = (b + c) * .5f + Vector3.ClampMagnitude(offset, .125f * (c - b).magnitude);
                mid.y = Mathf.Max(mid.y, Mathf.Min(b.y, c.y));
                _curve[2 * i] = b;
                _curve[2 * i + 1] = mid;
            }
        }

        /// <summary>Rebuilds the ribbon from world-space node positions. restSegment is used for the stretch look.</summary>
        public void UpdateMesh(Vector3[] nodes, float restSegment)
        {
            if (nodes.Length != _nodeCount) Allocate(nodes.Length);
            UpdateRoll(nodes);
            SampleCurve(nodes);
            int n = _curve.Length;
            Vector3 origin = transform.position;

            for (int i = 0; i < n; i++)
            {
                Vector3 prev = _curve[(i - 1 + n) % n], next = _curve[(i + 1) % n];
                Vector3 tangent = next - prev;
                float segLen = tangent.magnitude * 0.5f;
                tangent = segLen > 1e-7f ? tangent / (segLen * 2f) : Vector3.forward;

                // Flat frame: side vector horizontal, "up" perpendicular to both…
                Vector3 side0 = Vector3.Cross(Vector3.up, tangent);
                if (side0.sqrMagnitude < 1e-6f) side0 = Vector3.right;
                side0.Normalize();
                Vector3 up0 = Vector3.Cross(tangent, side0);
                // …then rolled about the tangent: a flat strip twists up onto its edge in tight bends.
                int sample = i / 2;
                float roll = _roll[sample];
                if ((i & 1) != 0) roll = (roll + _roll[(sample + 1) % _nodeCount]) * .5f;
                float cr = Mathf.Cos(roll), sr = Mathf.Sin(roll);
                Vector3 side = side0 * cr + up0 * sr;
                Vector3 up = up0 * cr - side0 * sr;

                float strain = Mathf.Max(0f, segLen * 2f / restSegment - 1f);
                float scale = Mathf.Pow(1f / (1f + strain), 0.5f * thinning);
                float hw = width * 0.5f * scale, ht = thickness * 0.5f * scale;

                // Rest the rolled cross-section on the floor: its lowest point sits where the strand touches.
                float halfHeight = Mathf.Sqrt(hw * hw * sr * sr + ht * ht * cr * cr);
                Vector3 center = _curve[i] + Vector3.up * (halfHeight - contactHeight);

                for (int s = 0; s < sides; s++)
                {
                    float a = s * Mathf.PI * 2f / sides;
                    float cs = Mathf.Cos(a), sn = Mathf.Sin(a);
                    int v = i * sides + s;
                    _verts[v] = center - origin + side * (cs * hw) + up * (sn * ht);
                    // Normal of an ellipse: scale by the inverse radii.
                    _normals[v] = (side * (cs / hw) + up * (sn / ht)).normalized;
                }
            }
            _mesh.vertices = _verts;
            _mesh.normals = _normals;
            _mesh.RecalculateBounds();
            UpdateShadow(_curve, origin);
        }
    }
}
