using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using RubberbandRacing.Band;
using RubberbandRacing.CameraControl;
using RubberbandRacing.Look;
using RubberbandRacing.Net;
using RubberbandRacing.Track;
using UnityEngine;

namespace RubberbandRacing.Dev
{
    /// <summary>
    /// Dev tool: records the band → car dive frame by frame and flags visual pops (plan section 14, "Dive check").
    /// <para>Optionally plays a quick round by itself (hosts on LAN with autoplay, adds bots, short timers, 1 lap). From the
    /// start of the <see cref="GamePhase.Transition"/> until <see cref="Options.tailSeconds"/> into the race it grabs every
    /// rendered frame (downscaled, UI included) plus one line of state (dive, look, camera, world, and any
    /// <see cref="Probes"/>). At the end it compares each frame with the previous one, over the whole image and per screen
    /// cell, flags sudden changes, and writes into <see cref="Options.outDir"/>:</para>
    /// <list type="bullet">
    /// <item><c>report.txt</c>: summary, flagged frames (worst first), events (swap, phase and look changes), the state log;</item>
    /// <item><c>frames/NNN.png</c>: every frame;</item>
    /// <item><c>overview.png</c>: the whole dive on one sheet, <c>swap.png</c>: every frame around the swap,
    /// <c>flag_K.png</c>: every frame around each of the worst flags. Tiles carry their frame number; a red border marks
    /// a flagged frame, yellow the swap.</item>
    /// </list>
    /// Start it from the Editor with <c>RubberbandRacing.EditorTools.DiveCheck.Run()</c> (menu Rubberband Racing ▸ Verify
    /// dive transition, or <c>Tools/divecheck.sh</c>), or in a build with <c>-rbr-divecheck [outDir]</c>.
    /// The dive runs on the server clock, so slow frames are skipped rather than slowed down: every frame that was
    /// actually rendered is analysed, but there are fewer of them than in normal play.
    /// </summary>
    public class DiveRecorder : MonoBehaviour
    {
        [Serializable]
        public class Options
        {
            public string outDir = "Logs/DiveCheck/latest";
            [Tooltip("Host a LAN round with autoplay and bots by itself; otherwise just wait for the next transition.")]
            public bool autoStart = true;
            public int bots = 2;
            [Tooltip("Shorter vote and start-pick timers for the auto round.")]
            public bool quickTimers = true;
            [Tooltip("Keep recording this long into the race (the helmet intro and the first chase-cam frames).")]
            public float tailSeconds = 3f;
            public int width = 384, height = 216;
            [Tooltip("Mean colour change (sum of |ΔR|+|ΔG|+|ΔB| of the frame averages, 0–765) that counts as a pop.")]
            public float meanThreshold = 10f;
            [Tooltip("The same for the worst of the 4×4 screen cells (catches local pops, e.g. ground through the road).")]
            public float cellThreshold = 30f;
            public int flagSheets = 4;
            [Tooltip("Give up if no transition has started after this long (s).")]
            public float timeout = 240f;
        }

        /// <summary>Extra state for the per-frame log (name → value). Later chunks add theirs, e.g. terrain or foliage.</summary>
        public static readonly Dictionary<string, Func<string>> Probes = new Dictionary<string, Func<string>>();
        /// <summary>Raised with the report's path when a check has finished (or failed: the report says why).</summary>
        public static event Action<string> Finished;
        public static DiveRecorder Current { get; private set; }

        const int Cells = 4;

        class Frame
        {
            public int index;
            public GamePhase phase;
            public float t;
            public string state;
            public float[] cells; // Cells² × RGB
            public float meanDelta, cellDelta;
            public bool swapped, lookActive;
        }

        Options _o;
        readonly List<Frame> _frames = new List<Frame>();
        readonly List<string> _notes = new List<string>();
        Texture2D _small;
        string _framesDir;

