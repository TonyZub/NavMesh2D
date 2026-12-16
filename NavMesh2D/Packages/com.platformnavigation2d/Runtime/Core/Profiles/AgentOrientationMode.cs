// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Defines surface orientation traversal modes for 2D navigation agent profiles.

namespace PlatformNavigation2D.Core.Profiles
{
    /// <summary>
    /// High-level surface orientation mode controlling which surface inclination angles
    /// (<c>0..180</c> degrees relative to gravity) an agent may traverse (see ADR-003 and ADR-005).
    /// </summary>
    public enum AgentOrientationMode : byte
    {
        /// <summary>
        /// Agent may only stand on ground and slopes up to <c>MaxGroundSlopeDegrees</c> (<c>&lt; 90</c> deg).
        /// </summary>
        GroundOnly = 0,

        /// <summary>
        /// Agent may stand on ground up to <c>MaxGroundSlopeDegrees</c> and walls within
        /// <c>[MinWallAngleDegrees, MaxWallAngleDegrees]</c>, but not ceilings.
        /// </summary>
        GroundAndWalls = 1,

        /// <summary>
        /// Agent may continuously wrap across all surface angles in <c>[0, 180]</c> degrees
        /// (floors, slopes, walls, and ceilings).
        /// </summary>
        FullSurfaceWrap = 2,

        /// <summary>
        /// Agent walkability is governed by explicit <c>CanWalkGround</c>, <c>CanClimbWalls</c>,
        /// and <c>CanTraverseCeilings</c> flags together with their angle bounds.
        /// </summary>
        Custom = 3
    }
}
