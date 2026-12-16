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
        /// Owning <see cref="NavigationIsland.IslandId"/> (<c>0</c> = static world, <c>&gt; 0</c> = dynamic island, see ADR-007).
        /// </summary>
        public int IslandId { get; }

        /// <summary>
        /// Waypoint position in the owning island's local graph coordinates (equals <see cref="Position"/> for static graphs).
        /// </summary>
        public Vector2 LocalPosition { get; }

        /// <summary>
        /// Unit outward normal in the owning island's local graph coordinates (equals <see cref="OutwardNormal"/> for static graphs).
        /// </summary>
        public Vector2 LocalNormal { get; }

        /// <summary>
        /// Initializes a static-world <see cref="PathWaypoint"/> (<see cref="IslandId"/> = <c>0</c>).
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
            : this(
                position,
                outwardNormal,
                spanId,
                subspanId,
                parametricT,
                areaId,
                incomingTraversal,
                linkId,
                NavigationIsland.StaticIslandId,
                position,
                outwardNormal)
        {
        }

        /// <summary>
        /// Initializes a multi-island <see cref="PathWaypoint"/> preserving both world-space and island-local coordinates.
        /// </summary>
        /// <param name="position">World-space waypoint position at path calculation time.</param>
        /// <param name="outwardNormal">World-space unit outward normal at path calculation time.</param>
        /// <param name="spanId">Owning span index inside the island's local graph.</param>
        /// <param name="subspanId">Owning walkable subspan index inside the island's local graph.</param>
        /// <param name="parametricT">Parametric coordinate along the owning span in <c>[0, 1]</c>.</param>
        /// <param name="areaId">Navigation area index in <c>[0, 31]</c>.</param>
        /// <param name="incomingTraversal">Traversal kind leading into this waypoint.</param>
        /// <param name="linkId">Owning off-mesh link identifier, or <see cref="OffMeshLink2D.InvalidId"/>.</param>
        /// <param name="islandId">Owning <see cref="NavigationIsland.IslandId"/>.</param>
        /// <param name="localPosition">Waypoint position in island-local graph coordinates.</param>
        /// <param name="localNormal">Unit outward surface normal in island-local graph coordinates.</param>
        public PathWaypoint(
            Vector2 position,
            Vector2 outwardNormal,
            int spanId,
            int subspanId,
            float parametricT,
            byte areaId,
            TraversalKind incomingTraversal,
            int linkId,
            int islandId,
            Vector2 localPosition,
            Vector2 localNormal)
        {
            Position = position;
            OutwardNormal = outwardNormal;
            SpanId = spanId;
            SubspanId = subspanId;
            ParametricT = parametricT;
            AreaId = areaId;
            IncomingTraversal = incomingTraversal;
            LinkId = linkId;
            IslandId = islandId;
            LocalPosition = localPosition;
            LocalNormal = localNormal;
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
                && LinkId == other.LinkId
                && IslandId == other.IslandId
                && LocalPosition.Equals(other.LocalPosition)
                && LocalNormal.Equals(other.LocalNormal);
        }

        /// <inheritdoc />
        public override bool Equals(object obj)
        {
            return obj is PathWaypoint other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.Add(Position);
            hash.Add(OutwardNormal);
            hash.Add(SpanId);
            hash.Add(SubspanId);
            hash.Add(ParametricT);
            hash.Add(AreaId);
            hash.Add(IncomingTraversal);
            hash.Add(LinkId);
            hash.Add(IslandId);
            hash.Add(LocalPosition);
            hash.Add(LocalNormal);
            return hash.ToHashCode();
        }
    }
}
