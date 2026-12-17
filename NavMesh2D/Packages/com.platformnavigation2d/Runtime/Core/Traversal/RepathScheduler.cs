// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Zero-GC repath debounce scheduler preventing per-frame A* spikes on frequent SetDestination calls.

using UnityEngine;

namespace PlatformNavigation2D.Core.Traversal
{
    /// <summary>
    /// Pure zero-GC repath scheduler applying interval debouncing, destination movement thresholds,
    /// active-traversal deferral, and bounded failure retries (see ADR-006 section 3.2.3).
    /// </summary>
    public sealed class RepathScheduler
    {
        private RepathPolicy _policy;
        private bool _hasDestination;
        private bool _hasLastPlanned;
        private bool _hasPendingRepath;
        private bool _hasDebouncedTrigger;
        private bool _isForced;
        private Vector2 _requestedDestination;
        private Vector2 _lastPlannedDestination;
        private float _timeSinceLastRepath;
        private float _failureCooldownRemaining;
        private int _consecutiveFailureCount;

        /// <summary>
        /// Active scheduling policy.
        /// </summary>
        public RepathPolicy Policy
        {
            get => _policy;
            set => _policy = value;
        }

        /// <summary>
        /// Returns <c>true</c> if a destination has been requested via <see cref="RequestDestination"/>.
        /// </summary>
        public bool HasDestination => _hasDestination;

        /// <summary>
        /// Most recently requested world-space destination.
        /// </summary>
        public Vector2 RequestedDestination => _requestedDestination;

        /// <summary>
        /// Destination used for the most recent completed repath.
        /// </summary>
        public Vector2 LastPlannedDestination => _lastPlannedDestination;

        /// <summary>
        /// Returns <c>true</c> when a repath is queued awaiting debounce or traversal completion.
        /// </summary>
        public bool HasPendingRepath => _hasPendingRepath;

        /// <summary>
        /// Number of consecutive failure-driven retries recorded since the last successful replan.
        /// </summary>
        public int ConsecutiveFailureCount => _consecutiveFailureCount;

        /// <summary>
        /// Initializes a new <see cref="RepathScheduler"/> with default <see cref="RepathPolicy"/>.
        /// </summary>
        public RepathScheduler()
            : this(RepathPolicy.Default)
        {
        }

        /// <summary>
        /// Initializes a new <see cref="RepathScheduler"/> with an explicit <paramref name="policy"/>.
        /// </summary>
        /// <param name="policy">Debounce and retry policy.</param>
        public RepathScheduler(in RepathPolicy policy)
        {
            _policy = policy;
        }

        /// <summary>
        /// Registers a destination request; marks a repath pending only when no path has been planned yet
        /// or <paramref name="destination"/> moved by at least <see cref="RepathPolicy.DestinationChangeThreshold"/>.
        /// </summary>
        /// <param name="destination">Desired world-space destination.</param>
        public void RequestDestination(Vector2 destination)
        {
            if (float.IsNaN(destination.x) || float.IsInfinity(destination.x)
                || float.IsNaN(destination.y) || float.IsInfinity(destination.y))
            {
                return;
            }

            float thresholdSq = _policy.DestinationChangeThreshold * _policy.DestinationChangeThreshold;
            bool movedSignificantly = !_hasDestination
                || !_hasLastPlanned
                || (destination - _lastPlannedDestination).sqrMagnitude >= thresholdSq;

            _requestedDestination = destination;
            _hasDestination = true;

            if (movedSignificantly)
            {
                _hasPendingRepath = true;
                _consecutiveFailureCount = 0;
            }
            else if (!_isForced && !_hasDebouncedTrigger)
            {
                // Destination moved back within threshold of the already-planned path; drop stale pending repath.
                _hasPendingRepath = false;
            }
        }

        /// <summary>
        /// Schedules a repath on the next eligible tick permitted by <see cref="RepathPolicy.MinRepathIntervalSeconds"/>
        /// without bypassing debounce or clearing failure cooldowns, preserving the pending trigger even when
        /// <see cref="RequestDestination"/> is subsequently called with the same destination.
        /// </summary>
        public void RequestDebouncedRepath()
        {
            if (!_hasDestination)
            {
                return;
            }

            _hasPendingRepath = true;
            _hasDebouncedTrigger = true;
        }

