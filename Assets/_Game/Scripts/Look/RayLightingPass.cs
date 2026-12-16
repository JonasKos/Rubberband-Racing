using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace RubberbandRacing.Look
{
    /// <summary>Trace once per visible pixel, then filter irradiance and sun visibility
    /// before the opaque materials evaluate their BRDF. No history to smear in a camera cut.</summary>
    internal sealed class RayLightingPass : ScriptableRenderPass
    {
        static readonly int Lighting = Shader.PropertyToID("_RbrRayLighting");
        static readonly int Enabled = Shader.PropertyToID("_RbrLightingEnabled");
        static readonly int Source = Shader.PropertyToID("_RbrNoisyLighting");
        static readonly int Stride = Shader.PropertyToID("_RbrFilterStride");
        readonly Material _material;
        readonly MaterialPropertyBlock _block = new MaterialPropertyBlock();
        readonly int _trace, _filter;

        public RayLightingPass(Material material)
        {
            _material = material;
            _trace = material ? material.FindPass("Trace circuit lighting") : -1;
            _filter = material ? material.FindPass("Filter circuit lighting") : -1;
            renderPassEvent = RenderPassEvent.BeforeRenderingOpaques;
            ConfigureInput(ScriptableRenderPassInput.Depth | ScriptableRenderPassInput.Normal);
        }

        sealed class PassData
        {
            public Material material;
            public MaterialPropertyBlock block;
            public TextureHandle source;
            public int shaderPass, stride;
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var resources = frame.Get<UniversalResourceData>();
            if (_trace < 0 || _filter < 0 || !resources.cameraDepthTexture.IsValid() ||
                !resources.cameraNormalsTexture.IsValid()) return;
            var desc = resources.activeColorTexture.GetDescriptor(graph);
            desc.msaaSamples = MSAASamples.None;
            desc.clearBuffer = false;
            desc.format = GraphicsFormat.R16G16B16A16_SFloat;
            TextureHandle source = default;
            for (int step = 0; step < 3; step++)
            {
                desc.name = step == 0 ? "Circuit • sun and bounce rays" :
                    step == 1 ? "Circuit • filter near samples" : "Circuit • resolve indirect light";
                var target = graph.CreateTexture(desc);
                using var pass = graph.AddRasterRenderPass<PassData>(desc.name, out var data);
                data.material = _material;
                data.block = _block;
                data.shaderPass = step == 0 ? _trace : _filter;
                data.stride = step;
                data.source = source;
                if (step > 0) pass.UseTexture(source);
                pass.UseTexture(resources.cameraDepthTexture);
                pass.UseTexture(resources.cameraNormalsTexture);
                pass.SetRenderAttachment(target, 0, AccessFlags.WriteAll);
                if (step == 2)
                {
                    pass.AllowGlobalStateModification(true);
                    pass.SetGlobalTextureAfterPass(target, Lighting);
                }
                pass.SetRenderFunc(static (PassData d, RasterGraphContext ctx) =>
                {
                    d.block.Clear();
                    if (d.stride > 0)
                    {
                        d.block.SetTexture(Source, d.source);
                        d.block.SetFloat(Stride, d.stride);
                    }
                    ctx.cmd.DrawProcedural(Matrix4x4.identity, d.material, d.shaderPass, MeshTopology.Triangles, 3, 1, d.block);
                    if (d.stride == 2) ctx.cmd.SetGlobalFloat(Enabled, 1);
                });
                source = target;
            }
        }

        public override void OnCameraCleanup(CommandBuffer cmd) => cmd.SetGlobalFloat(Enabled, 0);
    }
}
