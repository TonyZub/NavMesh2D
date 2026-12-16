// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Computes surface inclination angles (0..180 deg) and orientation bands relative to gravity.

using System;
using UnityEngine;

namespace PlatformNavigation2D.Core.Geometry
{
    /// <summary>
    /// Pure orientation math for evaluating surface angles relative to gravity (see ADR-003).
    /// </summary>
    public static class SurfaceOrientationMath
    {
        /// <summary>
        /// Minimum squared length accepted for non-zero direction vectors.
        /// </summary>
        public const float MinVectorLengthSquared = 1e-12f;

        /// <summary>
        /// Default inclusive upper bound in degrees for <see cref="SurfaceBand.Floor"/>.
        /// </summary>
        public const float DefaultMaxFloorAngleDegrees = 45f;

        /// <summary>
        /// Default inclusive lower bound in degrees for <see cref="SurfaceBand.Ceiling"/>.
        /// </summary>
        public const float DefaultMinCeilingAngleDegrees = 135f;

        /// <summary>
        /// Default global gravity direction in 2D world space (<c>(0, -1)</c>).
        /// </summary>
        public static readonly Vector2 DefaultGravityDirection = new Vector2(0f, -1f);

        /// <summary>
        /// Computes the surface inclination angle in degrees relative to <see cref="DefaultGravityDirection"/>.
        /// </summary>
        /// <param name="outwardNormal">Non-zero outward surface normal in world space.</param>
        /// <returns>
        /// Inclination angle in degrees in the inclusive range <c>[0, 180]</c>, where <c>0</c> is flat
        /// ground, <c>90</c> is a vertical wall, and <c>180</c> is an inverted ceiling.
        /// </returns>
        /// <exception cref="ArgumentException">
        /// Thrown when <paramref name="outwardNormal"/> is zero-length or contains non-finite values.
        /// </exception>
        public static float ComputeSurfaceAngleDegrees(Vector2 outwardNormal)
        {
            return ComputeSurfaceAngleDegrees(outwardNormal, DefaultGravityDirection);
        }

        /// <summary>
        /// Computes the surface inclination angle in degrees relative to an explicit gravity vector.
        /// </summary>
        /// <param name="outwardNormal">Non-zero outward surface normal in world space.</param>
        /// <param name="gravityDirection">Non-zero gravity vector in world space (normalized internally).</param>
        /// <returns>
        /// Inclination angle in degrees in the inclusive range <c>[0, 180]</c>, where <c>0</c> is flat
        /// ground, <c>90</c> is a vertical wall, and <c>180</c> is an inverted ceiling.
        /// </returns>
        /// <remarks>
        /// Implements the orientation convention in ADR-003: full circular traversal is modeled via
        /// agent orientation modes rather than slope angles above 180 degrees.
        /// </remarks>
        /// <exception cref="ArgumentException">
        /// Thrown when either <paramref name="outwardNormal"/> or <paramref name="gravityDirection"/>
        /// has squared length at or below <see cref="MinVectorLengthSquared"/> or contains non-finite values.
        /// </exception>
        public static float ComputeSurfaceAngleDegrees(Vector2 outwardNormal, Vector2 gravityDirection)
        {
            Vector2 unitNormal = NormalizeOrThrow(outwardNormal, nameof(outwardNormal));
            Vector2 unitGravity = NormalizeOrThrow(gravityDirection, nameof(gravityDirection));

            // Anti-gravity points "up" for flat ground (angle = 0 deg when normal == -gravity).
            // Clamp dot to [-1, 1] so IEEE-754 rounding near +/-1 never produces NaN from Acos.
            Vector2 antiGravity = -unitGravity;
            float dot = Mathf.Clamp(Vector2.Dot(unitNormal, antiGravity), -1f, 1f);
            return Mathf.Acos(dot) * Mathf.Rad2Deg;
        }

        /// <summary>
        /// Classifies a surface inclination angle into a profile-independent <see cref="SurfaceBand"/>.
        /// </summary>
        /// <param name="surfaceAngleDegrees">Surface inclination angle in degrees in <c>[0, 180]</c>.</param>
        /// <param name="maxFloorAngleDegrees">
        /// Inclusive upper angle threshold in degrees for <see cref="SurfaceBand.Floor"/>.
        /// </param>
        /// <param name="minCeilingAngleDegrees">
        /// Inclusive lower angle threshold in degrees for <see cref="SurfaceBand.Ceiling"/>.
        /// </param>
        /// <returns>
        /// <see cref="SurfaceBand.Floor"/> when <paramref name="surfaceAngleDegrees"/> is at or below
        /// <paramref name="maxFloorAngleDegrees"/>, <see cref="SurfaceBand.Ceiling"/> when at or above
        /// <paramref name="minCeilingAngleDegrees"/>, otherwise <see cref="SurfaceBand.Wall"/>.
        /// </returns>
        /// <exception cref="ArgumentOutOfRangeException">
        /// Thrown when any angle is non-finite or thresholds violate
        /// <c>0 &lt;= maxFloorAngleDegrees &lt;= minCeilingAngleDegrees &lt;= 180</c>.
        /// </exception>
        public static SurfaceBand ClassifySurfaceBand(
            float surfaceAngleDegrees,
            float maxFloorAngleDegrees = DefaultMaxFloorAngleDegrees,
            float minCeilingAngleDegrees = DefaultMinCeilingAngleDegrees)
        {
            ValidateFiniteAngle(surfaceAngleDegrees, nameof(surfaceAngleDegrees));
            ValidateFiniteAngle(maxFloorAngleDegrees, nameof(maxFloorAngleDegrees));
            ValidateFiniteAngle(minCeilingAngleDegrees, nameof(minCeilingAngleDegrees));

            if (maxFloorAngleDegrees < 0f || maxFloorAngleDegrees > 180f)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(maxFloorAngleDegrees),
                    maxFloorAngleDegrees,
                    "Floor threshold must be in [0, 180] degrees.");
            }

            if (minCeilingAngleDegrees < maxFloorAngleDegrees || minCeilingAngleDegrees > 180f)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(minCeilingAngleDegrees),
                    minCeilingAngleDegrees,
                    "Ceiling threshold must be in [maxFloorAngleDegrees, 180] degrees.");
            }

            if (surfaceAngleDegrees <= maxFloorAngleDegrees)
            {
                return SurfaceBand.Floor;
            }

            if (surfaceAngleDegrees >= minCeilingAngleDegrees)
            {
                return SurfaceBand.Ceiling;
            }

            return SurfaceBand.Wall;
        }

        private static Vector2 NormalizeOrThrow(Vector2 vector, string paramName)
        {
            if (!IsFinite(vector.x) || !IsFinite(vector.y))
            {
                throw new ArgumentException("Vector contains NaN or Infinity.", paramName);
            }

            float lengthSquared = vector.sqrMagnitude;
            if (lengthSquared <= MinVectorLengthSquared)
            {
                throw new ArgumentException("Vector length must be greater than zero.", paramName);
            }

            float inverseLength = 1f / Mathf.Sqrt(lengthSquared);
            return new Vector2(vector.x * inverseLength, vector.y * inverseLength);
        }

        private static void ValidateFiniteAngle(float angleDegrees, string paramName)
        {
            if (!IsFinite(angleDegrees))
            {
                throw new ArgumentOutOfRangeException(paramName, angleDegrees, "Angle must be finite.");
            }
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
