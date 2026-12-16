// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: ScriptableObject inspector wrapper over AgentProfile with validation and zero-GC caching.

using System;
using UnityEngine;
using PlatformNavigation2D.Core.Profiles;
using PlatformNavigation2D.Core.Serialization;

namespace PlatformNavigation2D.Unity.World
{
    /// <summary>
    /// Unity <see cref="ScriptableObject"/> defining a reusable 2D navigation agent class, wrapping
    /// structural clearance/orientation settings and runtime area filtering for <see cref="AgentProfile"/>
    /// (see ADR-005 section 3.1 and 3.5).
    /// </summary>
    [CreateAssetMenu(
        fileName = "NavigationAgentType2D",
        menuName = "Platform Navigation 2D/Navigation Agent Type 2D")]
    public sealed class NavigationAgentType2D : ScriptableObject
    {
        /// <summary>
        /// Minimum permitted positive agent radius and height in world units.
        /// </summary>
        public const float MinDimension = 0.01f;

        private const int MaxAreaId = AreaCostTable.AreaCount - 1;

        [Header("Body Dimensions (Structural)")]
        [Tooltip("Half-width of the agent body along the surface tangent in world units.")]
        [Min(MinDimension)]
        [SerializeField] private float _radius = 0.30f;

        [Tooltip("Agent clearance height along the outward surface normal in world units.")]
        [Min(MinDimension)]
        [SerializeField] private float _height = 0.85f;

        [Header("Orientation & Adhesion (Structural)")]
        [Tooltip("High-level surface orientation capability mode (see ADR-003 and ADR-005).")]
        [SerializeField] private AgentOrientationMode _orientationMode = AgentOrientationMode.GroundOnly;

        [Tooltip("Corner adhesion mode governing valid transitions between adjacent surface spans.")]
        [SerializeField] private SurfaceAttachmentMode _attachmentMode = SurfaceAttachmentMode.GravityBound;

        [Tooltip("Maximum walkable ground slope angle in degrees (strictly < 90 deg per ADR-003).")]
        [Range(0f, AgentProfile.MaxAllowedGroundSlopeDegrees)]
        [SerializeField] private float _maxGroundSlopeDegrees = 45f;

        [Tooltip("Minimum wall inclination angle in degrees when climbing walls.")]
        [Range(0f, 180f)]
        [SerializeField] private float _minWallAngleDegrees = 45f;

        [Tooltip("Maximum wall inclination angle in degrees when climbing walls.")]
        [Range(0f, 180f)]
        [SerializeField] private float _maxWallAngleDegrees = 135f;

        [Tooltip("Minimum ceiling inclination angle in degrees used in Custom orientation mode.")]
        [Range(90f, 180f)]
        [SerializeField] private float _minCeilingAngleDegrees = 135f;

        [Tooltip("Allow standing on ground slopes (editable in Custom orientation mode).")]
        [SerializeField] private bool _canWalkGround = true;

        [Tooltip("Allow standing on walls (editable in Custom orientation mode).")]
        [SerializeField] private bool _canClimbWalls = false;

        [Tooltip("Allow standing on ceilings (editable in Custom orientation mode).")]
        [SerializeField] private bool _canTraverseCeilings = false;

        [Tooltip("Maximum upward step-up height along anti-gravity in world units.")]
        [Min(0f)]
        [SerializeField] private float _maxStepHeight = 0.40f;

        [Header("Runtime Area Filtering & Capabilities")]
        [Tooltip("Off-mesh traversal capabilities allowed for this agent type at runtime (see ADR-006).")]
        [SerializeField] private TraversalCapabilities _traversalCapabilities = TraversalCapabilities.All;

        [Tooltip("32-bit navigation area bitmask permitted at runtime (does not require rebaking).")]
        [SerializeField] private int _areaMask = AgentProfile.AllAreasMask;

