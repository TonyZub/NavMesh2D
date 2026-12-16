// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Configures 2D collider source collection, static bake state, and span extraction in Unity.

using System;
using System.Collections.Generic;
using UnityEngine;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Core.Profiles;
using PlatformNavigation2D.Core.Serialization;
using PlatformNavigation2D.Unity.Adapters;
using PlatformNavigation2D.Unity.World;

namespace PlatformNavigation2D.Unity.Components
{
    /// <summary>
    /// Scene component defining a 2D navigation geometry source root for extracting normalized
    /// <see cref="DirectedSurfaceSpan"/> surfaces from Unity <see cref="BoxCollider2D"/>,
    /// <see cref="PolygonCollider2D"/>, <see cref="EdgeCollider2D"/>, and
    /// <see cref="CompositeCollider2D"/> colliders and managing per-profile static bakes
    /// (see ADR-001 through ADR-005).
    /// </summary>
    /// <remarks>
    /// Static surface extraction and baking are pull-driven via <see cref="RefreshSpans"/>,
    /// <see cref="ExtractSpans"/>, and <see cref="BuildBakedData"/>; this component intentionally
    /// defines no per-frame <c>Update</c> loop.
    /// </remarks>
    [DisallowMultipleComponent]
    [AddComponentMenu("Platform Navigation 2D/Navigation Surface 2D")]
    public sealed class NavigationSurface2D : MonoBehaviour
    {
        /// <summary>
        /// Maximum valid navigation area index supported by the 32-bit area mask (<c>0..31</c>).
        /// </summary>
        public const int MaxAreaId = 31;

        private const float MinAllowedEdgeLength = 1e-6f;
        private const string DefaultProfileName = "DefaultGroundWalker";

        [Header("Mobility (ADR-007)")]
        [Tooltip("Static bakes in world space; DynamicIsland bakes in local space for moving platforms and prefabs.")]
        [SerializeField] private SurfaceMobility _mobility = SurfaceMobility.Static;

        [Tooltip("Minimum world-space translation delta before DynamicIsland bridges and bounds refresh.")]
        [Min(0f)]
        [SerializeField] private float _transformChangeThreshold = IslandTransform2D.DefaultPositionEpsilon;

        [Tooltip("Minimum Z rotation delta in degrees before DynamicIsland bridges and slope checks refresh.")]
        [Min(0f)]
        [SerializeField] private float _rotationChangeThresholdDegrees = 0.5f;

        [Header("Static Bake (ADR-004 / ADR-005)")]
        [Tooltip("Optional ScriptableObject asset holding the serialized static navigation bake.")]
        [SerializeField] private NavigationBakeAsset2D _bakedAsset;

        [Tooltip("Agent types whose clearance-validated SurfaceGraph variants are included when baking.")]
        [SerializeField] private NavigationAgentType2D[] _agentTypes = Array.Empty<NavigationAgentType2D>();

        [Tooltip("Optional explicit NavigationLink2D components included in addition to child links.")]
        [SerializeField] private NavigationLink2D[] _links = Array.Empty<NavigationLink2D>();

        [Header("Source Collection")]
        [Tooltip("Physics2D layers included when extracting navigation surfaces.")]
        [SerializeField] private LayerMask _includedLayers = GeometryExtractionFilter.AllLayersMask;

        [Tooltip("Navigation area index (0..31) assigned to surfaces extracted by this component.")]
        [Range(0, MaxAreaId)]
        [SerializeField] private int _areaId = 0;

        [Tooltip("Default side emission policy applied to EdgeCollider2D open chains.")]
        [SerializeField] private EdgeSurfacePolicy _defaultEdgePolicy = EdgeSurfacePolicy.BothSides;

        [Tooltip("Include child GameObjects when scanning for supported Collider2D components.")]
        [SerializeField] private bool _includeChildren = true;

        [Tooltip("Include colliders marked as triggers (excluded by default per ADR-001).")]
        [SerializeField] private bool _includeTriggers = false;

        [Tooltip("Include disabled colliders and inactive child GameObjects (excluded by default).")]
        [SerializeField] private bool _includeDisabledColliders = false;

        [Header("Gravity Orientation (ADR-003)")]
        [Tooltip("Override Physics2D.gravity when classifying floor, wall, and ceiling orientation.")]
        [SerializeField] private bool _overrideGravity = false;

