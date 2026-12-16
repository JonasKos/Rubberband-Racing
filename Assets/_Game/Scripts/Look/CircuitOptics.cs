using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace RubberbandRacing.Look
{
    /// <summary>Road clear coat, light shafts and lens response, before particles and the HDR grade.</summary>
    [DisallowMultipleRendererFeature]
    public sealed class CircuitOptics : ScriptableRendererFeature
    {
        [SerializeField] Shader atmosphere;
        Material _material;
        OpticsPass _pass;
        RayLightingPass _lighting;

        public override void Create()
        {
            CoreUtils.Destroy(_material);
            _material = atmosphere ? CoreUtils.CreateEngineMaterial(atmosphere) : null;
            _lighting = new RayLightingPass(_material);
            _pass = new OpticsPass { renderPassEvent = RenderPassEvent.BeforeRenderingTransparents };
            _pass.ConfigureInput(ScriptableRenderPassInput.Depth | ScriptableRenderPassInput.Color);
        }

        protected override void Dispose(bool disposing) => CoreUtils.Destroy(_material);

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            var look = CircuitLook.Instance;
            if (!_material || !look || !look.Active || look.Haze <= 0f || look.Preset == null) return;

            // Exclude the reflection probe, sky cubemap, scene tools and UI.
            ref var camera = ref renderingData.cameraData;
            if (camera.cameraType != CameraType.Game || camera.renderType != CameraRenderType.Base ||
                !camera.postProcessEnabled || camera.camera.orthographic || camera.camera.cullingMask == 0) return;

            var mode = look.Rays.Prepare(camera.camera, look.Preset.foliageDensity)
                ? GraphicsOptions.RayTracing : GraphicsOptions.RayMode.Off;
            if (mode == GraphicsOptions.RayMode.Off && look.Preset.sunlightSamples == 0) return;
            if (mode == GraphicsOptions.RayMode.Full) renderer.EnqueuePass(_lighting);
            _pass.Setup(_material, look, mode);
            renderer.EnqueuePass(_pass);
        }

        sealed class OpticsPass : ScriptableRenderPass
        {
            static readonly ShaderTagId Coat = new ShaderTagId("CircuitReflection");
            static readonly ShaderTagId RayCoat = new ShaderTagId("CircuitRayReflection");
            static readonly ShaderTagId CarCoat = new ShaderTagId("CircuitCarReflection");
            static readonly int Sunlight = Shader.PropertyToID("_Sunlight");
            static readonly int Optics = Shader.PropertyToID("_Optics");
            static readonly int Clouds = Shader.PropertyToID("_CloudField");
            readonly MaterialPropertyBlock _properties = new MaterialPropertyBlock();
            GraphicsQuality.Preset _preset;
            Material _atmosphere;
            float _fade;
            Vector3 _clouds;
            GraphicsOptions.RayMode _mode;

            public void Setup(Material material, CircuitLook look, GraphicsOptions.RayMode mode)
            {
                _mode = mode;
                _atmosphere = material;
                _preset = look.Preset;
                _fade = look.Haze;
                _clouds = look.CloudField;
            }

            sealed class RoadData
            {
                public RendererListHandle list;
            }

            sealed class SkyData
            {
                public Material material;
                public MaterialPropertyBlock properties;
                public Vector4 settings;
                public Vector3 clouds;
                public TextureHandle light;
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var res = frame.Get<UniversalResourceData>();
                if (!res.cameraDepthTexture.IsValid() || !res.cameraOpaqueTexture.IsValid()) return;

                // Draw only the visible coats. The car material masks its own finish.
                bool trace = _mode != GraphicsOptions.RayMode.Off;
                if (trace || _preset.roadReflections)
                {
                    var scene = frame.Get<UniversalRenderingData>();
                    var camera = frame.Get<UniversalCameraData>();
                    var drawing = RenderingUtils.CreateDrawingSettings(trace ? RayCoat : Coat, scene, camera,
                        frame.Get<UniversalLightData>(), camera.defaultOpaqueSortFlags);
                    if (_mode == GraphicsOptions.RayMode.Full) drawing.SetShaderPassName(1, CarCoat);
                    var list = new RendererListParams(scene.cullResults, drawing, new FilteringSettings(RenderQueueRange.opaque));
                    using var road = graph.AddRasterRenderPass<RoadData>(
                        trace ? "Circuit • ray-traced reflections" : "Circuit • road reflections", out var data);
                    data.list = graph.CreateRendererList(list);
                    road.UseRendererList(data.list);
                    road.UseTexture(res.cameraDepthTexture);
                    road.UseTexture(res.cameraOpaqueTexture);
                    road.SetRenderAttachmentDepth(res.activeDepthTexture, AccessFlags.Read);
                    road.SetRenderAttachment(res.activeColorTexture, 0, AccessFlags.ReadWrite);
                    road.SetRenderFunc(static (RoadData d, RasterGraphContext ctx) => ctx.cmd.DrawRendererList(d.list));
                }

                if (_preset.sunlightSamples == 0) return;
                var desc = res.activeColorTexture.GetDescriptor(graph);
                desc.name = "Circuit • sunlight and depth";
                desc.width = Mathf.Max(1, desc.width / _preset.sunlightDownsample);
                desc.height = Mathf.Max(1, desc.height / _preset.sunlightDownsample);
                desc.msaaSamples = MSAASamples.None;
                desc.clearBuffer = false;
                desc.format = GraphicsFormat.R16G16B16A16_SFloat;
                var light = graph.CreateTexture(desc);
                var settings = new Vector4(desc.width, desc.height, _preset.sunlightSamples, _fade);
                using (var march = graph.AddRasterRenderPass<SkyData>("Circuit • integrate sunlight", out var data))
                {
                    data.material = _atmosphere;
                    data.properties = _properties;
                    data.settings = settings;
                    data.clouds = _clouds;
                    march.UseTexture(res.cameraDepthTexture);
                    if (res.mainShadowsTexture.IsValid()) march.UseTexture(res.mainShadowsTexture);
                    march.SetRenderAttachment(light, 0, AccessFlags.WriteAll);
                    march.SetRenderFunc(static (SkyData d, RasterGraphContext ctx) =>
                    {
                        d.properties.Clear();
                        d.properties.SetVector(Optics, d.settings);
                        d.properties.SetVector(Clouds, d.clouds);
                        ctx.cmd.DrawProcedural(Matrix4x4.identity, d.material, 0, MeshTopology.Triangles, 3, 1, d.properties);
                    });
                }
                // Blend directly into HDR. The only intermediate is the small light buffer.
                using (var resolve = graph.AddRasterRenderPass<SkyData>("Circuit • light shafts and lens", out var data))
                {
                    data.material = _atmosphere;
                    data.properties = _properties;
                    data.settings = settings;
                    data.light = light;
                    resolve.UseTexture(light);
                    resolve.UseTexture(res.cameraOpaqueTexture);
                    resolve.UseTexture(res.cameraDepthTexture);
                    resolve.SetRenderAttachment(res.activeColorTexture, 0, AccessFlags.ReadWrite);
                    resolve.SetRenderFunc(static (SkyData d, RasterGraphContext ctx) =>
                    {
                        d.properties.Clear();
                        d.properties.SetVector(Optics, d.settings);
                        d.properties.SetTexture(Sunlight, d.light);
                        ctx.cmd.DrawProcedural(Matrix4x4.identity, d.material, 1, MeshTopology.Triangles, 3, 1, d.properties);
                    });
                }
            }
        }
    }
}
