// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Selects synchronous Immediate vs budgeted Scheduled path execution on NavigationWorld2D.

namespace PlatformNavigation2D.Unity.World
{
    /// <summary>
    /// Controls how <see cref="NavigationWorld2D"/> and <see cref="Components.NavigationAgent2D"/>
    /// execute pathfinding requests (see ADR-008 section 3.2).
    /// </summary>
    public enum PathExecutionMode : byte
    {
        /// <summary>
        /// Executes A* queries synchronously on the calling frame (default; preserves M0-M4 behavior).
        /// </summary>
        Immediate = 0,

        /// <summary>
        /// Enqueues requests into <see cref="NavigationWorld2D"/>'s budgeted zero-GC
        /// <see cref="Core.Search.PathRequestScheduler"/> to prevent per-frame CPU spikes under load.
        /// </summary>
        Scheduled = 1
    }
}
