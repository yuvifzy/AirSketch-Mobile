using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.ARFoundation;

namespace AirSketch.Tests.EditMode
{
    [TestFixture]
    public class ARBackgroundRendererFeatureTests
    {
        [Test]
        public void EnsureARBackgroundRendererFeatures_IsIdempotentAcrossAllConfiguredRenderers()
        {
            Type configureType = Type.GetType(
                "AirSketch.Editor.ConfigureARProject, Assembly-CSharp-Editor");
            Assert.That(configureType, Is.Not.Null,
                "ConfigureARProject must exist in Assembly-CSharp-Editor.");

            MethodInfo ensureAll = configureType.GetMethod(
                "EnsureARBackgroundRendererFeatures",
                BindingFlags.Public | BindingFlags.Static);
            Assert.That(ensureAll, Is.Not.Null);

            ensureAll.Invoke(null, null);
            ensureAll.Invoke(null, null);

            var pipelines = new HashSet<UniversalRenderPipelineAsset>();
            if (GraphicsSettings.defaultRenderPipeline is UniversalRenderPipelineAsset defaultRp)
                pipelines.Add(defaultRp);
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset currentRp)
                pipelines.Add(currentRp);
            for (int i = 0; i < QualitySettings.count; i++)
            {
                if (QualitySettings.GetRenderPipelineAssetAt(i) is UniversalRenderPipelineAsset qualityRp)
                    pipelines.Add(qualityRp);
            }

            Assert.That(pipelines.Count, Is.GreaterThan(0));

            foreach (UniversalRenderPipelineAsset pipeline in pipelines)
            {
                foreach (ScriptableRendererData rendererData in pipeline.rendererDataList)
                {
                    if (rendererData == null)
                        continue;

                    int featureCount = CountARBackgroundFeatures(rendererData);
                    Assert.That(featureCount, Is.EqualTo(1),
                        $"Renderer '{rendererData.name}' in '{pipeline.name}' should have exactly one ARBackgroundRendererFeature.");
                }
            }
        }

        [Test]
        public void EnsureARBackgroundRendererFeature_AddsExactlyOneFeatureToNewRenderer()
        {
            Type configureType = Type.GetType(
                "AirSketch.Editor.ConfigureARProject, Assembly-CSharp-Editor");
            Assert.That(configureType, Is.Not.Null);

            MethodInfo ensureOne = configureType.GetMethod(
                "EnsureARBackgroundRendererFeature",
                BindingFlags.Public | BindingFlags.Static,
                null,
                new[] { typeof(ScriptableRendererData) },
                null);
            Assert.That(ensureOne, Is.Not.Null);

            var rendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
            try
            {
                ensureOne.Invoke(null, new object[] { rendererData });
                ensureOne.Invoke(null, new object[] { rendererData });

                Assert.That(CountARBackgroundFeatures(rendererData), Is.EqualTo(1));
            }
            finally
            {
                for (int i = rendererData.rendererFeatures.Count - 1; i >= 0; i--)
                {
                    if (rendererData.rendererFeatures[i] != null)
                        UnityEngine.Object.DestroyImmediate(rendererData.rendererFeatures[i]);
                }

                UnityEngine.Object.DestroyImmediate(rendererData);
            }
        }

        private static int CountARBackgroundFeatures(ScriptableRendererData rendererData)
        {
            int count = 0;
            for (int i = 0; i < rendererData.rendererFeatures.Count; i++)
            {
                if (rendererData.rendererFeatures[i] is ARBackgroundRendererFeature)
                    count++;
            }

            return count;
        }
    }
}
