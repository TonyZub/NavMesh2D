// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Independent reference Dijkstra oracle verifying mathematical optimality of A* path costs.

using System;
using UnityEngine;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Core.Profiles;
using PlatformNavigation2D.Core.Search;

namespace PlatformNavigation2D.Tests.EditMode.Search
{
    /// <summary>
    /// Independent, intentionally simple O(V^2) Dijkstra reference solver over <see cref="SurfaceGraph"/>
    /// used as an oracle to prove cost optimality of <see cref="SurfacePathfinder"/> (see ADR-005).
    /// </summary>
    public static class DijkstraOracle
    {
        /// <summary>
        /// Computes the exact minimum-cost path outcome for <paramref name="request"/> on
        /// <paramref name="graph"/> without any heuristic or shared code with <see cref="SurfacePathfinder"/>.
        /// </summary>
        /// <param name="graph">Target surface graph.</param>
        /// <param name="request">Pathfinding request specifying start, goal, area mask, and costs.</param>
        /// <returns>Exact reference reachability and optimal cost.</returns>
        public static Outcome Solve(SurfaceGraph graph, in PathRequest request)
        {
            if (graph == null || graph.NodeCount == 0 || graph.SubspanCount == 0)
            {
                return new Outcome(PathStatus.InvalidGraph, 0f, 0);
            }

            if (!graph.TryFindNearestSurfacePoint(
                request.Start,
                request.MaxProjectionDistance,
                request.AreaMask,
                out SurfacePoint startHit))
            {
                return new Outcome(PathStatus.InvalidStart, 0f, 0);
            }

            if (!graph.TryFindNearestSurfacePoint(
                request.Goal,
                request.MaxProjectionDistance,
                request.AreaMask,
                out SurfacePoint goalHit))
            {
                return new Outcome(PathStatus.InvalidGoal, 0f, 0);
            }

            int nodeCount = graph.NodeCount;
            int virtualStart = nodeCount;
            int virtualGoal = nodeCount + 1;
            int totalNodes = nodeCount + 2;

            double[] dist = new double[totalNodes];
            bool[] settled = new bool[totalNodes];
            for (int i = 0; i < totalNodes; i++)
            {
                dist[i] = double.PositiveInfinity;
            }

            dist[virtualStart] = 0.0;

            AgentProfile profile = request.Profile;
            int areaMask = request.AreaMask;
            WalkableSubspan startSubspan = graph.GetSubspan(startHit.SubspanId);
            WalkableSubspan goalSubspan = graph.GetSubspan(goalHit.SubspanId);
            double startAreaCost = profile.GetAreaCostMultiplier(startHit.AreaId);
            double goalAreaCost = profile.GetAreaCostMultiplier(goalHit.AreaId);

            int expandedCount = 0;

            while (true)
            {
                int current = SelectUnsettledMinimum(dist, settled);
                if (current < 0)
                {
                    break;
                }

                settled[current] = true;
                if (current == virtualGoal)
                {
                    return new Outcome(PathStatus.Complete, (float)dist[virtualGoal], expandedCount);
                }

                expandedCount++;
                double currentDist = dist[current];

                if (current == virtualStart)
                {
                    RelaxVirtualStart(
                        graph,
                        startHit,
                        goalHit,
                        startSubspan,
                        startAreaCost,
                        virtualGoal,
                        dist);
                    continue;
                }

                SurfaceNode node = graph.GetNode(current);
                if (node.SubspanId == goalHit.SubspanId)
                {
                    double toGoal = Vector2.Distance(node.Position, goalHit.Position) * goalAreaCost;
                    Relax(dist, virtualGoal, currentDist + toGoal);
                }

                graph.GetNodeEdgeRange(current, out int edgeStart, out int edgeCount);
                for (int i = 0; i < edgeCount; i++)
                {
                    GraphEdge edge = graph.GetEdge(edgeStart + i);
                    if (!graph.IsEdgeTraversable(edge))
                    {
                        continue;
                    }

                    if ((areaMask & (1 << edge.AreaId)) == 0)
                    {
                        continue;
                    }

                    if (edge.CapabilityMask != 0U
                        && (profile.TraversalCapabilityMask & edge.CapabilityMask) != edge.CapabilityMask)
                    {
                        continue;
                    }

                    double edgeCost = (double)edge.BaseDistance
                        * edge.CostMultiplier
                        * profile.GetAreaCostMultiplier(edge.AreaId);
                    Relax(dist, edge.ToNodeId, currentDist + edgeCost);
                }
            }

            return new Outcome(PathStatus.Unreachable, 0f, expandedCount);
        }

