using System;
using System.Collections;
using System.IO;
using RubberbandRacing.Race;
using RubberbandRacing.Track;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace RubberbandRacing.Dev
{
    /// <summary>
    /// Dev tool: the fixed camera shots each M6 look chunk is judged by (plan section 13), taken in TrackLab with the
    /// time trial on the autopilot. Per track: <c>chase_start</c> (chase cam just after the start), <c>wide</c> (high
    /// behind the grid, along the start straight), <c>aerial</c> (the whole track and its surroundings from 500 m),
    /// <c>horizon</c> (from the track's outer edge, looking away from it), <c>chase_mid</c> (chase cam mid-lap).
    /// Shots render without UI through a copy of the main camera (post on) into <c>outDir/&lt;track&gt;_&lt;shot&gt;.png</c>;
    /// <c>done.txt</c> appears at the end. Start it with <c>RubberbandRacing.EditorTools.LookShotsTool.Run()</c>.
    /// </summary>
    public class LookShots : MonoBehaviour
    {
        public struct Options
        {
            public string outDir;
            public int[] tracks;
            public int width, height;
            /// <summary>M6j: close-ups of the car (around it on the grid, then the chase cam at speed) instead of the scenery.</summary>
            public bool car;
        }

        public static event Action<string> Finished;

        Options _o;

        public static void Arm(Options o)
        {
            if (o.width <= 0) { o.width = 1600; o.height = 900; }
            if (o.tracks == null || o.tracks.Length == 0) o.tracks = new[] { 0 };
            var go = new GameObject("LookShots");
            go.AddComponent<LookShots>()._o = o;
        }

        IEnumerator Start()
        {
            Directory.CreateDirectory(_o.outDir);
            var log = new System.Text.StringBuilder();
            TrackLab lab = null;
            for (int i = 0; i < 100 && !lab; i++) { lab = FindAnyObjectByType<TrackLab>(); yield return null; }
            var trial = FindAnyObjectByType<TimeTrial>();
            if (!lab || !trial) { Finish("ERROR: not in TrackLab"); yield break; }

            foreach (int index in _o.tracks)
            {
                lab.Load(index);
                yield return null;
                yield return null;
                var world = TrackWorld.Current;
                lab.StartDriving();
                if (!trial.Active || !world) { log.AppendLine($"track {index}: could not start"); continue; }
                trial.Autopilot = true;
                string name = $"t{index}";
                log.AppendLine($"track {index}: backdrop {world.Ground.BackdropHeight:0} m, plain {world.Ground.PlainHeight:0.0} m");

                if (_o.car)
                {
                    trial.Autopilot = false;
                    yield return new WaitForSeconds(1.5f);
                    var ct = trial.Car.transform;
                    Pose Around(Vector3 eye, Vector3 at) => Pose(ct.TransformPoint(eye), ct.TransformPoint(at));
                    Vector3 mid = new Vector3(0f, 0.45f, 0f);
                    Shoot(name + "_car_front34", Around(new Vector3(4.2f, 1.6f, 5.4f), mid));
                    Shoot(name + "_car_rear34", Around(new Vector3(-4.4f, 2.0f, -5.6f), mid));
                    Shoot(name + "_car_side", Around(new Vector3(7.5f, 0.9f, 0f), mid));
                    Shoot(name + "_car_top", Around(new Vector3(0.01f, 8.5f, -0.5f), mid));
                    Shoot(name + "_car_cockpit", Around(new Vector3(-1.3f, 1.5f, 1.9f), new Vector3(0f, 0.7f, 0f)));
                    Shoot(name + "_car_wheel", Around(new Vector3(2.0f, 0.55f, 3.0f), new Vector3(0.8f, 0.33f, 1.8f)));
                    trial.Autopilot = true;
                    yield return new WaitForSeconds(4f);
                    Shoot(name + "_car_chase_launch", null);
                    yield return new WaitForSeconds(10f);
                    Shoot(name + "_car_chase", null);
                    yield return new WaitForSeconds(0.25f);
                    Shoot(name + "_car_chase2", null);
                    var c2 = trial.Car.transform;
                    Shoot(name + "_car_trackside", Pose(c2.TransformPoint(new Vector3(9f, 1.2f, 22f)), c2.TransformPoint(new Vector3(0f, 0.5f, 6f))));
                    continue;
                }

                Pose start = new Pose(trial.Car.transform.position, trial.Car.transform.rotation);
                yield return new WaitForSeconds(5f);
                Shoot(name + "_chase_start", null);

                Vector3 fwd = Flat(start.rotation * Vector3.forward);
                // M6i: the start arch seen from behind the grid, and the first grandstand seen from across the road.
                Shoot(name + "_arch", Pose(start.position - fwd * 30f + Vector3.up * 3f, start.position + fwd * 40f + Vector3.up * 5f));
                if (world.Stadium != null && world.Stadium.Stands.Count > 0)
                {
                    var st = world.Stadium.Stands[0];
                    Shoot(name + "_stand", Pose(st.Point(-25f, -28f, 3f), st.Point(st.length * 0.55f, StadiumPlan.StandDepth * 0.4f, 5f)));
                    Shoot(name + "_crowd", Pose(st.Point(9f, -6f, 4.35f), st.Point(14f, 4f, 5.55f)), 38f);
                }
                Vector3 wide = start.position - fwd * 70f + Vector3.up * 38f;
                Shoot(name + "_wide", Pose(wide, start.position + fwd * 220f));

                Rect r = world.Ground.TrackRect;
                Vector3 c = new Vector3(r.center.x, 0f, r.center.y);
                float ext = Mathf.Max(r.width, r.height) * 0.5f;
                Vector3 air = c + new Vector3(-1f, 0f, -1f).normalized * (ext + 500f) + Vector3.up * 500f;
                Shoot(name + "_aerial", Pose(air, c));

                // The road sample farthest along +x, looking outward from a little above the ground.
                var s = world.Samples;
                int far = 0;
                for (int k = 1; k < s.Count; k++) if (s.positions[k].x > s.positions[far].x) far = k;
                Vector3 edge = s.positions[far] + Vector3.right * 30f;
                edge.y = world.Ground.HeightAt(edge.x, edge.z) + 18f;
                Shoot(name + "_horizon", Pose(edge, edge + new Vector3(1000f, 30f, 250f)));
                // The high summits are part of the sky. Inspect from above the circuit so
                // the woods and balloon paths can be judged against the same mountain face.
                foreach (ParkToys.Toy toy in Enum.GetValues(typeof(ParkToys.Toy)))
                {
                    yield return null;
                    var along = ParkToys.Direction(toy);
                    var eye = start.position + Vector3.up * 84f;
                    var target = eye + along * 1000f + Vector3.up * 107f;
                    if (toy == ParkToys.Toy.Bear)
                    {
                        Shoot(name + "_ridge", Pose(eye, target), 27f);
                        yield return null;
                    }
                    Shoot(name + "_landmark_" + toy, Pose(eye, target), 12.5f);
                }

                yield return new WaitForSeconds(17f);
                Shoot(name + "_chase_mid", null);
            }
            Finish(log.ToString());
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v.normalized; }
        static Pose Pose(Vector3 from, Vector3 to) => new Pose(from, Quaternion.LookRotation(to - from));

        /// <summary>Renders the main camera's view, or a pose, through a temporary copy of the main camera.</summary>
        void Shoot(string name, Pose? pose, float fov = 55f)
        {
            var main = Camera.main;
            if (!main) return;
            var go = new GameObject("ShotCam");
            var cam = go.AddComponent<Camera>();
            cam.CopyFrom(main);
            cam.enabled = false; // This camera is rendered explicitly once.
            var data = go.AddComponent<UniversalAdditionalCameraData>();
            var mainData = main.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = mainData ? mainData.antialiasing : AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.renderShadows = true;
            if (pose.HasValue) { go.transform.SetPositionAndRotation(pose.Value.position, pose.Value.rotation); cam.fieldOfView = fov; }
            else go.transform.SetPositionAndRotation(main.transform.position, main.transform.rotation);
            var rt = new RenderTexture(_o.width, _o.height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            cam.targetTexture = rt;
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(_o.width, _o.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, _o.width, _o.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(Path.Combine(_o.outDir, name + ".png"), tex.EncodeToPNG());
            cam.targetTexture = null;
            Destroy(tex);
            rt.Release();
            Destroy(rt);
            Destroy(go);
        }

        void Finish(string log)
        {
            File.WriteAllText(Path.Combine(_o.outDir, "done.txt"), log);
            Finished?.Invoke(log);
            Destroy(gameObject);
        }
    }
}