        /// <summary>
        /// Forces an immediate repath on the next eligible tick, bypassing the debounce interval.
        /// </summary>
        public void ForceRepath()
        {
            if (!_hasDestination)
            {
                return;
            }

            _hasPendingRepath = true;
            _isForced = true;
            _failureCooldownRemaining = 0f;
        }

        /// <summary>
        /// Requests a failure-driven replan subject to <see cref="RepathPolicy.MaxConsecutiveFailureRetries"/>
        /// and <see cref="RepathPolicy.FailureRetryCooldownSeconds"/>.
        /// </summary>
        /// <returns><c>true</c> if a retry was scheduled; <c>false</c> if no destination is set or retry limit was exceeded.</returns>
        public bool RequestFailureReplan()
        {
            if (!_hasDestination)
            {
                return false;
            }

            _consecutiveFailureCount++;
            if (_policy.MaxConsecutiveFailureRetries > 0
                && _consecutiveFailureCount > _policy.MaxConsecutiveFailureRetries)
            {
                _hasPendingRepath = false;
                return false;
            }

            _hasPendingRepath = true;
            _isForced = true;
            _failureCooldownRemaining = _policy.FailureRetryCooldownSeconds;
            return true;
        }

        /// <summary>
        /// Records completion of a pathfinding run so subsequent destination requests are debounced properly.
        /// </summary>
        /// <param name="plannedDestination">Destination that was just queried.</param>
        /// <param name="succeeded">Whether a usable path was found.</param>
        public void NotifyRepathCompleted(Vector2 plannedDestination, bool succeeded)
        {
            _lastPlannedDestination = plannedDestination;
            _hasLastPlanned = true;
            _hasPendingRepath = false;
            _hasDebouncedTrigger = false;
            _isForced = false;
            _timeSinceLastRepath = 0f;

            if (succeeded)
            {
                _consecutiveFailureCount = 0;
            }
        }

        /// <summary>
        /// Clears the active destination and all pending repath state.
        /// </summary>
        public void Clear()
        {
            _hasDestination = false;
            _hasLastPlanned = false;
            _hasPendingRepath = false;
            _hasDebouncedTrigger = false;
            _isForced = false;
            _requestedDestination = Vector2.zero;
            _lastPlannedDestination = Vector2.zero;
            _timeSinceLastRepath = 0f;
            _failureCooldownRemaining = 0f;
            _consecutiveFailureCount = 0;
        }

        /// <summary>
        /// Advances scheduler timers and determines whether a pathfinding query should execute on this frame (0 B GC).
        /// </summary>
        /// <param name="deltaTime">Elapsed frame time in seconds.</param>
        /// <param name="hasValidPath">Whether the agent currently has a valid, non-stale path.</param>
        /// <param name="isExecutingTraversal">Whether an off-mesh traversal is currently executing.</param>
        /// <param name="targetDestination">Populated with the destination to plan toward when returning <c>true</c>.</param>
        /// <returns><c>true</c> if A* should run now; otherwise <c>false</c>.</returns>
        public bool ShouldRepathNow(
            float deltaTime,
            bool hasValidPath,
            bool isExecutingTraversal,
            out Vector2 targetDestination)
        {
            targetDestination = _requestedDestination;

            if (deltaTime > 0f && !float.IsNaN(deltaTime) && !float.IsInfinity(deltaTime))
            {
                _timeSinceLastRepath += deltaTime;
                if (_failureCooldownRemaining > 0f)
                {
                    _failureCooldownRemaining -= deltaTime;
                    if (_failureCooldownRemaining < 0f)
                    {
                        _failureCooldownRemaining = 0f;
                    }
                }
            }

            if (!_hasDestination)
            {
                return false;
            }

            if (isExecutingTraversal && _policy.DeferDuringActiveTraversal)
            {
                return false;
            }

            if (_failureCooldownRemaining > 0f)
            {
                return false;
            }

            bool needsRepath = _hasPendingRepath || (!hasValidPath && !_hasLastPlanned);
            if (!needsRepath)
            {
                return false;
            }

            if (!_isForced
                && _hasLastPlanned
                && _timeSinceLastRepath < _policy.MinRepathIntervalSeconds)
            {
                return false;
            }

            _hasPendingRepath = false;
            _hasDebouncedTrigger = false;
            _isForced = false;
            _timeSinceLastRepath = 0f;
            targetDestination = _requestedDestination;
            return true;
        }
    }
}
