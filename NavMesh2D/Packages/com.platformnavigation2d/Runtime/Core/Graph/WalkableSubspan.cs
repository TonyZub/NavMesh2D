// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Represents a clearance-validated walkable sub-interval of a DirectedSurfaceSpan.

using System;
using PlatformNavigation2D.Core.Geometry;

namespace PlatformNavigation2D.Core.Graph
{
    /// <summary>
    /// Immutable clearance-validated walkable sub-interval of a <see cref="DirectedSurfaceSpan"/>
    /// generated for a specific <c>AgentProfile</c> (see ADR-005 section 3.2 and 3.3).
    /// </summary>
    public readonly struct WalkableSubspan : IEquatable<WalkableSubspan>
    {
        /// <summary>
        /// Sentinel identifier indicating an unassigned or invalid subspan.
        /// </summary>
        public const int InvalidId = -1;

        /// <summary>
        /// Dense deterministic subspan index (<c>0..M-1</c>).
        /// </summary>
        public int Id { get; }

        /// <summary>
        /// Index of the owning <see cref="DirectedSurfaceSpan"/> in <see cref="SurfaceGraph.Spans"/>.
        /// </summary>
        public int SpanId { get; }

        /// <summary>
        /// Start parametric coordinate along the owning span in <c>[0, 1]</c>.
        /// </summary>
        public float StartT { get; }

        /// <summary>
        /// End parametric coordinate along the owning span in <c>[StartT, 1]</c>.
        /// </summary>
        public float EndT { get; }

        /// <summary>
        /// Routing node index at <see cref="StartT"/> in <see cref="SurfaceGraph.Nodes"/>.
        /// </summary>
        public int StartNodeId { get; }

        /// <summary>
        /// Routing node index at <see cref="EndT"/> in <see cref="SurfaceGraph.Nodes"/>.
        /// </summary>
        public int EndNodeId { get; }

        /// <summary>
        /// Measured minimum vertical clearance above this subspan along the outward normal (clamped at 100 units).
        /// </summary>
        public float MeasuredClearance { get; }

        /// <summary>
        /// Navigation area index inherited from the owning span (<c>0..31</c>).
        /// </summary>
        public byte AreaId { get; }

        /// <summary>
        /// Geometric and semantic flags inherited from the owning span.
        /// </summary>
        public SurfaceSpanFlags Flags { get; }

        /// <summary>
        /// Initializes a new <see cref="WalkableSubspan"/>.
        /// </summary>
        /// <param name="id">Dense subspan identifier.</param>
        /// <param name="spanId">Owning span identifier.</param>
        /// <param name="startT">Start parametric coordinate in <c>[0, 1]</c>.</param>
        /// <param name="endT">End parametric coordinate in <c>[startT, 1]</c>.</param>
        /// <param name="startNodeId">Routing node index at <paramref name="startT"/>.</param>
        /// <param name="endNodeId">Routing node index at <paramref name="endT"/>.</param>
        /// <param name="measuredClearance">Minimum measured clearance along the outward normal in world units.</param>
        /// <param name="areaId">Navigation area index in <c>[0, 31]</c>.</param>
        /// <param name="flags">Span modifier flags.</param>
        public WalkableSubspan(
            int id,
            int spanId,
            float startT,
            float endT,
            int startNodeId,
            int endNodeId,
            float measuredClearance,
            byte areaId,
            SurfaceSpanFlags flags)
        {
            Id = id;
            SpanId = spanId;
            StartT = startT;
            EndT = endT;
            StartNodeId = startNodeId;
            EndNodeId = endNodeId;
            MeasuredClearance = measuredClearance;
            AreaId = areaId;
            Flags = flags;
        }

        /// <inheritdoc />
        public bool Equals(WalkableSubspan other)
        {
            return Id == other.Id
                && SpanId == other.SpanId
                && StartT.Equals(other.StartT)
                && EndT.Equals(other.EndT)
                && StartNodeId == other.StartNodeId
                && EndNodeId == other.EndNodeId
                && MeasuredClearance.Equals(other.MeasuredClearance)
                && AreaId == other.AreaId
                && Flags == other.Flags;
        }

        /// <inheritdoc />
        public override bool Equals(object obj)
        {
            return obj is WalkableSubspan other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.Add(Id);
            hash.Add(SpanId);
            hash.Add(StartT);
            hash.Add(EndT);
            hash.Add(StartNodeId);
            hash.Add(EndNodeId);
            hash.Add(MeasuredClearance);
            hash.Add(AreaId);
            hash.Add(Flags);
            return hash.ToHashCode();
        }
    }
}