        /// <summary>
        /// Computes the exact minimum-cost path outcome for <paramref name="request"/> across a composite
        /// multi-island <see cref="DynamicNavigationWorld"/> without any heuristic or shared search code
        /// with <see cref="SurfacePathfinder"/> (see ADR-005 and ADR-007).
        /// </summary>
        /// <param name="world">Composite dynamic navigation world (must be flushed).</param>
        /// <param name="request">Pathfinding request specifying world-space start, goal, area mask, and costs.</param>
        /// <param name="allowDynamicBridges">Whether dynamic inter-island bridge and transit edges are traversable.</param>
        /// <returns>Exact reference reachability and optimal cost.</returns>
        public static Outcome Solve(
            DynamicNavigationWorld world,
            in PathRequest request,
            bool allowDynamicBridges = true)
        {
            if (world == null || world.IslandCount == 0 || world.TotalNodeCount == 0)
            {
                return new Outcome(PathStatus.InvalidGraph, 0f, 0);
            }

            if (!world.TryFindNearestSurfacePoint(
                request.Start,
                request.MaxProjectionDistance,
                request.AreaMask,
                out WorldSurfacePoint startHit))
            {
                return new Outcome(PathStatus.InvalidStart, 0f, 0);
            }

            if (!world.TryFindNearestSurfacePoint(
                request.Goal,
                request.MaxProjectionDistance,
                request.AreaMask,
                out WorldSurfacePoint goalHit))
            {
                return new Outcome(PathStatus.InvalidGoal, 0f, 0);
            }

            int totalGraphNodes = world.TotalNodeCount;
            int virtualStart = totalGraphNodes;
            int virtualGoal = totalGraphNodes + 1;
            int totalNodes = totalGraphNodes + 2;

            double[] dist = new double[totalNodes];
            bool[] settled = new bool[totalNodes];
            for (int i = 0; i < totalNodes; i++)
            {
                dist[i] = double.PositiveInfinity;
            }

            dist[virtualStart] = 0.0;

            AgentProfile profile = request.Profile;
            int areaMask = request.AreaMask;
            double startAreaCost = profile.GetAreaCostMultiplier(startHit.LocalPoint.AreaId);
            double goalAreaCost = profile.GetAreaCostMultiplier(goalHit.LocalPoint.AreaId);

            bool startSubspanBlocked = world.TryGetIsland(startHit.IslandId, out NavigationIsland startIsland)
                && startIsland.GetSubspanBlockCount(startHit.LocalPoint.SubspanId) > 0;
            bool goalSubspanBlocked = world.TryGetIsland(goalHit.IslandId, out NavigationIsland goalIsland)
                && goalIsland.GetSubspanBlockCount(goalHit.LocalPoint.SubspanId) > 0;

            int expandedCount = 0;

            while (true)
            {
                int current = SelectUnsettledMinimum(dist, settled);
                if (current < 0)
                {
                    break;
                }

                settled[current] = true;
                if (current == virtualGoal)
                {
                    return new Outcome(PathStatus.Complete, (float)dist[virtualGoal], expandedCount);
                }

                expandedCount++;
                double currentDist = dist[current];

                if (current == virtualStart)
                {
                    RelaxWorldVirtualStart(
                        world,
                        startHit,
                        goalHit,
                        startSubspanBlocked,
                        startAreaCost,
                        virtualGoal,
                        dist);
                    continue;
                }

                RelaxWorldNodeToGoalIfOnGoalSubspan(
                    world,
                    current,
                    currentDist,
                    goalHit,
                    goalSubspanBlocked,
                    goalAreaCost,
                    virtualGoal,
                    dist);

                RelaxWorldOutgoingEdges(
                    world,
                    current,
                    currentDist,
                    profile,
                    areaMask,
                    allowDynamicBridges,
                    dist);
            }

            return new Outcome(PathStatus.Unreachable, 0f, expandedCount);
        }

