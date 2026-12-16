// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Pure DTO describing an EdgeCollider2D-like open polyline geometry source for Core extraction.

using System;
using UnityEngine;

namespace PlatformNavigation2D.Core.Geometry
{
    /// <summary>
    /// Pure value descriptor of an open zero-thickness polyline source decoupled from Unity's
    /// <c>EdgeCollider2D</c> and <c>Transform</c> (see ADR-001 and ADR-004).
    /// </summary>
    public readonly struct RawEdgeSource2D
    {
        /// <summary>
        /// Identifier of the originating collider or source (e.g. <c>EdgeCollider2D.GetInstanceID()</c>).
        /// </summary>
        public int SourceId { get; }

        /// <summary>
        /// Raw polyline points in collider local space (<c>EdgeCollider2D.points</c>).
        /// </summary>
        public ReadOnlyMemory<Vector2> LocalPoints { get; }

        /// <summary>
        /// Local vertex offset in object space (<c>Collider2D.offset</c>) added prior to <see cref="LocalToWorld"/>.
        /// </summary>
        public Vector2 Offset { get; }

        /// <summary>
        /// Affine transform mapping object local coordinates into target graph space (world or island local).
        /// </summary>
        public Matrix4x4 LocalToWorld { get; }

        /// <summary>
        /// Navigation area index in <c>[0, 31]</c> (default <c>0</c> = walkable).
        /// </summary>
        public byte AreaId { get; }

        /// <summary>
        /// Side emission policy controlling which side(s) of the open chain generate surface spans.
        /// </summary>
        public EdgeSurfacePolicy EdgePolicy { get; }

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
        /// Optional edge rounding radius in local units (<c>EdgeCollider2D.edgeRadius</c>);
        /// non-zero values emit <see cref="GeometryDiagnosticCode.UnsupportedEdgeRadius"/> in v1 (see ADR-004).
        /// </summary>
        public float EdgeRadius { get; }

        /// <summary>
        /// Initializes a new <see cref="RawEdgeSource2D"/> descriptor.
        /// </summary>
        /// <param name="sourceId">Originating source identifier.</param>
        /// <param name="localPoints">Ordered polyline points in collider local space.</param>
        /// <param name="offset">Local offset added to each point before matrix transformation.</param>
        /// <param name="localToWorld">Transform matrix into target graph space.</param>
        /// <param name="areaId">Navigation area index in <c>[0, 31]</c>.</param>
        /// <param name="edgePolicy">Side emission policy (defaults to <see cref="EdgeSurfacePolicy.BothSides"/>).</param>
        /// <param name="isEnabled">Whether the source is active and enabled.</param>
        /// <param name="isTrigger">Whether the source is a trigger collider.</param>
        /// <param name="layer">Layer index in <c>[0, 31]</c>.</param>
        /// <param name="effector">Optional one-way effector filter.</param>
        /// <param name="baseFlags">Base flags propagated to emitted spans.</param>
        /// <param name="edgeRadius">Optional edge radius in local units.</param>
        public RawEdgeSource2D(
            int sourceId,
            ReadOnlyMemory<Vector2> localPoints,
            Vector2 offset,
            Matrix4x4 localToWorld,
            byte areaId = 0,
            EdgeSurfacePolicy edgePolicy = EdgeSurfacePolicy.BothSides,
            bool isEnabled = true,
            bool isTrigger = false,
            int layer = 0,
            OneWayEffectorInfo effector = default,
            SurfaceSpanFlags baseFlags = SurfaceSpanFlags.None,
            float edgeRadius = 0f)
        {
            SourceId = sourceId;
            LocalPoints = localPoints;
            Offset = offset;
            LocalToWorld = localToWorld;
            AreaId = areaId;
            EdgePolicy = edgePolicy;
            IsEnabled = isEnabled;
            IsTrigger = isTrigger;
            Layer = layer;
            Effector = effector;
            BaseFlags = baseFlags;
            EdgeRadius = edgeRadius;
        }
    }
}
