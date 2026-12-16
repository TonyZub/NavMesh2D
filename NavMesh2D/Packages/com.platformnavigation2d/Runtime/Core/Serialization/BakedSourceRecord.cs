// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Stores serializable source diagnostic metadata inside a static navigation bake.

using System;
using UnityEngine;

namespace PlatformNavigation2D.Core.Serialization
{
    /// <summary>
    /// Serializable per-source summary stored in <see cref="BakedSurfaceData"/> for editor inspection
    /// and diagnostics without referencing <c>UnityEngine.Object</c> (see ADR-004).
    /// </summary>
    [Serializable]
    public struct BakedSourceRecord : IEquatable<BakedSourceRecord>
    {
        [SerializeField] private int _sourceId;
        [SerializeField] private string _sourceName;
        [SerializeField] private BakedSourceKind _kind;
        [SerializeField] private byte _areaId;
        [SerializeField] private int _spanCount;
        [SerializeField] private Rect _worldBounds;

        /// <summary>
        /// Source identifier captured at bake time (e.g. <c>Collider2D.GetInstanceID()</c>).
        /// </summary>
        public int SourceId => _sourceId;

        /// <summary>
        /// Human-readable source name (e.g. GameObject name) for inspector diagnostics.
        /// </summary>
        public string SourceName => _sourceName ?? string.Empty;

        /// <summary>
        /// Geometric source kind.
        /// </summary>
        public BakedSourceKind Kind => _kind;

        /// <summary>
        /// Navigation area index assigned to this source (<c>0..31</c>).
        /// </summary>
        public byte AreaId => _areaId;

        /// <summary>
        /// Number of emitted spans originating from this source.
        /// </summary>
        public int SpanCount => _spanCount;

        /// <summary>
        /// Tight 2D world-space AABB enclosing all spans emitted by this source.
        /// </summary>
        public Rect WorldBounds => _worldBounds;

        /// <summary>
        /// Initializes a new <see cref="BakedSourceRecord"/>.
        /// </summary>
        /// <param name="sourceId">Originating source identifier.</param>
        /// <param name="sourceName">Human-readable name for editor diagnostics.</param>
        /// <param name="kind">Geometric source kind.</param>
        /// <param name="areaId">Navigation area index in <c>[0, 31]</c>.</param>
        /// <param name="spanCount">Number of spans emitted by this source.</param>
        /// <param name="worldBounds">World-space AABB enclosing this source's spans.</param>
        public BakedSourceRecord(
            int sourceId,
            string sourceName,
            BakedSourceKind kind,
            byte areaId,
            int spanCount,
            Rect worldBounds)
        {
            _sourceId = sourceId;
            _sourceName = sourceName ?? string.Empty;
            _kind = kind;
            _areaId = areaId;
            _spanCount = spanCount;
            _worldBounds = worldBounds;
        }

        /// <inheritdoc />
        public bool Equals(BakedSourceRecord other)
        {
            return _sourceId == other._sourceId
                && string.Equals(SourceName, other.SourceName, StringComparison.Ordinal)
                && _kind == other._kind
                && _areaId == other._areaId
                && _spanCount == other._spanCount
                && _worldBounds.Equals(other._worldBounds);
        }

        /// <inheritdoc />
        public override bool Equals(object obj)
        {
            return obj is BakedSourceRecord other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            return HashCode.Combine(_sourceId, SourceName, _kind, _areaId, _spanCount, _worldBounds);
        }
    }
}
