// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Result returned by IJumpReachabilityValidator describing arc reachability and obstruction.

using UnityEngine;

namespace PlatformNavigation2D.Core.Graph
{
    /// <summary>
    /// Immutable outcome of a jump trajectory validation check (see ADR-006 section 3.1.3).
    /// </summary>
    public readonly struct JumpValidationResult
    {
        /// <summary>
        /// Indicates whether a valid unobstructed jump trajectory exists under the validator's assumptions.
        /// </summary>
        public bool IsReachable { get; }

        /// <summary>
        /// Estimated airborne duration in seconds for the validated trajectory (<c>0</c> when unreachable).
        /// </summary>
        public float RequiredAirTimeSeconds { get; }

        /// <summary>
        /// World-space highest point of the sampled parabolic arc.
        /// </summary>
        public Vector2 ApexPoint { get; }

        /// <summary>
        /// World-space point where trajectory clearance was blocked (valid when <see cref="IsReachable"/> is <c>false</c>).
        /// </summary>
        public Vector2 BlockedPoint { get; }

        /// <summary>
        /// Initializes a new <see cref="JumpValidationResult"/>.
        /// </summary>
        public JumpValidationResult(
            bool isReachable,
            float requiredAirTimeSeconds,
            Vector2 apexPoint,
            Vector2 blockedPoint)
        {
            IsReachable = isReachable;
            RequiredAirTimeSeconds = requiredAirTimeSeconds;
            ApexPoint = apexPoint;
            BlockedPoint = blockedPoint;
        }
    }
}
