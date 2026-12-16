using System.Collections.Generic;
using RubberbandRacing.Look;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace RubberbandRacing.EditorTools
{
    /// <summary>
    /// Builds the graphics presets (plan M6l) from <see cref="GraphicsQuality.Presets"/>: one URP asset per preset
    /// (render scale and FSR, shadow map size, soft shadows, a renderer with full, after-opaque or no SSAO) and one quality level
    /// each (Low, Medium, High, Ultra; High the default), replacing the template's Mobile and PC levels. Run it again
    /// after changing the table. Menu: Rubberband Racing ▸ Build quality presets.
    /// </summary>
    public static class QualityPresetsBuilder
    {
        const string Folder = "Assets/Settings";
        const string AoRenderer = Folder + "/Renderer_AO.asset", FastAoRenderer = Folder + "/Renderer_AOFast.asset", NoAoRenderer = Folder + "/Renderer_NoAO.asset";

        static string AssetPath(string preset) => $"{Folder}/Quality_{preset}_RPAsset.asset";

        [MenuItem("Rubberband Racing/Build quality presets")]
        static void Menu() => Debug.Log("[QualityPresets] " + Build());

        public static string Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "ERROR: leave Play mode first";
            var log = new List<string>();

            // The template's PC assets become the High preset's (same GUIDs, so every reference stays).
            Rename(Folder + "/PC_RPAsset.asset", AssetPath("High"), log);
            Rename(Folder + "/PC_Renderer.asset", AoRenderer, log);
            var ao = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(AoRenderer);
            var high = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(AssetPath("High"));
            if (!ao || !high) return $"ERROR: missing {AoRenderer} or {AssetPath("High")}";

            // SSAO reconstructs normals from depth (M6l: its depth-normals source re-rendered the whole scene, ~0.6 ms GPU
            // and ~2 ms render thread at the grid). The fast renderer applies it after the opaques (no depth prepass).
            Copy(AoRenderer, FastAoRenderer, log);
            Copy(AoRenderer, NoAoRenderer, log);
            var fast = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(FastAoRenderer);
            var noAo = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(NoAoRenderer);
            SetSsao(ao, true, false);
            SetSsao(fast, true, true);
            SetSsao(noAo, false, false);

            var assets = new UniversalRenderPipelineAsset[GraphicsQuality.Presets.Length];
            for (int i = 0; i < assets.Length; i++)
            {
                var p = GraphicsQuality.Presets[i];
                string path = AssetPath(p.name);
                if (!AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path))
                {
                    AssetDatabase.CopyAsset(AssetPath("High"), path);
                    log.Add("made " + path);
                }
                var a = assets[i] = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path);
                var so = new SerializedObject(a);
                so.FindProperty("m_RenderScale").floatValue = p.renderScale;
                so.FindProperty("m_UpscalingFilter").intValue = (int)(p.renderScale < 0.999f ? UpscalingFilterSelection.FSR : UpscalingFilterSelection.Auto);
#if ENABLE_UPSCALER_FRAMEWORK && ENABLE_NVIDIA
                // URP chooses the IUpscaler by name before rendering any cameras. Keep the
                // normal filter selected until the player actually opts in on a supported GPU.
                so.FindProperty("m_IUpscalerName").stringValue = DLSSIUpscaler.UPSCALER_NAME;
                UpscalerOptions.ValidateSerializedUpscalerOptionReferencesWithinRPAsset(a, so.FindProperty("m_UpscalerOptions"));
#endif
                so.FindProperty("m_MainLightShadowmapResolution").intValue = p.shadowmapResolution;
                so.FindProperty("m_SoftShadowsSupported").boolValue = p.softShadows;
                so.FindProperty("m_SoftShadowQuality").intValue = p.softShadowQuality;
                var list = so.FindProperty("m_RendererDataList");
                list.arraySize = 1;
                list.GetArrayElementAtIndex(0).objectReferenceValue = p.ambientOcclusion switch
                {
                    GraphicsQuality.AmbientOcclusion.Full => ao,
                    GraphicsQuality.AmbientOcclusion.AfterOpaque => fast,
                    _ => noAo,
                };
                so.FindProperty("m_DefaultRendererIndex").intValue = 0;
                so.ApplyModifiedPropertiesWithoutUndo();
#if ENABLE_UPSCALER_FRAMEWORK && ENABLE_NVIDIA
                foreach (var option in a.iUpscalerOptions)
                {
                    if (!string.IsNullOrEmpty(option.name)) continue;
                    option.name = option.UpscalerName;
                    EditorUtility.SetDirty(option);
                }
#endif
                EditorUtility.SetDirty(a);
            }

            // Quality levels: one per preset, copied from the template's PC level.
            var qs = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset")[0];
            var q = new SerializedObject(qs);
            var levels = q.FindProperty("m_QualitySettings");
            int template = 0;
            for (int i = 0; i < levels.arraySize; i++)
            {
                string n = levels.GetArrayElementAtIndex(i).FindPropertyRelative("name").stringValue;
                if (n == "PC" || n == "High") { template = i; break; }
            }
            levels.MoveArrayElement(template, 0);
            levels.arraySize = 1;
            while (levels.arraySize < assets.Length) levels.InsertArrayElementAtIndex(0);
            for (int i = 0; i < assets.Length; i++)
            {
                var p = GraphicsQuality.Presets[i];
                var e = levels.GetArrayElementAtIndex(i);
                e.FindPropertyRelative("name").stringValue = p.name;
                e.FindPropertyRelative("customRenderPipeline").objectReferenceValue = assets[i];
                e.FindPropertyRelative("lodBias").floatValue = p.lodBias;
                e.FindPropertyRelative("anisotropicTextures").intValue = p.anisotropic;
                e.FindPropertyRelative("vSyncCount").intValue = 0;
                // The circuit's reflection probe (CircuitLook) is realtime, rendered on demand: off, every glossy surface
                // (car paint, rims, roofs) reflects an empty cubemap (M6m; the template had them off).
                e.FindPropertyRelative("realtimeReflectionProbes").boolValue = true;
            }
            q.FindProperty("m_CurrentQuality").intValue = GraphicsQuality.DefaultLevel;
            var defaults = q.FindProperty("m_PerPlatformDefaultQuality");
            for (int i = 0; i < defaults.arraySize; i++)
                defaults.GetArrayElementAtIndex(i).FindPropertyRelative("second").intValue = GraphicsQuality.DefaultLevel;
            q.ApplyModifiedPropertiesWithoutUndo();
            QualitySettings.SetQualityLevel(GraphicsQuality.DefaultLevel, true);
            GraphicsSettings.defaultRenderPipeline = assets[GraphicsQuality.DefaultLevel];

            // The template's mobile assets aren't used by anything any more.
            foreach (var old in new[] { Folder + "/Mobile_RPAsset.asset", Folder + "/Mobile_Renderer.asset" })
                if (AssetDatabase.DeleteAsset(old)) log.Add("deleted " + old);

            AssetDatabase.SaveAssets();
            log.Add("levels: " + string.Join(", ", QualitySettings.names) + $" (current {QualitySettings.names[QualitySettings.GetQualityLevel()]})");
            return string.Join("; ", log);
        }

        static void Copy(string from, string to, List<string> log)
        {
            if (AssetDatabase.LoadMainAssetAtPath(to)) return;
            AssetDatabase.CopyAsset(from, to);
            log.Add("made " + to);
        }

        static void SetSsao(UniversalRendererData renderer, bool on, bool afterOpaque)
        {
            foreach (var f in renderer.rendererFeatures)
            {
                if (!(f is ScreenSpaceAmbientOcclusion)) continue;
                f.SetActive(on);
                var fs = new SerializedObject(f);
                fs.FindProperty("m_Settings.Source").intValue = 0; // depth
                fs.FindProperty("m_Settings.NormalSamples").intValue = 1; // medium
                fs.FindProperty("m_Settings.AfterOpaque").boolValue = afterOpaque;
                fs.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(f);
            }
            EditorUtility.SetDirty(renderer);
        }

        static void Rename(string from, string to, List<string> log)
        {
            if (AssetDatabase.LoadMainAssetAtPath(to) || !AssetDatabase.LoadMainAssetAtPath(from)) return;
            string err = AssetDatabase.MoveAsset(from, to);
            log.Add(string.IsNullOrEmpty(err) ? $"renamed {from} → {to}" : $"rename failed: {err}");
        }
    }
}
