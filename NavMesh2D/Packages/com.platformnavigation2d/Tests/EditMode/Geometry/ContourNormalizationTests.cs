// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Tests ContourNormalizer winding, holes, vertex merging, collinear simplification, and fuzz invariants.

using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using PlatformNavigation2D.Core.Geometry;

namespace PlatformNavigation2D.Tests.EditMode.Geometry
{
    /// <summary>
    /// EditMode tests verifying <see cref="ContourNormalizer"/> contracts from ADR-001 and ADR-002.
    /// </summary>
    [TestFixture]
    public sealed class ContourNormalizationTests
    {
        private const float NormalTolerance = 1e-4f;
        private const int FuzzSeed = 20260416;
        private const int FuzzPolygonCount = 40;

        private ContourNormalizer _normalizer;
        private List<DirectedSurfaceSpan> _spans;
        private List<GeometryDiagnostic> _diagnostics;

        [SetUp]
        public void SetUp()
        {
            _normalizer = new ContourNormalizer();
            _spans = new List<DirectedSurfaceSpan>();
            _diagnostics = new List<GeometryDiagnostic>();
        }

        [Test]
        public void Normalize_ClockwiseOuterPolygon_ReorientsToCcwWithOutwardNormals()
        {
            // Deliberately CW square: normalization must restore CCW so normals point outward.
            Vector2[] clockwiseSquare =
            {
                new Vector2(0f, 0f),
                new Vector2(0f, 4f),
                new Vector2(4f, 4f),
                new Vector2(4f, 0f)
            };

            ContourInput2D input = new ContourInput2D(sourceId: 10, vertices: clockwiseSquare);
            _normalizer.NormalizeSingle(input, ContourNormalizationOptions.Default, _spans, _diagnostics);

            Assert.That(_diagnostics.Count, Is.EqualTo(0));
            Assert.That(_spans.Count, Is.EqualTo(4));
            GeometryInvariantAssertions.AssertAllAdr002Invariants(_spans);
            GeometryInvariantAssertions.AssertClosedContourWindingAndHoleNormals(_spans);

            bool hasTopNormal = HasSpanWithNormal(_spans, Vector2.up);
            bool hasBottomNormal = HasSpanWithNormal(_spans, Vector2.down);
            bool hasRightNormal = HasSpanWithNormal(_spans, Vector2.right);
            bool hasLeftNormal = HasSpanWithNormal(_spans, Vector2.left);

            Assert.That(hasTopNormal, Is.True);
            Assert.That(hasBottomNormal, Is.True);
            Assert.That(hasRightNormal, Is.True);
            Assert.That(hasLeftNormal, Is.True);
        }

        [Test]
        public void Normalize_OuterWithInteriorHole_AssignsCcwOuterAndCwHoleWithCavityNormals()
        {
            // Both outer and inner paths supplied CCW; even-odd nesting must flip the hole to CW.
            Vector2[] outer =
            {
                new Vector2(-5f, -5f),
                new Vector2(5f, -5f),
                new Vector2(5f, 5f),
                new Vector2(-5f, 5f)
            };
            Vector2[] innerHole =
            {
                new Vector2(-2f, -2f),
                new Vector2(2f, -2f),
                new Vector2(2f, 2f),
                new Vector2(-2f, 2f)
            };

            ContourInput2D[] inputs =
            {
                new ContourInput2D(sourceId: 42, vertices: outer),
                new ContourInput2D(sourceId: 42, vertices: innerHole)
            };

            _normalizer.Normalize(inputs.AsSpan(), ContourNormalizationOptions.Default, _spans, _diagnostics);

            Assert.That(_diagnostics.Count, Is.EqualTo(0));
            Assert.That(_spans.Count, Is.EqualTo(8));
            GeometryInvariantAssertions.AssertAllAdr002Invariants(_spans);
            GeometryInvariantAssertions.AssertClosedContourWindingAndHoleNormals(_spans);

            int holeSpanCount = 0;
            bool hasHoleFloor = false;
            bool hasHoleCeiling = false;

            for (int i = 0; i < _spans.Count; i++)
            {
                DirectedSurfaceSpan span = _spans[i];
                if ((span.Flags & SurfaceSpanFlags.IsHoleBoundary) == 0)
                {
                    continue;
                }

                holeSpanCount++;
                if (span.Midpoint.y < 0f && Vector2.Distance(span.OutwardNormal, Vector2.up) <= NormalTolerance)
                {
                    hasHoleFloor = true;
                }

                if (span.Midpoint.y > 0f && Vector2.Distance(span.OutwardNormal, Vector2.down) <= NormalTolerance)
                {
                    hasHoleCeiling = true;
                }
            }

            Assert.That(holeSpanCount, Is.EqualTo(4));
            Assert.That(hasHoleFloor, Is.True);
            Assert.That(hasHoleCeiling, Is.True);
        }

