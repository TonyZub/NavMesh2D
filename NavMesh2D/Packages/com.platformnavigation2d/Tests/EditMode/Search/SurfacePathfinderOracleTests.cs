// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Proves A* optimality, edge policies, partial paths, and fuzz invariants against DijkstraOracle.

using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Core.Profiles;
using PlatformNavigation2D.Core.Search;
using PlatformNavigation2D.Core.Serialization;

namespace PlatformNavigation2D.Tests.EditMode.Search
{
    /// <summary>
    /// EditMode tests proving mathematical optimality and edge-case correctness of
    /// <see cref="SurfacePathfinder"/> (A*) against the independent <see cref="DijkstraOracle"/>.
    /// </summary>
    [TestFixture]
    public sealed class SurfacePathfinderOracleTests
    {
        private const float CostTolerance = 1e-3f;
        private const float PositionTolerance = 1e-3f;
        private const int FuzzSeed = 20260501;
        private const int FuzzQueryCount = 60;

        private SurfacePathfinder _pathfinder;
        private PathQueryContext _context;
        private NavigationPathResult _result;

        [SetUp]
        public void SetUp()
        {
            _pathfinder = new SurfacePathfinder();
            _context = new PathQueryContext();
            _result = new NavigationPathResult();
        }

        [Test]
        public void FindPath_SameSubspanExpensiveAreaWithCheapDetour_FindsOptimalDetourMatchingDijkstra()
        {
            // Area 1 (swamp, cost=10) lies directly between start (1,0) and goal (9,0).
            // A parallel Area 0 (cost=1) bridge at y=0.5 connects (0,0)->(0,0.5)->(10,0.5)->(10,0).
            // Direct cost = 8 * 10 = 80; detour cost = 1*10 + 0.5*1 + 10*1 + 0.5*1 + 1*10 = 31.
            SurfaceGraph graph = BuildExpensiveDirectWithCheapDetourGraph();
            AreaCostTable costs = AreaCostTable.Default.WithAreaCost(areaId: 1, costMultiplier: 10f);
            AgentProfile profile = new AgentProfile(0.3f, 0.85f, areaCosts: costs);
            PathRequest request = new PathRequest(new Vector2(1f, 0f), new Vector2(9f, 0f), profile, maxProjectionDistance: 0.25f);

            DijkstraOracle.Outcome oracle = DijkstraOracle.Solve(graph, request);
            PathStatus status = _pathfinder.FindPath(graph, request, _context, _result);

            Assert.That(oracle.Status, Is.EqualTo(PathStatus.Complete));
            Assert.That(status, Is.EqualTo(PathStatus.Complete));
            Assert.That(_result.TotalCost, Is.EqualTo(oracle.OptimalCost).Within(CostTolerance));
            Assert.That(_result.TotalCost, Is.LessThan(40f), "A* must take the cheap detour instead of the direct swamp span.");
            AssertValidWaypoints(_result);
        }

        [Test]
        public void FindPath_SameSubspanUniformCost_TakesDirectOptimalSegment()
        {
            SurfaceGraph graph = BuildExpensiveDirectWithCheapDetourGraph();
            AgentProfile profile = AgentProfile.DefaultGroundWalker;
            PathRequest request = new PathRequest(new Vector2(2f, 0f), new Vector2(7f, 0f), profile, maxProjectionDistance: 0.25f);

            DijkstraOracle.Outcome oracle = DijkstraOracle.Solve(graph, request);
            PathStatus status = _pathfinder.FindPath(graph, request, _context, _result);

            Assert.That(status, Is.EqualTo(PathStatus.Complete));
            Assert.That(_result.TotalCost, Is.EqualTo(oracle.OptimalCost).Within(CostTolerance));
            Assert.That(_result.TotalCost, Is.EqualTo(5f).Within(CostTolerance));
            Assert.That(_result.WaypointCount, Is.EqualTo(2));
            AssertValidWaypoints(_result);
        }

