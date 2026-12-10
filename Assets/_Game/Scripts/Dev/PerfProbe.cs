using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using RubberbandRacing.Band;
using RubberbandRacing.Look;
using RubberbandRacing.Net;
using RubberbandRacing.Track;
using Unity.Profiling;
using UnityEngine;

namespace RubberbandRacing.Dev
{
    /// <summary>
    /// Performance check (plan M6l): plays a LAN round with bots (8 cars by default), holds the cars on the grid (the
    /// worst shot: every car, the start stands, the park's trees) and measures each graphics preset in turn: CPU
    /// main/render thread and GPU frame times (median and 95th percentile), batches, SetPass calls, triangles, shadow
    /// casters and the foliage's draw stats, plus a screenshot per preset. Report in <c>Logs/PerfCheck/latest</c>.
    /// Started by the editor's <c>PerfCheck</c> (or <c>Tools/perfcheck.sh</c>).
    /// </summary>
    public class PerfProbe : MonoBehaviour
    {
        public class Options
        {
            public string outDir = "Logs/PerfCheck/latest";
            public int bots = 7;
            public float settle = 1.5f, sample = 4f;
            public float timeout = 150f;
            /// <summary>Quit when done (a player started with <c>-rbr-perfcheck</c>).</summary>
            public bool quit;
        }

        public static event Action<string> Finished;
        Options _o;
        readonly StringBuilder _report = new StringBuilder();

        public static PerfProbe Arm(Options o = null)
        {
            var go = new GameObject("PerfProbe");
            DontDestroyOnLoad(go);
            var p = go.AddComponent<PerfProbe>();
            p._o = o ?? new Options();
            return p;
        }

        /// <summary>A player started with <c>-rbr-perfcheck [outDir]</c> runs the check and quits.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void FromCommandLine()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-rbr-perfcheck");
            if (i < 0) return;
            var o = new Options { quit = true };
            if (i + 1 < args.Length && !args[i + 1].StartsWith("-")) o.outDir = args[i + 1];
            Arm(o);
        }

        IEnumerator Start()
        {
            string dir = Path.GetFullPath(_o.outDir);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);
            float started = Time.realtimeSinceStartup;

            // A quick round with bots, the start lights held off so everyone stays on the grid.
            BandToyManager.Autoplay = true;
            while (SessionService.Instance == null) yield return null;
            if (!SessionService.Instance.InSession) SessionService.Instance.HostDirect();
            GamePhaseManager gm = null;
            while (gm == null || !gm.IsSpawned)
            {
                if (Time.realtimeSinceStartup - started > 30f) { Finish(dir, "could not host"); yield break; }
                gm = FindAnyObjectByType<GamePhaseManager>();
                yield return null;
            }
            yield return new WaitForSeconds(1f);
            int bots = NetworkBand.All.Count(b => b.IsBot.Value);
            for (; bots < _o.bots; bots++) gm.ServerAddBot();
            gm.voteTime = Mathf.Min(gm.voteTime, 3f);
            gm.startPickTime = Mathf.Min(gm.startPickTime, 6f);
            gm.Laps.Value = 1;
            if (gm.Race) gm.Race.firstLightDelay = 1000f;
            if (gm.Phase.Value == GamePhase.Lobby) gm.ServerStartRound();
            while (gm.Phase.Value != GamePhase.Racing)
            {
                if (Time.realtimeSinceStartup - started > _o.timeout) { Finish(dir, "no race within the timeout"); yield break; }
                yield return null;
            }
            yield return new WaitForSeconds(1.5f);

