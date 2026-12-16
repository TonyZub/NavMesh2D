// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Gameplay-facing immutable result of sampling a nearest walkable 2D navigation surface.

using System;
using UnityEngine;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Unity.Components;

namespace PlatformNavigation2D.Unity.World
{
    /// <summary>
    /// Immutable spatial projection result returned by <see cref="NavigationWorld2D.TrySamplePosition"/>
    /// (see ADR-005 section 3.5).
    /// </summary>
    public readonly struct SurfaceSample2D : IEquatable<SurfaceSample2D>
    {
        /// <summary>
        /// Sentinel value representing no walkable surface hit.
        /// </summary>
        public static readonly SurfaceSample2D Invalid = new SurfaceSample2D(SurfacePoint.Invalid, null);

        private readonly SurfacePoint _point;
        private readonly NavigationSurface2D _surface;
        private readonly int _islandId;

        /// <summary>
        /// Underlying pure <see cref="SurfacePoint"/> projection record (world-space coordinates).
        /// </summary>
        public SurfacePoint Point => _point;

        /// <summary>
        /// Scene <see cref="NavigationSurface2D"/> that owns the sampled surface, or <c>null</c> when invalid.
        /// </summary>
        public NavigationSurface2D Surface => _surface;

        /// <summary>
        /// Owning <see cref="NavigationIsland.IslandId"/> (<c>0</c> = static world, <c>&gt; 0</c> = dynamic island).
        /// </summary>
        public int IslandId => _islandId;

        /// <summary>
        /// Indicates whether this sample references a valid walkable surface.
        /// </summary>
        public bool IsValid => _point.IsValid;

        /// <summary>
        /// Projected 2D point on the walkable surface in world coordinates.
        /// </summary>
        public Vector2 Position => _point.Position;

        /// <summary>
        /// Unit outward normal pointing into free space at <see cref="Position"/>.
        /// </summary>
        public Vector2 OutwardNormal => _point.OutwardNormal;

        /// <summary>
        /// Owning normalized <see cref="Core.Geometry.DirectedSurfaceSpan"/> index.
        /// </summary>
        public int SpanId => _point.SpanId;

        /// <summary>
        /// Owning clearance-validated <see cref="WalkableSubspan"/> index.
        /// </summary>
        public int SubspanId => _point.SubspanId;

        /// <summary>
        /// Parametric coordinate along the owning span in <c>[0, 1]</c>.
        /// </summary>
        public float ParametricT => _point.ParametricT;

        /// <summary>
        /// Navigation area index (<c>0..31</c>) of the sampled surface.
        /// </summary>
        public byte AreaId => _point.AreaId;

        /// <summary>
        /// Euclidean distance in world units from the query position to <see cref="Position"/>.
        /// </summary>
        public float Distance => _point.Distance;

        /// <summary>
        /// Initializes a new <see cref="SurfaceSample2D"/>.
        /// </summary>
        /// <param name="point">Core surface projection record in world space.</param>
        /// <param name="surface">Owning scene <see cref="NavigationSurface2D"/> component.</param>
        /// <param name="islandId">Owning <see cref="NavigationIsland.IslandId"/> (default <c>0</c>).</param>
        public SurfaceSample2D(
            in SurfacePoint point,
            NavigationSurface2D surface = null,
            int islandId = NavigationIsland.StaticIslandId)
        {
            _point = point;
            _surface = surface;
            _islandId = islandId;
        }

        /// <inheritdoc />
        public bool Equals(SurfaceSample2D other)
        {
            return _point.Equals(other._point)
                && ReferenceEquals(_surface, other._surface)
                && _islandId == other._islandId;
        }

        /// <inheritdoc />
        public override bool Equals(object obj)
        {
            return obj is SurfaceSample2D other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            return HashCode.Combine(_point, _surface != null ? _surface.GetInstanceID() : 0, _islandId);
        }
    }
}
