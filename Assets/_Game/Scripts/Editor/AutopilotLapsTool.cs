using System.IO;
using System.Linq;
using RubberbandRacing.Dev;
using UnityEditor;
using UnityEditor.SceneManagement;

namespace RubberbandRacing.EditorTools
{
    /// <summary>
    /// Runs <see cref="AutopilotLaps"/>: opens TrackLab, enters Play mode, laps each listed track on the autopilot and
    /// writes <c>report.txt</c>, then leaves Play mode. From the command line:
    /// <c>unity command script eval --code "return RubberbandRacing.EditorTools.AutopilotLapsTool.Run(\"Logs/Laps\", \"0,1,2,3,4,5,6,7\");"</c>
    /// </summary>
    [InitializeOnLoad]
    public static class AutopilotLapsTool
    {
        const string PendingKey = "rbr.autopilotlaps.pending";
        const string LabScene = "Assets/_Game/Scenes/TrackLab.unity";

        static AutopilotLapsTool() => EditorApplication.playModeStateChanged += OnPlayModeChanged;

        public static string Run(string outDir = "Logs/Laps", string tracks = "0", int laps = 2)
        {
            string dir = Path.GetFullPath(outDir);
            string report = Path.Combine(dir, "report.txt");
            if (File.Exists(report)) File.Delete(report);
            if (EditorApplication.isPlaying) return "ERROR: leave Play mode first";
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != LabScene)
            {
                if (scene.isDirty) return "ERROR: the open scene has unsaved changes; save it first";
                EditorSceneManager.OpenScene(LabScene);
            }
            SessionState.SetString(PendingKey, $"{dir}|{tracks}|{laps}");
            EditorApplication.isPlaying = true;
            return dir;
        }

        static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change != PlayModeStateChange.EnteredPlayMode) return;
            string pending = SessionState.GetString(PendingKey, "");
            if (pending.Length == 0) return;
            SessionState.EraseString(PendingKey);
            // Driven from the command line, the Editor usually lacks focus: without this Play mode stalls.
            UnityEngine.Application.runInBackground = true;
            var parts = pending.Split('|');
            var tracks = parts[1].Split(',').Select(t => int.TryParse(t, out int i) ? i : 0).ToArray();
            AutopilotLaps.Arm(new AutopilotLaps.Options { outDir = parts[0], tracks = tracks, laps = int.Parse(parts[2]) });
            EditorApplication.update += WaitForReport;

            void WaitForReport()
            {
                if (!File.Exists(Path.Combine(parts[0], "report.txt")) && EditorApplication.isPlaying) return;
                EditorApplication.update -= WaitForReport;
                if (EditorApplication.isPlaying) EditorApplication.isPlaying = false;
            }
        }
    }
}
