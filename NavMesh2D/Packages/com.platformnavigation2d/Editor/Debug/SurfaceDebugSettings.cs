// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Stores persistent Scene View visualization settings for 2D navigation surface debugging.

using System;
using UnityEngine;
using UnityEditor;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Core.Profiles;
using PlatformNavigation2D.Unity.Components;
using PlatformNavigation2D.Unity.World;

namespace PlatformNavigation2D.Editor.Debug
{
    /// <summary>
    /// Persistent editor settings controlling Scene View diagnostic visualization of extracted
    /// <see cref="DirectedSurfaceSpan"/> contours, walkability, clearance, and <c>SurfaceGraph</c> overlays.
    /// </summary>
    /// <remarks>
    /// All settings are backed by <see cref="EditorPrefs"/> and cached in memory to avoid
    /// per-repaint preference lookups. Changing any property raises <see cref="SettingsChanged"/>.
    /// </remarks>
    public static class SurfaceDebugSettings
    {
        /// <summary>
        /// Default world-unit length of outward normal arrows drawn in the Scene View.
        /// </summary>
        public const float DefaultNormalLength = 0.45f;

        /// <summary>
        /// Minimum allowed world-unit length for outward normal arrows.
        /// </summary>
        public const float MinNormalLength = 0.05f;

        /// <summary>
        /// Maximum allowed world-unit length for outward normal arrows.
        /// </summary>
        public const float MaxNormalLength = 5.0f;

        /// <summary>
        /// Default maximum effective view distance in world units for drawing Scene View labels.
        /// </summary>
        public const float DefaultMaxLabelDistance = 25.0f;

        /// <summary>
        /// Minimum allowed distance culling threshold in world units for Scene View labels.
        /// </summary>
        public const float MinLabelDistanceLimit = 1.0f;

        /// <summary>
        /// Maximum allowed distance culling threshold in world units for Scene View labels.
        /// </summary>
        public const float MaxLabelDistanceLimit = 200.0f;

        private const string DefaultProfileDisplayName = "DefaultGroundWalker";
        private const string PrefPrefix = "PlatformNavigation2D.Editor.SurfaceDebug.";
        private const string KeyIsEnabled = PrefPrefix + "IsEnabled";
        private const string KeyDisplayMode = PrefPrefix + "DisplayMode";
        private const string KeyActiveAgentTypeGuid = PrefPrefix + "ActiveAgentTypeGuid";
        private const string KeyPreferBakedGraphs = PrefPrefix + "PreferBakedGraphs";
        private const string KeyShowContours = PrefPrefix + "ShowContours";
        private const string KeyShowTraversalDirection = PrefPrefix + "ShowTraversalDirection";
        private const string KeyShowOutwardNormals = PrefPrefix + "ShowOutwardNormals";
        private const string KeyShowSpanIds = PrefPrefix + "ShowSpanIds";
        private const string KeyShowSurfaceAngles = PrefPrefix + "ShowSurfaceAngles";
        private const string KeyShowDiagnostics = PrefPrefix + "ShowDiagnostics";
        private const string KeyShowUnselectedSurfaces = PrefPrefix + "ShowUnselectedSurfaces";
        private const string KeyShowOnlySelectedAgentRuntime = PrefPrefix + "ShowOnlySelectedAgentRuntime";
        private const string KeyShowLinkSnapPreview = PrefPrefix + "ShowLinkSnapPreview";
        private const string KeyShowObstacles = PrefPrefix + "ShowObstacles";
        private const string KeyShowDynamicBridges = PrefPrefix + "ShowDynamicBridges";
        private const string KeyNormalLength = PrefPrefix + "NormalLength";
        private const string KeyMaxLabelDistance = PrefPrefix + "MaxLabelDistance";
        private const string KeyMaxFloorAngleDegrees = PrefPrefix + "MaxFloorAngleDegrees";
        private const string KeyMinCeilingAngleDegrees = PrefPrefix + "MinCeilingAngleDegrees";

