// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Translates Unity 2D colliders into pure Core geometry descriptors without geometric logic.

using System;
using System.Collections.Generic;
using UnityEngine;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Core.Serialization;
using PlatformNavigation2D.Unity.Components;

namespace PlatformNavigation2D.Unity.Adapters
{
    /// <summary>
    /// Thin Unity-to-Core adapter that reads <see cref="BoxCollider2D"/>,
    /// <see cref="PolygonCollider2D"/>, <see cref="EdgeCollider2D"/>, and
    /// <see cref="CompositeCollider2D"/> components (including <see cref="PlatformEffector2D"/>
    /// metadata) into pure Core descriptors for <see cref="GeometryExtractor2D"/> (see ADR-001, ADR-004).
    /// </summary>
    /// <remarks>
    /// Reuses internal scratch buffers across calls to minimize steady-state GC allocations and is
    /// therefore not thread-safe. Colliders absorbed into a <see cref="CompositeCollider2D"/> are
    /// skipped via Unity 6 <c>composite</c>/<c>compositeOperation</c> properties to prevent duplicate
    /// contours without triggering obsolete API warnings.
    /// </remarks>
    public sealed class Collider2DSourceAdapter
    {
        private const int InitialVertexPoolCapacity = 256;

        private const string UnsupportedColliderMessage =
            "Collider type is not directly supported; wrap TilemapCollider2D with CompositeCollider2D "
            + "or use BoxCollider2D, PolygonCollider2D, EdgeCollider2D, or CompositeCollider2D.";

        private static readonly Comparison<GeometryDiagnostic> DiagnosticComparison = CompareDiagnostics;

        private readonly GeometryExtractor2D _extractor;
        private readonly List<RawBoxSource2D> _boxSources = new List<RawBoxSource2D>();
        private readonly List<PendingContourPath> _pendingContours = new List<PendingContourPath>();
        private readonly List<RawContourSource2D> _contourSources = new List<RawContourSource2D>();
        private readonly List<PendingEdgePath> _pendingEdges = new List<PendingEdgePath>();
        private readonly List<RawEdgeSource2D> _edgeSources = new List<RawEdgeSource2D>();
        private readonly List<Vector2> _pathScratch = new List<Vector2>();
        private readonly List<Collider2D> _colliderScratch = new List<Collider2D>();
        private readonly List<GeometryDiagnostic> _adapterDiagnostics = new List<GeometryDiagnostic>();
        private readonly List<SourceMetadata> _collectedMetadata = new List<SourceMetadata>();
        private readonly List<BakedSourceRecord> _sourceRecordsScratch = new List<BakedSourceRecord>();
        private readonly Dictionary<int, int> _sourceRecordIndexById = new Dictionary<int, int>();

        private Vector2[] _vertexPool = new Vector2[InitialVertexPoolCapacity];
        private int _vertexPoolCount;

        /// <summary>
        /// Initializes a new <see cref="Collider2DSourceAdapter"/>.
        /// </summary>
        /// <param name="extractor">
        /// Optional pure <see cref="GeometryExtractor2D"/> instance; a default instance is created if omitted.
        /// </param>
        public Collider2DSourceAdapter(GeometryExtractor2D extractor = null)
        {
            _extractor = extractor ?? new GeometryExtractor2D();
        }

        /// <summary>
        /// Extracts normalized <see cref="DirectedSurfaceSpan"/> records from all supported
        /// <see cref="Collider2D"/> components under a Unity <see cref="Transform"/> hierarchy using
        /// <see cref="EdgeSurfacePolicy.BothSides"/> for open chains.
        /// </summary>
        /// <param name="root">Root transform whose colliders are collected.</param>
        /// <param name="includeChildren">
        /// When <c>true</c>, collects colliders from <paramref name="root"/> and all descendants;
        /// otherwise only components directly on <paramref name="root"/>.
        /// </param>
        /// <param name="areaId">Navigation area index in <c>[0, 31]</c> assigned to extracted spans.</param>
        /// <param name="filter">Layer, trigger, and enabled inclusion filter evaluated by Core.</param>
        /// <param name="normalizationOptions">Contour cleanup and simplification tolerances.</param>
        /// <param name="destination">Output buffer cleared and populated with dense-ID spans.</param>
        /// <param name="diagnostics">Optional output buffer cleared and populated with sorted diagnostics.</param>
        /// <exception cref="ArgumentNullException">
        /// Thrown when <paramref name="root"/> or <paramref name="destination"/> is <c>null</c>.
        /// </exception>
        public void ExtractFromHierarchy(
            Transform root,
            bool includeChildren,
            byte areaId,
            in GeometryExtractionFilter filter,
            in ContourNormalizationOptions normalizationOptions,
            List<DirectedSurfaceSpan> destination,
            List<GeometryDiagnostic> diagnostics = null)
        {
            ExtractFromHierarchy(
                root,
                includeChildren,
                areaId,
                EdgeSurfacePolicy.BothSides,
                filter,
                normalizationOptions,
                destination,
                diagnostics);
        }

