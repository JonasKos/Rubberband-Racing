using UnityEngine;
using UnityEngine.Rendering;

namespace RubberbandRacing.Vehicle
{
    /// <summary>Soft, short-range occlusion under the four tyres and floor. Uses the existing
    /// suspension hits, so the marks follow banking and disappear when the wheels leave the road.</summary>
    sealed class CarContactShade
    {
        const int Sides = 16, PatchSize = 1 + 2 * Sides;
        readonly Mesh _mesh;
        readonly MeshRenderer _renderer;
        readonly Vector3[] _vertices = new Vector3[5 * PatchSize];
        readonly Vector3[] _offsets = new Vector3[PatchSize];
        readonly Vector3[] _hits = new Vector3[4];

        public CarContactShade(Transform parent, Material multiply)
        {
            var go = new GameObject("Contact shade", typeof(MeshFilter), typeof(MeshRenderer)) { layer = parent.gameObject.layer };
            go.transform.SetParent(parent, false);
            _renderer = go.GetComponent<MeshRenderer>();
            _renderer.sharedMaterial = multiply;
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _mesh = new Mesh { name = "Car contact shade" };
            _mesh.MarkDynamic();
            go.GetComponent<MeshFilter>().sharedMesh = _mesh;
            var colors = new Color[_vertices.Length];
            var triangles = new int[5 * Sides * 9];
            int t = 0;
            for (int i = 0; i < Sides; i++)
            {
                float a = i * 2f * Mathf.PI / Sides;
                var radial = new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a));
                _offsets[1 + i] = radial * 0.46f;
                _offsets[1 + Sides + i] = radial;
            }
            for (int patch = 0; patch < 5; patch++)
            {
                int c = patch * PatchSize;
                colors[c] = Color.white * (patch == 4 ? 0.26f : 0.06f);
                for (int i = 0; i < Sides; i++)
                {
                    int a = c + i + 1, b = c + (i + 1) % Sides + 1;
                    colors[a] = Color.white * (patch == 4 ? 0.48f : 0.34f);
                    colors[a + Sides] = Color.white;
                    triangles[t++] = c; triangles[t++] = a; triangles[t++] = b;
                    triangles[t++] = a; triangles[t++] = a + Sides; triangles[t++] = b;
                    triangles[t++] = b; triangles[t++] = a + Sides; triangles[t++] = b + Sides;
                }
            }
            _mesh.vertices = _vertices;
            _mesh.colors = colors;
            _mesh.triangles = triangles;
            _mesh.bounds = new Bounds(Vector3.zero, new Vector3(3f, 2f, 7f));
        }

        public void Update(CarFeel feel)
        {
            var spec = feel.Spec;
            bool all = true;
            for (int i = 0; i < 4; i++)
            {
                var w = feel.Wheels[i];
                int first = i * PatchSize;
                if (!w.grounded || w.hitDistance > spec.restLength + spec.wheelRadius + 0.025f)
                {
                    all = false;
                    System.Array.Clear(_vertices, first, PatchSize);
                    continue;
                }
                // Local mount distances avoid trailing the interpolated car by one physics tick.
                var hit = _hits[i] = new Vector3((i % 2 - 0.5f) * spec.trackWidth,
                    spec.mountHeight - w.hitDistance + 0.016f, (i < 2 ? 0.5f : -0.5f) * spec.wheelbase);
                Vector3 n = feel.transform.InverseTransformDirection(w.normal);
                for (int j = 0; j < PatchSize; j++)
                {
                    var d = _offsets[j];
                    d.x *= i < 2 ? 0.34f : 0.41f;
                    d.z *= 0.47f;
                    d.y = -Vector3.Dot(d, n) / Mathf.Max(0.6f, n.y);
                    _vertices[first + j] = hit + d;
                }
            }
            // Interpolate the tray between the axles. No bridging gaps on two wheels.
            for (int j = 0; j < PatchSize; j++)
            {
                Vector3 d = _offsets[j];
                float u = 0.5f + d.x * 1.06f / spec.trackWidth;
                Vector3 front = Vector3.LerpUnclamped(_hits[0], _hits[1], u);
                Vector3 rear = Vector3.LerpUnclamped(_hits[2], _hits[3], u);
                _vertices[4 * PatchSize + j] = all ? Vector3.LerpUnclamped(rear, front, 0.5f + d.z * 0.70f) : Vector3.zero;
            }
            _renderer.enabled = feel.Visible;
            _mesh.SetVertices(_vertices, 0, _vertices.Length, MeshUpdateFlags.DontRecalculateBounds);
        }

        public void Dispose() => Object.Destroy(_mesh);
    }
}
