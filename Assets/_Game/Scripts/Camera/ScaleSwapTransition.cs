using System;
using RubberbandRacing.Race;
using UnityEngine;
using UnityEngine.Rendering;

namespace RubberbandRacing.CameraControl
{
    /// <summary>
    /// The band → car dive (plan 3.6). One camera path is computed in track space: it starts at the tabletop shot of
    /// the winning band and ends at the chase-cam pose behind the local car on the grid. The distance to the look
    /// point shrinks exponentially, so it feels like one continuous dive. Before the swap the path is drawn in the
    /// floor (band) world: the camera pose is mapped back to band scale, the band morphs into the track's centreline
    /// ribbon, and grass spreads over the floor from the start point. At <see cref="swapTime"/> the floor hides and
    /// the full-size track shows. Mapping the camera through the same scale and offset renders the same image, so the
    /// swap can't be seen. The caller drives it with the time since the transition began (identical on every client).
    /// </summary>
    public class ScaleSwapTransition : MonoBehaviour
    {
        [Header("Timeline (s)")]
        public float morphStart = 0.2f;
        public float morphEnd = 2.3f;
        public float grassStart = 0.5f;
        public float grassEnd = 2.5f;
        [Tooltip("How far the grass has spread at grassEnd (m, band scale): past the bedroom's walls.")]
        public float grassRadius = 6f;
        public float swapTime = 2.7f;
        [Tooltip("After the swap the flat world swells up into its hills over this long (M6c).")]
        public float swellDuration = 1.1f;
        public float duration = 6.2f;
        [Header("Look")]
        public float endFov = 62f;
        [Tooltip("Visual width of the band strip being morphed (m, band scale).")]
        public float bandWidth = 0.0045f;
        /// <summary>
        /// The ribbon and the road share the same flat colour at the swap. The circuit
        /// surface shader fades its full lighting in as the road gains relief.
        /// </summary>
        public float ribbonEndGain = 1f;
        public float bandHeight = 0.0006f;
        [Tooltip("Heights above the floor (band scale) of the grass disc and the track ribbon, so they win the depth test.")]
        public float grassLift = 0.0003f;
        public float ribbonLift = 0.0005f;

        public bool Swapped { get; private set; }
        /// <summary>0 = the race world is flat at <see cref="SwellPivot"/> (as at the swap), 1 = full hills.</summary>
        public float Swell { get; private set; }
        /// <summary>Height of the start line: the floor's level maps to it, and the world swells about it.</summary>
        public float SwellPivot => _pivot;
        public bool Done { get; private set; }
        /// <summary>Raised once, at the swap.</summary>
        public event Action OnSwap;

        Camera _cam;
        RaceTrack _track;
        Func<Pose> _endPose;
        Vector3 _l0, _o0;
        float _fov0;
        Color _bandColor, _roadColor;

        // Morph ribbon (band space)
        Vector3[] _from, _to, _cur;
        Mesh _ribbon, _disc;
        Vector3[] _verts;
        GameObject _ribbonGo, _discGo;
        MaterialPropertyBlock _mpb;
        Vector3 _startBand;
        float _pivot;
        bool _roomMorph;
        Color _grassColor;
        // Ground clearance (M6c): after the swap the camera is lifted so it, and its view of the look point,
        // stay above the hills.
        Func<float, float, float> _groundAt;
        float _lift, _lastTime;
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        /// <summary>Real ground height at (x, z) in track space; the swell is applied here. Null = no hills.</summary>
        public void SetGround(Func<float, float, float> groundAt) => _groundAt = groundAt;

        /// <summary>A camera pose (position + where it looks).</summary>
        public struct Pose
        {
            public Vector3 position, look;
        }