        /// <summary>Starts a check (one at a time; a running one is replaced).</summary>
        public static DiveRecorder Arm(Options options = null)
        {
            if (Current) Destroy(Current.gameObject);
            var go = new GameObject("DiveRecorder");
            DontDestroyOnLoad(go);
            Current = go.AddComponent<DiveRecorder>();
            Current._o = options ?? new Options();
            return Current;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void FromCommandLine()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-rbr-divecheck");
            if (i < 0) return;
            var o = new Options();
            if (i + 1 < args.Length && !args[i + 1].StartsWith("-")) o.outDir = args[i + 1];
            Arm(o);
        }

        IEnumerator Start()
        {
            _o.outDir = Path.GetFullPath(_o.outDir);
            _framesDir = Path.Combine(_o.outDir, "frames");
            if (Directory.Exists(_o.outDir)) Directory.Delete(_o.outDir, true);
            Directory.CreateDirectory(_framesDir);
            Debug.Log($"[DiveCheck] Recording into {_o.outDir}");
            float started = Time.realtimeSinceStartup;

            if (_o.autoStart) yield return AutoRound(started);

            // Wait for the dive.
            GamePhaseManager gm = null;
            while (gm == null || !gm.IsSpawned || gm.Phase.Value != GamePhase.Transition)
            {
                if (Time.realtimeSinceStartup - started > _o.timeout) { Fail("no transition started within the timeout"); yield break; }
                gm = FindAnyObjectByType<GamePhaseManager>();
                yield return null;
            }

            _small = new Texture2D(_o.width, _o.height, TextureFormat.RGBA32, false);
            var wait = new WaitForEndOfFrame();
            while (true)
            {
                yield return wait;
                if (gm == null || !gm.IsSpawned) { _notes.Add("session ended during the recording"); break; }
                var phase = gm.Phase.Value;
                float t = (float)(gm.ServerNow - gm.PhaseStart.Value);
                if (phase != GamePhase.Transition && (phase != GamePhase.Racing || t > _o.tailSeconds)) break;
                Grab(phase, t);
            }
            Analyse();
        }

        IEnumerator AutoRound(float started)
        {
            BandToyManager.Autoplay = true;
            while (SessionService.Instance == null) yield return null;
            if (!SessionService.Instance.InSession) SessionService.Instance.HostDirect();
            GamePhaseManager gm = null;
            while (gm == null || !gm.IsSpawned)
            {
                if (Time.realtimeSinceStartup - started > 30f) { _notes.Add("auto round: could not host"); yield break; }
                gm = FindAnyObjectByType<GamePhaseManager>();
                yield return null;
            }
            yield return new WaitForSeconds(1f);
            if (!gm.IsServer) { _notes.Add("auto round: not the host, waiting for a transition"); yield break; }
            int bots = 0;
            foreach (var b in NetworkBand.All) if (b.IsBot.Value) bots++;
            for (; bots < _o.bots; bots++) gm.ServerAddBot();
            if (_o.quickTimers)
            {
                gm.voteTime = Mathf.Min(gm.voteTime, 3f);
                gm.startPickTime = Mathf.Min(gm.startPickTime, 6f);
            }
            gm.Laps.Value = 1;
            if (gm.Phase.Value == GamePhase.Lobby) gm.ServerStartRound();
        }

        void Grab(GamePhase phase, float t)
        {
            var full = ScreenCapture.CaptureScreenshotAsTexture();
            var rt = RenderTexture.GetTemporary(_o.width, _o.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear); // the bytes are already sRGB: copy them as they are
            Graphics.Blit(full, rt);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            _small.ReadPixels(new Rect(0, 0, _o.width, _o.height), 0, 0, false);
            _small.Apply(false);
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            Destroy(full);

            var f = new Frame { index = _frames.Count, phase = phase, t = t, cells = CellMeans(_small.GetPixels32()) };
            var dive = FindAnyObjectByType<ScaleSwapTransition>();
            var look = CircuitLook.Instance;
            f.swapped = dive ? dive.Swapped : phase != GamePhase.Transition;
            f.lookActive = look && look.Active;
            f.state = State(phase, t, dive, look);
            File.WriteAllBytes(Path.Combine(_framesDir, f.index.ToString("000") + ".png"), _small.EncodeToPNG());
            _frames.Add(f);
        }

