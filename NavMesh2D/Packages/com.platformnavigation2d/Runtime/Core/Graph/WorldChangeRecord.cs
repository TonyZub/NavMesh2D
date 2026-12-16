// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Immutable record describing one batched topology change in DynamicNavigationWorld.

using System;
using UnityEngine;

namespace PlatformNavigation2D.Core.Graph
{
    /// <summary>
    /// Immutable ring-buffer entry describing a single dynamic topology change tied to a specific
    /// <see cref="DynamicNavigationWorld.WorldTopologyVersion"/> (see ADR-007 section 3.4.3).
    /// </summary>
    public readonly struct WorldChangeRecord : IEquatable<WorldChangeRecord>
    {
        /// <summary>
        /// Monotonic <see cref="DynamicNavigationWorld.WorldTopologyVersion"/> stamped when this change was flushed.
        /// </summary>
        public int Version { get; }

        /// <summary>
        /// Bitmask describing the category of topology change.
        /// </summary>
        public WorldChangeFlags Flags { get; }

        /// <summary>
        /// Affected island identifier, or <see cref="NavigationIsland.InvalidId"/> if not island-specific.
        /// </summary>
        public int IslandId { get; }

        /// <summary>
        /// Affected obstacle identifier, or <see cref="ObstacleBlocker2D.InvalidId"/> if not obstacle-specific.
        /// </summary>
        public int ObstacleId { get; }

        /// <summary>
        /// World-space bounding box impacted by this change.
        /// </summary>
        public Rect DirtyWorldBounds { get; }

        /// <summary>
        /// Initializes a new <see cref="WorldChangeRecord"/>.
        /// </summary>
        /// <param name="version">World topology version assigned to this change.</param>
        /// <param name="flags">Category flags describing the change.</param>
        /// <param name="islandId">Affected island identifier, or <see cref="NavigationIsland.InvalidId"/>.</param>
        /// <param name="obstacleId">Affected obstacle identifier, or <see cref="ObstacleBlocker2D.InvalidId"/>.</param>
        /// <param name="dirtyWorldBounds">World-space region affected by the change.</param>
        public WorldChangeRecord(
            int version,
            WorldChangeFlags flags,
            int islandId,
            int obstacleId,
            Rect dirtyWorldBounds)
        {
            Version = version;
            Flags = flags;
            IslandId = islandId;
            ObstacleId = obstacleId;
            DirtyWorldBounds = dirtyWorldBounds;
        }

        /// <inheritdoc />
        public bool Equals(WorldChangeRecord other)
        {
            return Version == other.Version
                && Flags == other.Flags
                && IslandId == other.IslandId
                && ObstacleId == other.ObstacleId
                && DirtyWorldBounds.Equals(other.DirtyWorldBounds);
        }

        /// <inheritdoc />
        public override bool Equals(object obj)
        {
            return obj is WorldChangeRecord other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            return HashCode.Combine(Version, Flags, IslandId, ObstacleId, DirtyWorldBounds);
        }
    }
}