        [Test]
        public void FindPath_OneWayEdges_RespectsDirectionalityAndMatchesDijkstra()
        {
            // Node 0..1 (left platform) -> ONE-WAY edge -> Node 2..3 (right platform).
            SurfaceGraph graph = BuildOneWayDropBridgeGraph();
            AgentProfile profile = AgentProfile.DefaultGroundWalker;

            PathRequest forward = new PathRequest(new Vector2(1f, 2f), new Vector2(8f, 0f), profile, maxProjectionDistance: 1f);
            DijkstraOracle.Outcome oracleForward = DijkstraOracle.Solve(graph, forward);
            PathStatus forwardStatus = _pathfinder.FindPath(graph, forward, _context, _result);

            Assert.That(oracleForward.Status, Is.EqualTo(PathStatus.Complete));
            Assert.That(forwardStatus, Is.EqualTo(PathStatus.Complete));
            Assert.That(_result.TotalCost, Is.EqualTo(oracleForward.OptimalCost).Within(CostTolerance));
            AssertValidWaypoints(_result);

            // Reverse direction must be unreachable because the bridge edge is one-way.
            PathRequest reverse = new PathRequest(new Vector2(8f, 0f), new Vector2(1f, 2f), profile, maxProjectionDistance: 1f);
            DijkstraOracle.Outcome oracleReverse = DijkstraOracle.Solve(graph, reverse);
            PathStatus reverseStatus = _pathfinder.FindPath(graph, reverse, _context, _result);

            Assert.That(oracleReverse.Status, Is.EqualTo(PathStatus.Unreachable));
            Assert.That(reverseStatus, Is.EqualTo(PathStatus.Unreachable));
            Assert.That(_result.WaypointCount, Is.EqualTo(0));
        }

        [Test]
        public void FindPath_NonMetricTeleportEdge_DisablesHeuristicAndMatchesDijkstra()
        {
            // Two distant platforms connected by a cheap non-metric teleport edge (BaseDistance = 0.5 < Euclidean 50).
            SurfaceGraph graph = BuildTeleportGraph();
            AgentProfile profile = AgentProfile.DefaultGroundWalker;
            PathRequest request = new PathRequest(new Vector2(1f, 0f), new Vector2(51f, 0f), profile, maxProjectionDistance: 1f);

            DijkstraOracle.Outcome oracle = DijkstraOracle.Solve(graph, request);
            PathStatus status = _pathfinder.FindPath(graph, request, _context, _result);

            Assert.That(graph.HasNonMetricEdges, Is.True);
            Assert.That(oracle.Status, Is.EqualTo(PathStatus.Complete));
            Assert.That(status, Is.EqualTo(PathStatus.Complete));
            Assert.That(_result.TotalCost, Is.EqualTo(oracle.OptimalCost).Within(CostTolerance));
            AssertValidWaypoints(_result);
        }

        [Test]
        public void FindPath_UnreachableIsland_ReturnsUnreachableOrClosestPartialPath()
        {
            SurfaceGraph graph = BuildTwoDisconnectedIslandsGraph();
            AgentProfile profile = AgentProfile.DefaultGroundWalker;

            PathRequest strictRequest = new PathRequest(
                new Vector2(0.5f, 0f),
                new Vector2(20f, 0f),
                profile,
                maxProjectionDistance: 1f,
                allowPartialPath: false);

            PathStatus strictStatus = _pathfinder.FindPath(graph, strictRequest, _context, _result);
            Assert.That(strictStatus, Is.EqualTo(PathStatus.Unreachable));
            Assert.That(_result.WaypointCount, Is.EqualTo(0));

            PathRequest partialRequest = new PathRequest(
                new Vector2(0.5f, 0f),
                new Vector2(20f, 0f),
                profile,
                maxProjectionDistance: 1f,
                allowPartialPath: true);

            PathStatus partialStatus = _pathfinder.FindPath(graph, partialRequest, _context, _result);
            Assert.That(partialStatus, Is.EqualTo(PathStatus.Partial));
            Assert.That(_result.WaypointCount, Is.GreaterThanOrEqualTo(2));
            Assert.That(_result.GetWaypoint(_result.WaypointCount - 1).Position.x, Is.EqualTo(4f).Within(PositionTolerance));
            AssertValidWaypoints(_result);
        }