            int original = QualitySettings.GetQualityLevel();
            _report.AppendLine($"Perf check {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            _report.AppendLine($"Screen {Screen.width}×{Screen.height} ({Screen.width * Screen.height / (1920f * 1080f):0.00}× the pixels of 1080p), " +
                $"{SystemInfo.graphicsDeviceName}, {SystemInfo.processorType}");
            _report.AppendLine($"Shot: the grid, {NetworkCar.All.Count} cars, chase cam. Times in ms: median / 95th percentile.");
            if (Application.isEditor) _report.AppendLine("Editor numbers: the CPU times include editor overhead; GPU time is the useful one.");
            else _report.AppendLine($"Player build ({(Debug.isDebugBuild ? "development" : "release")}).");
            _report.AppendLine();
            _report.AppendLine("Preset   CPU main      CPU render    GPU           setpass  tris(k)  shadow casters  trees drawn  tree tris(k)");
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, true);
                yield return new WaitForSeconds(_o.settle);
                yield return Sample(QualitySettings.names[i]);
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"{i}_{QualitySettings.names[i]}.png"));
                yield return null;
            }
            // What costs what: the default preset with one thing switched off at a time.
            QualitySettings.SetQualityLevel(GraphicsQuality.DefaultLevel, true);
            _report.AppendLine();
            _report.AppendLine($"Ablation ({QualitySettings.names[GraphicsQuality.DefaultLevel]}, one part off at a time):");
            var world = TrackWorld.Current;
            var cam = Camera.main;
            var sun = RenderSettings.sun;
            foreach (var (label, off) in Ablations(world, cam, sun))
            {
                var undo = off();
                yield return new WaitForSeconds(_o.settle);
                yield return Sample(label);
                undo();
            }
            QualitySettings.SetQualityLevel(original, true);
            Finish(dir, null);
        }

        IEnumerator Sample(string name)
        {
            var main = new List<double>();
            var render = new List<double>();
            var gpu = new List<double>();
            using var setpass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            using var tris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            using var casters = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Shadow Casters Count");
            var timings = new FrameTiming[1];
            long sp = 0, t = 0, sc = 0;
            int frames = 0;
            var foliage = TrackWorld.Current ? TrackWorld.Current.Foliage : null;
            float end = Time.realtimeSinceStartup + _o.sample;
            while (Time.realtimeSinceStartup < end)
            {
                yield return null;
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, timings) > 0)
                {
                    main.Add(timings[0].cpuMainThreadFrameTime);
                    render.Add(timings[0].cpuRenderThreadFrameTime);
                    if (timings[0].gpuFrameTime > 0.05) gpu.Add(timings[0].gpuFrameTime);
                }
                sp += setpass.LastValue; t += tris.LastValue; sc += casters.LastValue;
                frames++;
            }
            frames = Mathf.Max(1, frames);
            _report.AppendLine($"{name,-8} {Stat(main),-13} {Stat(render),-13} {Stat(gpu),-13} {sp / frames,7}  {t / frames / 1000,7}  {sc / frames,14}  " +
                $"{(foliage ? foliage.LastInstances : 0),11}  {(foliage ? foliage.LastTriangles / 1000 : 0),12}");
        }

        /// <summary>Each switches one part off and returns how to switch it back on.</summary>
        static IEnumerable<(string, Func<Action>)> Ablations(TrackWorld world, Camera cam, Light sun)
        {
            yield return ("all on", () => () => { });
            Func<Action> Hide(Func<IEnumerable<Renderer>> pick) => () =>
            {
                var rs = pick().Where(r => r && r.enabled).ToList();
                foreach (var r in rs) r.enabled = false;
                return () => { foreach (var r in rs) if (r) r.enabled = true; };
            };
            Transform Child(string name) => world ? world.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name) : null;
            if (world && world.Foliage) yield return ("-trees", () => { world.Foliage.enabled = false; return () => world.Foliage.enabled = true; });
            yield return ("-ground", Hide(() => Child("Ground") ? Child("Ground").GetComponentsInChildren<MeshRenderer>().Where(r => r.name.StartsWith("Fine") || r.name.StartsWith("Coarse") || r.name == "Skirt") : Enumerable.Empty<Renderer>()));
            yield return ("-stadium", Hide(() => Child("Stadium") ? Child("Stadium").GetComponentsInChildren<Renderer>() : Enumerable.Empty<Renderer>()));
            yield return ("-cars", Hide(() => NetworkCar.All.SelectMany(c => c.GetComponentsInChildren<Renderer>())));
            if (cam)
            {
                var data = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(cam);
                yield return ("-post", () => { bool p = data.renderPostProcessing; data.renderPostProcessing = false; return () => data.renderPostProcessing = p; });
            }
            var ssao = ActiveSsao();
            if (ssao) yield return ("-ssao", () => { ssao.SetActive(false); return () => ssao.SetActive(true); });
            // Last: the times after switching the sun's shadows back on aren't reliable.
            if (sun) yield return ("-shadows", () => { var m = sun.shadows; sun.shadows = LightShadows.None; return () => sun.shadows = m; });
        }

        static UnityEngine.Rendering.Universal.ScriptableRendererFeature ActiveSsao()
        {
            var urp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
            if (!urp) return null;
            foreach (var r in urp.rendererDataList)
                if (r)
                    foreach (var f in r.rendererFeatures)
                        if (f && f.isActive && f is UnityEngine.Rendering.Universal.ScreenSpaceAmbientOcclusion) return f;
            return null;
        }

        static string Stat(List<double> v)
        {
            if (v.Count == 0) return "n/a";
            v.Sort();
            return $"{v[v.Count / 2]:0.0} / {v[Mathf.Min(v.Count - 1, (int)(v.Count * 0.95f))]:0.0}";
        }

        void Finish(string dir, string error)
        {
            if (error != null) _report.AppendLine("FAILED: " + error);
            string path = Path.Combine(dir, "report.txt");
            File.WriteAllText(path, _report.ToString());
            Debug.Log("[PerfCheck] " + (error ?? "done") + ": " + path);
            Finished?.Invoke(path);
            Destroy(gameObject);
            if (_o.quit && !Application.isEditor) Application.Quit();
        }
    }
}