        [Tooltip("Explicit world-space gravity direction used when Override Gravity is enabled.")]
        [SerializeField] private Vector2 _gravityOverride = new Vector2(0f, -1f);

        [Header("Normalization Tolerances (ADR-002)")]
        [Tooltip("Distance in world units below which consecutive contour vertices are merged.")]
        [SerializeField] private float _vertexMergeEpsilon = ContourNormalizationOptions.DefaultVertexMergeEpsilon;

        [Tooltip("Minimum span length in world units retained after normalization.")]
        [SerializeField] private float _minEdgeLength = ContourNormalizationOptions.DefaultMinEdgeLength;

        [Tooltip("Minimum absolute area in squared world units required for closed contours.")]
        [SerializeField] private float _minContourArea = ContourNormalizationOptions.DefaultMinContourArea;

        [Tooltip("Maximum perpendicular deviation in world units permitted when merging collinear edges.")]
        [SerializeField] private float _maxCollinearDeviation =
            ContourNormalizationOptions.DefaultMaxCollinearDeviation;

        [Tooltip("Detect non-adjacent self-intersecting edges and report diagnostics.")]
        [SerializeField] private bool _detectSelfIntersections = true;

        private Collider2DSourceAdapter _sourceAdapter;
        private SurfaceGraphBuilder _graphBuilder;
        private readonly List<DirectedSurfaceSpan> _extractedSpans = new List<DirectedSurfaceSpan>();
        private readonly List<GeometryDiagnostic> _diagnostics = new List<GeometryDiagnostic>();
        private readonly List<DirectedSurfaceSpan> _bakeSpanScratch = new List<DirectedSurfaceSpan>();
        private readonly List<BakedSourceRecord> _bakeSourceScratch = new List<BakedSourceRecord>();
        private readonly List<BakedGraphVariantData> _bakeVariantScratch = new List<BakedGraphVariantData>();
        private readonly List<NavigationLink2D> _linkComponentScratch = new List<NavigationLink2D>();
        private readonly List<RawOffMeshLink2D> _rawLinkScratch = new List<RawOffMeshLink2D>();
        private BakeHash128[] _profileHashScratch = new BakeHash128[4];
        private bool _hasExtractedSpans;

        /// <summary>
        /// Coordinate space and runtime mobility mode (<see cref="SurfaceMobility.Static"/> or
        /// <see cref="SurfaceMobility.DynamicIsland"/>, see ADR-007 section 3.5.1).
        /// </summary>
        public SurfaceMobility Mobility
        {
            get => _mobility;
            set => _mobility = value;
        }

        /// <summary>
        /// Returns <c>true</c> when this surface operates as a rigid local-space
        /// <see cref="SurfaceMobility.DynamicIsland"/>.
        /// </summary>
        public bool IsDynamicIsland => _mobility == SurfaceMobility.DynamicIsland;

        /// <summary>
        /// Minimum Euclidean translation delta in world units before a <see cref="SurfaceMobility.DynamicIsland"/>
        /// triggers bridge and world-bounds updates.
        /// </summary>
        public float TransformChangeThreshold
        {
            get => _transformChangeThreshold;
            set => _transformChangeThreshold = SanitizeNonNegative(value, IslandTransform2D.DefaultPositionEpsilon);
        }

        /// <summary>
        /// Minimum Z rotation delta in degrees before a <see cref="SurfaceMobility.DynamicIsland"/>
        /// triggers bridge and slope-validity updates.
        /// </summary>
        public float RotationChangeThresholdDegrees
        {
            get => _rotationChangeThresholdDegrees;
            set => _rotationChangeThresholdDegrees = SanitizeNonNegative(value, 0.5f);
        }

        /// <summary>
        /// Optional static or island-local bake asset linked to this navigation surface (see ADR-004 / ADR-007).
        /// </summary>
        public NavigationBakeAsset2D BakedAsset
        {
            get => _bakedAsset;
            set => _bakedAsset = value;
        }

        /// <summary>
        /// Read-only list of agent types baked into <see cref="BakedAsset"/> (see ADR-005 section 3.5).
        /// When empty, <see cref="AgentProfile.DefaultGroundWalker"/> is used during baking.
        /// </summary>
        public IReadOnlyList<NavigationAgentType2D> AgentTypes =>
            _agentTypes ?? Array.Empty<NavigationAgentType2D>();