        float[] CellMeans(Color32[] px)
        {
            var sum = new float[Cells * Cells * 3];
            var count = new int[Cells * Cells];
            int w = _o.width, h = _o.height;
            for (int y = 0; y < h; y += 2)
                for (int x = 0; x < w; x += 2)
                {
                    int c = (y * Cells / h) * Cells + x * Cells / w;
                    var p = px[y * w + x];
                    sum[c * 3] += p.r; sum[c * 3 + 1] += p.g; sum[c * 3 + 2] += p.b;
                    count[c]++;
                }
            for (int c = 0; c < count.Length; c++)
                for (int k = 0; k < 3; k++) sum[c * 3 + k] /= Mathf.Max(1, count[c]);
            return sum;
        }

        static string State(GamePhase phase, float t, ScaleSwapTransition dive, CircuitLook look)
        {
            var cam = Camera.main;
            var world = TrackWorld.Current;
            var sb = new StringBuilder();
            sb.AppendFormat(CultureInfo.InvariantCulture, "{0} t={1:0.000}", phase, t);
            if (dive) sb.AppendFormat(CultureInfo.InvariantCulture, " swapped={0} swell={1:0.000}", dive.Swapped, dive.Swell);
            if (look) sb.AppendFormat(CultureInfo.InvariantCulture, " look={0} blend={1:0.00}", look.Active, look.BlendAmount);
            sb.AppendFormat(CultureInfo.InvariantCulture, " fog={0}/{1:0.000000}", RenderSettings.fog, RenderSettings.fogDensity);
            if (cam)
                sb.AppendFormat(CultureInfo.InvariantCulture, " cam={0} rot={1} fov={2:0.0} clip={3:0.#####}..{4:0.#}",
                    cam.transform.position.ToString("F3"), cam.transform.eulerAngles.ToString("F1"), cam.fieldOfView, cam.nearClipPlane, cam.farClipPlane);
            if (world) sb.AppendFormat(CultureInfo.InvariantCulture, " world={0} scaleY={1:0.0000}", world.Visible, world.transform.localScale.y);
            foreach (var p in Probes)
            {
                string v;
                try { v = p.Value(); } catch (Exception e) { v = "!" + e.GetType().Name; }
                sb.Append(' ').Append(p.Key).Append('=').Append(v);
            }
            return sb.ToString();
        }

