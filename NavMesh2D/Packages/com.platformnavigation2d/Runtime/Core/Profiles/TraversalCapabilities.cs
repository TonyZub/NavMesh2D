// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Defines bitmask flags of off-mesh traversal capabilities supported by an agent profile.

using System;

namespace PlatformNavigation2D.Core.Profiles
{
    /// <summary>
    /// Bitmask flags specifying which off-mesh traversal link capabilities an agent possesses
    /// during runtime pathfinding (see ADR-006 section 3.1.1).
    /// </summary>
    [Flags]
    public enum TraversalCapabilities : uint
    {
        /// <summary>
        /// No special off-mesh traversal capabilities (Walk and Step only).
        /// </summary>
        None = 0u,

        /// <summary>
        /// Agent can execute airborne jump links (<c>TraversalKind.Jump</c>).
        /// </summary>
        Jump = 1u << 0,

        /// <summary>
        /// Agent can drop down off ledges or one-way platforms (<c>TraversalKind.Drop</c>).
        /// </summary>
        Drop = 1u << 1,

        /// <summary>
        /// Agent can climb explicit climbable links (<c>TraversalKind.Climb</c>).
        /// </summary>
        Climb = 1u << 2,

        /// <summary>
        /// Agent can traverse vertical ladders (<c>TraversalKind.Ladder</c>).
        /// </summary>
        Ladder = 1u << 3,

        /// <summary>
        /// Agent can board and ride moving platforms (<c>TraversalKind.RidePlatform</c>).
        /// </summary>
        RidePlatform = 1u << 4,

        /// <summary>
        /// Agent can use teleport links (<c>TraversalKind.Teleport</c>).
        /// </summary>
        Teleport = 1u << 5,

        /// <summary>
        /// Reserved user-defined custom capability bit 0.
        /// </summary>
        Custom0 = 1u << 16,

        /// <summary>
        /// Reserved user-defined custom capability bit 1.
        /// </summary>
        Custom1 = 1u << 17,

        /// <summary>
        /// Reserved user-defined custom capability bit 2.
        /// </summary>
        Custom2 = 1u << 18,

        /// <summary>
        /// Reserved user-defined custom capability bit 3.
        /// </summary>
        Custom3 = 1u << 19,

        /// <summary>
        /// Bitmask enabling all traversal capabilities.
        /// </summary>
        All = 0xFFFFFFFFu
    }
}
