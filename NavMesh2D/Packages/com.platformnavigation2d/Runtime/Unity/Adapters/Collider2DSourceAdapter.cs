// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Translates Unity 2D colliders into pure Core geometry descriptors without geometric logic.

using System;
using System.Collections.Generic;
using UnityEngine;
using PlatformNavigation2D.Core.Geometry;

namespace PlatformNavigation2D.Unity.Adapters
{
    /// <summary>
    /// Thin Unity-to-Core adapter that reads <see cref="BoxCollider2D"/> and
    /// <see cref="PolygonCollider2D"/> components into pure <see cref="RawBoxSource2D"/> and
    /// <see cref="RawContourSource2D"/> descriptors for <see cref="GeometryExtractor2D"/> (see ADR-001).
    /// </summary>
    /// <remarks>
    /// Reuses internal scratch buffers across extraction calls to minimize steady-state GC
    /// allocations and is therefore not thread-safe. All filtering, transform validation,
    /// winding recovery, and normalization are delegated to <see cref="GeometryExtractor2D"/>.
    /// </remarks>
    public sealed class Collider2DSourceAdapter
    {
        private const int InitialVertexPoolCapacity = 256;

        private readonly GeometryExtractor2D _extractor;
        private readonly List<RawBoxSource2D> _boxSources = new List<RawBoxSource2D>();
        private readonly List<PendingContourPath> _pendingContours = new List<PendingContourPath>();
        private readonly List<RawContourSource2D> _contourSources = new List<RawContourSource2D>();
        private readonly List<Vector2> _pathScratch = new List<Vector2>();
        private readonly List<Collider2D> _colliderScratch = new List<Collider2D>();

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
        /// <see cref="Collider2D"/> components under a Unity <see cref="Transform"/> hierarchy.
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
            if (root == null)
            {
                throw new ArgumentNullException(nameof(root));
            }

            if (destination == null)
            {
                throw new ArgumentNullException(nameof(destination));
            }

            CollectHierarchyColliders(root, includeChildren, filter.IncludeDisabled, _colliderScratch);
            ExtractFromColliders(_colliderScratch, areaId, filter, normalizationOptions, destination, diagnostics);
        }

        /// <summary>
        /// Extracts normalized <see cref="DirectedSurfaceSpan"/> records from an explicit list of
        /// Unity <see cref="Collider2D"/> components.
        /// </summary>
        /// <param name="colliders">Input collider list; <c>null</c> entries and unsupported types are skipped.</param>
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
            if (colliders == null)
            {
                throw new ArgumentNullException(nameof(colliders));
            }

            if (destination == null)
            {
                throw new ArgumentNullException(nameof(destination));
            }

            ResetBuffers();
            CollectRawSources(colliders, areaId);
            MaterializeContourSlices();

            _extractor.Extract(
                _boxSources,
                _contourSources,
                filter,
                normalizationOptions,
                destination,
                diagnostics);
        }

        private void ResetBuffers()
        {
            _boxSources.Clear();
            _pendingContours.Clear();
            _contourSources.Clear();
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

        private void CollectRawSources(IReadOnlyList<Collider2D> colliders, byte areaId)
        {
            for (int i = 0; i < colliders.Count; i++)
            {
                Collider2D collider = colliders[i];
                if (collider == null)
                {
                    continue;
                }

                if (collider is BoxCollider2D boxCollider)
                {
                    AppendBoxSource(boxCollider, areaId);
                }
                else if (collider is PolygonCollider2D polygonCollider)
                {
                    AppendPolygonSources(polygonCollider, areaId);
                }
            }
        }

        private void AppendBoxSource(BoxCollider2D box, byte areaId)
        {
            GameObject owner = box.gameObject;
            bool isEnabled = box.enabled && owner.activeInHierarchy;

            _boxSources.Add(new RawBoxSource2D(
                sourceId: box.GetInstanceID(),
                size: box.size,
                offset: box.offset,
                localToWorld: box.transform.localToWorldMatrix,
                areaId: areaId,
                isEnabled: isEnabled,
                isTrigger: box.isTrigger,
                layer: owner.layer,
                effector: OneWayEffectorInfo.None,
                baseFlags: SurfaceSpanFlags.None,
                edgeRadius: box.edgeRadius));
        }

        private void AppendPolygonSources(PolygonCollider2D polygon, byte areaId)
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

                int vertexStart = ReserveVertices(vertexCount);
                for (int v = 0; v < vertexCount; v++)
                {
                    _vertexPool[vertexStart + v] = _pathScratch[v];
                }

                _pendingContours.Add(new PendingContourPath(
                    sourceId,
                    areaId,
                    offset,
                    localToWorld,
                    isEnabled,
                    isTrigger,
                    layer,
                    vertexStart,
                    vertexCount));
            }
        }

        private void MaterializeContourSlices()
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
                    effector: OneWayEffectorInfo.None,
                    baseFlags: SurfaceSpanFlags.None));
            }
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

        private readonly struct PendingContourPath
        {
            public int SourceId { get; }
            public byte AreaId { get; }
            public Vector2 Offset { get; }
            public Matrix4x4 LocalToWorld { get; }
            public bool IsEnabled { get; }
            public bool IsTrigger { get; }
            public int Layer { get; }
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
                VertexStart = vertexStart;
                VertexCount = vertexCount;
            }
        }
    }
}