        [Test]
        public void FindPath_InvalidInputsAndNodeBudget_ReturnsExpectedStatuses()
        {
            SurfaceGraph graph = BuildTwoDisconnectedIslandsGraph();
            AgentProfile profile = AgentProfile.DefaultGroundWalker;

            PathRequest request = new PathRequest(new Vector2(1f, 0f), new Vector2(3f, 0f), profile, maxProjectionDistance: 1f);
            Assert.That(_pathfinder.FindPath(null, request, _context, _result), Is.EqualTo(PathStatus.InvalidGraph));

            PathRequest badStart = new PathRequest(new Vector2(-50f, 50f), new Vector2(3f, 0f), profile, maxProjectionDistance: 1f);
            Assert.That(_pathfinder.FindPath(graph, badStart, _context, _result), Is.EqualTo(PathStatus.InvalidStart));

            PathRequest badGoal = new PathRequest(new Vector2(1f, 0f), new Vector2(50f, 50f), profile, maxProjectionDistance: 1f);
            Assert.That(_pathfinder.FindPath(graph, badGoal, _context, _result), Is.EqualTo(PathStatus.InvalidGoal));

            // AreaMask excluding area 0 makes all surfaces invalid for projection.
            PathRequest excludedArea = new PathRequest(new Vector2(1f, 0f), new Vector2(3f, 0f), profile, areaMask: 1 << 5, maxProjectionDistance: 1f);
            Assert.That(_pathfinder.FindPath(graph, excludedArea, _context, _result), Is.EqualTo(PathStatus.InvalidStart));
        }

        [Test]
        public void FindPath_DeterministicFuzzMultiAreaGridGraphs_AlwaysMatchesDijkstraOptimalCost()
        {
            var random = new System.Random(FuzzSeed);
            SurfaceGraph graph = BuildSyntheticFuzzGraph(random, columns: 8, rows: 5);

            for (int queryIndex = 0; queryIndex < FuzzQueryCount; queryIndex++)
            {
                string context = "seed=" + FuzzSeed + ", query=" + queryIndex;

                float area1Cost = 1f + (float)(random.NextDouble() * 6.0);
                float area2Cost = 0.5f + (float)(random.NextDouble() * 4.0);
                AreaCostTable costs = AreaCostTable.Default
                    .WithAreaCost(1, area1Cost)
                    .WithAreaCost(2, area2Cost);

                int areaMask = (queryIndex % 7 == 0)
                    ? (1 << 0) | (1 << 1)
                    : (1 << 0) | (1 << 1) | (1 << 2);

                AgentProfile profile = new AgentProfile(0.3f, 0.85f, areaMask: areaMask, areaCosts: costs);

                int startSubspanId = random.Next(0, graph.SubspanCount);
                int goalSubspanId = random.Next(0, graph.SubspanCount);
                Vector2 startPos = SampleSubspanPoint(graph, startSubspanId, (float)random.NextDouble());
                Vector2 goalPos = SampleSubspanPoint(graph, goalSubspanId, (float)random.NextDouble());

                PathRequest request = new PathRequest(startPos, goalPos, profile, areaMask, maxProjectionDistance: 1.5f);

                DijkstraOracle.Outcome oracle = DijkstraOracle.Solve(graph, request);
                PathStatus status = _pathfinder.FindPath(graph, request, _context, _result);

                Assert.That(status, Is.EqualTo(oracle.Status), context);

                if (status == PathStatus.Complete)
                {
                    Assert.That(
                        _result.TotalCost,
                        Is.EqualTo(oracle.OptimalCost).Within(CostTolerance),
                        context + " (A* cost diverged from Dijkstra optimal cost)");
                    Assert.That(
                        _result.ExpandedNodes,
                        Is.LessThanOrEqualTo(oracle.ExpandedNodes + 1),
                        context + " (admissible A* should not expand significantly more nodes than Dijkstra)");
                    AssertValidWaypoints(_result, context);
                }
            }
        }

