// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Immutable 32-area traversal cost multiplier table for zero-GC runtime pathfinding.

using System;

namespace PlatformNavigation2D.Core.Profiles
{
    /// <summary>
    /// Immutable table of traversal cost multipliers indexed by navigation area (<c>0..31</c>)
    /// used during runtime A* edge evaluation (see ADR-005 section 3.1.2).
    /// </summary>
    public sealed class AreaCostTable
    {
        /// <summary>
        /// Number of supported navigation areas corresponding to the 32 bits of <c>AreaMask</c>.
        /// </summary>
        public const int AreaCount = 32;

        /// <summary>
        /// Minimum permitted positive area cost multiplier to preserve admissible heuristics.
        /// </summary>
        public const float MinAreaCostMultiplier = 0.01f;

        /// <summary>
        /// Default neutral area cost multiplier (<c>1.0</c>).
        /// </summary>
        public const float DefaultCostMultiplier = 1f;

        /// <summary>
        /// Shared singleton instance with <c>1.0</c> multiplier for all 32 navigation areas.
        /// </summary>
        public static readonly AreaCostTable Default = CreateDefault();

        private readonly float[] _multipliers;

        /// <summary>
        /// Initializes a new <see cref="AreaCostTable"/> from up to 32 area cost multipliers.
        /// Missing trailing entries default to <see cref="DefaultCostMultiplier"/>.
        /// </summary>
        /// <param name="multipliers">Cost multipliers for areas <c>0..N-1</c>; each must be finite and at least <see cref="MinAreaCostMultiplier"/>.</param>
        /// <exception cref="ArgumentOutOfRangeException">
        /// Thrown when more than <see cref="AreaCount"/> entries are supplied or any entry is non-finite
        /// or smaller than <see cref="MinAreaCostMultiplier"/>.
        /// </exception>
        public AreaCostTable(ReadOnlySpan<float> multipliers)
        {
            if (multipliers.Length > AreaCount)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(multipliers),
                    multipliers.Length,
                    "AreaCostTable supports at most 32 areas.");
            }

            _multipliers = new float[AreaCount];
            for (int i = 0; i < AreaCount; i++)
            {
                float value = i < multipliers.Length ? multipliers[i] : DefaultCostMultiplier;
                ValidateMultiplier(value, i);
                _multipliers[i] = value;
            }
        }

        private AreaCostTable(float[] prevalidatedMultipliers)
        {
            _multipliers = prevalidatedMultipliers;
        }

        /// <summary>
        /// Returns the traversal cost multiplier for <paramref name="areaId"/>.
        /// </summary>
        /// <param name="areaId">Navigation area index in <c>[0, 31]</c>.</param>
        /// <returns>Positive cost multiplier for the specified area, or <see cref="DefaultCostMultiplier"/> if out of range.</returns>
        public float GetCostMultiplier(byte areaId)
        {
            return areaId < AreaCount ? _multipliers[areaId] : DefaultCostMultiplier;
        }

        /// <summary>
        /// Computes the minimum cost multiplier among all areas enabled in <paramref name="areaMask"/>.
        /// </summary>
        /// <param name="areaMask">32-bit navigation area bitmask.</param>
        /// <returns>
        /// Minimum multiplier across enabled bits in <paramref name="areaMask"/>, or
        /// <see cref="DefaultCostMultiplier"/> if <paramref name="areaMask"/> is zero.
        /// </returns>
        /// <remarks>
        /// Used by A* to scale the Euclidean heuristic while keeping it strictly admissible (see ADR-005).
        /// </remarks>
        public float ComputeMinCostMultiplier(int areaMask)
        {
            if (areaMask == 0)
            {
                return DefaultCostMultiplier;
            }

            float minMultiplier = float.MaxValue;
            uint mask = unchecked((uint)areaMask);

            for (int areaId = 0; areaId < AreaCount; areaId++)
            {
                if ((mask & (1U << areaId)) == 0U)
                {
                    continue;
                }

                float multiplier = _multipliers[areaId];
                if (multiplier < minMultiplier)
                {
                    minMultiplier = multiplier;
                }
            }

            return minMultiplier < float.MaxValue ? minMultiplier : DefaultCostMultiplier;
        }

        /// <summary>
        /// Creates a new <see cref="AreaCostTable"/> with a single area's multiplier overridden.
        /// </summary>
        /// <param name="areaId">Navigation area index in <c>[0, 31]</c>.</param>
        /// <param name="costMultiplier">Finite positive multiplier (&gt;= <see cref="MinAreaCostMultiplier"/>).</param>
        /// <returns>A new immutable <see cref="AreaCostTable"/> containing the updated entry.</returns>
        /// <exception cref="ArgumentOutOfRangeException">
        /// Thrown when <paramref name="areaId"/> is outside <c>[0, 31]</c> or <paramref name="costMultiplier"/> is invalid.
        /// </exception>
        public AreaCostTable WithAreaCost(byte areaId, float costMultiplier)
        {
            if (areaId >= AreaCount)
            {
                throw new ArgumentOutOfRangeException(nameof(areaId), areaId, "Area id must be in [0, 31].");
            }

            ValidateMultiplier(costMultiplier, areaId);
            float[] copy = new float[AreaCount];
            Array.Copy(_multipliers, copy, AreaCount);
            copy[areaId] = costMultiplier;
            return new AreaCostTable(copy);
        }

        private static AreaCostTable CreateDefault()
        {
            float[] values = new float[AreaCount];
            for (int i = 0; i < AreaCount; i++)
            {
                values[i] = DefaultCostMultiplier;
            }

            return new AreaCostTable(values);
        }

        private static void ValidateMultiplier(float value, int areaId)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value < MinAreaCostMultiplier)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(value),
                    value,
                    "Area " + areaId + " cost multiplier must be finite and >= " + MinAreaCostMultiplier + ".");
            }
        }
    }
}
