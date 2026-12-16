// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Implements zero-GC admissible A* pathfinding over a CSR SurfaceGraph.

using System;
using System.Collections.Generic;
using UnityEngine;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Core.Profiles;

namespace PlatformNavigation2D.Core.Search
{
    /// <summary>
    /// Stateless zero-GC A* pathfinder operating on a baked CSR <see cref="SurfaceGraph"/> using
    /// a caller-owned <see cref="PathQueryContext"/> and <see cref="NavigationPathResult"/>
    /// (see ADR-005 section 3.4).
    /// </summary>
    public sealed class SurfacePathfinder
    {
        private const float CoincidentPositionEpsilonSquared = 1e-10f;
        private const float CollinearDeviationToleranceSquared = 1e-8f;
        private const float NormalDotTolerance = 1f - 1e-4f;
        private const float PartialDistanceTieEpsilon = 1e-5f;

        /// <summary>
        /// Computes an optimal surface path for <paramref name="request"/> and writes the outcome into
        /// <paramref name="result"/> without steady-state GC allocations.
        /// </summary>
        /// <param name="graph">Target per-profile <see cref="SurfaceGraph"/>.</param>
        /// <param name="request">Query start, goal, area mask, profile costs, and search policies.</param>
        /// <param name="context">Reusable A* search workspace (warmed via <see cref="PathQueryContext.EnsureCapacity"/>).</param>
        /// <param name="result">Reusable output buffer cleared and populated with path status and waypoints.</param>
        /// <returns>The resulting <see cref="PathStatus"/> (also stored in <see cref="NavigationPathResult.Status"/>).</returns>
        /// <exception cref="ArgumentNullException">
        /// Thrown when <paramref name="context"/> or <paramref name="result"/> is <c>null</c>.
        /// </exception>
        public PathStatus FindPath(
            SurfaceGraph graph,
            in PathRequest request,
            PathQueryContext context,
            NavigationPathResult result)
        {
            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            if (result == null)
            {
                throw new ArgumentNullException(nameof(result));
            }

            result.Clear();

            if (graph == null || graph.NodeCount == 0 || graph.SubspanCount == 0)
            {
                return PathStatus.InvalidGraph;
            }

            if (!graph.TryFindNearestSurfacePoint(
                request.Start,
                request.MaxProjectionDistance,
                request.AreaMask,
                out SurfacePoint startHit))
            {
                result.SetSummary(PathStatus.InvalidStart, SurfacePoint.Invalid, SurfacePoint.Invalid, 0f, 0f, 0);
                return PathStatus.InvalidStart;
            }

            if (!graph.TryFindNearestSurfacePoint(
                request.Goal,
                request.MaxProjectionDistance,
                request.AreaMask,
                out SurfacePoint goalHit))
            {
                result.SetSummary(PathStatus.InvalidGoal, startHit, SurfacePoint.Invalid, 0f, 0f, 0);
                return PathStatus.InvalidGoal;
            }

            return RunAStarSearch(graph, request, startHit, goalHit, context, result);
        }