        private static void AssertValidWaypoints(NavigationPathResult result, string context = null)
        {
            Assert.That(result.WaypointCount, Is.GreaterThanOrEqualTo(1), context);
            Assert.That(result.TotalDistance, Is.GreaterThanOrEqualTo(0f), context);
            Assert.That(result.TotalCost, Is.GreaterThanOrEqualTo(0f), context);
            Assert.That(float.IsNaN(result.TotalCost) || float.IsInfinity(result.TotalCost), Is.False, context);

            for (int i = 0; i < result.WaypointCount; i++)
            {
                PathWaypoint waypoint = result.GetWaypoint(i);
                Assert.That(float.IsNaN(waypoint.Position.x) || float.IsInfinity(waypoint.Position.x), Is.False, context);
                Assert.That(float.IsNaN(waypoint.Position.y) || float.IsInfinity(waypoint.Position.y), Is.False, context);
                Assert.That(Mathf.Abs(waypoint.OutwardNormal.magnitude - 1f), Is.LessThanOrEqualTo(1e-3f), context);
            }
        }

        private static Vector2 SampleSubspanPoint(SurfaceGraph graph, int subspanId, float localFraction)
        {
            WalkableSubspan subspan = graph.GetSubspan(subspanId);
            DirectedSurfaceSpan span = graph.GetSpan(subspan.SpanId);
            float t = Mathf.Lerp(subspan.StartT, subspan.EndT, localFraction);
            return span.EvaluatePoint(t);
        }

        private static SurfaceGraph BuildExpensiveDirectWithCheapDetourGraph()
        {
            DirectedSurfaceSpan[] spans =
            {
                DirectedSurfaceSpan.Create(0, 1, 0, 0, new Vector2(10f, 0f), new Vector2(0f, 0f), areaId: 1),
                DirectedSurfaceSpan.Create(1, 2, 1, 0, new Vector2(10f, 0.5f), new Vector2(0f, 0.5f), areaId: 0)
            };

            WalkableSubspan[] subspans =
            {
                new WalkableSubspan(0, 0, 0f, 1f, 0, 1, 10f, 1, SurfaceSpanFlags.None),
                new WalkableSubspan(1, 1, 0f, 1f, 2, 3, 10f, 0, SurfaceSpanFlags.None)
            };

            SurfaceNode[] nodes =
            {
                new SurfaceNode(0, 0, 0, 0f, new Vector2(10f, 0f), Vector2.up, 1),
                new SurfaceNode(1, 0, 0, 1f, new Vector2(0f, 0f), Vector2.up, 1),
                new SurfaceNode(2, 1, 1, 0f, new Vector2(10f, 0.5f), Vector2.up, 0),
                new SurfaceNode(3, 1, 1, 1f, new Vector2(0f, 0.5f), Vector2.up, 0)
            };

            var edges = new List<GraphEdge>
            {
                // Bidirectional along swamp (area 1) and bridge (area 0)
                new GraphEdge(0, 1, 0, 10f, 1f, TraversalKind.Walk, 0U, 1, isOneWay: false),
                new GraphEdge(1, 0, 0, 10f, 1f, TraversalKind.Walk, 0U, 1, isOneWay: false),
                new GraphEdge(2, 3, 1, 10f, 1f, TraversalKind.Walk, 0U, 0, isOneWay: false),
                new GraphEdge(3, 2, 1, 10f, 1f, TraversalKind.Walk, 0U, 0, isOneWay: false),
                // Step connectors on both ends (area 0, distance 0.5)
                new GraphEdge(0, 2, -1, 0.5f, 1f, TraversalKind.Step, 0U, 0, isOneWay: false),
                new GraphEdge(2, 0, -1, 0.5f, 1f, TraversalKind.Step, 0U, 0, isOneWay: false),
                new GraphEdge(1, 3, -1, 0.5f, 1f, TraversalKind.Step, 0U, 0, isOneWay: false),
                new GraphEdge(3, 1, -1, 0.5f, 1f, TraversalKind.Step, 0U, 0, isOneWay: false)
            };

            return CreateCsrGraph(spans, subspans, nodes, edges, hasNonMetricEdges: false);
        }