        private static bool _isLoaded;
        private static bool _isEnabled;
        private static SurfaceDebugDisplayMode _displayMode;
        private static NavigationAgentType2D _activeAgentType;
        private static string _cachedActiveAgentTypeGuid = string.Empty;
        private static bool _hasResolvedActiveAgentType;
        private static bool _preferBakedGraphs;
        private static bool _showContours;
        private static bool _showTraversalDirection;
        private static bool _showOutwardNormals;
        private static bool _showSpanIds;
        private static bool _showSurfaceAngles;
        private static bool _showDiagnostics;
        private static bool _showUnselectedSurfaces;
        private static bool _showOnlySelectedAgentRuntime;
        private static bool _showLinkSnapPreview;
        private static bool _showObstacles;
        private static bool _showDynamicBridges;
        private static float _normalLength;
        private static float _maxLabelDistance;
        private static float _maxFloorAngleDegrees;
        private static float _minCeilingAngleDegrees;

        /// <summary>
        /// Raised whenever any visualization setting changes or settings are reset to defaults.
        /// </summary>
        public static event Action SettingsChanged;

        /// <summary>
        /// Master toggle enabling or disabling all <c>NavigationSurface2D</c> Scene View debug gizmos.
        /// </summary>
        public static bool IsEnabled
        {
            get
            {
                EnsureLoaded();
                return _isEnabled;
            }
            set => SetBool(ref _isEnabled, value, KeyIsEnabled);
        }

        /// <summary>
        /// Active Scene View diagnostic visualization mode (<see cref="SurfaceDebugDisplayMode"/>).
        /// </summary>
        public static SurfaceDebugDisplayMode DisplayMode
        {
            get
            {
                EnsureLoaded();
                return _displayMode;
            }
            set
            {
                EnsureLoaded();
                SurfaceDebugDisplayMode sanitized = SanitizeDisplayMode(value);
                if (_displayMode == sanitized)
                {
                    return;
                }

                _displayMode = sanitized;
                EditorPrefs.SetInt(KeyDisplayMode, (int)_displayMode);
                NotifyChanged();
            }
        }

        /// <summary>
        /// Optional <see cref="NavigationAgentType2D"/> asset inspected in <c>Walkability</c>,
        /// <c>Clearance</c>, and <c>Graph</c> modes. Persisted across editor sessions by asset GUID.
        /// </summary>
        public static NavigationAgentType2D ActiveAgentType
        {
            get
            {
                EnsureLoaded();
                EnsureActiveAgentTypeResolved();
                return _activeAgentType;
            }
            set
            {
                EnsureLoaded();
                EnsureActiveAgentTypeResolved();
                if (ReferenceEquals(_activeAgentType, value))
                {
                    return;
                }

                _activeAgentType = value;
                _hasResolvedActiveAgentType = true;
                SaveActiveAgentTypeGuid(value);
                NotifyChanged();
            }
        }

        /// <summary>
        /// When <c>true</c>, profile visualization modes read pre-baked <c>BakedGraphVariantData</c>
        /// directly from <c>NavigationBakeAsset2D</c> when available instead of rebuilding graphs live.
        /// </summary>
        public static bool PreferBakedGraphs
        {
            get
            {
                EnsureLoaded();
                return _preferBakedGraphs;
            }
            set => SetBool(ref _preferBakedGraphs, value, KeyPreferBakedGraphs);
        }

        /// <summary>
        /// When <c>true</c>, extracted <see cref="DirectedSurfaceSpan"/> contour segments are drawn.
        /// </summary>
        public static bool ShowContours
        {
            get
            {
                EnsureLoaded();
                return _showContours;
            }
            set => SetBool(ref _showContours, value, KeyShowContours);
        }

        /// <summary>
        /// When <c>true</c>, directional chevrons indicating <c>Start -&gt; End</c> traversal order are drawn.
        /// </summary>
        public static bool ShowTraversalDirection
        {
            get
            {
                EnsureLoaded();
                return _showTraversalDirection;
            }
            set => SetBool(ref _showTraversalDirection, value, KeyShowTraversalDirection);
        }

        /// <summary>
        /// When <c>true</c>, outward surface normals with shape-coded <see cref="SurfaceBand"/> arrowheads are drawn.
        /// </summary>
        public static bool ShowOutwardNormals
        {
            get
            {
                EnsureLoaded();
                return _showOutwardNormals;
            }
            set => SetBool(ref _showOutwardNormals, value, KeyShowOutwardNormals);
        }

