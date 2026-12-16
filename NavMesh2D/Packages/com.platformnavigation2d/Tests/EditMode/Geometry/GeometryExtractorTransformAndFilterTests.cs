// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Verifies GeometryExtractor2D transforms, mirroring, filtering, and extraction determinism.

using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using PlatformNavigation2D.Core.Geometry;

namespace PlatformNavigation2D.Tests.EditMode.Geometry
{
    /// <summary>
    /// Pure EditMode tests (without scenes or GameObjects) for <see cref="GeometryExtractor2D"/>
    /// covering ADR-001 transform projections, mirrored scale recovery, filters, and determinism.
    /// </summary>
    [TestFixture]
    public sealed class GeometryExtractorTransformAndFilterTests
    {
        private const float CoordinateTolerance = 1e-4f;
        private const float NormalTolerance = 1e-4f;

        private GeometryExtractor2D _extractor;
        private List<DirectedSurfaceSpan> _spans;
        private List<GeometryDiagnostic> _diagnostics;

        [SetUp]
        public void SetUp()
        {
            _extractor = new GeometryExtractor2D();
            _spans = new List<DirectedSurfaceSpan>();
            _diagnostics = new List<GeometryDiagnostic>();
        }

        [Test]
        public void Extract_BoxWithOffsetRotationAndNonUniformScale_TransformsCornersAndOutwardNormals()
        {
            Vector2 size = new Vector2(2f, 4f);
            Vector2 offset = new Vector2(1.5f, -0.5f);
            Matrix4x4 matrix = Matrix4x4.TRS(
                new Vector3(3f, -2f, 0f),
                Quaternion.Euler(0f, 0f, 30f),
                new Vector3(2f, 0.5f, 1f));

            RawBoxSource2D[] boxes =
            {
                new RawBoxSource2D(sourceId: 1, size: size, offset: offset, localToWorld: matrix)
            };

            _extractor.Extract(
                boxes,
                ReadOnlySpan<RawContourSource2D>.Empty,
                GeometryExtractionFilter.Default,
                ContourNormalizationOptions.Default,
                _spans,
                _diagnostics);

            Assert.That(_diagnostics.Count, Is.EqualTo(0));
            Assert.That(_spans.Count, Is.EqualTo(4));
            GeometryInvariantAssertions.AssertAllAdr002Invariants(_spans);
            GeometryInvariantAssertions.AssertClosedContourWindingAndHoleNormals(_spans);

            Vector2 expectedCenter = GeometryExtractor2D.TransformLocalPoint2D(Vector2.zero, offset, matrix);
            Vector2 computedCenter = ComputeMeanSpanStart(_spans);
            Assert.That(Vector2.Distance(computedCenter, expectedCenter), Is.LessThanOrEqualTo(CoordinateTolerance));

            // Every outward normal of a convex solid box must point away from the transformed center.
            for (int i = 0; i < _spans.Count; i++)
            {
                Vector2 fromCenter = _spans[i].Midpoint - expectedCenter;
                Assert.That(Vector2.Dot(_spans[i].OutwardNormal, fromCenter), Is.GreaterThan(0f));
            }
        }