        private static SurfaceGraph BuildOneWayDropBridgeGraph()
        {
            DirectedSurfaceSpan[] spans =
            {
                DirectedSurfaceSpan.Create(0, 1, 0, 0, new Vector2(4f, 2f), new Vector2(0f, 2f), areaId: 0),
                DirectedSurfaceSpan.Create(1, 2, 1, 0, new Vector2(10f, 0f), new Vector2(6f, 0f), areaId: 0)
            };

            WalkableSubspan[] subspans =
            {
                new WalkableSubspan(0, 0, 0f, 1f, 0, 1, 10f, 0, SurfaceSpanFlags.None),
                new WalkableSubspan(1, 1, 0f, 1f, 2, 3, 10f, 0, SurfaceSpanFlags.None)
            };

            SurfaceNode[] nodes =
            {
                new SurfaceNode(0, 0, 0, 0f, new Vector2(4f, 2f), Vector2.up, 0),
                new SurfaceNode(1, 0, 0, 1f, new Vector2(0f, 2f), Vector2.up, 0),
                new SurfaceNode(2, 1, 1, 0f, new Vector2(10f, 0f), Vector2.up, 0),
                new SurfaceNode(3, 1, 1, 1f, new Vector2(6f, 0f), Vector2.up, 0)
            };

            float dropDistance = Vector2.Distance(nodes[0].Position, nodes[3].Position);
            var edges = new List<GraphEdge>
            {
                new GraphEdge(0, 1, 0, 4f, 1f, TraversalKind.Walk, 0U, 0, isOneWay: false),
                new GraphEdge(1, 0, 0, 4f, 1f, TraversalKind.Walk, 0U, 0, isOneWay: false),
                new GraphEdge(2, 3, 1, 4f, 1f, TraversalKind.Walk, 0U, 0, isOneWay: false),
                new GraphEdge(3, 2, 1, 4f, 1f, TraversalKind.Walk, 0U, 0, isOneWay: false),
                // One-way drop from node 0 (4,2) -> node 3 (6,0)
                new GraphEdge(0, 3, -1, dropDistance, 1.2f, TraversalKind.Drop, 0U, 0, isOneWay: true)
            };

            return CreateCsrGraph(spans, subspans, nodes, edges, hasNonMetricEdges: false);
        }

        private static SurfaceGraph BuildTeleportGraph()
        {
            DirectedSurfaceSpan[] spans =
            {
                DirectedSurfaceSpan.Create(0, 1, 0, 0, new Vector2(4f, 0f), new Vector2(0f, 0f), areaId: 0),
                DirectedSurfaceSpan.Create(1, 2, 1, 0, new Vector2(54f, 0f), new Vector2(50f, 0f), areaId: 0)
            };

            WalkableSubspan[] subspans =
            {
                new WalkableSubspan(0, 0, 0f, 1f, 0, 1, 10f, 0, SurfaceSpanFlags.None),
                new WalkableSubspan(1, 1, 0f, 1f, 2, 3, 10f, 0, SurfaceSpanFlags.None)
            };

            SurfaceNode[] nodes =
            {
                new SurfaceNode(0, 0, 0, 0f, new Vector2(4f, 0f), Vector2.up, 0),
                new SurfaceNode(1, 0, 0, 1f, new Vector2(0f, 0f), Vector2.up, 0),
                new SurfaceNode(2, 1, 1, 0f, new Vector2(54f, 0f), Vector2.up, 0),
                new SurfaceNode(3, 1, 1, 1f, new Vector2(50f, 0f), Vector2.up, 0)
            };

            var edges = new List<GraphEdge>
            {
                new GraphEdge(0, 1, 0, 4f, 1f, TraversalKind.Walk, 0U, 0, isOneWay: false),
                new GraphEdge(1, 0, 0, 4f, 1f, TraversalKind.Walk, 0U, 0, isOneWay: false),
                new GraphEdge(2, 3, 1, 4f, 1f, TraversalKind.Walk, 0U, 0, isOneWay: false),
                new GraphEdge(3, 2, 1, 4f, 1f, TraversalKind.Walk, 0U, 0, isOneWay: false),
                new GraphEdge(0, 3, -1, 0.5f, 1f, TraversalKind.Teleport, 0U, 0, isOneWay: false),
                new GraphEdge(3, 0, -1, 0.5f, 1f, TraversalKind.Teleport, 0U, 0, isOneWay: false)
            };

            return CreateCsrGraph(spans, subspans, nodes, edges, hasNonMetricEdges: true);
        }