        /// <summary>
        /// When <c>true</c>, span, clearance, or node identifier labels are drawn within <see cref="MaxLabelDistance"/>.
        /// </summary>
        public static bool ShowSpanIds
        {
            get
            {
                EnsureLoaded();
                return _showSpanIds;
            }
            set => SetBool(ref _showSpanIds, value, KeyShowSpanIds);
        }

        /// <summary>
        /// When <c>true</c>, span labels append the ADR-003 inclination angle in degrees (<c>0..180</c>).
        /// </summary>
        public static bool ShowSurfaceAngles
        {
            get
            {
                EnsureLoaded();
                return _showSurfaceAngles;
            }
            set => SetBool(ref _showSurfaceAngles, value, KeyShowSurfaceAngles);
        }

        /// <summary>
        /// When <c>true</c>, <see cref="GeometryDiagnostic"/> warning and error markers are drawn at their world positions.
        /// </summary>
        public static bool ShowDiagnostics
        {
            get
            {
                EnsureLoaded();
                return _showDiagnostics;
            }
            set => SetBool(ref _showDiagnostics, value, KeyShowDiagnostics);
        }

        /// <summary>
        /// When <c>true</c>, active non-selected <c>NavigationSurface2D</c> components are drawn with dimmed opacity.
        /// When <c>false</c>, only selected surfaces (or surfaces owning a selected child) are visualized.
        /// </summary>
        public static bool ShowUnselectedSurfaces
        {
            get
            {
                EnsureLoaded();
                return _showUnselectedSurfaces;
            }
            set => SetBool(ref _showUnselectedSurfaces, value, KeyShowUnselectedSurfaces);
        }

        /// <summary>
        /// When <c>true</c>, <see cref="SurfaceDebugDisplayMode.Runtime"/> only renders paths and active
        /// traversals for currently selected <c>NavigationAgent2D</c> instances to reduce Scene View clutter.
        /// </summary>
        public static bool ShowOnlySelectedAgentRuntime
        {
            get
            {
                EnsureLoaded();
                return _showOnlySelectedAgentRuntime;
            }
            set => SetBool(ref _showOnlySelectedAgentRuntime, value, KeyShowOnlySelectedAgentRuntime);
        }

        /// <summary>
        /// When <c>true</c>, displays nearest walkable surface snap previews for <c>NavigationLink2D</c> anchors.
        /// </summary>
        public static bool ShowLinkSnapPreview
        {
            get
            {
                EnsureLoaded();
                return _showLinkSnapPreview;
            }
            set => SetBool(ref _showLinkSnapPreview, value, KeyShowLinkSnapPreview);
        }

        /// <summary>
        /// When <c>true</c>, displays active and open <c>NavigationObstacle2D</c> blockers in Scene View.
        /// </summary>
        public static bool ShowObstacles
        {
            get
            {
                EnsureLoaded();
                return _showObstacles;
            }
            set => SetBool(ref _showObstacles, value, KeyShowObstacles);
        }

        /// <summary>
        /// When <c>true</c>, displays runtime inter-island <c>DynamicBridgeEdge</c> connections in
        /// <c>Graph</c>, <c>Links</c>, and <c>Runtime</c> modes.
        /// </summary>
        public static bool ShowDynamicBridges
        {
            get
            {
                EnsureLoaded();
                return _showDynamicBridges;
            }
            set => SetBool(ref _showDynamicBridges, value, KeyShowDynamicBridges);
        }

        /// <summary>
        /// Length of outward normal indicator arrows in world units, clamped to
        /// <c>[MinNormalLength, MaxNormalLength]</c>.
        /// </summary>
        public static float NormalLength
        {
            get
            {
                EnsureLoaded();
                return _normalLength;
            }
            set => SetFloat(
                ref _normalLength,
                ClampFinite(value, MinNormalLength, MaxNormalLength, DefaultNormalLength),
                KeyNormalLength);
        }

        /// <summary>
        /// Maximum effective Scene View camera distance in world units at which <c>Handles.Label</c>
        /// annotations are rendered, clamped to <c>[MinLabelDistanceLimit, MaxLabelDistanceLimit]</c>.
        /// </summary>
        public static float MaxLabelDistance
        {
            get
            {
                EnsureLoaded();
                return _maxLabelDistance;
            }
            set => SetFloat(
                ref _maxLabelDistance,
                ClampFinite(value, MinLabelDistanceLimit, MaxLabelDistanceLimit, DefaultMaxLabelDistance),
                KeyMaxLabelDistance);
        }