        /// <summary>
        /// Extracts normalized <see cref="DirectedSurfaceSpan"/> records from all supported
        /// <see cref="Collider2D"/> components under a Unity <see cref="Transform"/> hierarchy.
        /// </summary>
        /// <param name="root">Root transform whose colliders are collected.</param>
        /// <param name="includeChildren">
        /// When <c>true</c>, collects colliders from <paramref name="root"/> and all descendants;
        /// otherwise only components directly on <paramref name="root"/>.
        /// </param>
        /// <param name="areaId">Navigation area index in <c>[0, 31]</c> assigned to extracted spans.</param>
        /// <param name="defaultEdgePolicy">
        /// Side emission policy applied to <see cref="EdgeCollider2D"/> sources.
        /// </param>
        /// <param name="filter">Layer, trigger, and enabled inclusion filter evaluated by Core.</param>
        /// <param name="normalizationOptions">Contour cleanup and simplification tolerances.</param>
        /// <param name="destination">Output buffer cleared and populated with dense-ID spans.</param>
        /// <param name="diagnostics">Optional output buffer cleared and populated with sorted diagnostics.</param>
        /// <exception cref="ArgumentNullException">
        /// Thrown when <paramref name="root"/> or <paramref name="destination"/> is <c>null</c>.
        /// </exception>
        public void ExtractFromHierarchy(
            Transform root,
            bool includeChildren,
            byte areaId,
            EdgeSurfacePolicy defaultEdgePolicy,
            in GeometryExtractionFilter filter,
            in ContourNormalizationOptions normalizationOptions,
            List<DirectedSurfaceSpan> destination,
            List<GeometryDiagnostic> diagnostics = null)
        {
            if (root == null)
            {
                throw new ArgumentNullException(nameof(root));
            }

            if (destination == null)
            {
                throw new ArgumentNullException(nameof(destination));
            }

            CollectHierarchyColliders(root, includeChildren, filter.IncludeDisabled, _colliderScratch);
            ExtractFromColliders(
                _colliderScratch,
                areaId,
                defaultEdgePolicy,
                filter,
                normalizationOptions,
                destination,
                diagnostics);
        }

        /// <summary>
        /// Extracts normalized <see cref="DirectedSurfaceSpan"/> records from an explicit list of
        /// Unity <see cref="Collider2D"/> components using <see cref="EdgeSurfacePolicy.BothSides"/>
        /// for open chains.
        /// </summary>
        /// <param name="colliders">Input collider list; <c>null</c> and composite-absorbed entries are skipped.</param>
        /// <param name="areaId">Navigation area index in <c>[0, 31]</c> assigned to extracted spans.</param>
        /// <param name="filter">Layer, trigger, and enabled inclusion filter evaluated by Core.</param>
        /// <param name="normalizationOptions">Contour cleanup and simplification tolerances.</param>
        /// <param name="destination">Output buffer cleared and populated with dense-ID spans.</param>
        /// <param name="diagnostics">Optional output buffer cleared and populated with sorted diagnostics.</param>
        /// <exception cref="ArgumentNullException">
        /// Thrown when <paramref name="colliders"/> or <paramref name="destination"/> is <c>null</c>.
        /// </exception>
        public void ExtractFromColliders(
            IReadOnlyList<Collider2D> colliders,
            byte areaId,
            in GeometryExtractionFilter filter,
            in ContourNormalizationOptions normalizationOptions,
            List<DirectedSurfaceSpan> destination,
            List<GeometryDiagnostic> diagnostics = null)
        {
            ExtractFromColliders(
                colliders,
                areaId,
                EdgeSurfacePolicy.BothSides,
                filter,
                normalizationOptions,
                destination,
                diagnostics);
        }

        /// <summary>
        /// Extracts normalized <see cref="DirectedSurfaceSpan"/> records from an explicit list of
        /// Unity <see cref="Collider2D"/> components.
        /// </summary>
        /// <param name="colliders">Input collider list; <c>null</c> and composite-absorbed entries are skipped.</param>
        /// <param name="areaId">Navigation area index in <c>[0, 31]</c> assigned to extracted spans.</param>
        /// <param name="defaultEdgePolicy">
        /// Side emission policy applied to <see cref="EdgeCollider2D"/> sources.
        /// </param>
        /// <param name="filter">Layer, trigger, and enabled inclusion filter evaluated by Core.</param>
        /// <param name="normalizationOptions">Contour cleanup and simplification tolerances.</param>
        /// <param name="destination">Output buffer cleared and populated with dense-ID spans.</param>
        /// <param name="diagnostics">Optional output buffer cleared and populated with sorted diagnostics.</param>
        /// <exception cref="ArgumentNullException">
        /// Thrown when <paramref name="colliders"/> or <paramref name="destination"/> is <c>null</c>.
        /// </exception>
        public void ExtractFromColliders(
            IReadOnlyList<Collider2D> colliders,
            byte areaId,
            EdgeSurfacePolicy defaultEdgePolicy,
            in GeometryExtractionFilter filter,
            in ContourNormalizationOptions normalizationOptions,
            List<DirectedSurfaceSpan> destination,
            List<GeometryDiagnostic> diagnostics = null)
        {
            if (colliders == null)
            {
                throw new ArgumentNullException(nameof(colliders));
            }

            if (destination == null)
            {
                throw new ArgumentNullException(nameof(destination));
            }

            bool collectDiagnostics = diagnostics != null;
            PrepareRawSources(
                colliders,
                areaId,
                defaultEdgePolicy,
                filter,
                collectDiagnostics,
                collectMetadata: false);

            _extractor.ExtractFromLists(
                _boxSources,
                _contourSources,
                _edgeSources,
                filter,
                normalizationOptions,
                destination,
                diagnostics);

            MergeAdapterDiagnostics(diagnostics);
        }