        private static SurfaceGraph BuildTwoDisconnectedIslandsGraph()
        {
            DirectedSurfaceSpan[] spans =
            {
                DirectedSurfaceSpan.Create(0, 1, 0, 0, new Vector2(4f, 0f), new Vector2(0f, 0f), areaId: 0),
                DirectedSurfaceSpan.Create(1, 2, 1, 0, new Vector2(24f, 0f), new Vector2(18f, 0f), areaId: 0)
            };

            WalkableSubspan[] subspans =
            {
                new WalkableSubspan(0, 0, 0f, 1f, 0, 1, 10f, 0, SurfaceSpanFlags.None),
                new WalkableSubspan(1, 1, 0f, 1f, 2, 3, 10f, 0, SurfaceSpanFlags.None)
            };

            SurfaceNode[] nodes =
            {
                new SurfaceNode(0, 0, 0, 0f, new Vector2(4f, 0f), Vector2.up, 0),
                new SurfaceNode(1, 0, 0, 1f, new Vector2(0f, 0f), Vector2.up, 0),
                new SurfaceNode(2, 1, 1, 0f, new Vector2(24f, 0f), Vector2.up, 0),
                new SurfaceNode(3, 1, 1, 1f, new Vector2(18f, 0f), Vector2.up, 0)
            };

            var edges = new List<GraphEdge>
            {
                new GraphEdge(0, 1, 0, 4f, 1f, TraversalKind.Walk, 0U, 0, isOneWay: false),
                new GraphEdge(1, 0, 0, 4f, 1f, TraversalKind.Walk, 0U, 0, isOneWay: false),
                new GraphEdge(2, 3, 1, 6f, 1f, TraversalKind.Walk, 0U, 0, isOneWay: false),
                new GraphEdge(3, 2, 1, 6f, 1f, TraversalKind.Walk, 0U, 0, isOneWay: false)
            };

            return CreateCsrGraph(spans, subspans, nodes, edges, hasNonMetricEdges: false);
        }

        private static SurfaceGraph BuildSyntheticFuzzGraph(System.Random random, int columns, int rows)
        {
            int segmentCount = columns * rows;
            DirectedSurfaceSpan[] spans = new DirectedSurfaceSpan[segmentCount];
            WalkableSubspan[] subspans = new WalkableSubspan[segmentCount];
            SurfaceNode[] nodes = new SurfaceNode[segmentCount * 2];
            var edges = new List<GraphEdge>(segmentCount * 6);

            const float cellWidth = 4f;
            const float cellHeight = 2.5f;

            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < columns; c++)
                {
                    int id = (r * columns) + c;
                    byte areaId = (byte)(random.Next(0, 3));
                    float x0 = c * cellWidth;
                    float x1 = x0 + 3.2f;
                    float y = r * cellHeight;

                    // Horizontal floor: Start=(x1,y) -> End=(x0,y) gives OutwardNormal=(0,+1).
                    spans[id] = DirectedSurfaceSpan.Create(id, id + 1, id, 0, new Vector2(x1, y), new Vector2(x0, y), areaId);

                    int startNodeId = id * 2;
                    int endNodeId = startNodeId + 1;
                    subspans[id] = new WalkableSubspan(id, id, 0f, 1f, startNodeId, endNodeId, 2f, areaId, SurfaceSpanFlags.None);
                    nodes[startNodeId] = new SurfaceNode(startNodeId, id, id, 0f, new Vector2(x1, y), Vector2.up, areaId);
                    nodes[endNodeId] = new SurfaceNode(endNodeId, id, id, 1f, new Vector2(x0, y), Vector2.up, areaId);

                    float length = spans[id].Length;
                    edges.Add(new GraphEdge(startNodeId, endNodeId, id, length, 1f, TraversalKind.Walk, 0U, areaId, isOneWay: false));
                    edges.Add(new GraphEdge(endNodeId, startNodeId, id, length, 1f, TraversalKind.Walk, 0U, areaId, isOneWay: false));
                }
            }

