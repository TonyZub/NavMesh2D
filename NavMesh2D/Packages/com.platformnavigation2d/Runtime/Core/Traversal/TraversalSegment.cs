// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Represents a single typed locomotion segment along a calculated 2D navigation path.

using System;
using UnityEngine;
using PlatformNavigation2D.Core.Graph;

namespace PlatformNavigation2D.Core.Traversal
{
    /// <summary>
    /// Immutable semantic locomotion segment built from consecutive <c>PathWaypoint</c> records
    /// (see ADR-006 section 3.2.1).
    /// </summary>
    public readonly struct TraversalSegment : IEquatable<TraversalSegment>
    {
        /// <summary>
        /// Zero-based index of this segment inside its owning <see cref="TraversalSegmentBuffer"/>.
        /// </summary>
        public int Index { get; }

        /// <summary>
        /// Semantic locomotion kind required to traverse this segment.
        /// </summary>
        public TraversalKind Kind { get; }

        /// <summary>
        /// Off-mesh link identifier if this segment crosses an <see cref="OffMeshLink2D"/>,
        /// or <see cref="OffMeshLink2D.InvalidId"/> (<c>-1</c>) for Walk/Step segments.
        /// </summary>
        public int LinkId { get; }

        /// <summary>
        /// Custom executor identifier propagated from the owning <see cref="OffMeshLink2D"/> (<c>0</c> by default).
        /// </summary>
        public int ExecutorId { get; }

        /// <summary>
        /// Navigation area index (<c>0..31</c>) of the destination surface.
        /// </summary>
        public byte AreaId { get; }

        /// <summary>
        /// World-space segment start position.
        /// </summary>
        public Vector2 StartPosition { get; }

        /// <summary>
        /// World-space segment end position.
        /// </summary>
        public Vector2 EndPosition { get; }

        /// <summary>
        /// Unit outward normal at <see cref="StartPosition"/>.
        /// </summary>
        public Vector2 StartNormal { get; }

        /// <summary>
        /// Unit outward normal at <see cref="EndPosition"/>.
        /// </summary>
        public Vector2 EndNormal { get; }

        /// <summary>
        /// Supporting span index at <see cref="StartPosition"/>.
        /// </summary>
        public int StartSpanId { get; }

        /// <summary>
        /// Supporting span index at <see cref="EndPosition"/>.
        /// </summary>
        public int EndSpanId { get; }

        /// <summary>
        /// Euclidean segment length in world units.
        /// </summary>
        public float Length { get; }

        /// <summary>
        /// Owning <see cref="NavigationIsland.IslandId"/> at the segment start (<c>0</c> = static world, see ADR-007).
        /// </summary>
        public int StartIslandId { get; }

        /// <summary>
        /// Owning <see cref="NavigationIsland.IslandId"/> at the segment end (<c>0</c> = static world, see ADR-007).
        /// </summary>
        public int EndIslandId { get; }

        /// <summary>
        /// Supporting <see cref="WalkableSubspan"/> index at the segment start, or <see cref="WalkableSubspan.InvalidId"/>.
        /// </summary>
        public int StartSubspanId { get; }

        /// <summary>
        /// Supporting <see cref="WalkableSubspan"/> index at the segment end, or <see cref="WalkableSubspan.InvalidId"/>.
        /// </summary>
        public int EndSubspanId { get; }

        /// <summary>
        /// Segment start position in <see cref="StartIslandId"/>'s local graph coordinates.
        /// </summary>
        public Vector2 StartLocalPosition { get; }

        /// <summary>
        /// Segment end position in <see cref="EndIslandId"/>'s local graph coordinates.
        /// </summary>
        public Vector2 EndLocalPosition { get; }

        /// <summary>
        /// Unit outward normal at <see cref="StartLocalPosition"/> in <see cref="StartIslandId"/>'s local graph coordinates.
        /// </summary>
        public Vector2 StartLocalNormal { get; }

        /// <summary>
        /// Unit outward normal at <see cref="EndLocalPosition"/> in <see cref="EndIslandId"/>'s local graph coordinates.
        /// </summary>
        public Vector2 EndLocalNormal { get; }

        /// <summary>
        /// Returns <c>true</c> if this segment transitions between two distinct islands.
        /// </summary>
        public bool CrossesIslands => StartIslandId != EndIslandId;

        /// <summary>
        /// Returns <c>true</c> if either endpoint belongs to a dynamic island (<c>IslandId != 0</c>).
        /// </summary>
        public bool ReferencesDynamicIsland =>
            StartIslandId != NavigationIsland.StaticIslandId || EndIslandId != NavigationIsland.StaticIslandId;

        /// <summary>
        /// Returns <c>true</c> for continuous surface locomotion (<see cref="TraversalKind.Walk"/> or <see cref="TraversalKind.Step"/>).
        /// </summary>
        public bool IsLinearSurfaceMotion => Kind == TraversalKind.Walk || Kind == TraversalKind.Step;

        /// <summary>
        /// Returns <c>true</c> when this segment must be delegated to an external traversal executor via
        /// <see cref="TraversalStateMachine"/>.
        /// </summary>
        public bool RequiresExternalExecutor => !IsLinearSurfaceMotion;

        /// <summary>
        /// Initializes a static-world <see cref="TraversalSegment"/> (backwards-compatible with M3 callers).
        /// </summary>
        public TraversalSegment(
            int index,
            TraversalKind kind,
            int linkId,
            int executorId,
            byte areaId,
            Vector2 startPosition,
            Vector2 endPosition,
            Vector2 startNormal,
            Vector2 endNormal,
            int startSpanId,
            int endSpanId,
            float length)
            : this(
                index,
                kind,
                linkId,
                executorId,
                areaId,
                startPosition,
                endPosition,
                startNormal,
                endNormal,
                startSpanId,
                endSpanId,
                length,
                NavigationIsland.StaticIslandId,
                NavigationIsland.StaticIslandId,
                WalkableSubspan.InvalidId,
                WalkableSubspan.InvalidId,
                startPosition,
                endPosition,
                startNormal,
                endNormal)
        {
        }

        /// <summary>
        /// Initializes a multi-island <see cref="TraversalSegment"/> preserving both world-space and island-local anchors.
        /// </summary>
        public TraversalSegment(
            int index,
            TraversalKind kind,
            int linkId,
            int executorId,
            byte areaId,
            Vector2 startPosition,
            Vector2 endPosition,
            Vector2 startNormal,
            Vector2 endNormal,
            int startSpanId,
            int endSpanId,
            float length,
            int startIslandId,
            int endIslandId,
            int startSubspanId,
            int endSubspanId,
            Vector2 startLocalPosition,
            Vector2 endLocalPosition,
            Vector2 startLocalNormal,
            Vector2 endLocalNormal)
        {
            Index = index;
            Kind = kind;
            LinkId = linkId;
            ExecutorId = executorId;
            AreaId = areaId;
            StartPosition = startPosition;
            EndPosition = endPosition;
            StartNormal = startNormal;
            EndNormal = endNormal;
            StartSpanId = startSpanId;
            EndSpanId = endSpanId;
            Length = length;
            StartIslandId = startIslandId;
            EndIslandId = endIslandId;
            StartSubspanId = startSubspanId;
            EndSubspanId = endSubspanId;
            StartLocalPosition = startLocalPosition;
            EndLocalPosition = endLocalPosition;
            StartLocalNormal = startLocalNormal;
            EndLocalNormal = endLocalNormal;
        }

        /// <summary>
        /// Returns a copy of this segment with updated world-space endpoints and normals resolved from live island transforms.
        /// </summary>
        public TraversalSegment WithWorldPose(
            Vector2 startPosition,
            Vector2 endPosition,
            Vector2 startNormal,
            Vector2 endNormal)
        {
            return new TraversalSegment(
                Index,
                Kind,
                LinkId,
                ExecutorId,
                AreaId,
                startPosition,
                endPosition,
                startNormal,
                endNormal,
                StartSpanId,
                EndSpanId,
                Vector2.Distance(startPosition, endPosition),
                StartIslandId,
                EndIslandId,
                StartSubspanId,
                EndSubspanId,
                StartLocalPosition,
                EndLocalPosition,
                StartLocalNormal,
                EndLocalNormal);
        }

        /// <inheritdoc />
        public bool Equals(TraversalSegment other)
        {
            return Index == other.Index
                && Kind == other.Kind
                && LinkId == other.LinkId
                && ExecutorId == other.ExecutorId
                && AreaId == other.AreaId
                && StartPosition.Equals(other.StartPosition)
                && EndPosition.Equals(other.EndPosition)
                && StartNormal.Equals(other.StartNormal)
                && EndNormal.Equals(other.EndNormal)
                && StartSpanId == other.StartSpanId
                && EndSpanId == other.EndSpanId
                && Length.Equals(other.Length)
                && StartIslandId == other.StartIslandId
                && EndIslandId == other.EndIslandId
                && StartSubspanId == other.StartSubspanId
                && EndSubspanId == other.EndSubspanId
                && StartLocalPosition.Equals(other.StartLocalPosition)
                && EndLocalPosition.Equals(other.EndLocalPosition)
                && StartLocalNormal.Equals(other.StartLocalNormal)
                && EndLocalNormal.Equals(other.EndLocalNormal);
        }

        /// <inheritdoc />
        public override bool Equals(object obj)
        {
            return obj is TraversalSegment other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.Add(Index);
            hash.Add(Kind);
            hash.Add(LinkId);
            hash.Add(ExecutorId);
            hash.Add(AreaId);
            hash.Add(StartPosition);
            hash.Add(EndPosition);
            hash.Add(StartNormal);
            hash.Add(EndNormal);
            hash.Add(StartSpanId);
            hash.Add(EndSpanId);
            hash.Add(Length);
            hash.Add(StartIslandId);
            hash.Add(EndIslandId);
            hash.Add(StartSubspanId);
            hash.Add(EndSubspanId);
            hash.Add(StartLocalPosition);
            hash.Add(EndLocalPosition);
            hash.Add(StartLocalNormal);
            hash.Add(EndLocalNormal);
            return hash.ToHashCode();
        }
    }
}
