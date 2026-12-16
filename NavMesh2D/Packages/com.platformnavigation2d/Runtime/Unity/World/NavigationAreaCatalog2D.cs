// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: ScriptableObject catalog defining names and base traversal costs for 32 navigation areas.

using System;
using UnityEngine;
using PlatformNavigation2D.Core.Profiles;

namespace PlatformNavigation2D.Unity.World
{
    /// <summary>
    /// Unity <see cref="ScriptableObject"/> storing display names and default traversal cost multipliers
    /// for the 32 navigation areas (<c>0..31</c>) used by <see cref="NavigationAgentType2D"/> and
    /// <see cref="NavigationWorld2D"/> (see ADR-005 section 3.5).
    /// </summary>
    [CreateAssetMenu(
        fileName = "NavigationAreaCatalog2D",
        menuName = "Platform Navigation 2D/Navigation Area Catalog 2D")]
    public sealed class NavigationAreaCatalog2D : ScriptableObject
    {
        /// <summary>
        /// Total number of supported navigation areas (<c>32</c>).
        /// </summary>
        public const int AreaCount = AreaCostTable.AreaCount;

        /// <summary>
        /// Default display name for area index <c>0</c>.
        /// </summary>
        public const string DefaultWalkableAreaName = "Walkable";

        [SerializeField] private NavigationAreaEntry[] _areas = CreateDefaultEntries();

        private AreaCostTable _cachedCostTable;
        private int _revision;

        /// <summary>
        /// Monotonic runtime revision incremented whenever area entries are modified or validated.
        /// </summary>
        public int Revision => _revision;

        private void Reset()
        {
            _areas = CreateDefaultEntries();
            InvalidateCache();
        }

        private void OnEnable()
        {
            EnsureInitializedAndSanitized();
        }

        private void OnValidate()
        {
            EnsureInitializedAndSanitized();
            InvalidateCache();
        }

        /// <summary>
        /// Returns the configured display name for <paramref name="areaId"/>.
        /// </summary>
        /// <param name="areaId">Navigation area index in <c>[0, 31]</c>.</param>
        /// <returns>Area name string, or <see cref="string.Empty"/> when unset or out of range.</returns>
        public string GetAreaName(byte areaId)
        {
            EnsureInitializedAndSanitized();
            if (areaId >= AreaCount)
            {
                return string.Empty;
            }

            return _areas[areaId].Name;
        }

        /// <summary>
        /// Returns the base traversal cost multiplier for <paramref name="areaId"/>.
        /// </summary>
        /// <param name="areaId">Navigation area index in <c>[0, 31]</c>.</param>
        /// <returns>
        /// Positive cost multiplier (&gt;= <see cref="AreaCostTable.MinAreaCostMultiplier"/>),
        /// or <see cref="AreaCostTable.DefaultCostMultiplier"/> if out of range.
        /// </returns>
        public float GetAreaCostMultiplier(byte areaId)
        {
            EnsureInitializedAndSanitized();
            if (areaId >= AreaCount)
            {
                return AreaCostTable.DefaultCostMultiplier;
            }

            return _areas[areaId].CostMultiplier;
        }

        /// <summary>
        /// Looks up the first navigation area index matching <paramref name="areaName"/> (case-insensitive).
        /// </summary>
        /// <param name="areaName">Area display name to search for.</param>
        /// <param name="areaId">Matched area index in <c>[0, 31]</c>, or <c>0</c> if not found.</param>
        /// <returns><c>true</c> if a matching area entry was found; otherwise <c>false</c>.</returns>
        public bool TryFindAreaId(string areaName, out byte areaId)
        {
            EnsureInitializedAndSanitized();
            if (string.IsNullOrEmpty(areaName))
            {
                areaId = 0;
                return false;
            }

            for (int i = 0; i < AreaCount; i++)
            {
                if (string.Equals(_areas[i].Name, areaName, StringComparison.OrdinalIgnoreCase))
                {
                    areaId = (byte)i;
                    return true;
                }
            }

            areaId = 0;
            return false;
        }

