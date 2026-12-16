// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Stores version, hashes, settings, and summary statistics for a static navigation bake.

using System;
using UnityEngine;

namespace PlatformNavigation2D.Core.Serialization
{
    /// <summary>
    /// Serializable header stored inside <see cref="BakedSurfaceData"/> (see ADR-004 section 3.2.1).
    /// </summary>
    [Serializable]
    public struct BakedSurfaceHeader : IEquatable<BakedSurfaceHeader>
    {
        [SerializeField] private int _formatVersion;
        [SerializeField] private BakeHash128 _sourceInputHash;
        [SerializeField] private BakeHash128 _contentHash;
        [SerializeField] private Vector2 _gravityDirection;
        [SerializeField] private SerializedNormalizationOptions _normalizationOptions;
        [SerializeField] private int _sourceCount;
        [SerializeField] private int _contourCount;
        [SerializeField] private int _spanCount;
        [SerializeField] private int _diagnosticCount;
        [SerializeField] private Rect _worldBounds;
        [SerializeField] private bool _isLocalSpace;

        /// <summary>
        /// Schema format version written when this bake was generated (<see cref="BakeFormatVersion.Current"/>).
        /// </summary>
        public int FormatVersion => _formatVersion;

        /// <summary>
        /// Deterministic hash of all filtered input sources, settings, and gravity used to detect stale bakes.
        /// </summary>
        public BakeHash128 SourceInputHash => _sourceInputHash;

        /// <summary>
        /// Deterministic hash of the serialized spans, settings, gravity, and graph variants for integrity validation.
        /// </summary>
        public BakeHash128 ContentHash => _contentHash;

        /// <summary>
        /// Unit global gravity direction in world space used when generating this bake.
        /// </summary>
        public Vector2 GravityDirection => _gravityDirection;

        /// <summary>
        /// Snapshot of <see cref="Geometry.ContourNormalizationOptions"/> used during baking.
        /// </summary>
        public SerializedNormalizationOptions NormalizationOptions => _normalizationOptions;

        /// <summary>
        /// Number of recorded geometry sources included in the bake.
        /// </summary>
        public int SourceCount => _sourceCount;

        /// <summary>
        /// Number of distinct normalized contours present in the baked spans.
        /// </summary>
        public int ContourCount => _contourCount;

        /// <summary>
        /// Number of baked <see cref="SerializedSurfaceSpan"/> records.
        /// </summary>
        public int SpanCount => _spanCount;

        /// <summary>
        /// Number of diagnostics reported during the bake pass.
        /// </summary>
        public int DiagnosticCount => _diagnosticCount;

        /// <summary>
        /// Tight 2D AABB enclosing all baked spans in target graph space (or <see cref="Rect.zero"/> if empty).
        /// </summary>
        public Rect WorldBounds => _worldBounds;

        /// <summary>
        /// Indicates whether the baked spans and graph variants are stored in island-local space
        /// (<c>SurfaceMobility.DynamicIsland</c>) rather than static world space (see ADR-007 section 3.1.1).
        /// Defaults to <c>false</c> for backwards compatibility with M1-M3 static bake assets.
        /// </summary>
        public bool IsLocalSpace => _isLocalSpace;

        /// <summary>
        /// Initializes a new <see cref="BakedSurfaceHeader"/>.
        /// </summary>
        /// <param name="formatVersion">Bake schema version.</param>
        /// <param name="sourceInputHash">Deterministic hash of input sources and bake settings.</param>
        /// <param name="contentHash">Deterministic hash of the baked payload.</param>
        /// <param name="gravityDirection">Unit world-space gravity direction.</param>
        /// <param name="normalizationOptions">Serialized normalization options.</param>
        /// <param name="sourceCount">Number of source records.</param>
        /// <param name="contourCount">Number of normalized contours.</param>
        /// <param name="spanCount">Number of baked spans.</param>
        /// <param name="diagnosticCount">Number of bake-time diagnostics.</param>
        /// <param name="worldBounds">Tight bounds of baked spans in target graph space.</param>
        /// <param name="isLocalSpace">Whether the baked payload is stored in island-local space (<c>false</c> for static world).</param>
        public BakedSurfaceHeader(
            int formatVersion,
            BakeHash128 sourceInputHash,
            BakeHash128 contentHash,
            Vector2 gravityDirection,
            SerializedNormalizationOptions normalizationOptions,
            int sourceCount,
            int contourCount,
            int spanCount,
            int diagnosticCount,
            Rect worldBounds,
            bool isLocalSpace = false)
        {
            _formatVersion = formatVersion;
            _sourceInputHash = sourceInputHash;
            _contentHash = contentHash;
            _gravityDirection = gravityDirection;
            _normalizationOptions = normalizationOptions;
            _sourceCount = sourceCount;
            _contourCount = contourCount;
            _spanCount = spanCount;
            _diagnosticCount = diagnosticCount;
            _worldBounds = worldBounds;
            _isLocalSpace = isLocalSpace;
        }

        /// <inheritdoc />
        public bool Equals(BakedSurfaceHeader other)
        {
            return _formatVersion == other._formatVersion
                && _sourceInputHash.Equals(other._sourceInputHash)
                && _contentHash.Equals(other._contentHash)
                && _gravityDirection.Equals(other._gravityDirection)
                && _normalizationOptions.Equals(other._normalizationOptions)
                && _sourceCount == other._sourceCount
                && _contourCount == other._contourCount
                && _spanCount == other._spanCount
                && _diagnosticCount == other._diagnosticCount
                && _worldBounds.Equals(other._worldBounds)
                && _isLocalSpace == other._isLocalSpace;
        }

        /// <inheritdoc />
        public override bool Equals(object obj)
        {
            return obj is BakedSurfaceHeader other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.Add(_formatVersion);
            hash.Add(_sourceInputHash);
            hash.Add(_contentHash);
            hash.Add(_gravityDirection);
            hash.Add(_normalizationOptions);
            hash.Add(_sourceCount);
            hash.Add(_contourCount);
            hash.Add(_spanCount);
            hash.Add(_diagnosticCount);
            hash.Add(_worldBounds);
            hash.Add(_isLocalSpace);
            return hash.ToHashCode();
        }
    }
}