        private static PathStatus RunAStarSearch(
            SurfaceGraph graph,
            in PathRequest request,
            in SurfacePoint startHit,
            in SurfacePoint goalHit,
            PathQueryContext context,
            NavigationPathResult result)
        {
            int nodeCount = graph.NodeCount;
            int virtualStart = nodeCount;
            int virtualGoal = nodeCount + 1;

            context.BeginQuery(nodeCount);

            AgentProfile profile = request.Profile;
            int areaMask = request.AreaMask;
            float minAreaCost = profile.ComputeMinAreaCostMultiplier(areaMask);

            // Disable Euclidean heuristic scaling whenever any active non-metric edge (e.g. enabled
            // teleport link) exists so A* degrades safely to optimal Dijkstra (see ADR-005 & ADR-006).
            float heuristicScale = graph.HasActiveNonMetricEdges ? 0f : minAreaCost;
            float startHeuristic = Vector2.Distance(startHit.Position, goalHit.Position) * heuristicScale;

            context.TryRelaxNode(virtualStart, 0f, startHeuristic, SurfaceNode.InvalidId, TraversalKind.Walk);

            graph.FindBracketingNodesOnSubspan(
                startHit.SubspanId,
                startHit.ParametricT,
                out int startLeftNodeId,
                out int startRightNodeId);

            graph.FindBracketingNodesOnSubspan(
                goalHit.SubspanId,
                goalHit.ParametricT,
                out int goalLeftNodeId,
                out int goalRightNodeId);

            float startAreaCost = profile.GetAreaCostMultiplier(startHit.AreaId);
            float goalAreaCost = profile.GetAreaCostMultiplier(goalHit.AreaId);

            int bestPartialNode = virtualStart;
            float bestPartialDistSq = (startHit.Position - goalHit.Position).sqrMagnitude;
            float bestPartialG = 0f;
            int expandedNodes = 0;
            bool reachedGoal = false;

            while (context.HeapCount > 0)
            {
                if (request.MaxExpandedNodes > 0 && expandedNodes >= request.MaxExpandedNodes)
                {
                    break;
                }

                int current = context.PopMinAndClose();
                if (current == virtualGoal)
                {
                    reachedGoal = true;
                    break;
                }

                expandedNodes++;
                float currentG = context.GetGScore(current);

                if (current == virtualStart)
                {
                    ExpandVirtualStart(
                        graph,
                        startHit,
                        goalHit,
                        startLeftNodeId,
                        startRightNodeId,
                        startAreaCost,
                        heuristicScale,
                        virtualStart,
                        virtualGoal,
                        context);
                    continue;
                }

                SurfaceNode currentNode = graph.GetNode(current);
                UpdateBestPartialCandidate(
                    current,
                    currentNode.Position,
                    goalHit.Position,
                    currentG,
                    ref bestPartialNode,
                    ref bestPartialDistSq,
                    ref bestPartialG);

                if (current == goalLeftNodeId || current == goalRightNodeId)
                {
                    float toGoalCost = Vector2.Distance(currentNode.Position, goalHit.Position) * goalAreaCost;
                    context.TryRelaxNode(virtualGoal, currentG + toGoalCost, 0f, current, TraversalKind.Walk);
                }

                ExpandRealNodeEdges(
                    graph,
                    current,
                    currentG,
                    goalHit.Position,
                    profile,
                    areaMask,
                    heuristicScale,
                    context);
            }

            if (reachedGoal)
            {
                BuildFinalResult(
                    graph,
                    PathStatus.Complete,
                    startHit,
                    goalHit,
                    virtualStart,
                    virtualGoal,
                    virtualGoal,
                    expandedNodes,
                    context,
                    result);
                return PathStatus.Complete;
            }

            if (request.AllowPartialPath)
            {
                BuildFinalResult(
                    graph,
                    PathStatus.Partial,
                    startHit,
                    goalHit,
                    virtualStart,
                    virtualGoal,
                    bestPartialNode,
                    expandedNodes,
                    context,
                    result);
                return PathStatus.Partial;
            }

            result.SetSummary(PathStatus.Unreachable, startHit, goalHit, 0f, 0f, expandedNodes);
            return PathStatus.Unreachable;
        }

        private static void ExpandVirtualStart(
            SurfaceGraph graph,
            in SurfacePoint startHit,
            in SurfacePoint goalHit,
            int startLeftNodeId,
            int startRightNodeId,
            float startAreaCost,
            float heuristicScale,
            int virtualStart,
            int virtualGoal,
            PathQueryContext context)
        {
            SurfaceNode leftNode = graph.GetNode(startLeftNodeId);
            float costToLeft = Vector2.Distance(startHit.Position, leftNode.Position) * startAreaCost;
            float heuristicLeft = Vector2.Distance(leftNode.Position, goalHit.Position) * heuristicScale;
            context.TryRelaxNode(startLeftNodeId, costToLeft, heuristicLeft, virtualStart, TraversalKind.Walk);

            if (startRightNodeId != startLeftNodeId)
            {
                SurfaceNode rightNode = graph.GetNode(startRightNodeId);
                float costToRight = Vector2.Distance(startHit.Position, rightNode.Position) * startAreaCost;
                float heuristicRight = Vector2.Distance(rightNode.Position, goalHit.Position) * heuristicScale;
                context.TryRelaxNode(startRightNodeId, costToRight, heuristicRight, virtualStart, TraversalKind.Walk);
            }

            // Same-subspan direct edge competes in the open set against detours through cheaper
            // neighboring areas or links, preserving strict optimality against Dijkstra (ADR-005).
            if (startHit.SubspanId == goalHit.SubspanId)
            {
                float directCost = Vector2.Distance(startHit.Position, goalHit.Position) * startAreaCost;
                context.TryRelaxNode(virtualGoal, directCost, 0f, virtualStart, TraversalKind.Walk);
            }
        }

