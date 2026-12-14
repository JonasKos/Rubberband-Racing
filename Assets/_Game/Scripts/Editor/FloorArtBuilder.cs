using RubberbandRacing.Band;
using RubberbandRacing.Floor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace RubberbandRacing.EditorTools
{
    /// <summary>
    /// Rubberband Racing ▸ Build floor art (plan M6k): makes the bedroom's materials (<c>Art/Floor/Room.mat</c>,
    /// <c>ContactShadow.mat</c>), puts a <see cref="Bedroom"/> on the Floor scene's PlayArea wired to them, makes the
    /// band's rubber glossy, and gives the floor a shadow range that covers the room (the circuit sets its own at
    /// runtime). Idempotent. From the command line: <c>RubberbandRacing.EditorTools.FloorArtBuilder.Build()</c>.
    /// </summary>
    public static class FloorArtBuilder
    {
        const string Dir = "Assets/_Game/Art/Floor";
        const string FloorScene = "Assets/_Game/Scenes/Floor.unity";

        [MenuItem("Rubberband Racing/Build floor art")]
        static void Menu() => Debug.Log("[FloorArt] " + Build());

        public static string Build()
        {
            var room = MakeMaterial("Room", "RubberbandRacing/Room");
            var shadow = MakeMaterial("ContactShadow", "RubberbandRacing/ContactShadow");
            if (!room || !shadow) return "ERROR: shaders not found";
            shadow.renderQueue = 2990;
            EditorUtility.SetDirty(shadow);

            var band = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Materials/Band.mat");
            if (band) { band.SetFloat("_Smoothness", 0.72f); EditorUtility.SetDirty(band); }

            // Every quality level's URP asset gets the floor's shadow distance (M6l: one asset per preset).
            float shadowDistance = -1f;
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                var urp = QualitySettings.GetRenderPipelineAssetAt(i);
                if (!urp) continue;
                var so = new SerializedObject(urp);
                var prop = so.FindProperty("m_ShadowDistance");
                if (prop != null) { prop.floatValue = 14f; so.ApplyModifiedProperties(); shadowDistance = prop.floatValue; }
            }
            AssetDatabase.SaveAssets();

            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != FloorScene)
            {
                if (scene.isDirty) return "ERROR: the open scene has unsaved changes; save it first";
                scene = EditorSceneManager.OpenScene(FloorScene);
            }
            var area = Object.FindAnyObjectByType<PlayArea>();
            if (!area) return "ERROR: no PlayArea in the Floor scene";
            var bedroom = area.GetComponent<Bedroom>();
            if (!bedroom) bedroom = area.gameObject.AddComponent<Bedroom>();
            bedroom.room = room;
            bedroom.playmat = AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "/AlpinePlaymat.png");
            bedroom.contactShadow = shadow;
            EditorUtility.SetDirty(bedroom);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return "Floor art built: " + Dir + ", Bedroom on " + area.name + (shadowDistance > 0f ? ", shadow distance " + shadowDistance : "");
        }

        static Material MakeMaterial(string name, string shader)
        {
            var sh = Shader.Find(shader);
            if (!sh) return null;
            string path = Dir + "/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m)
            {
                m = new Material(sh) { name = name };
                AssetDatabase.CreateAsset(m, path);
            }
            else m.shader = sh;
            return m;
        }
    }
}
