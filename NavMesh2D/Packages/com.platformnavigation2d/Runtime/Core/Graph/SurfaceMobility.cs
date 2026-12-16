// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Defines coordinate-space and runtime mobility modes for 2D navigation surfaces.

namespace PlatformNavigation2D.Core.Graph
{
    /// <summary>
    /// Determines whether a navigation surface is baked in static world coordinates or as a rigid
    /// local-space dynamic island (see ADR-007 section 3.1.1).
    /// </summary>
    public enum SurfaceMobility : byte
    {
        /// <summary>
        /// Static world-space navigation geometry with identity island transform (default for M1-M3).
        /// </summary>
        Static = 0,

        /// <summary>
        /// Rigid local-space navigation island that moves or rotates at runtime without geometry rebake.
        /// </summary>
        DynamicIsland = 1
    }
}