        private static void RelaxWorldVirtualStart(
            DynamicNavigationWorld world,
            in WorldSurfacePoint startHit,
            in WorldSurfacePoint goalHit,
            bool startSubspanBlocked,
            double startAreaCost,
            int virtualGoal,
            double[] dist)
        {
            int startIslandId = startHit.IslandId;
            int startSubspanId = startHit.LocalPoint.SubspanId;
            byte startAreaId = startHit.LocalPoint.AreaId;
            int totalGraphNodes = world.TotalNodeCount;

            for (int globalNodeId = 0; globalNodeId < totalGraphNodes; globalNodeId++)
            {
                if (!world.TryGetGlobalNodeInfo(
                    globalNodeId,
                    out int islandId,
                    out _,
                    out _,
                    out int subspanId,
                    out _,
                    out _,
                    out _,
                    out _))
                {
                    continue;
                }

                if (islandId != startIslandId || subspanId != startSubspanId)
                {
                    continue;
                }

                Vector2 nodeWorldPos = world.GetGlobalNodeWorldPosition(globalNodeId);
                if (startSubspanBlocked
                    && world.IsSegmentBlockedByActiveObstacleForArea(
                        startHit.WorldPosition,
                        nodeWorldPos,
                        startAreaId))
                {
                    continue;
                }

                double toNode = Vector2.Distance(startHit.WorldPosition, nodeWorldPos) * startAreaCost;
                Relax(dist, globalNodeId, toNode);
            }

            if (startIslandId == goalHit.IslandId && startSubspanId == goalHit.LocalPoint.SubspanId)
            {
                bool directBlocked = startSubspanBlocked
                    && world.IsSegmentBlockedByActiveObstacleForArea(
                        startHit.WorldPosition,
                        goalHit.WorldPosition,
                        startAreaId);

                if (!directBlocked)
                {
                    double directCost = Vector2.Distance(startHit.WorldPosition, goalHit.WorldPosition)
                        * startAreaCost;
                    Relax(dist, virtualGoal, directCost);
                }
            }
        }

        private static void RelaxWorldNodeToGoalIfOnGoalSubspan(
            DynamicNavigationWorld world,
            int globalNodeId,
            double currentDist,
            in WorldSurfacePoint goalHit,
            bool goalSubspanBlocked,
            double goalAreaCost,
            int virtualGoal,
            double[] dist)
        {
            if (!world.TryGetGlobalNodeInfo(
                globalNodeId,
                out int islandId,
                out _,
                out _,
                out int subspanId,
                out _,
                out _,
                out _,
                out _))
            {
                return;
            }

            if (islandId != goalHit.IslandId || subspanId != goalHit.LocalPoint.SubspanId)
            {
                return;
            }

            Vector2 nodeWorldPos = world.GetGlobalNodeWorldPosition(globalNodeId);
            if (goalSubspanBlocked
                && world.IsSegmentBlockedByActiveObstacleForArea(
                    nodeWorldPos,
                    goalHit.WorldPosition,
                    goalHit.LocalPoint.AreaId))
            {
                return;
            }

            double toGoal = Vector2.Distance(nodeWorldPos, goalHit.WorldPosition) * goalAreaCost;
            Relax(dist, virtualGoal, currentDist + toGoal);
        }

