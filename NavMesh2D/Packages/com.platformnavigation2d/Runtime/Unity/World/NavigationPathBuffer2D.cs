// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Reusable zero-GC gameplay path result buffer populated by NavigationWorld2D.

using System.Collections.Generic;
using PlatformNavigation2D.Core.Search;
using PlatformNavigation2D.Unity.Components;

namespace PlatformNavigation2D.Unity.World
{
    /// <summary>
    /// Reusable gameplay-facing path buffer populated by <see cref="NavigationWorld2D.TryCalculatePath"/>
    /// with zero steady-state GC allocations after warmup (see ADR-005 section 3.5).
    /// </summary>
    public sealed class NavigationPathBuffer2D
    {
        private readonly NavigationPathResult _coreResult;
        private NavigationSurface2D _surface;

        /// <summary>
        /// Underlying pure <see cref="NavigationPathResult"/> container.
        /// </summary>
        public NavigationPathResult CoreResult => _coreResult;

        /// <summary>
        /// Scene <see cref="NavigationSurface2D"/> on which this path was computed, or <c>null</c>.
        /// </summary>
        public NavigationSurface2D Surface => _surface;

        /// <summary>
        /// Outcome status of the most recent pathfinding query.
        /// </summary>
        public PathStatus Status => _coreResult.Status;

        /// <summary>
        /// Returns <c>true</c> when the query reached the requested destination (<see cref="PathStatus.Complete"/>).
        /// </summary>
        public bool IsComplete => _coreResult.Status == PathStatus.Complete;

        /// <summary>
        /// Returns <c>true</c> when the buffer contains either a complete or partial path.
        /// </summary>
        public bool HasPath =>
            _coreResult.Status == PathStatus.Complete
            || _coreResult.Status == PathStatus.Partial;

        /// <summary>
        /// Projected surface sample at the path start.
        /// </summary>
        public SurfaceSample2D StartSample => new SurfaceSample2D(_coreResult.StartProjection, _surface);

        /// <summary>
        /// Projected surface sample at the path destination.
        /// </summary>
        public SurfaceSample2D GoalSample => new SurfaceSample2D(_coreResult.GoalProjection, _surface);

        /// <summary>
        /// Total weighted traversal cost of the computed path.
        /// </summary>
        public float TotalCost => _coreResult.TotalCost;

        /// <summary>
        /// Total Euclidean path length in world units across consecutive <see cref="Waypoints"/>.
        /// </summary>
        public float TotalDistance => _coreResult.TotalDistance;

        /// <summary>
        /// Number of CSR nodes expanded by A* during the query.
        /// </summary>
        public int ExpandedNodes => _coreResult.ExpandedNodes;

        /// <summary>
        /// Ordered sequence of path waypoints from start to goal (or closest reachable node for partial paths).
        /// </summary>
        public IReadOnlyList<PathWaypoint> Waypoints => _coreResult.Waypoints;

        /// <summary>
        /// Number of waypoints currently stored in <see cref="Waypoints"/>.
        /// </summary>
        public int WaypointCount => _coreResult.WaypointCount;

        /// <summary>
        /// Initializes a new <see cref="NavigationPathBuffer2D"/> with optional preallocated waypoint capacity.
        /// </summary>
        /// <param name="initialWaypointCapacity">Initial waypoint list capacity to avoid warmup reallocations.</param>
        public NavigationPathBuffer2D(int initialWaypointCapacity = 64)
        {
            _coreResult = new NavigationPathResult(initialWaypointCapacity);
        }

        /// <summary>
        /// Resets status, summary metrics, and stored waypoints without releasing list capacity.
        /// </summary>
        public void Clear()
        {
            _surface = null;
            _coreResult.Clear();
        }

        /// <summary>
        /// Returns the waypoint at <paramref name="index"/> without interface dispatch overhead.
        /// </summary>
        /// <param name="index">Zero-based waypoint index.</param>
        /// <returns>The <see cref="PathWaypoint"/> at <paramref name="index"/>.</returns>
        public PathWaypoint GetWaypoint(int index)
        {
            return _coreResult.GetWaypoint(index);
        }

        internal void SetSurface(NavigationSurface2D surface)
        {
            _surface = surface;
        }
    }
}