        // ── Analysis and output ────────────────────────────────────────────────────────────
        void Analyse()
        {
            int swap = -1;
            var events = new List<string>();
            for (int i = 0; i < _frames.Count; i++)
            {
                var f = _frames[i];
                if (i == 0) { events.Add($"{i:000} start ({f.phase})"); continue; }
                var p = _frames[i - 1];
                float mean = 0f, worst = 0f;
                var a = new float[3];
                var b = new float[3];
                for (int c = 0; c < Cells * Cells; c++)
                {
                    float d = 0f;
                    for (int k = 0; k < 3; k++)
                    {
                        d += Mathf.Abs(f.cells[c * 3 + k] - p.cells[c * 3 + k]);
                        a[k] += f.cells[c * 3 + k]; b[k] += p.cells[c * 3 + k];
                    }
                    worst = Mathf.Max(worst, d);
                }
                for (int k = 0; k < 3; k++) mean += Mathf.Abs(a[k] - b[k]) / (Cells * Cells);
                f.meanDelta = mean;
                f.cellDelta = worst;
                if (f.swapped && !p.swapped) { swap = i; events.Add($"{i:000} swap"); }
                if (f.phase != p.phase) events.Add($"{i:000} phase {p.phase} → {f.phase}");
                if (f.lookActive != p.lookActive) events.Add($"{i:000} circuit look {(f.lookActive ? "on" : "off")}");
            }

            var flagged = new List<Frame>();
            foreach (var f in _frames)
                if (f.index > 0 && (f.meanDelta > _o.meanThreshold || f.cellDelta > _o.cellThreshold)) flagged.Add(f);
            flagged.Sort((x, y) => Score(y).CompareTo(Score(x)));

            float span = _frames.Count > 1 ? _frames[_frames.Count - 1].t - _frames[0].t : 0f;
            var r = new StringBuilder();
            r.AppendLine("Dive check " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
            r.AppendLine($"Frames: {_frames.Count}   swap at frame: {(swap >= 0 ? swap.ToString("000") : "none")}   flagged: {flagged.Count}");
            r.AppendLine($"Thresholds: mean Δ > {_o.meanThreshold}, cell Δ > {_o.cellThreshold} (sum of |ΔR|+|ΔG|+|ΔB|, 0–765; 4×4 cells)");
            r.AppendLine("Note: the dive runs on the server clock, so capturing every frame lowers the frame rate; Δ between");
            r.AppendLine("frames is therefore larger than in normal play during fast camera moves (expected, not a pop).");
            r.AppendLine("Expected flags (by design, not pops): frame 1 (the start-pick overlay hides) and the first ~1 s of");
            r.AppendLine("Racing (the helmet intro drops over the screen and the HUD panels glide out; off in Settings).");
            foreach (var n in _notes) r.AppendLine("Note: " + n);
            r.AppendLine();
            r.AppendLine("Flagged frames (worst first; compare with the frame before):");
            if (flagged.Count == 0) r.AppendLine("  none");
            foreach (var f in flagged)
                r.AppendLine(string.Format(CultureInfo.InvariantCulture, "  {0:000}  mean Δ {1,6:0.0}  cell Δ {2,6:0.0}  {3}", f.index, f.meanDelta, f.cellDelta, f.state));
            r.AppendLine();
            r.AppendLine("Events:");
            foreach (var e in events) r.AppendLine("  " + e);
            r.AppendLine();
            r.AppendLine("Sheets: overview.png (whole dive), swap.png (around the swap), flag_K.png (around the K-th worst flag).");
            r.AppendLine("Tiles are labelled with their frame number; red border = flagged, yellow = swap.");
            r.AppendLine();
            r.AppendLine("Per-frame log (frame, mean Δ, cell Δ, state):");
            foreach (var f in _frames)
                r.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0:000} {1,6:0.0} {2,6:0.0}  {3}", f.index, f.meanDelta, f.cellDelta, f.state));

            var flaggedSet = new HashSet<int>();
            foreach (var f in flagged) flaggedSet.Add(f.index);
            int step = Mathf.Max(1, Mathf.CeilToInt(_frames.Count / 48f));
            var overview = new List<int>();
            for (int i = 0; i < _frames.Count; i += step) overview.Add(i);
            foreach (var f in flagged) if (!overview.Contains(f.index)) overview.Add(f.index);
            if (swap >= 0 && !overview.Contains(swap)) overview.Add(swap);
            overview.Sort();
            Sheet("overview.png", overview, 8, flaggedSet, swap);
            if (swap >= 0) Sheet("swap.png", Range(swap - 6, swap + 5), 6, flaggedSet, swap);
            for (int k = 0; k < Mathf.Min(_o.flagSheets, flagged.Count); k++)
                Sheet($"flag_{k + 1}.png", Range(flagged[k].index - 3, flagged[k].index + 2), 6, flaggedSet, swap);

            string report = Path.Combine(_o.outDir, "report.txt");
            File.WriteAllText(report, r.ToString());
            Debug.Log($"[DiveCheck] {_frames.Count} frames, {flagged.Count} flagged. Report: {report}");
            Done(report);
        }

        static float Score(Frame f) => Mathf.Max(f.meanDelta / 10f, f.cellDelta / 30f);

        List<int> Range(int from, int to)
        {
            var l = new List<int>();
            for (int i = Mathf.Max(0, from); i <= Mathf.Min(_frames.Count - 1, to); i++) l.Add(i);
            return l;
        }

