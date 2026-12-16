// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Zero-GC off-mesh traversal state machine preventing double completion and cancel races.

using UnityEngine;

namespace PlatformNavigation2D.Core.Traversal
{
    /// <summary>
    /// Zero-GC state machine managing the lifecycle of a single non-linear off-mesh traversal
    /// (<c>Pending -&gt; Approaching -&gt; Executing -&gt; Completed/Failed/Cancelled/TimedOut</c>)
    /// guarded by a monotonic <c>ExecutionToken</c> barrier (see ADR-006 section 3.2.2).
    /// </summary>
    public sealed class TraversalStateMachine
    {
        private TraversalState _state;
        private int _activeToken;
        private int _nextToken;
        private TraversalSegment _currentSegment;
        private float _elapsedSeconds;
        private float _timeoutSeconds;

        /// <summary>
        /// Current lifecycle state.
        /// </summary>
        public TraversalState State => _state;

        /// <summary>
        /// Currently valid execution token (<c>&gt; 0</c> only while <see cref="State"/> is <see cref="TraversalState.Executing"/>).
        /// </summary>
        public int ActiveToken => _activeToken;

        /// <summary>
        /// Elapsed time in seconds spent in <see cref="TraversalState.Executing"/>.
        /// </summary>
        public float ElapsedSeconds => _elapsedSeconds;

        /// <summary>
        /// Configured timeout in seconds (<c>0</c> = no timeout).
        /// </summary>
        public float TimeoutSeconds => _timeoutSeconds;

        /// <summary>
        /// Returns <c>true</c> while in <see cref="TraversalState.Pending"/>,
        /// <see cref="TraversalState.Approaching"/>, or <see cref="TraversalState.Executing"/>.
        /// </summary>
        public bool IsActive =>
            _state == TraversalState.Pending
            || _state == TraversalState.Approaching
            || _state == TraversalState.Executing;

        /// <summary>
        /// Returns <c>true</c> while an external adapter owns execution of the active traversal.
        /// </summary>
        public bool IsExecuting => _state == TraversalState.Executing;

        /// <summary>
        /// Returns an immutable snapshot of the current traversal state.
        /// </summary>
        public ActiveTraversalInfo CurrentInfo => new ActiveTraversalInfo(
            _activeToken,
            _state,
            _currentSegment,
            _elapsedSeconds,
            _timeoutSeconds);

        /// <summary>
        /// Resets the state machine to <see cref="TraversalState.Idle"/> and invalidates any previous token.
        /// </summary>
        public void Reset()
        {
            if (_activeToken > 0)
            {
                _nextToken++;
                _activeToken = 0;
            }

            _state = TraversalState.Idle;
            _currentSegment = default;
            _elapsedSeconds = 0f;
            _timeoutSeconds = 0f;
        }

        /// <summary>
        /// Queues <paramref name="segment"/> for execution, transitioning to <see cref="TraversalState.Pending"/>.
        /// </summary>
        /// <param name="segment">Traversal segment to execute.</param>
        /// <param name="timeoutSeconds">Execution timeout in seconds (<c>0</c> disables timeout).</param>
        public void QueueSegment(in TraversalSegment segment, float timeoutSeconds)
        {
            if (_activeToken > 0)
            {
                _nextToken++;
                _activeToken = 0;
            }

            _currentSegment = segment;
            _timeoutSeconds = timeoutSeconds > 0f && !float.IsNaN(timeoutSeconds) && !float.IsInfinity(timeoutSeconds)
                ? timeoutSeconds
                : 0f;
            _elapsedSeconds = 0f;
            _state = TraversalState.Pending;
        }

        internal void UpdateActiveSegmentPose(in TraversalSegment updatedSegment)
        {
            if (IsActive)
            {
                _currentSegment = updatedSegment;
            }
        }