        /// <summary>
        /// Explicit <see cref="NavigationLink2D"/> components attached to this surface in addition to child links.
        /// </summary>
        public IReadOnlyList<NavigationLink2D> ExplicitLinks =>
            _links ?? Array.Empty<NavigationLink2D>();

        /// <summary>
        /// Layer mask selecting which <see cref="Collider2D"/> components participate in extraction.
        /// </summary>
        public LayerMask IncludedLayers
        {
            get => _includedLayers;
            set => _includedLayers = value;
        }

        /// <summary>
        /// Navigation area index in <c>[0, 31]</c> assigned to all spans emitted by this surface.
        /// </summary>
        public byte AreaId
        {
            get => (byte)Mathf.Clamp(_areaId, 0, MaxAreaId);
            set => _areaId = Mathf.Clamp(value, 0, MaxAreaId);
        }

        /// <summary>
        /// Default side emission policy applied to <see cref="EdgeCollider2D"/> open chains.
        /// </summary>
        public EdgeSurfacePolicy DefaultEdgePolicy
        {
            get => _defaultEdgePolicy;
            set => _defaultEdgePolicy = value;
        }

        /// <summary>
        /// When <c>true</c>, colliders on child <see cref="Transform"/> objects are collected in addition
        /// to colliders attached directly to this <see cref="GameObject"/>.
        /// </summary>
        public bool IncludeChildren
        {
            get => _includeChildren;
            set => _includeChildren = value;
        }

        /// <summary>
        /// When <c>true</c>, trigger colliders are included in surface extraction; default is <c>false</c>.
        /// </summary>
        public bool IncludeTriggers
        {
            get => _includeTriggers;
            set => _includeTriggers = value;
        }

        /// <summary>
        /// When <c>true</c>, disabled colliders and inactive children are included; default is <c>false</c>.
        /// </summary>
        public bool IncludeDisabledColliders
        {
            get => _includeDisabledColliders;
            set => _includeDisabledColliders = value;
        }

        /// <summary>
        /// When <c>true</c>, <see cref="GravityOverride"/> is used instead of <see cref="Physics2D.gravity"/>.
        /// </summary>
        public bool OverrideGravity
        {
            get => _overrideGravity;
            set => _overrideGravity = value;
        }

        /// <summary>
        /// Explicit world-space gravity vector used when <see cref="OverrideGravity"/> is enabled.
        /// </summary>
        public Vector2 GravityOverride
        {
            get => _gravityOverride;
            set => _gravityOverride = value;
        }

        /// <summary>
        /// Effective non-zero world-space gravity vector for surface angle classification (see ADR-003).
        /// Falls back to <see cref="SurfaceOrientationMath.DefaultGravityDirection"/> when the configured
        /// or <see cref="Physics2D.gravity"/> vector is zero or non-finite.
        /// </summary>
        public Vector2 EffectiveGravityDirection
        {
            get
            {
                Vector2 candidate = _overrideGravity ? _gravityOverride : Physics2D.gravity;
                return IsValidDirection(candidate)
                    ? candidate
                    : SurfaceOrientationMath.DefaultGravityDirection;
            }
        }

        /// <summary>
        /// Pure <see cref="GeometryExtractionFilter"/> derived from this component's inspector settings.
        /// </summary>
        public GeometryExtractionFilter ExtractionFilter => new GeometryExtractionFilter(
            _includedLayers.value,
            _includeTriggers,
            _includeDisabledColliders);

        /// <summary>
        /// Pure <see cref="ContourNormalizationOptions"/> derived from this component's tolerance settings.
        /// </summary>
        public ContourNormalizationOptions NormalizationOptions => BuildNormalizationOptions();

        /// <summary>
        /// Cached <see cref="DirectedSurfaceSpan"/> list populated by the most recent <see cref="RefreshSpans"/> call.
        /// </summary>
        public IReadOnlyList<DirectedSurfaceSpan> ExtractedSpans => _extractedSpans;

        /// <summary>
        /// Cached <see cref="GeometryDiagnostic"/> list populated by the most recent <see cref="RefreshSpans"/> call.
        /// </summary>
        public IReadOnlyList<GeometryDiagnostic> Diagnostics => _diagnostics;

        /// <summary>
        /// Indicates whether <see cref="RefreshSpans"/> has been called at least once on this instance.
        /// </summary>
        public bool HasExtractedSpans => _hasExtractedSpans;