        /// <summary>
        /// Inclusive upper angle threshold in degrees classifying spans as <see cref="SurfaceBand.Floor"/>
        /// for visual categorization (see ADR-003).
        /// </summary>
        public static float MaxFloorAngleDegrees
        {
            get
            {
                EnsureLoaded();
                return _maxFloorAngleDegrees;
            }
            set
            {
                EnsureLoaded();
                float clamped = ClampFinite(
                    value,
                    0f,
                    _minCeilingAngleDegrees,
                    SurfaceOrientationMath.DefaultMaxFloorAngleDegrees);
                SetFloat(ref _maxFloorAngleDegrees, clamped, KeyMaxFloorAngleDegrees);
            }
        }

        /// <summary>
        /// Inclusive lower angle threshold in degrees classifying spans as <see cref="SurfaceBand.Ceiling"/>
        /// for visual categorization (see ADR-003).
        /// </summary>
        public static float MinCeilingAngleDegrees
        {
            get
            {
                EnsureLoaded();
                return _minCeilingAngleDegrees;
            }
            set
            {
                EnsureLoaded();
                float clamped = ClampFinite(
                    value,
                    _maxFloorAngleDegrees,
                    180f,
                    SurfaceOrientationMath.DefaultMinCeilingAngleDegrees);
                SetFloat(ref _minCeilingAngleDegrees, clamped, KeyMinCeilingAngleDegrees);
            }
        }

        /// <summary>
        /// Resolves the effective <see cref="AgentProfile"/> used to visualize <paramref name="surface"/>:
        /// uses <see cref="ActiveAgentType"/> if assigned, otherwise the first non-null preset on
        /// <see cref="NavigationSurface2D.AgentTypes"/>, falling back to <see cref="AgentProfile.DefaultGroundWalker"/>.
        /// </summary>
        /// <param name="surface">Surface being visualized (may be <c>null</c>).</param>
        /// <param name="profileLabel">Human-readable label describing the resolved profile.</param>
        /// <param name="resolvedAsset">Resolved <see cref="NavigationAgentType2D"/> asset, or <c>null</c> for fallback.</param>
        /// <returns>Effective immutable <see cref="AgentProfile"/>.</returns>
        public static AgentProfile ResolveEffectiveProfile(
            NavigationSurface2D surface,
            out string profileLabel,
            out NavigationAgentType2D resolvedAsset)
        {
            NavigationAgentType2D active = ActiveAgentType;
            if (active != null)
            {
                resolvedAsset = active;
                profileLabel = string.IsNullOrEmpty(active.name) ? DefaultProfileDisplayName : active.name;
                return active.ToCoreProfile();
            }

            if (surface != null)
            {
                System.Collections.Generic.IReadOnlyList<NavigationAgentType2D> surfaceTypes = surface.AgentTypes;
                for (int i = 0; i < surfaceTypes.Count; i++)
                {
                    NavigationAgentType2D candidate = surfaceTypes[i];
                    if (candidate != null)
                    {
                        resolvedAsset = candidate;
                        profileLabel = string.IsNullOrEmpty(candidate.name) ? DefaultProfileDisplayName : candidate.name;
                        return candidate.ToCoreProfile();
                    }
                }
            }

            resolvedAsset = null;
            profileLabel = DefaultProfileDisplayName;
            return AgentProfile.DefaultGroundWalker;
        }

        /// <summary>
        /// Restores all visualization settings to their default values and persists the reset.
        /// </summary>
        public static void ResetToDefaults()
        {
            _isLoaded = true;
            _isEnabled = true;
            _displayMode = SurfaceDebugDisplayMode.Geometry;
            _activeAgentType = null;
            _hasResolvedActiveAgentType = true;
            _preferBakedGraphs = true;
            _showContours = true;
            _showTraversalDirection = true;
            _showOutwardNormals = true;
            _showSpanIds = true;
            _showSurfaceAngles = false;
            _showDiagnostics = true;
            _showUnselectedSurfaces = true;
            _showOnlySelectedAgentRuntime = false;
            _showLinkSnapPreview = true;
            _showObstacles = true;
            _showDynamicBridges = true;
            _normalLength = DefaultNormalLength;
            _maxLabelDistance = DefaultMaxLabelDistance;
            _maxFloorAngleDegrees = SurfaceOrientationMath.DefaultMaxFloorAngleDegrees;
            _minCeilingAngleDegrees = SurfaceOrientationMath.DefaultMinCeilingAngleDegrees;

            SaveAllToPrefs();
            NotifyChanged();
        }

