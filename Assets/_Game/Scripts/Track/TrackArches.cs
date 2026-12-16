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
        ParticleSystem _confetti;
        readonly StadiumPlan.ArchPose[] _jets = new StadiumPlan.ArchPose[3];

        static readonly int GlowId = Shader.PropertyToID("_GlowColor");
        static readonly int ExciteId = Shader.PropertyToID("_RbrCrowdExcite");
        static readonly Color LampRed = new Color(1f, 0.06f, 0.03f) * 9f;

        internal static (StadiumBuilder.Buf frame, StadiumBuilder.Buf net) PlanFence(
            StadiumPlan plan, float start, bool reversed, Color accent)
        {
            var gates = new StadiumPlan.ArchPose[3];
            for (int k = 0; k < gates.Length; k++)
                gates[k] = plan.Arch(start + (reversed ? -1f : 1f) * plan.Samples.length * k / 3f, reversed);
            return CatchFence.Build(plan, gates, accent);
        }

        public static TrackArches Build(Transform parent, StadiumPlan plan, float startDistance, bool reversed, Material material, Color accent, int brand, Material catchNet = null,
            (StadiumBuilder.Buf frame, StadiumBuilder.Buf net)? preparedFence = null)
        {
            var root = new GameObject("Arches");
            root.transform.SetParent(parent, false);
            var arches = root.AddComponent<TrackArches>();
            arches._accent = accent;
            arches._mpb = new MaterialPropertyBlock();
            var t = plan.Samples;
            float dir = reversed ? -1f : 1f;
            var flags = StadiumBuilder.StartFlags(plan, startDistance, reversed, accent);
            if (flags.vertexCount > 0) Part(root.transform, "Grid flags", flags, material, ShadowCastingMode.On);
            else Destroy(flags);
            for (int j = 0; j < arches._jets.Length; j++)
                arches._jets[j] = plan.Arch(startDistance + dir * (9 + j * 22), reversed);
            var gates = new StadiumPlan.ArchPose[3];
            for (int k = 0; k < gates.Length; k++)
            {
                // Sector lines at a third and two thirds of the lap, as LapTracker splits it.
                var pose = gates[k] = plan.Arch(startDistance + dir * t.length * k / 3f, reversed);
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
            // Fences belong to this start selection, including both sector gates.
            var fence = preparedFence ?? CatchFence.Build(plan, gates, accent);
            if (fence.frame.VertexCount > 0)
            {
                Part(root.transform, "Catch fence", fence.frame.ToMesh("TrackFence"), material, ShadowCastingMode.On);
                if (catchNet) Part(root.transform, "Woven panels", fence.net.ToMesh("TrackWire"), catchNet, ShadowCastingMode.Off);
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
            if (arch == 0)
            {
                _excite = Mathf.Max(_excite, 0.8f);
                Celebrate();
            }
        }

        // Use one emitter for both verges. Keep the middle of the road clear at eye level.
        void Celebrate()
        {
            if (!_confetti)
            {
                var look = Look.CircuitLook.Instance;
                if (!look || !look.speedLineMaterial) return;
                var go = new GameObject("Finish confetti");
                go.transform.SetParent(transform, false);
                _confetti = go.AddComponent<ParticleSystem>();
                _confetti.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = _confetti.main;
                main.playOnAwake = false;
                main.loop = false;
                main.duration = 3;
                main.startSize3D = true;
                main.startRotation3D = true;
                main.gravityModifier = 1.05f;
                main.maxParticles = 600;
                var emission = _confetti.emission;
                emission.enabled = false;
                var shape = _confetti.shape;
                shape.enabled = false;
                var spin = _confetti.rotationOverLifetime;
                spin.enabled = true;
                spin.separateAxes = true;
                spin.x = new ParticleSystem.MinMaxCurve(5, 15);
                spin.y = new ParticleSystem.MinMaxCurve(-8, 8);
                spin.z = new ParticleSystem.MinMaxCurve(-5, 6);
                var size = _confetti.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(
                    new Keyframe(0, .3f), new Keyframe(.09f, 1), new Keyframe(.7f, 1), new Keyframe(1, 0)));
                var renderer = go.GetComponent<ParticleSystemRenderer>();
                renderer.sharedMaterial = look.speedLineMaterial;
                _mpb.Clear();
                _mpb.SetTexture("_BaseMap", Texture2D.whiteTexture);
                renderer.SetPropertyBlock(_mpb);
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
            var random = new System.Random(712);
            float Next() => (float)random.NextDouble();
            _confetti.Play();
            foreach (var jet in _jets)
            for (int side = -1; side <= 1; side += 2)
            for (int i = 0; i < 72; i++)
            {
                var color = (i % 4) switch
                {
                    0 => _accent, 1 => new Color(1, .68f, .02f),
                    2 => new Color(1, .21f, .09f), _ => new Color(.96f, .97f, .87f)
                };
                color.a = 1;
                float scale = .65f + Next();
                _confetti.Emit(new ParticleSystem.EmitParams
                {
                    position = jet.centre + jet.right * (side * (7 + Next() * 3)) + Vector3.up * 1.25f,
                    velocity = Vector3.up * (7 + 8 * Next()) - jet.right * (side * (1 + Next() * 5)) + jet.forward * (Next() * 14 - 4),
                    startSize3D = new Vector3(.105f, .23f, .1f) * scale, startColor = color,
                    rotation3D = new Vector3(Next(), Next(), Next()) * 360,
                    startLifetime = 1.25f + Next() * 1.06f
                }, 1);
            }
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
