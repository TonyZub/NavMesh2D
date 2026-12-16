// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Validates all five Sprint 1 Golden Scenes and Collider2DSourceAdapter extraction in EditMode.

using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEditor.SceneManagement;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Unity.Adapters;
using PlatformNavigation2D.Unity.Components;

namespace PlatformNavigation2D.Tests.EditMode.Geometry
{
    /// <summary>
    /// Automated EditMode regression tests verifying the five Golden Scenes in
    /// <c>Assets/Scenes/Golden/</c> and end-to-end <see cref="Collider2DSourceAdapter"/> extraction.
    /// </summary>
    [TestFixture]
    public sealed class GoldenScenesValidationTests
    {
        private const string GoldenSceneFolder = "Assets/Scenes/Golden/";
        private const string Golden01Path = GoldenSceneFolder + "Golden_01_SlopeRamp.unity";
        private const string Golden02Path = GoldenSceneFolder + "Golden_02_ConcaveCave.unity";
        private const string Golden03Path = GoldenSceneFolder + "Golden_03_CeilingLoop.unity";
        private const string Golden04Path = GoldenSceneFolder + "Golden_04_NarrowPassage.unity";
        private const string Golden05Path = GoldenSceneFolder + "Golden_05_DisconnectedPlatforms.unity";
        private const float AngleMatchToleranceDegrees = 0.5f;

        private string _initialScenePath;
        private GameObject _temporaryRoot;

        [OneTimeSetUp]
        public void OneTimeSetUp()
        {
            _initialScenePath = EditorSceneManager.GetActiveScene().path;
        }

        [TearDown]
        public void TearDown()
        {
            if (_temporaryRoot != null)
            {
                Object.DestroyImmediate(_temporaryRoot);
                _temporaryRoot = null;
            }
        }

        [OneTimeTearDown]
        public void OneTimeTearDown()
        {
            if (!string.IsNullOrEmpty(_initialScenePath))
            {
                EditorSceneManager.OpenScene(_initialScenePath, OpenSceneMode.Single);
            }
        }

        [TestCase(Golden01Path)]
        [TestCase(Golden02Path)]
        [TestCase(Golden03Path)]
        [TestCase(Golden04Path)]
        [TestCase(Golden05Path)]
        public void GoldenScene_AllNavigationSurfaces_ExtractDeterministicValidSpansWithoutDiagnostics(
            string scenePath)
        {
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);

            NavigationSurface2D[] surfaces = Object.FindObjectsByType<NavigationSurface2D>(FindObjectsSortMode.None);
            Assert.That(surfaces.Length, Is.GreaterThanOrEqualTo(1), scenePath + ": expected at least one NavigationSurface2D.");

            var firstSpans = new List<DirectedSurfaceSpan>();
            var secondSpans = new List<DirectedSurfaceSpan>();
            var diagnostics = new List<GeometryDiagnostic>();

            for (int i = 0; i < surfaces.Length; i++)
            {
                NavigationSurface2D surface = surfaces[i];
                string context = scenePath + " / " + surface.name;

                int firstCount = surface.ExtractSpans(firstSpans, diagnostics);
                Assert.That(firstCount, Is.GreaterThan(0), context + ": surface must not be empty.");
                Assert.That(diagnostics.Count, Is.EqualTo(0), context + ": expected 0 diagnostics.");

                GeometryInvariantAssertions.AssertAllAdr002Invariants(
                    firstSpans,
                    surface.NormalizationOptions.MinEdgeLength,
                    context);
                GeometryInvariantAssertions.AssertClosedContourWindingAndHoleNormals(firstSpans, context);

                int secondCount = surface.ExtractSpans(secondSpans, diagnostics);
                Assert.That(secondCount, Is.EqualTo(firstCount), context);
                Assert.That(diagnostics.Count, Is.EqualTo(0), context);
                GeometryInvariantAssertions.AssertSpansEqual(firstSpans, secondSpans, positionTolerance: 0f, context: context);
            }
        }

        [Test]
        public void Golden01_SlopeRamp_Contains0_20_45_And90DegreeSurfaces()
        {
            List<DirectedSurfaceSpan> spans = ExtractPrimarySurfaceSpans(Golden01Path, out Vector2 gravity);

            Assert.That(HasSurfaceAngle(spans, gravity, 0f, AngleMatchToleranceDegrees), Is.True, "Missing 0 deg floor.");
            Assert.That(HasSurfaceAngle(spans, gravity, 20f, AngleMatchToleranceDegrees), Is.True, "Missing 20 deg slope.");
            Assert.That(HasSurfaceAngle(spans, gravity, 45f, AngleMatchToleranceDegrees), Is.True, "Missing 45 deg slope.");
            Assert.That(HasSurfaceAngle(spans, gravity, 90f, AngleMatchToleranceDegrees), Is.True, "Missing 90 deg wall.");
        }