        /// <summary>
        /// Computes the deterministic 128-bit <see cref="BakeHash128"/> for all supported colliders under
        /// <paramref name="root"/> and the specified bake configuration (see ADR-004 section 3.2.2).
        /// </summary>
        /// <param name="root">Root transform whose colliders are hashed.</param>
        /// <param name="includeChildren">Whether descendant transforms are scanned.</param>
        /// <param name="areaId">Navigation area index in <c>[0, 31]</c>.</param>
        /// <param name="defaultEdgePolicy">
        /// Side emission policy applied to <see cref="EdgeCollider2D"/> sources.
        /// </param>
        /// <param name="filter">Layer, trigger, and enabled inclusion filter.</param>
        /// <param name="normalizationOptions">Contour normalization tolerances.</param>
        /// <param name="gravityDirection">Global world-space gravity direction.</param>
        /// <param name="profileHashes">Optional agent profile digests.</param>
        /// <returns>Deterministic 128-bit source input digest independent of <c>GetInstanceID()</c>.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="root"/> is <c>null</c>.</exception>
        public BakeHash128 ComputeSourceInputHashFromHierarchy(
            Transform root,
            bool includeChildren,
            byte areaId,
            EdgeSurfacePolicy defaultEdgePolicy,
            in GeometryExtractionFilter filter,
            in ContourNormalizationOptions normalizationOptions,
            Vector2 gravityDirection,
            ReadOnlySpan<BakeHash128> profileHashes = default,
            IReadOnlyList<RawOffMeshLink2D> links = null)
        {
            if (root == null)
            {
                throw new ArgumentNullException(nameof(root));
            }

            CollectHierarchyColliders(root, includeChildren, filter.IncludeDisabled, _colliderScratch);
            PrepareRawSources(
                _colliderScratch,
                areaId,
                defaultEdgePolicy,
                filter,
                collectDiagnostics: false,
                collectMetadata: false);

            return BakeHashCalculator.ComputeSourceInputHashFromLists(
                _boxSources,
                _contourSources,
                _edgeSources,
                links,
                filter,
                normalizationOptions,
                gravityDirection,
                profileHashes);
        }

        /// <summary>
        /// Extracts spans, computes deterministic source and content hashes, and constructs a versioned
        /// <see cref="BakedSurfaceData"/> payload from a Unity <see cref="Transform"/> hierarchy.
        /// </summary>
        /// <param name="root">Root transform whose colliders are baked.</param>
        /// <param name="includeChildren">Whether descendant transforms are scanned.</param>
        /// <param name="areaId">Navigation area index in <c>[0, 31]</c>.</param>
        /// <param name="defaultEdgePolicy">
        /// Side emission policy applied to <see cref="EdgeCollider2D"/> sources.
        /// </param>
        /// <param name="filter">Layer, trigger, and enabled inclusion filter.</param>
        /// <param name="normalizationOptions">Contour normalization tolerances.</param>
        /// <param name="gravityDirection">Global world-space gravity direction.</param>
        /// <param name="extractedSpansBuffer">Reusable buffer cleared and populated with extracted spans.</param>
        /// <param name="diagnostics">Optional buffer cleared and populated with extraction diagnostics.</param>
        /// <param name="profileHashes">Optional agent profile digests.</param>
        /// <returns>
        /// A validated <see cref="BakedSurfaceData"/> payload stamped with <see cref="BakeFormatVersion.Current"/>.
        /// </returns>
        /// <exception cref="ArgumentNullException">
        /// Thrown when <paramref name="root"/> or <paramref name="extractedSpansBuffer"/> is <c>null</c>.
        /// </exception>
        public BakedSurfaceData BuildBakedDataFromHierarchy(
            Transform root,
            bool includeChildren,
            byte areaId,
            EdgeSurfacePolicy defaultEdgePolicy,
            in GeometryExtractionFilter filter,
            in ContourNormalizationOptions normalizationOptions,
            Vector2 gravityDirection,
            List<DirectedSurfaceSpan> extractedSpansBuffer,
            List<GeometryDiagnostic> diagnostics = null,
            ReadOnlySpan<BakeHash128> profileHashes = default)
        {
            ExtractForBakeFromHierarchy(
                root,
                includeChildren,
                areaId,
                defaultEdgePolicy,
                filter,
                normalizationOptions,
                gravityDirection,
                profileHashes,
                extractedSpansBuffer,
                _sourceRecordsScratch,
                diagnostics,
                out BakeHash128 sourceInputHash);

            int diagnosticCount = diagnostics != null ? diagnostics.Count : 0;
            return BakedSurfaceData.CreateFromLists(
                extractedSpansBuffer,
                _sourceRecordsScratch,
                sourceInputHash,
                gravityDirection,
                normalizationOptions,
                diagnosticCount);
        }

