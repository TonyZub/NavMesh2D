// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Enumerates per-frame control commands emitted by SurfacePathFollower.

namespace PlatformNavigation2D.Core.Traversal
{
    /// <summary>
    /// High-level per-frame command returned by <see cref="SurfacePathFollower.Tick"/>
    /// (see ADR-006 section 3.2.3).
    /// </summary>
    public enum SurfaceFollowCommandKind : byte
    {
        /// <summary>
        /// No active movement command (agent has no path or is waiting on a failure cooldown).
        /// </summary>
        None = 0,

        /// <summary>
        /// Move linearly along the supporting surface toward <c>TargetPoint</c> with <c>DesiredDirection</c>
        /// and <c>DesiredSurfaceNormal</c>.
        /// </summary>
        MoveAlongSurface = 1,

        /// <summary>
        /// Begin executing the off-mesh traversal described in <c>Traversal</c> (emitted on the single start frame).
        /// </summary>
        StartTraversal = 2,

        /// <summary>
        /// Continue ticking the active off-mesh traversal described in <c>Traversal</c>.
        /// </summary>
        ContinueTraversal = 3,

        /// <summary>
        /// Cancel the active off-mesh traversal (for example due to timeout) using <c>Traversal.ExecutionToken</c>.
        /// </summary>
        CancelTraversal = 4,

        /// <summary>
        /// Agent has reached the end of the current path.
        /// </summary>
        Arrived = 5,

        /// <summary>
        /// Path follower requests a path replan (for example after traversal failure or timeout).
        /// </summary>
        RequestReplan = 6
    }
}
