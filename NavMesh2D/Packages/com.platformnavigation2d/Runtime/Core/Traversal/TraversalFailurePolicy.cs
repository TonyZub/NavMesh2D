// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Configures recovery behavior when an off-mesh traversal fails or times out.

namespace PlatformNavigation2D.Core.Traversal
{
    /// <summary>
    /// Recovery strategy applied by <see cref="SurfacePathFollower"/> after a traversal reports
    /// <see cref="TraversalOutcome.Failed"/> or <see cref="TraversalOutcome.TimedOut"/> (see ADR-006 section 3.2.3).
    /// </summary>
    public enum TraversalFailurePolicy : byte
    {
        /// <summary>
        /// Immediately request a path replan on the next tick.
        /// </summary>
        ReplanImmediately = 0,

        /// <summary>
        /// Wait <c>FailureReplanCooldownSeconds</c> before requesting a path replan.
        /// </summary>
        ReplanAfterCooldown = 1,

        /// <summary>
        /// Stop following the current path without triggering automatic replanning.
        /// </summary>
        StopOnFailure = 2
    }
}