        [Tooltip("Optional per-area traversal cost overrides applied on top of the active area catalog.")]
        [SerializeField] private AreaCostOverride[] _areaCostOverrides = Array.Empty<AreaCostOverride>();

        private bool _hasCachedHash;
        private BakeHash128 _cachedBakeProfileHash;
        private AreaCostTable _cachedDefaultCosts;
        private NavigationAreaCatalog2D _cachedCatalog;
        private int _cachedCatalogRevision;
        private AreaCostTable _cachedCatalogCosts;

        /// <summary>
        /// Half-width of the agent body along the surface tangent in world units.
        /// </summary>
        public float Radius => _radius;

        /// <summary>
        /// Agent clearance height along the outward surface normal in world units.
        /// </summary>
        public float Height => _height;

        /// <summary>
        /// Maximum walkable ground slope inclination in degrees (<c>[0, 89]</c>).
        /// </summary>
        public float MaxGroundSlopeDegrees => _maxGroundSlopeDegrees;

        /// <summary>
        /// Minimum wall inclination angle in degrees (<c>[0, 180]</c>).
        /// </summary>
        public float MinWallAngleDegrees => _minWallAngleDegrees;

        /// <summary>
        /// Maximum wall inclination angle in degrees (<c>[MinWallAngleDegrees, 180]</c>).
        /// </summary>
        public float MaxWallAngleDegrees => _maxWallAngleDegrees;

        /// <summary>
        /// Minimum ceiling inclination angle in degrees (<c>[90, 180]</c>).
        /// </summary>
        public float MinCeilingAngleDegrees => _minCeilingAngleDegrees;

        /// <summary>
        /// High-level surface orientation capability mode.
        /// </summary>
        public AgentOrientationMode OrientationMode => _orientationMode;

        /// <summary>
        /// Corner adhesion mode governing transitions between adjacent spans.
        /// </summary>
        public SurfaceAttachmentMode AttachmentMode => _attachmentMode;

        /// <summary>
        /// Indicates whether ground surfaces up to <see cref="MaxGroundSlopeDegrees"/> are walkable.
        /// </summary>
        public bool CanWalkGround => _canWalkGround;

        /// <summary>
        /// Indicates whether wall surfaces are climbable.
        /// </summary>
        public bool CanClimbWalls => _canClimbWalls;

        /// <summary>
        /// Indicates whether ceiling surfaces are traversable.
        /// </summary>
        public bool CanTraverseCeilings => _canTraverseCeilings;

        /// <summary>
        /// Maximum upward step height along anti-gravity in world units.
        /// </summary>
        public float MaxStepHeight => _maxStepHeight;

        /// <summary>
        /// Runtime bitmask of off-mesh <see cref="TraversalCapabilities"/> permitted for this agent type.
        /// </summary>
        public TraversalCapabilities TraversalCapabilities
        {
            get => _traversalCapabilities;
            set => _traversalCapabilities = value;
        }

        /// <summary>
        /// 32-bit runtime navigation area inclusion mask.
        /// </summary>
        public int AreaMask
        {
            get => _areaMask;
            set => _areaMask = value;
        }

        /// <summary>
        /// Deterministic 128-bit structural profile hash matching <see cref="AgentProfile.ComputeBakeProfileHash"/>.
        /// </summary>
        public BakeHash128 BakeProfileHash
        {
            get
            {
                if (!_hasCachedHash)
                {
                    SanitizeFields();
                    _cachedBakeProfileHash = BuildCoreProfile(AreaCostTable.Default).ComputeBakeProfileHash();
                    _hasCachedHash = true;
                }

                return _cachedBakeProfileHash;
            }
        }

        private void OnEnable()
        {
            SanitizeFields();
        }

        private void OnValidate()
        {
            SanitizeFields();
            InvalidateCaches();
        }