        void Sheet(string name, List<int> ids, int cols, HashSet<int> flagged, int swap)
        {
            if (ids.Count == 0) return;
            int tw = _o.width, th = _o.height, pad = 4;
            int rows = (ids.Count + cols - 1) / cols;
            int W = cols * (tw + pad), H = rows * (th + pad);
            var px = new Color32[W * H];
            var tile = new Texture2D(2, 2);
            for (int k = 0; k < ids.Count; k++)
            {
                string file = Path.Combine(_framesDir, ids[k].ToString("000") + ".png");
                if (!File.Exists(file) || !tile.LoadImage(File.ReadAllBytes(file))) continue;
                var src = tile.GetPixels32();
                int ox = (k % cols) * (tw + pad) + pad / 2;
                int oy = (rows - 1 - k / cols) * (th + pad) + pad / 2;
                for (int y = 0; y < th; y++)
                    Array.Copy(src, y * tw, px, (oy + y) * W + ox, Mathf.Min(tw, tile.width));
                Color32 border = ids[k] == swap ? new Color32(255, 220, 0, 255) : flagged.Contains(ids[k]) ? new Color32(255, 40, 40, 255) : new Color32(0, 0, 0, 255);
                for (int i = -pad / 2; i < tw + pad / 2; i++)
                    for (int b = 1; b <= pad / 2; b++)
                    {
                        Put(px, W, H, ox + i, oy - b, border);
                        Put(px, W, H, ox + i, oy + th - 1 + b, border);
                    }
                for (int j = -pad / 2; j < th + pad / 2; j++)
                    for (int b = 1; b <= pad / 2; b++)
                    {
                        Put(px, W, H, ox - b, oy + j, border);
                        Put(px, W, H, ox + tw - 1 + b, oy + j, border);
                    }
                Label(px, W, H, ox + 4, oy + th - 4, ids[k].ToString("000"));
            }
            Destroy(tile);
            var sheet = new Texture2D(W, H, TextureFormat.RGBA32, false);
            sheet.SetPixels32(px);
            File.WriteAllBytes(Path.Combine(_o.outDir, name), sheet.EncodeToPNG());
            Destroy(sheet);
        }

        static void Put(Color32[] px, int w, int h, int x, int y, Color32 c)
        {
            if (x >= 0 && y >= 0 && x < w && y < h) px[y * w + x] = c;
        }

        // 3×5 digits, drawn ×3 with a dark backing; (x, top) is the label's top-left in texture space (y up).
        static readonly string[] Digits =
        {
            "111101101101111", "010110010010111", "111001111100111", "111001111001111", "101101111001001",
            "111100111001111", "111100111101111", "111001001001001", "111101111101111", "111101111001111",
        };

        static void Label(Color32[] px, int w, int h, int x, int top, string text)
        {
            const int s = 3;
            int lw = text.Length * 4 * s + s, lh = 7 * s;
            for (int j = 0; j < lh; j++)
                for (int i = 0; i < lw; i++) Put(px, w, h, x + i, top - j, new Color32(0, 0, 0, 255));
            for (int n = 0; n < text.Length; n++)
            {
                string g = Digits[text[n] - '0'];
                for (int row = 0; row < 5; row++)
                    for (int col = 0; col < 3; col++)
                        if (g[row * 3 + col] == '1')
                            for (int dy = 0; dy < s; dy++)
                                for (int dx = 0; dx < s; dx++)
                                    Put(px, w, h, x + s + n * 4 * s + col * s + dx, top - s - row * s - dy, new Color32(255, 255, 255, 255));
            }
        }

        void Fail(string why)
        {
            string report = Path.Combine(_o.outDir, "report.txt");
            File.WriteAllText(report, "Dive check FAILED: " + why + Environment.NewLine);
            Debug.LogWarning("[DiveCheck] Failed: " + why);
            Done(report);
        }

        void Done(string report)
        {
            if (_small) Destroy(_small);
            Finished?.Invoke(report);
            if (Current == this) Current = null;
            Destroy(gameObject);
        }
    }
}
