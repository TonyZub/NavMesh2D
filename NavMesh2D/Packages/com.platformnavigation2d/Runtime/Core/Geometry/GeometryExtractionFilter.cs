// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Configures layer, trigger, and enabled filtering for 2D geometry extraction.

using System;

namespace PlatformNavigation2D.Core.Geometry
{
    /// <summary>
    /// Pure source inclusion filter evaluated by <see cref="GeometryExtractor2D"/> (see ADR-001).
    /// </summary>
    public readonly struct GeometryExtractionFilter : IEquatable<GeometryExtractionFilter>
    {
        /// <summary>
        /// Bitmask matching all 32 Unity layers (<c>~0</c>).
        /// </summary>
        public const int AllLayersMask = ~0;

        /// <summary>
        /// Default extraction filter: all layers enabled, triggers excluded, disabled sources excluded.
        /// </summary>
        public static readonly GeometryExtractionFilter Default = new GeometryExtractionFilter(
            AllLayersMask,
            includeTriggers: false,
            includeDisabled: false);

        /// <summary>
        /// 32-bit layer inclusion bitmask (corresponds to <c>LayerMask.value</c> in Unity).
        /// </summary>
        public int LayerMaskBits { get; }

        /// <summary>
        /// When <c>true</c>, sources marked as triggers are included; default is <c>false</c>.
        /// </summary>
        public bool IncludeTriggers { get; }

        /// <summary>
        /// When <c>true</c>, disabled or inactive sources are included; default is <c>false</c>.
        /// </summary>
        public bool IncludeDisabled { get; }

        /// <summary>
        /// Initializes a new <see cref="GeometryExtractionFilter"/>.
        /// </summary>
        /// <param name="layerMaskBits">32-bit layer bitmask.</param>
        /// <param name="includeTriggers">Whether trigger colliders should be extracted.</param>
        /// <param name="includeDisabled">Whether disabled colliders should be extracted.</param>
        public GeometryExtractionFilter(
            int layerMaskBits = AllLayersMask,
            bool includeTriggers = false,
            bool includeDisabled = false)
        {
            LayerMaskBits = layerMaskBits;
            IncludeTriggers = includeTriggers;
            IncludeDisabled = includeDisabled;
        }

        /// <summary>
        /// Evaluates whether a geometry source passes this filter.
        /// </summary>
        /// <param name="isEnabled">Whether the source is active and enabled.</param>
        /// <param name="isTrigger">Whether the source is a trigger.</param>
        /// <param name="layer">Unity layer index in <c>[0, 31]</c>.</param>
        /// <returns><c>true</c> if the source should be extracted; otherwise <c>false</c>.</returns>
        public bool ShouldInclude(bool isEnabled, bool isTrigger, int layer)
        {
            if (!IncludeDisabled && !isEnabled)
            {
                return false;
            }

            if (!IncludeTriggers && isTrigger)
            {
                return false;
            }

            if (layer < 0 || layer > 31)
            {
                return false;
            }

            return ((1 << layer) & LayerMaskBits) != 0;
        }

        /// <inheritdoc />
        public bool Equals(GeometryExtractionFilter other)
        {
            return LayerMaskBits == other.LayerMaskBits
                && IncludeTriggers == other.IncludeTriggers
                && IncludeDisabled == other.IncludeDisabled;
        }

        /// <inheritdoc />
        public override bool Equals(object obj)
        {
            return obj is GeometryExtractionFilter other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            return HashCode.Combine(LayerMaskBits, IncludeTriggers, IncludeDisabled);
        }
    }
}
