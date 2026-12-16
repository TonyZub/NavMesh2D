// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Unity-serializable projection of ContourNormalizationOptions for static bake metadata.

using System;
using UnityEngine;
using PlatformNavigation2D.Core.Geometry;

namespace PlatformNavigation2D.Core.Serialization
{
    /// <summary>
    /// Unity-serializable counterpart of <see cref="ContourNormalizationOptions"/> stored in
    /// <see cref="BakedSurfaceHeader"/> (see ADR-004).
    /// </summary>
    [Serializable]
    public struct SerializedNormalizationOptions : IEquatable<SerializedNormalizationOptions>
    {
        [SerializeField] private float _vertexMergeEpsilon;
        [SerializeField] private float _minEdgeLength;
        [SerializeField] private float _minContourArea;
        [SerializeField] private float _maxCollinearDeviation;
        [SerializeField] private bool _detectSelfIntersections;

        /// <summary>
        /// Serialized vertex merge distance threshold in target graph units.
        /// </summary>
        public float VertexMergeEpsilon => _vertexMergeEpsilon;

        /// <summary>
        /// Serialized minimum emitted segment length in target graph units.
        /// </summary>
        public float MinEdgeLength => _minEdgeLength;

        /// <summary>
        /// Serialized minimum closed contour area in squared target graph units.
        /// </summary>
        public float MinContourArea => _minContourArea;

        /// <summary>
        /// Serialized maximum perpendicular deviation allowed during collinear simplification.
        /// </summary>
        public float MaxCollinearDeviation => _maxCollinearDeviation;

        /// <summary>
        /// Serialized self-intersection diagnostic flag.
        /// </summary>
        public bool DetectSelfIntersections => _detectSelfIntersections;

        /// <summary>
        /// Initializes a new <see cref="SerializedNormalizationOptions"/> value.
        /// </summary>
        /// <param name="vertexMergeEpsilon">Vertex merge tolerance in target graph units.</param>
        /// <param name="minEdgeLength">Minimum segment length in target graph units.</param>
        /// <param name="minContourArea">Minimum closed contour area.</param>
        /// <param name="maxCollinearDeviation">Maximum collinear simplification deviation.</param>
        /// <param name="detectSelfIntersections">Whether self-intersection checks were enabled.</param>
        public SerializedNormalizationOptions(
            float vertexMergeEpsilon,
            float minEdgeLength,
            float minContourArea,
            float maxCollinearDeviation,
            bool detectSelfIntersections)
        {
            _vertexMergeEpsilon = vertexMergeEpsilon;
            _minEdgeLength = minEdgeLength;
            _minContourArea = minContourArea;
            _maxCollinearDeviation = maxCollinearDeviation;
            _detectSelfIntersections = detectSelfIntersections;
        }

        /// <summary>
        /// Converts runtime <see cref="ContourNormalizationOptions"/> into a serializable value.
        /// </summary>
        /// <param name="options">Runtime normalization options.</param>
        /// <returns>Serializable options snapshot.</returns>
        public static SerializedNormalizationOptions FromOptions(in ContourNormalizationOptions options)
        {
            return new SerializedNormalizationOptions(
                options.VertexMergeEpsilon,
                options.MinEdgeLength,
                options.MinContourArea,
                options.MaxCollinearDeviation,
                options.DetectSelfIntersections);
        }

        /// <summary>
        /// Converts this serialized snapshot back to <see cref="ContourNormalizationOptions"/>.
        /// </summary>
        /// <returns>Validated <see cref="ContourNormalizationOptions"/> instance.</returns>
        public ContourNormalizationOptions ToOptions()
        {
            return new ContourNormalizationOptions(
                _vertexMergeEpsilon,
                _minEdgeLength,
                _minContourArea,
                _maxCollinearDeviation,
                _detectSelfIntersections);
        }

        /// <summary>
        /// Returns <c>true</c> if all stored numeric tolerances are finite and satisfy ADR-002 bounds.
        /// </summary>
        /// <returns><c>true</c> when tolerances are valid; otherwise <c>false</c>.</returns>
        public bool IsValid()
        {
            return IsFiniteNonNegative(_vertexMergeEpsilon)
                && IsFinitePositive(_minEdgeLength)
                && IsFiniteNonNegative(_minContourArea)
                && IsFiniteNonNegative(_maxCollinearDeviation);
        }

        /// <inheritdoc />
        public bool Equals(SerializedNormalizationOptions other)
        {
            return _vertexMergeEpsilon.Equals(other._vertexMergeEpsilon)
                && _minEdgeLength.Equals(other._minEdgeLength)
                && _minContourArea.Equals(other._minContourArea)
                && _maxCollinearDeviation.Equals(other._maxCollinearDeviation)
                && _detectSelfIntersections == other._detectSelfIntersections;
        }

        /// <inheritdoc />
        public override bool Equals(object obj)
        {
            return obj is SerializedNormalizationOptions other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            return HashCode.Combine(
                _vertexMergeEpsilon,
                _minEdgeLength,
                _minContourArea,
                _maxCollinearDeviation,
                _detectSelfIntersections);
        }

        private static bool IsFiniteNonNegative(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value) && value >= 0f;
        }

        private static bool IsFinitePositive(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value) && value > 0f;
        }
    }
}