            // Connect horizontal neighbors and random vertical/one-way links with metric costs (>= Euclidean).
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < columns; c++)
                {
                    int id = (r * columns) + c;
                    int rightNode = id * 2;

                    if (c + 1 < columns && random.NextDouble() < 0.85)
                    {
                        int nextId = (r * columns) + (c + 1);
                        int nextLeftNode = (nextId * 2) + 1;
                        float d = Vector2.Distance(nodes[rightNode].Position, nodes[nextLeftNode].Position);
                        float mult = 1f + (float)(random.NextDouble() * 0.5);
                        byte edgeArea = nodes[nextLeftNode].AreaId;
                        bool oneWay = random.NextDouble() < 0.2;

                        edges.Add(new GraphEdge(rightNode, nextLeftNode, -1, d, mult, TraversalKind.Step, 0U, edgeArea, oneWay));
                        if (!oneWay)
                        {
                            edges.Add(new GraphEdge(nextLeftNode, rightNode, -1, d, mult, TraversalKind.Step, 0U, edgeArea, isOneWay: false));
                        }
                    }

                    if (r + 1 < rows && random.NextDouble() < 0.55)
                    {
                        int upperId = ((r + 1) * columns) + c;
                        int upperNode = upperId * 2;
                        float d = Vector2.Distance(nodes[rightNode].Position, nodes[upperNode].Position);
                        float mult = 1f + (float)(random.NextDouble() * 1.0);
                        byte edgeArea = nodes[upperNode].AreaId;
                        bool isDisabled = random.NextDouble() < 0.1;

                        edges.Add(new GraphEdge(rightNode, upperNode, -1, d, mult, TraversalKind.Climb, 0U, edgeArea, isOneWay: false, isEnabled: !isDisabled));
                        edges.Add(new GraphEdge(upperNode, rightNode, -1, d, mult, TraversalKind.Drop, 0U, edgeArea, isOneWay: false, isEnabled: !isDisabled));
                    }
                }
            }

            return CreateCsrGraph(spans, subspans, nodes, edges, hasNonMetricEdges: false);
        }

        private static SurfaceGraph CreateCsrGraph(
            DirectedSurfaceSpan[] spans,
            WalkableSubspan[] subspans,
            SurfaceNode[] nodes,
            List<GraphEdge> unsortedEdges,
            bool hasNonMetricEdges)
        {
            int nodeCount = nodes.Length;
            int[] counts = new int[nodeCount];
            for (int i = 0; i < unsortedEdges.Count; i++)
            {
                counts[unsortedEdges[i].FromNodeId]++;
            }

            int[] offsets = new int[nodeCount + 1];
            for (int i = 0; i < nodeCount; i++)
            {
                offsets[i + 1] = offsets[i] + counts[i];
            }

            GraphEdge[] csrEdges = new GraphEdge[unsortedEdges.Count];
            int[] cursors = new int[nodeCount];
            Array.Copy(offsets, cursors, nodeCount);

            for (int i = 0; i < unsortedEdges.Count; i++)
            {
                GraphEdge edge = unsortedEdges[i];
                csrEdges[cursors[edge.FromNodeId]++] = edge;
            }

            UniformGrid2D grid = UniformGrid2D.Build(spans, subspans, desiredCellSize: 2f);

            return new SurfaceGraph(
                AgentProfile.DefaultGroundWalker.ComputeBakeProfileHash(),
                SurfaceOrientationMath.DefaultGravityDirection,
                grid.Bounds,
                hasNonMetricEdges,
                spans,
                subspans,
                nodes,
                offsets,
                csrEdges,
                grid);
        }
    }
}
