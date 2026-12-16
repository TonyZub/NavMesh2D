// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Contract for validating physical jump reachability between two surface anchor points.

using System;
using UnityEngine;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Core.Profiles;

namespace PlatformNavigation2D.Core.Graph
{
    /// <summary>
    /// Pure-C# contract for validating whether a jump transition between two anchors is physically
    /// feasible without colliding with solid obstacles (see ADR-006 section 2.1 and 3.1.3).
    /// </summary>
    public interface IJumpReachabilityValidator
    {
        /// <summary>
        /// Validates jump feasibility from <paramref name="start"/> to <paramref name="end"/>.
        /// </summary>
        /// <param name="start">World-space takeoff surface anchor.</param>
        /// <param name="end">World-space landing surface anchor.</param>
        /// <param name="blockingSpans">Normalized surface spans (one-way spans are ignored as blockers).</param>
        /// <param name="profile">Agent body dimensions (radius and height).</param>
        /// <param name="parameters">Explicit ballistic parameters.</param>
        /// <returns>A <see cref="JumpValidationResult"/> indicating reachability, airtime, apex, and block point.</returns>
        JumpValidationResult ValidateJump(
            Vector2 start,
            Vector2 end,
            ReadOnlySpan<DirectedSurfaceSpan> blockingSpans,
            in AgentProfile profile,
            in JumpReachabilityParams parameters);
    }
}
