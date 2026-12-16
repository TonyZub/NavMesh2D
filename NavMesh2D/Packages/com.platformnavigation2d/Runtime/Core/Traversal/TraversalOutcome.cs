// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Enumerates terminal outcomes emitted when a traversal action finishes.

namespace PlatformNavigation2D.Core.Traversal
{
    /// <summary>
    /// Terminal outcome of an off-mesh traversal action reported to listeners (see ADR-006 section 3.2.2).
    /// </summary>
    public enum TraversalOutcome : byte
    {
        /// <summary>
        /// Traversal finished successfully at its target anchor.
        /// </summary>
        Completed = 0,

        /// <summary>
        /// Traversal failed during execution.
        /// </summary>
        Failed = 1,

        /// <summary>
        /// Traversal was cancelled prior to completion.
        /// </summary>
        Cancelled = 2,

        /// <summary>
        /// Traversal timed out without reporting completion.
        /// </summary>
        TimedOut = 3
    }
}
