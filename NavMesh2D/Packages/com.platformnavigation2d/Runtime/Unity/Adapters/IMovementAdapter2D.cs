// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Controller-independent locomotion interface bridging NavigationAgent2D and character controllers.

using System;
using UnityEngine;
using PlatformNavigation2D.Core.Traversal;

namespace PlatformNavigation2D.Unity.Adapters
{
    /// <summary>
    /// Controller-independent locomotion adapter invoked by <see cref="Components.NavigationAgent2D"/>
    /// to execute surface motion and off-mesh traversals without coupling navigation to
    /// <see cref="Rigidbody2D"/> or any specific character controller (see ADR-006 section 3.3.3).
    /// </summary>
    public interface IMovementAdapter2D
    {
        /// <summary>
        /// Current 2D world-space position of the controlled actor.
        /// </summary>
        Vector2 CurrentPosition { get; }

        /// <summary>
        /// Returns <c>true</c> while this adapter currently owns execution of an off-mesh traversal.
        /// </summary>
        bool IsExecutingTraversal { get; }

        /// <summary>
        /// Advances linear motion (<c>Walk</c>, <c>Step</c>, or link approach) along a surface for one tick.
        /// </summary>
        /// <param name="command">
        /// Current frame's locomotion command carrying direction, normal, and target point.
        /// </param>
        /// <param name="deltaTime">Elapsed frame time in seconds.</param>
        void MoveAlongSurface(in SurfaceFollowCommand command, float deltaTime);

        /// <summary>
        /// Halts surface locomotion (called on arrival, explicit <c>Stop()</c>, or unrecoverable path loss).
        /// </summary>
        void StopMovement();

        /// <summary>
        /// Starts executing an off-mesh traversal segment (<c>Jump</c>, <c>Drop</c>, <c>Climb</c>,
        /// <c>Ladder</c>, <c>RidePlatform</c>, <c>Teleport</c>, or <c>Custom</c>).
        /// </summary>
        /// <param name="traversal">
        /// Active traversal snapshot containing the unique <see cref="ActiveTraversalInfo.ExecutionToken"/>.
        /// </param>
        /// <param name="onCompleted">
        /// Pre-cached callback to invoke with <paramref name="traversal"/>'s <c>ExecutionToken</c> upon completion.
        /// </param>
        /// <param name="onFailed">
        /// Pre-cached callback to invoke with <paramref name="traversal"/>'s <c>ExecutionToken</c> upon failure.
        /// </param>
        void BeginTraversal(in ActiveTraversalInfo traversal, Action<int> onCompleted, Action<int> onFailed);

        /// <summary>
        /// Continues executing an active off-mesh traversal for one frame.
        /// </summary>
        /// <param name="traversal">Updated traversal snapshot including elapsed execution time.</param>
        /// <param name="deltaTime">Elapsed frame time in seconds.</param>
        void TickTraversal(in ActiveTraversalInfo traversal, float deltaTime);

        /// <summary>
        /// Atomically cancels the active traversal matching <paramref name="executionToken"/> and ensures
        /// neither <c>onCompleted</c> nor <c>onFailed</c> is invoked for that token afterward.
        /// </summary>
        /// <param name="executionToken">Token of the traversal being cancelled.</param>
        void CancelTraversal(int executionToken);
    }
}