        /// <summary>
        /// Updates the display name and base cost multiplier for <paramref name="areaId"/>.
        /// </summary>
        /// <param name="areaId">Navigation area index in <c>[0, 31]</c>.</param>
        /// <param name="areaName">Display name for editor UI and lookup.</param>
        /// <param name="costMultiplier">Positive cost multiplier (clamped to valid minimum).</param>
        /// <exception cref="ArgumentOutOfRangeException">
        /// Thrown when <paramref name="areaId"/> is outside <c>[0, 31]</c>.
        /// </exception>
        public void SetArea(byte areaId, string areaName, float costMultiplier)
        {
            if (areaId >= AreaCount)
            {
                throw new ArgumentOutOfRangeException(nameof(areaId), areaId, "Area id must be in [0, 31].");
            }

            EnsureInitializedAndSanitized();
            float sanitizedCost = SanitizeCostMultiplier(costMultiplier);
            string sanitizedName = areaName ?? string.Empty;
            if (areaId == 0 && sanitizedName.Length == 0)
            {
                sanitizedName = DefaultWalkableAreaName;
            }

            _areas[areaId] = new NavigationAreaEntry(sanitizedName, sanitizedCost);
            InvalidateCache();
        }

        /// <summary>
        /// Converts this catalog into a cached immutable <see cref="AreaCostTable"/> without steady-state allocations.
        /// </summary>
        /// <returns>Cached <see cref="AreaCostTable"/> reflecting the catalog's 32 base multipliers.</returns>
        public AreaCostTable ToAreaCostTable()
        {
            if (_cachedCostTable != null)
            {
                return _cachedCostTable;
            }

            EnsureInitializedAndSanitized();
            Span<float> costs = stackalloc float[AreaCount];
            for (int i = 0; i < AreaCount; i++)
            {
                costs[i] = _areas[i].CostMultiplier;
            }

            _cachedCostTable = new AreaCostTable(costs);
            return _cachedCostTable;
        }

        private void EnsureInitializedAndSanitized()
        {
            if (_areas == null || _areas.Length != AreaCount)
            {
                NavigationAreaEntry[] resized = CreateDefaultEntries();
                if (_areas != null)
                {
                    int copyCount = Math.Min(_areas.Length, AreaCount);
                    Array.Copy(_areas, resized, copyCount);
                }

                _areas = resized;
            }

            for (int i = 0; i < AreaCount; i++)
            {
                string name = _areas[i].Name;
                if (i == 0 && string.IsNullOrEmpty(name))
                {
                    name = DefaultWalkableAreaName;
                }

                float cost = SanitizeCostMultiplier(_areas[i].CostMultiplier);
                _areas[i] = new NavigationAreaEntry(name, cost);
            }
        }

        private void InvalidateCache()
        {
            _cachedCostTable = null;
            _revision++;
        }

        private static NavigationAreaEntry[] CreateDefaultEntries()
        {
            NavigationAreaEntry[] entries = new NavigationAreaEntry[AreaCount];
            entries[0] = new NavigationAreaEntry(DefaultWalkableAreaName, AreaCostTable.DefaultCostMultiplier);
            for (int i = 1; i < AreaCount; i++)
            {
                entries[i] = new NavigationAreaEntry(string.Empty, AreaCostTable.DefaultCostMultiplier);
            }

            return entries;
        }

        private static float SanitizeCostMultiplier(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return AreaCostTable.DefaultCostMultiplier;
            }

            return value < AreaCostTable.MinAreaCostMultiplier
                ? AreaCostTable.MinAreaCostMultiplier
                : value;
        }

        /// <summary>
        /// Serializable catalog entry pairing a navigation area name with its default traversal cost multiplier.
        /// </summary>
        [Serializable]
        public struct NavigationAreaEntry
        {
            [SerializeField] private string _name;
            [SerializeField] private float _costMultiplier;

            /// <summary>
            /// Human-readable navigation area name.
            /// </summary>
            public string Name => _name ?? string.Empty;

            /// <summary>
            /// Positive traversal cost multiplier for this area.
            /// </summary>
            public float CostMultiplier => _costMultiplier;

            /// <summary>
            /// Initializes a new <see cref="NavigationAreaEntry"/>.
            /// </summary>
            /// <param name="name">Display name of the area.</param>
            /// <param name="costMultiplier">Positive cost multiplier.</param>
            public NavigationAreaEntry(string name, float costMultiplier)
            {
                _name = name ?? string.Empty;
                _costMultiplier = costMultiplier;
            }
        }
    }
}