        private static void EnsureLoaded()
        {
            if (_isLoaded)
            {
                return;
            }

            _isLoaded = true;
            _isEnabled = EditorPrefs.GetBool(KeyIsEnabled, true);
            _displayMode = SanitizeDisplayMode(
                (SurfaceDebugDisplayMode)EditorPrefs.GetInt(KeyDisplayMode, (int)SurfaceDebugDisplayMode.Geometry));
            _preferBakedGraphs = EditorPrefs.GetBool(KeyPreferBakedGraphs, true);
            _showContours = EditorPrefs.GetBool(KeyShowContours, true);
            _showTraversalDirection = EditorPrefs.GetBool(KeyShowTraversalDirection, true);
            _showOutwardNormals = EditorPrefs.GetBool(KeyShowOutwardNormals, true);
            _showSpanIds = EditorPrefs.GetBool(KeyShowSpanIds, true);
            _showSurfaceAngles = EditorPrefs.GetBool(KeyShowSurfaceAngles, false);
            _showDiagnostics = EditorPrefs.GetBool(KeyShowDiagnostics, true);
            _showUnselectedSurfaces = EditorPrefs.GetBool(KeyShowUnselectedSurfaces, true);
            _showOnlySelectedAgentRuntime = EditorPrefs.GetBool(KeyShowOnlySelectedAgentRuntime, false);
            _showLinkSnapPreview = EditorPrefs.GetBool(KeyShowLinkSnapPreview, true);
            _showObstacles = EditorPrefs.GetBool(KeyShowObstacles, true);
            _showDynamicBridges = EditorPrefs.GetBool(KeyShowDynamicBridges, true);
            _normalLength = ClampFinite(
                EditorPrefs.GetFloat(KeyNormalLength, DefaultNormalLength),
                MinNormalLength,
                MaxNormalLength,
                DefaultNormalLength);
            _maxLabelDistance = ClampFinite(
                EditorPrefs.GetFloat(KeyMaxLabelDistance, DefaultMaxLabelDistance),
                MinLabelDistanceLimit,
                MaxLabelDistanceLimit,
                DefaultMaxLabelDistance);

            float rawFloor = ClampFinite(
                EditorPrefs.GetFloat(KeyMaxFloorAngleDegrees, SurfaceOrientationMath.DefaultMaxFloorAngleDegrees),
                0f,
                180f,
                SurfaceOrientationMath.DefaultMaxFloorAngleDegrees);
            float rawCeiling = ClampFinite(
                EditorPrefs.GetFloat(KeyMinCeilingAngleDegrees, SurfaceOrientationMath.DefaultMinCeilingAngleDegrees),
                rawFloor,
                180f,
                SurfaceOrientationMath.DefaultMinCeilingAngleDegrees);

            _maxFloorAngleDegrees = rawFloor;
            _minCeilingAngleDegrees = rawCeiling;
        }

        private static void EnsureActiveAgentTypeResolved()
        {
            if (_hasResolvedActiveAgentType)
            {
                if (_activeAgentType != null)
                {
                    return;
                }

                // OpenScene(Single) / Resources.UnloadUnusedAssets can unload unreferenced ScriptableObject
                // assets from RAM; reload cleanly from the persisted GUID when still present in AssetDatabase.
                if (string.IsNullOrEmpty(_cachedActiveAgentTypeGuid))
                {
                    _activeAgentType = null;
                    return;
                }

                string reloadedPath = AssetDatabase.GUIDToAssetPath(_cachedActiveAgentTypeGuid);
                _activeAgentType = !string.IsNullOrEmpty(reloadedPath)
                    ? AssetDatabase.LoadAssetAtPath<NavigationAgentType2D>(reloadedPath)
                    : null;
                return;
            }

            _hasResolvedActiveAgentType = true;
            _cachedActiveAgentTypeGuid = EditorPrefs.GetString(KeyActiveAgentTypeGuid, string.Empty);
            if (string.IsNullOrEmpty(_cachedActiveAgentTypeGuid))
            {
                _activeAgentType = null;
                return;
            }

            string path = AssetDatabase.GUIDToAssetPath(_cachedActiveAgentTypeGuid);
            if (string.IsNullOrEmpty(path))
            {
                _activeAgentType = null;
                return;
            }

            _activeAgentType = AssetDatabase.LoadAssetAtPath<NavigationAgentType2D>(path);
        }

