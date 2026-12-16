// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Pure Unity-serializable container holding static baked spans, sources, and graph slots.

using System;
using System.Collections.Generic;
using UnityEngine;
using PlatformNavigation2D.Core.Geometry;

namespace PlatformNavigation2D.Core.Serialization
{
    /// <summary>
    /// Serializable pure-C# static bake payload stored inside <c>NavigationBakeAsset2D</c>
    /// with zero references to <c>UnityEngine.Object</c> (see ADR-004 section 3.2.1).
    /// </summary>
    [Serializable]
    public sealed class BakedSurfaceData
    {
        [SerializeField] private BakedSurfaceHeader _header;
        [SerializeField] private SerializedSurfaceSpan[] _spans;
        [SerializeField] private BakedSourceRecord[] _sources;
        [SerializeField] private BakedGraphVariantData[] _graphVariants;

        /// <summary>
        /// Bake metadata header including schema version, hashes, gravity, and counts.
        /// </summary>
        public BakedSurfaceHeader Header => _header;

        /// <summary>
        /// Read-only view of serialized surface spans.
        /// </summary>
        public IReadOnlyList<SerializedSurfaceSpan> Spans => _spans ?? Array.Empty<SerializedSurfaceSpan>();

        /// <summary>
        /// Read-only view of baked source summary records.
        /// </summary>
        public IReadOnlyList<BakedSourceRecord> Sources => _sources ?? Array.Empty<BakedSourceRecord>();

        /// <summary>
        /// Read-only view of reserved per-profile baked graph variants (populated in M2).
        /// </summary>
        public IReadOnlyList<BakedGraphVariantData> GraphVariants =>
            _graphVariants ?? Array.Empty<BakedGraphVariantData>();

        /// <summary>
        /// Number of serialized spans currently stored in this payload.
        /// </summary>
        public int SpanCount => _spans != null ? _spans.Length : 0;

        /// <summary>
        /// Initializes an empty <see cref="BakedSurfaceData"/> instance for Unity deserialization.
        /// </summary>
        public BakedSurfaceData()
        {
            _spans = Array.Empty<SerializedSurfaceSpan>();
            _sources = Array.Empty<BakedSourceRecord>();
            _graphVariants = Array.Empty<BakedGraphVariantData>();
        }

        /// <summary>
        /// Initializes a <see cref="BakedSurfaceData"/> container from explicit header and payload arrays.
        /// </summary>
        /// <param name="header">Precomputed header metadata.</param>
        /// <param name="spans">Serialized surface spans array.</param>
        /// <param name="sources">Serialized source metadata records array.</param>
        /// <param name="graphVariants">Optional serialized graph variants array.</param>
        public BakedSurfaceData(
            BakedSurfaceHeader header,
            SerializedSurfaceSpan[] spans,
            BakedSourceRecord[] sources,
            BakedGraphVariantData[] graphVariants = null)
        {
            _header = header;
            _spans = spans;
            _sources = sources;
            _graphVariants = graphVariants ?? Array.Empty<BakedGraphVariantData>();
        }