        /// <summary>
        /// Collects colliders under <paramref name="root"/>, computes the deterministic source input hash,
        /// extracts normalized spans, and populates per-source metadata records ready for baking
        /// <see cref="BakedSurfaceData"/> (including optional per-profile graph variants).
        /// </summary>
        /// <param name="root">Root transform whose colliders are collected.</param>
        /// <param name="includeChildren">Whether descendant transforms are scanned.</param>
        /// <param name="areaId">Navigation area index in <c>[0, 31]</c>.</param>
        /// <param name="defaultEdgePolicy">
        /// Side emission policy applied to <see cref="EdgeCollider2D"/> sources.
        /// </param>
        /// <param name="filter">Layer, trigger, and enabled inclusion filter.</param>
        /// <param name="normalizationOptions">Contour normalization tolerances.</param>
        /// <param name="gravityDirection">Global world-space gravity direction.</param>
        /// <param name="profileHashes">
        /// Structural profile hashes included in <paramref name="sourceInputHash"/>.
        /// </param>
        /// <param name="spansDestination">Output buffer cleared and populated with extracted spans.</param>
        /// <param name="sourceRecordsDestination">
        /// Output buffer cleared and populated with source summary records.
        /// </param>
        /// <param name="diagnostics">Optional buffer cleared and populated with extraction diagnostics.</param>
        /// <param name="sourceInputHash">Deterministic 128-bit source input hash for stale-bake tracking.</param>
        /// <exception cref="ArgumentNullException">
        /// Thrown when <paramref name="root"/>, <paramref name="spansDestination"/>, or
        /// <paramref name="sourceRecordsDestination"/> is <c>null</c>.
        /// </exception>
        public void ExtractForBakeFromHierarchy(
            Transform root,
            bool includeChildren,
            byte areaId,
            EdgeSurfacePolicy defaultEdgePolicy,
            in GeometryExtractionFilter filter,
            in ContourNormalizationOptions normalizationOptions,
            Vector2 gravityDirection,
            ReadOnlySpan<BakeHash128> profileHashes,
            List<DirectedSurfaceSpan> spansDestination,
            List<BakedSourceRecord> sourceRecordsDestination,
            List<GeometryDiagnostic> diagnostics,
            out BakeHash128 sourceInputHash,
            IReadOnlyList<RawOffMeshLink2D> links = null)
        {
            if (root == null)
            {
                throw new ArgumentNullException(nameof(root));
            }

            if (spansDestination == null)
            {
                throw new ArgumentNullException(nameof(spansDestination));
            }

            if (sourceRecordsDestination == null)
            {
                throw new ArgumentNullException(nameof(sourceRecordsDestination));
            }

            CollectHierarchyColliders(root, includeChildren, filter.IncludeDisabled, _colliderScratch);
            bool collectDiagnostics = diagnostics != null;
            PrepareRawSources(
                _colliderScratch,
                areaId,
                defaultEdgePolicy,
                filter,
                collectDiagnostics,
                collectMetadata: true);

            sourceInputHash = BakeHashCalculator.ComputeSourceInputHashFromLists(
                _boxSources,
                _contourSources,
                _edgeSources,
                links,
                filter,
                normalizationOptions,
                gravityDirection,
                profileHashes);

            _extractor.ExtractFromLists(
                _boxSources,
                _contourSources,
                _edgeSources,
                filter,
                normalizationOptions,
                spansDestination,
                diagnostics);

            MergeAdapterDiagnostics(diagnostics);
            BuildBakedSourceRecords(spansDestination, sourceRecordsDestination);
        }

        private void PrepareRawSources(
            IReadOnlyList<Collider2D> colliders,
            byte areaId,
            EdgeSurfacePolicy defaultEdgePolicy,
            in GeometryExtractionFilter filter,
            bool collectDiagnostics,
            bool collectMetadata)
        {
            ResetBuffers();
            CollectRawSources(
                colliders,
                areaId,
                defaultEdgePolicy,
                filter,
                collectDiagnostics,
                collectMetadata);
            MaterializeVertexSlices();
        }

        private void ResetBuffers()
        {
            _boxSources.Clear();
            _pendingContours.Clear();
            _contourSources.Clear();
            _pendingEdges.Clear();
            _edgeSources.Clear();
            _adapterDiagnostics.Clear();
            _collectedMetadata.Clear();
            _sourceRecordsScratch.Clear();
            _sourceRecordIndexById.Clear();
            _vertexPoolCount = 0;
        }

