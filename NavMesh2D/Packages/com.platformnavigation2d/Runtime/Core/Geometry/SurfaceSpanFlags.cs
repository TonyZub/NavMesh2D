// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Defines bit flags describing geometric and semantic properties of a surface span.

using System;

namespace PlatformNavigation2D.Core.Geometry
{
    /// <summary>
    /// Bit flags annotating geometric origin and traversal semantics of a <see cref="DirectedSurfaceSpan"/>.
    /// </summary>
    [Flags]
    public enum SurfaceSpanFlags : ushort
    {
        /// <summary>
        /// Standard static outer solid surface boundary with no special modifiers.
        /// </summary>
        None = 0,

        /// <summary>
        /// Span belongs to an interior hole (cavity) contour oriented clockwise (see ADR-001).
        /// </summary>
        IsHoleBoundary = 1 << 0,

        /// <summary>
        /// Span originated from an open zero-thickness polyline such as an <c>EdgeCollider2D</c>.
        /// </summary>
        IsOpenEdge = 1 << 1,

        /// <summary>
        /// Span represents a one-way pass-through platform surface (e.g. <c>PlatformEffector2D</c>).
        /// </summary>
        IsOneWayPlatform = 1 << 2,

        /// <summary>
        /// Span belongs to a dynamic navigation island rather than the static world.
        /// </summary>
        IsDynamic = 1 << 3
    }
}