        /// <summary>
        /// Creates a fully populated, versioned, and content-hashed <see cref="BakedSurfaceData"/> payload.
        /// </summary>
        /// <param name="spans">Normalized spans in canonical order.</param>
        /// <param name="sources">Per-source diagnostic metadata records.</param>
        /// <param name="sourceInputHash">Precomputed input hash from <see cref="BakeHashCalculator"/>.</param>
        /// <param name="gravityDirection">World-space gravity direction (normalized; falls back to default if zero).</param>
        /// <param name="normalizationOptions">Normalization options used to generate <paramref name="spans"/>.</param>
        /// <param name="diagnosticCount">Number of diagnostics emitted during baking.</param>
        /// <param name="graphVariants">Optional per-profile baked graph variants.</param>
        /// <param name="isLocalSpace">Whether the baked spans and graph variants are stored in island-local space.</param>
        /// <returns>A validated <see cref="BakedSurfaceData"/> instance stamped with <see cref="BakeFormatVersion.Current"/>.</returns>
        public static BakedSurfaceData Create(
            ReadOnlySpan<DirectedSurfaceSpan> spans,
            ReadOnlySpan<BakedSourceRecord> sources,
            BakeHash128 sourceInputHash,
            Vector2 gravityDirection,
            in ContourNormalizationOptions normalizationOptions,
            int diagnosticCount = 0,
            ReadOnlySpan<BakedGraphVariantData> graphVariants = default,
            bool isLocalSpace = false)
        {
            SerializedSurfaceSpan[] serializedSpans = spans.Length > 0
                ? new SerializedSurfaceSpan[spans.Length]
                : Array.Empty<SerializedSurfaceSpan>();

            int maxContourIndex = -1;
            Rect worldBounds = Rect.zero;

            for (int i = 0; i < spans.Length; i++)
            {
                DirectedSurfaceSpan span = spans[i];
                serializedSpans[i] = SerializedSurfaceSpan.FromSpan(span);

                if (span.ContourIndex > maxContourIndex)
                {
                    maxContourIndex = span.ContourIndex;
                }

                worldBounds = i == 0 ? span.Bounds : Encapsulate(worldBounds, span.Bounds);
            }

            BakedSourceRecord[] sourceArray = sources.Length > 0
                ? sources.ToArray()
                : Array.Empty<BakedSourceRecord>();

            BakedGraphVariantData[] variantArray = graphVariants.Length > 0
                ? graphVariants.ToArray()
                : Array.Empty<BakedGraphVariantData>();

            Vector2 unitGravity = NormalizeGravityOrDefault(gravityDirection);
            SerializedNormalizationOptions serializedOptions =
                SerializedNormalizationOptions.FromOptions(normalizationOptions);
            int contourCount = maxContourIndex >= 0 ? maxContourIndex + 1 : 0;
            int safeDiagnosticCount = diagnosticCount < 0 ? 0 : diagnosticCount;

            BakeHash128 contentHash = BakeHashCalculator.ComputeContentHash(
                BakeFormatVersion.Current,
                unitGravity,
                serializedOptions,
                serializedSpans,
                variantArray,
                isLocalSpace);

            var header = new BakedSurfaceHeader(
                BakeFormatVersion.Current,
                sourceInputHash,
                contentHash,
                unitGravity,
                serializedOptions,
                sourceArray.Length,
                contourCount,
                serializedSpans.Length,
                safeDiagnosticCount,
                worldBounds,
                isLocalSpace);

            return new BakedSurfaceData(header, serializedSpans, sourceArray, variantArray);
        }

        /// <summary>
        /// Creates a <see cref="BakedSurfaceData"/> payload from list-backed spans and source records.
        /// </summary>
        /// <param name="spans">Normalized spans list (may be empty or <c>null</c>).</param>
        /// <param name="sources">Per-source diagnostic metadata list (may be empty or <c>null</c>).</param>
        /// <param name="sourceInputHash">Precomputed input hash from <see cref="BakeHashCalculator"/>.</param>
        /// <param name="gravityDirection">World-space gravity direction.</param>
        /// <param name="normalizationOptions">Normalization options used to generate <paramref name="spans"/>.</param>
        /// <param name="diagnosticCount">Number of diagnostics emitted during baking.</param>
        /// <param name="graphVariants">Optional per-profile baked graph variants.</param>
        /// <param name="isLocalSpace">Whether the baked spans and graph variants are stored in island-local space.</param>
        /// <returns>A validated <see cref="BakedSurfaceData"/> instance stamped with <see cref="BakeFormatVersion.Current"/>.</returns>
        public static BakedSurfaceData CreateFromLists(
            IReadOnlyList<DirectedSurfaceSpan> spans,
            IReadOnlyList<BakedSourceRecord> sources,
            BakeHash128 sourceInputHash,
            Vector2 gravityDirection,
            in ContourNormalizationOptions normalizationOptions,
            int diagnosticCount = 0,
            IReadOnlyList<BakedGraphVariantData> graphVariants = null,
            bool isLocalSpace = false)
        {
            DirectedSurfaceSpan[] spanArray = CopyListToArray(spans);
            BakedSourceRecord[] sourceArray = CopyListToArray(sources);
            BakedGraphVariantData[] variantArray = CopyListToArray(graphVariants);

            return Create(
                spanArray,
                sourceArray,
                sourceInputHash,
                gravityDirection,
                normalizationOptions,
                diagnosticCount,
                variantArray,
                isLocalSpace);
        }

