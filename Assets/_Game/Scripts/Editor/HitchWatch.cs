using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Profiling;
using UnityEditorInternal;

namespace RubberbandRacing.EditorTools
{
    /// <summary>
    /// Finds hitches (M6l): records the Profiler while armed and, for every main-thread frame longer than a threshold,
    /// appends the frame's heaviest samples (by self time, and the hot path down from the player loop) to a log.
    /// Survives the domain reload of entering Play mode. From the command line:
    /// <c>RubberbandRacing.EditorTools.HitchWatch.Start("Logs/hitches.txt", 30)</c>, play, then <c>HitchWatch.Stop()</c>.
    /// </summary>
    [InitializeOnLoad]
    public static class HitchWatch
    {
        const string Key = "rbr.hitchwatch";
        static string _file;
        static float _threshold;
        static int _next = -1;
        static int _frames, _hitches;

        static HitchWatch()
        {
            var s = SessionState.GetString(Key, "");
            if (s.Length == 0) return;
            var p = s.Split('|');
            _file = p[0];
            _threshold = float.Parse(p[1], System.Globalization.CultureInfo.InvariantCulture);
            EditorApplication.update += Tick;
        }

        public static string Start(string file = "Logs/hitches.txt", float thresholdMs = 30f)
        {
            _file = Path.GetFullPath(file);
            _threshold = thresholdMs;
            Directory.CreateDirectory(Path.GetDirectoryName(_file));
            File.WriteAllText(_file, $"Hitches over {thresholdMs} ms (main thread), {System.DateTime.Now:yyyy-MM-dd HH:mm:ss}\n\n");
            SessionState.SetString(Key, _file + "|" + thresholdMs.ToString(System.Globalization.CultureInfo.InvariantCulture));
            ProfilerDriver.ClearAllFrames();
            ProfilerDriver.profileEditor = false;
            ProfilerDriver.enabled = true;
            _next = -1;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            return _file;
        }

        public static string Stop()
        {
            Tick();
            EditorApplication.update -= Tick;
            SessionState.EraseString(Key);
            ProfilerDriver.enabled = false;
            if (_file != null) File.AppendAllText(_file, $"\n{_hitches} hitches in {_frames} frames analysed.\n");
            return _file;
        }

        static void Tick()
        {
            if (!ProfilerDriver.enabled || _file == null) return;
            int first = ProfilerDriver.firstFrameIndex, last = ProfilerDriver.lastFrameIndex;
            if (last < 0) return;
            if (_next < first) _next = first;
            var sb = new StringBuilder();
            // The newest frame may still be filling in.
            for (; _next < last; _next++)
            {
                using var view = ProfilerDriver.GetHierarchyFrameDataView(_next, 0, HierarchyFrameDataView.ViewModes.Default,
                    HierarchyFrameDataView.columnTotalTime, false);
                if (view == null || !view.valid) continue;
                _frames++;
                if (view.frameTimeMs < _threshold) continue;
                _hitches++;
                sb.Append($"Frame {_next}: {view.frameTimeMs:0.0} ms\n");
                // Self time by sample name over the whole frame.
                var self = new Dictionary<string, float>();
                var stack = new Stack<int>();
                stack.Push(view.GetRootItemID());
                var kids = new List<int>();
                while (stack.Count > 0)
                {
                    int id = stack.Pop();
                    string name = view.GetItemName(id);
                    float s = view.GetItemColumnDataAsFloat(id, HierarchyFrameDataView.columnSelfTime);
                    self[name] = (self.TryGetValue(name, out var v) ? v : 0f) + s;
                    view.GetItemChildren(id, kids);
                    foreach (var k in kids) stack.Push(k);
                }
                sb.Append("  self: ").Append(string.Join(", ", self.OrderByDescending(x => x.Value).Take(8).Select(x => $"{x.Key} {x.Value:0.0}"))).Append('\n');
                // Hot path: follow the heaviest child while it is a good share of the frame.
                sb.Append("  path: ");
                int cur = view.GetRootItemID();
                for (int depth = 0; depth < 14; depth++)
                {
                    view.GetItemChildren(cur, kids);
                    if (kids.Count == 0) break;
                    int best = kids.OrderByDescending(k => view.GetItemColumnDataAsFloat(k, HierarchyFrameDataView.columnTotalTime)).First();
                    float t = view.GetItemColumnDataAsFloat(best, HierarchyFrameDataView.columnTotalTime);
                    if (t < view.frameTimeMs * 0.25f) break;
                    sb.Append(view.GetItemName(best)).Append($" {t:0.0} > ");
                    cur = best;
                }
                sb.Append('\n');
            }
            if (sb.Length > 0) File.AppendAllText(_file, sb.ToString());
        }
    }
}