        [TestCase(-1f, 1f)]
        [TestCase(1f, -1f)]
        [TestCase(-1f, -1f)]
        [TestCase(-2.5f, 1.25f)]
        [TestCase(0.75f, -3f)]
        public void Extract_MirroredBoxAndPolygonScale_RestoresOutwardNormals(float scaleX, float scaleY)
        {
            Matrix4x4 boxMatrix = Matrix4x4.TRS(
                new Vector3(-6f, 2f, 0f),
                Quaternion.Euler(0f, 0f, 15f),
                new Vector3(scaleX, scaleY, 1f));
            Matrix4x4 polyMatrix = Matrix4x4.TRS(
                new Vector3(6f, -1f, 0f),
                Quaternion.Euler(0f, 0f, -20f),
                new Vector3(scaleX, scaleY, 1f));

            Vector2[] localTriangle =
            {
                new Vector2(-2f, -1f),
                new Vector2(2f, -1f),
                new Vector2(0f, 2f)
            };

            RawBoxSource2D[] boxes =
            {
                new RawBoxSource2D(sourceId: 11, size: new Vector2(2f, 1.5f), offset: Vector2.zero, localToWorld: boxMatrix)
            };
            RawContourSource2D[] contours =
            {
                new RawContourSource2D(sourceId: 12, localVertices: localTriangle, offset: new Vector2(0.5f, 0.25f), localToWorld: polyMatrix)
            };

            _extractor.Extract(
                boxes.AsSpan(),
                contours.AsSpan(),
                GeometryExtractionFilter.Default,
                ContourNormalizationOptions.Default,
                _spans,
                _diagnostics);

            Assert.That(_diagnostics.Count, Is.EqualTo(0));
            Assert.That(_spans.Count, Is.EqualTo(7));
            GeometryInvariantAssertions.AssertAllAdr002Invariants(_spans);
            GeometryInvariantAssertions.AssertClosedContourWindingAndHoleNormals(_spans);
        }

        [Test]
        public void Extract_MirroredParentHierarchyWithHole_PreservesOuterAndCavityNormals()
        {
            // Parent mirrors X while child rotates 90 deg; net 2D determinant is negative.
            Matrix4x4 parentMatrix = Matrix4x4.TRS(
                new Vector3(2f, 3f, 0f),
                Quaternion.identity,
                new Vector3(-1.5f, 1f, 1f));
            Matrix4x4 childLocal = Matrix4x4.TRS(
                new Vector3(1f, -1f, 0f),
                Quaternion.Euler(0f, 0f, 90f),
                new Vector3(1f, 1.2f, 1f));
            Matrix4x4 composedLocalToWorld = parentMatrix * childLocal;

            Assert.That(GeometryExtractor2D.Compute2DDeterminant(composedLocalToWorld), Is.LessThan(0f));

            Vector2[] outer =
            {
                new Vector2(-4f, -4f),
                new Vector2(4f, -4f),
                new Vector2(4f, 4f),
                new Vector2(-4f, 4f)
            };
            Vector2[] hole =
            {
                new Vector2(-1.5f, -1.5f),
                new Vector2(1.5f, -1.5f),
                new Vector2(1.5f, 1.5f),
                new Vector2(-1.5f, 1.5f)
            };

            RawContourSource2D[] contours =
            {
                new RawContourSource2D(sourceId: 50, localVertices: outer, offset: Vector2.zero, localToWorld: composedLocalToWorld),
                new RawContourSource2D(sourceId: 50, localVertices: hole, offset: Vector2.zero, localToWorld: composedLocalToWorld)
            };

            _extractor.Extract(
                ReadOnlySpan<RawBoxSource2D>.Empty,
                contours,
                GeometryExtractionFilter.Default,
                ContourNormalizationOptions.Default,
                _spans,
                _diagnostics);

            Assert.That(_diagnostics.Count, Is.EqualTo(0));
            Assert.That(_spans.Count, Is.EqualTo(8));
            GeometryInvariantAssertions.AssertAllAdr002Invariants(_spans);
            GeometryInvariantAssertions.AssertClosedContourWindingAndHoleNormals(_spans);

            int holeSpans = 0;
            for (int i = 0; i < _spans.Count; i++)
            {
                if ((_spans[i].Flags & SurfaceSpanFlags.IsHoleBoundary) != 0)
                {
                    holeSpans++;
                }
            }

            Assert.That(holeSpans, Is.EqualTo(4));
        }

        [Test]
        public void Extract_SingularOrNonFiniteTransform_DiscardsSourceAndReportsDegenerateTransform()
        {
            Matrix4x4 zeroScaleMatrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(0f, 1f, 1f));
            Matrix4x4 nanMatrix = Matrix4x4.identity;
            nanMatrix.m03 = float.NaN;

