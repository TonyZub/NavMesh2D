// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d (MediaProduction)
// Purpose: Isolated EditMode tests for CaptureFrameClock, ShowcaseBindings, DTOs, and package isolation.

using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using PlatformNavigation2D.MediaProduction.Runtime;
using PlatformNavigation2D.Unity.World;

namespace PlatformNavigation2D.MediaProduction.Tests
{
    /// <summary>
    /// Unit tests validating the dev-only MediaProduction capture orchestration and UPM package isolation.
    /// </summary>
    [TestFixture]
    public sealed class MediaProductionCaptureTests
    {
        private readonly List<GameObject> _createdObjects = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _createdObjects.Count - 1; i >= 0; i--)
            {
                if (_createdObjects[i] != null)
                {
                    Object.DestroyImmediate(_createdObjects[i]);
                }
            }

            _createdObjects.Clear();
        }

        [Test]
        public void CaptureFrameClock_SeparatesWarmupFromZeroBasedCaptureFrames()
        {
            CaptureFrameClock clock = new CaptureFrameClock(warmupFrames: 3, targetFrames: 4, fps: 60f);

            Assert.That(clock.CaptureFrame, Is.EqualTo(-1));
            Assert.That(clock.IsCapturing, Is.False);
            Assert.That(clock.IsCompleted, Is.False);

            // Warmup ticks 1..3 remain outside the capture window.
            for (int i = 0; i < 3; i++)
            {
                bool active = clock.AdvanceFrame(out int frame, out float simTime);
                Assert.That(active, Is.False, "Warmup tick " + i + " must not be inside capture window.");
                Assert.That(frame, Is.EqualTo(-1));
                Assert.That(simTime, Is.EqualTo(0f));
            }

            // Capture ticks produce exact 0..3 indices.
            for (int expected = 0; expected < 4; expected++)
            {
                bool active = clock.AdvanceFrame(out int frame, out float simTime);
                Assert.That(active, Is.True);
                Assert.That(frame, Is.EqualTo(expected));
                Assert.That(simTime, Is.EqualTo(expected / 60f).Within(1e-5f));
            }

            Assert.That(clock.IsCompleted, Is.True);
        }

        [Test]
        public void ShowcaseBindings_ValidateForConfig_ReportsMissingCoreAndActionBindings()
        {
            GameObject host = new GameObject("TestBindingsHost");
            _createdObjects.Add(host);
            ShowcaseBindings bindings = host.AddComponent<ShowcaseBindings>();

            CaptureDemoConfigDto config = new CaptureDemoConfigDto
            {
                id = "test-demo",
                actions = new[]
                {
                    new CaptureActionDto
                    {
                        atFrame = 0, type = "setDestination", actor = "crawler", target = "missing"
                    },
                    new CaptureActionDto { atFrame = 10, type = "setObstacleBlocking", target = "door-lower-gate" }
                }
            };

            List<string> errors = new List<string>();
            bool valid = bindings.ValidateForConfig(config, errors);

            Assert.That(valid, Is.False);
            Assert.That(errors, Has.Some.Contains("MainCamera"));
            Assert.That(errors, Has.Some.Contains("NavigationWorld2D"));
            Assert.That(errors, Has.Some.Contains("crawler"));
            Assert.That(errors, Has.Some.Contains("door-lower-gate"));
        }

        [Test]
        public void ShowcaseEventProbe_EvaluatesRequiredExpectationsStrictlyWithinCaptureWindow()
        {
            ShowcaseEventProbe probe = new ShowcaseEventProbe();
            probe.SetFrame(captureFrame: -1, simulationTime: 0f, isCapturing: false);
            probe.RecordEvent("wall-contact", "crawler", Vector2.zero, Vector2.left, "Wall", "warmup");
            Assert.That(probe.Events.Count, Is.EqualTo(0), "Warmup events must be ignored.");

            probe.SetFrame(captureFrame: 42, simulationTime: 0.7f, isCapturing: true);
            probe.RecordEvent("wall-contact", "crawler", new Vector2(1f, 2f), Vector2.left, "Wall", "angle=90.0");

            CaptureExpectationDto[] expectations = new[]
            {
                new CaptureExpectationDto
                {
                    id = "wall",
                    eventName = "wall-contact",
                    actor = "crawler",
                    afterFrame = 0,
                    beforeFrame = 100,
                    required = true
                },
                new CaptureExpectationDto
                {
                    id = "ceiling",
                    eventName = "ceiling-contact",
                    actor = "crawler",
                    afterFrame = 0,
                    beforeFrame = 100,
                    required = true
                }
            };

            CaptureExpectationResultDto[] results = probe.EvaluateExpectations(expectations, out bool allPassed);
            Assert.That(allPassed, Is.False);
            Assert.That(results.Length, Is.EqualTo(2));
            Assert.That(results[0].passed, Is.True);
            Assert.That(results[0].actualFrame, Is.EqualTo(42));
            Assert.That(results[1].passed, Is.False);
            Assert.That(results[1].actualFrame, Is.EqualTo(-1));
        }

        [Test]
        public void PackageManifest_RemainsIsolatedFromRecorderAndMediaProduction()
        {
            string packageJsonPath = Path.GetFullPath(
                Path.Combine(Application.dataPath, "..", "Packages", "com.platformnavigation2d", "package.json"));
            Assert.That(File.Exists(packageJsonPath), Is.True, "Consumer package.json must exist.");

            string json = File.ReadAllText(packageJsonPath);
            Assert.That(json, Does.Not.Contain("com.unity.recorder"));
            Assert.That(json, Does.Not.Contain("MediaProduction"));
        }

        [Test]
        public void CaptureEventsSidecarDto_SerializesExactSchemaVersionOneFields()
        {
            CaptureEventsSidecarDto sidecar = new CaptureEventsSidecarDto
            {
                runId = "launch-001",
                demoId = "crawler",
                sceneAsset = "Assets/Samples/PlatformNavigation2D/Scenes/InteractiveShowcase.unity",
                fps = 60f,
                warmupFrames = 15,
                recordedFrames = 570,
                events = new[]
                {
                    new CaptureEventEntryDto
                    {
                        seq = 1,
                        @event = "ceiling-contact",
                        captureFrame = 120,
                        simulationTime = 2.0f,
                        actor = "crawler",
                        normalY = -1f,
                        status = "Ceiling"
                    }
                }
            };

            string json = JsonUtility.ToJson(sidecar);
            Assert.That(json, Does.Contain("\"schemaVersion\":1"));
            Assert.That(json, Does.Contain("\"event\":\"ceiling-contact\""));
            Assert.That(json, Does.Contain("\"captureFrame\":120"));
        }
    }
}
