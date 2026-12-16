// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Identifies whether a 2D geometry contour is a closed solid boundary or an open polyline.

namespace PlatformNavigation2D.Core.Geometry
{
    /// <summary>
    /// Topological kind of a raw or world-space 2D geometry contour (see ADR-001).
    /// </summary>
    public enum ContourKind : byte
    {
        /// <summary>
        /// Closed polygon loop enclosing solid volume (outer boundary or interior hole).
        /// </summary>
        ClosedSolid = 0,

        /// <summary>
        /// Open zero-thickness polyline chain (e.g. <c>EdgeCollider2D</c>).
        /// </summary>
        OpenChain = 1
    }
}
