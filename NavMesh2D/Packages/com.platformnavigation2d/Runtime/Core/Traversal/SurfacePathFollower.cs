// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Pure zero-GC surface path follower orchestrating linear motion and off-mesh traversal execution.

using UnityEngine;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Core.Search;

namespace PlatformNavigation2D.Core.Traversal
{
    /// <summary>
    /// Controller-independent, zero-GC path follower advancing along linear <c>Walk</c>/<c>Step</c>
    /// surface segments (floor, wall, ceiling) and delegating non-linear off-mesh segments through
    /// <see cref="TraversalStateMachine"/> (see ADR-006 section 3.2.3).
    /// </summary>
    public sealed class SurfacePathFollower
    {
        /// <summary>
        /// Default waypoint arrival threshold in world units for linear surface segments.
        /// </summary>
        public const float DefaultWaypointArrivalRadius = 0.12f;

        /// <summary>
        /// Default approach arrival threshold in world units before starting an off-mesh traversal.
        /// </summary>
        public const float DefaultLinkApproachRadius = 0.15f;

        /// <summary>
        /// Default timeout in seconds for executing off-mesh traversals.
        /// </summary>
        public const float DefaultTimeoutSeconds = 5.0f;

        /// <summary>
        /// Default cooldown in seconds before requesting a replan under <see cref="TraversalFailurePolicy.ReplanAfterCooldown"/>.
        /// </summary>
        public const float DefaultFailureCooldownSeconds = 0.25f;

        /// <summary>
        /// Default maximum consecutive traversal failures before stopping automatic replans (<c>0</c> = unlimited).
        /// </summary>
        public const int DefaultMaxConsecutiveFailures = 3;

        private const float DirectionEpsilonSquared = 1e-10f;

        private readonly TraversalSegmentBuffer _segments;
        private readonly TraversalStateMachine _stateMachine;

        private int _currentSegmentIndex;
        private bool _hasActivePath;
        private bool _isArrived;
        private bool _pendingFailureReplan;
        private float _failureCooldownRemaining;
        private int _consecutiveFailureCount;
        private float _remainingDistance;

        /// <summary>
        /// Arrival threshold in world units for linear <c>Walk</c>/<c>Step</c> segment endpoints.
        /// </summary>
        public float WaypointArrivalRadius { get; set; } = DefaultWaypointArrivalRadius;

        /// <summary>
        /// Approach threshold in world units before starting an off-mesh traversal link.
        /// </summary>
        public float LinkApproachRadius { get; set; } = DefaultLinkApproachRadius;

        /// <summary>
        /// Default timeout in seconds applied when queuing off-mesh traversal segments (<c>0</c> = no timeout).
        /// </summary>
        public float DefaultTraversalTimeoutSeconds { get; set; } = DefaultTimeoutSeconds;

        /// <summary>
        /// Failure recovery strategy applied on traversal failure or timeout.
        /// </summary>
        public TraversalFailurePolicy FailurePolicy { get; set; } = TraversalFailurePolicy.ReplanImmediately;

        /// <summary>
        /// Cooldown delay in seconds used when <see cref="FailurePolicy"/> is
        /// <see cref="TraversalFailurePolicy.ReplanAfterCooldown"/>.
        /// </summary>
        public float FailureReplanCooldownSeconds { get; set; } = DefaultFailureCooldownSeconds;

        /// <summary>
        /// Maximum consecutive traversal failures permitted before automatic replanning stops (<c>0</c> = unlimited).
        /// </summary>
        public int MaxConsecutiveFailures { get; set; } = DefaultMaxConsecutiveFailures;

        /// <summary>
        /// Reusable buffer containing the active path's typed segments.
        /// </summary>
        public TraversalSegmentBuffer Segments => _segments;

        /// <summary>
        /// Underlying zero-GC <see cref="TraversalStateMachine"/>.
        /// </summary>
        public TraversalStateMachine StateMachine => _stateMachine;

        /// <summary>
        /// Zero-based index of the currently active segment inside <see cref="Segments"/>.
        /// </summary>
        public int CurrentSegmentIndex => _currentSegmentIndex;

        /// <summary>
        /// Returns <c>true</c> while there is an unfinished path loaded.
        /// </summary>
        public bool HasActivePath => _hasActivePath;