        [Test]
        public void Normalize_NestedSolidIslandInsideHole_AppliesEvenOddParity()
        {
            Vector2[] outer = CreateSquareVertices(10f);
            Vector2[] caveHole = CreateSquareVertices(6f);
            Vector2[] innerIsland = CreateSquareVertices(2f);

            ContourInput2D[] inputs =
            {
                new ContourInput2D(sourceId: 77, vertices: outer),
                new ContourInput2D(sourceId: 77, vertices: caveHole),
                new ContourInput2D(sourceId: 77, vertices: innerIsland)
            };

            _normalizer.Normalize(inputs.AsSpan(), ContourNormalizationOptions.Default, _spans, _diagnostics);

            Assert.That(_diagnostics.Count, Is.EqualTo(0));
            Assert.That(_spans.Count, Is.EqualTo(12));
            GeometryInvariantAssertions.AssertAllAdr002Invariants(_spans);
            GeometryInvariantAssertions.AssertClosedContourWindingAndHoleNormals(_spans);

            int holeCount = 0;
            int solidCount = 0;
            for (int i = 0; i < _spans.Count; i++)
            {
                if ((_spans[i].Flags & SurfaceSpanFlags.IsHoleBoundary) != 0)
                {
                    holeCount++;
                }
                else
                {
                    solidCount++;
                }
            }

            Assert.That(holeCount, Is.EqualTo(4));
            Assert.That(solidCount, Is.EqualTo(8));
        }

        [Test]
        public void Normalize_CloseConsecutiveVerticesIncludingWrapAround_MergesWithinEpsilon()
        {
            // Duplicates and sub-epsilon jitter at corners, including last vertex matching first.
            Vector2[] noisySquare =
            {
                new Vector2(0f, 0f),
                new Vector2(0.00005f, 0.00002f),
                new Vector2(4f, 0f),
                new Vector2(4f, 0f),
                new Vector2(4f, 3f),
                new Vector2(0f, 3f),
                new Vector2(0.00004f, -0.00003f)
            };

            ContourNormalizationOptions options = new ContourNormalizationOptions(
                vertexMergeEpsilon: 1e-4f,
                minEdgeLength: 1e-3f,
                minContourArea: 1e-6f,
                maxCollinearDeviation: 0f);

            _normalizer.NormalizeSingle(new ContourInput2D(1, noisySquare), options, _spans, _diagnostics);

            Assert.That(_diagnostics.Count, Is.EqualTo(0));
            Assert.That(_spans.Count, Is.EqualTo(4));
            GeometryInvariantAssertions.AssertAllAdr002Invariants(_spans, options.MinEdgeLength);
        }

        [Test]
        public void Normalize_ZeroLengthEdgesAndDegenerateContour_CleansAndReportsDiagnostic()
        {
            Vector2[] collapsedTriangle =
            {
                new Vector2(1f, 1f),
                new Vector2(1.0001f, 1f),
                new Vector2(1.0002f, 1f)
            };

            _normalizer.NormalizeSingle(
                new ContourInput2D(sourceId: 99, vertices: collapsedTriangle),
                ContourNormalizationOptions.Default,
                _spans,
                _diagnostics);

            Assert.That(_spans.Count, Is.EqualTo(0));
            Assert.That(_diagnostics.Count, Is.EqualTo(1));
            Assert.That(_diagnostics[0].Code, Is.EqualTo(GeometryDiagnosticCode.DegenerateContour));
            Assert.That(_diagnostics[0].SourceId, Is.EqualTo(99));
        }