        /// <summary>
        /// Indicates whether <see cref="BakedAsset"/> is assigned and passes structural and schema validation.
        /// </summary>
        public bool HasValidBake =>
            _bakedAsset != null
            && _bakedAsset.Validate(verifyContentHash: false) == BakeValidationStatus.Valid;

        /// <summary>
        /// Indicates whether the linked bake is missing, invalid, mismatched in mobility space, or out of sync
        /// with the current scene colliders, configured agent types, settings, or gravity vector
        /// (see ADR-004 section 3.2.4, ADR-005 section 3.5, and ADR-007 section 3.1.1).
        /// </summary>
        public bool IsBakeStale =>
            !HasValidBake
            || _bakedAsset.IsLocalSpace != IsDynamicIsland
            || !_bakedAsset.SourceInputHash.Equals(ComputeCurrentSourceHash());

        private void OnEnable()
        {
            NavigationWorld2D.NotifySurfaceEnabled(this);
        }

        private void OnDisable()
        {
            NavigationWorld2D.NotifySurfaceDisabled(this);
        }

        private void OnDestroy()
        {
            NavigationWorld2D.NotifySurfaceDestroyed(this);
        }

        private void OnValidate()
        {
            _transformChangeThreshold = SanitizeNonNegative(
                _transformChangeThreshold,
                IslandTransform2D.DefaultPositionEpsilon);
            _rotationChangeThresholdDegrees = SanitizeNonNegative(_rotationChangeThresholdDegrees, 0.5f);
            _areaId = Mathf.Clamp(_areaId, 0, MaxAreaId);
            _vertexMergeEpsilon = SanitizeNonNegative(
                _vertexMergeEpsilon,
                ContourNormalizationOptions.DefaultVertexMergeEpsilon);
            _minEdgeLength = SanitizePositive(
                _minEdgeLength,
                ContourNormalizationOptions.DefaultMinEdgeLength);
            _minContourArea = SanitizeNonNegative(
                _minContourArea,
                ContourNormalizationOptions.DefaultMinContourArea);
            _maxCollinearDeviation = SanitizeNonNegative(
                _maxCollinearDeviation,
                ContourNormalizationOptions.DefaultMaxCollinearDeviation);
        }

        /// <summary>
        /// Returns the current rigid 2D <see cref="IslandTransform2D"/> of this surface
        /// (<see cref="IslandTransform2D.Identity"/> for <see cref="SurfaceMobility.Static"/>).
        /// </summary>
        /// <returns>Current rigid 2D island transform.</returns>
        public IslandTransform2D GetCurrentIslandTransform()
        {
            return IsDynamicIsland
                ? IslandTransform2D.FromMatrix4x4(transform.localToWorldMatrix)
                : IslandTransform2D.Identity;
        }

        /// <summary>
        /// Requests a targeted local graph rebuild for this surface inside active <see cref="NavigationWorld2D"/>
        /// instances on the next dynamic flush without rebuilding other islands (see ADR-007 section 3.5.1).
        /// </summary>
        public void RequestLocalRebuild()
        {
            NavigationWorld2D.NotifySurfaceLocalRebuildRequested(this);
        }

        /// <summary>
        /// Assigns the list of <see cref="NavigationAgentType2D"/> presets baked into this surface.
        /// </summary>
        /// <param name="agentTypes">Agent type array (may be <c>null</c> or empty to use the default profile).</param>
        public void SetAgentTypes(NavigationAgentType2D[] agentTypes)
        {
            _agentTypes = agentTypes ?? Array.Empty<NavigationAgentType2D>();
        }

        /// <summary>
        /// Assigns optional explicit <see cref="NavigationLink2D"/> references included alongside child links.
        /// </summary>
        /// <param name="links">Explicit link array (may be <c>null</c> or empty).</param>
        public void SetExplicitLinks(NavigationLink2D[] links)
        {
            _links = links ?? Array.Empty<NavigationLink2D>();
        }