            RawBoxSource2D[] boxes =
            {
                new RawBoxSource2D(sourceId: 101, size: Vector2.one, offset: Vector2.zero, localToWorld: zeroScaleMatrix),
                new RawBoxSource2D(sourceId: 102, size: Vector2.one, offset: Vector2.zero, localToWorld: nanMatrix)
            };

            _extractor.Extract(
                boxes,
                ReadOnlySpan<RawContourSource2D>.Empty,
                GeometryExtractionFilter.Default,
                ContourNormalizationOptions.Default,
                _spans,
                _diagnostics);

            Assert.That(_spans.Count, Is.EqualTo(0));
            Assert.That(_diagnostics.Count, Is.EqualTo(2));
            Assert.That(_diagnostics[0].Code, Is.EqualTo(GeometryDiagnosticCode.DegenerateTransform));
            Assert.That(_diagnostics[1].Code, Is.EqualTo(GeometryDiagnosticCode.DegenerateTransform));
        }

        [Test]
        public void Extract_FilterDisabledTriggersAndLayerMask_ExcludesNonMatchingSources()
        {
            const int groundLayer = 6;
            const int hazardLayer = 7;

            RawBoxSource2D validGround = new RawBoxSource2D(
                sourceId: 1,
                size: new Vector2(2f, 1f),
                offset: Vector2.zero,
                localToWorld: Matrix4x4.Translate(new Vector3(0f, 0f, 0f)),
                isEnabled: true,
                isTrigger: false,
                layer: groundLayer);

            RawBoxSource2D disabledBox = new RawBoxSource2D(
                sourceId: 2,
                size: new Vector2(2f, 1f),
                offset: Vector2.zero,
                localToWorld: Matrix4x4.Translate(new Vector3(5f, 0f, 0f)),
                isEnabled: false,
                isTrigger: false,
                layer: groundLayer);

            RawBoxSource2D triggerBox = new RawBoxSource2D(
                sourceId: 3,
                size: new Vector2(2f, 1f),
                offset: Vector2.zero,
                localToWorld: Matrix4x4.Translate(new Vector3(10f, 0f, 0f)),
                isEnabled: true,
                isTrigger: true,
                layer: groundLayer);

            RawBoxSource2D wrongLayerBox = new RawBoxSource2D(
                sourceId: 4,
                size: new Vector2(2f, 1f),
                offset: Vector2.zero,
                localToWorld: Matrix4x4.Translate(new Vector3(15f, 0f, 0f)),
                isEnabled: true,
                isTrigger: false,
                layer: hazardLayer);

            RawBoxSource2D[] allBoxes = { validGround, disabledBox, triggerBox, wrongLayerBox };

            GeometryExtractionFilter groundOnlyFilter = new GeometryExtractionFilter(
                layerMaskBits: 1 << groundLayer,
                includeTriggers: false,
                includeDisabled: false);

            _extractor.Extract(
                allBoxes,
                ReadOnlySpan<RawContourSource2D>.Empty,
                groundOnlyFilter,
                ContourNormalizationOptions.Default,
                _spans,
                _diagnostics);

            Assert.That(_diagnostics.Count, Is.EqualTo(0));
            Assert.That(_spans.Count, Is.EqualTo(4));
            for (int i = 0; i < _spans.Count; i++)
            {
                Assert.That(_spans[i].SourceId, Is.EqualTo(1));
            }

            // Enabling includeTriggers and includeDisabled on the same layer includes sources 1, 2, and 3 only.
            GeometryExtractionFilter inclusiveGroundFilter = new GeometryExtractionFilter(
                layerMaskBits: 1 << groundLayer,
                includeTriggers: true,
                includeDisabled: true);

            _extractor.Extract(
                allBoxes,
                ReadOnlySpan<RawContourSource2D>.Empty,
                inclusiveGroundFilter,
                ContourNormalizationOptions.Default,
                _spans,
                _diagnostics);

            Assert.That(_spans.Count, Is.EqualTo(12));
            for (int i = 0; i < _spans.Count; i++)
            {
                Assert.That(_spans[i].SourceId, Is.Not.EqualTo(4));
            }
        }

