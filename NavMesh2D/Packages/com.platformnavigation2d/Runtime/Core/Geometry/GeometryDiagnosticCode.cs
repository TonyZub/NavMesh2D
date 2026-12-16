// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Defines diagnostic codes emitted during 2D geometry extraction and normalization.

namespace PlatformNavigation2D.Core.Geometry
{
    /// <summary>
    /// Machine-readable diagnostic codes produced by geometry extraction and normalization (see ADR-001, ADR-002).
    /// </summary>
    public enum GeometryDiagnosticCode : byte
    {
        /// <summary>
        /// No diagnostic issue.
        /// </summary>
        None = 0,

        /// <summary>
        /// Transform matrix has near-zero 2D determinant or non-finite entries and was discarded.
        /// </summary>
        DegenerateTransform = 1,

        /// <summary>
        /// Transform contains noticeable out-of-plane 3D tilt relative to the XY navigation plane.
        /// </summary>
        NonPlanarTransform = 2,

        /// <summary>
        /// Contour had too few vertices, near-zero area, non-finite coordinates, or collapsed during cleanup.
        /// </summary>
        DegenerateContour = 3,

        /// <summary>
        /// Non-adjacent edges of a contour intersect or overlap each other.
        /// </summary>
        SelfIntersection = 4,

        /// <summary>
        /// Source collider uses a non-zero edge radius not yet approximated in the current extraction pass.
        /// </summary>
        UnsupportedEdgeRadius = 5,

        /// <summary>
        /// Source collider type is not directly supported without a composite wrapper (for example standalone TilemapCollider2D).
        /// </summary>
        UnsupportedColliderType = 6,

        /// <summary>
        /// Composite polygon sub-paths left an open or non-manifold boundary after shared-edge cancellation;
        /// switching CompositeCollider2D to GeometryType.Outlines is recommended.
        /// </summary>
        UnresolvedCompositeSeam = 7
    }
}