        /// <summary>
        /// Collects all active <see cref="NavigationLink2D"/> components owned by this surface into
        /// <paramref name="destination"/> as pure <see cref="RawOffMeshLink2D"/> descriptors.
        /// </summary>
        /// <param name="destination">Output buffer cleared and populated with raw links.</param>
        /// <returns>Number of collected off-mesh links.</returns>
        /// <exception cref="ArgumentNullException">
        /// Thrown when <paramref name="destination"/> is <c>null</c>.
        /// </exception>
        public int CollectRawLinks(List<RawOffMeshLink2D> destination)
        {
            if (destination == null)
            {
                throw new ArgumentNullException(nameof(destination));
            }

            destination.Clear();
            _linkComponentScratch.Clear();

            if (_includeChildren)
            {
                GetComponentsInChildren(includeInactive: false, _linkComponentScratch);
            }
            else
            {
                GetComponents(_linkComponentScratch);
            }

            if (_links != null)
            {
                for (int i = 0; i < _links.Length; i++)
                {
                    NavigationLink2D explicitLink = _links[i];
                    if (explicitLink != null
                        && explicitLink.gameObject.activeInHierarchy
                        && !_linkComponentScratch.Contains(explicitLink))
                    {
                        _linkComponentScratch.Add(explicitLink);
                    }
                }
            }

            Transform localSpaceRoot = IsDynamicIsland ? transform : null;
            for (int i = 0; i < _linkComponentScratch.Count; i++)
            {
                NavigationLink2D link = _linkComponentScratch[i];
                if (link != null && link.enabled && link.gameObject.activeInHierarchy)
                {
                    destination.Add(link.ToRawLink(localSpaceRoot));
                }
            }

            return destination.Count;
        }

        /// <summary>
        /// Re-extracts current <see cref="DirectedSurfaceSpan"/> records and diagnostics into this
        /// component's reusable internal buffers. Safe to call in both EditMode and PlayMode.
        /// </summary>
        /// <returns>Number of normalized <see cref="DirectedSurfaceSpan"/> entries extracted.</returns>
        public int RefreshSpans()
        {
            int spanCount = ExtractSpans(_extractedSpans, _diagnostics);
            _hasExtractedSpans = true;
            return spanCount;
        }

        /// <summary>
        /// Extracts current <see cref="DirectedSurfaceSpan"/> records directly into caller-provided buffers
        /// without mutating this component's cached results.
        /// </summary>
        /// <param name="destination">Output buffer cleared and populated with dense-ID spans.</param>
        /// <param name="diagnostics">Optional output buffer cleared and populated with sorted diagnostics.</param>
        /// <returns>
        /// Number of normalized <see cref="DirectedSurfaceSpan"/> entries written to <paramref name="destination"/>.
        /// </returns>
        /// <exception cref="ArgumentNullException">
        /// Thrown when <paramref name="destination"/> is <c>null</c>.
        /// </exception>
        public int ExtractSpans(
            List<DirectedSurfaceSpan> destination,
            List<GeometryDiagnostic> diagnostics = null)
        {
            if (destination == null)
            {
                throw new ArgumentNullException(nameof(destination));
            }

            GeometryExtractionFilter filter = ExtractionFilter;
            ContourNormalizationOptions options = BuildNormalizationOptions();
            Collider2DSourceAdapter adapter = GetOrCreateAdapter();

            adapter.ExtractFromHierarchy(
                transform,
                _includeChildren,
                AreaId,
                _defaultEdgePolicy,
                filter,
                options,
                destination,
                diagnostics,
                extractInLocalSpace: IsDynamicIsland);

            return destination.Count;
        }

        /// <summary>
        /// Computes the deterministic 128-bit input hash for the current colliders, configured
        /// <see cref="AgentTypes"/>, settings, and gravity.
        /// </summary>
        /// <param name="profileHashes">
        /// Optional explicit agent profile digests; when empty, hashes are collected from <see cref="AgentTypes"/>
        /// (or <see cref="AgentProfile.DefaultGroundWalker"/> if none are assigned).
        /// </param>
        /// <returns>Deterministic <see cref="BakeHash128"/> independent of Unity instance IDs.</returns>
        public BakeHash128 ComputeCurrentSourceHash(ReadOnlySpan<BakeHash128> profileHashes = default)
        {
            GeometryExtractionFilter filter = ExtractionFilter;
            ContourNormalizationOptions options = BuildNormalizationOptions();
            Collider2DSourceAdapter adapter = GetOrCreateAdapter();
            ReadOnlySpan<BakeHash128> effectiveHashes = profileHashes.IsEmpty
                ? GatherConfiguredProfileHashes()
                : profileHashes;
            CollectRawLinks(_rawLinkScratch);

            return adapter.ComputeSourceInputHashFromHierarchy(
                transform,
                _includeChildren,
                AreaId,
                _defaultEdgePolicy,
                filter,
                options,
                EffectiveGravityDirection,
                effectiveHashes,
                _rawLinkScratch,
                isLocalSpace: IsDynamicIsland);
        }

