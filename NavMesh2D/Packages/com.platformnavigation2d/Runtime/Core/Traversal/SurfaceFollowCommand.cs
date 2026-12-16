// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Immutable per-frame locomotion command emitted by SurfacePathFollower to movement adapters.

using UnityEngine;
using PlatformNavigation2D.Core.Graph;

namespace PlatformNavigation2D.Core.Traversal
{
    /// <summary>
    /// Immutable per-frame command emitted by <see cref="SurfacePathFollower.Tick"/> decoupling
    /// navigation from physics and controller implementation (see ADR-006 section 3.2.3).
    /// </summary>
    public readonly struct SurfaceFollowCommand
    {
        /// <summary>
        /// Command action kind for the current tick.
        /// </summary>
        public SurfaceFollowCommandKind Kind { get; }

        /// <summary>
        /// Desired unit movement direction in world space (for <see cref="SurfaceFollowCommandKind.MoveAlongSurface"/>).
        /// </summary>
        public Vector2 DesiredDirection { get; }

        /// <summary>
        /// Desired unit outward surface normal in world space (supports 0 deg floor, 90 deg wall, 180 deg ceiling).
        /// </summary>
        public Vector2 DesiredSurfaceNormal { get; }

        /// <summary>
        /// Current target anchor or waypoint position in world space.
        /// </summary>
        public Vector2 TargetPoint { get; }

        /// <summary>
        /// Remaining Euclidean distance in world units along the path from the agent's current position.
        /// </summary>
        public float RemainingDistance { get; }

        /// <summary>
        /// Semantic <see cref="TraversalKind"/> of the active segment.
        /// </summary>
        public TraversalKind CurrentKind { get; }

        /// <summary>
        /// Snapshot of the active or newly terminated off-mesh traversal (when applicable).
        /// </summary>
        public ActiveTraversalInfo Traversal { get; }

        /// <summary>
        /// Initializes a new <see cref="SurfaceFollowCommand"/>.
        /// </summary>
        public SurfaceFollowCommand(
            SurfaceFollowCommandKind kind,
            Vector2 desiredDirection,
            Vector2 desiredSurfaceNormal,
            Vector2 targetPoint,
            float remainingDistance,
            TraversalKind currentKind,
            in ActiveTraversalInfo traversal)
        {
            Kind = kind;
            DesiredDirection = desiredDirection;
            DesiredSurfaceNormal = desiredSurfaceNormal;
            TargetPoint = targetPoint;
            RemainingDistance = remainingDistance;
            CurrentKind = currentKind;
            Traversal = traversal;
        }
    }
}
