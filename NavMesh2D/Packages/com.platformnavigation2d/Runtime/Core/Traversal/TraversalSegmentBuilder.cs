// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Builds semantic TraversalSegment sequences from a NavigationPathResult with zero GC.

using System;
using UnityEngine;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Core.Search;

namespace PlatformNavigation2D.Core.Traversal
{
    /// <summary>
    /// Converts a <see cref="NavigationPathResult"/> into typed <see cref="TraversalSegment"/> records
    /// inside a reusable <see cref="TraversalSegmentBuffer"/> (see ADR-006 section 3.2.1).
    /// </summary>
    public static class TraversalSegmentBuilder
    {
        /// <summary>
        /// Populates <paramref name="destination"/> with consecutive <see cref="TraversalSegment"/> entries
        /// derived from <paramref name="path"/> without steady-state GC allocations.
        /// </summary>
        /// <param name="path">Calculated path result (may be <c>null</c> or empty).</param>
        /// <param name="graph">Optional owning <see cref="SurfaceGraph"/> used to resolve custom <c>ExecutorId</c> metadata.</param>
        /// <param name="destination">Reusable output segment buffer cleared and populated.</param>
        /// <returns>Number of segments emitted into <paramref name="destination"/>.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="destination"/> is <c>null</c>.</exception>
        public static int Build(
            NavigationPathResult path,
            SurfaceGraph graph,
            TraversalSegmentBuffer destination)
        {
            if (destination == null)
            {
                throw new ArgumentNullException(nameof(destination));
            }

            destination.Clear();

            if (path == null
                || (path.Status != PathStatus.Complete && path.Status != PathStatus.Partial)
                || path.WaypointCount < 2)
            {
                return 0;
            }

            int segmentCount = path.WaypointCount - 1;
            for (int i = 0; i < segmentCount; i++)
            {
                PathWaypoint from = path.GetWaypoint(i);
                PathWaypoint to = path.GetWaypoint(i + 1);
                int linkId = to.LinkId;
                int executorId = ResolveExecutorId(graph, linkId);
                float length = Vector2.Distance(from.Position, to.Position);

                destination.AddSegment(new TraversalSegment(
                    i,
                    to.IncomingTraversal,
                    linkId,
                    executorId,
                    to.AreaId,
                    from.Position,
                    to.Position,
                    from.OutwardNormal,
                    to.OutwardNormal,
                    from.SpanId,
                    to.SpanId,
                    length,
                    from.IslandId,
                    to.IslandId,
                    from.SubspanId,
                    to.SubspanId,
                    from.LocalPosition,
                    to.LocalPosition,
                    from.LocalNormal,
                    to.LocalNormal));
            }

            destination.FinalizeSuffixDistances();
            return segmentCount;
        }

        /// <summary>
        /// Populates <paramref name="destination"/> with consecutive multi-island <see cref="TraversalSegment"/>
        /// entries derived from <paramref name="path"/>, resolving per-island <c>ExecutorId</c> metadata from
        /// <paramref name="world"/> without steady-state GC allocations (see ADR-007 section 3.4.2).
        /// </summary>
        /// <param name="path">Calculated multi-island path result (may be <c>null</c> or empty).</param>
        /// <param name="world">Optional owning <see cref="DynamicNavigationWorld"/>.</param>
        /// <param name="destination">Reusable output segment buffer cleared and populated.</param>
        /// <returns>Number of segments emitted into <paramref name="destination"/>.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="destination"/> is <c>null</c>.</exception>
        public static int Build(
            NavigationPathResult path,
            DynamicNavigationWorld world,
            TraversalSegmentBuffer destination,
            bool resolvePerIslandExecutors = true)
        {
            if (destination == null)
            {
                throw new ArgumentNullException(nameof(destination));
            }

            destination.Clear();

            if (path == null
                || (path.Status != PathStatus.Complete && path.Status != PathStatus.Partial)
                || path.WaypointCount < 2)
            {
                return 0;
            }

            int segmentCount = path.WaypointCount - 1;
            for (int i = 0; i < segmentCount; i++)
            {
                PathWaypoint from = path.GetWaypoint(i);
                PathWaypoint to = path.GetWaypoint(i + 1);
                int linkId = to.LinkId;
                int executorId = resolvePerIslandExecutors ? ResolveExecutorId(world, to.IslandId, linkId) : 0;
                float length = Vector2.Distance(from.Position, to.Position);

                destination.AddSegment(new TraversalSegment(
                    i,
                    to.IncomingTraversal,
                    linkId,
                    executorId,
                    to.AreaId,
                    from.Position,
                    to.Position,
                    from.OutwardNormal,
                    to.OutwardNormal,
                    from.SpanId,
                    to.SpanId,
                    length,
                    from.IslandId,
                    to.IslandId,
                    from.SubspanId,
                    to.SubspanId,
                    from.LocalPosition,
                    to.LocalPosition,
                    from.LocalNormal,
                    to.LocalNormal));
            }

            destination.FinalizeSuffixDistances();
            return segmentCount;
        }

        private static int ResolveExecutorId(SurfaceGraph graph, int linkId)
        {
            if (graph == null || linkId < 0 || linkId >= graph.LinkCount)
            {
                return 0;
            }

            return graph.GetLink(linkId).ExecutorId;
        }

        private static int ResolveExecutorId(DynamicNavigationWorld world, int islandId, int linkId)
        {
            if (world == null || linkId < 0 || !world.TryGetIsland(islandId, out NavigationIsland island))
            {
                return 0;
            }

            return ResolveExecutorId(island.LocalGraph, linkId);
        }
    }
}
