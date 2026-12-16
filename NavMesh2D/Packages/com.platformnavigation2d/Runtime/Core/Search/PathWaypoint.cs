// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Immutable waypoint along a calculated 2D surface navigation path.

using System;
using UnityEngine;
using PlatformNavigation2D.Core.Graph;

namespace PlatformNavigation2D.Core.Search
{
    /// <summary>
    /// Immutable surface waypoint emitted into <see cref="NavigationPathResult.Waypoints"/>
    /// (see ADR-005 section 3.4.1).
    /// </summary>
    public readonly struct PathWaypoint : IEquatable<PathWaypoint>
    {
        /// <summary>
        /// Waypoint position in target graph space (world units for static graphs).
        /// </summary>
        public Vector2 Position { get; }

        /// <summary>
        /// Unit outward normal of the supporting surface at this waypoint.
        /// </summary>
        public Vector2 OutwardNormal { get; }

        /// <summary>
        /// Index of the supporting <see cref="Geometry.DirectedSurfaceSpan"/>.
        /// </summary>
        public int SpanId { get; }

        /// <summary>
        /// Index of the supporting <see cref="WalkableSubspan"/>.
        /// </summary>
        public int SubspanId { get; }

        /// <summary>
        /// Parametric coordinate along the supporting span in <c>[0, 1]</c>.
        /// </summary>
        public float ParametricT { get; }

        /// <summary>
        /// Navigation area index (<c>0..31</c>) of the surface at this waypoint.
        /// </summary>
        public byte AreaId { get; }

        /// <summary>
        /// Traversal kind used to reach this waypoint from the preceding waypoint.
        /// </summary>
        public TraversalKind IncomingTraversal { get; }

        /// <summary>
        /// Off-mesh link identifier traversed to reach this waypoint, or
        /// <see cref="OffMeshLink2D.InvalidId"/> (<c>-1</c>) for standard Walk/Step transitions (see ADR-006).
        /// </summary>
        public int LinkId { get; }

        /// <summary>
        /// Initializes a new <see cref="PathWaypoint"/>.
        /// </summary>
        /// <param name="position">World-space waypoint position.</param>
        /// <param name="outwardNormal">Unit outward surface normal.</param>
        /// <param name="spanId">Owning span index.</param>
        /// <param name="subspanId">Owning walkable subspan index.</param>
        /// <param name="parametricT">Parametric coordinate along the span in <c>[0, 1]</c>.</param>
        /// <param name="areaId">Navigation area index in <c>[0, 31]</c>.</param>
        /// <param name="incomingTraversal">Traversal kind leading into this waypoint.</param>
        /// <param name="linkId">Owning off-mesh link identifier, or <see cref="OffMeshLink2D.InvalidId"/>.</param>
        public PathWaypoint(
            Vector2 position,
            Vector2 outwardNormal,
            int spanId,
            int subspanId,
            float parametricT,
            byte areaId,
            TraversalKind incomingTraversal,
            int linkId = OffMeshLink2D.InvalidId)
        {
            Position = position;
            OutwardNormal = outwardNormal;
            SpanId = spanId;
            SubspanId = subspanId;
            ParametricT = parametricT;
            AreaId = areaId;
            IncomingTraversal = incomingTraversal;
            LinkId = linkId;
        }

        /// <inheritdoc />
        public bool Equals(PathWaypoint other)
        {
            return Position.Equals(other.Position)
                && OutwardNormal.Equals(other.OutwardNormal)
                && SpanId == other.SpanId
                && SubspanId == other.SubspanId
                && ParametricT.Equals(other.ParametricT)
                && AreaId == other.AreaId
                && IncomingTraversal == other.IncomingTraversal
                && LinkId == other.LinkId;
        }

        /// <inheritdoc />
        public override bool Equals(object obj)
        {
            return obj is PathWaypoint other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            return HashCode.Combine(Position, OutwardNormal, SpanId, SubspanId, ParametricT, AreaId, IncomingTraversal, LinkId);
        }
    }
}