        private static void SaveActiveAgentTypeGuid(NavigationAgentType2D asset)
        {
            if (asset == null)
            {
                _cachedActiveAgentTypeGuid = string.Empty;
                EditorPrefs.DeleteKey(KeyActiveAgentTypeGuid);
                return;
            }

            string path = AssetDatabase.GetAssetPath(asset);
            string guid = string.IsNullOrEmpty(path) ? string.Empty : AssetDatabase.AssetPathToGUID(path);
            _cachedActiveAgentTypeGuid = guid;
            EditorPrefs.SetString(KeyActiveAgentTypeGuid, guid);
        }

        private static void SetBool(ref bool field, bool value, string prefKey)
        {
            EnsureLoaded();
            if (field == value)
            {
                return;
            }

            field = value;
            EditorPrefs.SetBool(prefKey, value);
            NotifyChanged();
        }

        private static void SetFloat(ref float field, float value, string prefKey)
        {
            EnsureLoaded();
            if (Mathf.Approximately(field, value))
            {
                return;
            }

            field = value;
            EditorPrefs.SetFloat(prefKey, value);
            NotifyChanged();
        }

        private static void SaveAllToPrefs()
        {
            EditorPrefs.SetBool(KeyIsEnabled, _isEnabled);
            EditorPrefs.SetInt(KeyDisplayMode, (int)_displayMode);
            SaveActiveAgentTypeGuid(_activeAgentType);
            EditorPrefs.SetBool(KeyPreferBakedGraphs, _preferBakedGraphs);
            EditorPrefs.SetBool(KeyShowContours, _showContours);
            EditorPrefs.SetBool(KeyShowTraversalDirection, _showTraversalDirection);
            EditorPrefs.SetBool(KeyShowOutwardNormals, _showOutwardNormals);
            EditorPrefs.SetBool(KeyShowSpanIds, _showSpanIds);
            EditorPrefs.SetBool(KeyShowSurfaceAngles, _showSurfaceAngles);
            EditorPrefs.SetBool(KeyShowDiagnostics, _showDiagnostics);
            EditorPrefs.SetBool(KeyShowUnselectedSurfaces, _showUnselectedSurfaces);
            EditorPrefs.SetBool(KeyShowOnlySelectedAgentRuntime, _showOnlySelectedAgentRuntime);
            EditorPrefs.SetBool(KeyShowLinkSnapPreview, _showLinkSnapPreview);
            EditorPrefs.SetBool(KeyShowObstacles, _showObstacles);
            EditorPrefs.SetBool(KeyShowDynamicBridges, _showDynamicBridges);
            EditorPrefs.SetFloat(KeyNormalLength, _normalLength);
            EditorPrefs.SetFloat(KeyMaxLabelDistance, _maxLabelDistance);
            EditorPrefs.SetFloat(KeyMaxFloorAngleDegrees, _maxFloorAngleDegrees);
            EditorPrefs.SetFloat(KeyMinCeilingAngleDegrees, _minCeilingAngleDegrees);
        }

        private static SurfaceDebugDisplayMode SanitizeDisplayMode(SurfaceDebugDisplayMode mode)
        {
            switch (mode)
            {
                case SurfaceDebugDisplayMode.Geometry:
                case SurfaceDebugDisplayMode.Walkability:
                case SurfaceDebugDisplayMode.Clearance:
                case SurfaceDebugDisplayMode.Graph:
                case SurfaceDebugDisplayMode.Links:
                case SurfaceDebugDisplayMode.Runtime:
                    return mode;
                default:
                    return SurfaceDebugDisplayMode.Geometry;
            }
        }

        private static float ClampFinite(float value, float min, float max, float fallback)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return fallback;
            }

            return Mathf.Clamp(value, min, max);
        }

        private static void NotifyChanged()
        {
            SettingsChanged?.Invoke();
        }
    }
}
