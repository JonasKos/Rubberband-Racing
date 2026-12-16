using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace RubberbandRacing.Look
{
    /// <summary>
    /// The graphics presets (plan M6l): Low, Medium, High (the default) and Ultra, one per Unity quality level, in
    /// that order. This table is the single source of truth: the editor's preset builder (<i>Rubberband Racing ▸ Build
    /// quality presets</i>) makes each level's URP asset and quality settings from it, and the runtime reads the rest
    /// (circuit shadows, anti-aliasing, motion blur, foliage, the floor's depth of field) through <see cref="Current"/>.
    /// </summary>
    public static class GraphicsQuality
    {
        /// <summary>
        /// SSAO: none; after the opaques (no depth prepass: the whole scene isn't drawn twice, a little less exact);
        /// or full (a depth prepass, so the AO shades only ambient light).
        /// </summary>
        public enum AmbientOcclusion { Off, AfterOpaque, Full }

        public class Preset
        {
            public string name;

            // ── Built into the level's URP asset and quality settings (editor) ──
            /// <summary>Render scale; below 1 the image is upscaled with FSR.</summary>
            public float renderScale = 1f;
            public int shadowmapResolution = 2048;
            public bool softShadows = true;
            /// <summary>URP's soft shadow quality: 1 low, 2 medium, 3 high.</summary>
            public int softShadowQuality = 3;
            public AmbientOcclusion ambientOcclusion = AmbientOcclusion.AfterOpaque;
            public float lodBias = 2f;
            /// <summary>0 off, 1 per texture, 2 forced on.</summary>
            public int anisotropic = 2;

            // ── Read at runtime ──
            /// <summary>The circuit's sun shadow range (m) and cascade count.</summary>
            public float shadowDistance = 600f;
            public int shadowCascades = 4;
            public AntialiasingMode antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            public AntialiasingQuality antialiasingQuality = AntialiasingQuality.High;
            public bool motionBlur = true;
            /// <summary>Share of the park's trees and bushes drawn (0..1), and how far (m) they are drawn.</summary>
            public float foliageDensity = 1f;
            public float foliageDistance = 9000f;
            /// <summary>Within this distance (m) trees use their detailed mesh.</summary>
            public float foliageNearLod = 290f; // M6m round 7: was 520, the woods now reach the circuit
            /// <summary>Trees cast shadows within this distance (m; further out their shadows don't read from the chase cam).</summary>
            public float foliageShadowDistance = 220f; // was 300
            public bool floorDepthOfField = true;
            public int reflectionResolution = 128;
            // Zero samples skips sunlight and lens effects. Ray-traced reflections are a separate override.
            public int sunlightSamples = 24;
            public int sunlightDownsample = 3;
            public bool roadReflections = true;
            /// <summary>Range in metres of instanced grass, flowers and loose gravel.</summary>
            public float vergeDistance = 52f;
        }

        public static readonly Preset[] Presets =
        {
            new Preset
            {
                name = "Low", renderScale = 0.77f, shadowmapResolution = 1024, softShadows = false, softShadowQuality = 1,
                ambientOcclusion = AmbientOcclusion.Off, lodBias = 1f, anisotropic = 1,
                shadowDistance = 250f, shadowCascades = 2, antialiasing = AntialiasingMode.FastApproximateAntialiasing,
                antialiasingQuality = AntialiasingQuality.Low, motionBlur = false,
                sunlightSamples = 0, roadReflections = false,
                vergeDistance = 0f,
                foliageDensity = 0.45f, foliageDistance = 2200f, foliageNearLod = 200f, foliageShadowDistance = 90f, floorDepthOfField = false, reflectionResolution = 64,
            },
            new Preset
            {
                name = "Medium", shadowmapResolution = 2048, softShadowQuality = 1, ambientOcclusion = AmbientOcclusion.Off, lodBias = 1.5f, anisotropic = 2,
                shadowDistance = 400f, shadowCascades = 3, antialiasingQuality = AntialiasingQuality.Medium,
                sunlightSamples = 14, sunlightDownsample = 4, roadReflections = false,
                vergeDistance = 31f,
                foliageDensity = 0.7f, foliageDistance = 3800f, foliageNearLod = 270f, foliageShadowDistance = 150f,
            },
            new Preset { name = "High", softShadowQuality = 2 },
            new Preset
            {
                name = "Ultra", shadowmapResolution = 4096, lodBias = 3f, ambientOcclusion = AmbientOcclusion.Full,
                sunlightSamples = 40, sunlightDownsample = 2,
                vergeDistance = 76f,
                shadowDistance = 900f, foliageNearLod = 600f, foliageShadowDistance = 400f, reflectionResolution = 256,
            },
        };

        /// <summary>The preset players start on.</summary>
        public const int DefaultLevel = 2;

        /// <summary>The preset of the active quality level (High if the levels don't match the table).</summary>
        public static Preset Current
        {
            get
            {
                int q = QualitySettings.GetQualityLevel();
                var names = QualitySettings.names;
                if (q >= 0 && q < names.Length)
                    foreach (var p in Presets) if (p.name == names[q]) return p;
                return Presets[DefaultLevel];
            }
        }

        /// <summary>Cascade ends (m) for a shadow range and cascade count: sharp near the car, out to the range.</summary>
        public static Vector3 CascadeEnds(float distance, int cascades) => cascades switch
        {
            2 => new Vector3(Mathf.Min(60f, distance * 0.3f), 0f, 0f),
            3 => new Vector3(Mathf.Min(30f, distance * 0.1f), Mathf.Min(140f, distance * 0.4f), 0f),
            _ => new Vector3(Mathf.Min(22f, distance * 0.05f), Mathf.Min(75f, distance * 0.15f), Mathf.Min(230f, distance * 0.42f)),
        };
    }
}
