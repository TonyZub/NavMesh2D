// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Enumerates lifecycle states of the zero-GC off-mesh TraversalStateMachine.

namespace PlatformNavigation2D.Core.Traversal
{
    /// <summary>
    /// Lifecycle state of an active or finished off-mesh traversal action (see ADR-006 section 3.2.2).
    /// </summary>
    public enum TraversalState : byte
    {
        /// <summary>
        /// No off-mesh traversal is queued or active.
        /// </summary>
        Idle = 0,

        /// <summary>
        /// Traversal segment has been queued and awaits initial approach evaluation.
        /// </summary>
        Pending = 1,

        /// <summary>
        /// Agent is moving toward the segment's takeoff/entry anchor position.
        /// </summary>
        Approaching = 2,

        /// <summary>
        /// External movement adapter owns execution of the traversal action under an <c>ExecutionToken</c>.
        /// </summary>
        Executing = 3,

        /// <summary>
        /// Traversal completed successfully.
        /// </summary>
        Completed = 4,

        /// <summary>
        /// Traversal reported failure (for example missed landing or blocked trajectory).
        /// </summary>
        Failed = 5,

        /// <summary>
        /// Traversal was explicitly cancelled before completion.
        /// </summary>
        Cancelled = 6,

        /// <summary>
        /// Traversal exceeded its configured <c>TimeoutSeconds</c> duration without completing.
        /// </summary>
        TimedOut = 7
    }
}
