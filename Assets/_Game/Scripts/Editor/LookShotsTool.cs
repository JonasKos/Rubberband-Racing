using System.IO;
using System.Linq;
using RubberbandRacing.Dev;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RubberbandRacing.EditorTools
{
    /// <summary>
    /// Takes the fixed look shots (see <see cref="LookShots"/>): opens TrackLab, enters Play mode, drives each listed
    /// track on the autopilot, saves the shots and leaves Play mode. From the command line:
    /// <c>unity command script eval --code "return RubberbandRacing.EditorTools.LookShotsTool.Run(\"Logs/LookShots/after\", \"0,3\");"</c>,
    /// then wait for <c>done.txt</c> in the returned folder.
    /// </summary>
    [InitializeOnLoad]
    public static class LookShotsTool
    {
        const string PendingKey = "rbr.lookshots.pending";
        const string LabScene = "Assets/_Game/Scenes/TrackLab.unity";

        static LookShotsTool() => EditorApplication.playModeStateChanged += OnPlayModeChanged;

        [MenuItem("Rubberband Racing/Take look shots")]
        static void Menu() => Debug.Log("[LookShots] " + Run());

        public static string Run(string outDir = "Logs/LookShots/latest", string tracks = "0", bool car = false)
        {
            string dir = Path.GetFullPath(outDir);
            string done = Path.Combine(dir, "done.txt");
            if (File.Exists(done)) File.Delete(done);
            if (EditorApplication.isPlaying) return "ERROR: leave Play mode first";
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != LabScene)
            {
                if (scene.isDirty) return "ERROR: the open scene has unsaved changes; save it first";
                EditorSceneManager.OpenScene(LabScene);
            }
            SessionState.SetString(PendingKey, dir + "|" + tracks + "|" + (car ? "car" : ""));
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
            var tracks = parts.Length > 1 ? parts[1].Split(',').Select(t => int.TryParse(t, out int i) ? i : 0).ToArray() : new[] { 0 };
            LookShots.Finished -= OnFinished;
            LookShots.Finished += OnFinished;
            LookShots.Arm(new LookShots.Options { outDir = parts[0], tracks = tracks, car = parts.Length > 2 && parts[2] == "car" });
        }

        static void OnFinished(string log)
        {
            LookShots.Finished -= OnFinished;
            Debug.Log("[LookShots] Done:\n" + log);
            EditorApplication.isPlaying = false;
        }
    }
}
