// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Reusable assertion helpers verifying ADR-002 geometric invariants on DirectedSurfaceSpan sets.

using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using PlatformNavigation2D.Core.Geometry;

namespace PlatformNavigation2D.Tests.EditMode.Geometry
{
    /// <summary>
    /// Shared test assertions validating all seven geometric invariants defined in ADR-002
    /// (dense IDs, non-degeneracy, finiteness, normal orthogonality, AABB tightness,
    /// closed contour continuity, and deterministic output equality).
    /// </summary>
    public static class GeometryInvariantAssertions
    {
        private const float NormalTolerance = 1e-4f;
        private const float BoundsTolerance = 1e-5f;
        private const float LengthTolerance = 1e-5f;
        private const float ContinuityTolerance = 1e-5f;
        private const float HoleProbeDistance = 1e-2f;

        /// <summary>
        /// Verifies ADR-002 invariants #1 through #6 on every span in <paramref name="spans"/>.
        /// </summary>
        /// <param name="spans">Normalized span sequence to validate.</param>
        /// <param name="minEdgeLength">Minimum valid segment length in target graph units.</param>
        /// <param name="context">Optional context string appended to failure messages (e.g. seed or scene name).</param>
        public static void AssertAllAdr002Invariants(
            IReadOnlyList<DirectedSurfaceSpan> spans,
            float minEdgeLength = ContourNormalizationOptions.DefaultMinEdgeLength,
            string context = null)
        {
            Assert.That(spans, Is.Not.Null, FormatMessage("Spans collection must not be null.", context));

            int maxContourIndex = -1;
            var contourGroups = new Dictionary<int, List<DirectedSurfaceSpan>>();

            for (int i = 0; i < spans.Count; i++)
            {
                DirectedSurfaceSpan span = spans[i];
                AssertSingleSpanInvariants(span, i, minEdgeLength, context);

                if (span.ContourIndex > maxContourIndex)
                {
                    maxContourIndex = span.ContourIndex;
                }

                if (!contourGroups.TryGetValue(span.ContourIndex, out List<DirectedSurfaceSpan> group))
                {
                    group = new List<DirectedSurfaceSpan>();
                    contourGroups.Add(span.ContourIndex, group);
                }

                group.Add(span);
            }

            if (spans.Count == 0)
            {
                return;
            }

            Assert.That(
                contourGroups.Count,
                Is.EqualTo(maxContourIndex + 1),
                FormatMessage("Contour indices must form a dense 0..C-1 sequence.", context));

            for (int contourIndex = 0; contourIndex <= maxContourIndex; contourIndex++)
            {
                Assert.That(
                    contourGroups.TryGetValue(contourIndex, out List<DirectedSurfaceSpan> group),
                    Is.True,
                    FormatMessage("Missing contour index " + contourIndex + ".", context));

                AssertContourContinuity(group, contourIndex, context);
            }
        }