        [Test]
        public void Normalize_NearlyCollinearSegments_MergesSmallDeviationsAndPreservesRealCorner()
        {
            // Bottom edge has 3 nearly-collinear points (deviation 0.002 < 0.01) that must merge;
            // top edge has a real bump (deviation 0.25 > 0.01) that must be preserved.
            Vector2[] polygon =
            {
                new Vector2(0f, 0f),
                new Vector2(2.5f, 0.002f),
                new Vector2(5f, -0.002f),
                new Vector2(7.5f, 0.001f),
                new Vector2(10f, 0f),
                new Vector2(10f, 3f),
                new Vector2(5f, 3.25f),
                new Vector2(0f, 3f)
            };

            ContourNormalizationOptions options = new ContourNormalizationOptions(
                vertexMergeEpsilon: 1e-4f,
                minEdgeLength: 1e-3f,
                minContourArea: 1e-6f,
                maxCollinearDeviation: 0.01f);

            _normalizer.NormalizeSingle(new ContourInput2D(5, polygon), options, _spans, _diagnostics);

            Assert.That(_diagnostics.Count, Is.EqualTo(0));
            Assert.That(_spans.Count, Is.EqualTo(5));
            GeometryInvariantAssertions.AssertAllAdr002Invariants(_spans, options.MinEdgeLength);

            bool preservedTopApex = false;
            bool mergedBottomSpan = false;
            for (int i = 0; i < _spans.Count; i++)
            {
                DirectedSurfaceSpan span = _spans[i];
                if (Vector2.Distance(span.Start, new Vector2(5f, 3.25f)) <= 1e-3f
                    || Vector2.Distance(span.End, new Vector2(5f, 3.25f)) <= 1e-3f)
                {
                    preservedTopApex = true;
                }

                if (span.Length >= 9.9f && Vector2.Distance(span.OutwardNormal, Vector2.down) <= 1e-2f)
                {
                    mergedBottomSpan = true;
                }
            }

            Assert.That(preservedTopApex, Is.True);
            Assert.That(mergedBottomSpan, Is.True);
        }

        [Test]
        public void Normalize_CyclicVertexShiftAndInputPermutation_ProducesIdenticalSpans()
        {
            Vector2[] polygonA =
            {
                new Vector2(-4f, 0f),
                new Vector2(-1f, 0f),
                new Vector2(-0.5f, 2f),
                new Vector2(-3.5f, 2.5f)
            };
            Vector2[] polygonB =
            {
                new Vector2(2f, -1f),
                new Vector2(6f, -1f),
                new Vector2(6f, 1f),
                new Vector2(4f, 2f),
                new Vector2(2f, 1f)
            };

            ContourInput2D[] orderOriginal =
            {
                new ContourInput2D(sourceId: 100, vertices: polygonA),
                new ContourInput2D(sourceId: 200, vertices: polygonB)
            };

            ContourInput2D[] orderShiftedAndSwapped =
            {
                new ContourInput2D(sourceId: 200, vertices: ShiftVertices(polygonB, 3)),
                new ContourInput2D(sourceId: 100, vertices: ShiftVertices(polygonA, 2))
            };

            var baselineSpans = new List<DirectedSurfaceSpan>();
            var permutedSpans = new List<DirectedSurfaceSpan>();

            _normalizer.Normalize(orderOriginal.AsSpan(), ContourNormalizationOptions.Default, baselineSpans, _diagnostics);
            _normalizer.Normalize(orderShiftedAndSwapped.AsSpan(), ContourNormalizationOptions.Default, permutedSpans, _diagnostics);

            GeometryInvariantAssertions.AssertAllAdr002Invariants(baselineSpans);
            GeometryInvariantAssertions.AssertSpansEqual(baselineSpans, permutedSpans, positionTolerance: 0f);
        }

