using NUnit.Framework;
using RubberbandRacing.Look;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace RubberbandRacing.Tests
{
    public class CircuitOpticsTests
    {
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
        public void PresetsReferenceOneActiveOpticsFeatureAndTheRoadHasItsCoatPass()
        {
            var sky = AssetDatabase.LoadAssetAtPath<Shader>("Assets/_Game/Art/Sky/CircuitAtmosphere.shader");
            var road = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Materials/Road.mat");
            Assert.IsTrue(sky && road);
            Assert.GreaterOrEqual(road.FindPass("Road clear coat"), 0);
            foreach (var preset in GraphicsQuality.Presets)
            {
                if (preset.sunlightSamples == 0) continue;
                var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(
                    $"Assets/Settings/Quality_{preset.name}_RPAsset.asset");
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