        private static void RelaxWorldOutgoingEdges(
            DynamicNavigationWorld world,
            int currentGlobalNodeId,
            double currentDist,
            in AgentProfile profile,
            int areaMask,
            bool allowDynamicBridges,
            double[] dist)
        {
            if (currentGlobalNodeId < world.BaseNodeCount
                && world.TryResolveBaseNode(currentGlobalNodeId, out NavigationIsland island, out int localNodeId)
                && island.IsActive)
            {
                SurfaceGraph graph = island.LocalGraph;
                int globalOffset = island.GlobalNodeOffset;
                graph.GetNodeEdgeRange(localNodeId, out int edgeStart, out int edgeCount);

                for (int i = 0; i < edgeCount; i++)
                {
                    int edgeIndex = edgeStart + i;
                    if (!island.IsLocalEdgeTraversable(edgeIndex))
                    {
                        continue;
                    }

                    GraphEdge edge = graph.GetEdge(edgeIndex);
                    if ((areaMask & (1 << edge.AreaId)) == 0)
                    {
                        continue;
                    }

                    if (edge.CapabilityMask != 0U
                        && (profile.TraversalCapabilityMask & edge.CapabilityMask) != edge.CapabilityMask)
                    {
                        continue;
                    }

                    double edgeCost = (double)edge.BaseDistance
                        * edge.CostMultiplier
                        * profile.GetAreaCostMultiplier(edge.AreaId);
                    Relax(dist, globalOffset + edge.ToNodeId, currentDist + edgeCost);
                }
            }

            if (!allowDynamicBridges)
            {
                return;
            }

            world.GetDynamicBridgeEdgeRange(currentGlobalNodeId, out int bridgeStart, out int bridgeCount);
            for (int i = 0; i < bridgeCount; i++)
            {
                DynamicBridgeEdge bridge = world.GetDynamicBridgeEdge(bridgeStart + i);
                if (bridge.IsBlocked
                    || (areaMask & (1 << bridge.AreaId)) == 0
                    || !world.IsIslandActive(bridge.ToIslandId))
                {
                    continue;
                }

                if (bridge.CapabilityMask != 0U
                    && (profile.TraversalCapabilityMask & bridge.CapabilityMask) != bridge.CapabilityMask)
                {
                    continue;
                }

                double bridgeCost = (double)bridge.BaseDistance
                    * bridge.CostMultiplier
                    * profile.GetAreaCostMultiplier(bridge.AreaId);
                Relax(dist, bridge.ToGlobalNodeId, currentDist + bridgeCost);
            }
        }

        private static void RelaxVirtualStart(
            SurfaceGraph graph,
            in SurfacePoint startHit,
            in SurfacePoint goalHit,
            in WalkableSubspan startSubspan,
            double startAreaCost,
            int virtualGoal,
            double[] dist)
        {
            // Connect virtualStart to every routing node lying on startSubspan (endpoints plus any
            // injected OffMeshLink2D anchor nodes) so Dijkstra evaluates the exact same linear topology as A*.
            for (int nodeId = 0; nodeId < graph.NodeCount; nodeId++)
            {
                SurfaceNode node = graph.GetNode(nodeId);
                if (node.SubspanId != startSubspan.Id)
                {
                    continue;
                }

                double toNode = Vector2.Distance(startHit.Position, node.Position) * startAreaCost;
                Relax(dist, nodeId, toNode);
            }

            if (startHit.SubspanId == goalHit.SubspanId)
            {
                double directCost = Vector2.Distance(startHit.Position, goalHit.Position) * startAreaCost;
                Relax(dist, virtualGoal, directCost);
            }
        }

        private static int SelectUnsettledMinimum(double[] dist, bool[] settled)
        {
            int bestIndex = -1;
            double bestDistance = double.PositiveInfinity;

            for (int i = 0; i < dist.Length; i++)
            {
                if (settled[i])
                {
                    continue;
                }

                if (dist[i] < bestDistance)
                {
                    bestDistance = dist[i];
                    bestIndex = i;
                }
            }

            return bestIndex;
        }

        private static void Relax(double[] dist, int targetNode, double candidateCost)
        {
            if (candidateCost < dist[targetNode])
            {
                dist[targetNode] = candidateCost;
            }
        }

        /// <summary>
        /// Exact reference result produced by <see cref="DijkstraOracle.Solve"/>.
        /// </summary>
        public readonly struct Outcome
        {
            /// <summary>
            /// Reachability or input validation status.
            /// </summary>
            public PathStatus Status { get; }

            /// <summary>
            /// Optimal minimum traversal cost (<c>0</c> when unreachable or invalid).
            /// </summary>
            public float OptimalCost { get; }

            /// <summary>
            /// Number of settled nodes explored by Dijkstra before terminating.
            /// </summary>
            public int ExpandedNodes { get; }

            /// <summary>
            /// Initializes a new oracle <see cref="Outcome"/>.
            /// </summary>
            /// <param name="status">Path reachability status.</param>
            /// <param name="optimalCost">Optimal path cost.</param>
            /// <param name="expandedNodes">Nodes expanded by Dijkstra.</param>
            public Outcome(PathStatus status, float optimalCost, int expandedNodes)
            {
                Status = status;
                OptimalCost = optimalCost;
                ExpandedNodes = expandedNodes;
            }
        }
    }
}