        /// <summary>
        /// Advances approach toward <see cref="TraversalSegment.StartPosition"/> and starts execution
        /// once within <paramref name="arrivalRadius"/>.
        /// </summary>
        /// <param name="currentPosition">Current world-space agent position.</param>
        /// <param name="arrivalRadius">Distance threshold in world units to trigger execution.</param>
        /// <param name="startedTraversal">Populated with the newly allocated execution snapshot when returning <c>true</c>.</param>
        /// <returns><c>true</c> on the exact tick the state machine transitions into <see cref="TraversalState.Executing"/>; otherwise <c>false</c>.</returns>
        public bool StepApproach(
            Vector2 currentPosition,
            float arrivalRadius,
            out ActiveTraversalInfo startedTraversal)
        {
            startedTraversal = ActiveTraversalInfo.None;

            if (_state != TraversalState.Pending && _state != TraversalState.Approaching)
            {
                return false;
            }

            float safeRadius = arrivalRadius > 0f ? arrivalRadius : 0f;
            float distSq = (currentPosition - _currentSegment.StartPosition).sqrMagnitude;

            if (distSq <= safeRadius * safeRadius)
            {
                // Allocate a fresh monotonic token so stale completion/failure callbacks cannot race.
                _activeToken = ++_nextToken;
                _elapsedSeconds = 0f;
                _state = TraversalState.Executing;
                startedTraversal = CurrentInfo;
                return true;
            }

            _state = TraversalState.Approaching;
            return false;
        }

        /// <summary>
        /// Advances the execution timer while in <see cref="TraversalState.Executing"/> and triggers
        /// <see cref="TraversalState.TimedOut"/> if <see cref="TimeoutSeconds"/> is exceeded.
        /// </summary>
        /// <param name="deltaTime">Elapsed frame time in seconds.</param>
        /// <param name="timedOutTraversal">
        /// Populated with the timed-out snapshot (carrying the cancelled <c>ExecutionToken</c> for adapter cleanup)
        /// when returning <c>true</c>.
        /// </param>
        /// <returns><c>true</c> if the traversal timed out on this tick; otherwise <c>false</c>.</returns>
        public bool TickExecuting(float deltaTime, out ActiveTraversalInfo timedOutTraversal)
        {
            timedOutTraversal = ActiveTraversalInfo.None;

            if (_state != TraversalState.Executing)
            {
                return false;
            }

            if (deltaTime > 0f && !float.IsNaN(deltaTime) && !float.IsInfinity(deltaTime))
            {
                _elapsedSeconds += deltaTime;
            }

            if (_timeoutSeconds > 0f && _elapsedSeconds >= _timeoutSeconds)
            {
                int timedOutToken = _activeToken;
                _activeToken = 0;
                _nextToken++;
                _state = TraversalState.TimedOut;
                timedOutTraversal = new ActiveTraversalInfo(
                    timedOutToken,
                    TraversalState.TimedOut,
                    _currentSegment,
                    _elapsedSeconds,
                    _timeoutSeconds);
                return true;
            }

            return false;
        }

        /// <summary>
        /// Atomically completes the active traversal if and only if <see cref="State"/> is
        /// <see cref="TraversalState.Executing"/> and <paramref name="executionToken"/> matches <see cref="ActiveToken"/>.
        /// </summary>
        /// <param name="executionToken">Token handed to the movement adapter when execution began.</param>
        /// <returns><c>true</c> on the first valid completion; <c>false</c> for duplicate, stale, or post-cancel calls.</returns>
        public bool TryComplete(int executionToken)
        {
            return TryComplete(executionToken, out _);
        }

        /// <summary>
        /// Atomically completes the active traversal if and only if <see cref="State"/> is
        /// <see cref="TraversalState.Executing"/> and <paramref name="executionToken"/> matches <see cref="ActiveToken"/>.
        /// </summary>
        /// <param name="executionToken">Token handed to the movement adapter when execution began.</param>
        /// <param name="completedInfo">Populated with the completed snapshot when returning <c>true</c>.</param>
        /// <returns><c>true</c> on the first valid completion; <c>false</c> for duplicate, stale, or post-cancel calls.</returns>
        public bool TryComplete(int executionToken, out ActiveTraversalInfo completedInfo)
        {
            completedInfo = ActiveTraversalInfo.None;

            if (_state != TraversalState.Executing || executionToken <= 0 || executionToken != _activeToken)
            {
                return false;
            }

            _activeToken = 0;
            _state = TraversalState.Completed;
            completedInfo = new ActiveTraversalInfo(
                executionToken,
                TraversalState.Completed,
                _currentSegment,
                _elapsedSeconds,
                _timeoutSeconds);
            return true;
        }