        /// <summary>
        /// Verifies ADR-002 invariant #7 (exact equality of span counts, indices, flags, and geometry).
        /// </summary>
        /// <param name="expected">Reference span list.</param>
        /// <param name="actual">Span list produced by a repeated or permuted run.</param>
        /// <param name="positionTolerance">
        /// Tolerance for floating-point coordinate comparison. Pass <c>0</c> for strict bitwise equality.
        /// </param>
        /// <param name="context">Optional diagnostic context included in assertion failures.</param>
        public static void AssertSpansEqual(
            IReadOnlyList<DirectedSurfaceSpan> expected,
            IReadOnlyList<DirectedSurfaceSpan> actual,
            float positionTolerance = 0f,
            string context = null)
        {
            Assert.That(expected, Is.Not.Null, FormatMessage("Expected spans must not be null.", context));
            Assert.That(actual, Is.Not.Null, FormatMessage("Actual spans must not be null.", context));
            Assert.That(
                actual.Count,
                Is.EqualTo(expected.Count),
                FormatMessage("Span counts must match for deterministic extraction.", context));

            for (int i = 0; i < expected.Count; i++)
            {
                DirectedSurfaceSpan a = expected[i];
                DirectedSurfaceSpan b = actual[i];

                if (positionTolerance <= 0f)
                {
                    Assert.That(
                        b.Equals(a),
                        Is.True,
                        FormatMessage("Span #" + i + " differs from reference run.", context));
                    continue;
                }

                Assert.That(b.Id, Is.EqualTo(a.Id), FormatMessage("Span #" + i + " Id mismatch.", context));
                Assert.That(
                    b.ContourIndex,
                    Is.EqualTo(a.ContourIndex),
                    FormatMessage("Span #" + i + " ContourIndex mismatch.", context));
                Assert.That(
                    b.SegmentIndex,
                    Is.EqualTo(a.SegmentIndex),
                    FormatMessage("Span #" + i + " SegmentIndex mismatch.", context));
                Assert.That(b.AreaId, Is.EqualTo(a.AreaId), FormatMessage("Span #" + i + " AreaId mismatch.", context));
                Assert.That(b.Flags, Is.EqualTo(a.Flags), FormatMessage("Span #" + i + " Flags mismatch.", context));
                Assert.That(
                    Vector2.Distance(b.Start, a.Start),
                    Is.LessThanOrEqualTo(positionTolerance),
                    FormatMessage("Span #" + i + " Start mismatch.", context));
                Assert.That(
                    Vector2.Distance(b.End, a.End),
                    Is.LessThanOrEqualTo(positionTolerance),
                    FormatMessage("Span #" + i + " End mismatch.", context));
                Assert.That(
                    Vector2.Distance(b.OutwardNormal, a.OutwardNormal),
                    Is.LessThanOrEqualTo(positionTolerance),
                    FormatMessage("Span #" + i + " OutwardNormal mismatch.", context));
                Assert.That(
                    Mathf.Abs(b.Length - a.Length),
                    Is.LessThanOrEqualTo(positionTolerance),
                    FormatMessage("Span #" + i + " Length mismatch.", context));
            }
        }

        /// <summary>
        /// Verifies that every closed contour's signed area matches ADR-001 winding conventions:
        /// positive (CCW) for solid exterior contours and negative (CW) for interior hole boundaries,
        /// and that hole normals point strictly into the hole interior.
        /// </summary>
        /// <param name="spans">Normalized spans to inspect.</param>
        /// <param name="context">Optional diagnostic context included in assertion failures.</param>
        public static void AssertClosedContourWindingAndHoleNormals(
            IReadOnlyList<DirectedSurfaceSpan> spans,
            string context = null)
        {
            var contours = GroupByContour(spans);

            foreach (KeyValuePair<int, List<DirectedSurfaceSpan>> pair in contours)
            {
                List<DirectedSurfaceSpan> group = pair.Value;
                if (group.Count == 0)
                {
                    continue;
                }

                SurfaceSpanFlags flags = group[0].Flags;
                bool isOpenOrOneWay = (flags & (SurfaceSpanFlags.IsOpenEdge | SurfaceSpanFlags.IsOneWayPlatform)) != 0;
                if (isOpenOrOneWay)
                {
                    continue;
                }

                Vector2[] ring = ExtractContourRing(group);
                float signedArea = ContourNormalizer.ComputeSignedArea(ring);
                bool isHole = (flags & SurfaceSpanFlags.IsHoleBoundary) != 0;

                if (isHole)
                {
                    Assert.That(
                        signedArea,
                        Is.LessThan(0f),
                        FormatMessage("Hole contour #" + pair.Key + " must have CW winding (negative area).", context));

                    AssertHoleNormalsPointInsideCavity(group, ring, pair.Key, context);
                }
                else
                {
                    Assert.That(
                        signedArea,
                        Is.GreaterThan(0f),
                        FormatMessage("Exterior contour #" + pair.Key + " must have CCW winding (positive area).", context));
                }
            }
        }

