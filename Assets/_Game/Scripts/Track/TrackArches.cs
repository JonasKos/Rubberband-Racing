using UnityEngine;
using UnityEngine.Rendering;

namespace RubberbandRacing.Track
{
    /// <summary>
    /// The start/finish arch with its start lights, and the two sector arches (plan M6i), built when the start is picked.
    /// The lights mirror the race's start sequence (the HUD lights show the same), and an arch's glow strip flashes
    /// when the local car crosses its line, so the HUD's sector times get a physical moment. Also drives the crowd's
    /// excitement (a global the dressing shader reads): restless during the lights, cheering at the start and finish.
    /// </summary>
    public class TrackArches : MonoBehaviour
    {
        public const int Lights = 5;

        MeshRenderer[] _lamps;
        readonly MeshRenderer[] _strips = new MeshRenderer[3];
        readonly float[] _pulse = new float[3];
        Color _accent;
        int _lit = -1;
        bool _go;
        float _excite, _tension;
        MaterialPropertyBlock _mpb;

        static readonly int GlowId = Shader.PropertyToID("_GlowColor");
        static readonly int ExciteId = Shader.PropertyToID("_RbrCrowdExcite");
        static readonly Color LampRed = new Color(1f, 0.06f, 0.03f) * 9f;

        public static TrackArches Build(Transform parent, StadiumPlan plan, float startDistance, bool reversed, Material material, Color accent, int brand)
        {
            var root = new GameObject("Arches");
            root.transform.SetParent(parent, false);
            var arches = root.AddComponent<TrackArches>();
            arches._accent = accent;
            arches._mpb = new MaterialPropertyBlock();
            var t = plan.Samples;
            float dir = reversed ? -1f : 1f;
            for (int k = 0; k < 3; k++)
            {
                // Sector lines at a third and two thirds of the lap, as LapTracker splits it.
                var pose = plan.Arch(startDistance + dir * t.length * k / 3f, reversed);
                var m = StadiumBuilder.BuildArch(pose, accent, k, k == 0 ? Lights : 0, brand);
                var go = Part(root.transform, k == 0 ? "StartArch" : $"SectorArch{k}", m.structure, material, ShadowCastingMode.On);
                foreach (var leg in m.legs)
                {
                    var c = new GameObject("Leg");
                    c.transform.SetParent(go.transform, false);
                    c.transform.SetPositionAndRotation(leg.centre, leg.rot);
                    c.AddComponent<BoxCollider>().size = leg.half * 2f;
                }
                arches._strips[k] = Part(go.transform, "Strip", m.strip, material, ShadowCastingMode.Off).GetComponent<MeshRenderer>();
                if (m.lamps != null)
                {
                    arches._lamps = new MeshRenderer[m.lamps.Length];
                    for (int l = 0; l < m.lamps.Length; l++)
                        arches._lamps[l] = Part(go.transform, $"Lamp{l + 1}", m.lamps[l], material, ShadowCastingMode.Off).GetComponent<MeshRenderer>();
                }
            }
            arches.SetStartLights(0, false);
            arches.Apply();
            return arches;
        }

        static GameObject Part(Transform parent, string name, Mesh mesh, Material mat, ShadowCastingMode shadows)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = shadows;
            return go;
        }

        /// <summary>Lights lit (0..5) during the start sequence; <paramref name="go"/> once they have gone out.</summary>
        public void SetStartLights(int lit, bool go)
        {
            if (go && !_go) { Pulse(0); _excite = 1f; }
            _tension = lit > 0 ? 0.25f + 0.1f * lit : 0f;
            if (lit == _lit && go == _go) return;
            _lit = lit;
            _go = go;
            if (_lamps == null) return;
            for (int i = 0; i < _lamps.Length; i++)
            {
                if (!_lamps[i]) continue;
                _mpb.Clear();
                _mpb.SetColor(GlowId, i < lit && !go ? LampRed : Color.black);
                _lamps[i].SetPropertyBlock(_mpb);
            }
        }

        /// <summary>A car crossed a line: 0 = start/finish, 1 and 2 = the sector arches.</summary>
        public void Pulse(int arch)
        {
            if (arch < 0 || arch >= _pulse.Length) return;
            _pulse[arch] = 1f;
            if (arch == 0) _excite = Mathf.Max(_excite, 0.8f);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            for (int k = 0; k < _pulse.Length; k++) _pulse[k] = Mathf.Max(0f, _pulse[k] - dt / 1.4f);
            _excite = Mathf.Max(0f, _excite - dt / 5f);
            Apply();
        }

        void Apply()
        {
            for (int k = 0; k < _strips.Length; k++)
            {
                if (!_strips[k]) continue;
                // A soft idle glow in the accent colour; a bright white-hot flash that fades back to it.
                float p = _pulse[k] * _pulse[k];
                Color c = Color.Lerp(_accent * 1.2f, Color.white * 6f, p) + _accent * (6f * p);
                _mpb.Clear();
                _mpb.SetColor(GlowId, c);
                _strips[k].SetPropertyBlock(_mpb);
            }
            Shader.SetGlobalFloat(ExciteId, Mathf.Clamp01(Mathf.Max(_excite, _tension)));
        }

        void OnDestroy()
        {
            Shader.SetGlobalFloat(ExciteId, 0f);
            foreach (var f in GetComponentsInChildren<MeshFilter>(true))
                if (f.sharedMesh) Destroy(f.sharedMesh);
        }
    }
}