        /// <summary>
        /// <paramref name="bandNodes"/>: the winning band's nodes (floor space), or null to skip the morph.
        /// <paramref name="endPose"/> is asked every frame, since the car it follows may arrive late.
        /// </summary>
        public void Begin(Camera cam, RaceTrack track, Vector3[] bandNodes, Color bandColor, float startDistance, bool reversed,
            Func<Pose> endPose, Material ribbonMaterial, Material grassMaterial)
        {
            _cam = cam;
            _track = track;
            _endPose = endPose;
            _fov0 = cam.fieldOfView;
            _bandColor = bandColor;
            _roadColor = ribbonMaterial && ribbonMaterial.HasProperty(BaseColorId) ? ribbonMaterial.GetColor(BaseColorId) : new Color(0.22f, 0.22f, 0.24f);

            // The floor is flat and the track isn't: until the swap the floor stands for the world flattened at the
            // start line's height (the swell then raises the hills), so the band ↔ track mapping is offset by it.
            track.Samples.Evaluate(startDistance, out var startPos, out _, out _);
            _pivot = startPos.y;

            // Start of the path: the current tabletop shot, in track space.
            Vector3 p0 = FromBand(cam.transform.position);
            var ray = new Ray(cam.transform.position, cam.transform.forward);
            Vector3 lookBand = Band.PlayArea.RaycastFloor(ray, out var hit) ? hit : cam.transform.position + cam.transform.forward * 0.3f;
            _l0 = FromBand(lookBand);
            _o0 = p0 - _l0;

            _startBand = ToBand(startPos);
            if (bandNodes != null && bandNodes.Length > 2) BuildMorph(bandNodes, startDistance, ribbonMaterial);
            // With the bedroom (M6k) the rug and floor themselves turn into the lawn and the room flattens into it;
            // without it, a plain grass disc spreads over the floor.
            _grassColor = grassMaterial && grassMaterial.HasProperty(BaseColorId) ? grassMaterial.GetColor(BaseColorId) : new Color(0.21f, 0.33f, 0.11f);
            _roomMorph = Floor.Bedroom.Instance != null;
            if (!_roomMorph) BuildDisc(grassMaterial);
            Step(0f);
        }

        Vector3 ToBand(Vector3 track) => _track.TrackToBand(track - Vector3.up * _pivot);
        Vector3 FromBand(Vector3 band) => _track.BandToTrack(band) + Vector3.up * _pivot;

        // ── Morph setup ───────────────────────────────────────────────────────────────────
        void BuildMorph(Vector3[] nodes, float startDistance, Material material)
        {
            var t = _track.Samples;
            int n = t.Count;
            _to = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                // Flat: the floor (and the world at the swap) has no hills yet.
                var b = ToBand(t.positions[i]);
                _to[i] = new Vector3(b.x, ribbonLift, b.z);
            }

            // Band polyline arc lengths (XZ). The nodes are in the same order as the shape the track was generated from.
            int m = nodes.Length;
            var cum = new float[m + 1];
            for (int i = 0; i < m; i++) cum[i + 1] = cum[i] + Flat(nodes[(i + 1) % m] - nodes[i]).magnitude;
            float perim = Mathf.Max(cum[m], 1e-6f);

            var param = _track.result.bandParams;
            if (param != null && param.Length == n)
            {
                // The generator's own correspondence: every track sample starts at the band point it came from, so
                // loops that were untangled or widened grow out of their own spot on the band.
                _from = new Vector3[n];
                for (int i = 0; i < n; i++)
                {
                    _from[i] = AtArc(nodes, cum, param[i] * perim);
                    _from[i].y = bandHeight;
                }
            }
            else
            {
                // Fallback: line the two loops up at the start point, then pick the direction that fits better.
                float s0 = NearestArc(nodes, cum, _startBand) / perim;
                float bestErr = float.MaxValue;
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    var from = new Vector3[n];
                    float err = 0f;
                    for (int i = 0; i < n; i++)
                    {
                        float v = Mathf.Repeat((i * t.spacing - startDistance) / t.length, 1f);
                        from[i] = AtArc(nodes, cum, Mathf.Repeat(s0 + sign * v, 1f) * perim);
                        from[i].y = bandHeight;
                        err += (Flat(from[i] - _to[i])).sqrMagnitude;
                    }
                    if (err < bestErr) { bestErr = err; _from = from; }
                }
            }
            _cur = new Vector3[n];
            _verts = new Vector3[n * 2];

            _ribbon = new Mesh { name = "MorphRibbon", indexFormat = IndexFormat.UInt32 };
            _ribbon.MarkDynamic();
            var tris = new int[n * 6];
            for (int i = 0; i < n; i++)
            {
                int a = i * 2, b = ((i + 1) % n) * 2;
                tris[i * 6] = a; tris[i * 6 + 1] = b; tris[i * 6 + 2] = a + 1;
                tris[i * 6 + 3] = a + 1; tris[i * 6 + 4] = b; tris[i * 6 + 5] = b + 1;
            }
            _ribbon.vertices = _verts;
            var normals = new Vector3[n * 2];
            for (int i = 0; i < normals.Length; i++) normals[i] = Vector3.up;
            _ribbon.normals = normals;
            _ribbon.triangles = tris;

