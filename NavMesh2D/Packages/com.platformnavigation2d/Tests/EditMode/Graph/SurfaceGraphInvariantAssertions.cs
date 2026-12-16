// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Reusable assertions verifying SurfaceGraph CSR invariants and spatial index accuracy.

using System;
using NUnit.Framework;
using UnityEngine;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Core.Profiles;

namespace PlatformNavigation2D.Tests.EditMode.Graph
{
    /// <summary>
    /// Shared assertions validating ADR-002 invariant #8 (CSR integrity) and ADR-005
    /// <see cref="UniformGrid2D"/> spatial index equivalence against brute-force projection.
    /// </summary>
    public static class SurfaceGraphInvariantAssertions
    {
        private const float DistanceTolerance = 1e-4f;

        /// <summary>
        /// Verifies CSR offsets, index bounds, non-negative finite edge weights, and subspan/node
        /// consistency for <paramref name="graph"/>.
        /// </summary>
        /// <param name="graph">Graph to validate.</param>
        /// <param name="context">Optional context string appended to failure messages.</param>
        public static void AssertCsrAndTopologyInvariants(SurfaceGraph graph, string context = null)
        {
            Assert.That(graph, Is.Not.Null, FormatMessage("SurfaceGraph must not be null.", context));

            ReadOnlySpan<int> offsets = graph.NodeEdgeOffsets;
            Assert.That(
                offsets.Length,
                Is.EqualTo(graph.NodeCount + 1),
                FormatMessage("CSR NodeEdgeOffsets.Length must equal NodeCount + 1.", context));
            Assert.That(offsets[0], Is.EqualTo(0), FormatMessage("NodeEdgeOffsets[0] must be 0.", context));
            Assert.That(
                offsets[graph.NodeCount],
                Is.EqualTo(graph.EdgeCount),
                FormatMessage("NodeEdgeOffsets[NodeCount] must equal EdgeCount.", context));

            for (int nodeId = 0; nodeId < graph.NodeCount; nodeId++)
            {
                Assert.That(
                    offsets[nodeId],
                    Is.LessThanOrEqualTo(offsets[nodeId + 1]),
                    FormatMessage("CSR NodeEdgeOffsets must be monotonically non-decreasing.", context));

                SurfaceNode node = graph.GetNode(nodeId);
                Assert.That(node.Id, Is.EqualTo(nodeId), FormatMessage("Node Id must be dense.", context));
                Assert.That(node.SpanId, Is.InRange(0, graph.SpanCount - 1), FormatMessage("Node SpanId out of range.", context));
                Assert.That(node.SubspanId, Is.InRange(0, graph.SubspanCount - 1), FormatMessage("Node SubspanId out of range.", context));
                AssertFinite(node.Position, "Node.Position", context);
                AssertFinite(node.OutwardNormal, "Node.OutwardNormal", context);

                for (int edgeIndex = offsets[nodeId]; edgeIndex < offsets[nodeId + 1]; edgeIndex++)
                {
                    GraphEdge edge = graph.GetEdge(edgeIndex);
                    Assert.That(
                        edge.FromNodeId,
                        Is.EqualTo(nodeId),
                        FormatMessage("Edge #" + edgeIndex + " FromNodeId must match CSR bucket.", context));
                    Assert.That(
                        edge.ToNodeId,
                        Is.InRange(0, graph.NodeCount - 1),
                        FormatMessage("Edge #" + edgeIndex + " ToNodeId out of range.", context));
                    AssertFinite(edge.BaseDistance, "Edge.BaseDistance", context);
                    AssertFinite(edge.CostMultiplier, "Edge.CostMultiplier", context);
                    Assert.That(edge.BaseDistance, Is.GreaterThanOrEqualTo(0f), FormatMessage("Edge BaseDistance negative.", context));
                    Assert.That(edge.CostMultiplier, Is.GreaterThan(0f), FormatMessage("Edge CostMultiplier non-positive.", context));
                    Assert.That(edge.AreaId, Is.LessThanOrEqualTo((byte)31), FormatMessage("Edge AreaId > 31.", context));
                }
            }

            for (int subspanId = 0; subspanId < graph.SubspanCount; subspanId++)
            {
                WalkableSubspan subspan = graph.GetSubspan(subspanId);
                Assert.That(subspan.Id, Is.EqualTo(subspanId), FormatMessage("Subspan Id must be dense.", context));
                Assert.That(subspan.SpanId, Is.InRange(0, graph.SpanCount - 1), FormatMessage("Subspan SpanId out of range.", context));
                Assert.That(subspan.StartNodeId, Is.InRange(0, graph.NodeCount - 1), FormatMessage("Subspan StartNodeId out of range.", context));
                Assert.That(subspan.EndNodeId, Is.InRange(0, graph.NodeCount - 1), FormatMessage("Subspan EndNodeId out of range.", context));
                Assert.That(subspan.StartT, Is.InRange(0f, 1f), FormatMessage("Subspan StartT out of [0,1].", context));
                Assert.That(subspan.EndT, Is.InRange(subspan.StartT, 1f), FormatMessage("Subspan EndT invalid.", context));
                AssertFinite(subspan.MeasuredClearance, "Subspan.MeasuredClearance", context);
                Assert.That(subspan.MeasuredClearance, Is.GreaterThan(0f), FormatMessage("Subspan MeasuredClearance <= 0.", context));
            }
        }

