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
        /// Loads a new multi-island calculated path, safely cancelling any active traversal first.
        /// </summary>
        /// <param name="path">Calculated multi-island path result.</param>
        /// <param name="world">Owning <see cref="DynamicNavigationWorld"/> used to resolve per-island link executor metadata.</param>
        public void SetPath(
            NavigationPathResult path,
            DynamicNavigationWorld world,
            bool resolvePerIslandExecutors = true)
        {
            SetPath(path, world, out _, resolvePerIslandExecutors);
        }

        /// <summary>
        /// Loads a new multi-island calculated path, safely cancelling any active traversal and returning
        /// its snapshot if an external adapter must be notified via <c>CancelTraversal</c>.
        /// </summary>
        /// <param name="path">Calculated multi-island path result.</param>
        /// <param name="world">Owning <see cref="DynamicNavigationWorld"/> used to resolve per-island link executor metadata.</param>
        /// <param name="cancelledTraversal">Populated when an executing traversal was interrupted.</param>
        /// <param name="resolvePerIslandExecutors">When <c>true</c> (default), resolves custom link executor IDs from each island's local graph.</param>
        /// <returns><c>true</c> if an executing traversal was cancelled during path replacement; otherwise <c>false</c>.</returns>
        public bool SetPath(
            NavigationPathResult path,
            DynamicNavigationWorld world,
            out ActiveTraversalInfo cancelledTraversal,
            bool resolvePerIslandExecutors = true)
        {
            bool cancelledExecuting = CancelActiveTraversal(out cancelledTraversal);
            _stateMachine.Reset();
            _pendingFailureReplan = false;
            _failureCooldownRemaining = 0f;

            int builtCount = TraversalSegmentBuilder.Build(path, world, _segments, resolvePerIslandExecutors);
            ApplyBuiltPathState(path, builtCount);
            return cancelledExecuting;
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
            ApplyBuiltPathState(path, builtCount);
            return cancelledExecuting;
        }

        private void ApplyBuiltPathState(NavigationPathResult path, int builtCount)
        {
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
            return Tick(currentPosition, deltaTime, transformProvider: null);
        }

        /// <summary>
        /// Advances path following for one frame using <paramref name="transformProvider"/> to resolve live
        /// world-space coordinates and normals for moving <see cref="NavigationIsland"/> segments (strictly 0 B GC,
        /// see ADR-007 section 3.4.2).
        /// </summary>
        /// <param name="currentPosition">Agent's current world-space position.</param>
        /// <param name="deltaTime">Elapsed frame time in seconds.</param>
        /// <param name="transformProvider">Optional island transform provider (e.g. <see cref="DynamicNavigationWorld"/>).</param>
        /// <returns>A <see cref="SurfaceFollowCommand"/> describing the action for this frame.</returns>
        public SurfaceFollowCommand Tick(
            Vector2 currentPosition,
            float deltaTime,
            IIslandTransformProvider transformProvider)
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
                return CompleteArrival(currentPosition, transformProvider);
            }

            TraversalSegment activeSegment = _segments.GetSegment(_currentSegmentIndex);
            if (activeSegment.IsLinearSurfaceMotion)
            {
                return TickLinearSegment(currentPosition, transformProvider);
            }

            return TickOffMeshSegment(activeSegment, currentPosition, deltaTime, transformProvider);
        }

        /// <summary>
        /// Evaluates whether topology changes recorded in <paramref name="world"/> since
        /// <paramref name="lastObservedVersion"/> affect this follower's remaining path segments or
        /// potentially unblock an <see cref="PathStatus.Unreachable"/>/<see cref="PathStatus.Partial"/> query
        /// (strictly 0 B GC, see ADR-007 section 3.4.3).
        /// </summary>
        /// <param name="world">Composite dynamic navigation world.</param>
        /// <param name="lastObservedVersion">Topology version previously observed by the agent.</param>
        /// <param name="currentPathStatus">Current path status held by the agent.</param>
        /// <param name="goalPosition">Current world-space destination requested by the agent.</param>
        /// <returns><c>true</c> if the agent should trigger a replan; <c>false</c> if unaffected.</returns>
        public bool IsRemainingPathAffected(
            DynamicNavigationWorld world,
            int lastObservedVersion,
            PathStatus currentPathStatus,
            Vector2 goalPosition)
        {
            if (world == null)
            {
                return false;
            }

            int currentVersion = world.WorldTopologyVersion;
            if (lastObservedVersion == currentVersion)
            {
                return false;
            }

            WorldChangeSet changeSet = world.Changes;
            if (!changeSet.HasCompleteHistorySince(lastObservedVersion, currentVersion))
            {
                return true;
            }

            const WorldChangeFlags OpeningFlags =
                WorldChangeFlags.IslandActivated
                | WorldChangeFlags.BridgesChanged
                | WorldChangeFlags.ObstacleOpened
                | WorldChangeFlags.LinkToggled;

            if (currentPathStatus == PathStatus.Unreachable || currentPathStatus == PathStatus.Partial)
            {
                if (HasAnyNewRecordWithFlags(changeSet, lastObservedVersion, OpeningFlags))
                {
                    return true;
                }

                if (currentPathStatus == PathStatus.Unreachable)
                {
                    return false;
                }
            }

            if (!_hasActivePath || _currentSegmentIndex >= _segments.Count)
            {
                return false;
            }

            for (int i = _currentSegmentIndex; i < _segments.Count; i++)
            {
                TraversalSegment segment = _segments.GetSegment(i);
                if (IsSegmentAffectedByChanges(world, changeSet, lastObservedVersion, segment))
                {
                    return true;
                }
            }

            return false;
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

        private SurfaceFollowCommand TickLinearSegment(
            Vector2 currentPosition,
            IIslandTransformProvider transformProvider)
        {
            float arrivalRadius = WaypointArrivalRadius > 0f ? WaypointArrivalRadius : 0f;
            float arrivalRadiusSq = arrivalRadius * arrivalRadius;

            while (_currentSegmentIndex < _segments.Count)
            {
                TraversalSegment segment = _segments.GetSegment(_currentSegmentIndex);
                if (!segment.IsLinearSurfaceMotion)
                {
                    return TickOffMeshSegment(segment, currentPosition, deltaTime: 0f, transformProvider);
                }

                if (!TryResolveSegmentWorldPose(segment, transformProvider, out TraversalSegment resolved))
                {
                    return AbortForUnavailableIsland(segment, currentPosition);
                }

                Vector2 toEnd = resolved.EndPosition - currentPosition;
                float distSq = toEnd.sqrMagnitude;
                if (distSq <= arrivalRadiusSq)
                {
                    _currentSegmentIndex++;
                    continue;
                }

                float distanceToEnd = Mathf.Sqrt(distSq);
                Vector2 direction = toEnd / distanceToEnd;
                Vector2 desiredNormal = ComputeInterpolatedNormal(resolved, currentPosition);
                _remainingDistance = distanceToEnd + _segments.GetRemainingDistanceAfterSegment(_currentSegmentIndex);

                return new SurfaceFollowCommand(
                    SurfaceFollowCommandKind.MoveAlongSurface,
                    direction,
                    desiredNormal,
                    resolved.EndPosition,
                    _remainingDistance,
                    resolved.Kind,
                    ActiveTraversalInfo.None);
            }

            return CompleteArrival(currentPosition, transformProvider);
        }

        private SurfaceFollowCommand TickOffMeshSegment(
            in TraversalSegment segment,
            Vector2 currentPosition,
            float deltaTime,
            IIslandTransformProvider transformProvider)
        {
            if (!TryResolveSegmentWorldPose(segment, transformProvider, out TraversalSegment resolved))
            {
                return AbortForUnavailableIsland(segment, currentPosition);
            }

            float suffixDistance = _segments.GetRemainingDistanceAfterSegment(_currentSegmentIndex);

            if (!_stateMachine.IsActive)
            {
                _stateMachine.QueueSegment(resolved, DefaultTraversalTimeoutSeconds);
            }
            else if (transformProvider != null && resolved.ReferencesDynamicIsland)
            {
                _stateMachine.UpdateActiveSegmentPose(resolved);
            }

            if (_stateMachine.State == TraversalState.Pending || _stateMachine.State == TraversalState.Approaching)
            {
                if (_stateMachine.StepApproach(currentPosition, LinkApproachRadius, out ActiveTraversalInfo started))
                {
                    _remainingDistance = resolved.Length + suffixDistance;
                    Vector2 linkDir = ComputeSafeDirection(resolved.StartPosition, resolved.EndPosition);
                    return new SurfaceFollowCommand(
                        SurfaceFollowCommandKind.StartTraversal,
                        linkDir,
                        resolved.EndNormal,
                        resolved.EndPosition,
                        _remainingDistance,
                        resolved.Kind,
                        started);
                }

                Vector2 toStart = resolved.StartPosition - currentPosition;
                float distToStart = toStart.magnitude;
                Vector2 approachDir = distToStart > 1e-5f ? toStart / distToStart : Vector2.zero;
                _remainingDistance = distToStart + resolved.Length + suffixDistance;

                return new SurfaceFollowCommand(
                    SurfaceFollowCommandKind.MoveAlongSurface,
                    approachDir,
                    resolved.StartNormal,
                    resolved.StartPosition,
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
                    resolved.EndNormal,
                    resolved.EndPosition,
                    0f,
                    resolved.Kind,
                    timedOut);
            }

            float remainingToEnd = Vector2.Distance(currentPosition, resolved.EndPosition);
            _remainingDistance = remainingToEnd + suffixDistance;
            Vector2 execDir = ComputeSafeDirection(currentPosition, resolved.EndPosition);

            return new SurfaceFollowCommand(
                SurfaceFollowCommandKind.ContinueTraversal,
                execDir,
                resolved.EndNormal,
                resolved.EndPosition,
                _remainingDistance,
                resolved.Kind,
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

        private SurfaceFollowCommand AbortForUnavailableIsland(in TraversalSegment segment, Vector2 currentPosition)
        {
            CancelActiveTraversal(out ActiveTraversalInfo cancelled);
            _stateMachine.Reset();
            _hasActivePath = false;
            _isArrived = false;
            _pendingFailureReplan = false;
            _failureCooldownRemaining = 0f;
            _remainingDistance = 0f;

            return new SurfaceFollowCommand(
                SurfaceFollowCommandKind.RequestReplan,
                Vector2.zero,
                Vector2.up,
                currentPosition,
                0f,
                segment.Kind,
                cancelled);
        }

        private SurfaceFollowCommand CompleteArrival(
            Vector2 currentPosition,
            IIslandTransformProvider transformProvider)
        {
            _hasActivePath = false;
            _isArrived = true;
            _remainingDistance = 0f;
            Vector2 finalNormal = Vector2.up;

            if (_segments.Count > 0)
            {
                TraversalSegment lastSegment = _segments.GetSegment(_segments.Count - 1);
                if (transformProvider != null
                    && lastSegment.EndIslandId != NavigationIsland.StaticIslandId
                    && transformProvider.TryGetIslandTransform(lastSegment.EndIslandId, out IslandTransform2D endTransform))
                {
                    finalNormal = endTransform.LocalToWorldDirection(lastSegment.EndLocalNormal);
                }
                else
                {
                    finalNormal = lastSegment.EndNormal;
                }
            }

            return new SurfaceFollowCommand(
                SurfaceFollowCommandKind.Arrived,
                Vector2.zero,
                finalNormal,
                currentPosition,
                0f,
                TraversalKind.Walk,
                ActiveTraversalInfo.None);
        }

        private static bool TryResolveSegmentWorldPose(
            in TraversalSegment segment,
            IIslandTransformProvider transformProvider,
            out TraversalSegment resolved)
        {
            if (transformProvider == null)
            {
                resolved = segment;
                return true;
            }

            if (!transformProvider.TryGetIslandTransform(segment.StartIslandId, out IslandTransform2D startTransform))
            {
                resolved = segment;
                return false;
            }

            IslandTransform2D endTransform = startTransform;
            if (segment.EndIslandId != segment.StartIslandId
                && !transformProvider.TryGetIslandTransform(segment.EndIslandId, out endTransform))
            {
                resolved = segment;
                return false;
            }

            if (startTransform.IsIdentity && endTransform.IsIdentity)
            {
                resolved = segment;
                return true;
            }

            Vector2 worldStart = startTransform.LocalToWorldPoint(segment.StartLocalPosition);
            Vector2 worldEnd = endTransform.LocalToWorldPoint(segment.EndLocalPosition);
            Vector2 worldStartNormal = startTransform.LocalToWorldDirection(segment.StartLocalNormal);
            Vector2 worldEndNormal = endTransform.LocalToWorldDirection(segment.EndLocalNormal);

            resolved = segment.WithWorldPose(worldStart, worldEnd, worldStartNormal, worldEndNormal);
            return true;
        }

        private static bool HasAnyNewRecordWithFlags(
            WorldChangeSet changeSet,
            int lastObservedVersion,
            WorldChangeFlags targetFlags)
        {
            int count = changeSet.Count;
            for (int i = count - 1; i >= 0; i--)
            {
                WorldChangeRecord record = changeSet.GetRecordChronological(i);
                if (record.Version <= lastObservedVersion)
                {
                    break;
                }

                if ((record.Flags & targetFlags) != 0)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsSegmentAffectedByChanges(
            DynamicNavigationWorld world,
            WorldChangeSet changeSet,
            int lastObservedVersion,
            in TraversalSegment segment)
        {
            if (!world.TryGetIsland(segment.StartIslandId, out NavigationIsland startIsland) || !startIsland.IsActive
                || !world.TryGetIsland(segment.EndIslandId, out NavigationIsland endIsland) || !endIsland.IsActive)
            {
                return true;
            }

            if (segment.StartSubspanId >= 0 && !startIsland.IsSubspanRotationValid(segment.StartSubspanId))
            {
                return true;
            }

            if (segment.EndSubspanId >= 0 && !endIsland.IsSubspanRotationValid(segment.EndSubspanId))
            {
                return true;
            }

            if (segment.LinkId >= 0 && !endIsland.IsLinkEnabled(segment.LinkId))
            {
                return true;
            }

            Vector2 worldStart = startIsland.Transform.LocalToWorldPoint(segment.StartLocalPosition);
            Vector2 worldEnd = endIsland.Transform.LocalToWorldPoint(segment.EndLocalPosition);
            bool crossesIslands = segment.CrossesIslands;

            int recordCount = changeSet.Count;
            for (int i = recordCount - 1; i >= 0; i--)
            {
                WorldChangeRecord record = changeSet.GetRecordChronological(i);
                if (record.Version <= lastObservedVersion)
                {
                    break;
                }

                WorldChangeFlags flags = record.Flags;
                bool matchesEndpointIsland = record.IslandId == segment.StartIslandId
                    || record.IslandId == segment.EndIslandId;

                if (matchesEndpointIsland
                    && (flags & (WorldChangeFlags.IslandDeactivated | WorldChangeFlags.IslandRebuilt)) != 0)
                {
                    return true;
                }

                if (crossesIslands)
                {
                    if (matchesEndpointIsland && (flags & WorldChangeFlags.IslandTransformChanged) != 0)
                    {
                        return true;
                    }

                    if ((flags & WorldChangeFlags.BridgesChanged) != 0
                        && SegmentBoundsOverlapRect(worldStart, worldEnd, InflateRect(record.DirtyWorldBounds, 0.5f)))
                    {
                        return true;
                    }
                }

                if ((flags & WorldChangeFlags.ObstacleClosed) != 0
                    && SegmentBoundsOverlapRect(worldStart, worldEnd, record.DirtyWorldBounds)
                    && world.IsSegmentBlockedByActiveObstacleForArea(worldStart, worldEnd, segment.AreaId))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool SegmentBoundsOverlapRect(Vector2 a, Vector2 b, Rect rect)
        {
            float minX = a.x < b.x ? a.x : b.x;
            float maxX = a.x > b.x ? a.x : b.x;
            float minY = a.y < b.y ? a.y : b.y;
            float maxY = a.y > b.y ? a.y : b.y;
            return maxX >= rect.xMin && minX <= rect.xMax && maxY >= rect.yMin && minY <= rect.yMax;
        }

        private static Rect InflateRect(Rect rect, float padding)
        {
            return Rect.MinMaxRect(
                rect.xMin - padding,
                rect.yMin - padding,
                rect.xMax + padding,
                rect.yMax + padding);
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
