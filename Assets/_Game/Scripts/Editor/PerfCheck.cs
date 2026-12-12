using System.IO;
using RubberbandRacing.Dev;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RubberbandRacing.EditorTools
{
    /// <summary>
    /// One-click performance check (see <see cref="PerfProbe"/>, plan M6l): opens the Floor scene, enters Play mode,
    /// plays a bot round held on the grid, measures every graphics preset and leaves Play mode. Menu: Rubberband
    /// Racing ▸ Check performance. From the command line: <c>Tools/perfcheck.sh</c>.
    /// </summary>
    [InitializeOnLoad]
    public static class PerfCheck
    {
        const string PendingKey = "rbr.perfcheck.pending";
        const string FloorScene = "Assets/_Game/Scenes/Floor.unity";

        static PerfCheck() => EditorApplication.playModeStateChanged += OnPlayModeChanged;

        [MenuItem("Rubberband Racing/Check performance")]
        static void Menu() => Debug.Log("[PerfCheck] " + Run());

        /// <summary>Starts a check; returns the output folder (its <c>report.txt</c> appears when done) or an error.</summary>
        public static string Run(string outDir = "Logs/PerfCheck/latest", int bots = 7)
        {
            string dir = Path.GetFullPath(outDir);
            string report = Path.Combine(dir, "report.txt");
            if (File.Exists(report)) File.Delete(report);
            if (EditorApplication.isPlaying) return "ERROR: leave Play mode first";
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != FloorScene)
            {
                if (scene.isDirty) return "ERROR: the open scene has unsaved changes; save it first";
                EditorSceneManager.OpenScene(FloorScene);
            }
            // GPU times need frame timing stats (on in the project's player settings since M6l).
            PlayerSettings.enableFrameTimingStats = true;
            SessionState.SetString(PendingKey, dir + "|" + bots);
            // Measured at 1080p, the budget's resolution (the Game view's own size is restored afterwards).
            var gv = GameView();
            if (gv != null)
            {
                SessionState.SetInt("rbr.perfcheck.size", (int)gv.GetType().GetProperty("selectedSizeIndex", Flags).GetValue(gv));
                gv.GetType().GetMethod("SetCustomResolution", Flags).Invoke(gv, new object[] { new Vector2(1920, 1080), "PerfCheck 1080p" });
            }
            EditorApplication.isPlaying = true;
            return dir;
        }

        static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredEditMode && SessionState.GetString(PendingKey, "") == "" && SessionState.GetBool("rbr.perfcheck.ran", false))
            {
                SessionState.EraseBool("rbr.perfcheck.ran");
                int size = SessionState.GetInt("rbr.perfcheck.size", -1);
                var gv = GameView();
                if (gv != null && size >= 0) gv.GetType().GetProperty("selectedSizeIndex", Flags).SetValue(gv, size);
            }
            if (change != PlayModeStateChange.EnteredPlayMode) return;
            string pending = SessionState.GetString(PendingKey, "");
            if (pending.Length == 0) return;
            SessionState.EraseString(PendingKey);
            // Driven from the command line, the Editor usually lacks focus: without this Play mode stalls.
            UnityEngine.Application.runInBackground = true;
            SessionState.SetBool("rbr.perfcheck.ran", true);
            var parts = pending.Split('|');
            PerfProbe.Finished += OnFinished;
            PerfProbe.Arm(new PerfProbe.Options { outDir = parts[0], bots = parts.Length > 1 && int.TryParse(parts[1], out int b) ? b : 7 });
        }

        const System.Reflection.BindingFlags Flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;

        static EditorWindow GameView()
        {
            var t = typeof(Editor).Assembly.GetType("UnityEditor.GameView");
            return t != null ? EditorWindow.GetWindow(t, false, null, false) : null;
        }

        static void OnFinished(string report)
        {
            PerfProbe.Finished -= OnFinished;
            EditorApplication.isPlaying = false;
        }
    }
}