        /// <summary>
        /// Performs a complete static extraction and builds a versioned, content-hashed
        /// <see cref="BakedSurfaceData"/> payload including baked per-profile <see cref="SurfaceGraph"/>
        /// variants for <see cref="AgentTypes"/> (see ADR-004 and ADR-005).
        /// </summary>
        /// <param name="diagnostics">Optional buffer cleared and populated with bake-time diagnostics.</param>
        /// <param name="profileHashes">
        /// Optional explicit profile digests; when empty, digests are gathered from <see cref="AgentTypes"/>.
        /// </param>
        /// <returns>
        /// A newly built <see cref="BakedSurfaceData"/> payload ready for <see cref="NavigationBakeAsset2D"/>.
        /// </returns>
        public BakedSurfaceData BuildBakedData(
            List<GeometryDiagnostic> diagnostics = null,
            ReadOnlySpan<BakeHash128> profileHashes = default)
        {
            GeometryExtractionFilter filter = ExtractionFilter;
            ContourNormalizationOptions options = BuildNormalizationOptions();
            Vector2 gravity = EffectiveGravityDirection;
            Collider2DSourceAdapter adapter = GetOrCreateAdapter();
            ReadOnlySpan<BakeHash128> effectiveHashes = profileHashes.IsEmpty
                ? GatherConfiguredProfileHashes()
                : profileHashes;
            CollectRawLinks(_rawLinkScratch);

            bool isLocalSpace = IsDynamicIsland;
            adapter.ExtractForBakeFromHierarchy(
                transform,
                _includeChildren,
                AreaId,
                _defaultEdgePolicy,
                filter,
                options,
                gravity,
                effectiveHashes,
                _bakeSpanScratch,
                _bakeSourceScratch,
                diagnostics,
                out BakeHash128 sourceInputHash,
                _rawLinkScratch,
                isLocalSpace: isLocalSpace);

            BuildBakedGraphVariants(_bakeSpanScratch, _rawLinkScratch, gravity, _bakeVariantScratch);

            int diagnosticCount = diagnostics != null ? diagnostics.Count : 0;
            return BakedSurfaceData.CreateFromLists(
                _bakeSpanScratch,
                _bakeSourceScratch,
                sourceInputHash,
                gravity,
                options,
                diagnosticCount,
                _bakeVariantScratch,
                isLocalSpace: isLocalSpace);
        }

        /// <summary>
        /// Copies spans from <see cref="BakedAsset"/> into <paramref name="destination"/> if
        /// <see cref="HasValidBake"/> is <c>true</c>; otherwise clears <paramref name="destination"/>.
        /// </summary>
        /// <param name="destination">Reusable target list cleared and populated with baked spans.</param>
        /// <returns>Number of baked spans copied, or <c>0</c> if no valid bake is linked.</returns>
        /// <exception cref="ArgumentNullException">
        /// Thrown when <paramref name="destination"/> is <c>null</c>.
        /// </exception>
        public int CopyBakedSpansTo(List<DirectedSurfaceSpan> destination)
        {
            if (destination == null)
            {
                throw new ArgumentNullException(nameof(destination));
            }

            if (!HasValidBake)
            {
                destination.Clear();
                return 0;
            }

            return _bakedAsset.CopySpansTo(destination);
        }

        private ReadOnlySpan<BakeHash128> GatherConfiguredProfileHashes()
        {
            int count = 0;
            if (_agentTypes != null)
            {
                for (int i = 0; i < _agentTypes.Length; i++)
                {
                    NavigationAgentType2D agentType = _agentTypes[i];
                    if (agentType == null)
                    {
                        continue;
                    }

                    BakeHash128 hash = agentType.BakeProfileHash;
                    if (ContainsHash(_profileHashScratch, count, hash))
                    {
                        continue;
                    }

                    EnsureProfileHashCapacity(count + 1);
                    _profileHashScratch[count++] = hash;
                }
            }

            if (count == 0)
            {
                EnsureProfileHashCapacity(1);
                _profileHashScratch[0] = AgentProfile.DefaultGroundWalker.ComputeBakeProfileHash();
                count = 1;
            }

            return _profileHashScratch.AsSpan(0, count);
        }