        private static void CollectHierarchyColliders(
            Transform root,
            bool includeChildren,
            bool includeInactive,
            List<Collider2D> buffer)
        {
            buffer.Clear();

            if (includeChildren)
            {
                root.GetComponentsInChildren(includeInactive, buffer);
            }
            else
            {
                root.GetComponents(buffer);
            }
        }

        private void CollectRawSources(
            IReadOnlyList<Collider2D> colliders,
            byte areaId,
            EdgeSurfacePolicy defaultEdgePolicy,
            in GeometryExtractionFilter filter,
            bool collectDiagnostics,
            bool collectMetadata)
        {
            for (int i = 0; i < colliders.Count; i++)
            {
                Collider2D collider = colliders[i];
                if (collider == null || IsAbsorbedByComposite(collider))
                {
                    continue;
                }

                if (!TryResolveEffectiveAreaId(collider, areaId, out byte effectiveAreaId))
                {
                    continue;
                }

                if (collider is BoxCollider2D boxCollider)
                {
                    AppendBoxSource(boxCollider, effectiveAreaId, filter, collectMetadata);
                }
                else if (collider is PolygonCollider2D polygonCollider)
                {
                    AppendPolygonSources(polygonCollider, effectiveAreaId, filter, collectMetadata);
                }
                else if (collider is EdgeCollider2D edgeCollider)
                {
                    AppendEdgeSource(edgeCollider, effectiveAreaId, defaultEdgePolicy, filter, collectMetadata);
                }
                else if (collider is CompositeCollider2D compositeCollider)
                {
                    AppendCompositeSources(compositeCollider, effectiveAreaId, filter, collectMetadata);
                }
                else if (collectDiagnostics)
                {
                    ReportUnsupportedCollider(collider, filter);
                }
            }
        }

        private void AppendBoxSource(
            BoxCollider2D box,
            byte areaId,
            in GeometryExtractionFilter filter,
            bool collectMetadata)
        {
            GameObject owner = box.gameObject;
            int sourceId = box.GetInstanceID();
            bool isEnabled = box.enabled && owner.activeInHierarchy;
            bool isTrigger = box.isTrigger;
            int layer = owner.layer;

            _boxSources.Add(new RawBoxSource2D(
                sourceId: sourceId,
                size: box.size,
                offset: box.offset,
                localToWorld: box.transform.localToWorldMatrix,
                areaId: areaId,
                isEnabled: isEnabled,
                isTrigger: isTrigger,
                layer: layer,
                effector: ResolveOneWayEffector(box),
                baseFlags: SurfaceSpanFlags.None,
                edgeRadius: box.edgeRadius));

            if (collectMetadata && filter.ShouldInclude(isEnabled, isTrigger, layer))
            {
                RecordSourceMetadata(sourceId, owner.name, BakedSourceKind.Box, areaId);
            }
        }

        private void AppendPolygonSources(
            PolygonCollider2D polygon,
            byte areaId,
            in GeometryExtractionFilter filter,
            bool collectMetadata)
        {
            int pathCount = polygon.pathCount;
            if (pathCount <= 0)
            {
                return;
            }

            GameObject owner = polygon.gameObject;
            int sourceId = polygon.GetInstanceID();
            Vector2 offset = polygon.offset;
            Matrix4x4 localToWorld = polygon.transform.localToWorldMatrix;
            bool isEnabled = polygon.enabled && owner.activeInHierarchy;
            bool isTrigger = polygon.isTrigger;
            int layer = owner.layer;
            OneWayEffectorInfo effector = ResolveOneWayEffector(polygon);

            bool addedAnyPath = false;

            // Every path of a multi-path PolygonCollider2D shares the same SourceId so Core
            // resolves even-odd exterior/hole nesting per collider (see ADR-001).
            for (int pathIndex = 0; pathIndex < pathCount; pathIndex++)
            {
                _pathScratch.Clear();
                int vertexCount = polygon.GetPath(pathIndex, _pathScratch);
                if (vertexCount <= 0)
                {
                    continue;
                }

                int vertexStart = CopyScratchToPool(vertexCount);
                _pendingContours.Add(new PendingContourPath(
                    sourceId,
                    areaId,
                    offset,
                    localToWorld,
                    isEnabled,
                    isTrigger,
                    layer,
                    effector,
                    cancelSharedInternalEdges: false,
                    vertexStart,
                    vertexCount));
                addedAnyPath = true;
            }

            if (addedAnyPath && collectMetadata && filter.ShouldInclude(isEnabled, isTrigger, layer))
            {
                RecordSourceMetadata(sourceId, owner.name, BakedSourceKind.Polygon, areaId);
            }
        }