        private static void AssertSingleSpanInvariants(
            in DirectedSurfaceSpan span,
            int expectedIndex,
            float minEdgeLength,
            string context)
        {
            string prefix = "Span #" + expectedIndex + ": ";

            // Invariant #1: dense sequential IDs.
            Assert.That(span.Id, Is.EqualTo(expectedIndex), FormatMessage(prefix + "Id must equal index.", context));
            Assert.That(span.IsValid, Is.True, FormatMessage(prefix + "IsValid must be true.", context));

            // Invariant #3: all numeric fields are finite.
            AssertFinite(span.Start, prefix + "Start", context);
            AssertFinite(span.End, prefix + "End", context);
            AssertFinite(span.OutwardNormal, prefix + "OutwardNormal", context);
            AssertFinite(span.Length, prefix + "Length", context);
            AssertFinite(span.Bounds.xMin, prefix + "Bounds.xMin", context);
            AssertFinite(span.Bounds.yMin, prefix + "Bounds.yMin", context);
            AssertFinite(span.Bounds.xMax, prefix + "Bounds.xMax", context);
            AssertFinite(span.Bounds.yMax, prefix + "Bounds.yMax", context);

            // Invariant #2: non-degenerate length matching Euclidean endpoint distance.
            float measuredLength = Vector2.Distance(span.Start, span.End);
            Assert.That(
                span.Length,
                Is.GreaterThanOrEqualTo(minEdgeLength - LengthTolerance),
                FormatMessage(prefix + "Length below MinEdgeLength.", context));
            Assert.That(
                Mathf.Abs(span.Length - measuredLength),
                Is.LessThanOrEqualTo(LengthTolerance),
                FormatMessage(prefix + "Stored Length disagrees with endpoint distance.", context));

            // Invariant #4: unit outward normal orthogonal to tangent and matching (t.y, -t.x).
            Vector2 tangent = span.Tangent;
            Vector2 expectedNormal = new Vector2(tangent.y, -tangent.x);

            Assert.That(
                Mathf.Abs(span.OutwardNormal.magnitude - 1f),
                Is.LessThanOrEqualTo(NormalTolerance),
                FormatMessage(prefix + "OutwardNormal must be unit length.", context));
            Assert.That(
                Mathf.Abs(Vector2.Dot(span.OutwardNormal, tangent)),
                Is.LessThanOrEqualTo(NormalTolerance),
                FormatMessage(prefix + "OutwardNormal must be orthogonal to Tangent.", context));
            Assert.That(
                Vector2.Distance(span.OutwardNormal, expectedNormal),
                Is.LessThanOrEqualTo(NormalTolerance),
                FormatMessage(prefix + "OutwardNormal must equal right-hand normal (t.y, -t.x).", context));

            // Invariant #5: tight AABB enclosing Start and End.
            float expectedMinX = Mathf.Min(span.Start.x, span.End.x);
            float expectedMinY = Mathf.Min(span.Start.y, span.End.y);
            float expectedMaxX = Mathf.Max(span.Start.x, span.End.x);
            float expectedMaxY = Mathf.Max(span.Start.y, span.End.y);

            Assert.That(
                Mathf.Abs(span.Bounds.xMin - expectedMinX),
                Is.LessThanOrEqualTo(BoundsTolerance),
                FormatMessage(prefix + "Bounds.xMin inaccurate.", context));
            Assert.That(
                Mathf.Abs(span.Bounds.yMin - expectedMinY),
                Is.LessThanOrEqualTo(BoundsTolerance),
                FormatMessage(prefix + "Bounds.yMin inaccurate.", context));
            Assert.That(
                Mathf.Abs(span.Bounds.xMax - expectedMaxX),
                Is.LessThanOrEqualTo(BoundsTolerance),
                FormatMessage(prefix + "Bounds.xMax inaccurate.", context));
            Assert.That(
                Mathf.Abs(span.Bounds.yMax - expectedMaxY),
                Is.LessThanOrEqualTo(BoundsTolerance),
                FormatMessage(prefix + "Bounds.yMax inaccurate.", context));
        }