        /// <summary>
        /// Converts this asset into a validated immutable <see cref="AgentProfile"/> without
        /// steady-state GC allocations.
        /// </summary>
        /// <param name="catalog">
        /// Optional <see cref="NavigationAreaCatalog2D"/> supplying base area traversal cost multipliers
        /// before this agent type's per-area overrides are applied.
        /// </param>
        /// <returns>Immutable <see cref="AgentProfile"/> ready for graph lookup and A* pathfinding.</returns>
        public AgentProfile ToCoreProfile(NavigationAreaCatalog2D catalog = null)
        {
            SanitizeFields();
            AreaCostTable areaCosts = ResolveAreaCostTable(catalog);
            return BuildCoreProfile(areaCosts);
        }

        /// <summary>
        /// Overwrites this asset's serialized fields from a pure <see cref="AgentProfile"/> preset.
        /// </summary>
        /// <param name="preset">Reference <see cref="AgentProfile"/> to copy values from.</param>
        public void ApplyPreset(in AgentProfile preset)
        {
            _radius = preset.Radius;
            _height = preset.Height;
            _maxGroundSlopeDegrees = preset.MaxGroundSlopeDegrees;
            _minWallAngleDegrees = preset.MinWallAngleDegrees;
            _maxWallAngleDegrees = preset.MaxWallAngleDegrees;
            _minCeilingAngleDegrees = preset.MinCeilingAngleDegrees;
            _orientationMode = preset.OrientationMode;
            _attachmentMode = preset.AttachmentMode;
            _canWalkGround = preset.CanWalkGround;
            _canClimbWalls = preset.CanClimbWalls;
            _canTraverseCeilings = preset.CanTraverseCeilings;
            _maxStepHeight = preset.MaxStepHeight;
            _areaMask = preset.AreaMask;
            _traversalCapabilities = (TraversalCapabilities)preset.TraversalCapabilityMask;
            _areaCostOverrides = Array.Empty<AreaCostOverride>();
            SanitizeFields();
            InvalidateCaches();
        }

        private AgentProfile BuildCoreProfile(AreaCostTable areaCosts)
        {
            return new AgentProfile(
                _radius,
                _height,
                _maxGroundSlopeDegrees,
                _orientationMode,
                _attachmentMode,
                _maxStepHeight,
                _minWallAngleDegrees,
                _maxWallAngleDegrees,
                _minCeilingAngleDegrees,
                _canWalkGround,
                _canClimbWalls,
                _canTraverseCeilings,
                _areaMask,
                areaCosts,
                (uint)_traversalCapabilities);
        }

        private AreaCostTable ResolveAreaCostTable(NavigationAreaCatalog2D catalog)
        {
            bool hasOverrides = _areaCostOverrides != null && _areaCostOverrides.Length > 0;
            if (catalog == null)
            {
                if (!hasOverrides)
                {
                    return AreaCostTable.Default;
                }

                if (_cachedDefaultCosts == null)
                {
                    _cachedDefaultCosts = BuildMergedCostTable(AreaCostTable.Default);
                }

                return _cachedDefaultCosts;
            }

            int catalogRevision = catalog.Revision;
            if (ReferenceEquals(_cachedCatalog, catalog)
                && _cachedCatalogRevision == catalogRevision
                && _cachedCatalogCosts != null)
            {
                return _cachedCatalogCosts;
            }

            AreaCostTable baseTable = catalog.ToAreaCostTable();
            _cachedCatalog = catalog;
            _cachedCatalogRevision = catalogRevision;
            _cachedCatalogCosts = hasOverrides ? BuildMergedCostTable(baseTable) : baseTable;
            return _cachedCatalogCosts;
        }

        private AreaCostTable BuildMergedCostTable(AreaCostTable baseTable)
        {
            Span<float> merged = stackalloc float[AreaCostTable.AreaCount];
            for (int i = 0; i < AreaCostTable.AreaCount; i++)
            {
                merged[i] = baseTable.GetCostMultiplier((byte)i);
            }

            if (_areaCostOverrides != null)
            {
                for (int i = 0; i < _areaCostOverrides.Length; i++)
                {
                    AreaCostOverride entry = _areaCostOverrides[i];
                    int areaId = Mathf.Clamp(entry.AreaId, 0, MaxAreaId);
                    merged[areaId] = SanitizeCostMultiplier(entry.CostMultiplier);
                }
            }

            return new AreaCostTable(merged);
        }