        private void AppendEdgeSource(
            EdgeCollider2D edge,
            byte areaId,
            EdgeSurfacePolicy defaultEdgePolicy,
            in GeometryExtractionFilter filter,
            bool collectMetadata)
        {
            _pathScratch.Clear();
            int pointCount = edge.GetPoints(_pathScratch);
            if (pointCount <= 0)
            {
                return;
            }

            GameObject owner = edge.gameObject;
            int sourceId = edge.GetInstanceID();
            bool isEnabled = edge.enabled && owner.activeInHierarchy;
            bool isTrigger = edge.isTrigger;
            int layer = owner.layer;

            int vertexStart = CopyScratchToPool(pointCount);
            _pendingEdges.Add(new PendingEdgePath(
                sourceId,
                areaId,
                defaultEdgePolicy,
                edge.offset,
                edge.transform.localToWorldMatrix,
                isEnabled,
                isTrigger,
                layer,
                ResolveOneWayEffector(edge),
                edge.edgeRadius,
                vertexStart,
                pointCount));

            if (collectMetadata && filter.ShouldInclude(isEnabled, isTrigger, layer))
            {
                RecordSourceMetadata(sourceId, owner.name, BakedSourceKind.Edge, areaId);
            }
        }

        private void AppendCompositeSources(
            CompositeCollider2D composite,
            byte areaId,
            in GeometryExtractionFilter filter,
            bool collectMetadata)
        {
            int pathCount = composite.pathCount;
            if (pathCount <= 0)
            {
                return;
            }

            GameObject owner = composite.gameObject;
            int sourceId = composite.GetInstanceID();
            Vector2 offset = composite.offset;
            Matrix4x4 localToWorld = composite.transform.localToWorldMatrix;
            bool isEnabled = composite.enabled && owner.activeInHierarchy;
            bool isTrigger = composite.isTrigger;
            int layer = owner.layer;
            OneWayEffectorInfo effector = ResolveOneWayEffector(composite);
            bool cancelSharedInternalEdges =
                composite.geometryType == CompositeCollider2D.GeometryType.Polygons;

            bool addedAnyPath = false;

            // Outlines paths use standard even-odd hole nesting; Polygons sub-paths also run
            // shared internal half-edge cancellation in Core (see ADR-004 section 3.1.2).
            for (int pathIndex = 0; pathIndex < pathCount; pathIndex++)
            {
                _pathScratch.Clear();
                int vertexCount = composite.GetPath(pathIndex, _pathScratch);
                if (vertexCount <= 0)
                {
                    continue;
                }

                int vertexStart = CopyScratchToPool(vertexCount);
                _pendingContours.Add(new PendingContourPath(
                    sourceId,
                    areaId,
                    offset,
                    localToWorld,
                    isEnabled,
                    isTrigger,
                    layer,
                    effector,
                    cancelSharedInternalEdges,
                    vertexStart,
                    vertexCount));
                addedAnyPath = true;
            }

            if (addedAnyPath && collectMetadata && filter.ShouldInclude(isEnabled, isTrigger, layer))
            {
                RecordSourceMetadata(sourceId, owner.name, BakedSourceKind.Composite, areaId);
            }
        }

        private void ReportUnsupportedCollider(Collider2D collider, in GeometryExtractionFilter filter)
        {
            GameObject owner = collider.gameObject;
            bool isEnabled = collider.enabled && owner.activeInHierarchy;
            if (!filter.ShouldInclude(isEnabled, collider.isTrigger, owner.layer))
            {
                return;
            }

            Vector3 position = collider.transform.position;
            _adapterDiagnostics.Add(new GeometryDiagnostic(
                GeometryDiagnosticCode.UnsupportedColliderType,
                GeometryDiagnosticSeverity.Warning,
                collider.GetInstanceID(),
                new Vector2(position.x, position.y),
                UnsupportedColliderMessage));
        }

        private void MaterializeVertexSlices()
        {
            // Materialize ReadOnlyMemory slices after all vertices are copied so pool resizes
            // never split slices across different backing arrays.
            for (int i = 0; i < _pendingContours.Count; i++)
            {
                PendingContourPath pending = _pendingContours[i];
                ReadOnlyMemory<Vector2> vertices = _vertexPool.AsMemory(
                    pending.VertexStart,
                    pending.VertexCount);

                _contourSources.Add(new RawContourSource2D(
                    sourceId: pending.SourceId,
                    localVertices: vertices,
                    offset: pending.Offset,
                    localToWorld: pending.LocalToWorld,
                    areaId: pending.AreaId,
                    kind: ContourKind.ClosedSolid,
                    edgePolicy: EdgeSurfacePolicy.BothSides,
                    isEnabled: pending.IsEnabled,
                    isTrigger: pending.IsTrigger,
                    layer: pending.Layer,
                    effector: pending.Effector,
                    baseFlags: SurfaceSpanFlags.None,
                    cancelSharedInternalEdges: pending.CancelSharedInternalEdges));
            }

            for (int i = 0; i < _pendingEdges.Count; i++)
            {
                PendingEdgePath pending = _pendingEdges[i];
                ReadOnlyMemory<Vector2> points = _vertexPool.AsMemory(
                    pending.VertexStart,
                    pending.VertexCount);

                _edgeSources.Add(new RawEdgeSource2D(
                    sourceId: pending.SourceId,
                    localPoints: points,
                    offset: pending.Offset,
                    localToWorld: pending.LocalToWorld,
                    areaId: pending.AreaId,
                    edgePolicy: pending.EdgePolicy,
                    isEnabled: pending.IsEnabled,
                    isTrigger: pending.IsTrigger,
                    layer: pending.Layer,
                    effector: pending.Effector,
                    baseFlags: SurfaceSpanFlags.None,
                    edgeRadius: pending.EdgeRadius));
            }
        }

