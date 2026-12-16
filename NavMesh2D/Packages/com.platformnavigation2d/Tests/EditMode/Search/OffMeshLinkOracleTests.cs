// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Verifies OffMeshLink2D injection, runtime toggles, capabilities, and A* optimality vs Dijkstra.

using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Core.Profiles;
using PlatformNavigation2D.Core.Search;
using PlatformNavigation2D.Tests.EditMode.Graph;

namespace PlatformNavigation2D.Tests.EditMode.Search
{
    /// <summary>
    /// EditMode tests validating <see cref="OffMeshLink2D"/> anchor snapping, capability and
    /// dimension filtering, runtime <see cref="SurfaceGraph.SetLinkEnabled"/> toggles,
    /// <see cref="ParabolicJumpReachabilityValidator"/>, and A* cost optimality against
    /// <see cref="DijkstraOracle"/> (see ADR-006).
    /// </summary>
    [TestFixture]
    public sealed class OffMeshLinkOracleTests
    {
        private const float CostTolerance = 1e-3f;

        private SurfaceGraphBuilder _graphBuilder;
        private SurfacePathfinder _pathfinder;
        private PathQueryContext _context;
        private NavigationPathResult _result;

        [SetUp]
        public void SetUp()
        {
            _graphBuilder = new SurfaceGraphBuilder();
            _pathfinder = new SurfacePathfinder();
            _context = new PathQueryContext();
            _result = new NavigationPathResult();
        }

        [Test]
        public void OffMeshLinks_JumpOneWayDropAndTeleport_MatchesDijkstraAndRuntimeToggleUpdatesTopology()
        {
            // Three disconnected platforms: Left [-6..-2, y=0], Center [1..5, y=2], Right [8..12, y=0].
            // Links:
            //   1) Bidirectional Jump: Left (-2.5, 0) <-> Center (1.5, 2)
            //   2) One-way Drop: Center (4.5, 2) -> Right (8.5, 0)
            //   3) Non-metric Teleport: Right (11.5, 0) -> Left (-5.5, 0) with ExplicitCost = 0.5
            List<DirectedSurfaceSpan> spans = BuildThreePlatformSpans();
            RawOffMeshLink2D[] links =
            {
                new RawOffMeshLink2D(
                    sourceId: 101,
                    startPosition: new Vector2(-2.5f, 0f),
                    endPosition: new Vector2(1.5f, 2f),
                    kind: TraversalKind.Jump,
                    isBidirectional: true),
                new RawOffMeshLink2D(
                    sourceId: 102,
                    startPosition: new Vector2(4.5f, 2f),
                    endPosition: new Vector2(8.5f, 0f),
                    kind: TraversalKind.Drop,
                    isBidirectional: false),
                new RawOffMeshLink2D(
                    sourceId: 103,
                    startPosition: new Vector2(11.5f, 0f),
                    endPosition: new Vector2(-5.5f, 0f),
                    kind: TraversalKind.Teleport,
                    isBidirectional: false,
                    explicitCost: 0.5f,
                    isNonMetric: true)
            };

            AgentProfile jumper = new AgentProfile(
                radius: 0.25f,
                height: 0.80f,
                maxGroundSlopeDegrees: 45f,
                traversalCapabilityMask: (uint)(TraversalCapabilities.Jump | TraversalCapabilities.Drop | TraversalCapabilities.Teleport));

            var validation = new List<OffMeshLinkValidationCode>();
            SurfaceGraph graph = _graphBuilder.BuildFromLists(
                spans,
                links,
                jumper,
                SurfaceOrientationMath.DefaultGravityDirection,
                validation);

            SurfaceGraphInvariantAssertions.AssertCsrAndTopologyInvariants(graph, "ThreePlatformsWithLinks");
            Assert.That(graph.LinkCount, Is.EqualTo(3));
            Assert.That(graph.HasActiveNonMetricEdges, Is.True);
            Assert.That(validation.Count, Is.EqualTo(3));
            Assert.That(validation[0], Is.EqualTo(OffMeshLinkValidationCode.Valid));
            Assert.That(validation[1], Is.EqualTo(OffMeshLinkValidationCode.Valid));
            Assert.That(validation[2], Is.EqualTo(OffMeshLinkValidationCode.Valid));

            // 1) Left -> Right via Jump + OneWay Drop: A* matches Dijkstra.
            PathRequest leftToRight = new PathRequest(new Vector2(-4f, 0f), new Vector2(10f, 0f), jumper, maxProjectionDistance: 1.5f);
            AssertMatchesDijkstra(graph, leftToRight, PathStatus.Complete);

            // 2) Right -> Left via Teleport (non-metric shortcut): A* disables heuristic and matches Dijkstra.
            PathRequest rightToLeft = new PathRequest(new Vector2(11f, 0f), new Vector2(-5f, 0f), jumper, maxProjectionDistance: 1.5f);
            AssertMatchesDijkstra(graph, rightToLeft, PathStatus.Complete);
            Assert.That(_result.TotalCost, Is.LessThan(5f), "Non-metric teleport must be selected as optimal shortcut.");

            // 3) Disabling Teleport in O(1) clears HasActiveNonMetricEdges, increments TopologyVersion,
            //    and makes Right -> Left unreachable (because Drop is one-way Center -> Right).
            Assert.That(graph.TryFindLinkBySourceId(103, out int teleportLinkId), Is.True);
            int versionBefore = graph.TopologyVersion;

            Assert.That(graph.SetLinkEnabled(teleportLinkId, false), Is.True);
            Assert.That(graph.TopologyVersion, Is.GreaterThan(versionBefore));
            Assert.That(graph.IsLinkEnabled(teleportLinkId), Is.False);
            Assert.That(graph.HasActiveNonMetricEdges, Is.False);

            AssertMatchesDijkstra(graph, rightToLeft, PathStatus.Unreachable);

            // 4) Re-enabling Teleport restores HasActiveNonMetricEdges and optimal path.
            Assert.That(graph.SetLinkEnabled(teleportLinkId, true), Is.True);
            Assert.That(graph.HasActiveNonMetricEdges, Is.True);
            AssertMatchesDijkstra(graph, rightToLeft, PathStatus.Complete);
        }

