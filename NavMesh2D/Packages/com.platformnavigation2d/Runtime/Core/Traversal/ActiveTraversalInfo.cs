// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Immutable snapshot of an active or terminal traversal execution with monotonic ExecutionToken.

using System;

namespace PlatformNavigation2D.Core.Traversal
{
    /// <summary>
    /// Immutable value snapshot describing the current or finished traversal managed by
    /// <see cref="TraversalStateMachine"/> (see ADR-006 section 3.2.2).
    /// </summary>
    public readonly struct ActiveTraversalInfo : IEquatable<ActiveTraversalInfo>
    {
        /// <summary>
        /// Default inactive snapshot (<c>State == Idle</c>, <c>ExecutionToken == 0</c>).
        /// </summary>
        public static readonly ActiveTraversalInfo None = default;

        /// <summary>
        /// Monotonic execution token uniquely identifying one <see cref="TraversalState.Executing"/> instance
        /// (<c>0</c> when not executing).
        /// </summary>
        public int ExecutionToken { get; }

        /// <summary>
        /// Lifecycle state of this traversal snapshot.
        /// </summary>
        public TraversalState State { get; }

        /// <summary>
        /// Underlying <see cref="TraversalSegment"/> being executed.
        /// </summary>
        public TraversalSegment Segment { get; }

        /// <summary>
        /// Elapsed execution time in seconds since entering <see cref="TraversalState.Executing"/>.
        /// </summary>
        public float ElapsedSeconds { get; }

        /// <summary>
        /// Configured execution timeout in seconds (<c>0</c> = no timeout).
        /// </summary>
        public float TimeoutSeconds { get; }

        /// <summary>
        /// Returns <c>true</c> while the traversal is in <see cref="TraversalState.Pending"/>,
        /// <see cref="TraversalState.Approaching"/>, or <see cref="TraversalState.Executing"/>.
        /// </summary>
        public bool IsActive =>
            State == TraversalState.Pending
            || State == TraversalState.Approaching
            || State == TraversalState.Executing;

        /// <summary>
        /// Initializes a new <see cref="ActiveTraversalInfo"/> snapshot.
        /// </summary>
        public ActiveTraversalInfo(
            int executionToken,
            TraversalState state,
            in TraversalSegment segment,
            float elapsedSeconds,
            float timeoutSeconds)
        {
            ExecutionToken = executionToken;
            State = state;
            Segment = segment;
            ElapsedSeconds = elapsedSeconds;
            TimeoutSeconds = timeoutSeconds;
        }

        /// <inheritdoc />
        public bool Equals(ActiveTraversalInfo other)
        {
            return ExecutionToken == other.ExecutionToken
                && State == other.State
                && Segment.Equals(other.Segment)
                && ElapsedSeconds.Equals(other.ElapsedSeconds)
                && TimeoutSeconds.Equals(other.TimeoutSeconds);
        }

        /// <inheritdoc />
        public override bool Equals(object obj)
        {
            return obj is ActiveTraversalInfo other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            return HashCode.Combine(ExecutionToken, State, Segment, ElapsedSeconds, TimeoutSeconds);
        }
    }
}
