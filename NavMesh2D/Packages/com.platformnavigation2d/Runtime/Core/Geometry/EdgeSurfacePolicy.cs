// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Specifies which side(s) of an open zero-thickness chain generate navigation spans.

namespace PlatformNavigation2D.Core.Geometry
{
    /// <summary>
    /// Controls which side(s) of an <see cref="ContourKind.OpenChain"/> emit directed surface spans (see ADR-001).
    /// </summary>
    public enum EdgeSurfacePolicy : byte
    {
        /// <summary>
        /// Emits both forward (<c>A -&gt; B</c>) and reverse (<c>B -&gt; A</c>) spans with opposing normals.
        /// </summary>
        BothSides = 0,

        /// <summary>
        /// Emits only the right-hand normal side of the original chain direction.
        /// </summary>
        RightSideOnly = 1,

        /// <summary>
        /// Emits only the left-hand normal side of the original chain direction.
        /// </summary>
        LeftSideOnly = 2
    }
}
