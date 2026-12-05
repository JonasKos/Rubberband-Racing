using RubberbandRacing.Track;
using UnityEngine;

namespace RubberbandRacing.Audio
{
    /// <summary>
    /// The crowd in the grandstands (plan M6i, the sound M6b left for the stands): a 3D murmur loop at each stand on
    /// the Outdoor bus, louder and a little higher when the crowd gets excited (the same global the stands' hopping
    /// reads: restless during the start lights, cheering at lights out and at the finish line).
    /// </summary>
    public class StadiumCrowd : MonoBehaviour
    {
        public const float Volume = 0.55f;
        static readonly int ExciteId = Shader.PropertyToID("_RbrCrowdExcite");
        AudioSource[] _sources;
        float _excite;

        public void Init(StadiumPlan plan)
        {
            _sources = new AudioSource[plan.Stands.Count];
            for (int k = 0; k < plan.Stands.Count; k++)
            {
                var s = plan.Stands[k];
                var go = new GameObject($"Crowd{k + 1}");
                go.transform.SetParent(transform, false);
                go.transform.position = s.Point(s.length * 0.5f, StadiumPlan.StandDepth * 0.5f, 5f);
                var a = go.AddComponent<AudioSource>();
                a.clip = Sfx.Crowd;
                a.loop = true;
                a.playOnAwake = false;
                a.spatialBlend = 1f;
                a.dopplerLevel = 0f;
                a.spread = 150f;
                a.rolloffMode = AudioRolloffMode.Logarithmic;
                // A long stand is heard from along its whole front.
                a.minDistance = Mathf.Max(30f, s.length * 0.35f);
                a.maxDistance = 900f;
                a.priority = 64;
                a.volume = 0f;
                a.time = (k * 2.7f) % 7.5f;
                _sources[k] = a;
            }
        }

        void Update()
        {
            if (_sources == null) return;
            // Swells quickly, settles slowly.
            float target = Mathf.Clamp01(Shader.GetGlobalFloat(ExciteId));
            _excite = Mathf.MoveTowards(_excite, target, Time.deltaTime * (target > _excite ? 3f : 0.4f));
            float v = Mix.Volume(Bus.Outdoor) * Volume * (0.35f + 0.65f * _excite);
            foreach (var a in _sources)
            {
                if (!a) continue;
                a.volume = v;
                a.pitch = 1f + 0.08f * _excite;
                if (v > 0.001f) { if (!a.isPlaying) a.Play(); }
                else if (a.isPlaying) a.Stop();
            }
        }
    }
}