        /// <summary>
        /// Returns a zero-allocation <see cref="ReadOnlySpan{T}"/> over the serialized spans array.
        /// </summary>
        /// <returns>Read-only span of serialized surface spans.</returns>
        public ReadOnlySpan<SerializedSurfaceSpan> GetSpansSpan()
        {
            return _spans != null ? _spans.AsSpan() : ReadOnlySpan<SerializedSurfaceSpan>.Empty;
        }

        /// <summary>
        /// Clears <paramref name="destination"/> and copies all baked spans into it without intermediate allocations.
        /// </summary>
        /// <param name="destination">Reusable target list cleared and populated with runtime spans.</param>
        /// <returns>Number of spans copied into <paramref name="destination"/>.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="destination"/> is <c>null</c>.</exception>
        public int CopySpansTo(List<DirectedSurfaceSpan> destination)
        {
            if (destination == null)
            {
                throw new ArgumentNullException(nameof(destination));
            }

            destination.Clear();
            if (_spans == null || _spans.Length == 0)
            {
                return 0;
            }

            if (destination.Capacity < _spans.Length)
            {
                destination.Capacity = _spans.Length;
            }

            for (int i = 0; i < _spans.Length; i++)
            {
                destination.Add(_spans[i].ToSpan());
            }

            return _spans.Length;
        }

        internal SerializedSurfaceSpan[] RawSpansArray => _spans;

        internal BakedSourceRecord[] RawSourcesArray => _sources;

        internal BakedGraphVariantData[] RawGraphVariantsArray => _graphVariants;

        private static Vector2 NormalizeGravityOrDefault(Vector2 gravityDirection)
        {
            if (float.IsNaN(gravityDirection.x) || float.IsInfinity(gravityDirection.x)
                || float.IsNaN(gravityDirection.y) || float.IsInfinity(gravityDirection.y))
            {
                return SurfaceOrientationMath.DefaultGravityDirection;
            }

            float lengthSquared = gravityDirection.sqrMagnitude;
            if (lengthSquared <= SurfaceOrientationMath.MinVectorLengthSquared)
            {
                return SurfaceOrientationMath.DefaultGravityDirection;
            }

            float inverseLength = 1f / Mathf.Sqrt(lengthSquared);
            float x = gravityDirection.x * inverseLength;
            float y = gravityDirection.y * inverseLength;
            return new Vector2(x == 0f ? 0f : x, y == 0f ? 0f : y);
        }

        private static Rect Encapsulate(Rect a, Rect b)
        {
            return Rect.MinMaxRect(
                Mathf.Min(a.xMin, b.xMin),
                Mathf.Min(a.yMin, b.yMin),
                Mathf.Max(a.xMax, b.xMax),
                Mathf.Max(a.yMax, b.yMax));
        }

        private static T[] CopyListToArray<T>(IReadOnlyList<T> source)
        {
            if (source == null || source.Count == 0)
            {
                return Array.Empty<T>();
            }

            T[] result = new T[source.Count];
            for (int i = 0; i < source.Count; i++)
            {
                result[i] = source[i];
            }

            return result;
        }
    }
}
