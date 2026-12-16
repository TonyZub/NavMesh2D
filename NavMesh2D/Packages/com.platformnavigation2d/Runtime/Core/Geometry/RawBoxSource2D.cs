// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Pure DTO describing a BoxCollider2D-like rectangular geometry source for Core extraction.

using UnityEngine;

namespace PlatformNavigation2D.Core.Geometry
{
    /// <summary>
    /// Pure value descriptor of an oriented 2D box source decoupled from Unity's <c>BoxCollider2D</c>
    /// and <c>Transform</c> (see ADR-001).
    /// </summary>
    public readonly struct RawBoxSource2D
    {
        /// <summary>
        /// Identifier of the originating collider or source (e.g. <c>Collider2D.GetInstanceID()</c>).
        /// </summary>
        public int SourceId { get; }

        /// <summary>
        /// Navigation area index in <c>[0, 31]</c> (default <c>0</c> = walkable).
        /// </summary>
        public byte AreaId { get; }

        /// <summary>
        /// Local box width and height in collider local space (<c>BoxCollider2D.size</c>).
        /// </summary>
        public Vector2 Size { get; }

        /// <summary>
        /// Local center offset in object space (<c>Collider2D.offset</c>).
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
        /// Optional box edge radius (<c>BoxCollider2D.edgeRadius</c>); non-zero values emit a diagnostic in Sprint 1.
        /// </summary>
        public float EdgeRadius { get; }

        /// <summary>
        /// Initializes a new <see cref="RawBoxSource2D"/> descriptor.
        /// </summary>
        /// <param name="sourceId">Originating source identifier.</param>
        /// <param name="size">Local box dimensions (width, height) in local units.</param>
        /// <param name="offset">Local center offset in local units.</param>
        /// <param name="localToWorld">Transform matrix into target graph space.</param>
        /// <param name="areaId">Navigation area index in <c>[0, 31]</c>.</param>
        /// <param name="isEnabled">Whether the source is active and enabled.</param>
        /// <param name="isTrigger">Whether the source is a trigger collider.</param>
        /// <param name="layer">Layer index in <c>[0, 31]</c>.</param>
        /// <param name="effector">Optional one-way effector filter.</param>
        /// <param name="baseFlags">Base flags propagated to emitted spans.</param>
        /// <param name="edgeRadius">Optional edge rounding radius in local units.</param>
        public RawBoxSource2D(
            int sourceId,
            Vector2 size,
            Vector2 offset,
            Matrix4x4 localToWorld,
            byte areaId = 0,
            bool isEnabled = true,
            bool isTrigger = false,
            int layer = 0,
            OneWayEffectorInfo effector = default,
            SurfaceSpanFlags baseFlags = SurfaceSpanFlags.None,
            float edgeRadius = 0f)
        {
            SourceId = sourceId;
            Size = size;
            Offset = offset;
            LocalToWorld = localToWorld;
            AreaId = areaId;
            IsEnabled = isEnabled;
            IsTrigger = isTrigger;
            Layer = layer;
            Effector = effector;
            BaseFlags = baseFlags;
            EdgeRadius = edgeRadius;
        }
    }
}
