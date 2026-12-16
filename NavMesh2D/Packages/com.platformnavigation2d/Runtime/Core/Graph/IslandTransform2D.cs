// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Rigid 2D Euclidean isometry (translation + rotation) for dynamic navigation islands.

using System;
using UnityEngine;

namespace PlatformNavigation2D.Core.Graph
{
    /// <summary>
    /// Immutable rigid 2D transform (translation plus Z rotation, without scale or shear) preserving
    /// Euclidean distances for <see cref="NavigationIsland"/> local graphs (see ADR-007 section 3.1.2).
    /// </summary>
    public readonly struct IslandTransform2D : IEquatable<IslandTransform2D>
    {
        /// <summary>
        /// Default linear displacement threshold in world units used for dirty-transform filtering.
        /// </summary>
        public const float DefaultPositionEpsilon = 0.01f;

        /// <summary>
        /// Default angular displacement threshold in radians (~0.5 deg) used for dirty-transform filtering.
        /// </summary>
        public const float DefaultRotationRadiansEpsilon = 0.0087f;

        private const float IdentityPositionEpsilonSquared = 1e-10f;
        private const float IdentityRotationEpsilon = 1e-6f;
        private const float TwoPi = Mathf.PI * 2f;

        /// <summary>
        /// Identity 2D transform at the origin with zero rotation.
        /// </summary>
        public static readonly IslandTransform2D Identity = new IslandTransform2D(Vector2.zero, 0f, 1f, 0f, true);

        /// <summary>
        /// World-space 2D origin of the island root.
        /// </summary>
        public Vector2 Position { get; }

        /// <summary>
        /// Counter-clockwise Z rotation in radians wrapped to <c>(-PI, PI]</c>.
        /// </summary>
        public float RotationRadians { get; }

        /// <summary>
        /// Precomputed cosine of <see cref="RotationRadians"/>.
        /// </summary>
        public float Cos { get; }

        /// <summary>
        /// Precomputed sine of <see cref="RotationRadians"/>.
        /// </summary>
        public float Sin { get; }

        /// <summary>
        /// Indicates whether this transform is effectively equal to <see cref="Identity"/>.
        /// </summary>
        public bool IsIdentity { get; }

        private IslandTransform2D(
            Vector2 position,
            float rotationRadians,
            float cos,
            float sin,
            bool isIdentity)
        {
            Position = position;
            RotationRadians = rotationRadians;
            Cos = cos;
            Sin = sin;
            IsIdentity = isIdentity;
        }

        /// <summary>
        /// Creates a rigid <see cref="IslandTransform2D"/> from world-space position and Z rotation in radians.
        /// </summary>
        /// <param name="position">World-space XY position.</param>
        /// <param name="rotationRadians">Counter-clockwise Z rotation in radians.</param>
        /// <returns>Normalized rigid 2D transform.</returns>
        public static IslandTransform2D FromPositionRotation(Vector2 position, float rotationRadians)
        {
            Vector2 safePosition = SanitizeVector(position);
            float wrappedAngle = WrapAngleRadians(SanitizeFloat(rotationRadians));
            bool isIdentity = safePosition.sqrMagnitude <= IdentityPositionEpsilonSquared
                && Mathf.Abs(wrappedAngle) <= IdentityRotationEpsilon;

            if (isIdentity)
            {
                return Identity;
            }

            return new IslandTransform2D(
                safePosition,
                wrappedAngle,
                Mathf.Cos(wrappedAngle),
                Mathf.Sin(wrappedAngle),
                false);
        }

        /// <summary>
        /// Extracts a rigid XY translation and Z rotation from a 4x4 local-to-world matrix.
        /// </summary>
        /// <param name="matrix">Source 4x4 transform matrix.</param>
        /// <returns>Equivalent rigid 2D transform ignoring scale and shear.</returns>
        public static IslandTransform2D FromMatrix4x4(in Matrix4x4 matrix)
        {
            Vector2 position = new Vector2(matrix.m03, matrix.m13);
            float axisX = matrix.m00;
            float axisY = matrix.m10;
            float rotationRadians = (axisX * axisX) + (axisY * axisY) > 1e-12f
                ? Mathf.Atan2(axisY, axisX)
                : 0f;

            return FromPositionRotation(position, rotationRadians);
        }

        /// <summary>
        /// Transforms a point from island-local coordinates into world space (0 B GC).
        /// </summary>
        /// <param name="localPoint">Point in island-local coordinates.</param>
        /// <returns>Corresponding world-space point.</returns>
        public Vector2 LocalToWorldPoint(Vector2 localPoint)
        {
            if (IsIdentity)
            {
                return localPoint;
            }

            return new Vector2(
                Position.x + (localPoint.x * Cos) - (localPoint.y * Sin),
                Position.y + (localPoint.x * Sin) + (localPoint.y * Cos));
        }

        /// <summary>
        /// Transforms a point from world space into island-local coordinates (0 B GC).
        /// </summary>
        /// <param name="worldPoint">Point in world space.</param>
        /// <returns>Corresponding island-local point.</returns>
        public Vector2 WorldToLocalPoint(Vector2 worldPoint)
        {
            if (IsIdentity)
            {
                return worldPoint;
            }

            float dx = worldPoint.x - Position.x;
            float dy = worldPoint.y - Position.y;
            return new Vector2(
                (dx * Cos) + (dy * Sin),
                (-dx * Sin) + (dy * Cos));
        }

        /// <summary>
        /// Rotates a direction or normal vector from island-local space into world space (0 B GC).
        /// </summary>
        /// <param name="localDirection">Direction vector in island-local space.</param>
        /// <returns>Rotated world-space direction vector.</returns>
        public Vector2 LocalToWorldDirection(Vector2 localDirection)
        {
            if (IsIdentity)
            {
                return localDirection;
            }

            return new Vector2(
                (localDirection.x * Cos) - (localDirection.y * Sin),
                (localDirection.x * Sin) + (localDirection.y * Cos));
        }

        /// <summary>
        /// Rotates a direction or normal vector from world space into island-local space (0 B GC).
        /// </summary>
        /// <param name="worldDirection">Direction vector in world space.</param>
        /// <returns>Rotated island-local direction vector.</returns>
        public Vector2 WorldToLocalDirection(Vector2 worldDirection)
        {
            if (IsIdentity)
            {
                return worldDirection;
            }

            return new Vector2(
                (worldDirection.x * Cos) + (worldDirection.y * Sin),
                (-worldDirection.x * Sin) + (worldDirection.y * Cos));
        }

        /// <summary>
        /// Computes the tight world-space AABB enclosing all four corners of <paramref name="localBounds"/> (0 B GC).
        /// </summary>
        /// <param name="localBounds">Axis-aligned bounding box in island-local coordinates.</param>
        /// <returns>World-space axis-aligned bounding box.</returns>
        public Rect TransformBounds(Rect localBounds)
        {
            if (IsIdentity)
            {
                return localBounds;
            }

            Vector2 c0 = LocalToWorldPoint(new Vector2(localBounds.xMin, localBounds.yMin));
            Vector2 c1 = LocalToWorldPoint(new Vector2(localBounds.xMax, localBounds.yMin));
            Vector2 c2 = LocalToWorldPoint(new Vector2(localBounds.xMax, localBounds.yMax));
            Vector2 c3 = LocalToWorldPoint(new Vector2(localBounds.xMin, localBounds.yMax));

            float minX = Mathf.Min(Mathf.Min(c0.x, c1.x), Mathf.Min(c2.x, c3.x));
            float minY = Mathf.Min(Mathf.Min(c0.y, c1.y), Mathf.Min(c2.y, c3.y));
            float maxX = Mathf.Max(Mathf.Max(c0.x, c1.x), Mathf.Max(c2.x, c3.x));
            float maxY = Mathf.Max(Mathf.Max(c0.y, c1.y), Mathf.Max(c2.y, c3.y));

            return Rect.MinMaxRect(minX, minY, maxX, maxY);
        }

        /// <summary>
        /// Compares this transform with <paramref name="other"/> within explicit position and rotation tolerances.
        /// </summary>
        /// <param name="other">Other island transform to compare against.</param>
        /// <param name="positionEpsilon">Maximum allowed Euclidean position difference in world units.</param>
        /// <param name="rotationRadiansEpsilon">Maximum allowed shortest-arc angular difference in radians.</param>
        /// <returns><c>true</c> if both position and rotation differences are within tolerances; otherwise <c>false</c>.</returns>
        public bool ApproximatelyEquals(
            in IslandTransform2D other,
            float positionEpsilon = DefaultPositionEpsilon,
            float rotationRadiansEpsilon = DefaultRotationRadiansEpsilon)
        {
            float safePosEps = positionEpsilon < 0f ? 0f : positionEpsilon;
            float safeRotEps = rotationRadiansEpsilon < 0f ? 0f : rotationRadiansEpsilon;

            float dx = Position.x - other.Position.x;
            float dy = Position.y - other.Position.y;
            if ((dx * dx) + (dy * dy) > safePosEps * safePosEps)
            {
                return false;
            }

            float angleDelta = Mathf.Abs(WrapAngleRadians(RotationRadians - other.RotationRadians));
            return angleDelta <= safeRotEps;
        }

        /// <inheritdoc />
        public bool Equals(IslandTransform2D other)
        {
            return Position.Equals(other.Position)
                && RotationRadians.Equals(other.RotationRadians)
                && IsIdentity == other.IsIdentity;
        }

        /// <inheritdoc />
        public override bool Equals(object obj)
        {
            return obj is IslandTransform2D other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            return HashCode.Combine(Position, RotationRadians, IsIdentity);
        }

        /// <summary>
        /// Equality operator comparing position, rotation, and identity flag.
        /// </summary>
        public static bool operator ==(IslandTransform2D left, IslandTransform2D right)
        {
            return left.Equals(right);
        }

        /// <summary>
        /// Inequality operator comparing position, rotation, and identity flag.
        /// </summary>
        public static bool operator !=(IslandTransform2D left, IslandTransform2D right)
        {
            return !left.Equals(right);
        }

        private static float WrapAngleRadians(float radians)
        {
            float wrapped = radians % TwoPi;
            if (wrapped <= -Mathf.PI)
            {
                wrapped += TwoPi;
            }
            else if (wrapped > Mathf.PI)
            {
                wrapped -= TwoPi;
            }

            return wrapped == 0f ? 0f : wrapped;
        }

        private static float SanitizeFloat(float value)
        {
            return float.IsNaN(value) || float.IsInfinity(value) ? 0f : value;
        }

        private static Vector2 SanitizeVector(Vector2 value)
        {
            return new Vector2(SanitizeFloat(value.x), SanitizeFloat(value.y));
        }
    }
}
