// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Defines how an agent maintains contact across corners between adjacent surfaces.

namespace PlatformNavigation2D.Core.Profiles
{
    /// <summary>
    /// Surface adhesion rule controlling which corner transitions between adjacent spans are allowed
    /// during <c>SurfaceGraph</c> construction (see ADR-003 and ADR-005).
    /// </summary>
    public enum SurfaceAttachmentMode : byte
    {
        /// <summary>
        /// Agent relies on gravity and transitions only across ground-walkable surfaces and steps.
        /// </summary>
        GravityBound = 0,

        /// <summary>
        /// Agent can adhere to walls and transition across corners between floors and walls.
        /// </summary>
        WallAdhesion = 1,

        /// <summary>
        /// Agent can adhere to any surface orientation and wrap smoothly around convex and concave
        /// corners across floors, walls, and ceilings (<c>0..180</c> degrees).
        /// </summary>
        FullSurfaceAdhesion = 2
    }
}
