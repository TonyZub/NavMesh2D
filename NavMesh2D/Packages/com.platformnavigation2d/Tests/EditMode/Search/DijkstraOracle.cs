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
