// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Defines semantic traversal kinds for directed edges in SurfaceGraph and path results.

namespace PlatformNavigation2D.Core.Graph
{
    /// <summary>
    /// Semantic locomotion type of a <see cref="GraphEdge"/> or path segment (see ADR-002 and ADR-005).
    /// </summary>
    public enum TraversalKind : byte
    {
        /// <summary>
        /// Continuous surface locomotion along a walkable span or across an attached corner.
        /// </summary>
        Walk = 0,

        /// <summary>
        /// Stepping up or down across a small height discontinuity within <c>MaxStepHeight</c>.
        /// </summary>
        Step = 1,

        /// <summary>
        /// Airborne jump traversal between disconnected surfaces (M3).
        /// </summary>
        Jump = 2,

        /// <summary>
        /// Controlled drop or fall to a lower surface (M3).
        /// </summary>
        Drop = 3,

        /// <summary>
        /// Explicit climbing transition (M3).
        /// </summary>
        Climb = 4,

        /// <summary>
        /// Vertical ladder link traversal (M3).
        /// </summary>
        Ladder = 5,

        /// <summary>
        /// Moving platform boarding and ride transition (M4).
        /// </summary>
        RidePlatform = 6,

        /// <summary>
        /// Non-metric teleport link traversal (disables Euclidean heuristic scaling).
        /// </summary>
        Teleport = 7,

        /// <summary>
        /// User-defined custom traversal link.
        /// </summary>
        Custom = 8
    }
}
