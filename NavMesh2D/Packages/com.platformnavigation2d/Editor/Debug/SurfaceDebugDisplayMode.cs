// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Defines diagnostic Scene View visualization modes for NavigationSurface2D.

namespace PlatformNavigation2D.Editor.Debug
{
    /// <summary>
    /// Diagnostic visualization mode rendered by Scene View gizmos (see Plan Section 12).
    /// </summary>
    public enum SurfaceDebugDisplayMode : byte
    {
        /// <summary>
        /// Displays normalized <c>DirectedSurfaceSpan</c> contours, traversal direction,
        /// outward normals, hole boundaries, and geometry diagnostics.
        /// </summary>
        Geometry = 0,

        /// <summary>
        /// Highlights walkable subspans versus slope-blocked and clearance-blocked intervals
        /// for the selected <c>NavigationAgentType2D</c> profile.
        /// </summary>
        Walkability = 1,

        /// <summary>
        /// Visualizes measured clearance envelopes along outward normals and flags tight or
        /// clearance-blocked corridors for the selected agent profile.
        /// </summary>
        Clearance = 2,

        /// <summary>
        /// Displays CSR <c>SurfaceGraph</c> routing nodes and directed traversal edges
        /// (<c>Walk</c>, <c>Step</c>, one-way indicators) for the selected agent profile.
        /// </summary>
        Graph = 3
    }
}