        [Test]
        public void Golden02_ConcaveCave_ExtractsInteriorHoleWithNonInvertedFloorAndCeilingNormals()
        {
            List<DirectedSurfaceSpan> spans = ExtractPrimarySurfaceSpans(Golden02Path, out Vector2 gravity);

            int exteriorCount = 0;
            int holeCount = 0;
            bool hasHoleFloor = false;
            bool hasHoleCeiling = false;

            for (int i = 0; i < spans.Count; i++)
            {
                DirectedSurfaceSpan span = spans[i];
                bool isHole = (span.Flags & SurfaceSpanFlags.IsHoleBoundary) != 0;
                if (!isHole)
                {
                    exteriorCount++;
                    continue;
                }

                holeCount++;
                float angle = span.ComputeSurfaceAngleDegrees(gravity);
                if (angle <= 15f)
                {
                    hasHoleFloor = true;
                }

                if (angle >= 165f)
                {
                    hasHoleCeiling = true;
                }
            }

            Assert.That(exteriorCount, Is.GreaterThanOrEqualTo(3));
            Assert.That(holeCount, Is.GreaterThanOrEqualTo(3));
            Assert.That(hasHoleFloor, Is.True, "Cave hole must expose an upward-facing interior floor.");
            Assert.That(hasHoleCeiling, Is.True, "Cave hole must expose a downward-facing interior ceiling.");
        }

        [Test]
        public void Golden03_CeilingLoop_CoversFloorWallAndCeilingBands()
        {
            List<DirectedSurfaceSpan> spans = ExtractPrimarySurfaceSpans(Golden03Path, out Vector2 gravity);

            bool hasFloor = false;
            bool hasWall = false;
            bool hasCeiling = false;

            for (int i = 0; i < spans.Count; i++)
            {
                float angle = spans[i].ComputeSurfaceAngleDegrees(gravity);
                SurfaceBand band = SurfaceOrientationMath.ClassifySurfaceBand(angle);
                if (band == SurfaceBand.Floor)
                {
                    hasFloor = true;
                }
                else if (band == SurfaceBand.Wall)
                {
                    hasWall = true;
                }
                else if (band == SurfaceBand.Ceiling)
                {
                    hasCeiling = true;
                }
            }

            Assert.That(hasFloor, Is.True);
            Assert.That(hasWall, Is.True);
            Assert.That(hasCeiling, Is.True);
            Assert.That(HasSurfaceAngle(spans, gravity, 0f, AngleMatchToleranceDegrees), Is.True);
            Assert.That(HasSurfaceAngle(spans, gravity, 90f, AngleMatchToleranceDegrees), Is.True);
            Assert.That(HasSurfaceAngle(spans, gravity, 180f, AngleMatchToleranceDegrees), Is.True);
        }

        [Test]
        public void Golden04_NarrowPassage_ContainsMultipleOpposingSurfaceContours()
        {
            List<DirectedSurfaceSpan> spans = ExtractPrimarySurfaceSpans(Golden04Path, out Vector2 gravity);

            int contourCount = CountDistinctContours(spans);
            Assert.That(contourCount, Is.GreaterThanOrEqualTo(3));
            Assert.That(HasSurfaceAngle(spans, gravity, 0f, AngleMatchToleranceDegrees), Is.True);
            Assert.That(HasSurfaceAngle(spans, gravity, 90f, AngleMatchToleranceDegrees), Is.True);
            Assert.That(HasSurfaceAngle(spans, gravity, 180f, AngleMatchToleranceDegrees), Is.True);
        }

        [Test]
        public void Golden05_DisconnectedPlatforms_ExtractsMirroredAndRotatedIslandsWithOutwardNormals()
        {
            List<DirectedSurfaceSpan> spans = ExtractPrimarySurfaceSpans(Golden05Path, out Vector2 _);

            int contourCount = CountDistinctContours(spans);
            Assert.That(contourCount, Is.GreaterThanOrEqualTo(6));
            GeometryInvariantAssertions.AssertClosedContourWindingAndHoleNormals(spans, Golden05Path);
        }

