// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Defines validation outcome codes when resolving RawOffMeshLink2D anchors into SurfaceGraph.

namespace PlatformNavigation2D.Core.Graph
{
    /// <summary>
    /// Diagnostic outcome code reported when snapping and validating a <see cref="RawOffMeshLink2D"/>
    /// during <see cref="SurfaceGraphBuilder"/> execution (see ADR-006 section 3.1.3).
    /// </summary>
    public enum OffMeshLinkValidationCode : byte
    {
        /// <summary>
        /// Link passed all checks and was resolved into the graph.
        /// </summary>
        Valid = 0,

        /// <summary>
        /// Start anchor could not snap to any walkable subspan within <c>MaxAnchorSnapDistance</c>.
        /// </summary>
        StartAnchorUnresolved = 1,

        /// <summary>
        /// End anchor could not snap to any walkable subspan within <c>MaxAnchorSnapDistance</c>.
        /// </summary>
        EndAnchorUnresolved = 2,

        /// <summary>
        /// Non-teleport link collapsed to coincident start and end anchor positions.
        /// </summary>
        DegenerateLink = 3,

        /// <summary>
        /// Agent profile radius or height exceeded the link's allowed dimension limits.
        /// </summary>
        AgentExceedsSizeLimits = 4,

        /// <summary>
        /// Optional ballistic jump reachability envelope check reported an obstructed or unreachable arc.
        /// </summary>
        TrajectoryBlocked = 5,

        /// <summary>
        /// Link anchor coordinates or cost parameters contained non-finite values.
        /// </summary>
        InvalidCoordinates = 6
    }
}