        /// <summary>
        /// Returns <c>true</c> once the loaded path has reached its destination.
        /// </summary>
        public bool IsArrived => _isArrived;

        /// <summary>
        /// Returns <c>true</c> while an external adapter owns execution of an off-mesh traversal.
        /// </summary>
        public bool IsExecutingTraversal => _stateMachine.IsExecuting;

        /// <summary>
        /// Snapshot of the active or most recent off-mesh traversal.
        /// </summary>
        public ActiveTraversalInfo CurrentTraversal => _stateMachine.CurrentInfo;

        /// <summary>
        /// Remaining Euclidean distance in world units along the path as computed on the last tick.
        /// </summary>
        public float RemainingDistance => _remainingDistance;

        /// <summary>
        /// Number of consecutive traversal failures or timeouts since the last successful completion.
        /// </summary>
        public int ConsecutiveFailureCount => _consecutiveFailureCount;

        /// <summary>
        /// Initializes a new <see cref="SurfacePathFollower"/> with preallocated segment capacity.
        /// </summary>
        /// <param name="initialSegmentCapacity">Initial backing capacity for <see cref="Segments"/>.</param>
        public SurfacePathFollower(int initialSegmentCapacity = 64)
        {
            _segments = new TraversalSegmentBuffer(initialSegmentCapacity);
            _stateMachine = new TraversalStateMachine();
        }

        /// <summary>
        /// Loads a new calculated path, safely cancelling any active traversal first.
        /// </summary>
        /// <param name="path">Calculated path result.</param>
        /// <param name="graph">Owning <see cref="SurfaceGraph"/> used to resolve link executor metadata.</param>
        public void SetPath(NavigationPathResult path, SurfaceGraph graph)
        {
            SetPath(path, graph, out _);
        }

        /// <summary>
        /// Loads a new calculated path, safely cancelling any active traversal and returning its snapshot
        /// if an external adapter must be notified via <c>CancelTraversal</c>.
        /// </summary>
        /// <param name="path">Calculated path result.</param>
        /// <param name="graph">Owning <see cref="SurfaceGraph"/> used to resolve link executor metadata.</param>
        /// <param name="cancelledTraversal">Populated when an executing traversal was interrupted.</param>
        /// <returns><c>true</c> if an executing traversal was cancelled during path replacement; otherwise <c>false</c>.</returns>
        public bool SetPath(
            NavigationPathResult path,
            SurfaceGraph graph,
            out ActiveTraversalInfo cancelledTraversal)
        {
            bool cancelledExecuting = CancelActiveTraversal(out cancelledTraversal);
            _stateMachine.Reset();
            _pendingFailureReplan = false;
            _failureCooldownRemaining = 0f;

            int builtCount = TraversalSegmentBuilder.Build(path, graph, _segments);
            _currentSegmentIndex = 0;

            if (builtCount > 0)
            {
                _hasActivePath = true;
                _isArrived = false;
                _remainingDistance = _segments.TotalLength;
            }
            else if (path != null
                && (path.Status == PathStatus.Complete || path.Status == PathStatus.Partial)
                && path.WaypointCount == 1)
            {
                _hasActivePath = false;
                _isArrived = true;
                _remainingDistance = 0f;
            }
            else
            {
                _hasActivePath = false;
                _isArrived = false;
                _remainingDistance = 0f;
            }

            return cancelledExecuting;
        }

        /// <summary>
        /// Clears the active path and resets follower state, safely cancelling any active traversal.
        /// </summary>
        public void ClearPath()
        {
            ClearPath(out _);
        }

        /// <summary>
        /// Clears the active path and resets follower state, returning any interrupted executing traversal.
        /// </summary>
        /// <param name="cancelledTraversal">Populated when an executing traversal was interrupted.</param>
        /// <returns><c>true</c> if an executing traversal was cancelled; otherwise <c>false</c>.</returns>
        public bool ClearPath(out ActiveTraversalInfo cancelledTraversal)
        {
            bool cancelledExecuting = CancelActiveTraversal(out cancelledTraversal);
            _stateMachine.Reset();
            _segments.Clear();
            _currentSegmentIndex = 0;
            _hasActivePath = false;
            _isArrived = false;
            _pendingFailureReplan = false;
            _failureCooldownRemaining = 0f;
            _remainingDistance = 0f;
            return cancelledExecuting;
        }