        private static void AssertContourContinuity(
            List<DirectedSurfaceSpan> group,
            int contourIndex,
            string context)
        {
            for (int i = 0; i < group.Count; i++)
            {
                Assert.That(
                    group[i].SegmentIndex,
                    Is.EqualTo(i),
                    FormatMessage("Contour #" + contourIndex + " must have dense SegmentIndex.", context));
            }

            SurfaceSpanFlags flags = group[0].Flags;
            bool isClosedComplete = (flags & (SurfaceSpanFlags.IsOpenEdge | SurfaceSpanFlags.IsOneWayPlatform)) == 0;
            if (!isClosedComplete)
            {
                return;
            }

            Assert.That(
                group.Count,
                Is.GreaterThanOrEqualTo(3),
                FormatMessage("Closed contour #" + contourIndex + " must have at least 3 spans.", context));

            // Invariant #6: every closed contour span End connects to the next span Start.
            for (int i = 0; i < group.Count; i++)
            {
                DirectedSurfaceSpan current = group[i];
                DirectedSurfaceSpan next = group[(i + 1) % group.Count];
                float gap = Vector2.Distance(current.End, next.Start);

                Assert.That(
                    gap,
                    Is.LessThanOrEqualTo(ContinuityTolerance),
                    FormatMessage(
                        "Closed contour #" + contourIndex + " discontinuity between segment "
                        + i + " and " + ((i + 1) % group.Count) + ".",
                        context));
            }
        }

        private static void AssertHoleNormalsPointInsideCavity(
            List<DirectedSurfaceSpan> holeSpans,
            Vector2[] ring,
            int contourIndex,
            string context)
        {
            for (int i = 0; i < holeSpans.Count; i++)
            {
                DirectedSurfaceSpan span = holeSpans[i];
                float probeStep = Mathf.Min(HoleProbeDistance, span.Length * 0.1f);
                Vector2 probePoint = span.Midpoint + (span.OutwardNormal * probeStep);

                bool isInsideHole = ContourNormalizer.IsPointStrictlyInsidePolygon(probePoint, ring);
                Assert.That(
                    isInsideHole,
                    Is.True,
                    FormatMessage(
                        "Hole contour #" + contourIndex + " span #" + span.Id
                        + " normal must point into the interior cavity.",
                        context));
            }
        }

        private static Dictionary<int, List<DirectedSurfaceSpan>> GroupByContour(
            IReadOnlyList<DirectedSurfaceSpan> spans)
        {
            var groups = new Dictionary<int, List<DirectedSurfaceSpan>>();
            for (int i = 0; i < spans.Count; i++)
            {
                DirectedSurfaceSpan span = spans[i];
                if (!groups.TryGetValue(span.ContourIndex, out List<DirectedSurfaceSpan> list))
                {
                    list = new List<DirectedSurfaceSpan>();
                    groups.Add(span.ContourIndex, list);
                }

                list.Add(span);
            }

            return groups;
        }

        private static Vector2[] ExtractContourRing(List<DirectedSurfaceSpan> group)
        {
            Vector2[] ring = new Vector2[group.Count];
            for (int i = 0; i < group.Count; i++)
            {
                ring[i] = group[i].Start;
            }

            return ring;
        }

        private static void AssertFinite(Vector2 value, string label, string context)
        {
            AssertFinite(value.x, label + ".x", context);
            AssertFinite(value.y, label + ".y", context);
        }

        private static void AssertFinite(float value, string label, string context)
        {
            Assert.That(
                !float.IsNaN(value) && !float.IsInfinity(value),
                Is.True,
                FormatMessage(label + " must be finite.", context));
        }

        private static string FormatMessage(string message, string context)
        {
            return string.IsNullOrEmpty(context) ? message : "[" + context + "] " + message;
        }
    }
}