        [Test]
        public void Normalize_SelfIntersectingBowtie_EmitsSelfIntersectionDiagnostic()
        {
            Vector2[] bowtie =
            {
                new Vector2(0f, 0f),
                new Vector2(4f, 4f),
                new Vector2(4f, 0f),
                new Vector2(0f, 4f)
            };

            _normalizer.NormalizeSingle(
                new ContourInput2D(sourceId: 55, vertices: bowtie),
                ContourNormalizationOptions.Default,
                _spans,
                _diagnostics);

            bool hasSelfIntersection = false;
            for (int i = 0; i < _diagnostics.Count; i++)
            {
                if (_diagnostics[i].Code == GeometryDiagnosticCode.SelfIntersection)
                {
                    hasSelfIntersection = true;
                    break;
                }
            }

            Assert.That(hasSelfIntersection, Is.True);
        }

        [Test]
        public void Normalize_DeterministicFuzzRandomStarPolygons_SatisfiesAllAdr002Invariants()
        {
            var random = new System.Random(FuzzSeed);
            var shiftedSpans = new List<DirectedSurfaceSpan>();

            for (int caseIndex = 0; caseIndex < FuzzPolygonCount; caseIndex++)
            {
                string context = "seed=" + FuzzSeed + ", case=" + caseIndex;
                int vertexCount = random.Next(5, 24);
                Vector2[] polygon = GenerateSimpleStarPolygon(random, vertexCount);

                if ((caseIndex & 1) == 1)
                {
                    Array.Reverse(polygon);
                }

                _normalizer.NormalizeSingle(
                    new ContourInput2D(sourceId: caseIndex + 1, vertices: polygon),
                    ContourNormalizationOptions.Default,
                    _spans,
                    _diagnostics);

                Assert.That(_spans.Count, Is.GreaterThanOrEqualTo(3), context);
                Assert.That(_diagnostics.Count, Is.EqualTo(0), context);
                GeometryInvariantAssertions.AssertAllAdr002Invariants(
                    _spans,
                    ContourNormalizationOptions.DefaultMinEdgeLength,
                    context);
                GeometryInvariantAssertions.AssertClosedContourWindingAndHoleNormals(_spans, context);

                int shift = random.Next(1, vertexCount);
                Vector2[] shifted = ShiftVertices(polygon, shift);
                _normalizer.NormalizeSingle(
                    new ContourInput2D(sourceId: caseIndex + 1, vertices: shifted),
                    ContourNormalizationOptions.Default,
                    shiftedSpans,
                    _diagnostics);

                GeometryInvariantAssertions.AssertSpansEqual(
                    _spans,
                    shiftedSpans,
                    positionTolerance: 1e-4f,
                    context: context + ", shift=" + shift);
            }
        }

        private static Vector2[] CreateSquareVertices(float halfExtent)
        {
            return new[]
            {
                new Vector2(-halfExtent, -halfExtent),
                new Vector2(halfExtent, -halfExtent),
                new Vector2(halfExtent, halfExtent),
                new Vector2(-halfExtent, halfExtent)
            };
        }

        private static Vector2[] ShiftVertices(Vector2[] source, int shift)
        {
            int count = source.Length;
            Vector2[] result = new Vector2[count];
            for (int i = 0; i < count; i++)
            {
                result[i] = source[(i + shift) % count];
            }

            return result;
        }

        private static Vector2[] GenerateSimpleStarPolygon(System.Random random, int vertexCount)
        {
            Vector2 center = new Vector2(
                (float)((random.NextDouble() * 40.0) - 20.0),
                (float)((random.NextDouble() * 40.0) - 20.0));
            Vector2[] vertices = new Vector2[vertexCount];
            double angleStep = (Math.PI * 2.0) / vertexCount;

            for (int i = 0; i < vertexCount; i++)
            {
                double angle = (i * angleStep) + ((random.NextDouble() - 0.5) * angleStep * 0.25);
                double radius = 1.5 + (random.NextDouble() * 4.5);
                vertices[i] = new Vector2(
                    center.x + (float)(Math.Cos(angle) * radius),
                    center.y + (float)(Math.Sin(angle) * radius));
            }

            return vertices;
        }

        private static bool HasSpanWithNormal(List<DirectedSurfaceSpan> spans, Vector2 expectedNormal)
        {
            for (int i = 0; i < spans.Count; i++)
            {
                if (Vector2.Distance(spans[i].OutwardNormal, expectedNormal) <= NormalTolerance)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
