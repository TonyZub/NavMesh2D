// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Represents a directed CSR adjacency edge connecting two SurfaceNode instances.

using System;

namespace PlatformNavigation2D.Core.Graph
{
    /// <summary>
    /// Immutable directed edge stored in the CSR adjacency array of <see cref="SurfaceGraph"/> (see ADR-005).
    /// </summary>
    public readonly struct GraphEdge : IEquatable<GraphEdge>
    {
        /// <summary>
        /// Source routing node index (<c>0..NodeCount-1</c>).
        /// </summary>
        public int FromNodeId { get; }

        /// <summary>
        /// Destination routing node index (<c>0..NodeCount-1</c>).
        /// </summary>
        public int ToNodeId { get; }

        /// <summary>
        /// Owning span index when traversing along a single span, or
        /// <see cref="Geometry.DirectedSurfaceSpan.InvalidId"/> for transitions between different spans.
        /// </summary>
        public int SpanId { get; }

        /// <summary>
        /// Metric base distance in target graph units (<c>&gt;= Vector2.Distance(from, to)</c>).
        /// </summary>
        public float BaseDistance { get; }

        /// <summary>
        /// Static edge cost multiplier (<c>&gt;= 1.0</c> for metric Walk/Step edges to preserve A* admissibility).
        /// </summary>
        public float CostMultiplier { get; }

        /// <summary>
        /// Semantic locomotion kind for this transition.
        /// </summary>
        public TraversalKind Kind { get; }

        /// <summary>
        /// Bitmask of required agent capabilities for this edge (reserved for M3 traversal links).
        /// </summary>
        public uint CapabilityMask { get; }

        /// <summary>
        /// Navigation area index (<c>0..31</c>) evaluated against runtime <c>AreaMask</c> and <c>AreaCosts</c>.
        /// </summary>
        public byte AreaId { get; }

        /// <summary>
        /// Indicates whether this edge is directional without a symmetric reverse transition.
        /// </summary>
        public bool IsOneWay { get; }

        /// <summary>
        /// Indicates whether this edge is currently active for pathfinding.
        /// </summary>
        public bool IsEnabled { get; }

        /// <summary>
        /// Index of the owning <see cref="OffMeshLink2D"/> in <see cref="SurfaceGraph.Links"/>,
        /// or <see cref="OffMeshLink2D.InvalidId"/> (<c>-1</c>) for Walk/Step edges (see ADR-006).
        /// </summary>
        public int LinkId { get; }

        /// <summary>
        /// Initializes a new <see cref="GraphEdge"/>.
        /// </summary>
        /// <param name="fromNodeId">Source node index.</param>
        /// <param name="toNodeId">Destination node index.</param>
        /// <param name="spanId">Owning span index or <c>-1</c> for inter-span transitions.</param>
        /// <param name="baseDistance">Non-negative metric distance in world units.</param>
        /// <param name="costMultiplier">Static cost multiplier (&gt;= 1 for metric edges).</param>
        /// <param name="kind">Semantic traversal kind.</param>
        /// <param name="capabilityMask">Required agent capability bits.</param>
        /// <param name="areaId">Navigation area index in <c>[0, 31]</c>.</param>
        /// <param name="isOneWay">Whether the transition is one-way.</param>
        /// <param name="isEnabled">Whether the edge is active.</param>
        /// <param name="linkId">Owning off-mesh link id, or <see cref="OffMeshLink2D.InvalidId"/>.</param>
        public GraphEdge(
            int fromNodeId,
            int toNodeId,
            int spanId,
            float baseDistance,
            float costMultiplier,
            TraversalKind kind,
            uint capabilityMask,
            byte areaId,
            bool isOneWay,
            bool isEnabled = true,
            int linkId = OffMeshLink2D.InvalidId)
        {
            FromNodeId = fromNodeId;
            ToNodeId = toNodeId;
            SpanId = spanId;
            BaseDistance = baseDistance;
            CostMultiplier = costMultiplier;
            Kind = kind;
            CapabilityMask = capabilityMask;
            AreaId = areaId;
            IsOneWay = isOneWay;
            IsEnabled = isEnabled;
            LinkId = linkId;
        }

        /// <inheritdoc />
        public bool Equals(GraphEdge other)
        {
            return FromNodeId == other.FromNodeId
                && ToNodeId == other.ToNodeId
                && SpanId == other.SpanId
                && BaseDistance.Equals(other.BaseDistance)
                && CostMultiplier.Equals(other.CostMultiplier)
                && Kind == other.Kind
                && CapabilityMask == other.CapabilityMask
                && AreaId == other.AreaId
                && IsOneWay == other.IsOneWay
                && IsEnabled == other.IsEnabled
                && LinkId == other.LinkId;
        }

        /// <inheritdoc />
        public override bool Equals(object obj)
        {
            return obj is GraphEdge other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.Add(FromNodeId);
            hash.Add(ToNodeId);
            hash.Add(SpanId);
            hash.Add(BaseDistance);
            hash.Add(CostMultiplier);
            hash.Add(Kind);
            hash.Add(CapabilityMask);
            hash.Add(AreaId);
            hash.Add(IsOneWay);
            hash.Add(IsEnabled);
            hash.Add(LinkId);
            return hash.ToHashCode();
        }
    }
}
