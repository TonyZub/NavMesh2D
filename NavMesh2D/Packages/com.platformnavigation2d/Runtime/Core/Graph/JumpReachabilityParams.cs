// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Configures ballistic parameters for conservative parabolic jump reachability checks.

using System;

namespace PlatformNavigation2D.Core.Graph
{
    /// <summary>
    /// Explicit ballistic assumptions used by <see cref="ParabolicJumpReachabilityValidator"/>
    /// to test whether a jump arc fits without obstructing geometry (see ADR-006 section 2.1 and 3.1.3).
    /// </summary>
    public readonly struct JumpReachabilityParams
    {
        /// <summary>
        /// Default conservative platformer jump parameters (<c>vY = 9</c>, <c>vX = 5.5</c>, <c>g = 20</c>).
        /// </summary>
        public static readonly JumpReachabilityParams Default = new JumpReachabilityParams(
            maxJumpSpeed: 9f,
            maxHorizontalSpeed: 5.5f,
            gravityMagnitude: 20f,
            landingTolerance: 0.15f,
            trajectorySampleCount: 12);

        /// <summary>
        /// Maximum vertical takeoff speed in world units per second (<c>&gt; 0</c>).
        /// </summary>
        public float MaxJumpSpeed { get; }

        /// <summary>
        /// Maximum horizontal air speed in world units per second (<c>&gt; 0</c>).
        /// </summary>
        public float MaxHorizontalSpeed { get; }

        /// <summary>
        /// Downward gravitational acceleration magnitude in world units per second squared (<c>&gt; 0</c>).
        /// </summary>
        public float GravityMagnitude { get; }

        /// <summary>
        /// Landing tolerance margin in world units (<c>&gt;= 0</c>).
        /// </summary>
        public float LandingTolerance { get; }

        /// <summary>
        /// Number of parabolic sample segments checked for obstacle clearance (<c>&gt;= 2</c>).
        /// </summary>
        public int TrajectorySampleCount { get; }

        /// <summary>
        /// Initializes a new <see cref="JumpReachabilityParams"/> configuration.
        /// </summary>
        public JumpReachabilityParams(
            float maxJumpSpeed,
            float maxHorizontalSpeed,
            float gravityMagnitude,
            float landingTolerance = 0.15f,
            int trajectorySampleCount = 12)
        {
            if (float.IsNaN(maxJumpSpeed) || float.IsInfinity(maxJumpSpeed) || maxJumpSpeed <= 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(maxJumpSpeed), maxJumpSpeed, "Must be finite and > 0.");
            }

            if (float.IsNaN(maxHorizontalSpeed) || float.IsInfinity(maxHorizontalSpeed) || maxHorizontalSpeed <= 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(maxHorizontalSpeed), maxHorizontalSpeed, "Must be finite and > 0.");
            }

            if (float.IsNaN(gravityMagnitude) || float.IsInfinity(gravityMagnitude) || gravityMagnitude <= 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(gravityMagnitude), gravityMagnitude, "Must be finite and > 0.");
            }

            if (float.IsNaN(landingTolerance) || float.IsInfinity(landingTolerance) || landingTolerance < 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(landingTolerance), landingTolerance, "Must be finite and >= 0.");
            }

            if (trajectorySampleCount < 2)
            {
                throw new ArgumentOutOfRangeException(nameof(trajectorySampleCount), trajectorySampleCount, "Must be >= 2.");
            }

            MaxJumpSpeed = maxJumpSpeed;
            MaxHorizontalSpeed = maxHorizontalSpeed;
            GravityMagnitude = gravityMagnitude;
            LandingTolerance = landingTolerance;
            TrajectorySampleCount = trajectorySampleCount;
        }
    }
}
