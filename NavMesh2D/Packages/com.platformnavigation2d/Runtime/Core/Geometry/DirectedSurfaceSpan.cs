// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Represents an immutable, outward-oriented 2D surface segment in the geometry layer.

using System;
using UnityEngine;

namespace PlatformNavigation2D.Core.Geometry
{
    /// <summary>
    /// Immutable directed straight surface segment in target graph space (see ADR-002).
    /// </summary>
    /// <remarks>
    /// Under the ADR-001 winding convention (CCW outer contours, CW holes), solid geometry always lies
    /// to the left of <c>Start -&gt; End</c> and free space lies to the right, so
    /// <see cref="OutwardNormal"/> is always <c>(t.y, -t.x)</c> for unit tangent <c>t</c>.
    /// </remarks>
    public readonly struct DirectedSurfaceSpan : IEquatable<DirectedSurfaceSpan>
    {
        /// <summary>
        /// Sentinel identifier indicating an unassigned or invalid span.
        /// </summary>
        public const int InvalidId = -1;

        /// <summary>
        /// Minimum squared segment length accepted when constructing a span.
        /// </summary>
        public const float MinLengthSquared = 1e-12f;

        /// <summary>
        /// Deterministic dense span identifier (<c>0..N-1</c>) after canonical sorting,
        /// or <see cref="InvalidId"/> when unassigned.
        /// </summary>
        public int Id { get; }

        /// <summary>
        /// Source identifier mapping this span back to its originating collider or geometry provider.
        /// </summary>
        public int SourceId { get; }

        /// <summary>
        /// Deterministic index of the normalized contour owning this span (<c>0..C-1</c>).
        /// </summary>
        public int ContourIndex { get; }

        /// <summary>
        /// Sequential segment index along the owning contour (<c>0..K-1</c>).
        /// </summary>
        public int SegmentIndex { get; }

        /// <summary>
        /// Segment start point in target graph coordinates (world units for static graphs).
        /// </summary>
        public Vector2 Start { get; }

        /// <summary>
        /// Segment end point in target graph coordinates (world units for static graphs).
        /// </summary>
        public Vector2 End { get; }

        /// <summary>
        /// Unit outward normal pointing into free space: <c>(t.y, -t.x)</c>.
        /// </summary>
        public Vector2 OutwardNormal { get; }

        /// <summary>
        /// Euclidean segment length in target graph units.
        /// </summary>
        public float Length { get; }

        /// <summary>
        /// Tight 2D axis-aligned bounding box enclosing <see cref="Start"/> and <see cref="End"/>.
        /// </summary>
        public Rect Bounds { get; }

        /// <summary>
        /// Navigation area index in <c>[0, 31]</c> (default <c>0</c> = walkable).
        /// </summary>
        public byte AreaId { get; }

        /// <summary>
        /// Semantic and geometric modifier flags for this span.
        /// </summary>
        public SurfaceSpanFlags Flags { get; }

        /// <summary>
        /// Returns <c>true</c> if the span has a non-negative <see cref="Id"/> and positive <see cref="Length"/>.
        /// </summary>
        public bool IsValid => Id >= 0 && Length > 0f;

        /// <summary>
        /// Unit tangent vector pointing from <see cref="Start"/> to <see cref="End"/>.
        /// </summary>
        public Vector2 Tangent
        {
            get
            {
                if (Length <= 0f)
                {
                    return Vector2.zero;
                }

                float inverseLength = 1f / Length;
                return new Vector2((End.x - Start.x) * inverseLength, (End.y - Start.y) * inverseLength);
            }
        }

        /// <summary>
        /// Geometric midpoint halfway between <see cref="Start"/> and <see cref="End"/>.
        /// </summary>
        public Vector2 Midpoint => new Vector2((Start.x + End.x) * 0.5f, (Start.y + End.y) * 0.5f);

        /// <summary>
        /// Initializes a <see cref="DirectedSurfaceSpan"/> from precomputed geometric fields.
        /// </summary>
        /// <param name="id">Dense span identifier (<c>0..N-1</c>) or <see cref="InvalidId"/>.</param>
        /// <param name="sourceId">Originating source identifier.</param>
        /// <param name="contourIndex">Owning normalized contour index.</param>
        /// <param name="segmentIndex">Segment index along the contour.</param>
        /// <param name="start">Start point in target graph space.</param>
        /// <param name="end">End point in target graph space.</param>
        /// <param name="outwardNormal">Unit outward normal pointing into free space.</param>
        /// <param name="length">Euclidean length in target graph units.</param>
        /// <param name="bounds">Tight 2D AABB containing <paramref name="start"/> and <paramref name="end"/>.</param>
        /// <param name="areaId">Navigation area index in <c>[0, 31]</c>.</param>
        /// <param name="flags">Semantic and geometric modifier flags.</param>
        public DirectedSurfaceSpan(
            int id,
            int sourceId,
            int contourIndex,
            int segmentIndex,
            Vector2 start,
            Vector2 end,
            Vector2 outwardNormal,
            float length,
            Rect bounds,
            byte areaId,
            SurfaceSpanFlags flags)
        {
            Id = id;
            SourceId = sourceId;
            ContourIndex = contourIndex;
            SegmentIndex = segmentIndex;
            Start = start;
            End = end;
            OutwardNormal = outwardNormal;
            Length = length;
            Bounds = bounds;
            AreaId = areaId;
            Flags = flags;
        }

        /// <summary>
        /// Creates a <see cref="DirectedSurfaceSpan"/> and derives <see cref="Length"/>,
        /// <see cref="OutwardNormal"/>, and <see cref="Bounds"/> from the segment endpoints.
        /// </summary>
        /// <param name="id">Dense span identifier (<c>0..N-1</c>) or <see cref="InvalidId"/>.</param>
        /// <param name="sourceId">Originating source identifier.</param>
        /// <param name="contourIndex">Owning normalized contour index.</param>
        /// <param name="segmentIndex">Segment index along the contour.</param>
        /// <param name="start">Start point in target graph space.</param>
        /// <param name="end">End point in target graph space.</param>
        /// <param name="areaId">Navigation area index in <c>[0, 31]</c>.</param>
        /// <param name="flags">Semantic and geometric modifier flags.</param>
        /// <returns>A normalized <see cref="DirectedSurfaceSpan"/> satisfying ADR-002 geometric invariants.</returns>
        /// <exception cref="ArgumentException">
        /// Thrown when endpoints contain non-finite values or are too close together to define a valid normal.
        /// </exception>
        public static DirectedSurfaceSpan Create(
            int id,
            int sourceId,
            int contourIndex,
            int segmentIndex,
            Vector2 start,
            Vector2 end,
            byte areaId = 0,
            SurfaceSpanFlags flags = SurfaceSpanFlags.None)
        {
            if (!IsFinite(start) || !IsFinite(end))
            {
                throw new ArgumentException("Span endpoints must contain finite coordinates.");
            }

            Vector2 delta = end - start;
            float lengthSquared = delta.sqrMagnitude;
            if (lengthSquared <= MinLengthSquared)
            {
                throw new ArgumentException("Span endpoints must define a non-degenerate segment.");
            }

            float length = Mathf.Sqrt(lengthSquared);
            float inverseLength = 1f / length;
            Vector2 tangent = new Vector2(delta.x * inverseLength, delta.y * inverseLength);

            // Right-hand normal of tangent points into free space for CCW solids and CW holes (see ADR-001).
            float normalX = tangent.y == 0f ? 0f : tangent.y;
            float normalY = tangent.x == 0f ? 0f : -tangent.x;
            Vector2 outwardNormal = new Vector2(normalX, normalY);

            float minX = Mathf.Min(start.x, end.x);
            float minY = Mathf.Min(start.y, end.y);
            float maxX = Mathf.Max(start.x, end.x);
            float maxY = Mathf.Max(start.y, end.y);
            Rect bounds = Rect.MinMaxRect(minX, minY, maxX, maxY);

            return new DirectedSurfaceSpan(
                id,
                sourceId,
                contourIndex,
                segmentIndex,
                start,
                end,
                outwardNormal,
                length,
                bounds,
                areaId,
                flags);
        }

        /// <summary>
        /// Evaluates a point along the span at parametric coordinate <paramref name="t"/> clamped to <c>[0, 1]</c>.
        /// </summary>
        /// <param name="t">Parametric position along the segment (<c>0</c> = <see cref="Start"/>, <c>1</c> = <see cref="End"/>).</param>
        /// <returns>Point on the segment in target graph coordinates.</returns>
        public Vector2 EvaluatePoint(float t)
        {
            float clampedT = Mathf.Clamp01(t);
            return new Vector2(
                Start.x + ((End.x - Start.x) * clampedT),
                Start.y + ((End.y - Start.y) * clampedT));
        }

        /// <summary>
        /// Projects an arbitrary 2D point onto this span and returns its clamped parametric coordinate.
        /// </summary>
        /// <param name="point">Point in target graph coordinates.</param>
        /// <returns>Parametric coordinate <c>t</c> in the inclusive range <c>[0, 1]</c>.</returns>
        public float ProjectParameter(Vector2 point)
        {
            Vector2 delta = End - Start;
            float lengthSquared = delta.sqrMagnitude;
            if (lengthSquared <= MinLengthSquared)
            {
                return 0f;
            }

            float projection = Vector2.Dot(point - Start, delta) / lengthSquared;
            return Mathf.Clamp01(projection);
        }

        /// <summary>
        /// Computes the surface inclination angle of this span in degrees relative to gravity.
        /// </summary>
        /// <param name="gravityDirection">Non-zero gravity vector in world space.</param>
        /// <returns>Inclination angle in degrees in <c>[0, 180]</c> (see ADR-003).</returns>
        public float ComputeSurfaceAngleDegrees(Vector2 gravityDirection)
        {
            return SurfaceOrientationMath.ComputeSurfaceAngleDegrees(OutwardNormal, gravityDirection);
        }

        /// <summary>
        /// Returns a copy of this span with updated canonical indices.
        /// </summary>
        /// <param name="id">New dense span identifier.</param>
        /// <param name="contourIndex">New normalized contour index.</param>
        /// <param name="segmentIndex">New segment index within the contour.</param>
        /// <returns>A copy of this span with the specified indices.</returns>
        public DirectedSurfaceSpan WithIndices(int id, int contourIndex, int segmentIndex)
        {
            return new DirectedSurfaceSpan(
                id,
                SourceId,
                contourIndex,
                segmentIndex,
                Start,
                End,
                OutwardNormal,
                Length,
                Bounds,
                AreaId,
                Flags);
        }

        /// <inheritdoc />
        public bool Equals(DirectedSurfaceSpan other)
        {
            return Id == other.Id
                && SourceId == other.SourceId
                && ContourIndex == other.ContourIndex
                && SegmentIndex == other.SegmentIndex
                && Start.Equals(other.Start)
                && End.Equals(other.End)
                && OutwardNormal.Equals(other.OutwardNormal)
                && Length.Equals(other.Length)
                && Bounds.Equals(other.Bounds)
                && AreaId == other.AreaId
                && Flags == other.Flags;
        }

        /// <inheritdoc />
        public override bool Equals(object obj)
        {
            return obj is DirectedSurfaceSpan other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.Add(Id);
            hash.Add(SourceId);
            hash.Add(ContourIndex);
            hash.Add(SegmentIndex);
            hash.Add(Start);
            hash.Add(End);
            hash.Add(OutwardNormal);
            hash.Add(Length);
            hash.Add(Bounds);
            hash.Add(AreaId);
            hash.Add(Flags);
            return hash.ToHashCode();
        }

        /// <summary>
        /// Equality operator comparing all fields of two spans.
        /// </summary>
        public static bool operator ==(DirectedSurfaceSpan left, DirectedSurfaceSpan right)
        {
            return left.Equals(right);
        }

        /// <summary>
        /// Inequality operator comparing all fields of two spans.
        /// </summary>
        public static bool operator !=(DirectedSurfaceSpan left, DirectedSurfaceSpan right)
        {
            return !left.Equals(right);
        }

        private static bool IsFinite(Vector2 value)
        {
            return !float.IsNaN(value.x) && !float.IsInfinity(value.x)
                && !float.IsNaN(value.y) && !float.IsInfinity(value.y);
        }
    }
}