            _ribbonGo = new GameObject("MorphRibbon", typeof(MeshFilter), typeof(MeshRenderer));
            _ribbonGo.transform.SetParent(transform, false);
            _ribbonGo.GetComponent<MeshFilter>().sharedMesh = _ribbon;
            var r = _ribbonGo.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            _mpb = new MaterialPropertyBlock();
        }

        void BuildDisc(Material material)
        {
            const int seg = 96;
            var v = new Vector3[seg + 1];
            var tris = new int[seg * 3];
            v[0] = Vector3.zero;
            for (int i = 0; i < seg; i++)
            {
                float a = -i / (float)seg * Mathf.PI * 2f;
                v[i + 1] = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                tris[i * 3] = 0; tris[i * 3 + 1] = i + 1; tris[i * 3 + 2] = (i + 1) % seg + 1;
            }
            _disc = new Mesh { name = "GrassDisc", vertices = v, triangles = tris };
            _disc.RecalculateNormals();
            _discGo = new GameObject("GrassDisc", typeof(MeshFilter), typeof(MeshRenderer));
            _discGo.transform.SetParent(transform, false);
            _discGo.transform.position = new Vector3(_startBand.x, grassLift, _startBand.z);
            _discGo.transform.localScale = Vector3.zero;
            _discGo.GetComponent<MeshFilter>().sharedMesh = _disc;
            var r = _discGo.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        static float NearestArc(Vector3[] nodes, float[] cum, Vector3 p)
        {
            int m = nodes.Length;
            float best = float.MaxValue, arc = 0f;
            for (int i = 0; i < m; i++)
            {
                Vector3 a = Flat(nodes[i]), ab = Flat(nodes[(i + 1) % m]) - a;
                float f = Mathf.Clamp01(Vector3.Dot(Flat(p) - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-12f));
                float d = (Flat(p) - (a + ab * f)).sqrMagnitude;
                if (d < best) { best = d; arc = cum[i] + f * (cum[i + 1] - cum[i]); }
            }
            return arc;
        }

        static Vector3 AtArc(Vector3[] nodes, float[] cum, float arc)
        {
            int m = nodes.Length, i = 0;
            while (i < m - 1 && cum[i + 1] < arc) i++;
            float seg = Mathf.Max(cum[i + 1] - cum[i], 1e-9f);
            return Vector3.Lerp(nodes[i], nodes[(i + 1) % m], Mathf.Clamp01((arc - cum[i]) / seg));
        }

        // ── Per frame ──────────────────────────────────────────────────────────────────────
        /// <summary>Advances to <paramref name="time"/> seconds since the transition began.</summary>
        public void Step(float time)
        {
            if (_cam == null || _track == null) return;
            float u = Mathf.Clamp01(time / duration);
            Swell = Smooth(Mathf.InverseLerp(swapTime, swapTime + swellDuration, time));

            if (!Swapped && _ribbon != null && _lastTime < morphEnd) UpdateMorph(Smooth(Mathf.InverseLerp(morphStart, morphEnd, time)));
            {
                // Exponential growth reads as spreading out at a steady pace.
                float g = Mathf.InverseLerp(grassStart, grassEnd, time);
                float radius = g <= 0f ? 0f : 0.002f * Mathf.Pow(grassRadius / 0.002f, g);
                if (_discGo) _discGo.transform.localScale = new Vector3(radius, 1f, radius);
                if (_roomMorph && !Swapped) Floor.Bedroom.SetMorph(_startBand, radius, _grassColor);
            }

            if (!Swapped && time >= swapTime)
            {
                Swapped = true;
                if (_roomMorph) Floor.Bedroom.SetMorph(Vector3.zero, 0f, _grassColor);
                if (_ribbonGo) _ribbonGo.SetActive(false);
                if (_discGo) _discGo.SetActive(false);
                OnSwap?.Invoke();
            }

            // Camera path in track space.
            var end = _endPose();
            Vector3 o1 = end.position - end.look;
            // Centre the winning ribbon on the grid before it becomes a road. With a
            // distant start, aiming at the middle of the loop until late in the dive
            // can leave only empty lawn in view on both sides of the scale change.
            float a = Smooth(Mathf.InverseLerp(.05f * duration, swapTime, time));
            float b = Smooth(Mathf.InverseLerp(0.25f, 0.95f, u));
            float c = Smooth(u);
            Vector3 look = Vector3.Lerp(_l0, end.look, a);
            Vector3 dir = Vector3.Slerp(_o0.normalized, o1.normalized, b);
            float dist = Mathf.Exp(Mathf.Lerp(Mathf.Log(Mathf.Max(_o0.magnitude, 0.01f)), Mathf.Log(Mathf.Max(o1.magnitude, 0.01f)), c));
            Vector3 pos = look + dir * dist;
            var rot = Quaternion.LookRotation(look - pos, Vector3.up);
            _cam.fieldOfView = Mathf.Lerp(_fov0, endFov, b);

            if (Swapped)
            {
                if (_groundAt != null)
                {
                    // The look point sweeps across the rising terrain. Lift the whole rig:
                    // raising just the eye amplifies a bump near the target by up to 12.5x.
                    float need = SightLift(pos, look);
                    float dt = Mathf.Max(0f, time - _lastTime);
                    _lift = Mathf.Max(need, Mathf.MoveTowards(_lift, need, 15f * dt));
                    // Ease away residual clearance on the final approach.
                    // Never let an old hillside offset survive the handoff to the chase rig.
                    float settle = Smooth(Mathf.InverseLerp(.7f, 1f, u));
                    pos.y += Mathf.Max(need, _lift * (1f - settle));
                }
                _cam.transform.SetPositionAndRotation(pos, rot);
                _cam.nearClipPlane = Mathf.Clamp(dist * 0.01f, 0.1f, 50f);
                _cam.farClipPlane = Mathf.Max(8000f, dist * 30f);
            }
            else
            {
                float s = Mathf.Max(_track.Layout.scale, 1e-3f);
                _cam.transform.SetPositionAndRotation(ToBand(pos), rot);
                _cam.nearClipPlane = Mathf.Max(dist / s * 0.02f, 1e-5f);
                _cam.farClipPlane = Mathf.Max(dist / s * 60f, 0.5f);
            }
            _lastTime = time;
            if (time >= duration) Done = true;
        }

        /// <summary>How far the camera must rise so it and its line to the look point clear the (swelled) ground: 2.3 m at the
        /// camera tapering to 0.3 m at the look point, so the final chase-cam pose (2.4 m up) needs no lift.</summary>
        float SightLift(Vector3 pos, Vector3 look)
        {
            float lift = 0f;
            const int steps = 24;
            for (int i = 0; i < steps; i++)
            {
                float f = i / (float)steps * 0.92f;
                Vector3 p = Vector3.Lerp(pos, look, f);
                float g = _pivot + (_groundAt(p.x, p.z) - _pivot) * Swell + 2f * (1f - f) + 0.3f;
                if (p.y < g) lift = Mathf.Max(lift, g - p.y);
            }
            return lift;
        }

        void UpdateMorph(float k)
        {
            int n = _cur.Length;
            for (int i = 0; i < n; i++) _cur[i] = Vector3.LerpUnclamped(_from[i], _to[i], k);
            float s = Mathf.Max(_track.Layout.scale, 1e-3f);
            float half = Mathf.Lerp(bandWidth, _track.Width / s, k) * 0.5f;
            for (int i = 0; i < n; i++)
            {
                Vector3 d = Flat(_cur[(i + 1) % n] - _cur[(i - 1 + n) % n]);
                Vector3 right = d.sqrMagnitude > 1e-14f ? new Vector3(d.z, 0f, -d.x).normalized : Vector3.right;
                _verts[i * 2] = _cur[i] - right * half;
                _verts[i * 2 + 1] = _cur[i] + right * half;
            }
            _ribbon.vertices = _verts;
            _ribbon.RecalculateBounds();
            var end = _roadColor * ribbonEndGain;
            end.a = _roadColor.a;
            _mpb.SetColor(BaseColorId, Color.Lerp(_bandColor, end, k));
            _ribbonGo.GetComponent<MeshRenderer>().SetPropertyBlock(_mpb);
        }

        static float Smooth(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }

        void OnDestroy()
        {
            if (_roomMorph) Floor.Bedroom.SetMorph(Vector3.zero, 0f, _grassColor);
            if (_ribbon) Destroy(_ribbon);
            if (_disc) Destroy(_disc);
        }
    }
}
