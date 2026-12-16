// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Represents a directed dynamic inter-island bridge or transit-anchor edge in DynamicNavigationWorld.

using System;

namespace PlatformNavigation2D.Core.Graph
{
    /// <summary>
    /// Immutable directed edge synthesized at runtime between active <see cref="NavigationIsland"/> instances
    /// or between a pooled transit anchor node and its bracketing subspan nodes (see ADR-007 section 3.2).
    /// </summary>
    public readonly struct DynamicBridgeEdge : IEquatable<DynamicBridgeEdge>
    {
        /// <summary>
        /// Sentinel identifier representing an invalid or absent bridge edge.
        /// </summary>
        public const int InvalidId = -1;

        /// <summary>
        /// Dense bridge edge index within the current world dynamic-edge table.
        /// </summary>
        public int BridgeId { get; }

        /// <summary>
        /// Source island identifier (<see cref="NavigationIsland.IslandId"/>).
        /// </summary>
        public int FromIslandId { get; }

        /// <summary>
        /// Source island-local <see cref="SurfaceNode.Id"/>, or <see cref="SurfaceNode.InvalidId"/> for a transit anchor.
        /// </summary>
        public int FromLocalNodeId { get; }

        /// <summary>
        /// Composite global node index of the edge origin (<c>0..TotalNodeCount-1</c>).
        /// </summary>
        public int FromGlobalNodeId { get; }

        /// <summary>
        /// Destination island identifier (<see cref="NavigationIsland.IslandId"/>).
        /// </summary>
        public int ToIslandId { get; }

        /// <summary>
        /// Destination island-local <see cref="SurfaceNode.Id"/>, or <see cref="SurfaceNode.InvalidId"/> for a transit anchor.
        /// </summary>
        public int ToLocalNodeId { get; }

        /// <summary>
        /// Composite global node index of the edge destination (<c>0..TotalNodeCount-1</c>).
        /// </summary>
        public int ToGlobalNodeId { get; }

        /// <summary>
        /// Semantic locomotion kind for this dynamic transition (<c>Walk</c>, <c>Step</c>, <c>Drop</c>, <c>Jump</c>).
        /// </summary>
        public TraversalKind Kind { get; }

        /// <summary>
        /// Exact metric Euclidean world distance between origin and destination (<c>&gt;= 0</c>).
        /// </summary>
        public float BaseDistance { get; }

        /// <summary>
        /// Static edge cost multiplier (<c>&gt;= 1.0</c> for metric edges to preserve A* admissibility).
        /// </summary>
        public float CostMultiplier { get; }

        /// <summary>
        /// Navigation area index (<c>0..31</c>) evaluated against runtime <c>AreaMask</c> and <c>AreaCosts</c>.
        /// </summary>
        public byte AreaId { get; }

        /// <summary>
        /// Required runtime <see cref="Profiles.TraversalCapabilities"/> bitmask.
        /// </summary>
        public uint CapabilityMask { get; }

        /// <summary>
        /// Indicates whether this edge is directional without a symmetric reverse bridge.
        /// </summary>
        public bool IsOneWay { get; }

        /// <summary>
        /// Indicates whether this edge violates Euclidean distance admissibility.
        /// </summary>
        public bool IsNonMetric { get; }

        /// <summary>
        /// Indicates whether this edge is currently obstructed by an active <see cref="ObstacleBlocker2D"/>.
        /// </summary>
        public bool IsBlocked { get; }

        /// <summary>
        /// Returns <c>true</c> when this edge crosses between two distinct islands; <c>false</c> for
        /// intra-island transit-anchor stitch edges.
        /// </summary>
        public bool IsInterIsland => FromIslandId != ToIslandId;

        /// <summary>
        /// Initializes a new <see cref="DynamicBridgeEdge"/>.
        /// </summary>
        public DynamicBridgeEdge(
            int bridgeId,
            int fromIslandId,
            int fromLocalNodeId,
            int fromGlobalNodeId,
            int toIslandId,
            int toLocalNodeId,
            int toGlobalNodeId,
            TraversalKind kind,
            float baseDistance,
            float costMultiplier,
            byte areaId,
            uint capabilityMask,
            bool isOneWay,
            bool isNonMetric,
            bool isBlocked = false)
        {
            BridgeId = bridgeId;
            FromIslandId = fromIslandId;
            FromLocalNodeId = fromLocalNodeId;
            FromGlobalNodeId = fromGlobalNodeId;
            ToIslandId = toIslandId;
            ToLocalNodeId = toLocalNodeId;
            ToGlobalNodeId = toGlobalNodeId;
            Kind = kind;
            BaseDistance = baseDistance < 0f ? 0f : baseDistance;
            CostMultiplier = costMultiplier > 0f ? costMultiplier : 1f;
            AreaId = areaId;
            CapabilityMask = capabilityMask;
            IsOneWay = isOneWay;
            IsNonMetric = isNonMetric;
            IsBlocked = isBlocked;
        }

        /// <summary>
        /// Returns a copy of this edge with an updated <see cref="IsBlocked"/> flag.
        /// </summary>
        /// <param name="isBlocked">Desired obstacle-blocked state.</param>
        /// <returns>Updated bridge edge copy.</returns>
        public DynamicBridgeEdge WithBlocked(bool isBlocked)
        {
            return new DynamicBridgeEdge(
                BridgeId,
                FromIslandId,
                FromLocalNodeId,
                FromGlobalNodeId,
                ToIslandId,
                ToLocalNodeId,
                ToGlobalNodeId,
                Kind,
                BaseDistance,
                CostMultiplier,
                AreaId,
                CapabilityMask,
                IsOneWay,
                IsNonMetric,
                isBlocked);
        }

        /// <inheritdoc />
        public bool Equals(DynamicBridgeEdge other)
        {
            return BridgeId == other.BridgeId
                && FromIslandId == other.FromIslandId
                && FromLocalNodeId == other.FromLocalNodeId
                && FromGlobalNodeId == other.FromGlobalNodeId
                && ToIslandId == other.ToIslandId
                && ToLocalNodeId == other.ToLocalNodeId
                && ToGlobalNodeId == other.ToGlobalNodeId
                && Kind == other.Kind
                && BaseDistance.Equals(other.BaseDistance)
                && CostMultiplier.Equals(other.CostMultiplier)
                && AreaId == other.AreaId
                && CapabilityMask == other.CapabilityMask
                && IsOneWay == other.IsOneWay
                && IsNonMetric == other.IsNonMetric
                && IsBlocked == other.IsBlocked;
        }

        /// <inheritdoc />
        public override bool Equals(object obj)
        {
            return obj is DynamicBridgeEdge other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.Add(BridgeId);
            hash.Add(FromIslandId);
            hash.Add(FromLocalNodeId);
            hash.Add(FromGlobalNodeId);
            hash.Add(ToIslandId);
            hash.Add(ToLocalNodeId);
            hash.Add(ToGlobalNodeId);
            hash.Add(Kind);
            hash.Add(BaseDistance);
            hash.Add(CostMultiplier);
            hash.Add(AreaId);
            hash.Add(CapabilityMask);
            hash.Add(IsOneWay);
            hash.Add(IsNonMetric);
            hash.Add(IsBlocked);
            return hash.ToHashCode();
        }
    }
}