        /// <summary>
        /// Verifies that <see cref="SurfaceGraph.TryFindNearestSurfacePoint(Vector2, float, int, out SurfacePoint)"/>
        /// agrees with an exhaustive linear brute-force scan over all walkable subspans.
        /// </summary>
        /// <param name="graph">Surface graph under test.</param>
        /// <param name="seed">Deterministic PRNG seed for query point generation.</param>
        /// <param name="queryCount">Number of random query points to compare.</param>
        /// <param name="maxDistance">Maximum projection distance in world units.</param>
        /// <param name="context">Optional diagnostic context.</param>
        public static void AssertSpatialIndexMatchesBruteForce(
            SurfaceGraph graph,
            int seed,
            int queryCount = 30,
            float maxDistance = 6f,
            string context = null)
        {
            if (graph.SubspanCount == 0)
            {
                return;
            }

            var random = new System.Random(seed);
            Rect bounds = graph.WorldBounds;
            int allAreas = AgentProfile.AllAreasMask;

            for (int i = 0; i < queryCount; i++)
            {
                Vector2 query = new Vector2(
                    Mathf.Lerp(bounds.xMin - 3f, bounds.xMax + 3f, (float)random.NextDouble()),
                    Mathf.Lerp(bounds.yMin - 3f, bounds.yMax + 3f, (float)random.NextDouble()));

                bool gridFound = graph.TryFindNearestSurfacePoint(query, maxDistance, allAreas, out SurfacePoint gridHit);
                bool bruteFound = TryFindNearestBruteForce(graph, query, maxDistance, allAreas, out float bruteDistance);

                string queryContext = FormatMessage("seed=" + seed + ", query#" + i, context);
                Assert.That(gridFound, Is.EqualTo(bruteFound), queryContext);

                if (gridFound)
                {
                    Assert.That(
                        gridHit.Distance,
                        Is.EqualTo(bruteDistance).Within(DistanceTolerance),
                        queryContext + " (UniformGrid2D distance diverged from brute force)");
                }
            }
        }

        private static bool TryFindNearestBruteForce(
            SurfaceGraph graph,
            Vector2 queryPoint,
            float maxDistance,
            int areaMask,
            out float bestDistance)
        {
            float maxDistSq = maxDistance * maxDistance;
            float bestDistSq = float.PositiveInfinity;
            bool found = false;

            for (int i = 0; i < graph.SubspanCount; i++)
            {
                WalkableSubspan subspan = graph.GetSubspan(i);
                if ((areaMask & (1 << subspan.AreaId)) == 0)
                {
                    continue;
                }

                DirectedSurfaceSpan span = graph.GetSpan(subspan.SpanId);
                Vector2 a = span.EvaluatePoint(subspan.StartT);
                Vector2 b = span.EvaluatePoint(subspan.EndT);
                Vector2 closest = ClosestPointOnSegment(queryPoint, a, b);
                float distSq = (queryPoint - closest).sqrMagnitude;

                if (distSq <= maxDistSq && distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    found = true;
                }
            }

            bestDistance = found ? Mathf.Sqrt(bestDistSq) : float.PositiveInfinity;
            return found;
        }

        private static Vector2 ClosestPointOnSegment(Vector2 point, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float lenSq = ab.sqrMagnitude;
            if (lenSq <= 1e-12f)
            {
                return a;
            }

            float t = Mathf.Clamp01(Vector2.Dot(point - a, ab) / lenSq);
            return a + (ab * t);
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
