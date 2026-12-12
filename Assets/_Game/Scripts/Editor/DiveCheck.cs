using System.IO;
using RubberbandRacing.Dev;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RubberbandRacing.EditorTools
{
    /// <summary>
    /// One-click dive check (see <see cref="DiveRecorder"/>): opens the Floor scene, enters Play mode, plays a quick
    /// LAN round with bots on autoplay, records the transition frame by frame, writes the report and contact sheets,
    /// and leaves Play mode. Menu: Rubberband Racing ▸ Verify dive transition. From the command line:
    /// <c>unity command script eval --code "return RubberbandRacing.EditorTools.DiveCheck.Run();"</c>, then wait for
    /// <c>report.txt</c> in the returned folder (<c>Tools/divecheck.sh</c> does both).
    /// </summary>
    [InitializeOnLoad]
    public static class DiveCheck
    {
        const string PendingKey = "rbr.divecheck.pending";
        const string FloorScene = "Assets/_Game/Scenes/Floor.unity";
        public const string DefaultOut = "Logs/DiveCheck/latest";

        static DiveCheck() => EditorApplication.playModeStateChanged += OnPlayModeChanged;

        [MenuItem("Rubberband Racing/Verify dive transition")]
        static void Menu() => Debug.Log("[DiveCheck] " + Run());

        /// <summary>Starts a check; returns the output folder (its <c>report.txt</c> appears when done) or an error.</summary>
        public static string Run(string outDir = DefaultOut, int bots = 2)
        {
            string dir = Path.GetFullPath(outDir);
            string report = Path.Combine(dir, "report.txt");
            if (File.Exists(report)) File.Delete(report);
            if (EditorApplication.isPlaying)
            {
                Arm(dir, bots);
                return dir;
            }
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != FloorScene)
            {
                if (scene.isDirty) return "ERROR: the open scene has unsaved changes; save it first";
                EditorSceneManager.OpenScene(FloorScene);
            }
            SessionState.SetString(PendingKey, dir + "|" + bots);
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
            Arm(parts[0], parts.Length > 1 && int.TryParse(parts[1], out int b) ? b : 2);
        }

        static void Arm(string dir, int bots)
        {
            DiveRecorder.Finished -= OnFinished;
            DiveRecorder.Finished += OnFinished;
            DiveRecorder.Arm(new DiveRecorder.Options { outDir = dir, bots = bots });
        }

        static void OnFinished(string report)
        {
            DiveRecorder.Finished -= OnFinished;
            Debug.Log("[DiveCheck] Done: " + report);
            EditorApplication.isPlaying = false;
        }
    }
}
