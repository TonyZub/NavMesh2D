// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Scene component overriding navigation area ID or excluding colliders during geometry extraction.

using UnityEngine;
using PlatformNavigation2D.Core.Profiles;

namespace PlatformNavigation2D.Unity.Components
{
    /// <summary>
    /// Scene component modifying how attached or child <see cref="Collider2D"/> components are
    /// classified during <see cref="NavigationSurface2D"/> geometry extraction (see ADR-006 section 3.3.1).
    /// </summary>
    /// <remarks>
    /// Static metadata component with no per-frame <c>Update</c> loop. Changing any property updates
    /// the extracted source inputs and automatically triggers <see cref="NavigationSurface2D.IsBakeStale"/>.
    /// </remarks>
    [DisallowMultipleComponent]
    [AddComponentMenu("Platform Navigation 2D/Navigation Modifier 2D")]
    public sealed class NavigationModifier2D : MonoBehaviour
    {
        /// <summary>
        /// Maximum valid navigation area index (<c>31</c>).
        /// </summary>
        public const int MaxAreaId = AreaCostTable.AreaCount - 1;

        [Header("Area & Inclusion Override")]
        [Tooltip("Navigation area index (0..31) applied to affected colliders when Override Area is enabled.")]
        [Range(0, MaxAreaId)]
        [SerializeField] private int _areaId = 0;

        [Tooltip("When enabled, overrides the parent NavigationSurface2D AreaId for affected colliders.")]
        [SerializeField] private bool _overrideArea = true;

        [Tooltip("When enabled, excludes affected colliders completely from navigation geometry extraction.")]
        [SerializeField] private bool _ignoreFromNavigation = false;

        [Tooltip("When enabled, applies this modifier to colliders on descendant GameObjects as well.")]
        [SerializeField] private bool _applyToChildren = true;

        /// <summary>
        /// Navigation area index in <c>[0, 31]</c> applied when <see cref="OverrideArea"/> is <c>true</c>.
        /// </summary>
        public byte AreaId
        {
            get => (byte)Mathf.Clamp(_areaId, 0, MaxAreaId);
            set => _areaId = Mathf.Clamp(value, 0, MaxAreaId);
        }

        /// <summary>
        /// When <c>true</c>, replaces the default surface area index with <see cref="AreaId"/>.
        /// </summary>
        public bool OverrideArea
        {
            get => _overrideArea;
            set => _overrideArea = value;
        }

        /// <summary>
        /// When <c>true</c>, affected colliders are omitted from navigation geometry extraction.
        /// </summary>
        public bool IgnoreFromNavigation
        {
            get => _ignoreFromNavigation;
            set => _ignoreFromNavigation = value;
        }

        /// <summary>
        /// When <c>true</c>, this modifier propagates down to descendant transforms unless shadowed
        /// by a nearer modifier.
        /// </summary>
        public bool ApplyToChildren
        {
            get => _applyToChildren;
            set => _applyToChildren = value;
        }

        private void OnValidate()
        {
            _areaId = Mathf.Clamp(_areaId, 0, MaxAreaId);
        }
    }
}
