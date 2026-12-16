// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Configures 2D collider source collection, static bake state, and span extraction in Unity.

using System;
using System.Collections.Generic;
using UnityEngine;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Core.Serialization;
using PlatformNavigation2D.Unity.Adapters;
using PlatformNavigation2D.Unity.World;

namespace PlatformNavigation2D.Unity.Components
{
    /// <summary>
    /// Scene component defining a 2D navigation geometry source root for extracting normalized
    /// <see cref="DirectedSurfaceSpan"/> surfaces from Unity <see cref="BoxCollider2D"/>,
    /// <see cref="PolygonCollider2D"/>, <see cref="EdgeCollider2D"/>, and
    /// <see cref="CompositeCollider2D"/> colliders and tracking static bake staleness
    /// (see ADR-001, ADR-002, ADR-003, and ADR-004).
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

        [Header("Static Bake (ADR-004)")]
        [Tooltip("Optional ScriptableObject asset holding the serialized static navigation bake.")]
        [SerializeField] private NavigationBakeAsset2D _bakedAsset;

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
        private readonly List<DirectedSurfaceSpan> _extractedSpans = new List<DirectedSurfaceSpan>();
        private readonly List<GeometryDiagnostic> _diagnostics = new List<GeometryDiagnostic>();
        private readonly List<DirectedSurfaceSpan> _bakeSpanScratch = new List<DirectedSurfaceSpan>();
        private bool _hasExtractedSpans;

        /// <summary>
        /// Optional static bake asset linked to this navigation surface (see ADR-004 section 3.2.4).
        /// </summary>
        public NavigationBakeAsset2D BakedAsset
        {
            get => _bakedAsset;
            set => _bakedAsset = value;
        }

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
        /// Indicates whether the linked static bake is missing, invalid, or out of sync with the
        /// current scene colliders, settings, or gravity vector (see ADR-004 section 3.2.4).
        /// </summary>
        public bool IsBakeStale =>
            !HasValidBake
            || !_bakedAsset.SourceInputHash.Equals(ComputeCurrentSourceHash());

        private void OnValidate()
        {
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
                diagnostics);

            return destination.Count;
        }

        /// <summary>
        /// Computes the deterministic 128-bit input hash for the current colliders, settings, and gravity.
        /// </summary>
        /// <param name="profileHashes">Optional agent profile digests included in the hash (M2+).</param>
        /// <returns>Deterministic <see cref="BakeHash128"/> independent of Unity instance IDs.</returns>
        public BakeHash128 ComputeCurrentSourceHash(ReadOnlySpan<BakeHash128> profileHashes = default)
        {
            GeometryExtractionFilter filter = ExtractionFilter;
            ContourNormalizationOptions options = BuildNormalizationOptions();
            Collider2DSourceAdapter adapter = GetOrCreateAdapter();

            return adapter.ComputeSourceInputHashFromHierarchy(
                transform,
                _includeChildren,
                AreaId,
                _defaultEdgePolicy,
                filter,
                options,
                EffectiveGravityDirection,
                profileHashes);
        }

        /// <summary>
        /// Performs a complete static extraction and builds a versioned, content-hashed
        /// <see cref="BakedSurfaceData"/> payload ready for storage in <see cref="NavigationBakeAsset2D"/>.
        /// </summary>
        /// <param name="diagnostics">Optional buffer cleared and populated with bake-time diagnostics.</param>
        /// <param name="profileHashes">Optional agent profile digests included in the source input hash.</param>
        /// <returns>A newly built <see cref="BakedSurfaceData"/> payload.</returns>
        public BakedSurfaceData BuildBakedData(
            List<GeometryDiagnostic> diagnostics = null,
            ReadOnlySpan<BakeHash128> profileHashes = default)
        {
            GeometryExtractionFilter filter = ExtractionFilter;
            ContourNormalizationOptions options = BuildNormalizationOptions();
            Collider2DSourceAdapter adapter = GetOrCreateAdapter();

            return adapter.BuildBakedDataFromHierarchy(
                transform,
                _includeChildren,
                AreaId,
                _defaultEdgePolicy,
                filter,
                options,
                EffectiveGravityDirection,
                _bakeSpanScratch,
                diagnostics,
                profileHashes);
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

        private Collider2DSourceAdapter GetOrCreateAdapter()
        {
            if (_sourceAdapter == null)
            {
                _sourceAdapter = new Collider2DSourceAdapter();
            }

            return _sourceAdapter;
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
