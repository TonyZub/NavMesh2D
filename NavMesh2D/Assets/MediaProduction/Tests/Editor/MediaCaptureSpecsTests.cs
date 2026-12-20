// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d (MediaProduction)
// Purpose: EditMode verification tests for offscreen Variant A GUIView.GrabPixels inspector captures.

using System;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using PlatformNavigation2D.MediaProduction.Editor;

namespace PlatformNavigation2D.MediaProduction.Tests.Editor
{
    /// <summary>
    /// Verifies that <see cref="EditorViewCaptureUtility.CaptureAllLaunch001Inspectors"/> produces
    /// all 5 non-empty, high-contrast PNGs offscreen via <c>GUIView.GrabPixels</c> without OS screen reads.
    /// </summary>
    [TestFixture]
    public sealed class MediaCaptureSpecsTests
    {
        private string _tempOutputDir;

        [SetUp]
        public void SetUp()
        {
            _tempOutputDir = Path.Combine(
                Path.GetTempPath(),
                "NavMesh2D_InspectorCaptureTest_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempOutputDir);
        }

        [TearDown]
        public void TearDown()
        {
            if (!string.IsNullOrEmpty(_tempOutputDir) && Directory.Exists(_tempOutputDir))
            {
                Directory.Delete(_tempOutputDir, recursive: true);
            }
        }

        [Test]
        public void CaptureAllLaunch001Inspectors_ProducesFiveValidNonUniformPngsOffscreen()
        {
            EditorViewCaptureUtility.CaptureSummary[] summaries =
                EditorViewCaptureUtility.CaptureAllLaunch001Inspectors(_tempOutputDir);

            Assert.That(summaries, Is.Not.Null);
            Assert.That(summaries.Length, Is.EqualTo(5));

            string[] expectedFiles =
            {
                "window-navigation2d.png",
                "inspector-surface.png",
                "inspector-agent-type.png",
                "inspector-agent.png",
                "inspector-link.png"
            };

            for (int i = 0; i < expectedFiles.Length; i++)
            {
                string filePath = Path.Combine(_tempOutputDir, expectedFiles[i]);
                Assert.That(File.Exists(filePath), Is.True, "Missing captured PNG: " + expectedFiles[i]);
                Assert.That(summaries[i].Width, Is.GreaterThanOrEqualTo(420), expectedFiles[i] + " width too small.");
                Assert.That(summaries[i].Height, Is.GreaterThanOrEqualTo(150), expectedFiles[i] + " height too small.");

                byte[] pngBytes = File.ReadAllBytes(filePath);
                Assert.That(pngBytes.Length, Is.GreaterThan(4096), expectedFiles[i] + " PNG payload too small.");

                Texture2D decoded = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                try
                {
                    Assert.That(decoded.LoadImage(pngBytes), Is.True, "Failed to decode PNG: " + expectedFiles[i]);
                    Assert.That(decoded.width, Is.EqualTo(summaries[i].Width));
                    Assert.That(decoded.height, Is.EqualTo(summaries[i].Height));

                    float variance = ComputeLumaVariance(decoded.GetPixels32());
                    Assert.That(
                        variance,
                        Is.GreaterThan(0.0005f),
                        expectedFiles[i] + " appears uniform/blank (luma variance=" + variance + ").");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(decoded);
                }
            }
        }

        private static float ComputeLumaVariance(Color32[] pixels)
        {
            if (pixels == null || pixels.Length == 0)
            {
                return 0f;
            }

            int step = Mathf.Max(1, pixels.Length / 4096);
            double sum = 0.0;
            double sumSq = 0.0;
            int count = 0;

            for (int i = 0; i < pixels.Length; i += step)
            {
                Color32 c = pixels[i];
                double luma = ((0.299 * c.r) + (0.587 * c.g) + (0.114 * c.b)) / 255.0;
                sum += luma;
                sumSq += luma * luma;
                count++;
            }

            if (count == 0)
            {
                return 0f;
            }

            double mean = sum / count;
            return (float)Math.Max(0.0, (sumSq / count) - (mean * mean));
        }
    }
}
