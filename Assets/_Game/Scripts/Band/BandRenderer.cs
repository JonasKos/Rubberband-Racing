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
        [Tooltip("Width of the soft shadow strip under the band, × the band's width.")]
        public float shadowWidth = 3.2f;
        [Tooltip("Height above the floor (m) at which the shadow has faded out.")]
        public float shadowFadeHeight = 0.02f;
        /// <summary>Set by the bedroom: the multiply material for the contact shadow (none = no shadow strip).</summary>
        public static Material ContactShadowMaterial;

        Mesh _mesh, _shadow;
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
            _shadowVerts = new Vector3[nodes * 2];
            _shadowColors = new Color[nodes * 2];
            var uv = new Vector2[nodes * 2];
            var tris = new int[nodes * 6];
            for (int i = 0; i < nodes; i++)
            {
                uv[i * 2] = new Vector2(0f, 0f);
                uv[i * 2 + 1] = new Vector2(1f, 0f);
                int a = i * 2, b = ((i + 1) % nodes) * 2;
                tris[i * 6] = a; tris[i * 6 + 1] = b; tris[i * 6 + 2] = a + 1;
                tris[i * 6 + 3] = a + 1; tris[i * 6 + 4] = b; tris[i * 6 + 5] = b + 1;
            }
            _shadow.Clear();
            _shadow.vertices = _shadowVerts;
            _shadow.uv = uv;
            _shadow.colors = _shadowColors;
            _shadow.triangles = tris;
        }

        // A soft dark strip on the floor under each node, fading as the band lifts off.
        void UpdateShadow(Vector3[] nodes, Vector3 origin)
        {
            if (_shadowVerts == null || _shadowVerts.Length != nodes.Length * 2) return;
            int n = nodes.Length;
            float half = width * shadowWidth * 0.5f;
            for (int i = 0; i < n; i++)
            {
                Vector3 prev = nodes[(i - 1 + n) % n] - nodes[i], next = nodes[(i + 1) % n] - nodes[i];
                prev.y = next.y = 0f;
                Vector3 t = next - prev;
                Vector3 side = t.sqrMagnitude > 1e-12f ? new Vector3(t.z, 0f, -t.x).normalized : Vector3.right;
                Vector3 p = new Vector3(nodes[i].x, 0.0002f, nodes[i].z) - origin;

                // Under the fingertips the inside edge can fold back and draw dark spikes.
                // Keep its projection just short of either adjacent segment's midpoint.
                float bend = Vector3.Dot(side, next);
                float limit = 0.46f * Mathf.Min(prev.sqrMagnitude, next.sqrMagnitude);
                float inner = Mathf.Abs(bend) * half > limit ? limit / Mathf.Abs(bend) : half;
                _shadowVerts[i * 2] = p - side * (bend < 0f ? inner : half);
                _shadowVerts[i * 2 + 1] = p + side * (bend > 0f ? inner : half);
                float a = Mathf.Clamp01(1f - (nodes[i].y - contactHeight) / shadowFadeHeight);
                _shadowColors[i * 2] = _shadowColors[i * 2 + 1] = new Color(0f, 0f, 0f, a * a);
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
            // The strip follows the band's own renderer (hidden for the dive, the vote's hidden bands…).
            if (_shadowRenderer && _renderer) _shadowRenderer.enabled = _renderer.enabled && _renderer.gameObject.activeInHierarchy;
        }

        /// <summary>Rebuilds the ribbon from world-space node positions. restSegment is used for the stretch look.</summary>
        public void UpdateMesh(Vector3[] nodes, float restSegment)
        {
            int n = nodes.Length;
            if (n != _nodeCount) Allocate(n);
            UpdateRoll(nodes);
            Vector3 origin = transform.position;

            for (int i = 0; i < n; i++)
            {
                Vector3 prev = nodes[(i - 1 + n) % n], next = nodes[(i + 1) % n];
                Vector3 tangent = next - prev;
                float segLen = tangent.magnitude * 0.5f;
                tangent = segLen > 1e-7f ? tangent / (segLen * 2f) : Vector3.forward;

                // Flat frame: side vector horizontal, "up" perpendicular to both…
                Vector3 side0 = Vector3.Cross(Vector3.up, tangent);
                if (side0.sqrMagnitude < 1e-6f) side0 = Vector3.right;
                side0.Normalize();
                Vector3 up0 = Vector3.Cross(tangent, side0);
                // …then rolled about the tangent: a flat strip twists up onto its edge in tight bends.
                float roll = _roll[i];
                float cr = Mathf.Cos(roll), sr = Mathf.Sin(roll);
                Vector3 side = side0 * cr + up0 * sr;
                Vector3 up = up0 * cr - side0 * sr;

                float strain = Mathf.Max(0f, segLen / restSegment - 1f);
                float scale = Mathf.Pow(1f / (1f + strain), 0.5f * thinning);
                float hw = width * 0.5f * scale, ht = thickness * 0.5f * scale;

                // Rest the rolled cross-section on the floor: its lowest point sits where the strand touches.
                float halfHeight = Mathf.Sqrt(hw * hw * sr * sr + ht * ht * cr * cr);
                Vector3 center = nodes[i] + Vector3.up * (halfHeight - contactHeight);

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
            UpdateShadow(nodes, origin);
        }
    }
}
