// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Reusable zero-GC gameplay path result buffer populated by NavigationWorld2D.

using System;
using System.Collections.Generic;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Core.Search;
using PlatformNavigation2D.Unity.Components;

namespace PlatformNavigation2D.Unity.World
{
    /// <summary>
    /// Reusable gameplay-facing path buffer populated by <see cref="NavigationWorld2D.TryCalculatePath"/>
    /// or copied via <see cref="CopyFrom"/> with zero steady-state GC allocations after warmup
    /// (see ADR-005 section 3.5 and ADR-006 section 3.3.4).
    /// </summary>
    public sealed class NavigationPathBuffer2D
    {
        private readonly NavigationPathResult _coreResult;
        private readonly List<PathWaypoint> _snapshotWaypoints;

        private NavigationSurface2D _surface;
        private bool _isSnapshot;
        private PathStatus _snapshotStatus;
        private SurfacePoint _snapshotStart;
        private SurfacePoint _snapshotGoal;
        private float _snapshotCost;
        private float _snapshotDistance;
        private int _snapshotExpandedNodes;

        /// <summary>
        /// Underlying pure <see cref="NavigationPathResult"/> container populated by pathfinding queries.
        /// </summary>
        public NavigationPathResult CoreResult => _coreResult;

        /// <summary>
        /// Scene <see cref="NavigationSurface2D"/> on which this path was computed, or <c>null</c>.
        /// </summary>
        public NavigationSurface2D Surface => _surface;

        /// <summary>
        /// Outcome status of the most recent pathfinding query or snapshot copy.
        /// </summary>
        public PathStatus Status => _isSnapshot ? _snapshotStatus : _coreResult.Status;

        /// <summary>
        /// Returns <c>true</c> when the query reached the requested destination (<see cref="PathStatus.Complete"/>).
        /// </summary>
        public bool IsComplete => Status == PathStatus.Complete;

        /// <summary>
        /// Returns <c>true</c> when the buffer contains either a complete or partial path.
        /// </summary>
        public bool HasPath => Status == PathStatus.Complete || Status == PathStatus.Partial;

        /// <summary>
        /// Projected surface sample at the path start.
        /// </summary>
        public SurfaceSample2D StartSample => new SurfaceSample2D(
            _isSnapshot ? _snapshotStart : _coreResult.StartProjection,
            _surface);

        /// <summary>
        /// Projected surface sample at the path destination.
        /// </summary>
        public SurfaceSample2D GoalSample => new SurfaceSample2D(
            _isSnapshot ? _snapshotGoal : _coreResult.GoalProjection,
            _surface);

        /// <summary>
        /// Total weighted traversal cost of the computed path.
        /// </summary>
        public float TotalCost => _isSnapshot ? _snapshotCost : _coreResult.TotalCost;

        /// <summary>
        /// Total Euclidean path length in world units across consecutive <see cref="Waypoints"/>.
        /// </summary>
        public float TotalDistance => _isSnapshot ? _snapshotDistance : _coreResult.TotalDistance;

        /// <summary>
        /// Number of CSR nodes expanded by A* during the query.
        /// </summary>
        public int ExpandedNodes => _isSnapshot ? _snapshotExpandedNodes : _coreResult.ExpandedNodes;

        /// <summary>
        /// Ordered sequence of path waypoints from start to goal (or closest reachable node for partial paths).
        /// </summary>
        public IReadOnlyList<PathWaypoint> Waypoints => _isSnapshot ? _snapshotWaypoints : _coreResult.Waypoints;

        /// <summary>
        /// Number of waypoints currently stored in <see cref="Waypoints"/>.
        /// </summary>
        public int WaypointCount => _isSnapshot ? _snapshotWaypoints.Count : _coreResult.WaypointCount;

        /// <summary>
        /// Initializes a new <see cref="NavigationPathBuffer2D"/> with optional preallocated waypoint capacity.
        /// </summary>
        /// <param name="initialWaypointCapacity">Initial waypoint list capacity to avoid warmup reallocations.</param>
        public NavigationPathBuffer2D(int initialWaypointCapacity = 64)
        {
            int capacity = initialWaypointCapacity > 0 ? initialWaypointCapacity : 64;
            _coreResult = new NavigationPathResult(capacity);
            _snapshotWaypoints = new List<PathWaypoint>(capacity);
        }

        /// <summary>
        /// Resets status, summary metrics, and stored waypoints without releasing list capacity.
        /// </summary>
        public void Clear()
        {
            _surface = null;
            _isSnapshot = false;
            _snapshotStatus = PathStatus.InvalidGraph;
            _snapshotStart = SurfacePoint.Invalid;
            _snapshotGoal = SurfacePoint.Invalid;
            _snapshotCost = 0f;
            _snapshotDistance = 0f;
            _snapshotExpandedNodes = 0;
            _snapshotWaypoints.Clear();
            _coreResult.Clear();
        }

        /// <summary>
        /// Copies all path metrics and waypoints from <paramref name="source"/> into this buffer
        /// without GC allocations.
        /// </summary>
        /// <param name="source">Source buffer to copy from.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="source"/> is <c>null</c>.</exception>
        public void CopyFrom(NavigationPathBuffer2D source)
        {
            if (source == null)
            {
                throw new ArgumentNullException(nameof(source));
            }

            if (ReferenceEquals(this, source))
            {
                return;
            }

            _surface = source._surface;
            _isSnapshot = true;
            _snapshotStatus = source.Status;
            _snapshotStart = source.StartSample.Point;
            _snapshotGoal = source.GoalSample.Point;
            _snapshotCost = source.TotalCost;
            _snapshotDistance = source.TotalDistance;
            _snapshotExpandedNodes = source.ExpandedNodes;

            _snapshotWaypoints.Clear();
            int count = source.WaypointCount;
            if (_snapshotWaypoints.Capacity < count)
            {
                _snapshotWaypoints.Capacity = count;
            }

            for (int i = 0; i < count; i++)
            {
                _snapshotWaypoints.Add(source.GetWaypoint(i));
            }
        }

        /// <summary>
        /// Returns the waypoint at <paramref name="index"/> without interface dispatch overhead.
        /// </summary>
        /// <param name="index">Zero-based waypoint index.</param>
        /// <returns>The <see cref="PathWaypoint"/> at <paramref name="index"/>.</returns>
        public PathWaypoint GetWaypoint(int index)
        {
            return _isSnapshot ? _snapshotWaypoints[index] : _coreResult.GetWaypoint(index);
        }

        internal void SetSurface(NavigationSurface2D surface)
        {
            _isSnapshot = false;
            _surface = surface;
        }
    }
}
