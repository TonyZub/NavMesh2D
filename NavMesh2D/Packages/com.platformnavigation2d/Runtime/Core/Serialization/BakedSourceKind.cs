// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Classifies the geometric source kind stored in BakedSourceRecord metadata.

namespace PlatformNavigation2D.Core.Serialization
{
    /// <summary>
    /// Kind of geometry source recorded in <see cref="BakedSourceRecord"/> (see ADR-004).
    /// </summary>
    public enum BakedSourceKind : byte
    {
        /// <summary>
        /// Unspecified or custom geometry provider.
        /// </summary>
        Unknown = 0,

        /// <summary>
        /// Rectangular box source (<c>BoxCollider2D</c> / <c>RawBoxSource2D</c>).
        /// </summary>
        Box = 1,

        /// <summary>
        /// Closed polygon source (<c>PolygonCollider2D</c> / <c>RawContourSource2D</c>).
        /// </summary>
        Polygon = 2,

        /// <summary>
        /// Open polyline source (<c>EdgeCollider2D</c> / <c>RawEdgeSource2D</c>).
        /// </summary>
        Edge = 3,

        /// <summary>
        /// Composite multi-contour source (<c>CompositeCollider2D</c>, including merged <c>TilemapCollider2D</c>).
        /// </summary>
        Composite = 4
    }
}