        private static void ExpandRealNodeEdges(
            SurfaceGraph graph,
            int currentNodeId,
            float currentG,
            Vector2 goalPosition,
            in AgentProfile profile,
            int areaMask,
            float heuristicScale,
            PathQueryContext context)
        {
            graph.GetNodeEdgeRange(currentNodeId, out int edgeStart, out int edgeCount);
            int edgeEnd = edgeStart + edgeCount;

            for (int e = edgeStart; e < edgeEnd; e++)
            {
                GraphEdge edge = graph.GetEdge(e);
                if (!graph.IsEdgeTraversable(edge)
                    || (areaMask & (1 << edge.AreaId)) == 0
                    || !profile.HasCapabilities(edge.CapabilityMask))
                {
                    continue;
                }

                int neighborId = edge.ToNodeId;
                if (context.IsClosed(neighborId))
                {
                    continue;
                }

                float areaCost = profile.GetAreaCostMultiplier(edge.AreaId);
                float edgeCost = edge.BaseDistance * edge.CostMultiplier * areaCost;
                float tentativeG = currentG + edgeCost;
                float heuristic = heuristicScale > 0f
                    ? Vector2.Distance(graph.GetNode(neighborId).Position, goalPosition) * heuristicScale
                    : 0f;

                context.TryRelaxNode(neighborId, tentativeG, heuristic, currentNodeId, edge.Kind, edge.LinkId);
            }
        }

        private static void UpdateBestPartialCandidate(
            int nodeId,
            Vector2 nodePosition,
            Vector2 goalPosition,
            float nodeG,
            ref int bestPartialNode,
            ref float bestPartialDistSq,
            ref float bestPartialG)
        {
            float distSq = (nodePosition - goalPosition).sqrMagnitude;
            bool isStrictlyCloser = distSq < bestPartialDistSq - PartialDistanceTieEpsilon;
            bool isTieBetter = Mathf.Abs(distSq - bestPartialDistSq) <= PartialDistanceTieEpsilon
                && (nodeG < bestPartialG - PartialDistanceTieEpsilon
                    || (Mathf.Abs(nodeG - bestPartialG) <= PartialDistanceTieEpsilon && nodeId < bestPartialNode));

            if (isStrictlyCloser || isTieBetter)
            {
                bestPartialNode = nodeId;
                bestPartialDistSq = distSq;
                bestPartialG = nodeG;
            }
        }

        private static void BuildFinalResult(
            SurfaceGraph graph,
            PathStatus status,
            in SurfacePoint startHit,
            in SurfacePoint goalHit,
            int virtualStart,
            int virtualGoal,
            int terminalNode,
            int expandedNodes,
            PathQueryContext context,
            NavigationPathResult result)
        {
            List<int> reversePath = context.ReversePathBuffer;
            reversePath.Clear();

            int cursor = terminalNode;
            while (cursor != SurfaceNode.InvalidId)
            {
                reversePath.Add(cursor);
                if (cursor == virtualStart)
                {
                    break;
                }

                cursor = context.GetParentNode(cursor);
            }

            List<PathWaypoint> waypoints = result.MutableWaypoints;
            waypoints.Clear();

            for (int i = reversePath.Count - 1; i >= 0; i--)
            {
                int nodeId = reversePath[i];
                bool isFirst = i == reversePath.Count - 1;
                TraversalKind incoming = isFirst
                    ? TraversalKind.Walk
                    : context.GetParentTraversal(nodeId);
                int incomingLinkId = isFirst
                    ? OffMeshLink2D.InvalidId
                    : context.GetParentLinkId(nodeId);

                PathWaypoint waypoint = CreateWaypoint(
                    graph,
                    nodeId,
                    virtualStart,
                    virtualGoal,
                    startHit,
                    goalHit,
                    incoming,
                    incomingLinkId);
                AppendWaypointDeduplicatingCoincident(waypoints, waypoint);
            }

            PruneCollinearWalkWaypoints(waypoints);

            float totalDistance = ComputeTotalDistance(waypoints);
            float totalCost = context.GetGScore(terminalNode);
            result.SetSummary(status, startHit, goalHit, totalCost, totalDistance, expandedNodes);
        }