        private void MergeAdapterDiagnostics(List<GeometryDiagnostic> diagnostics)
        {
            if (diagnostics == null || _adapterDiagnostics.Count == 0)
            {
                return;
            }

            for (int i = 0; i < _adapterDiagnostics.Count; i++)
            {
                diagnostics.Add(_adapterDiagnostics[i]);
            }

            if (diagnostics.Count > 1)
            {
                diagnostics.Sort(DiagnosticComparison);
            }
        }

        private void RecordSourceMetadata(int sourceId, string sourceName, BakedSourceKind kind, byte areaId)
        {
            if (_sourceRecordIndexById.ContainsKey(sourceId))
            {
                return;
            }

            _sourceRecordIndexById.Add(sourceId, _collectedMetadata.Count);
            _collectedMetadata.Add(new SourceMetadata(sourceId, sourceName, kind, areaId));
        }

        private void BuildBakedSourceRecords(
            List<DirectedSurfaceSpan> spans,
            List<BakedSourceRecord> destination)
        {
            destination.Clear();
            if (_collectedMetadata.Count == 0)
            {
                return;
            }

            int[] spanCounts = new int[_collectedMetadata.Count];
            Rect[] bounds = new Rect[_collectedMetadata.Count];

            for (int i = 0; i < spans.Count; i++)
            {
                DirectedSurfaceSpan span = spans[i];
                if (!_sourceRecordIndexById.TryGetValue(span.SourceId, out int metaIndex))
                {
                    continue;
                }

                bounds[metaIndex] = spanCounts[metaIndex] == 0
                    ? span.Bounds
                    : Encapsulate(bounds[metaIndex], span.Bounds);
                spanCounts[metaIndex]++;
            }

            for (int i = 0; i < _collectedMetadata.Count; i++)
            {
                SourceMetadata meta = _collectedMetadata[i];
                destination.Add(new BakedSourceRecord(
                    meta.SourceId,
                    meta.SourceName,
                    meta.Kind,
                    meta.AreaId,
                    spanCounts[i],
                    bounds[i]));
            }
        }

        private int CopyScratchToPool(int vertexCount)
        {
            int vertexStart = ReserveVertices(vertexCount);
            for (int v = 0; v < vertexCount; v++)
            {
                _vertexPool[vertexStart + v] = _pathScratch[v];
            }

            return vertexStart;
        }

        private int ReserveVertices(int count)
        {
            int start = _vertexPoolCount;
            int required = start + count;
            if (required > _vertexPool.Length)
            {
                int newCapacity = _vertexPool.Length * 2;
                while (newCapacity < required)
                {
                    newCapacity *= 2;
                }

                Array.Resize(ref _vertexPool, newCapacity);
            }

            _vertexPoolCount = required;
            return start;
        }

        private static bool TryResolveEffectiveAreaId(
            Collider2D collider,
            byte defaultAreaId,
            out byte effectiveAreaId)
        {
            effectiveAreaId = defaultAreaId;
            Transform current = collider.transform;
            bool isSelf = true;

            while (current != null)
            {
                if (current.TryGetComponent(out NavigationModifier2D modifier)
                    && modifier.enabled
                    && modifier.gameObject.activeInHierarchy
                    && (isSelf || modifier.ApplyToChildren))
                {
                    if (modifier.IgnoreFromNavigation)
                    {
                        return false;
                    }

                    if (modifier.OverrideArea)
                    {
                        effectiveAreaId = modifier.AreaId;
                    }

                    return true;
                }

                isSelf = false;
                current = current.parent;
            }

            return true;
        }

        private static bool IsAbsorbedByComposite(Collider2D collider)
        {
            if (collider is CompositeCollider2D)
            {
                return false;
            }

            // Use Unity 6 composite/compositeOperation APIs instead of obsolete usedByComposite (ADR-004).
            if (collider.composite != null)
            {
                return true;
            }

            return collider.compositeOperation != Collider2D.CompositeOperation.None
                && HasActiveCompositeInParents(collider.transform);
        }

        private static bool HasActiveCompositeInParents(Transform start)
        {
            Transform current = start;
            while (current != null)
            {
                if (current.TryGetComponent(out CompositeCollider2D composite)
                    && composite.enabled
                    && composite.gameObject.activeInHierarchy)
                {
                    return true;
                }

                current = current.parent;
            }

            return false;
        }

