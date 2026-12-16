// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Specifies validation policy for off-mesh traversal links during bake and editor inspection.

namespace PlatformNavigation2D.Core.Graph
{
    /// <summary>
    /// Controls how off-mesh links are validated during graph construction and editor checks (see ADR-006).
    /// </summary>
    public enum LinkValidationPolicy : byte
    {
        /// <summary>
        /// Validates only anchor surface snapping, agent dimension caps, and non-degeneracy (default in M3).
        /// </summary>
        AnchorsOnly = 0,

        /// <summary>
        /// Additionally validates jump links using <see cref="ParabolicJumpReachabilityValidator"/>
        /// under explicit ballistic assumptions.
        /// </summary>
        ParabolicEnvelope = 1
    }
}