        /// <summary>
        /// Atomically cancels any active off-mesh traversal without clearing the remaining path.
        /// </summary>
        /// <param name="cancelledTraversal">Snapshot of the cancelled traversal carrying its invalidated token.</param>
        /// <returns><c>true</c> if an <see cref="TraversalState.Executing"/> traversal was cancelled; otherwise <c>false</c>.</returns>
        public bool CancelActiveTraversal(out ActiveTraversalInfo cancelledTraversal)
        {
            if (_stateMachine.Cancel(out bool wasExecuting, out cancelledTraversal))
            {
                return wasExecuting;
            }

            cancelledTraversal = ActiveTraversalInfo.None;
            return false;
        }

        /// <summary>
        /// Notifies the follower that the external adapter completed the traversal identified by
        /// <paramref name="executionToken"/> (guarded against duplicate or stale callbacks).
        /// </summary>
        /// <param name="executionToken">Token assigned when execution began.</param>
        /// <returns><c>true</c> if accepted; <c>false</c> for duplicate, stale, or post-cancel callbacks.</returns>
        public bool CompleteCurrentTraversal(int executionToken)
        {
            return NotifyTraversalCompleted(executionToken, out _);
        }

        /// <summary>
        /// Notifies the follower that the external adapter completed the traversal identified by
        /// <paramref name="executionToken"/> (guarded against duplicate or stale callbacks).
        /// </summary>
        /// <param name="executionToken">Token assigned when execution began.</param>
        /// <param name="completedTraversal">Populated with the completed snapshot when returning <c>true</c>.</param>
        /// <returns><c>true</c> if accepted; <c>false</c> for duplicate, stale, or post-cancel callbacks.</returns>
        public bool NotifyTraversalCompleted(int executionToken, out ActiveTraversalInfo completedTraversal)
        {
            if (!_stateMachine.TryComplete(executionToken, out completedTraversal))
            {
                return false;
            }

            _consecutiveFailureCount = 0;
            _currentSegmentIndex++;
            if (_currentSegmentIndex >= _segments.Count)
            {
                _hasActivePath = false;
                _isArrived = true;
                _remainingDistance = 0f;
            }
            else
            {
                _remainingDistance = _segments.GetSegment(_currentSegmentIndex).Length
                    + _segments.GetRemainingDistanceAfterSegment(_currentSegmentIndex);
            }

            return true;
        }

        /// <summary>
        /// Notifies the follower that the external adapter failed the traversal identified by
        /// <paramref name="executionToken"/> (guarded against duplicate or stale callbacks).
        /// </summary>
        /// <param name="executionToken">Token assigned when execution began.</param>
        /// <returns><c>true</c> if accepted; <c>false</c> for duplicate, stale, or post-cancel callbacks.</returns>
        public bool FailCurrentTraversal(int executionToken)
        {
            return NotifyTraversalFailed(executionToken, out _);
        }

        /// <summary>
        /// Notifies the follower that the external adapter failed the traversal identified by
        /// <paramref name="executionToken"/> (guarded against duplicate or stale callbacks).
        /// </summary>
        /// <param name="executionToken">Token assigned when execution began.</param>
        /// <param name="failedTraversal">Populated with the failed snapshot when returning <c>true</c>.</param>
        /// <returns><c>true</c> if accepted; <c>false</c> for duplicate, stale, or post-cancel callbacks.</returns>
        public bool NotifyTraversalFailed(int executionToken, out ActiveTraversalInfo failedTraversal)
        {
            if (!_stateMachine.TryFail(executionToken, out failedTraversal))
            {
                return false;
            }

            HandleTraversalFailure();
            return true;
        }

        /// <summary>
        /// Resets the consecutive failure counter (for example after a fresh destination is assigned).
        /// </summary>
        public void ResetFailureCounter()
        {
            _consecutiveFailureCount = 0;
        }

