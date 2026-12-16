// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Filters, transforms, validates, and normalizes raw 2D box and polygon sources into spans.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace PlatformNavigation2D.Core.Geometry
{
    /// <summary>
    /// Pure-C# geometry extraction pipeline converting <see cref="RawBoxSource2D"/> and
    /// <see cref="RawContourSource2D"/> descriptors into canonical <see cref="DirectedSurfaceSpan"/> records
    /// (see ADR-001 and ADR-002).
    /// </summary>
    /// <remarks>
    /// Reuses internal vertex and contour scratch buffers across calls to minimize steady-state GC
    /// allocations and is therefore not thread-safe. Create one instance per thread for parallel extraction.
    /// </remarks>
    public sealed class GeometryExtractor2D
    {
        /// <summary>
        /// Default minimum absolute 2D matrix determinant accepted before discarding a transform as singular.
        /// </summary>
        public const float DefaultMinDeterminantEpsilon = 1e-6f;

        /// <summary>
        /// Default threshold for detecting noticeable out-of-plane 3D tilt (<c>m20</c>/<c>m21</c>) in a 2D transform.
        /// </summary>
        public const float DefaultNonPlanarTiltEpsilon = 1e-3f;

        private const int InitialVertexPoolCapacity = 256;
        private const int BoxCornerCount = 4;

        private static readonly Comparison<GeometryDiagnostic> DiagnosticComparison = CompareDiagnostics;

        private readonly ContourNormalizer _normalizer;
        private readonly List<PendingContour> _pendingContours = new List<PendingContour>();
        private readonly List<ContourInput2D> _contourInputs = new List<ContourInput2D>();
        private readonly List<GeometryDiagnostic> _extractionDiagnostics = new List<GeometryDiagnostic>();
        private readonly List<GeometryDiagnostic> _normalizerDiagnostics = new List<GeometryDiagnostic>();

        private Vector2[] _transformedVertexPool = new Vector2[InitialVertexPoolCapacity];
        private int _transformedVertexCount;

        /// <summary>
        /// Minimum absolute 2D determinant required to accept a source transform.
        /// </summary>
        public float MinDeterminantEpsilon { get; }

        /// <summary>
        /// Threshold for emitting <see cref="GeometryDiagnosticCode.NonPlanarTransform"/> warnings.
        /// </summary>
        public float NonPlanarTiltEpsilon { get; }

        /// <summary>
        /// Initializes a new <see cref="GeometryExtractor2D"/> with configurable transform validation thresholds.
        /// </summary>
        /// <param name="minDeterminantEpsilon">Positive determinant threshold below which transforms are rejected.</param>
        /// <param name="nonPlanarTiltEpsilon">Non-negative Z-projection threshold for out-of-plane tilt warnings.</param>
        /// <param name="normalizer">Optional shared <see cref="ContourNormalizer"/> instance; created if omitted.</param>
        /// <exception cref="ArgumentOutOfRangeException">
        /// Thrown when <paramref name="minDeterminantEpsilon"/> is not finite/positive or
        /// <paramref name="nonPlanarTiltEpsilon"/> is not finite/non-negative.
        /// </exception>
        public GeometryExtractor2D(
            float minDeterminantEpsilon = DefaultMinDeterminantEpsilon,
            float nonPlanarTiltEpsilon = DefaultNonPlanarTiltEpsilon,
            ContourNormalizer normalizer = null)
        {
            if (!IsFinite(minDeterminantEpsilon) || minDeterminantEpsilon <= 0f)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(minDeterminantEpsilon),
                    minDeterminantEpsilon,
                    "Determinant epsilon must be finite and strictly positive.");
            }

            if (!IsFinite(nonPlanarTiltEpsilon) || nonPlanarTiltEpsilon < 0f)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(nonPlanarTiltEpsilon),
                    nonPlanarTiltEpsilon,
                    "Non-planar tilt epsilon must be finite and non-negative.");
            }

            MinDeterminantEpsilon = minDeterminantEpsilon;
            NonPlanarTiltEpsilon = nonPlanarTiltEpsilon;
            _normalizer = normalizer ?? new ContourNormalizer();
        }

        /// <summary>
        /// Extracts, transforms, and normalizes spans from array-backed box and contour sources.
        /// Either <paramref name="boxes"/> or <paramref name="contours"/> may be <c>null</c>.
        /// </summary>
        /// <param name="boxes">Optional array of raw box sources.</param>
        /// <param name="contours">Optional array of raw contour paths.</param>
        /// <param name="filter">Layer, trigger, and enabled inclusion filter.</param>
        /// <param name="normalizationOptions">Contour cleanup and simplification tolerances.</param>
        /// <param name="destination">Output buffer cleared and populated with dense-ID spans.</param>
        /// <param name="diagnostics">Optional output buffer cleared and populated with sorted diagnostics.</param>
        /// <remarks>
        /// Exact array overload resolving C# 9.0 overload ambiguity (<c>CS0121</c>) between
        /// <see cref="ReadOnlySpan{T}"/> and <see cref="IReadOnlyList{T}"/> (see ADR-004 section 3.3).
        /// </remarks>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="destination"/> is <c>null</c>.</exception>
        public void Extract(
            RawBoxSource2D[] boxes,
            RawContourSource2D[] contours,
            in GeometryExtractionFilter filter,
            in ContourNormalizationOptions normalizationOptions,
            List<DirectedSurfaceSpan> destination,
            List<GeometryDiagnostic> diagnostics = null)
        {
            ReadOnlySpan<RawBoxSource2D> boxSpan = boxes != null ? boxes.AsSpan() : ReadOnlySpan<RawBoxSource2D>.Empty;
            ReadOnlySpan<RawContourSource2D> contourSpan = contours != null
                ? contours.AsSpan()
                : ReadOnlySpan<RawContourSource2D>.Empty;

            Extract(
                boxSpan,
                contourSpan,
                ReadOnlySpan<RawEdgeSource2D>.Empty,
                filter,
                normalizationOptions,
                destination,
                diagnostics);
        }

        /// <summary>
        /// Extracts, transforms, and normalizes spans from span-backed box and contour sources.
        /// </summary>
        /// <param name="boxes">Raw box sources (e.g. from <c>BoxCollider2D</c>).</param>
        /// <param name="contours">Raw contour paths (e.g. from <c>PolygonCollider2D</c>).</param>
        /// <param name="filter">Layer, trigger, and enabled inclusion filter.</param>
        /// <param name="normalizationOptions">Contour cleanup and simplification tolerances.</param>
        /// <param name="destination">Output buffer cleared and populated with dense-ID spans.</param>
        /// <param name="diagnostics">Optional output buffer cleared and populated with sorted diagnostics.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="destination"/> is <c>null</c>.</exception>
        public void Extract(
            ReadOnlySpan<RawBoxSource2D> boxes,
            ReadOnlySpan<RawContourSource2D> contours,
            in GeometryExtractionFilter filter,
            in ContourNormalizationOptions normalizationOptions,
            List<DirectedSurfaceSpan> destination,
            List<GeometryDiagnostic> diagnostics = null)
        {
            Extract(
                boxes,
                contours,
                ReadOnlySpan<RawEdgeSource2D>.Empty,
                filter,
                normalizationOptions,
                destination,
                diagnostics);
        }

        /// <summary>
        /// Extracts, transforms, and normalizes spans from span-backed box, contour, and open edge sources.
        /// </summary>
        /// <param name="boxes">Raw box sources (e.g. from <c>BoxCollider2D</c>).</param>
        /// <param name="contours">Raw contour paths (e.g. from <c>PolygonCollider2D</c> or <c>CompositeCollider2D</c>).</param>
        /// <param name="edges">Raw open polyline sources (e.g. from <c>EdgeCollider2D</c>).</param>
        /// <param name="filter">Layer, trigger, and enabled inclusion filter.</param>
        /// <param name="normalizationOptions">Contour cleanup and simplification tolerances.</param>
        /// <param name="destination">Output buffer cleared and populated with dense-ID spans.</param>
        /// <param name="diagnostics">Optional output buffer cleared and populated with sorted diagnostics.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="destination"/> is <c>null</c>.</exception>
        public void Extract(
            ReadOnlySpan<RawBoxSource2D> boxes,
            ReadOnlySpan<RawContourSource2D> contours,
            ReadOnlySpan<RawEdgeSource2D> edges,
            in GeometryExtractionFilter filter,
            in ContourNormalizationOptions normalizationOptions,
            List<DirectedSurfaceSpan> destination,
            List<GeometryDiagnostic> diagnostics = null)
        {
            if (destination == null)
            {
                throw new ArgumentNullException(nameof(destination));
            }

            ResetExtractionState(diagnostics);
            bool collectDiagnostics = diagnostics != null;

            for (int i = 0; i < boxes.Length; i++)
            {
                ProcessBoxSource(boxes[i], filter, collectDiagnostics);
            }

            for (int i = 0; i < contours.Length; i++)
            {
                ProcessContourSource(contours[i], filter, collectDiagnostics);
            }

            for (int i = 0; i < edges.Length; i++)
            {
                ProcessEdgeSource(edges[i], filter, collectDiagnostics);
            }

            FinalizeExtraction(normalizationOptions, destination, diagnostics);
        }

        /// <summary>
        /// Extracts, transforms, and normalizes spans from list-backed box and contour sources.
        /// Either <paramref name="boxes"/> or <paramref name="contours"/> may be <c>null</c>.
        /// </summary>
        /// <param name="boxes">Optional list of raw box sources.</param>
        /// <param name="contours">Optional list of raw contour paths.</param>
        /// <param name="filter">Layer, trigger, and enabled inclusion filter.</param>
        /// <param name="normalizationOptions">Contour cleanup and simplification tolerances.</param>
        /// <param name="destination">Output buffer cleared and populated with dense-ID spans.</param>
        /// <param name="diagnostics">Optional output buffer cleared and populated with sorted diagnostics.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="destination"/> is <c>null</c>.</exception>
        public void Extract(
            IReadOnlyList<RawBoxSource2D> boxes,
            IReadOnlyList<RawContourSource2D> contours,
            in GeometryExtractionFilter filter,
            in ContourNormalizationOptions normalizationOptions,
            List<DirectedSurfaceSpan> destination,
            List<GeometryDiagnostic> diagnostics = null)
        {
            ExtractFromLists(
                boxes,
                contours,
                edges: null,
                filter,
                normalizationOptions,
                destination,
                diagnostics);
        }

        /// <summary>
        /// Extracts, transforms, and normalizes spans from list-backed box, contour, and edge sources.
        /// Any source list may be <c>null</c>.
        /// </summary>
        /// <param name="boxes">Optional list of raw box sources.</param>
        /// <param name="contours">Optional list of raw contour paths.</param>
        /// <param name="edges">Optional list of raw open edge sources.</param>
        /// <param name="filter">Layer, trigger, and enabled inclusion filter.</param>
        /// <param name="normalizationOptions">Contour cleanup and simplification tolerances.</param>
        /// <param name="destination">Output buffer cleared and populated with dense-ID spans.</param>
        /// <param name="diagnostics">Optional output buffer cleared and populated with sorted diagnostics.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="destination"/> is <c>null</c>.</exception>
        public void ExtractFromLists(
            IReadOnlyList<RawBoxSource2D> boxes,
            IReadOnlyList<RawContourSource2D> contours,
            IReadOnlyList<RawEdgeSource2D> edges,
            in GeometryExtractionFilter filter,
            in ContourNormalizationOptions normalizationOptions,
            List<DirectedSurfaceSpan> destination,
            List<GeometryDiagnostic> diagnostics = null)
        {
            if (destination == null)
            {
                throw new ArgumentNullException(nameof(destination));
            }

            ResetExtractionState(diagnostics);
            bool collectDiagnostics = diagnostics != null;

            if (boxes != null)
            {
                for (int i = 0; i < boxes.Count; i++)
                {
                    ProcessBoxSource(boxes[i], filter, collectDiagnostics);
                }
            }

            if (contours != null)
            {
                for (int i = 0; i < contours.Count; i++)
                {
                    ProcessContourSource(contours[i], filter, collectDiagnostics);
                }
            }

            if (edges != null)
            {
                for (int i = 0; i < edges.Count; i++)
                {
                    ProcessEdgeSource(edges[i], filter, collectDiagnostics);
                }
            }

            FinalizeExtraction(normalizationOptions, destination, diagnostics);
        }

        /// <summary>
        /// Computes the 2D XY-plane determinant <c>m00 * m11 - m01 * m10</c> of a transform matrix.
        /// </summary>
        /// <param name="matrix">Affine transform matrix.</param>
        /// <returns>Signed 2D area scale factor; negative values indicate mirrored handedness.</returns>
        public static float Compute2DDeterminant(in Matrix4x4 matrix)
        {
            return (matrix.m00 * matrix.m11) - (matrix.m01 * matrix.m10);
        }

        /// <summary>
        /// Transforms a 2D collider-local point into target graph space using the ADR-001 affine projection.
        /// </summary>
        /// <param name="localPoint">Point in collider local space prior to offset.</param>
        /// <param name="offset">Collider local offset added before applying <paramref name="localToWorld"/>.</param>
        /// <param name="localToWorld">Transform matrix mapping object local space into target graph space.</param>
        /// <returns>Projected 2D point in target graph space.</returns>
        public static Vector2 TransformLocalPoint2D(
            Vector2 localPoint,
            Vector2 offset,
            in Matrix4x4 localToWorld)
        {
            float objectX = localPoint.x + offset.x;
            float objectY = localPoint.y + offset.y;
            float worldX = (localToWorld.m00 * objectX) + (localToWorld.m01 * objectY) + localToWorld.m03;
            float worldY = (localToWorld.m10 * objectX) + (localToWorld.m11 * objectY) + localToWorld.m13;
            return new Vector2(worldX, worldY);
        }

        private void ResetExtractionState(List<GeometryDiagnostic> diagnostics)
        {
            _pendingContours.Clear();
            _contourInputs.Clear();
            _extractionDiagnostics.Clear();
            _normalizerDiagnostics.Clear();
            _transformedVertexCount = 0;
            diagnostics?.Clear();
        }

        private void ProcessBoxSource(
            in RawBoxSource2D box,
            in GeometryExtractionFilter filter,
            bool collectDiagnostics)
        {
            if (!filter.ShouldInclude(box.IsEnabled, box.IsTrigger, box.Layer))
            {
                return;
            }

            if (!ValidateTransform(box.LocalToWorld, box.SourceId, collectDiagnostics, out bool isMirrored))
            {
                return;
            }

            if (!IsFinite(box.Offset) || !IsFinite(box.Size))
            {
                AddExtractionDiagnostic(
                    collectDiagnostics,
                    GeometryDiagnosticCode.DegenerateContour,
                    GeometryDiagnosticSeverity.Error,
                    box.SourceId,
                    ExtractTranslation(box.LocalToWorld),
                    "Box source has non-finite size or offset.");
                return;
            }

            if (box.Size.x <= 0f || box.Size.y <= 0f)
            {
                AddExtractionDiagnostic(
                    collectDiagnostics,
                    GeometryDiagnosticCode.DegenerateContour,
                    GeometryDiagnosticSeverity.Warning,
                    box.SourceId,
                    TransformLocalPoint2D(Vector2.zero, box.Offset, box.LocalToWorld),
                    "Box source has non-positive width or height.");
                return;
            }

            if (box.EdgeRadius > 0f)
            {
                AddExtractionDiagnostic(
                    collectDiagnostics,
                    GeometryDiagnosticCode.UnsupportedEdgeRadius,
                    GeometryDiagnosticSeverity.Warning,
                    box.SourceId,
                    TransformLocalPoint2D(Vector2.zero, box.Offset, box.LocalToWorld),
                    "BoxCollider2D.edgeRadius > 0 is not approximated in Sprint 1; extracting base rectangle.");
            }

            int vertexStart = ReserveVertices(BoxCornerCount);
            float halfWidth = box.Size.x * 0.5f;
            float halfHeight = box.Size.y * 0.5f;

            // Emit local CCW corners; ContourNormalizer recovers CCW/CW winding in target space
            // automatically even when LocalToWorld mirrors handedness (det(A) < 0, see ADR-001).
            _transformedVertexPool[vertexStart + 0] = TransformLocalPoint2D(new Vector2(-halfWidth, -halfHeight), box.Offset, box.LocalToWorld);
            _transformedVertexPool[vertexStart + 1] = TransformLocalPoint2D(new Vector2(halfWidth, -halfHeight), box.Offset, box.LocalToWorld);
            _transformedVertexPool[vertexStart + 2] = TransformLocalPoint2D(new Vector2(halfWidth, halfHeight), box.Offset, box.LocalToWorld);
            _transformedVertexPool[vertexStart + 3] = TransformLocalPoint2D(new Vector2(-halfWidth, halfHeight), box.Offset, box.LocalToWorld);

            _pendingContours.Add(new PendingContour(
                box.SourceId,
                box.AreaId,
                ContourKind.ClosedSolid,
                EdgeSurfacePolicy.BothSides,
                isMirrored,
                box.BaseFlags,
                box.Effector,
                cancelSharedInternalEdges: false,
                vertexStart,
                BoxCornerCount));
        }

        private void ProcessContourSource(
            in RawContourSource2D contour,
            in GeometryExtractionFilter filter,
            bool collectDiagnostics)
        {
            if (!filter.ShouldInclude(contour.IsEnabled, contour.IsTrigger, contour.Layer))
            {
                return;
            }

            if (!ValidateTransform(contour.LocalToWorld, contour.SourceId, collectDiagnostics, out bool isMirrored))
            {
                return;
            }

            if (!IsFinite(contour.Offset))
            {
                AddExtractionDiagnostic(
                    collectDiagnostics,
                    GeometryDiagnosticCode.DegenerateContour,
                    GeometryDiagnosticSeverity.Error,
                    contour.SourceId,
                    ExtractTranslation(contour.LocalToWorld),
                    "Contour source has non-finite offset.");
                return;
            }

            ReadOnlySpan<Vector2> localVertices = contour.LocalVertices.Span;
            int minVertices = contour.Kind == ContourKind.ClosedSolid ? 3 : 2;
            if (localVertices.Length < minVertices)
            {
                AddExtractionDiagnostic(
                    collectDiagnostics,
                    GeometryDiagnosticCode.DegenerateContour,
                    GeometryDiagnosticSeverity.Warning,
                    contour.SourceId,
                    ExtractTranslation(contour.LocalToWorld),
                    "Contour source has fewer vertices than required.");
                return;
            }

            int vertexStart = ReserveVertices(localVertices.Length);
            for (int i = 0; i < localVertices.Length; i++)
            {
                Vector2 localPoint = localVertices[i];
                if (!IsFinite(localPoint))
                {
                    // Rewind vertex reservation and discard the malformed contour cleanly.
                    _transformedVertexCount = vertexStart;
                    AddExtractionDiagnostic(
                        collectDiagnostics,
                        GeometryDiagnosticCode.DegenerateContour,
                        GeometryDiagnosticSeverity.Error,
                        contour.SourceId,
                        ExtractTranslation(contour.LocalToWorld),
                        "Contour source contains NaN or Infinity vertex coordinates.");
                    return;
                }

                _transformedVertexPool[vertexStart + i] = TransformLocalPoint2D(
                    localPoint,
                    contour.Offset,
                    contour.LocalToWorld);
            }

            _pendingContours.Add(new PendingContour(
                contour.SourceId,
                contour.AreaId,
                contour.Kind,
                contour.EdgePolicy,
                isMirrored,
                contour.BaseFlags,
                contour.Effector,
                contour.CancelSharedInternalEdges,
                vertexStart,
                localVertices.Length));
        }

        private void ProcessEdgeSource(
            in RawEdgeSource2D edge,
            in GeometryExtractionFilter filter,
            bool collectDiagnostics)
        {
            if (!filter.ShouldInclude(edge.IsEnabled, edge.IsTrigger, edge.Layer))
            {
                return;
            }

            if (!ValidateTransform(edge.LocalToWorld, edge.SourceId, collectDiagnostics, out bool isMirrored))
            {
                return;
            }

            if (!IsFinite(edge.Offset))
            {
                AddExtractionDiagnostic(
                    collectDiagnostics,
                    GeometryDiagnosticCode.DegenerateContour,
                    GeometryDiagnosticSeverity.Error,
                    edge.SourceId,
                    ExtractTranslation(edge.LocalToWorld),
                    "Edge source has non-finite offset.");
                return;
            }

            ReadOnlySpan<Vector2> localPoints = edge.LocalPoints.Span;
            if (localPoints.Length < 2)
            {
                AddExtractionDiagnostic(
                    collectDiagnostics,
                    GeometryDiagnosticCode.DegenerateContour,
                    GeometryDiagnosticSeverity.Warning,
                    edge.SourceId,
                    ExtractTranslation(edge.LocalToWorld),
                    "Edge source has fewer than 2 points.");
                return;
            }

            if (edge.EdgeRadius > 0f)
            {
                AddExtractionDiagnostic(
                    collectDiagnostics,
                    GeometryDiagnosticCode.UnsupportedEdgeRadius,
                    GeometryDiagnosticSeverity.Warning,
                    edge.SourceId,
                    TransformLocalPoint2D(localPoints[0], edge.Offset, edge.LocalToWorld),
                    "EdgeCollider2D.edgeRadius > 0 is not expanded in v1; extracting centerline open chain.");
            }

            int vertexStart = ReserveVertices(localPoints.Length);
            for (int i = 0; i < localPoints.Length; i++)
            {
                Vector2 localPoint = localPoints[i];
                if (!IsFinite(localPoint))
                {
                    _transformedVertexCount = vertexStart;
                    AddExtractionDiagnostic(
                        collectDiagnostics,
                        GeometryDiagnosticCode.DegenerateContour,
                        GeometryDiagnosticSeverity.Error,
                        edge.SourceId,
                        ExtractTranslation(edge.LocalToWorld),
                        "Edge source contains NaN or Infinity point coordinates.");
                    return;
                }

                _transformedVertexPool[vertexStart + i] = TransformLocalPoint2D(
                    localPoint,
                    edge.Offset,
                    edge.LocalToWorld);
            }

            _pendingContours.Add(new PendingContour(
                edge.SourceId,
                edge.AreaId,
                ContourKind.OpenChain,
                edge.EdgePolicy,
                isMirrored,
                edge.BaseFlags,
                edge.Effector,
                cancelSharedInternalEdges: false,
                vertexStart,
                localPoints.Length));
        }

        private void FinalizeExtraction(
            in ContourNormalizationOptions normalizationOptions,
            List<DirectedSurfaceSpan> destination,
            List<GeometryDiagnostic> diagnostics)
        {
            // Materialize ReadOnlyMemory slices after all vertices are appended so pool growth
            // cannot split slices across different backing arrays.
            for (int i = 0; i < _pendingContours.Count; i++)
            {
                PendingContour pending = _pendingContours[i];
                ReadOnlyMemory<Vector2> slice = _transformedVertexPool.AsMemory(
                    pending.VertexStart,
                    pending.VertexCount);

                _contourInputs.Add(new ContourInput2D(
                    pending.SourceId,
                    slice,
                    pending.AreaId,
                    pending.Kind,
                    pending.EdgePolicy,
                    pending.IsMirrored,
                    pending.BaseFlags,
                    pending.Effector,
                    pending.CancelSharedInternalEdges));
            }

            List<GeometryDiagnostic> normalizerDiagnostics = diagnostics != null ? _normalizerDiagnostics : null;
            _normalizer.Normalize(_contourInputs, normalizationOptions, destination, normalizerDiagnostics);

            if (diagnostics == null)
            {
                return;
            }

            for (int i = 0; i < _extractionDiagnostics.Count; i++)
            {
                diagnostics.Add(_extractionDiagnostics[i]);
            }

            for (int i = 0; i < _normalizerDiagnostics.Count; i++)
            {
                diagnostics.Add(_normalizerDiagnostics[i]);
            }

            if (diagnostics.Count > 1)
            {
                diagnostics.Sort(DiagnosticComparison);
            }
        }

        private bool ValidateTransform(
            in Matrix4x4 matrix,
            int sourceId,
            bool collectDiagnostics,
            out bool isMirrored)
        {
            isMirrored = false;

            if (!Are2DAffineEntriesFinite(matrix))
            {
                AddExtractionDiagnostic(
                    collectDiagnostics,
                    GeometryDiagnosticCode.DegenerateTransform,
                    GeometryDiagnosticSeverity.Error,
                    sourceId,
                    Vector2.zero,
                    "Transform matrix contains NaN or Infinity.");
                return false;
            }

            // A near-zero 2D determinant indicates collapsed scale or an edge-on 3D rotation
            // that flattens 2D collider area into a line or point (see ADR-001 section 3.1).
            float determinant = Compute2DDeterminant(matrix);
            if (!IsFinite(determinant) || Mathf.Abs(determinant) <= MinDeterminantEpsilon)
            {
                AddExtractionDiagnostic(
                    collectDiagnostics,
                    GeometryDiagnosticCode.DegenerateTransform,
                    GeometryDiagnosticSeverity.Error,
                    sourceId,
                    ExtractTranslation(matrix),
                    "Transform matrix has singular or near-zero 2D determinant.");
                return false;
            }

            if (Mathf.Abs(matrix.m20) > NonPlanarTiltEpsilon
                || Mathf.Abs(matrix.m21) > NonPlanarTiltEpsilon)
            {
                AddExtractionDiagnostic(
                    collectDiagnostics,
                    GeometryDiagnosticCode.NonPlanarTransform,
                    GeometryDiagnosticSeverity.Warning,
                    sourceId,
                    ExtractTranslation(matrix),
                    "Transform is tilted out of the 2D XY navigation plane.");
            }

            isMirrored = determinant < 0f;
            return true;
        }

        private int ReserveVertices(int count)
        {
            int start = _transformedVertexCount;
            int required = start + count;
            if (required > _transformedVertexPool.Length)
            {
                int newCapacity = _transformedVertexPool.Length * 2;
                while (newCapacity < required)
                {
                    newCapacity *= 2;
                }

                Array.Resize(ref _transformedVertexPool, newCapacity);
            }

            _transformedVertexCount = required;
            return start;
        }

        private void AddExtractionDiagnostic(
            bool collectDiagnostics,
            GeometryDiagnosticCode code,
            GeometryDiagnosticSeverity severity,
            int sourceId,
            Vector2 position,
            string message)
        {
            if (!collectDiagnostics)
            {
                return;
            }

            _extractionDiagnostics.Add(new GeometryDiagnostic(code, severity, sourceId, position, message));
        }

        private static bool Are2DAffineEntriesFinite(in Matrix4x4 matrix)
        {
            return IsFinite(matrix.m00) && IsFinite(matrix.m01) && IsFinite(matrix.m03)
                && IsFinite(matrix.m10) && IsFinite(matrix.m11) && IsFinite(matrix.m13)
                && IsFinite(matrix.m20) && IsFinite(matrix.m21);
        }

        private static Vector2 ExtractTranslation(in Matrix4x4 matrix)
        {
            float x = IsFinite(matrix.m03) ? matrix.m03 : 0f;
            float y = IsFinite(matrix.m13) ? matrix.m13 : 0f;
            return new Vector2(x, y);
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static bool IsFinite(Vector2 value)
        {
            return IsFinite(value.x) && IsFinite(value.y);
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

        private readonly struct PendingContour
        {
            public int SourceId { get; }
            public byte AreaId { get; }
            public ContourKind Kind { get; }
            public EdgeSurfacePolicy EdgePolicy { get; }
            public bool IsMirrored { get; }
            public SurfaceSpanFlags BaseFlags { get; }
            public OneWayEffectorInfo Effector { get; }
            public bool CancelSharedInternalEdges { get; }
            public int VertexStart { get; }
            public int VertexCount { get; }

            public PendingContour(
                int sourceId,
                byte areaId,
                ContourKind kind,
                EdgeSurfacePolicy edgePolicy,
                bool isMirrored,
                SurfaceSpanFlags baseFlags,
                OneWayEffectorInfo effector,
                bool cancelSharedInternalEdges,
                int vertexStart,
                int vertexCount)
            {
                SourceId = sourceId;
                AreaId = areaId;
                Kind = kind;
                EdgePolicy = edgePolicy;
                IsMirrored = isMirrored;
                BaseFlags = baseFlags;
                Effector = effector;
                CancelSharedInternalEdges = cancelSharedInternalEdges;
                VertexStart = vertexStart;
                VertexCount = vertexCount;
            }
        }
    }
}
