// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Represents a resolved off-mesh traversal link stored inside a baked SurfaceGraph.

using System;

namespace PlatformNavigation2D.Core.Graph
{
    /// <summary>
    /// Immutable resolved off-mesh link stored in <see cref="SurfaceGraph.Links"/> with snapped surface
    /// anchors, routing node indices, and runtime toggle metadata (see ADR-006 section 3.1.2).
    /// </summary>
    public readonly struct OffMeshLink2D : IEquatable<OffMeshLink2D>
    {
        /// <summary>
        /// Sentinel identifier indicating an edge or waypoint not associated with an off-mesh link.
        /// </summary>
        public const int InvalidId = -1;

        /// <summary>
        /// Dense deterministic link identifier (<c>0..LinkCount-1</c>).
        /// </summary>
        public int Id { get; }

        /// <summary>
        /// Originating source identifier (e.g. <c>NavigationLink2D.GetInstanceID()</c>).
        /// </summary>
        public int SourceId { get; }

        /// <summary>
        /// Routing node index at the resolved start surface anchor.
        /// </summary>
        public int StartNodeId { get; }

        /// <summary>
        /// Routing node index at the resolved end surface anchor.
        /// </summary>
        public int EndNodeId { get; }

        /// <summary>
        /// Resolved start surface projection.
        /// </summary>
        public SurfacePoint StartSurface { get; }

        /// <summary>
        /// Resolved end surface projection.
        /// </summary>
        public SurfacePoint EndSurface { get; }

        /// <summary>
        /// Semantic traversal kind.
        /// </summary>
        public TraversalKind Kind { get; }

        /// <summary>
        /// Indicates whether symmetric reverse traversal is enabled.
        /// </summary>
        public bool IsBidirectional { get; }

        /// <summary>
        /// Navigation area index (<c>0..31</c>).
        /// </summary>
        public byte AreaId { get; }

        /// <summary>
        /// Base distance or explicit cost in world/cost units.
        /// </summary>
        public float BaseDistance { get; }

        /// <summary>
        /// Static cost multiplier (<c>&gt;= 1.0</c> for metric links).
        /// </summary>
        public float CostMultiplier { get; }

        /// <summary>
        /// Indicates whether this link breaks Euclidean metric admissibility (e.g. teleport or sub-Euclidean cost).
        /// </summary>
        public bool IsNonMetric { get; }

        /// <summary>
        /// Initial enabled state baked into the graph (runtime state is managed via <see cref="SurfaceGraph.SetLinkEnabled"/>).
        /// </summary>
        public bool DefaultEnabled { get; }

        /// <summary>
        /// Required <see cref="Profiles.TraversalCapabilities"/> bitmask.
        /// </summary>
        public uint RequiredCapabilityMask { get; }

        /// <summary>
        /// Custom executor identifier for <see cref="TraversalKind.Custom"/> links.
        /// </summary>
        public int ExecutorId { get; }

        /// <summary>
        /// Initializes a new resolved <see cref="OffMeshLink2D"/>.
        /// </summary>
        public OffMeshLink2D(
            int id,
            int sourceId,
            int startNodeId,
            int endNodeId,
            SurfacePoint startSurface,
            SurfacePoint endSurface,
            TraversalKind kind,
            bool isBidirectional,
            byte areaId,
            float baseDistance,
            float costMultiplier,
            bool isNonMetric,
            bool defaultEnabled,
            uint requiredCapabilityMask,
            int executorId)
        {
            Id = id;
            SourceId = sourceId;
            StartNodeId = startNodeId;
            EndNodeId = endNodeId;
            StartSurface = startSurface;
            EndSurface = endSurface;
            Kind = kind;
            IsBidirectional = isBidirectional;
            AreaId = areaId;
            BaseDistance = baseDistance;
            CostMultiplier = costMultiplier;
            IsNonMetric = isNonMetric;
            DefaultEnabled = defaultEnabled;
            RequiredCapabilityMask = requiredCapabilityMask;
            ExecutorId = executorId;
        }

        /// <inheritdoc />
        public bool Equals(OffMeshLink2D other)
        {
            return Id == other.Id
                && SourceId == other.SourceId
                && StartNodeId == other.StartNodeId
                && EndNodeId == other.EndNodeId
                && StartSurface.Equals(other.StartSurface)
                && EndSurface.Equals(other.EndSurface)
                && Kind == other.Kind
                && IsBidirectional == other.IsBidirectional
                && AreaId == other.AreaId
                && BaseDistance.Equals(other.BaseDistance)
                && CostMultiplier.Equals(other.CostMultiplier)
                && IsNonMetric == other.IsNonMetric
                && DefaultEnabled == other.DefaultEnabled
                && RequiredCapabilityMask == other.RequiredCapabilityMask
                && ExecutorId == other.ExecutorId;
        }

        /// <inheritdoc />
        public override bool Equals(object obj)
        {
            return obj is OffMeshLink2D other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.Add(Id);
            hash.Add(SourceId);
            hash.Add(StartNodeId);
            hash.Add(EndNodeId);
            hash.Add(StartSurface);
            hash.Add(EndSurface);
            hash.Add(Kind);
            hash.Add(IsBidirectional);
            hash.Add(AreaId);
            hash.Add(BaseDistance);
            hash.Add(CostMultiplier);
            hash.Add(IsNonMetric);
            hash.Add(DefaultEnabled);
            hash.Add(RequiredCapabilityMask);
            hash.Add(ExecutorId);
            return hash.ToHashCode();
        }
    }
}
