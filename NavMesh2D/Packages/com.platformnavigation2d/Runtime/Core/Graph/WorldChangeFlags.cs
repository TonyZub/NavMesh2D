// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Defines bitmask flags describing dynamic topology changes recorded in WorldChangeSet.

using System;

namespace PlatformNavigation2D.Core.Graph
{
    /// <summary>
    /// Flags categorizing dynamic world topology updates for selective path invalidation
    /// (see ADR-007 section 3.4.3).
    /// </summary>
    [Flags]
    public enum WorldChangeFlags : ushort
    {
        /// <summary>
        /// No dynamic change recorded.
        /// </summary>
        None = 0,

        /// <summary>
        /// An active island moved or rotated beyond its change threshold.
        /// </summary>
        IslandTransformChanged = 1 << 0,

        /// <summary>
        /// An island was registered or activated.
        /// </summary>
        IslandActivated = 1 << 1,

        /// <summary>
        /// An island was deactivated or unregistered.
        /// </summary>
        IslandDeactivated = 1 << 2,

        /// <summary>
        /// An island's local <see cref="SurfaceGraph"/> was rebuilt or replaced.
        /// </summary>
        IslandRebuilt = 1 << 3,

        /// <summary>
        /// One or more inter-island dynamic bridges were added, updated, or removed.
        /// </summary>
        BridgesChanged = 1 << 4,

        /// <summary>
        /// A dynamic obstacle became blocking or moved while blocking.
        /// </summary>
        ObstacleClosed = 1 << 5,

        /// <summary>
        /// A dynamic obstacle stopped blocking, was unregistered, or moved away from a previous region.
        /// </summary>
        ObstacleOpened = 1 << 6,

        /// <summary>
        /// An off-mesh link on an island was enabled or disabled at runtime.
        /// </summary>
        LinkToggled = 1 << 7
    }
}
