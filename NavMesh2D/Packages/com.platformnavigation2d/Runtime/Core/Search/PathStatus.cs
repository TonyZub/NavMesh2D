// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Enumerates outcome statuses returned by 2D surface pathfinding queries.

namespace PlatformNavigation2D.Core.Search
{
    /// <summary>
    /// Outcome status of a <see cref="SurfacePathfinder.FindPath"/> query (see ADR-005 section 3.4.1).
    /// </summary>
    public enum PathStatus : byte
    {
        /// <summary>
        /// An optimal complete path from the projected start point to the projected goal point was found.
        /// </summary>
        Complete = 0,

        /// <summary>
        /// Goal was unreachable (or expansion budget was exhausted), and a best-effort partial path
        /// to the closest reachable node was returned because <c>AllowPartialPath</c> was enabled.
        /// </summary>
        Partial = 1,

        /// <summary>
        /// Both start and goal projected onto valid surfaces, but no valid path connects them.
        /// </summary>
        Unreachable = 2,

        /// <summary>
        /// Start point could not be projected onto any allowed walkable surface within <c>MaxProjectionDistance</c>.
        /// </summary>
        InvalidStart = 3,

        /// <summary>
        /// Goal point could not be projected onto any allowed walkable surface within <c>MaxProjectionDistance</c>.
        /// </summary>
        InvalidGoal = 4,

        /// <summary>
        /// Supplied <c>SurfaceGraph</c> was <c>null</c> or contained no walkable nodes.
        /// </summary>
        InvalidGraph = 5
    }
}