        private static PathWaypoint CreateWaypoint(
            SurfaceGraph graph,
            int nodeId,
            int virtualStart,
            int virtualGoal,
            in SurfacePoint startHit,
            in SurfacePoint goalHit,
            TraversalKind incomingTraversal,
            int incomingLinkId)
        {
            if (nodeId == virtualStart)
            {
                return new PathWaypoint(
                    startHit.Position,
                    startHit.OutwardNormal,
                    startHit.SpanId,
                    startHit.SubspanId,
                    startHit.ParametricT,
                    startHit.AreaId,
                    TraversalKind.Walk,
                    OffMeshLink2D.InvalidId);
            }

            if (nodeId == virtualGoal)
            {
                return new PathWaypoint(
                    goalHit.Position,
                    goalHit.OutwardNormal,
                    goalHit.SpanId,
                    goalHit.SubspanId,
                    goalHit.ParametricT,
                    goalHit.AreaId,
                    incomingTraversal,
                    incomingLinkId);
            }

            SurfaceNode node = graph.GetNode(nodeId);
            return new PathWaypoint(
                node.Position,
                node.OutwardNormal,
                node.SpanId,
                node.SubspanId,
                node.ParametricT,
                node.AreaId,
                incomingTraversal,
                incomingLinkId);
        }

        private static void AppendWaypointDeduplicatingCoincident(
            List<PathWaypoint> waypoints,
            in PathWaypoint candidate)
        {
            if (waypoints.Count == 0)
            {
                waypoints.Add(candidate);
                return;
            }

            PathWaypoint previous = waypoints[waypoints.Count - 1];
            bool samePosition = (candidate.Position - previous.Position).sqrMagnitude <= CoincidentPositionEpsilonSquared;
            if (!samePosition)
            {
                waypoints.Add(candidate);
                return;
            }

            // Preserve surface change, non-Walk transition, or off-mesh link endpoints even when coincident.
            bool sameSurfaceAndWalk = previous.AreaId == candidate.AreaId
                && Vector2.Dot(previous.OutwardNormal, candidate.OutwardNormal) >= NormalDotTolerance
                && candidate.IncomingTraversal == TraversalKind.Walk
                && candidate.LinkId == OffMeshLink2D.InvalidId;

            if (!sameSurfaceAndWalk)
            {
                waypoints.Add(candidate);
            }
        }

        private static void PruneCollinearWalkWaypoints(List<PathWaypoint> waypoints)
        {
            if (waypoints.Count < 3)
            {
                return;
            }

            int writeIndex = 1;
            for (int readIndex = 1; readIndex < waypoints.Count - 1; readIndex++)
            {
                PathWaypoint previous = waypoints[writeIndex - 1];
                PathWaypoint current = waypoints[readIndex];
                PathWaypoint next = waypoints[readIndex + 1];

                if (CanPruneIntermediateWaypoint(previous, current, next))
                {
                    continue;
                }

                waypoints[writeIndex] = current;
                writeIndex++;
            }

            waypoints[writeIndex] = waypoints[waypoints.Count - 1];
            writeIndex++;

            if (writeIndex < waypoints.Count)
            {
                waypoints.RemoveRange(writeIndex, waypoints.Count - writeIndex);
            }
        }

        private static bool CanPruneIntermediateWaypoint(
            in PathWaypoint previous,
            in PathWaypoint current,
            in PathWaypoint next)
        {
            if (current.IncomingTraversal != TraversalKind.Walk
                || next.IncomingTraversal != TraversalKind.Walk
                || current.LinkId != OffMeshLink2D.InvalidId
                || next.LinkId != OffMeshLink2D.InvalidId)
            {
                return false;
            }

            if (previous.AreaId != current.AreaId || current.AreaId != next.AreaId)
            {
                return false;
            }

            if (Vector2.Dot(previous.OutwardNormal, current.OutwardNormal) < NormalDotTolerance
                || Vector2.Dot(current.OutwardNormal, next.OutwardNormal) < NormalDotTolerance)
            {
                return false;
            }

            return DistancePointToSegmentSquared(current.Position, previous.Position, next.Position)
                <= CollinearDeviationToleranceSquared;
        }

        private static float DistancePointToSegmentSquared(Vector2 point, Vector2 segStart, Vector2 segEnd)
        {
            Vector2 ab = segEnd - segStart;
            float lengthSquared = ab.sqrMagnitude;
            if (lengthSquared <= CoincidentPositionEpsilonSquared)
            {
                return (point - segStart).sqrMagnitude;
            }

            float t = Mathf.Clamp01(Vector2.Dot(point - segStart, ab) / lengthSquared);
            Vector2 closest = new Vector2(segStart.x + (ab.x * t), segStart.y + (ab.y * t));
            return (point - closest).sqrMagnitude;
        }

        private static float ComputeTotalDistance(List<PathWaypoint> waypoints)
        {
            float total = 0f;
            for (int i = 1; i < waypoints.Count; i++)
            {
                total += Vector2.Distance(waypoints[i - 1].Position, waypoints[i].Position);
            }

            return total;
        }
    }
}
