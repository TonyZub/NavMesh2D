// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Represents a topological routing node placed on a WalkableSubspan in SurfaceGraph.

using System;
using UnityEngine;

namespace PlatformNavigation2D.Core.Graph
{
    /// <summary>
    /// Immutable routing vertex in the <see cref="SurfaceGraph"/> topology layer (see ADR-002 and ADR-005).
    /// </summary>
    public readonly struct SurfaceNode : IEquatable<SurfaceNode>
    {
        /// <summary>
        /// Sentinel identifier indicating an invalid or absent node.
        /// </summary>
        public const int InvalidId = -1;

        /// <summary>
        /// Dense node index (<c>0..NodeCount-1</c>).
        /// </summary>
        public int Id { get; }

        /// <summary>
        /// Owning <see cref="Geometry.DirectedSurfaceSpan"/> index.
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
        /// Node position in target graph space (world units for static graphs).
        /// </summary>
        public Vector2 Position { get; }

        /// <summary>
        /// Unit outward normal of the owning surface at this node.
        /// </summary>
        public Vector2 OutwardNormal { get; }

        /// <summary>
        /// Navigation area index (<c>0..31</c>) of the owning surface.
        /// </summary>
        public byte AreaId { get; }

        /// <summary>
        /// Initializes a new <see cref="SurfaceNode"/>.
        /// </summary>
        /// <param name="id">Dense node index.</param>
        /// <param name="spanId">Owning span index.</param>
        /// <param name="subspanId">Owning walkable subspan index.</param>
        /// <param name="parametricT">Parametric coordinate along the span in <c>[0, 1]</c>.</param>
        /// <param name="position">World-space node position.</param>
        /// <param name="outwardNormal">Unit outward surface normal.</param>
        /// <param name="areaId">Navigation area index in <c>[0, 31]</c>.</param>
        public SurfaceNode(
            int id,
            int spanId,
            int subspanId,
            float parametricT,
            Vector2 position,
            Vector2 outwardNormal,
            byte areaId)
        {
            Id = id;
            SpanId = spanId;
            SubspanId = subspanId;
            ParametricT = parametricT;
            Position = position;
            OutwardNormal = outwardNormal;
            AreaId = areaId;
        }

        /// <inheritdoc />
        public bool Equals(SurfaceNode other)
        {
            return Id == other.Id
                && SpanId == other.SpanId
                && SubspanId == other.SubspanId
                && ParametricT.Equals(other.ParametricT)
                && Position.Equals(other.Position)
                && OutwardNormal.Equals(other.OutwardNormal)
                && AreaId == other.AreaId;
        }

        /// <inheritdoc />
        public override bool Equals(object obj)
        {
            return obj is SurfaceNode other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            return HashCode.Combine(Id, SpanId, SubspanId, ParametricT, Position, OutwardNormal, AreaId);
        }
    }
}
