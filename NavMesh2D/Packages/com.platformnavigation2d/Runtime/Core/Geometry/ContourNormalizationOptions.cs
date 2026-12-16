// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Configures tolerances and validation flags for deterministic 2D contour normalization.

using System;

namespace PlatformNavigation2D.Core.Geometry
{
    /// <summary>
    /// Immutable tolerance and validation configuration for <see cref="ContourNormalizer"/> (see ADR-002).
    /// </summary>
    public readonly struct ContourNormalizationOptions : IEquatable<ContourNormalizationOptions>
    {
        /// <summary>
        /// Default distance threshold in target graph units for collapsing consecutive close vertices.
        /// </summary>
        public const float DefaultVertexMergeEpsilon = 1e-4f;

        /// <summary>
        /// Default minimum valid segment length in target graph units.
        /// </summary>
        public const float DefaultMinEdgeLength = 1e-3f;

        /// <summary>
        /// Default minimum absolute enclosed area in squared target graph units for closed contours.
        /// </summary>
        public const float DefaultMinContourArea = 1e-6f;

        /// <summary>
        /// Default maximum perpendicular deviation in target graph units allowed when merging collinear edges.
        /// </summary>
        public const float DefaultMaxCollinearDeviation = 5e-3f;

        /// <summary>
        /// Default normalization options matching ADR-002 baseline tolerances.
        /// </summary>
        public static readonly ContourNormalizationOptions Default = new ContourNormalizationOptions(
            DefaultVertexMergeEpsilon,
            DefaultMinEdgeLength,
            DefaultMinContourArea,
            DefaultMaxCollinearDeviation,
            detectSelfIntersections: true);

        /// <summary>
        /// Maximum Euclidean distance in target graph units at which consecutive vertices are merged.
        /// </summary>
        public float VertexMergeEpsilon { get; }

        /// <summary>
        /// Minimum Euclidean length in target graph units required for an emitted surface span.
        /// </summary>
        public float MinEdgeLength { get; }

        /// <summary>
        /// Minimum absolute area in squared target graph units required for a non-degenerate closed contour.
        /// </summary>
        public float MinContourArea { get; }

        /// <summary>
        /// Maximum perpendicular deviation in target graph units permitted when simplifying collinear segments.
        /// Set to <c>0</c> to disable collinear merging.
        /// </summary>
        public float MaxCollinearDeviation { get; }

        /// <summary>
        /// When <c>true</c>, non-adjacent contour edges are checked for self-intersections and reported via diagnostics.
        /// </summary>
        public bool DetectSelfIntersections { get; }

        /// <summary>
        /// Initializes a new <see cref="ContourNormalizationOptions"/> instance.
        /// </summary>
        /// <param name="vertexMergeEpsilon">Non-negative vertex merge distance in target graph units.</param>
        /// <param name="minEdgeLength">Strictly positive minimum span length in target graph units.</param>
        /// <param name="minContourArea">Non-negative minimum absolute area for closed contours.</param>
        /// <param name="maxCollinearDeviation">Non-negative maximum deviation for collinear merging.</param>
        /// <param name="detectSelfIntersections">Whether to emit diagnostics for self-intersecting contours.</param>
        /// <exception cref="ArgumentOutOfRangeException">
        /// Thrown when any numeric tolerance is non-finite, negative, or <paramref name="minEdgeLength"/> is not positive.
        /// </exception>
        public ContourNormalizationOptions(
            float vertexMergeEpsilon = DefaultVertexMergeEpsilon,
            float minEdgeLength = DefaultMinEdgeLength,
            float minContourArea = DefaultMinContourArea,
            float maxCollinearDeviation = DefaultMaxCollinearDeviation,
            bool detectSelfIntersections = true)
        {
            ValidateNonNegative(vertexMergeEpsilon, nameof(vertexMergeEpsilon));
            ValidateStrictlyPositive(minEdgeLength, nameof(minEdgeLength));
            ValidateNonNegative(minContourArea, nameof(minContourArea));
            ValidateNonNegative(maxCollinearDeviation, nameof(maxCollinearDeviation));

            VertexMergeEpsilon = vertexMergeEpsilon;
            MinEdgeLength = minEdgeLength;
            MinContourArea = minContourArea;
            MaxCollinearDeviation = maxCollinearDeviation;
            DetectSelfIntersections = detectSelfIntersections;
        }

        /// <inheritdoc />
        public bool Equals(ContourNormalizationOptions other)
        {
            return VertexMergeEpsilon.Equals(other.VertexMergeEpsilon)
                && MinEdgeLength.Equals(other.MinEdgeLength)
                && MinContourArea.Equals(other.MinContourArea)
                && MaxCollinearDeviation.Equals(other.MaxCollinearDeviation)
                && DetectSelfIntersections == other.DetectSelfIntersections;
        }

        /// <inheritdoc />
        public override bool Equals(object obj)
        {
            return obj is ContourNormalizationOptions other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            return HashCode.Combine(
                VertexMergeEpsilon,
                MinEdgeLength,
                MinContourArea,
                MaxCollinearDeviation,
                DetectSelfIntersections);
        }

        private static void ValidateNonNegative(float value, string paramName)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value < 0f)
            {
                throw new ArgumentOutOfRangeException(paramName, value, "Value must be finite and non-negative.");
            }
        }

        private static void ValidateStrictlyPositive(float value, string paramName)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value <= 0f)
            {
                throw new ArgumentOutOfRangeException(paramName, value, "Value must be finite and strictly positive.");
            }
        }
    }
}