        private static OneWayEffectorInfo ResolveOneWayEffector(Collider2D collider)
        {
            if (!collider.usedByEffector)
            {
                return OneWayEffectorInfo.None;
            }

            if (!collider.TryGetComponent(out PlatformEffector2D effector)
                || !effector.enabled
                || !effector.useOneWay)
            {
                return OneWayEffectorInfo.None;
            }

            if (effector.useColliderMask && effector.colliderMask == 0)
            {
                return new OneWayEffectorInfo(true, Vector2.up, 0f);
            }

            Vector3 up3 = collider.transform.up;
            Vector2 baseUp = new Vector2(up3.x, up3.y);
            if (baseUp.sqrMagnitude <= SurfaceOrientationMath.MinVectorLengthSquared)
            {
                baseUp = Vector2.up;
            }
            else
            {
                baseUp.Normalize();
            }

            float radians = effector.rotationalOffset * Mathf.Deg2Rad;
            float cos = Mathf.Cos(radians);
            float sin = Mathf.Sin(radians);
            Vector2 allowedNormalWorld = new Vector2(
                (baseUp.x * cos) - (baseUp.y * sin),
                (baseUp.x * sin) + (baseUp.y * cos));

            return new OneWayEffectorInfo(true, allowedNormalWorld, effector.surfaceArc);
        }

        private static Rect Encapsulate(Rect a, Rect b)
        {
            return Rect.MinMaxRect(
                Mathf.Min(a.xMin, b.xMin),
                Mathf.Min(a.yMin, b.yMin),
                Mathf.Max(a.xMax, b.xMax),
                Mathf.Max(a.yMax, b.yMax));
        }

        private static int CompareDiagnostics(GeometryDiagnostic a, GeometryDiagnostic b)
        {
            int cmp = a.SourceId.CompareTo(b.SourceId);
            if (cmp != 0)
            {
                return cmp;
            }

            cmp = ((byte)a.Code).CompareTo((byte)b.Code);
            if (cmp != 0)
            {
                return cmp;
            }

            cmp = ((byte)a.Severity).CompareTo((byte)b.Severity);
            if (cmp != 0)
            {
                return cmp;
            }

            cmp = a.Position.x.CompareTo(b.Position.x);
            return cmp != 0 ? cmp : a.Position.y.CompareTo(b.Position.y);
        }

        private readonly struct PendingContourPath
        {
            public int SourceId { get; }
            public byte AreaId { get; }
            public Vector2 Offset { get; }
            public Matrix4x4 LocalToWorld { get; }
            public bool IsEnabled { get; }
            public bool IsTrigger { get; }
            public int Layer { get; }
            public OneWayEffectorInfo Effector { get; }
            public bool CancelSharedInternalEdges { get; }
            public int VertexStart { get; }
            public int VertexCount { get; }

            public PendingContourPath(
                int sourceId,
                byte areaId,
                Vector2 offset,
                Matrix4x4 localToWorld,
                bool isEnabled,
                bool isTrigger,
                int layer,
                OneWayEffectorInfo effector,
                bool cancelSharedInternalEdges,
                int vertexStart,
                int vertexCount)
            {
                SourceId = sourceId;
                AreaId = areaId;
                Offset = offset;
                LocalToWorld = localToWorld;
                IsEnabled = isEnabled;
                IsTrigger = isTrigger;
                Layer = layer;
                Effector = effector;
                CancelSharedInternalEdges = cancelSharedInternalEdges;
                VertexStart = vertexStart;
                VertexCount = vertexCount;
            }
        }

        private readonly struct PendingEdgePath
        {
            public int SourceId { get; }
            public byte AreaId { get; }
            public EdgeSurfacePolicy EdgePolicy { get; }
            public Vector2 Offset { get; }
            public Matrix4x4 LocalToWorld { get; }
            public bool IsEnabled { get; }
            public bool IsTrigger { get; }
            public int Layer { get; }
            public OneWayEffectorInfo Effector { get; }
            public float EdgeRadius { get; }
            public int VertexStart { get; }
            public int VertexCount { get; }

            public PendingEdgePath(
                int sourceId,
                byte areaId,
                EdgeSurfacePolicy edgePolicy,
                Vector2 offset,
                Matrix4x4 localToWorld,
                bool isEnabled,
                bool isTrigger,
                int layer,
                OneWayEffectorInfo effector,
                float edgeRadius,
                int vertexStart,
                int vertexCount)
            {
                SourceId = sourceId;
                AreaId = areaId;
                EdgePolicy = edgePolicy;
                Offset = offset;
                LocalToWorld = localToWorld;
                IsEnabled = isEnabled;
                IsTrigger = isTrigger;
                Layer = layer;
                Effector = effector;
                EdgeRadius = edgeRadius;
                VertexStart = vertexStart;
                VertexCount = vertexCount;
            }
        }

        private readonly struct SourceMetadata
        {
            public int SourceId { get; }
            public string SourceName { get; }
            public BakedSourceKind Kind { get; }
            public byte AreaId { get; }

            public SourceMetadata(int sourceId, string sourceName, BakedSourceKind kind, byte areaId)
            {
                SourceId = sourceId;
                SourceName = sourceName ?? string.Empty;
                Kind = kind;
                AreaId = areaId;
            }
        }
    }
}