        [Test]
        public void OffMeshLinks_CapabilityAndDimensionFilters_BlockIneligibleAgents()
        {
            List<DirectedSurfaceSpan> spans = BuildThreePlatformSpans();
            RawOffMeshLink2D[] links =
            {
                new RawOffMeshLink2D(
                    sourceId: 201,
                    startPosition: new Vector2(-2.5f, 0f),
                    endPosition: new Vector2(1.5f, 2f),
                    kind: TraversalKind.Jump,
                    isBidirectional: true,
                    maxAllowedAgentRadius: 0.40f,
                    maxAllowedAgentHeight: 1.20f)
            };

            AgentProfile groundWalkerNoJump = new AgentProfile(
                radius: 0.30f,
                height: 0.85f,
                traversalCapabilityMask: (uint)(TraversalCapabilities.Drop | TraversalCapabilities.Teleport));

            AgentProfile agileJumper = new AgentProfile(
                radius: 0.25f,
                height: 0.80f,
                traversalCapabilityMask: (uint)(TraversalCapabilities.Jump | TraversalCapabilities.Drop));

            AgentProfile heavyBrute = new AgentProfile(
                radius: 0.55f,
                height: 1.80f,
                traversalCapabilityMask: (uint)TraversalCapabilities.All);

            // Runtime capability filter: graph contains the Jump link, but GroundWalker lacks Jump capability.
            SurfaceGraph walkerGraph = _graphBuilder.BuildFromLists(spans, links, groundWalkerNoJump, SurfaceOrientationMath.DefaultGravityDirection);
            PathRequest walkerJump = new PathRequest(new Vector2(-4f, 0f), new Vector2(3f, 2f), groundWalkerNoJump, maxProjectionDistance: 1.5f);
            AssertMatchesDijkstra(walkerGraph, walkerJump, PathStatus.Unreachable);

            // AgileJumper has Jump capability and fits within MaxAllowedAgentRadius/Height.
            SurfaceGraph jumperGraph = _graphBuilder.BuildFromLists(spans, links, agileJumper, SurfaceOrientationMath.DefaultGravityDirection);
            PathRequest jumperJump = new PathRequest(new Vector2(-4f, 0f), new Vector2(3f, 2f), agileJumper, maxProjectionDistance: 1.5f);
            AssertMatchesDijkstra(jumperGraph, jumperJump, PathStatus.Complete);

            // HeavyBrute exceeds MaxAllowedAgentRadius/Height so the link is filtered out at bake time.
            var bruteValidation = new List<OffMeshLinkValidationCode>();
            SurfaceGraph bruteGraph = _graphBuilder.BuildFromLists(
                spans,
                links,
                heavyBrute,
                SurfaceOrientationMath.DefaultGravityDirection,
                bruteValidation);

            Assert.That(bruteGraph.LinkCount, Is.EqualTo(0));
            Assert.That(bruteValidation[0], Is.EqualTo(OffMeshLinkValidationCode.AgentExceedsSizeLimits));
        }