        /// <summary>
        /// Advances path following for one frame and returns the locomotion command to execute (strictly 0 B GC).
        /// </summary>
        /// <param name="currentPosition">Agent's current world-space position.</param>
        /// <param name="deltaTime">Elapsed frame time in seconds.</param>
        /// <returns>A <see cref="SurfaceFollowCommand"/> describing the action for this frame.</returns>
        public SurfaceFollowCommand Tick(Vector2 currentPosition, float deltaTime)
        {
            if (_pendingFailureReplan)
            {
                return TickFailureReplan(deltaTime);
            }

            if (!_hasActivePath)
            {
                _remainingDistance = 0f;
                return new SurfaceFollowCommand(
                    _isArrived ? SurfaceFollowCommandKind.Arrived : SurfaceFollowCommandKind.None,
                    Vector2.zero,
                    Vector2.up,
                    currentPosition,
                    0f,
                    TraversalKind.Walk,
                    ActiveTraversalInfo.None);
            }

            if (_currentSegmentIndex >= _segments.Count)
            {
                return CompleteArrival(currentPosition);
            }

            TraversalSegment activeSegment = _segments.GetSegment(_currentSegmentIndex);
            if (activeSegment.IsLinearSurfaceMotion)
            {
                return TickLinearSegment(currentPosition);
            }

            return TickOffMeshSegment(activeSegment, currentPosition, deltaTime);
        }

        private SurfaceFollowCommand TickFailureReplan(float deltaTime)
        {
            if (_failureCooldownRemaining > 0f)
            {
                if (deltaTime > 0f && !float.IsNaN(deltaTime) && !float.IsInfinity(deltaTime))
                {
                    _failureCooldownRemaining -= deltaTime;
                }

                if (_failureCooldownRemaining > 0f)
                {
                    return new SurfaceFollowCommand(
                        SurfaceFollowCommandKind.None,
                        Vector2.zero,
                        Vector2.up,
                        Vector2.zero,
                        0f,
                        TraversalKind.Walk,
                        _stateMachine.CurrentInfo);
                }
            }

            _pendingFailureReplan = false;
            _failureCooldownRemaining = 0f;
            return new SurfaceFollowCommand(
                SurfaceFollowCommandKind.RequestReplan,
                Vector2.zero,
                Vector2.up,
                Vector2.zero,
                0f,
                TraversalKind.Walk,
                _stateMachine.CurrentInfo);
        }

        private SurfaceFollowCommand TickLinearSegment(Vector2 currentPosition)
        {
            float arrivalRadius = WaypointArrivalRadius > 0f ? WaypointArrivalRadius : 0f;
            float arrivalRadiusSq = arrivalRadius * arrivalRadius;

            while (_currentSegmentIndex < _segments.Count)
            {
                TraversalSegment segment = _segments.GetSegment(_currentSegmentIndex);
                if (!segment.IsLinearSurfaceMotion)
                {
                    return TickOffMeshSegment(segment, currentPosition, deltaTime: 0f);
                }

                Vector2 toEnd = segment.EndPosition - currentPosition;
                float distSq = toEnd.sqrMagnitude;
                if (distSq <= arrivalRadiusSq)
                {
                    _currentSegmentIndex++;
                    continue;
                }

                float distanceToEnd = Mathf.Sqrt(distSq);
                Vector2 direction = toEnd / distanceToEnd;
                Vector2 desiredNormal = ComputeInterpolatedNormal(segment, currentPosition);
                _remainingDistance = distanceToEnd + _segments.GetRemainingDistanceAfterSegment(_currentSegmentIndex);

                return new SurfaceFollowCommand(
                    SurfaceFollowCommandKind.MoveAlongSurface,
                    direction,
                    desiredNormal,
                    segment.EndPosition,
                    _remainingDistance,
                    segment.Kind,
                    ActiveTraversalInfo.None);
            }

            return CompleteArrival(currentPosition);
        }