        private void BuildBakedGraphVariants(
            List<DirectedSurfaceSpan> spans,
            List<RawOffMeshLink2D> links,
            Vector2 gravity,
            List<BakedGraphVariantData> destination)
        {
            destination.Clear();
            SurfaceGraphBuilder builder = GetOrCreateGraphBuilder();
            bool addedAny = false;

            if (_agentTypes != null)
            {
                for (int i = 0; i < _agentTypes.Length; i++)
                {
                    NavigationAgentType2D agentType = _agentTypes[i];
                    if (agentType == null)
                    {
                        continue;
                    }

                    BakeHash128 hash = agentType.BakeProfileHash;
                    if (ContainsVariantHash(destination, hash))
                    {
                        continue;
                    }

                    AgentProfile profile = agentType.ToCoreProfile();
                    SurfaceGraph graph = builder.BuildFromLists(spans, links, profile, gravity);
                    string profileName = string.IsNullOrEmpty(agentType.name) ? DefaultProfileName : agentType.name;
                    destination.Add(BakedGraphVariantData.FromSurfaceGraph(profileName, graph));
                    addedAny = true;
                }
            }

            if (!addedAny)
            {
                SurfaceGraph defaultGraph = builder.BuildFromLists(
                    spans,
                    links,
                    AgentProfile.DefaultGroundWalker,
                    gravity);
                destination.Add(BakedGraphVariantData.FromSurfaceGraph(DefaultProfileName, defaultGraph));
            }
        }

        private Collider2DSourceAdapter GetOrCreateAdapter()
        {
            if (_sourceAdapter == null)
            {
                _sourceAdapter = new Collider2DSourceAdapter();
            }

            return _sourceAdapter;
        }

        private SurfaceGraphBuilder GetOrCreateGraphBuilder()
        {
            if (_graphBuilder == null)
            {
                _graphBuilder = new SurfaceGraphBuilder();
            }

            return _graphBuilder;
        }

        private void EnsureProfileHashCapacity(int required)
        {
            if (_profileHashScratch.Length >= required)
            {
                return;
            }

            int newSize = Math.Max(_profileHashScratch.Length * 2, required);
            Array.Resize(ref _profileHashScratch, newSize);
        }

        private ContourNormalizationOptions BuildNormalizationOptions()
        {
            float mergeEpsilon = SanitizeNonNegative(
                _vertexMergeEpsilon,
                ContourNormalizationOptions.DefaultVertexMergeEpsilon);
            float minEdgeLength = SanitizePositive(
                _minEdgeLength,
                ContourNormalizationOptions.DefaultMinEdgeLength);
            float minContourArea = SanitizeNonNegative(
                _minContourArea,
                ContourNormalizationOptions.DefaultMinContourArea);
            float maxCollinearDeviation = SanitizeNonNegative(
                _maxCollinearDeviation,
                ContourNormalizationOptions.DefaultMaxCollinearDeviation);

            return new ContourNormalizationOptions(
                mergeEpsilon,
                minEdgeLength,
                minContourArea,
                maxCollinearDeviation,
                _detectSelfIntersections);
        }

        private static bool ContainsHash(BakeHash128[] buffer, int count, BakeHash128 target)
        {
            for (int i = 0; i < count; i++)
            {
                if (buffer[i].Equals(target))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool ContainsVariantHash(List<BakedGraphVariantData> variants, BakeHash128 target)
        {
            for (int i = 0; i < variants.Count; i++)
            {
                if (variants[i].ProfileHash.Equals(target))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsValidDirection(Vector2 vector)
        {
            if (float.IsNaN(vector.x) || float.IsInfinity(vector.x)
                || float.IsNaN(vector.y) || float.IsInfinity(vector.y))
            {
                return false;
            }

            return vector.sqrMagnitude > SurfaceOrientationMath.MinVectorLengthSquared;
        }

        private static float SanitizeNonNegative(float value, float fallback)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return fallback;
            }

            return value < 0f ? 0f : value;
        }

        private static float SanitizePositive(float value, float fallback)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return fallback;
            }

            return value < MinAllowedEdgeLength ? MinAllowedEdgeLength : value;
        }
    }
}