        [Test]
        public void ParabolicJumpReachabilityValidator_ClearArcVsBlockedCeiling_ReportsExpectedResult()
        {
            AgentProfile jumper = AgentProfile.DefaultAgileJumper;
            JumpReachabilityParams parameters = JumpReachabilityParams.Default;

            JumpValidationResult openGap = ParabolicJumpReachabilityValidator.Shared.ValidateJump(
                new Vector2(0f, 0f),
                new Vector2(3f, 1f),
                ReadOnlySpan<DirectedSurfaceSpan>.Empty,
                jumper,
                parameters);

            Assert.That(openGap.IsReachable, Is.True);
            Assert.That(openGap.RequiredAirTimeSeconds, Is.GreaterThan(0f));

            // Place a solid horizontal blocker directly across the middle of the jump arc at y = 1.5.
            DirectedSurfaceSpan[] ceilingBlocker =
            {
                DirectedSurfaceSpan.Create(0, 1, 0, 0, new Vector2(0.5f, 1.5f), new Vector2(2.5f, 1.5f))
            };

            JumpValidationResult blockedGap = ParabolicJumpReachabilityValidator.Shared.ValidateJump(
                new Vector2(0f, 0f),
                new Vector2(3f, 1f),
                ceilingBlocker,
                jumper,
                parameters);

            Assert.That(blockedGap.IsReachable, Is.False);

            // Target far above ballistic max apex height must be unreachable even with no obstacles.
            JumpValidationResult tooHigh = ParabolicJumpReachabilityValidator.Shared.ValidateJump(
                new Vector2(0f, 0f),
                new Vector2(1f, 20f),
                ReadOnlySpan<DirectedSurfaceSpan>.Empty,
                jumper,
                parameters);

            Assert.That(tooHigh.IsReachable, Is.False);
        }

        private void AssertMatchesDijkstra(SurfaceGraph graph, in PathRequest request, PathStatus expectedStatus)
        {
            DijkstraOracle.Outcome oracle = DijkstraOracle.Solve(graph, request);
            PathStatus actualStatus = _pathfinder.FindPath(graph, request, _context, _result);

            Assert.That(oracle.Status, Is.EqualTo(expectedStatus));
            Assert.That(actualStatus, Is.EqualTo(expectedStatus));

            if (expectedStatus == PathStatus.Complete)
            {
                Assert.That(_result.TotalCost, Is.EqualTo(oracle.OptimalCost).Within(CostTolerance));
            }
        }

        private static List<DirectedSurfaceSpan> BuildThreePlatformSpans()
        {
            RawBoxSource2D[] boxes =
            {
                new RawBoxSource2D(1, new Vector2(4f, 1f), Vector2.zero, Matrix4x4.Translate(new Vector3(-4f, -0.5f, 0f))),
                new RawBoxSource2D(2, new Vector2(4f, 1f), Vector2.zero, Matrix4x4.Translate(new Vector3(3f, 1.5f, 0f))),
                new RawBoxSource2D(3, new Vector2(4f, 1f), Vector2.zero, Matrix4x4.Translate(new Vector3(10f, -0.5f, 0f)))
            };

            var extractor = new GeometryExtractor2D();
            var spans = new List<DirectedSurfaceSpan>();
            extractor.Extract(
                boxes,
                Array.Empty<RawContourSource2D>(),
                GeometryExtractionFilter.Default,
                ContourNormalizationOptions.Default,
                spans);

            return spans;
        }
    }
}