        [Test]
        public void Collider2DSourceAdapter_MirroredPolygonWithHoleAndFilteredTrigger_MatchesCoreRules()
        {
            _temporaryRoot = new GameObject("AdapterVerificationRoot");
            _temporaryRoot.transform.localScale = new Vector3(-1f, 1f, 1f);

            var polygonHolder = new GameObject("MirroredCave");
            polygonHolder.transform.SetParent(_temporaryRoot.transform, false);
            PolygonCollider2D polygon = polygonHolder.AddComponent<PolygonCollider2D>();
            polygon.pathCount = 2;
            polygon.SetPath(0, new[]
            {
                new Vector2(-4f, -4f),
                new Vector2(4f, -4f),
                new Vector2(4f, 4f),
                new Vector2(-4f, 4f)
            });
            polygon.SetPath(1, new[]
            {
                new Vector2(-1.5f, -1.5f),
                new Vector2(1.5f, -1.5f),
                new Vector2(1.5f, 1.5f),
                new Vector2(-1.5f, 1.5f)
            });

            var triggerHolder = new GameObject("IgnoredTrigger");
            triggerHolder.transform.SetParent(_temporaryRoot.transform, false);
            BoxCollider2D triggerBox = triggerHolder.AddComponent<BoxCollider2D>();
            triggerBox.isTrigger = true;

            var disabledHolder = new GameObject("IgnoredDisabled");
            disabledHolder.transform.SetParent(_temporaryRoot.transform, false);
            BoxCollider2D disabledBox = disabledHolder.AddComponent<BoxCollider2D>();
            disabledBox.enabled = false;

            var adapter = new Collider2DSourceAdapter();
            var spans = new List<DirectedSurfaceSpan>();
            var diagnostics = new List<GeometryDiagnostic>();

            adapter.ExtractFromHierarchy(
                _temporaryRoot.transform,
                includeChildren: true,
                areaId: 3,
                GeometryExtractionFilter.Default,
                ContourNormalizationOptions.Default,
                spans,
                diagnostics);

            Assert.That(diagnostics.Count, Is.EqualTo(0));
            Assert.That(spans.Count, Is.EqualTo(8));
            GeometryInvariantAssertions.AssertAllAdr002Invariants(spans);
            GeometryInvariantAssertions.AssertClosedContourWindingAndHoleNormals(spans);

            for (int i = 0; i < spans.Count; i++)
            {
                Assert.That(spans[i].AreaId, Is.EqualTo(3));
            }
        }

        private static List<DirectedSurfaceSpan> ExtractPrimarySurfaceSpans(
            string scenePath,
            out Vector2 effectiveGravity)
        {
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);

            NavigationSurface2D[] surfaces = Object.FindObjectsByType<NavigationSurface2D>(FindObjectsSortMode.None);
            Assert.That(surfaces.Length, Is.GreaterThanOrEqualTo(1), scenePath);

            NavigationSurface2D primary = surfaces[0];
            effectiveGravity = primary.EffectiveGravityDirection;

            var spans = new List<DirectedSurfaceSpan>();
            var diagnostics = new List<GeometryDiagnostic>();
            primary.ExtractSpans(spans, diagnostics);

            Assert.That(diagnostics.Count, Is.EqualTo(0), scenePath);
            Assert.That(spans.Count, Is.GreaterThan(0), scenePath);
            GeometryInvariantAssertions.AssertAllAdr002Invariants(
                spans,
                primary.NormalizationOptions.MinEdgeLength,
                scenePath);
            GeometryInvariantAssertions.AssertClosedContourWindingAndHoleNormals(spans, scenePath);

            return spans;
        }

        private static bool HasSurfaceAngle(
            List<DirectedSurfaceSpan> spans,
            Vector2 gravityDirection,
            float targetDegrees,
            float toleranceDegrees)
        {
            for (int i = 0; i < spans.Count; i++)
            {
                float angle = spans[i].ComputeSurfaceAngleDegrees(gravityDirection);
                if (Mathf.Abs(angle - targetDegrees) <= toleranceDegrees)
                {
                    return true;
                }
            }

            return false;
        }

        private static int CountDistinctContours(List<DirectedSurfaceSpan> spans)
        {
            int maxContour = -1;
            for (int i = 0; i < spans.Count; i++)
            {
                if (spans[i].ContourIndex > maxContour)
                {
                    maxContour = spans[i].ContourIndex;
                }
            }

            return maxContour + 1;
        }
    }
}
