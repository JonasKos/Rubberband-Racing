using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
#if ENABLE_UPSCALER_FRAMEWORK && ENABLE_NVIDIA
using UnityEngine.NVIDIA;
#endif

namespace RubberbandRacing.Look
{
    /// <summary>Opt-in GPU features, independent of the four quality presets.</summary>
    public static class GraphicsOptions
    {
        // Serialized in PlayerPrefs. Keep these values stable across releases.
        public enum DlssMode { Off = 0, Quality = 1, Balanced = 2, Performance = 3, UltraPerformance = 4, DLAA = 5 }
        public enum RayMode { Off = 0, RoadReflections = 1, Full = 2 }

        const string RayKey = "gfx.rayReflections";
        const string DlssKey = "gfx.dlss";

        public static bool RayTracingSupported => SystemInfo.graphicsDeviceType == GraphicsDeviceType.Direct3D12
            && SystemInfo.supportsInlineRayTracing;
        public static RayMode RayTracing { get; private set; }
        public static bool DlssSupported { get; private set; }
        public static DlssMode Dlss { get; private set; }

        public static DlssMode ResolveDlss(int value, bool supported) =>
            supported && value > 0 && value <= (int)DlssMode.DLAA ? (DlssMode)value : DlssMode.Off;

        public static RayMode ResolveRays(int value, bool supported) =>
            supported && value > 0 && value <= (int)RayMode.Full ? (RayMode)value : RayMode.Off;

        internal static void Load()
        {
#if ENABLE_UPSCALER_FRAMEWORK && ENABLE_NVIDIA
            DlssSupported = HasDlss();
            RenderPipelineManager.beginCameraRendering -= BeginCamera;
            RenderPipelineManager.endCameraRendering -= EndCamera;
            if (DlssSupported)
            {
                RenderPipelineManager.beginCameraRendering += BeginCamera;
                RenderPipelineManager.endCameraRendering += EndCamera;
            }
#endif
            ApplyForSession((RayMode)PlayerPrefs.GetInt(RayKey), (DlssMode)PlayerPrefs.GetInt(DlssKey));
        }

        // The player graphics check can select the same modes without changing saved preferences.
        internal static void ApplyForSession(RayMode rays, DlssMode dlss)
        {
            RayTracing = ResolveRays((int)rays, RayTracingSupported);
            Dlss = ResolveDlss((int)dlss, DlssSupported);
        }

        public static void SetRayTracing(RayMode mode)
        {
            RayTracing = ResolveRays((int)mode, RayTracingSupported);
            PlayerPrefs.SetInt(RayKey, (int)RayTracing);
        }

        public static void SetDlss(DlssMode mode)
        {
            Dlss = ResolveDlss((int)mode, DlssSupported);
            PlayerPrefs.SetInt(DlssKey, (int)Dlss);
        }

#if ENABLE_UPSCALER_FRAMEWORK && ENABLE_NVIDIA
        static bool HasDlss()
        {
            if (SystemInfo.graphicsDeviceVendorID != 0x10de || !NVUnityPlugin.IsLoaded()) return false;
            var device = GraphicsDevice.device ?? GraphicsDevice.CreateGraphicsDevice();
            var asset = UniversalRenderPipeline.asset;
            return device != null && device.IsFeatureAvailable(GraphicsDeviceFeature.DLSS)
                && asset && asset.upscalerName == DLSSIUpscaler.UPSCALER_NAME
                && asset.GetIUpscalerOptions(asset.upscalerName) is DLSSOptions;
        }

        static DLSSQuality Quality(DlssMode mode) => mode switch
        {
            DlssMode.Balanced => DLSSQuality.Balanced,
            DlssMode.Performance => DLSSQuality.MaximumPerformance,
            DlssMode.UltraPerformance => DLSSQuality.UltraPerformance,
            DlssMode.DLAA => DLSSQuality.DLAA,
            _ => DLSSQuality.MaximumQuality,
        };

        // URP 17.4 shares a single temporal history across cameras. Scope the override to
        // the game view so probes, sky renders and editor cameras never enter that history.
        static Camera _camera;
        static UniversalRenderPipelineAsset _asset;
        static UpscalingFilterSelection _filter;
        static DLSSOptions _options;
        static DLSSQuality _quality;
        static bool _fixedResolution;

        static void BeginCamera(ScriptableRenderContext context, Camera camera)
        {
            if (Dlss == DlssMode.Off || !Application.isPlaying || camera.cameraType != CameraType.Game ||
                (camera.targetTexture && !camera.CompareTag("MainCamera")) ||
                !camera.TryGetComponent<UniversalAdditionalCameraData>(out var data) ||
                !data.renderPostProcessing || data.renderType != CameraRenderType.Base) return;
            var asset = UniversalRenderPipeline.asset;
            if (!asset || asset.upscalerName != DLSSIUpscaler.UPSCALER_NAME ||
                !(asset.GetIUpscalerOptions(asset.upscalerName) is DLSSOptions options)) return;

            _camera = camera;
            _asset = asset;
            _filter = asset.upscalingFilter;
            _options = options;
            _quality = options.DLSSQualityMode;
            _fixedResolution = options.FixedResolutionMode;
            options.DLSSQualityMode = Quality(Dlss);
            options.FixedResolutionMode = true; // Ask the driver for its recommended input size.
            asset.upscalingFilter = UpscalingFilterSelection.IUpscaler;
        }

        static void EndCamera(ScriptableRenderContext context, Camera camera)
        {
            if (camera != _camera) return;
            _asset.upscalingFilter = _filter;
            _options.DLSSQualityMode = _quality;
            _options.FixedResolutionMode = _fixedResolution;
            _camera = null;
        }
#endif
    }
}
