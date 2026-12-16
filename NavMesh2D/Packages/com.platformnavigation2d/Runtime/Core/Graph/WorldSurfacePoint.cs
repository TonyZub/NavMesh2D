// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Represents a nearest-surface projection in a multi-island DynamicNavigationWorld.

using System;
using UnityEngine;

namespace PlatformNavigation2D.Core.Graph
{
    /// <summary>
    /// Immutable multi-island projection result returned by <see cref="DynamicNavigationWorld.TryFindNearestSurfacePoint"/>
    /// (see ADR-007 section 3.4.1).
    /// </summary>
    public readonly struct WorldSurfacePoint : IEquatable<WorldSurfacePoint>
    {
        /// <summary>
        /// Sentinel value representing no valid surface projection across any island.
        /// </summary>
        public static readonly WorldSurfacePoint Invalid = new WorldSurfacePoint(
            NavigationIsland.InvalidId,
            SurfacePoint.Invalid,
            Vector2.zero,
            Vector2.zero);

        /// <summary>
        /// Owning <see cref="NavigationIsland.IslandId"/> (<c>0</c> = static world, <c>&gt; 0</c> = dynamic island).
        /// </summary>
        public int IslandId { get; }

        /// <summary>
        /// Projection in the owning island's local <see cref="SurfaceGraph"/> coordinates.
        /// </summary>
        public SurfacePoint LocalPoint { get; }

        /// <summary>
        /// Projected surface position transformed into world space.
        /// </summary>
        public Vector2 WorldPosition { get; }

        /// <summary>
        /// Unit outward surface normal transformed into world space.
        /// </summary>
        public Vector2 WorldNormal { get; }

        /// <summary>
        /// Euclidean distance from the query point to <see cref="WorldPosition"/>.
        /// </summary>
        public float Distance => LocalPoint.Distance;

        /// <summary>
        /// Returns <c>true</c> if this projection references a valid island and surface point.
        /// </summary>
        public bool IsValid => IslandId >= 0 && LocalPoint.IsValid;

        /// <summary>
        /// Initializes a new <see cref="WorldSurfacePoint"/>.
        /// </summary>
        /// <param name="islandId">Owning island identifier.</param>
        /// <param name="localPoint">Projection in island-local graph space.</param>
        /// <param name="worldPosition">Projected world-space position.</param>
        /// <param name="worldNormal">World-space unit outward normal.</param>
        public WorldSurfacePoint(
            int islandId,
            in SurfacePoint localPoint,
            Vector2 worldPosition,
            Vector2 worldNormal)
        {
            IslandId = islandId;
            LocalPoint = localPoint;
            WorldPosition = worldPosition;
            WorldNormal = worldNormal;
        }

        /// <inheritdoc />
        public bool Equals(WorldSurfacePoint other)
        {
            return IslandId == other.IslandId
                && LocalPoint.Equals(other.LocalPoint)
                && WorldPosition.Equals(other.WorldPosition)
                && WorldNormal.Equals(other.WorldNormal);
        }

        /// <inheritdoc />
        public override bool Equals(object obj)
        {
            return obj is WorldSurfacePoint other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            return HashCode.Combine(IslandId, LocalPoint, WorldPosition, WorldNormal);
        }
    }
}
