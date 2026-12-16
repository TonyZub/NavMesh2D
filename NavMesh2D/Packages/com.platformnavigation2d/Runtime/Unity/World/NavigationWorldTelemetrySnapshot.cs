// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Zero-GC telemetry snapshot of NavigationWorld2D runtime state, scheduler queues, and memory.

using System;
using PlatformNavigation2D.Core.Search;

namespace PlatformNavigation2D.Unity.World
{
    /// <summary>
    /// Immutable zero-GC telemetry snapshot captured from <see cref="NavigationWorld2D.CaptureTelemetrySnapshot"/>
    /// for runtime overlays (<see cref="Components.NavigationDebug2D"/>) and editor inspectors
    /// (see ADR-008 section 3.2.3).
    /// </summary>
    public readonly struct NavigationWorldTelemetrySnapshot : IEquatable<NavigationWorldTelemetrySnapshot>
    {
        /// <summary>
        /// Effective path execution mode currently configured on the world.
        /// </summary>
        public PathExecutionMode ExecutionMode { get; }

        /// <summary>
        /// Number of currently active <see cref="Components.NavigationAgent2D"/> instances.
        /// </summary>
        public int ActiveAgents { get; }

        /// <summary>
        /// Total registered <see cref="Core.Graph.NavigationIsland"/> count across the primary profile world.
        /// </summary>
        public int Islands { get; }

        /// <summary>
        /// Number of currently active islands in the primary profile world.
        /// </summary>
        public int ActiveIslands { get; }

        /// <summary>
        /// Number of active dynamic inter-island bridge edges across cached profile worlds.
        /// </summary>
        public int Bridges { get; }

        /// <summary>
        /// Total registered <see cref="Components.NavigationObstacle2D"/> count.
        /// </summary>
        public int Obstacles { get; }

        /// <summary>
        /// Number of currently blocking obstacles.
        /// </summary>
        public int ActiveObstacles { get; }

        /// <summary>
        /// Number of cached per-profile <see cref="Core.Graph.DynamicNavigationWorld"/> instances.
        /// </summary>
        public int CachedProfileWorlds { get; }

        /// <summary>
        /// Monotonic topology version of the primary dynamic world (<c>0</c> if no world is cached yet).
        /// </summary>
        public int WorldTopologyVersion { get; }

        /// <summary>
        /// Estimated total managed memory footprint in bytes across all cached dynamic worlds.
        /// </summary>
        public long EstimatedMemoryBytes { get; }

        /// <summary>
        /// Snapshot of the world's <see cref="PathRequestScheduler"/> queues and cumulative counters.
        /// </summary>
        public PathSchedulerTelemetry Scheduler { get; }

        /// <summary>
        /// Initializes a new <see cref="NavigationWorldTelemetrySnapshot"/>.
        /// </summary>
        public NavigationWorldTelemetrySnapshot(
            PathExecutionMode executionMode,
            int activeAgents,
            int islands,
            int activeIslands,
            int bridges,
            int obstacles,
            int activeObstacles,
            int cachedProfileWorlds,
            int worldTopologyVersion,
            long estimatedMemoryBytes,
            in PathSchedulerTelemetry scheduler)
        {
            ExecutionMode = executionMode;
            ActiveAgents = activeAgents;
            Islands = islands;
            ActiveIslands = activeIslands;
            Bridges = bridges;
            Obstacles = obstacles;
            ActiveObstacles = activeObstacles;
            CachedProfileWorlds = cachedProfileWorlds;
            WorldTopologyVersion = worldTopologyVersion;
            EstimatedMemoryBytes = estimatedMemoryBytes;
            Scheduler = scheduler;
        }

        /// <inheritdoc />
        public bool Equals(NavigationWorldTelemetrySnapshot other)
        {
            return ExecutionMode == other.ExecutionMode
                && ActiveAgents == other.ActiveAgents
                && Islands == other.Islands
                && ActiveIslands == other.ActiveIslands
                && Bridges == other.Bridges
                && Obstacles == other.Obstacles
                && ActiveObstacles == other.ActiveObstacles
                && CachedProfileWorlds == other.CachedProfileWorlds
                && WorldTopologyVersion == other.WorldTopologyVersion
                && EstimatedMemoryBytes == other.EstimatedMemoryBytes
                && Scheduler.Equals(other.Scheduler);
        }

        /// <inheritdoc />
        public override bool Equals(object obj)
        {
            return obj is NavigationWorldTelemetrySnapshot other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.Add(ExecutionMode);
            hash.Add(ActiveAgents);
            hash.Add(Islands);
            hash.Add(ActiveIslands);
            hash.Add(Bridges);
            hash.Add(Obstacles);
            hash.Add(ActiveObstacles);
            hash.Add(CachedProfileWorlds);
            hash.Add(WorldTopologyVersion);
            hash.Add(EstimatedMemoryBytes);
            hash.Add(Scheduler);
            return hash.ToHashCode();
        }
    }
}
