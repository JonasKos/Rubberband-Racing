using NUnit.Framework;
using RubberbandRacing.Look;
using RubberbandRacing.CameraControl;
using RubberbandRacing.Race;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace RubberbandRacing.Tests
{
    public class CircuitOpticsTests
    {
        [Test]
        public void DiveClearsARidgeAndSettlesAtTheChasePoseBeforeHandoff()
        {
            var band = new Vector2[64];
            for (int i = 0; i < band.Length; i++)
            {
                float angle = i * Mathf.PI * 2f / band.Length;
                band[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * .04f;
            }
            var track = RaceTrack.Generate(band);
            var root = new GameObject("Dive test");
            try
            {
                var camera = root.AddComponent<Camera>();
                camera.enabled = false;
                camera.transform.SetPositionAndRotation(new Vector3(0f, .28f, -.1f), Quaternion.Euler(70f, 0f, 0f));
                var dive = root.AddComponent<ScaleSwapTransition>();
                dive.duration = 6f;
                var chase = new ScaleSwapTransition.Pose
                {
                    position = new Vector3(500f, 2.5f, -6.15f), look = new Vector3(500f, .58f, 5.5f)
                };
                float terrain = 30f;
                dive.SetGround((x, z) => terrain);
                dive.Begin(camera, track, null, Color.white, 0f, false, () => chase, null, null);
                dive.Step(dive.swapTime);
                Assert.IsTrue(dive.Swapped);
                Assert.Less(Vector3.Angle(chase.look - camera.transform.position, camera.transform.forward), 1f,
                    "The ribbon should still be centred on the grid when the road takes over.");
                dive.Step(5.4f);
                Assert.That(camera.transform.position.y, Is.InRange(32.29f, 34f));
                terrain = 0f;
                dive.Step(5.98f);
                var before = camera.transform.position;
                dive.Step(6f);
                Assert.Less(Vector3.Distance(before, camera.transform.position), .05f);
                Assert.Less(Vector3.Distance(chase.position, camera.transform.position), .001f);
                Assert.Less(Vector3.Angle(chase.look - chase.position, camera.transform.forward), .05f);
                Assert.IsTrue(dive.Done);
            }
            finally
            {
                foreach (var f in root.GetComponentsInChildren<MeshFilter>(true))
                    if (f.sharedMesh) Object.DestroyImmediate(f.sharedMesh);
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void PresetsScaleTheLightBufferAndKeepLowFreeOfExtraPasses()
        {
            int previous = -1;
            foreach (var preset in GraphicsQuality.Presets)
            {
                Assert.That(preset.sunlightDownsample, Is.Positive, preset.name);
                int work = (1920 / preset.sunlightDownsample) * (1080 / preset.sunlightDownsample) * preset.sunlightSamples;
                Assert.That(work, Is.GreaterThan(previous), preset.name);
                previous = work;
                Assert.AreEqual(preset.name == "High" || preset.name == "Ultra", preset.roadReflections, preset.name);
            }
            Assert.Zero(GraphicsQuality.Presets[0].sunlightSamples);
        }

        [Test]
        public void DlssFallsBackForUnsupportedHardwareAndInvalidPreferences()
        {
            foreach (GraphicsOptions.DlssMode mode in System.Enum.GetValues(typeof(GraphicsOptions.DlssMode)))
            {
                Assert.AreEqual(mode, GraphicsOptions.ResolveDlss((int)mode, true));
                Assert.AreEqual(GraphicsOptions.DlssMode.Off, GraphicsOptions.ResolveDlss((int)mode, false));
            }
            Assert.AreEqual(GraphicsOptions.DlssMode.Off, GraphicsOptions.ResolveDlss(-1, true));
            Assert.AreEqual(GraphicsOptions.DlssMode.Off, GraphicsOptions.ResolveDlss(int.MaxValue, true));
        }

        [Test]
        public void RayTracingKeepsExistingRoadSettingAndRejectsUnsupportedModes()
        {
            Assert.AreEqual(GraphicsOptions.RayMode.Off, GraphicsOptions.ResolveRays(0, true));
            Assert.AreEqual(GraphicsOptions.RayMode.RoadReflections, GraphicsOptions.ResolveRays(1, true));
            Assert.AreEqual(GraphicsOptions.RayMode.Full, GraphicsOptions.ResolveRays(2, true));
            foreach (int value in new[] { -1, 3, int.MaxValue })
                Assert.AreEqual(GraphicsOptions.RayMode.Off, GraphicsOptions.ResolveRays(value, true));
            foreach (int value in new[] { 1, 2 })
                Assert.AreEqual(GraphicsOptions.RayMode.Off, GraphicsOptions.ResolveRays(value, false));
        }

        [TestCase("Car/CarPaint", "Car ray reflections")]
        [TestCase("Sky/CircuitAtmosphere", "Trace circuit lighting")]
        [TestCase("Sky/CircuitAtmosphere", "Filter circuit lighting")]
        public void FullLightingPassesCompileOnRayTracingHardware(string path, string pass)
        {
            if (!GraphicsOptions.RayTracingSupported) Assert.Ignore("Requires DirectX 12 inline ray tracing.");
            var shader = AssetDatabase.LoadAssetAtPath<Shader>($"Assets/_Game/Art/{path}.shader");
            Assert.IsTrue(shader, path);
            var material = new Material(shader);
            try
            {
                int index = material.FindPass(pass);
                Assert.GreaterOrEqual(index, 0, pass);
                ShaderUtil.CompilePass(material, index, true);
                Assert.IsFalse(ShaderUtil.ShaderHasError(shader), pass);
            }
            finally { Object.DestroyImmediate(material); }
        }

        [Test]
        public void PresetsReferenceOneActiveOpticsFeatureAndTheRoadHasItsCoatPass()
        {
            var sky = AssetDatabase.LoadAssetAtPath<Shader>("Assets/_Game/Art/Sky/CircuitAtmosphere.shader");
            var road = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Materials/Road.mat");
            Assert.IsTrue(sky && road);
            Assert.GreaterOrEqual(road.FindPass("Road clear coat"), 0);
            if (GraphicsOptions.RayTracingSupported)
                Assert.GreaterOrEqual(road.FindPass("Ray traced road clear coat"), 0);
            foreach (var preset in GraphicsQuality.Presets)
            {
                var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(
                    $"Assets/Settings/Quality_{preset.name}_RPAsset.asset");
                Assert.AreEqual(preset.renderScale, pipeline.renderScale, preset.name);
                Assert.AreEqual(preset.renderScale < 1 ? UpscalingFilterSelection.FSR : UpscalingFilterSelection.Auto,
                    pipeline.upscalingFilter, preset.name);
#if ENABLE_UPSCALER_FRAMEWORK && ENABLE_NVIDIA
                Assert.AreEqual(DLSSIUpscaler.UPSCALER_NAME, pipeline.upscalerName, preset.name);
                Assert.IsInstanceOf<DLSSOptions>(pipeline.GetIUpscalerOptions(pipeline.upscalerName), preset.name);
#endif
                Assert.AreEqual(1, pipeline.rendererDataList.Length);
                var features = pipeline.rendererDataList[0].rendererFeatures;
                int count = 0;
                foreach (var feature in features)
                {
                    if (!(feature is CircuitOptics)) continue;
                    var data = new SerializedObject(feature);
                    Assert.IsTrue(feature.isActive, preset.name);
                    Assert.AreEqual(sky, data.FindProperty("atmosphere").objectReferenceValue, preset.name);
                    count++;
                }
                Assert.AreEqual(1, count, preset.name);
            }
        }
    }
}
