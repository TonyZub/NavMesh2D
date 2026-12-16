// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Reusable zero-GC path result container populated by SurfacePathfinder.

using System;
using System.Collections.Generic;
using PlatformNavigation2D.Core.Graph;

namespace PlatformNavigation2D.Core.Search
{
    /// <summary>
    /// Reusable path query result buffer populated by <see cref="SurfacePathfinder.FindPath"/>
    /// with zero steady-state GC allocations after warmup (see ADR-005 section 3.4.1).
    /// </summary>
    public sealed class NavigationPathResult
    {
        private const int DefaultWaypointCapacity = 64;

        private readonly List<PathWaypoint> _waypoints;

        /// <summary>
        /// Outcome status of the most recent pathfinding query.
        /// </summary>
        public PathStatus Status { get; private set; }

        /// <summary>
        /// Projected surface point for the query start, or <see cref="SurfacePoint.Invalid"/> if projection failed.
        /// </summary>
        public SurfacePoint StartProjection { get; private set; }

        /// <summary>
        /// Projected surface point for the query goal, or <see cref="SurfacePoint.Invalid"/> if projection failed.
        /// </summary>
        public SurfacePoint GoalProjection { get; private set; }

        /// <summary>
        /// Total weighted traversal cost of the calculated path (<c>0</c> if invalid/unreachable).
        /// </summary>
        public float TotalCost { get; private set; }

        /// <summary>
        /// Total Euclidean path length in world units across consecutive <see cref="Waypoints"/>.
        /// </summary>
        public float TotalDistance { get; private set; }

        /// <summary>
        /// Number of nodes expanded by A* during the query.
        /// </summary>
        public int ExpandedNodes { get; private set; }

        /// <summary>
        /// Ordered sequence of surface waypoints from start to goal (or closest reachable node for partial paths).
        /// </summary>
        public IReadOnlyList<PathWaypoint> Waypoints => _waypoints;

        /// <summary>
        /// Number of waypoints currently stored in <see cref="Waypoints"/>.
        /// </summary>
        public int WaypointCount => _waypoints.Count;

        /// <summary>
        /// Initializes a new <see cref="NavigationPathResult"/> buffer with preallocated waypoint capacity.
        /// </summary>
        /// <param name="initialWaypointCapacity">Initial backing list capacity to avoid warmup reallocations.</param>
        public NavigationPathResult(int initialWaypointCapacity = DefaultWaypointCapacity)
        {
            int capacity = initialWaypointCapacity > 0 ? initialWaypointCapacity : DefaultWaypointCapacity;
            _waypoints = new List<PathWaypoint>(capacity);
            Clear();
        }

        /// <summary>
        /// Resets all result fields and clears stored waypoints without releasing list capacity.
        /// </summary>
        public void Clear()
        {
            Status = PathStatus.InvalidGraph;
            StartProjection = SurfacePoint.Invalid;
            GoalProjection = SurfacePoint.Invalid;
            TotalCost = 0f;
            TotalDistance = 0f;
            ExpandedNodes = 0;
            _waypoints.Clear();
        }

        /// <summary>
        /// Returns the waypoint at <paramref name="index"/> without interface dispatch overhead.
        /// </summary>
        /// <param name="index">Zero-based waypoint index.</param>
        /// <returns>The <see cref="PathWaypoint"/> at <paramref name="index"/>.</returns>
        public PathWaypoint GetWaypoint(int index)
        {
            return _waypoints[index];
        }

        internal List<PathWaypoint> MutableWaypoints => _waypoints;

        internal void SetSummary(
            PathStatus status,
            in SurfacePoint startProjection,
            in SurfacePoint goalProjection,
            float totalCost,
            float totalDistance,
            int expandedNodes)
        {
            Status = status;
            StartProjection = startProjection;
            GoalProjection = goalProjection;
            TotalCost = totalCost;
            TotalDistance = totalDistance;
            ExpandedNodes = expandedNodes;
        }
    }
}
