// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Pure DTO describing a single local-space polygon or chain path for Core extraction.

using System;
using UnityEngine;

namespace PlatformNavigation2D.Core.Geometry
{
    /// <summary>
    /// Pure value descriptor of a single local-space contour path decoupled from Unity's
    /// <c>PolygonCollider2D</c> and <c>Transform</c> (see ADR-001).
    /// </summary>
    /// <remarks>
    /// Multi-path colliders (including exterior shells and interior holes) submit one
    /// <see cref="RawContourSource2D"/> per path sharing the same <see cref="SourceId"/>.
    /// </remarks>
    public readonly struct RawContourSource2D
    {
        /// <summary>
        /// Identifier of the originating collider or source (e.g. <c>Collider2D.GetInstanceID()</c>).
        /// Closed paths sharing the same <see cref="SourceId"/> participate in even-odd hole nesting.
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
        /// Side policy used when <see cref="Kind"/> is <see cref="ContourKind.OpenChain"/>.
        /// </summary>
        public EdgeSurfacePolicy EdgePolicy { get; }

        /// <summary>
        /// Local vertex offset in object space (<c>Collider2D.offset</c>) added prior to <see cref="LocalToWorld"/>.
        /// </summary>
        public Vector2 Offset { get; }

        /// <summary>
        /// Affine transform mapping object local coordinates into target graph space (world or island local).
        /// </summary>
        public Matrix4x4 LocalToWorld { get; }

        /// <summary>
        /// Indicates whether the source is active and enabled (in Unity: <c>collider.enabled &amp;&amp; activeInHierarchy</c>).
        /// </summary>
        public bool IsEnabled { get; }

        /// <summary>
        /// Indicates whether the source collider is configured as a trigger (<c>Collider2D.isTrigger</c>).
        /// </summary>
        public bool IsTrigger { get; }

        /// <summary>
        /// Unity layer index in <c>[0, 31]</c> used for <see cref="GeometryExtractionFilter"/> matching.
        /// </summary>
        public int Layer { get; }

        /// <summary>
        /// Optional one-way platform effector descriptor in target graph space.
        /// </summary>
        public OneWayEffectorInfo Effector { get; }

        /// <summary>
        /// Base flags propagated to generated spans (for example <see cref="SurfaceSpanFlags.IsDynamic"/>).
        /// </summary>
        public SurfaceSpanFlags BaseFlags { get; }

        /// <summary>
        /// Raw vertices in collider local space (prior to applying <see cref="Offset"/> and <see cref="LocalToWorld"/>).
        /// </summary>
        public ReadOnlyMemory<Vector2> LocalVertices { get; }

        /// <summary>
        /// When <c>true</c>, closed sub-polygons sharing the same <see cref="SourceId"/> undergo
        /// shared internal edge cancellation (for <c>CompositeCollider2D.GeometryType.Polygons</c>, see ADR-004).
        /// </summary>
        public bool CancelSharedInternalEdges { get; }

        /// <summary>
        /// Initializes a new <see cref="RawContourSource2D"/> descriptor.
        /// </summary>
        /// <param name="sourceId">Originating source identifier used for diagnostics and hole grouping.</param>
        /// <param name="localVertices">Raw vertices in collider local space.</param>
        /// <param name="offset">Local offset added to each vertex before matrix transformation.</param>
        /// <param name="localToWorld">Transform matrix into target graph space.</param>
        /// <param name="areaId">Navigation area index in <c>[0, 31]</c>.</param>
        /// <param name="kind">Closed solid boundary or open chain.</param>
        /// <param name="edgePolicy">Side policy for open chains.</param>
        /// <param name="isEnabled">Whether the source is active and enabled.</param>
        /// <param name="isTrigger">Whether the source is a trigger collider.</param>
        /// <param name="layer">Layer index in <c>[0, 31]</c>.</param>
        /// <param name="effector">Optional one-way effector filter.</param>
        /// <param name="baseFlags">Base flags propagated to emitted spans.</param>
        /// <param name="cancelSharedInternalEdges">
        /// When <c>true</c>, cancels abutting internal half-edges among sub-polygons with the same <paramref name="sourceId"/>.
        /// </param>
        public RawContourSource2D(
            int sourceId,
            ReadOnlyMemory<Vector2> localVertices,
            Vector2 offset,
            Matrix4x4 localToWorld,
            byte areaId = 0,
            ContourKind kind = ContourKind.ClosedSolid,
            EdgeSurfacePolicy edgePolicy = EdgeSurfacePolicy.BothSides,
            bool isEnabled = true,
            bool isTrigger = false,
            int layer = 0,
            OneWayEffectorInfo effector = default,
            SurfaceSpanFlags baseFlags = SurfaceSpanFlags.None,
            bool cancelSharedInternalEdges = false)
        {
            SourceId = sourceId;
            LocalVertices = localVertices;
            Offset = offset;
            LocalToWorld = localToWorld;
            AreaId = areaId;
            Kind = kind;
            EdgePolicy = edgePolicy;
            IsEnabled = isEnabled;
            IsTrigger = isTrigger;
            Layer = layer;
            Effector = effector;
            BaseFlags = baseFlags;
            CancelSharedInternalEdges = cancelSharedInternalEdges;
        }
    }
}
