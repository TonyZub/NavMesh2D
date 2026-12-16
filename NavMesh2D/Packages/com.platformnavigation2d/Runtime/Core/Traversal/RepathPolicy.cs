// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Immutable debounce and retry policy configuring RepathScheduler.

using System;

namespace PlatformNavigation2D.Core.Traversal
{
    /// <summary>
    /// Immutable scheduling policy controlling repath debouncing, destination change thresholds,
    /// active-traversal deferral, and failure retry caps (see ADR-006 section 3.2.3).
    /// </summary>
    public readonly struct RepathPolicy : IEquatable<RepathPolicy>
    {
        /// <summary>
        /// Default minimum interval in seconds between consecutive A* replans (<c>0.15s</c>).
        /// </summary>
        public const float DefaultMinRepathIntervalSeconds = 0.15f;

        /// <summary>
        /// Default destination displacement threshold in world units required to trigger a repath (<c>0.25</c>).
        /// </summary>
        public const float DefaultDestinationChangeThreshold = 0.25f;

        /// <summary>
        /// Default maximum consecutive failure-triggered replans (<c>3</c>).
        /// </summary>
        public const int DefaultMaxConsecutiveFailureRetries = 3;

        /// <summary>
        /// Default cooldown in seconds after a failure before scheduling a retry (<c>0.25s</c>).
        /// </summary>
        public const float DefaultFailureRetryCooldownSeconds = 0.25f;

        /// <summary>
        /// Default repath policy matching ADR-006 recommendations.
        /// </summary>
        public static readonly RepathPolicy Default = new RepathPolicy(
            DefaultMinRepathIntervalSeconds,
            DefaultDestinationChangeThreshold,
            deferDuringActiveTraversal: true,
            DefaultMaxConsecutiveFailureRetries,
            DefaultFailureRetryCooldownSeconds);

        /// <summary>
        /// Minimum time in seconds between consecutive debounced A* queries.
        /// </summary>
        public float MinRepathIntervalSeconds { get; }

        /// <summary>
        /// Minimum Euclidean shift in world units of the requested destination before replanning an already valid path.
        /// </summary>
        public float DestinationChangeThreshold { get; }

        /// <summary>
        /// When <c>true</c>, defers repath execution while an off-mesh traversal is actively executing.
        /// </summary>
        public bool DeferDuringActiveTraversal { get; }

        /// <summary>
        /// Maximum consecutive failure-driven retries permitted (<c>0</c> = unlimited).
        /// </summary>
        public int MaxConsecutiveFailureRetries { get; }

        /// <summary>
        /// Cooldown delay in seconds before retrying after a failure-triggered replan request.
        /// </summary>
        public float FailureRetryCooldownSeconds { get; }

        /// <summary>
        /// Initializes a new <see cref="RepathPolicy"/>.
        /// </summary>
        public RepathPolicy(
            float minRepathIntervalSeconds = DefaultMinRepathIntervalSeconds,
            float destinationChangeThreshold = DefaultDestinationChangeThreshold,
            bool deferDuringActiveTraversal = true,
            int maxConsecutiveFailureRetries = DefaultMaxConsecutiveFailureRetries,
            float failureRetryCooldownSeconds = DefaultFailureRetryCooldownSeconds)
        {
            ValidateNonNegative(minRepathIntervalSeconds, nameof(minRepathIntervalSeconds));
            ValidateNonNegative(destinationChangeThreshold, nameof(destinationChangeThreshold));
            ValidateNonNegative(failureRetryCooldownSeconds, nameof(failureRetryCooldownSeconds));

            MinRepathIntervalSeconds = minRepathIntervalSeconds;
            DestinationChangeThreshold = destinationChangeThreshold;
            DeferDuringActiveTraversal = deferDuringActiveTraversal;
            MaxConsecutiveFailureRetries = maxConsecutiveFailureRetries < 0 ? 0 : maxConsecutiveFailureRetries;
            FailureRetryCooldownSeconds = failureRetryCooldownSeconds;
        }

        /// <inheritdoc />
        public bool Equals(RepathPolicy other)
        {
            return MinRepathIntervalSeconds.Equals(other.MinRepathIntervalSeconds)
                && DestinationChangeThreshold.Equals(other.DestinationChangeThreshold)
                && DeferDuringActiveTraversal == other.DeferDuringActiveTraversal
                && MaxConsecutiveFailureRetries == other.MaxConsecutiveFailureRetries
                && FailureRetryCooldownSeconds.Equals(other.FailureRetryCooldownSeconds);
        }

        /// <inheritdoc />
        public override bool Equals(object obj)
        {
            return obj is RepathPolicy other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            return HashCode.Combine(
                MinRepathIntervalSeconds,
                DestinationChangeThreshold,
                DeferDuringActiveTraversal,
                MaxConsecutiveFailureRetries,
                FailureRetryCooldownSeconds);
        }

        private static void ValidateNonNegative(float value, string paramName)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value < 0f)
            {
                throw new ArgumentOutOfRangeException(paramName, value, "Value must be finite and non-negative.");
            }
        }
    }
}