        /// <summary>
        /// Atomically fails the active traversal if and only if <see cref="State"/> is
        /// <see cref="TraversalState.Executing"/> and <paramref name="executionToken"/> matches <see cref="ActiveToken"/>.
        /// </summary>
        /// <param name="executionToken">Token handed to the movement adapter when execution began.</param>
        /// <returns><c>true</c> on the first valid failure; <c>false</c> for duplicate, stale, or post-cancel calls.</returns>
        public bool TryFail(int executionToken)
        {
            return TryFail(executionToken, out _);
        }

        /// <summary>
        /// Atomically fails the active traversal if and only if <see cref="State"/> is
        /// <see cref="TraversalState.Executing"/> and <paramref name="executionToken"/> matches <see cref="ActiveToken"/>.
        /// </summary>
        /// <param name="executionToken">Token handed to the movement adapter when execution began.</param>
        /// <param name="failedInfo">Populated with the failed snapshot when returning <c>true</c>.</param>
        /// <returns><c>true</c> on the first valid failure; <c>false</c> for duplicate, stale, or post-cancel calls.</returns>
        public bool TryFail(int executionToken, out ActiveTraversalInfo failedInfo)
        {
            failedInfo = ActiveTraversalInfo.None;

            if (_state != TraversalState.Executing || executionToken <= 0 || executionToken != _activeToken)
            {
                return false;
            }

            _activeToken = 0;
            _state = TraversalState.Failed;
            failedInfo = new ActiveTraversalInfo(
                executionToken,
                TraversalState.Failed,
                _currentSegment,
                _elapsedSeconds,
                _timeoutSeconds);
            return true;
        }

        /// <summary>
        /// Atomically cancels an active (<c>Pending</c>, <c>Approaching</c>, or <c>Executing</c>) traversal
        /// and invalidates its token barrier so any subsequent callbacks from an interrupted adapter are ignored.
        /// </summary>
        /// <param name="wasExecuting"><c>true</c> if the traversal was in <see cref="TraversalState.Executing"/> and the adapter must be notified.</param>
        /// <param name="cancelledToken">The invalidated execution token when <paramref name="wasExecuting"/> is <c>true</c>, otherwise <c>0</c>.</param>
        /// <returns><c>true</c> if an active traversal was cancelled; otherwise <c>false</c>.</returns>
        public bool Cancel(out bool wasExecuting, out int cancelledToken)
        {
            bool cancelled = Cancel(out wasExecuting, out ActiveTraversalInfo info);
            cancelledToken = info.ExecutionToken;
            return cancelled;
        }

        /// <summary>
        /// Atomically cancels an active (<c>Pending</c>, <c>Approaching</c>, or <c>Executing</c>) traversal
        /// and invalidates its token barrier so any subsequent callbacks from an interrupted adapter are ignored.
        /// </summary>
        /// <param name="wasExecuting"><c>true</c> if the traversal was in <see cref="TraversalState.Executing"/> and the adapter must be notified.</param>
        /// <param name="cancelledInfo">Snapshot of the cancelled traversal carrying the invalidated token.</param>
        /// <returns><c>true</c> if an active traversal was cancelled; otherwise <c>false</c>.</returns>
        public bool Cancel(out bool wasExecuting, out ActiveTraversalInfo cancelledInfo)
        {
            wasExecuting = false;
            cancelledInfo = ActiveTraversalInfo.None;

            if (!IsActive)
            {
                return false;
            }

            wasExecuting = _state == TraversalState.Executing;
            int token = _activeToken;

            // Advance the token barrier immediately so any late callback with the old token becomes a no-op.
            _activeToken = 0;
            _nextToken++;
            _state = TraversalState.Cancelled;

            cancelledInfo = new ActiveTraversalInfo(
                token,
                TraversalState.Cancelled,
                _currentSegment,
                _elapsedSeconds,
                _timeoutSeconds);
            return true;
        }
    }
}