        private void SanitizeFields()
        {
            _radius = SanitizeMin(_radius, MinDimension, 0.30f);
            _height = SanitizeMin(_height, MinDimension, 0.85f);
            _maxGroundSlopeDegrees = SanitizeRange(
                _maxGroundSlopeDegrees,
                0f,
                AgentProfile.MaxAllowedGroundSlopeDegrees,
                45f);
            _minWallAngleDegrees = SanitizeRange(_minWallAngleDegrees, 0f, 180f, 45f);
            _maxWallAngleDegrees = SanitizeRange(_maxWallAngleDegrees, _minWallAngleDegrees, 180f, 135f);
            _minCeilingAngleDegrees = SanitizeRange(_minCeilingAngleDegrees, 90f, 180f, 135f);
            _maxStepHeight = SanitizeMin(_maxStepHeight, 0f, 0.40f);

            SyncOrientationCapabilities();
            SanitizeCostOverrides();
        }

        private void SyncOrientationCapabilities()
        {
            switch (_orientationMode)
            {
                case AgentOrientationMode.GroundOnly:
                    _canWalkGround = true;
                    _canClimbWalls = false;
                    _canTraverseCeilings = false;
                    break;

                case AgentOrientationMode.GroundAndWalls:
                    _canWalkGround = true;
                    _canClimbWalls = true;
                    _canTraverseCeilings = false;
                    break;

                case AgentOrientationMode.FullSurfaceWrap:
                    _canWalkGround = true;
                    _canClimbWalls = true;
                    _canTraverseCeilings = true;
                    break;
            }
        }

        private void SanitizeCostOverrides()
        {
            if (_areaCostOverrides == null)
            {
                return;
            }

            for (int i = 0; i < _areaCostOverrides.Length; i++)
            {
                int areaId = Mathf.Clamp(_areaCostOverrides[i].AreaId, 0, MaxAreaId);
                float cost = SanitizeCostMultiplier(_areaCostOverrides[i].CostMultiplier);
                _areaCostOverrides[i] = new AreaCostOverride(areaId, cost);
            }
        }

        private void InvalidateCaches()
        {
            _hasCachedHash = false;
            _cachedDefaultCosts = null;
            _cachedCatalog = null;
            _cachedCatalogCosts = null;
        }

        private static float SanitizeMin(float value, float min, float fallback)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return fallback;
            }

            return value < min ? min : value;
        }

        private static float SanitizeRange(float value, float min, float max, float fallback)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return fallback;
            }

            return Mathf.Clamp(value, min, max);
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
        /// Serializable per-area traversal cost override applied on top of a <see cref="NavigationAreaCatalog2D"/>.
        /// </summary>
        [Serializable]
        public struct AreaCostOverride
        {
            [Range(0, MaxAreaId)]
            [SerializeField] private int _areaId;

            [Min(AreaCostTable.MinAreaCostMultiplier)]
            [SerializeField] private float _costMultiplier;

            /// <summary>
            /// Navigation area index in <c>[0, 31]</c>.
            /// </summary>
            public int AreaId => _areaId;

            /// <summary>
            /// Positive traversal cost multiplier overriding the catalog default.
            /// </summary>
            public float CostMultiplier => _costMultiplier;

            /// <summary>
            /// Initializes a new <see cref="AreaCostOverride"/>.
            /// </summary>
            /// <param name="areaId">Navigation area index in <c>[0, 31]</c>.</param>
            /// <param name="costMultiplier">Positive cost multiplier.</param>
            public AreaCostOverride(int areaId, float costMultiplier)
            {
                _areaId = areaId;
                _costMultiplier = costMultiplier;
            }
        }
    }
}