        [Test]
        public void Extract_RepeatedRunsAndShuffledSourceOrder_ProducesIdenticalSpans()
        {
            Vector2[] ramp =
            {
                new Vector2(0f, 0f),
                new Vector2(4f, 0f),
                new Vector2(4f, 2f)
            };

            RawBoxSource2D boxA = new RawBoxSource2D(
                sourceId: 10,
                size: new Vector2(3f, 1f),
                offset: Vector2.zero,
                localToWorld: Matrix4x4.Translate(new Vector3(-5f, 0f, 0f)));
            RawBoxSource2D boxB = new RawBoxSource2D(
                sourceId: 20,
                size: new Vector2(2f, 2f),
                offset: new Vector2(0.5f, 0f),
                localToWorld: Matrix4x4.TRS(new Vector3(8f, 2f, 0f), Quaternion.Euler(0f, 0f, 20f), new Vector3(-1f, 1f, 1f)));
            RawContourSource2D contourA = new RawContourSource2D(
                sourceId: 30,
                localVertices: ramp,
                offset: Vector2.zero,
                localToWorld: Matrix4x4.Translate(new Vector3(0f, -2f, 0f)));

            var firstRun = new List<DirectedSurfaceSpan>();
            var repeatRun = new List<DirectedSurfaceSpan>();
            var shuffledRun = new List<DirectedSurfaceSpan>();

            RawBoxSource2D[] orderA = { boxA, boxB };
            RawBoxSource2D[] orderB = { boxB, boxA };
            RawContourSource2D[] contours = { contourA };

            _extractor.Extract(orderA.AsSpan(), contours.AsSpan(), GeometryExtractionFilter.Default, ContourNormalizationOptions.Default, firstRun);
            _extractor.Extract(orderA.AsSpan(), contours.AsSpan(), GeometryExtractionFilter.Default, ContourNormalizationOptions.Default, repeatRun);
            _extractor.Extract(orderB.AsSpan(), contours.AsSpan(), GeometryExtractionFilter.Default, ContourNormalizationOptions.Default, shuffledRun);

            GeometryInvariantAssertions.AssertAllAdr002Invariants(firstRun);
            GeometryInvariantAssertions.AssertSpansEqual(firstRun, repeatRun, positionTolerance: 0f);
            GeometryInvariantAssertions.AssertSpansEqual(firstRun, shuffledRun, positionTolerance: 0f);
        }

        [Test]
        public void Extract_OneWayEffectorBox_RetainsOnlyTopWalkableSpanWithFlag()
        {
            OneWayEffectorInfo topOnlyEffector = new OneWayEffectorInfo(
                isOneWay: true,
                allowedNormalWorld: Vector2.up,
                surfaceArcDegrees: 120f);

            RawBoxSource2D[] boxes =
            {
                new RawBoxSource2D(
                    sourceId: 7,
                    size: new Vector2(4f, 0.5f),
                    offset: Vector2.zero,
                    localToWorld: Matrix4x4.identity,
                    effector: topOnlyEffector)
            };

            _extractor.Extract(
                boxes,
                ReadOnlySpan<RawContourSource2D>.Empty,
                GeometryExtractionFilter.Default,
                ContourNormalizationOptions.Default,
                _spans,
                _diagnostics);

            Assert.That(_diagnostics.Count, Is.EqualTo(0));
            Assert.That(_spans.Count, Is.EqualTo(1));
            Assert.That((_spans[0].Flags & SurfaceSpanFlags.IsOneWayPlatform) != 0, Is.True);
            Assert.That(Vector2.Distance(_spans[0].OutwardNormal, Vector2.up), Is.LessThanOrEqualTo(NormalTolerance));
        }

        private static Vector2 ComputeMeanSpanStart(List<DirectedSurfaceSpan> spans)
        {
            Vector2 sum = Vector2.zero;
            for (int i = 0; i < spans.Count; i++)
            {
                sum += spans[i].Start;
            }

            return sum / spans.Count;
        }
    }
}
