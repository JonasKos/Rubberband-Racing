using System.Collections;
using System.IO;
using RubberbandRacing.Race;
using RubberbandRacing.Track;
using UnityEngine;

namespace RubberbandRacing.Dev
{
    /// <summary>
    /// Dev check (plan M6i): in TrackLab, drives each listed track on the autopilot for a number of laps (sped up) and
    /// logs lap times, resets, air time and hits on the trackside dressing (barriers, arch legs, stands). Writes
    /// <c>report.txt</c> to the output folder when done. Armed by <c>AutopilotLapsTool</c> in the Editor.
    /// </summary>
    public class AutopilotLaps : MonoBehaviour
    {
        public struct Options { public string outDir; public int[] tracks; public int laps; public float timeScale; }
        Options _o;

        public static void Arm(Options o)
        {
            if (o.laps <= 0) o.laps = 2;
            if (o.timeScale <= 0f) o.timeScale = 3f;
            new GameObject("AutopilotLaps").AddComponent<AutopilotLaps>()._o = o;
        }

        /// <summary>Counts hard contacts with anything that isn't the ground or the road.</summary>
        class HitCounter : MonoBehaviour
        {
            public int barrier, other;
            public float worst;
            void OnCollisionEnter(Collision c)
            {
                string n = c.collider.name;
                bool dressing = n == "Barriers" || n == "Leg" || n == "Collider" || n == "Bridges";
                if (!dressing) return;
                float dv = c.relativeVelocity.magnitude;
                if (dv < 1.5f) return;
                if (n == "Barriers") barrier++; else other++;
                worst = Mathf.Max(worst, dv);
            }
        }

        IEnumerator Start()
        {
            Directory.CreateDirectory(_o.outDir);
            var log = new System.Text.StringBuilder();
            TrackLab lab = null;
            for (int i = 0; i < 100 && !lab; i++) { lab = FindAnyObjectByType<TrackLab>(); yield return null; }
            var trial = FindAnyObjectByType<TimeTrial>();
            if (!lab || !trial) { File.WriteAllText(Path.Combine(_o.outDir, "report.txt"), "ERROR: not in TrackLab"); Destroy(gameObject); yield break; }

            foreach (int index in _o.tracks)
            {
                lab.Load(index);
                yield return null;
                yield return null;
                lab.StartDriving();
                if (!trial.Active) { log.AppendLine($"track {index}: could not start"); continue; }
                var hits = trial.Car.gameObject.AddComponent<HitCounter>();
                trial.Autopilot = true;
                Time.timeScale = _o.timeScale;
                var laps = new System.Collections.Generic.List<string>();
                void OnLap(LapTiming.Event e) { if (e.kind == LapTiming.EventKind.LapDone) laps.Add($"{e.time:0.0}{(e.valid ? "" : "*")}"); }
                trial.Timing.Changed += OnLap;
                float limit = Time.time + 200f * _o.laps;
                while (laps.Count < _o.laps && Time.time < limit) yield return null;
                trial.Timing.Changed -= OnLap;
                Time.timeScale = 1f;
                var w = TrackWorld.Current;
                log.AppendLine($"track {index}: laps [{string.Join(", ", laps)}] resets {trial.Resets} air {trial.AirTime:0.0}s " +
                    $"barrier hits {hits.barrier}, other hits {hits.other} (worst {hits.worst:0.0} m/s); " +
                    $"{(w ? w.Stadium.Stands.Count : 0)} stands, {(w ? w.Stadium.Signs.Count : 0)} signs");
            }
            Time.timeScale = 1f;
            File.WriteAllText(Path.Combine(_o.outDir, "report.txt"), log.ToString());
            Debug.Log("[AutopilotLaps]\n" + log);
            Destroy(gameObject);
        }
    }
}
