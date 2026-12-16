// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Describes a single target-space 2D contour passed into ContourNormalizer.

using System;
using UnityEngine;

namespace PlatformNavigation2D.Core.Geometry
{
    /// <summary>
    /// Immutable descriptor of a 2D contour already transformed into target graph space
    /// ready for normalization by <see cref="ContourNormalizer"/>.
    /// </summary>
    public readonly struct ContourInput2D
    {
        /// <summary>
        /// Identifier of the originating source collider or geometry provider.
        /// Closed contours sharing the same <see cref="SourceId"/> participate in even-odd hole nesting.
        /// </summary>
        public int SourceId { get; }

        /// <summary>
        /// Navigation area index in <c>[0, 31]</c> (default <c>0</c> = walkable).
        /// </summary>
        public byte AreaId { get; }

        /// <summary>
        /// Topological kind of the contour (<see cref="ContourKind.ClosedSolid"/> or <see cref="ContourKind.OpenChain"/>).
        /// </summary>
        public ContourKind Kind { get; }

        /// <summary>
        /// Side emission policy for <see cref="ContourKind.OpenChain"/> contours.
        /// </summary>
        public EdgeSurfacePolicy EdgePolicy { get; }

        /// <summary>
        /// Indicates whether the source transform had a negative 2D determinant (<c>det(A) &lt; 0</c>).
        /// Used for one-sided <see cref="ContourKind.OpenChain"/> orientation recovery; closed solids
        /// always recover winding geometrically via signed area and even-odd nesting.
        /// </summary>
        public bool IsMirrored { get; }

        /// <summary>
        /// Additional base flags propagated to emitted spans (for example <see cref="SurfaceSpanFlags.IsDynamic"/>).
        /// </summary>
        public SurfaceSpanFlags BaseFlags { get; }

        /// <summary>
        /// Optional one-way platform effector arc descriptor in target graph space.
        /// </summary>
        public OneWayEffectorInfo Effector { get; }

        /// <summary>
        /// Contour vertex positions in target graph space.
        /// </summary>
        public ReadOnlyMemory<Vector2> Vertices { get; }

        /// <summary>
        /// When <c>true</c>, closed sub-polygons sharing the same <see cref="SourceId"/> undergo
        /// shared internal edge cancellation before hole nesting (used for <c>CompositeCollider2D.GeometryType.Polygons</c>).
        /// </summary>
        public bool CancelSharedInternalEdges { get; }

        /// <summary>
        /// Initializes a new <see cref="ContourInput2D"/> descriptor.
        /// </summary>
        /// <param name="sourceId">Originating source identifier used for diagnostics and hole grouping.</param>
        /// <param name="vertices">Vertex coordinates in target graph space.</param>
        /// <param name="areaId">Navigation area index in <c>[0, 31]</c>.</param>
        /// <param name="kind">Closed solid contour or open chain.</param>
        /// <param name="edgePolicy">Side policy when <paramref name="kind"/> is <see cref="ContourKind.OpenChain"/>.</param>
        /// <param name="isMirrored">Whether the source transform inverted handedness (<c>det(A) &lt; 0</c>).</param>
        /// <param name="baseFlags">Base flags propagated to emitted spans.</param>
        /// <param name="effector">Optional one-way effector filter in target graph space.</param>
        /// <param name="cancelSharedInternalEdges">
        /// When <c>true</c>, merges abutting convex sub-polygons of the same <paramref name="sourceId"/>
        /// by cancelling opposing shared half-edges (see ADR-004).
        /// </param>
        public ContourInput2D(
            int sourceId,
            ReadOnlyMemory<Vector2> vertices,
            byte areaId = 0,
            ContourKind kind = ContourKind.ClosedSolid,
            EdgeSurfacePolicy edgePolicy = EdgeSurfacePolicy.BothSides,
            bool isMirrored = false,
            SurfaceSpanFlags baseFlags = SurfaceSpanFlags.None,
            OneWayEffectorInfo effector = default,
            bool cancelSharedInternalEdges = false)
        {
            SourceId = sourceId;
            Vertices = vertices;
            AreaId = areaId;
            Kind = kind;
            EdgePolicy = edgePolicy;
            IsMirrored = isMirrored;
            BaseFlags = baseFlags;
            Effector = effector;
            CancelSharedInternalEdges = cancelSharedInternalEdges;
        }
    }
}
