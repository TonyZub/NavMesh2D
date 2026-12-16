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
        /// Returns <c>true</c> for continuous surface locomotion (<see cref="TraversalKind.Walk"/> or <see cref="TraversalKind.Step"/>).
        /// </summary>
        public bool IsLinearSurfaceMotion => Kind == TraversalKind.Walk || Kind == TraversalKind.Step;

        /// <summary>
        /// Returns <c>true</c> when this segment must be delegated to an external traversal executor via
        /// <see cref="TraversalStateMachine"/>.
        /// </summary>
        public bool RequiresExternalExecutor => !IsLinearSurfaceMotion;

        /// <summary>
        /// Initializes a new <see cref="TraversalSegment"/>.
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
                && Length.Equals(other.Length);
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
            return hash.ToHashCode();
        }
    }
}
