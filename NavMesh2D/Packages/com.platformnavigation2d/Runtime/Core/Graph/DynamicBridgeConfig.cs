// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Configuration thresholds controlling dynamic inter-island bridge generation.

using System;
using UnityEngine;

namespace PlatformNavigation2D.Core.Graph
{
    /// <summary>
    /// Immutable geometric tolerances for automatic inter-island bridge stitching in
    /// <see cref="DynamicNavigationWorld"/> (see ADR-007 section 3.2).
    /// </summary>
    public readonly struct DynamicBridgeConfig : IEquatable<DynamicBridgeConfig>
    {
        /// <summary>
        /// Default maximum horizontal docking gap between islands in world units (<c>0.55</c>).
        /// </summary>
        public const float DefaultMaxHorizontalGap = 0.55f;

        /// <summary>
        /// Default maximum vertical delta classified as <see cref="TraversalKind.Walk"/> (<c>0.12</c>).
        /// </summary>
        public const float DefaultWalkMaxVerticalDelta = 0.12f;

        /// <summary>
        /// Default maximum vertical drop height when auto-drop bridges are enabled (<c>3.0</c>).
        /// </summary>
        public const float DefaultMaxAutoDropHeight = 3.0f;

        /// <summary>
        /// Default distance threshold for reusing an existing destination <see cref="SurfaceNode"/> (<c>0.08</c>).
        /// </summary>
        public const float DefaultNodeReuseEpsilon = 0.08f;

        /// <summary>
        /// Recommended default configuration matching ADR-007 section 3.2.
        /// </summary>
        public static readonly DynamicBridgeConfig Default = new DynamicBridgeConfig(
            maxHorizontalGap: DefaultMaxHorizontalGap,
            walkMaxVerticalDelta: DefaultWalkMaxVerticalDelta,
            maxStepHeightOverride: 0f,
            allowAutoDropBridges: false,
            maxAutoDropHeight: DefaultMaxAutoDropHeight,
            nodeReuseEpsilon: DefaultNodeReuseEpsilon,
            broadphasePadding: DefaultMaxHorizontalGap + 0.5f);

        /// <summary>
        /// Maximum horizontal gap between docking island surfaces in world units (&gt;= 0).
        /// </summary>
        public float MaxHorizontalGap { get; }

        /// <summary>
        /// Maximum vertical difference classified as a flat <see cref="TraversalKind.Walk"/> bridge (&gt;= 0).
        /// </summary>
        public float WalkMaxVerticalDelta { get; }

        /// <summary>
        /// Optional step height override in world units (<c>&lt;= 0</c> uses <c>AgentProfile.MaxStepHeight</c>).
        /// </summary>
        public float MaxStepHeightOverride { get; }

        /// <summary>
        /// Enables one-way <see cref="TraversalKind.Drop"/> bridges from higher ledges to lower islands.
        /// </summary>
        public bool AllowAutoDropBridges { get; }

        /// <summary>
        /// Maximum downward drop height in world units when <see cref="AllowAutoDropBridges"/> is enabled.
        /// </summary>
        public float MaxAutoDropHeight { get; }

        /// <summary>
        /// Maximum Euclidean distance to snap onto an existing destination <see cref="SurfaceNode"/>
        /// instead of allocating a pooled transit anchor node.
        /// </summary>
        public float NodeReuseEpsilon { get; }

        /// <summary>
        /// Extra padding applied to island world bounds during broadphase neighbor pair detection.
        /// </summary>
        public float BroadphasePadding { get; }

        /// <summary>
        /// Initializes a validated <see cref="DynamicBridgeConfig"/>.
        /// </summary>
        /// <param name="maxHorizontalGap">Maximum horizontal docking gap in world units (&gt;= 0).</param>
        /// <param name="walkMaxVerticalDelta">Maximum vertical offset for Walk bridges (&gt;= 0).</param>
        /// <param name="maxStepHeightOverride">Step height override, or <c>&lt;= 0</c> to use profile value.</param>
        /// <param name="allowAutoDropBridges">Whether to synthesize one-way Drop bridges.</param>
        /// <param name="maxAutoDropHeight">Maximum drop height when <paramref name="allowAutoDropBridges"/> is enabled.</param>
        /// <param name="nodeReuseEpsilon">Threshold for reusing an existing node (&gt;= 0).</param>
        /// <param name="broadphasePadding">Broadphase bounds padding (&lt;= 0 computes <c>maxHorizontalGap + 0.5</c>).</param>
        public DynamicBridgeConfig(
            float maxHorizontalGap = DefaultMaxHorizontalGap,
            float walkMaxVerticalDelta = DefaultWalkMaxVerticalDelta,
            float maxStepHeightOverride = 0f,
            bool allowAutoDropBridges = false,
            float maxAutoDropHeight = DefaultMaxAutoDropHeight,
            float nodeReuseEpsilon = DefaultNodeReuseEpsilon,
            float broadphasePadding = -1f)
        {
            MaxHorizontalGap = SanitizeNonNegative(maxHorizontalGap);
            WalkMaxVerticalDelta = SanitizeNonNegative(walkMaxVerticalDelta);
            MaxStepHeightOverride = float.IsNaN(maxStepHeightOverride) || float.IsInfinity(maxStepHeightOverride)
                ? 0f
                : maxStepHeightOverride;
            AllowAutoDropBridges = allowAutoDropBridges;
            MaxAutoDropHeight = SanitizeNonNegative(maxAutoDropHeight);
            NodeReuseEpsilon = SanitizeNonNegative(nodeReuseEpsilon);
            BroadphasePadding = broadphasePadding > 0f && !float.IsInfinity(broadphasePadding)
                ? broadphasePadding
                : MaxHorizontalGap + 0.5f;
        }

        /// <summary>
        /// Resolves the effective step height limit against an <c>AgentProfile</c>'s <paramref name="profileMaxStepHeight"/>.
        /// </summary>
        /// <param name="profileMaxStepHeight">Agent profile's configured step height.</param>
        /// <returns>Effective non-negative maximum step height.</returns>
        public float ResolveMaxStepHeight(float profileMaxStepHeight)
        {
            if (MaxStepHeightOverride > 0f)
            {
                return MaxStepHeightOverride;
            }

            return SanitizeNonNegative(profileMaxStepHeight);
        }

        /// <inheritdoc />
        public bool Equals(DynamicBridgeConfig other)
        {
            return MaxHorizontalGap.Equals(other.MaxHorizontalGap)
                && WalkMaxVerticalDelta.Equals(other.WalkMaxVerticalDelta)
                && MaxStepHeightOverride.Equals(other.MaxStepHeightOverride)
                && AllowAutoDropBridges == other.AllowAutoDropBridges
                && MaxAutoDropHeight.Equals(other.MaxAutoDropHeight)
                && NodeReuseEpsilon.Equals(other.NodeReuseEpsilon)
                && BroadphasePadding.Equals(other.BroadphasePadding);
        }

        /// <inheritdoc />
        public override bool Equals(object obj)
        {
            return obj is DynamicBridgeConfig other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            return HashCode.Combine(
                MaxHorizontalGap,
                WalkMaxVerticalDelta,
                MaxStepHeightOverride,
                AllowAutoDropBridges,
                MaxAutoDropHeight,
                NodeReuseEpsilon,
                BroadphasePadding);
        }

        private static float SanitizeNonNegative(float value)
        {
            return float.IsNaN(value) || float.IsInfinity(value) || value < 0f ? 0f : value;
        }
    }
}
