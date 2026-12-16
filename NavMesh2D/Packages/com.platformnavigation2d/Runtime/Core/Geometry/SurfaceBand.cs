// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Defines coarse geometric orientation categories for 2D navigation surfaces.

namespace PlatformNavigation2D.Core.Geometry
{
    /// <summary>
    /// Profile-independent geometric inclination band of a surface relative to gravity.
    /// </summary>
    public enum SurfaceBand : byte
    {
        /// <summary>
        /// Floor or gentle slope whose outward normal points mostly against gravity.
        /// </summary>
        Floor = 0,

        /// <summary>
        /// Steep slope or vertical wall whose outward normal is roughly perpendicular to gravity.
        /// </summary>
        Wall = 1,

        /// <summary>
        /// Inverted overhang or ceiling whose outward normal points mostly along gravity.
        /// </summary>
        Ceiling = 2
    }
}
