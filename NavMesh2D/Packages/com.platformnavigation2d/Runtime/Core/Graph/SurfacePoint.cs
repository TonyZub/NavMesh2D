// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Represents a projected point on a walkable surface returned by spatial queries.

using System;
using UnityEngine;
using PlatformNavigation2D.Core.Geometry;

namespace PlatformNavigation2D.Core.Graph
{
    /// <summary>
    /// Immutable projection result returned by <see cref="SurfaceGraph.TryFindNearestSurfacePoint"/> (see ADR-005).
    /// </summary>
    public readonly struct SurfacePoint : IEquatable<SurfacePoint>
    {
        /// <summary>
        /// Sentinel value representing no surface hit.
        /// </summary>
        public static readonly SurfacePoint Invalid = new SurfacePoint(
            DirectedSurfaceSpan.InvalidId,
            WalkableSubspan.InvalidId,
            0f,
            Vector2.zero,
            Vector2.zero,
            0,
            float.PositiveInfinity);

        /// <summary>
        /// Owning <see cref="DirectedSurfaceSpan"/> index.
        /// </summary>
        public int SpanId { get; }

        /// <summary>
        /// Owning <see cref="WalkableSubspan"/> index.
        /// </summary>
        public int SubspanId { get; }

        /// <summary>
        /// Parametric coordinate along the owning span in <c>[0, 1]</c>.
        /// </summary>
        public float ParametricT { get; }

        /// <summary>
        /// Projected 2D position on the surface in target graph space.
        /// </summary>
        public Vector2 Position { get; }

        /// <summary>
        /// Unit outward normal of the projected surface.
        /// </summary>
        public Vector2 OutwardNormal { get; }

        /// <summary>
        /// Navigation area index (<c>0..31</c>) of the projected surface.
        /// </summary>
        public byte AreaId { get; }

        /// <summary>
        /// Euclidean distance in world units from the query point to <see cref="Position"/>.
        /// </summary>
        public float Distance { get; }

        /// <summary>
        /// Returns <c>true</c> if this projection references a valid span and subspan.
        /// </summary>
        public bool IsValid => SpanId >= 0 && SubspanId >= 0;

        /// <summary>
        /// Initializes a new <see cref="SurfacePoint"/>.
        /// </summary>
        /// <param name="spanId">Owning span index.</param>
        /// <param name="subspanId">Owning walkable subspan index.</param>
        /// <param name="parametricT">Parametric coordinate along the owning span in <c>[0, 1]</c>.</param>
        /// <param name="position">Projected point in target graph space.</param>
        /// <param name="outwardNormal">Unit outward normal at the projected point.</param>
        /// <param name="areaId">Navigation area index in <c>[0, 31]</c>.</param>
        /// <param name="distance">Euclidean distance from the query point in world units.</param>
        public SurfacePoint(
            int spanId,
            int subspanId,
            float parametricT,
            Vector2 position,
            Vector2 outwardNormal,
            byte areaId,
            float distance)
        {
            SpanId = spanId;
            SubspanId = subspanId;
            ParametricT = parametricT;
            Position = position;
            OutwardNormal = outwardNormal;
            AreaId = areaId;
            Distance = distance;
        }

        /// <inheritdoc />
        public bool Equals(SurfacePoint other)
        {
            return SpanId == other.SpanId
                && SubspanId == other.SubspanId
                && ParametricT.Equals(other.ParametricT)
                && Position.Equals(other.Position)
                && OutwardNormal.Equals(other.OutwardNormal)
                && AreaId == other.AreaId
                && Distance.Equals(other.Distance);
        }

        /// <inheritdoc />
        public override bool Equals(object obj)
        {
            return obj is SurfacePoint other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            return HashCode.Combine(SpanId, SubspanId, ParametricT, Position, OutwardNormal, AreaId, Distance);
        }
    }
}
