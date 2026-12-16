// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Describes one-way platform effector filtering parameters in pure target-space form.

using System;
using UnityEngine;

namespace PlatformNavigation2D.Core.Geometry
{
    /// <summary>
    /// Pure descriptor of a one-way platform effector's allowed surface arc (see ADR-001).
    /// </summary>
    public readonly struct OneWayEffectorInfo : IEquatable<OneWayEffectorInfo>
    {
        /// <summary>
        /// Default value representing a standard solid collider with no one-way effector.
        /// </summary>
        public static readonly OneWayEffectorInfo None = new OneWayEffectorInfo(false, Vector2.up, 180f);

        /// <summary>
        /// Indicates whether one-way arc filtering is active for the source.
        /// </summary>
        public bool IsOneWay { get; }

        /// <summary>
        /// Center normal direction of the passable surface arc in target graph space.
        /// </summary>
        public Vector2 AllowedNormalWorld { get; }

        /// <summary>
        /// Total angular width of the allowed surface arc in degrees (<c>[0, 360]</c>).
        /// </summary>
        public float SurfaceArcDegrees { get; }

        /// <summary>
        /// Initializes a new <see cref="OneWayEffectorInfo"/>.
        /// </summary>
        /// <param name="isOneWay">Whether one-way surface filtering is enabled.</param>
        /// <param name="allowedNormalWorld">Allowed surface normal direction in target graph space.</param>
        /// <param name="surfaceArcDegrees">Total arc width in degrees centered on <paramref name="allowedNormalWorld"/>.</param>
        public OneWayEffectorInfo(bool isOneWay, Vector2 allowedNormalWorld, float surfaceArcDegrees)
        {
            IsOneWay = isOneWay;
            AllowedNormalWorld = allowedNormalWorld;
            SurfaceArcDegrees = Mathf.Clamp(surfaceArcDegrees, 0f, 360f);
        }

        /// <inheritdoc />
        public bool Equals(OneWayEffectorInfo other)
        {
            return IsOneWay == other.IsOneWay
                && AllowedNormalWorld.Equals(other.AllowedNormalWorld)
                && SurfaceArcDegrees.Equals(other.SurfaceArcDegrees);
        }

        /// <inheritdoc />
        public override bool Equals(object obj)
        {
            return obj is OneWayEffectorInfo other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            return HashCode.Combine(IsOneWay, AllowedNormalWorld, SurfaceArcDegrees);
        }
    }
}