        private SurfaceFollowCommand TickOffMeshSegment(
            in TraversalSegment segment,
            Vector2 currentPosition,
            float deltaTime)
        {
            float suffixDistance = _segments.GetRemainingDistanceAfterSegment(_currentSegmentIndex);

            if (!_stateMachine.IsActive)
            {
                _stateMachine.QueueSegment(segment, DefaultTraversalTimeoutSeconds);
            }

            if (_stateMachine.State == TraversalState.Pending || _stateMachine.State == TraversalState.Approaching)
            {
                if (_stateMachine.StepApproach(currentPosition, LinkApproachRadius, out ActiveTraversalInfo started))
                {
                    _remainingDistance = segment.Length + suffixDistance;
                    Vector2 linkDir = ComputeSafeDirection(segment.StartPosition, segment.EndPosition);
                    return new SurfaceFollowCommand(
                        SurfaceFollowCommandKind.StartTraversal,
                        linkDir,
                        segment.EndNormal,
                        segment.EndPosition,
                        _remainingDistance,
                        segment.Kind,
                        started);
                }

                Vector2 toStart = segment.StartPosition - currentPosition;
                float distToStart = toStart.magnitude;
                Vector2 approachDir = distToStart > 1e-5f ? toStart / distToStart : Vector2.zero;
                _remainingDistance = distToStart + segment.Length + suffixDistance;

                return new SurfaceFollowCommand(
                    SurfaceFollowCommandKind.MoveAlongSurface,
                    approachDir,
                    segment.StartNormal,
                    segment.StartPosition,
                    _remainingDistance,
                    TraversalKind.Walk,
                    _stateMachine.CurrentInfo);
            }

            if (_stateMachine.TickExecuting(deltaTime, out ActiveTraversalInfo timedOut))
            {
                HandleTraversalFailure();
                return new SurfaceFollowCommand(
                    SurfaceFollowCommandKind.CancelTraversal,
                    Vector2.zero,
                    segment.EndNormal,
                    segment.EndPosition,
                    0f,
                    segment.Kind,
                    timedOut);
            }

            float remainingToEnd = Vector2.Distance(currentPosition, segment.EndPosition);
            _remainingDistance = remainingToEnd + suffixDistance;
            Vector2 execDir = ComputeSafeDirection(currentPosition, segment.EndPosition);

            return new SurfaceFollowCommand(
                SurfaceFollowCommandKind.ContinueTraversal,
                execDir,
                segment.EndNormal,
                segment.EndPosition,
                _remainingDistance,
                segment.Kind,
                _stateMachine.CurrentInfo);
        }

        private void HandleTraversalFailure()
        {
            _consecutiveFailureCount++;
            _hasActivePath = false;
            _isArrived = false;
            _remainingDistance = 0f;

            bool retriesExhausted = MaxConsecutiveFailures > 0 && _consecutiveFailureCount > MaxConsecutiveFailures;
            if (retriesExhausted || FailurePolicy == TraversalFailurePolicy.StopOnFailure)
            {
                _pendingFailureReplan = false;
                _failureCooldownRemaining = 0f;
                return;
            }

            _pendingFailureReplan = true;
            _failureCooldownRemaining = FailurePolicy == TraversalFailurePolicy.ReplanAfterCooldown
                ? Mathf.Max(0f, FailureReplanCooldownSeconds)
                : 0f;
        }

        private SurfaceFollowCommand CompleteArrival(Vector2 currentPosition)
        {
            _hasActivePath = false;
            _isArrived = true;
            _remainingDistance = 0f;
            Vector2 finalNormal = _segments.Count > 0
                ? _segments.GetSegment(_segments.Count - 1).EndNormal
                : Vector2.up;

            return new SurfaceFollowCommand(
                SurfaceFollowCommandKind.Arrived,
                Vector2.zero,
                finalNormal,
                currentPosition,
                0f,
                TraversalKind.Walk,
                ActiveTraversalInfo.None);
        }

        private static Vector2 ComputeInterpolatedNormal(in TraversalSegment segment, Vector2 currentPosition)
        {
            if (Vector2.Dot(segment.StartNormal, segment.EndNormal) >= 0.9999f)
            {
                return segment.EndNormal;
            }

            Vector2 ab = segment.EndPosition - segment.StartPosition;
            float lenSq = ab.sqrMagnitude;
            float t = lenSq > DirectionEpsilonSquared
                ? Mathf.Clamp01(Vector2.Dot(currentPosition - segment.StartPosition, ab) / lenSq)
                : 1f;

            Vector2 blended = Vector2.Lerp(segment.StartNormal, segment.EndNormal, t);
            float blendedSq = blended.sqrMagnitude;
            return blendedSq > DirectionEpsilonSquared
                ? blended / Mathf.Sqrt(blendedSq)
                : segment.EndNormal;
        }

        private static Vector2 ComputeSafeDirection(Vector2 from, Vector2 to)
        {
            Vector2 delta = to - from;
            float lenSq = delta.sqrMagnitude;
            return lenSq > DirectionEpsilonSquared
                ? delta / Mathf.Sqrt(lenSq)
                : Vector2.zero;
        }
    }
}
