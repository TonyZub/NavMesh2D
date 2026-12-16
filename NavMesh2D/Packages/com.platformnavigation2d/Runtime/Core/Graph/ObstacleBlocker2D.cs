// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Pure 2D oriented bounding box (OBB) dynamic topology obstacle blocker with zero-GC tests.

using System;
using UnityEngine;
using PlatformNavigation2D.Core.Profiles;

namespace PlatformNavigation2D.Core.Graph
{
    /// <summary>
    /// Immutable 2D oriented bounding box descriptor representing a dynamic door, gate, or temporary
    /// topology blocker inside <see cref="DynamicNavigationWorld"/> (see ADR-007 section 3.3).
    /// </summary>
    public readonly struct ObstacleBlocker2D : IEquatable<ObstacleBlocker2D>
    {
        /// <summary>
        /// Sentinel identifier representing an unassigned or absent obstacle.
        /// </summary>
        public const int InvalidId = -1;

        private const float GeometryEpsilon = 1e-5f;
        private const float ParallelDirectionEpsilon = 1e-7f;

        /// <summary>
        /// Dense obstacle identifier assigned by <see cref="DynamicNavigationWorld"/>.
        /// </summary>
        public int ObstacleId { get; }

        /// <summary>
        /// Originating source identifier (for example <c>NavigationObstacle2D.GetInstanceID()</c>).
        /// </summary>
        public int SourceId { get; }

        /// <summary>
        /// World-space center of the 2D oriented box.
        /// </summary>
        public Vector2 Center { get; }

        /// <summary>
        /// Non-negative half-extents along the obstacle's local X and Y axes in world units.
        /// </summary>
        public Vector2 HalfExtents { get; }

        /// <summary>
        /// Counter-clockwise Z rotation in radians.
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
        /// Tight world-space AABB enclosing the uninflated oriented box.
        /// </summary>
        public Rect WorldBounds { get; }

        /// <summary>
        /// Indicates whether this obstacle currently blocks navigation topology.
        /// </summary>
        public bool IsBlocking { get; }

        /// <summary>
        /// 32-bit bitmask of navigation areas affected by this obstacle (default <see cref="AgentProfile.AllAreasMask"/>).
        /// </summary>
        public int AffectedAreaMask { get; }

        /// <summary>
        /// When <c>true</c>, <see cref="DynamicNavigationWorld"/> inflates the blocker by the profile's <c>Radius</c>.
        /// </summary>
        public bool ExpandByAgentRadius { get; }

        /// <summary>
        /// Initializes a new <see cref="ObstacleBlocker2D"/>.
        /// </summary>
        /// <param name="obstacleId">Obstacle identifier (may be <see cref="InvalidId"/> before registration).</param>
        /// <param name="sourceId">Originating component or object source identifier.</param>
        /// <param name="center">World-space OBB center.</param>
        /// <param name="halfExtents">Half-width and half-height along local OBB axes (clamped &gt;= 0).</param>
        /// <param name="rotationRadians">Counter-clockwise Z rotation in radians.</param>
        /// <param name="isBlocking">Whether the obstacle is currently blocking.</param>
        /// <param name="affectedAreaMask">32-bit mask of navigation areas blocked by this obstacle.</param>
        /// <param name="expandByAgentRadius">Whether to inflate the OBB by agent radius during world blocking tests.</param>
        public ObstacleBlocker2D(
            int obstacleId,
            int sourceId,
            Vector2 center,
            Vector2 halfExtents,
            float rotationRadians = 0f,
            bool isBlocking = true,
            int affectedAreaMask = AgentProfile.AllAreasMask,
            bool expandByAgentRadius = true)
        {
            ObstacleId = obstacleId;
            SourceId = sourceId;
            Center = SanitizeVector(center);
            HalfExtents = new Vector2(
                Mathf.Max(0f, SanitizeFloat(halfExtents.x)),
                Mathf.Max(0f, SanitizeFloat(halfExtents.y)));
            RotationRadians = SanitizeFloat(rotationRadians);
            Cos = Mathf.Cos(RotationRadians);
            Sin = Mathf.Sin(RotationRadians);
            IsBlocking = isBlocking;
            AffectedAreaMask = affectedAreaMask;
            ExpandByAgentRadius = expandByAgentRadius;
            WorldBounds = ComputeWorldBounds(Center, HalfExtents, Cos, Sin);
        }

        /// <summary>
        /// Returns a copy of this obstacle assigned a specific <paramref name="obstacleId"/>.
        /// </summary>
        /// <param name="obstacleId">Assigned dense obstacle identifier.</param>
        /// <returns>Updated obstacle descriptor.</returns>
        public ObstacleBlocker2D WithObstacleId(int obstacleId)
        {
            return new ObstacleBlocker2D(
                obstacleId,
                SourceId,
                Center,
                HalfExtents,
                RotationRadians,
                IsBlocking,
                AffectedAreaMask,
                ExpandByAgentRadius);
        }

        /// <summary>
        /// Returns a copy of this obstacle with an updated <see cref="IsBlocking"/> state.
        /// </summary>
        /// <param name="isBlocking">Desired blocking state.</param>
        /// <returns>Updated obstacle descriptor.</returns>
        public ObstacleBlocker2D WithBlocking(bool isBlocking)
        {
            return new ObstacleBlocker2D(
                ObstacleId,
                SourceId,
                Center,
                HalfExtents,
                RotationRadians,
                isBlocking,
                AffectedAreaMask,
                ExpandByAgentRadius);
        }

        /// <summary>
        /// Returns <c>true</c> if this obstacle affects navigation area <paramref name="areaId"/>.
        /// </summary>
        /// <param name="areaId">Navigation area index in <c>[0, 31]</c>.</param>
        /// <returns><c>true</c> when the corresponding bit in <see cref="AffectedAreaMask"/> is set.</returns>
        public bool AffectsArea(byte areaId)
        {
            return areaId < AreaCostTable.AreaCount && ((AffectedAreaMask & (1 << areaId)) != 0);
        }

        /// <summary>
        /// Computes the tight world-space AABB of this obstacle inflated by <paramref name="inflateRadius"/> (0 B GC).
        /// </summary>
        /// <param name="inflateRadius">Non-negative radial inflation in world units.</param>
        /// <returns>Tight world-space AABB of the inflated OBB.</returns>
        public Rect GetExpandedWorldBounds(float inflateRadius)
        {
            float safeRadius = inflateRadius > 0f ? inflateRadius : 0f;
            if (safeRadius <= 0f)
            {
                return WorldBounds;
            }

            Vector2 expandedHalf = new Vector2(HalfExtents.x + safeRadius, HalfExtents.y + safeRadius);
            return ComputeWorldBounds(Center, expandedHalf, Cos, Sin);
        }

        /// <summary>
        /// Tests whether <paramref name="worldPoint"/> lies inside this 2D OBB inflated by
        /// <paramref name="inflateRadius"/> (strictly 0 B GC).
        /// </summary>
        /// <param name="worldPoint">Point in world space.</param>
        /// <param name="inflateRadius">Additional non-negative margin in world units.</param>
        /// <returns><c>true</c> when <paramref name="worldPoint"/> lies inside or on the boundary; otherwise <c>false</c>.</returns>
        public bool ContainsPoint(Vector2 worldPoint, float inflateRadius = 0f)
        {
            float safeRadius = inflateRadius > 0f ? inflateRadius : 0f;
            float dx = worldPoint.x - Center.x;
            float dy = worldPoint.y - Center.y;

            float localX = (dx * Cos) + (dy * Sin);
            float localY = (-dx * Sin) + (dy * Cos);

            return Mathf.Abs(localX) <= HalfExtents.x + safeRadius + GeometryEpsilon
                && Mathf.Abs(localY) <= HalfExtents.y + safeRadius + GeometryEpsilon;
        }

        /// <summary>
        /// Performs an exact 2D slab intersection test between the closed segment
        /// <c>[worldA, worldB]</c> and this OBB inflated by <paramref name="inflateRadius"/> (strictly 0 B GC).
        /// </summary>
        /// <param name="worldA">Segment start point in world space.</param>
        /// <param name="worldB">Segment end point in world space.</param>
        /// <param name="inflateRadius">Additional non-negative margin in world units.</param>
        /// <returns><c>true</c> if the segment intersects or lies inside the inflated OBB; otherwise <c>false</c>.</returns>
        public bool IntersectsSegment(Vector2 worldA, Vector2 worldB, float inflateRadius = 0f)
        {
            float safeRadius = inflateRadius > 0f ? inflateRadius : 0f;
            float extentX = HalfExtents.x + safeRadius;
            float extentY = HalfExtents.y + safeRadius;

            float dax = worldA.x - Center.x;
            float day = worldA.y - Center.y;
            float ax = (dax * Cos) + (day * Sin);
            float ay = (-dax * Sin) + (day * Cos);

            float dbx = worldB.x - Center.x;
            float dby = worldB.y - Center.y;
            float bx = (dbx * Cos) + (dby * Sin);
            float by = (-dbx * Sin) + (dby * Cos);

            float dirX = bx - ax;
            float dirY = by - ay;

            float tMin = 0f;
            float tMax = 1f;

            if (!ClipAxisSlab(ax, dirX, extentX, ref tMin, ref tMax))
            {
                return false;
            }

            if (!ClipAxisSlab(ay, dirY, extentY, ref tMin, ref tMax))
            {
                return false;
            }

            return tMin <= tMax + GeometryEpsilon && tMax >= -GeometryEpsilon && tMin <= 1f + GeometryEpsilon;
        }

        /// <summary>
        /// Checks whether two obstacle descriptors have identical geometry (ignoring <see cref="IsBlocking"/>).
        /// </summary>
        /// <param name="other">Other obstacle descriptor.</param>
        /// <param name="positionEpsilon">Allowed center/extent delta in world units.</param>
        /// <param name="rotationRadiansEpsilon">Allowed rotation delta in radians.</param>
        /// <returns><c>true</c> if shape, pose, area mask, and radius-expansion flag match within tolerances.</returns>
        public bool HasEquivalentGeometry(
            in ObstacleBlocker2D other,
            float positionEpsilon = IslandTransform2D.DefaultPositionEpsilon,
            float rotationRadiansEpsilon = IslandTransform2D.DefaultRotationRadiansEpsilon)
        {
            if (AffectedAreaMask != other.AffectedAreaMask || ExpandByAgentRadius != other.ExpandByAgentRadius)
            {
                return false;
            }

            float safePosEps = positionEpsilon < 0f ? 0f : positionEpsilon;
            float safeRotEps = rotationRadiansEpsilon < 0f ? 0f : rotationRadiansEpsilon;

            if ((Center - other.Center).sqrMagnitude > safePosEps * safePosEps)
            {
                return false;
            }

            if (Mathf.Abs(HalfExtents.x - other.HalfExtents.x) > safePosEps
                || Mathf.Abs(HalfExtents.y - other.HalfExtents.y) > safePosEps)
            {
                return false;
            }

            return Mathf.Abs(Mathf.DeltaAngle(RotationRadians * Mathf.Rad2Deg, other.RotationRadians * Mathf.Rad2Deg))
                <= (safeRotEps * Mathf.Rad2Deg);
        }

        /// <inheritdoc />
        public bool Equals(ObstacleBlocker2D other)
        {
            return ObstacleId == other.ObstacleId
                && SourceId == other.SourceId
                && Center.Equals(other.Center)
                && HalfExtents.Equals(other.HalfExtents)
                && RotationRadians.Equals(other.RotationRadians)
                && IsBlocking == other.IsBlocking
                && AffectedAreaMask == other.AffectedAreaMask
                && ExpandByAgentRadius == other.ExpandByAgentRadius;
        }

        /// <inheritdoc />
        public override bool Equals(object obj)
        {
            return obj is ObstacleBlocker2D other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            return HashCode.Combine(
                ObstacleId,
                SourceId,
                Center,
                HalfExtents,
                RotationRadians,
                IsBlocking,
                AffectedAreaMask,
                ExpandByAgentRadius);
        }

        private static bool ClipAxisSlab(
            float origin,
            float direction,
            float halfExtent,
            ref float tMin,
            ref float tMax)
        {
            if (Mathf.Abs(direction) <= ParallelDirectionEpsilon)
            {
                return origin >= -halfExtent - GeometryEpsilon && origin <= halfExtent + GeometryEpsilon;
            }

            float invDirection = 1f / direction;
            float t1 = (-halfExtent - origin) * invDirection;
            float t2 = (halfExtent - origin) * invDirection;
            if (t1 > t2)
            {
                float temp = t1;
                t1 = t2;
                t2 = temp;
            }

            if (t1 > tMin)
            {
                tMin = t1;
            }

            if (t2 < tMax)
            {
                tMax = t2;
            }

            return tMin <= tMax + GeometryEpsilon;
        }

        private static Rect ComputeWorldBounds(Vector2 center, Vector2 halfExtents, float cos, float sin)
        {
            float absCos = Mathf.Abs(cos);
            float absSin = Mathf.Abs(sin);
            float boundHalfX = (halfExtents.x * absCos) + (halfExtents.y * absSin);
            float boundHalfY = (halfExtents.x * absSin) + (halfExtents.y * absCos);
            return Rect.MinMaxRect(
                center.x - boundHalfX,
                center.y - boundHalfY,
                center.x + boundHalfX,
                center.y + boundHalfY);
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
