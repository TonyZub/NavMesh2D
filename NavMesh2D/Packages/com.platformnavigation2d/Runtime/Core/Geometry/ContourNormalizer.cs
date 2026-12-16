// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Normalizes 2D contours into deterministic, outward-oriented DirectedSurfaceSpan sequences.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace PlatformNavigation2D.Core.Geometry
{
    /// <summary>
    /// Deterministic pure-C# pipeline that cleans, orients, simplifies, sorts, and converts 2D
    /// contours into <see cref="DirectedSurfaceSpan"/> records (see ADR-001 and ADR-002).
    /// </summary>
    /// <remarks>
    /// An instance reuses internal scratch buffers across calls to avoid steady-state GC pressure
    /// and is therefore not thread-safe. Create one instance per thread if normalizing in parallel.
    /// </remarks>
    public sealed class ContourNormalizer
    {
        private const int MinClosedContourVertices = 3;
        private const int MinOpenChainVertices = 2;
        private const float BoundsContainmentEpsilon = 1e-5f;
        private const float PointOnSegmentEpsilon = 1e-5f;
        private const float IntersectionOrientationEpsilon = 1e-7f;
        private const float DistanceTieEpsilon = 1e-12f;
        private const float OneWayAngleToleranceDegrees = 1e-3f;

        private static readonly Comparison<WorkingContour> WorkingContourComparison = CompareWorkingContours;
        private static readonly Comparison<DirectedSurfaceSpan> OpenSpanComparison = CompareOpenSpans;
        private static readonly Comparison<GeometryDiagnostic> DiagnosticComparison = CompareDiagnostics;

        private readonly List<WorkingContour> _workingContours = new List<WorkingContour>();
        private readonly List<WorkingContour> _contourPool = new List<WorkingContour>();
        private readonly List<Vector2> _simplificationRing = new List<Vector2>();
        private readonly List<bool> _keepFlags = new List<bool>();
        private readonly List<IndexRange> _simplificationStack = new List<IndexRange>();
        private readonly List<DirectedSurfaceSpan> _openContourSpanBuffer = new List<DirectedSurfaceSpan>();
        private readonly ContourInput2D[] _singleInputBuffer = new ContourInput2D[1];
        private readonly CompositeEdgeCanceller _compositeCanceller = new CompositeEdgeCanceller();
        private readonly List<WorkingContour> _compositeGroupBuffer = new List<WorkingContour>();
        private readonly List<List<Vector2>> _compositeSubPolygons = new List<List<Vector2>>();
        private readonly List<List<Vector2>> _compositeStitchedLoops = new List<List<Vector2>>();
        private readonly List<WorkingContour> _resolvedWorkingContours = new List<WorkingContour>();
        private readonly List<bool> _compositeProcessedFlags = new List<bool>();

        /// <summary>
        /// Normalizes a single target-space contour into canonical <see cref="DirectedSurfaceSpan"/> entries.
        /// </summary>
        /// <param name="input">Target-space contour descriptor.</param>
        /// <param name="options">Tolerance and validation settings.</param>
        /// <param name="destination">Output buffer cleared and populated with dense-ID spans.</param>
        /// <param name="diagnostics">Optional output buffer cleared and populated with diagnostics.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="destination"/> is <c>null</c>.</exception>
        public void NormalizeSingle(
            in ContourInput2D input,
            in ContourNormalizationOptions options,
            List<DirectedSurfaceSpan> destination,
            List<GeometryDiagnostic> diagnostics = null)
        {
            _singleInputBuffer[0] = input;
            Normalize(_singleInputBuffer.AsSpan(), options, destination, diagnostics);
        }

        /// <summary>
        /// Normalizes an array of target-space contours into a canonically ordered list of spans.
        /// </summary>
        /// <param name="inputs">Array of target-space contours to normalize.</param>
        /// <param name="options">Tolerance and validation settings.</param>
        /// <param name="destination">Output buffer cleared and populated with dense-ID spans (<c>Id == index</c>).</param>
        /// <param name="diagnostics">Optional output buffer cleared and populated with sorted diagnostics.</param>
        /// <remarks>
        /// Exact array overload resolving C# 9.0 overload ambiguity (<c>CS0121</c>) between
        /// <see cref="ReadOnlySpan{T}"/> and <see cref="IReadOnlyList{T}"/> (see ADR-004 section 3.3).
        /// </remarks>
        /// <exception cref="ArgumentNullException">
        /// Thrown when <paramref name="inputs"/> or <paramref name="destination"/> is <c>null</c>.
        /// </exception>
        public void Normalize(
            ContourInput2D[] inputs,
            in ContourNormalizationOptions options,
            List<DirectedSurfaceSpan> destination,
            List<GeometryDiagnostic> diagnostics = null)
        {
            if (inputs == null)
            {
                throw new ArgumentNullException(nameof(inputs));
            }

            Normalize(inputs.AsSpan(), options, destination, diagnostics);
        }

        /// <summary>
        /// Normalizes a list of target-space contours into a canonically ordered list of spans.
        /// </summary>
        /// <param name="inputs">Target-space contours to normalize.</param>
        /// <param name="options">Tolerance and validation settings.</param>
        /// <param name="destination">Output buffer cleared and populated with dense-ID spans (<c>Id == index</c>).</param>
        /// <param name="diagnostics">Optional output buffer cleared and populated with sorted diagnostics.</param>
        /// <exception cref="ArgumentNullException">
        /// Thrown when <paramref name="inputs"/> or <paramref name="destination"/> is <c>null</c>.
        /// </exception>
        public void Normalize(
            IReadOnlyList<ContourInput2D> inputs,
            in ContourNormalizationOptions options,
            List<DirectedSurfaceSpan> destination,
            List<GeometryDiagnostic> diagnostics = null)
        {
            if (inputs == null)
            {
                throw new ArgumentNullException(nameof(inputs));
            }

            if (destination == null)
            {
                throw new ArgumentNullException(nameof(destination));
            }

            ResetBuffers(destination, diagnostics);

            for (int i = 0; i < inputs.Count; i++)
            {
                PrepareWorkingContour(inputs[i], options, diagnostics);
            }

            FinalizeNormalizedSpans(options, destination, diagnostics);
        }

        /// <summary>
        /// Normalizes a span of target-space contours into a canonically ordered list of spans.
        /// </summary>
        /// <param name="inputs">Target-space contours to normalize.</param>
        /// <param name="options">Tolerance and validation settings.</param>
        /// <param name="destination">Output buffer cleared and populated with dense-ID spans (<c>Id == index</c>).</param>
        /// <param name="diagnostics">Optional output buffer cleared and populated with sorted diagnostics.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="destination"/> is <c>null</c>.</exception>
        public void Normalize(
            ReadOnlySpan<ContourInput2D> inputs,
            in ContourNormalizationOptions options,
            List<DirectedSurfaceSpan> destination,
            List<GeometryDiagnostic> diagnostics = null)
        {
            if (destination == null)
            {
                throw new ArgumentNullException(nameof(destination));
            }

            ResetBuffers(destination, diagnostics);

            for (int i = 0; i < inputs.Length; i++)
            {
                PrepareWorkingContour(inputs[i], options, diagnostics);
            }

            FinalizeNormalizedSpans(options, destination, diagnostics);
        }

        /// <summary>
        /// Computes the signed area of a closed 2D polygon using the shoelace formula.
        /// </summary>
        /// <param name="vertices">Ordered polygon vertices in 2D space.</param>
        /// <returns>
        /// Positive area for counter-clockwise (CCW) winding, negative area for clockwise (CW) winding,
        /// and <c>0</c> when fewer than 3 vertices are provided.
        /// </returns>
        public static float ComputeSignedArea(ReadOnlySpan<Vector2> vertices)
        {
            int count = vertices.Length;
            if (count < MinClosedContourVertices)
            {
                return 0f;
            }

            // Use double accumulation to preserve sign accuracy on large world coordinates.
            double doubledArea = 0.0;
            for (int i = 0; i < count; i++)
            {
                Vector2 current = vertices[i];
                Vector2 next = vertices[(i + 1) % count];
                doubledArea += ((double)current.x * next.y) - ((double)next.x * current.y);
            }

            return (float)(doubledArea * 0.5);
        }

        /// <summary>
        /// Computes the tight 2D axis-aligned bounding box enclosing <paramref name="vertices"/>.
        /// </summary>
        /// <param name="vertices">Non-empty vertex sequence.</param>
        /// <returns>Tight <see cref="Rect"/> enclosing all vertices, or <see cref="Rect.zero"/> if empty.</returns>
        public static Rect ComputeBounds(ReadOnlySpan<Vector2> vertices)
        {
            if (vertices.Length == 0)
            {
                return Rect.zero;
            }

            float minX = vertices[0].x;
            float minY = vertices[0].y;
            float maxX = minX;
            float maxY = minY;

            for (int i = 1; i < vertices.Length; i++)
            {
                Vector2 point = vertices[i];
                if (point.x < minX)
                {
                    minX = point.x;
                }

                if (point.y < minY)
                {
                    minY = point.y;
                }

                if (point.x > maxX)
                {
                    maxX = point.x;
                }

                if (point.y > maxY)
                {
                    maxY = point.y;
                }
            }

            return Rect.MinMaxRect(minX, minY, maxX, maxY);
        }

        /// <summary>
        /// Tests whether <paramref name="point"/> lies strictly inside a closed polygon via even-odd ray casting.
        /// </summary>
        /// <param name="point">Query point in the same 2D coordinate space as <paramref name="polygon"/>.</param>
        /// <param name="polygon">Closed polygon vertices in either CCW or CW winding order.</param>
        /// <returns>
        /// <c>true</c> if <paramref name="point"/> is strictly inside the polygon; <c>false</c> if outside
        /// or lying on a boundary edge within tolerance.
        /// </returns>
        public static bool IsPointStrictlyInsidePolygon(Vector2 point, ReadOnlySpan<Vector2> polygon)
        {
            int count = polygon.Length;
            if (count < MinClosedContourVertices)
            {
                return false;
            }

            if (IsPointOnPolygonBoundary(point, polygon, PointOnSegmentEpsilon))
            {
                return false;
            }

            bool isInside = false;
            for (int i = 0, j = count - 1; i < count; j = i++)
            {
                Vector2 a = polygon[j];
                Vector2 b = polygon[i];
                bool crossesHorizontalRay = (a.y > point.y) != (b.y > point.y);
                if (!crossesHorizontalRay)
                {
                    continue;
                }

                float intersectionX = a.x + (((point.y - a.y) * (b.x - a.x)) / (b.y - a.y));
                if (point.x < intersectionX)
                {
                    isInside = !isInside;
                }
            }

            return isInside;
        }

        private void ResetBuffers(List<DirectedSurfaceSpan> destination, List<GeometryDiagnostic> diagnostics)
        {
            destination.Clear();
            diagnostics?.Clear();

            for (int i = 0; i < _workingContours.Count; i++)
            {
                _workingContours[i].Vertices.Clear();
                _contourPool.Add(_workingContours[i]);
            }

            _workingContours.Clear();
        }

        private WorkingContour RentWorkingContour()
        {
            int poolCount = _contourPool.Count;
            if (poolCount > 0)
            {
                WorkingContour recycled = _contourPool[poolCount - 1];
                _contourPool.RemoveAt(poolCount - 1);
                recycled.Vertices.Clear();
                return recycled;
            }

            return new WorkingContour();
        }

        private void ReturnWorkingContour(WorkingContour contour)
        {
            contour.Vertices.Clear();
            _contourPool.Add(contour);
        }

        private void PrepareWorkingContour(
            in ContourInput2D input,
            in ContourNormalizationOptions options,
            List<GeometryDiagnostic> diagnostics)
        {
            ReadOnlySpan<Vector2> rawVertices = input.Vertices.Span;
            bool isClosed = input.Kind == ContourKind.ClosedSolid;
            int minVertices = isClosed ? MinClosedContourVertices : MinOpenChainVertices;

            if (rawVertices.Length < minVertices)
            {
                AddDiagnostic(
                    diagnostics,
                    GeometryDiagnosticCode.DegenerateContour,
                    GeometryDiagnosticSeverity.Warning,
                    input.SourceId,
                    rawVertices.Length > 0 ? SanitizePosition(rawVertices[0]) : Vector2.zero,
                    "Contour has fewer vertices than required.");
                return;
            }

            if (!AreAllVerticesFinite(rawVertices))
            {
                AddDiagnostic(
                    diagnostics,
                    GeometryDiagnosticCode.DegenerateContour,
                    GeometryDiagnosticSeverity.Error,
                    input.SourceId,
                    Vector2.zero,
                    "Contour contains NaN or Infinity coordinates.");
                return;
            }

            WorkingContour working = RentWorkingContour();
            MergeCloseVertices(rawVertices, isClosed, options.VertexMergeEpsilon, working.Vertices);
            if (isClosed && working.Vertices.Count >= MinClosedContourVertices)
            {
                RotateToLexMinVertex(working.Vertices);
            }

            RemoveShortEdges(working.Vertices, isClosed, options.MinEdgeLength);

            if (!ValidateCleanedContour(working.Vertices, isClosed, options, input.SourceId, diagnostics, out float signedArea))
            {
                ReturnWorkingContour(working);
                return;
            }

            working.SourceId = input.SourceId;
            working.AreaId = input.AreaId;
            working.Kind = input.Kind;
            working.EdgePolicy = input.EdgePolicy;
            working.IsMirrored = input.IsMirrored;
            working.Flags = input.BaseFlags;
            working.Effector = input.Effector;
            working.CancelSharedInternalEdges = input.CancelSharedInternalEdges;
            working.SignedArea = signedArea;
            working.Bounds = ComputeBounds(working.Vertices);
            _workingContours.Add(working);
        }

        private void FinalizeNormalizedSpans(
            in ContourNormalizationOptions options,
            List<DirectedSurfaceSpan> destination,
            List<GeometryDiagnostic> diagnostics)
        {
            if (_workingContours.Count == 0)
            {
                SortDiagnostics(diagnostics);
                return;
            }

            ResolveCompositeSharedEdges(options, diagnostics);
            if (_workingContours.Count == 0)
            {
                SortDiagnostics(diagnostics);
                return;
            }

            ResolveHolesAndWinding();
            SimplifyAndCanonicalizeContours(options, diagnostics);

            if (_workingContours.Count == 0)
            {
                SortDiagnostics(diagnostics);
                return;
            }

            _workingContours.Sort(WorkingContourComparison);
            EmitDirectedSpans(destination);
            SortDiagnostics(diagnostics);
        }

        private void ResolveCompositeSharedEdges(
            in ContourNormalizationOptions options,
            List<GeometryDiagnostic> diagnostics)
        {
            bool hasAnyCompositeGroup = false;
            for (int i = 0; i < _workingContours.Count; i++)
            {
                WorkingContour contour = _workingContours[i];
                if (contour.Kind == ContourKind.ClosedSolid && contour.CancelSharedInternalEdges)
                {
                    hasAnyCompositeGroup = true;
                    break;
                }
            }

            if (!hasAnyCompositeGroup)
            {
                return;
            }

            _resolvedWorkingContours.Clear();
            _compositeProcessedFlags.Clear();
            for (int i = 0; i < _workingContours.Count; i++)
            {
                _compositeProcessedFlags.Add(false);
            }

            for (int i = 0; i < _workingContours.Count; i++)
            {
                if (_compositeProcessedFlags[i])
                {
                    continue;
                }

                WorkingContour seed = _workingContours[i];
                if (seed.Kind != ContourKind.ClosedSolid || !seed.CancelSharedInternalEdges)
                {
                    _compositeProcessedFlags[i] = true;
                    _resolvedWorkingContours.Add(seed);
                    continue;
                }

                CollectCompositeGroup(i, seed);
                ProcessCompositeGroup(seed, options, diagnostics);
            }

            _workingContours.Clear();
            for (int i = 0; i < _resolvedWorkingContours.Count; i++)
            {
                _workingContours.Add(_resolvedWorkingContours[i]);
            }

            _resolvedWorkingContours.Clear();
        }

        private void CollectCompositeGroup(int startIndex, WorkingContour seed)
        {
            _compositeGroupBuffer.Clear();
            _compositeSubPolygons.Clear();

            for (int j = startIndex; j < _workingContours.Count; j++)
            {
                if (_compositeProcessedFlags[j])
                {
                    continue;
                }

                WorkingContour candidate = _workingContours[j];
                if (candidate.Kind != ContourKind.ClosedSolid
                    || !candidate.CancelSharedInternalEdges
                    || candidate.SourceId != seed.SourceId
                    || candidate.AreaId != seed.AreaId
                    || candidate.Flags != seed.Flags
                    || !candidate.Effector.Equals(seed.Effector))
                {
                    continue;
                }

                _compositeProcessedFlags[j] = true;
                _compositeGroupBuffer.Add(candidate);
                _compositeSubPolygons.Add(candidate.Vertices);
            }
        }

        private void ProcessCompositeGroup(
            WorkingContour template,
            in ContourNormalizationOptions options,
            List<GeometryDiagnostic> diagnostics)
        {
            if (_compositeGroupBuffer.Count == 1)
            {
                _resolvedWorkingContours.Add(_compositeGroupBuffer[0]);
                return;
            }

            _compositeStitchedLoops.Clear();
            _compositeCanceller.CancelAndStitchLoops(
                _compositeSubPolygons,
                options.VertexMergeEpsilon,
                template.SourceId,
                _compositeStitchedLoops,
                diagnostics);

            for (int k = 0; k < _compositeGroupBuffer.Count; k++)
            {
                ReturnWorkingContour(_compositeGroupBuffer[k]);
            }

            for (int k = 0; k < _compositeStitchedLoops.Count; k++)
            {
                List<Vector2> loop = _compositeStitchedLoops[k];
                WorkingContour stitched = RentWorkingContour();
                for (int v = 0; v < loop.Count; v++)
                {
                    stitched.Vertices.Add(CanonicalizeVector(loop[v]));
                }

                RemoveShortEdges(stitched.Vertices, isClosed: true, options.MinEdgeLength);
                if (!ValidateCleanedContour(
                    stitched.Vertices,
                    isClosed: true,
                    options,
                    template.SourceId,
                    diagnostics,
                    out float signedArea))
                {
                    ReturnWorkingContour(stitched);
                    continue;
                }

                stitched.SourceId = template.SourceId;
                stitched.AreaId = template.AreaId;
                stitched.Kind = ContourKind.ClosedSolid;
                stitched.EdgePolicy = template.EdgePolicy;
                stitched.IsMirrored = template.IsMirrored;
                stitched.Flags = template.Flags;
                stitched.Effector = template.Effector;
                stitched.CancelSharedInternalEdges = false;
                stitched.SignedArea = signedArea;
                stitched.Bounds = ComputeBounds(stitched.Vertices);
                _resolvedWorkingContours.Add(stitched);
            }
        }

        private void ResolveHolesAndWinding()
        {
            for (int i = 0; i < _workingContours.Count; i++)
            {
                WorkingContour contour = _workingContours[i];
                if (contour.Kind != ContourKind.ClosedSolid)
                {
                    continue;
                }

                // Even-odd nesting among closed contours of the same source distinguishes
                // outer boundaries (CCW, area > 0) from interior holes (CW, area < 0) (see ADR-001).
                int depth = ComputeNestingDepth(i);
                bool isHole = (depth & 1) == 1;
                bool requiresReverse = isHole ? contour.SignedArea > 0f : contour.SignedArea < 0f;

                if (requiresReverse)
                {
                    contour.Vertices.Reverse();
                    contour.SignedArea = -contour.SignedArea;
                }

                if (isHole)
                {
                    contour.Flags |= SurfaceSpanFlags.IsHoleBoundary;
                }
            }
        }

        private int ComputeNestingDepth(int contourIndex)
        {
            WorkingContour candidate = _workingContours[contourIndex];
            float candidateAbsArea = Mathf.Abs(candidate.SignedArea);
            int depth = 0;

            for (int i = 0; i < _workingContours.Count; i++)
            {
                if (i == contourIndex)
                {
                    continue;
                }

                WorkingContour potentialParent = _workingContours[i];
                if (potentialParent.Kind != ContourKind.ClosedSolid
                    || potentialParent.SourceId != candidate.SourceId)
                {
                    continue;
                }

                if (Mathf.Abs(potentialParent.SignedArea) <= candidateAbsArea)
                {
                    continue;
                }

                if (!BoundsContains(potentialParent.Bounds, candidate.Bounds, BoundsContainmentEpsilon))
                {
                    continue;
                }

                if (IsContourStrictlyInside(candidate.Vertices, potentialParent.Vertices))
                {
                    depth++;
                }
            }

            return depth;
        }

        private void SimplifyAndCanonicalizeContours(
            in ContourNormalizationOptions options,
            List<GeometryDiagnostic> diagnostics)
        {
            int writeIndex = 0;

            for (int i = 0; i < _workingContours.Count; i++)
            {
                WorkingContour contour = _workingContours[i];
                bool isValid = SimplifyAndCanonicalizeSingle(contour, options, diagnostics);
                if (!isValid)
                {
                    ReturnWorkingContour(contour);
                    continue;
                }

                _workingContours[writeIndex] = contour;
                writeIndex++;
            }

            if (writeIndex < _workingContours.Count)
            {
                _workingContours.RemoveRange(writeIndex, _workingContours.Count - writeIndex);
            }
        }

        private bool SimplifyAndCanonicalizeSingle(
            WorkingContour contour,
            in ContourNormalizationOptions options,
            List<GeometryDiagnostic> diagnostics)
        {
            bool isClosed = contour.Kind == ContourKind.ClosedSolid;

            if (options.MaxCollinearDeviation > 0f)
            {
                if (isClosed && contour.Vertices.Count > MinClosedContourVertices)
                {
                    SimplifyClosedContour(contour.Vertices, options.MaxCollinearDeviation);
                }
                else if (!isClosed && contour.Vertices.Count > MinOpenChainVertices)
                {
                    SimplifyOpenPolyline(contour.Vertices, options.MaxCollinearDeviation);
                }
            }

            RemoveShortEdges(contour.Vertices, isClosed, options.MinEdgeLength);

            if (!ValidateCleanedContour(contour.Vertices, isClosed, options, contour.SourceId, diagnostics, out float signedArea))
            {
                return false;
            }

            if (isClosed)
            {
                RotateToLexMinVertex(contour.Vertices);
                contour.SignedArea = signedArea;
            }
            else
            {
                contour.SignedArea = 0f;
                if (contour.EdgePolicy == EdgeSurfacePolicy.BothSides)
                {
                    CanonicalizeOpenChainDirection(contour.Vertices);
                }
            }

            contour.Bounds = ComputeBounds(contour.Vertices);

            if (options.DetectSelfIntersections && diagnostics != null)
            {
                DetectSelfIntersection(contour, diagnostics);
            }

            return true;
        }

        private void SimplifyClosedContour(List<Vector2> vertices, float maxDeviation)
        {
            // Rotate to a canonical corner before splitting so Douglas-Peucker produces identical
            // vertices regardless of any cyclic shift of the input polygon (see ADR-002 invariant #7).
            int anchorIndex = FindCanonicalSimplificationAnchor(vertices, maxDeviation);
            RotateListLeft(vertices, anchorIndex);

            int count = vertices.Count;
            int farthestIndex = FindFarthestVertexFromOrigin(vertices);
            float toleranceSquared = maxDeviation * maxDeviation;

            _simplificationRing.Clear();
            for (int i = 0; i < count; i++)
            {
                _simplificationRing.Add(vertices[i]);
            }

            _simplificationRing.Add(vertices[0]);

            PrepareKeepFlags(count + 1);
            _keepFlags[0] = true;
            _keepFlags[farthestIndex] = true;
            _keepFlags[count] = true;

            MarkDouglasPeuckerVertices(_simplificationRing, 0, farthestIndex, toleranceSquared);
            MarkDouglasPeuckerVertices(_simplificationRing, farthestIndex, count, toleranceSquared);

            vertices.Clear();
            for (int i = 0; i < count; i++)
            {
                if (_keepFlags[i])
                {
                    vertices.Add(_simplificationRing[i]);
                }
            }
        }

        private void SimplifyOpenPolyline(List<Vector2> vertices, float maxDeviation)
        {
            int count = vertices.Count;
            float toleranceSquared = maxDeviation * maxDeviation;

            PrepareKeepFlags(count);
            _keepFlags[0] = true;
            _keepFlags[count - 1] = true;

            MarkDouglasPeuckerVertices(vertices, 0, count - 1, toleranceSquared);

            int writeIndex = 0;
            for (int i = 0; i < count; i++)
            {
                if (_keepFlags[i])
                {
                    vertices[writeIndex] = vertices[i];
                    writeIndex++;
                }
            }

            if (writeIndex < count)
            {
                vertices.RemoveRange(writeIndex, count - writeIndex);
            }
        }

        private void MarkDouglasPeuckerVertices(
            List<Vector2> points,
            int startIndex,
            int endIndex,
            float toleranceSquared)
        {
            _simplificationStack.Clear();
            _simplificationStack.Add(new IndexRange(startIndex, endIndex));

            while (_simplificationStack.Count > 0)
            {
                int topIndex = _simplificationStack.Count - 1;
                IndexRange range = _simplificationStack[topIndex];
                _simplificationStack.RemoveAt(topIndex);

                if (range.End <= range.Start + 1)
                {
                    continue;
                }

                Vector2 segmentStart = points[range.Start];
                Vector2 segmentEnd = points[range.End];
                int splitIndex = -1;
                float maxDistanceSquared = -1f;

                for (int i = range.Start + 1; i < range.End; i++)
                {
                    // Point-to-segment distance (not infinite line distance) prevents collapsing
                    // hairpin spikes that reverse back along the chord.
                    float distanceSquared = DistancePointToSegmentSquared(points[i], segmentStart, segmentEnd);
                    if (IsBetterSplitCandidate(points, i, distanceSquared, splitIndex, maxDistanceSquared))
                    {
                        maxDistanceSquared = distanceSquared;
                        splitIndex = i;
                    }
                }

                if (splitIndex > range.Start && maxDistanceSquared > toleranceSquared)
                {
                    _keepFlags[splitIndex] = true;
                    _simplificationStack.Add(new IndexRange(range.Start, splitIndex));
                    _simplificationStack.Add(new IndexRange(splitIndex, range.End));
                }
            }
        }

        private void PrepareKeepFlags(int count)
        {
            _keepFlags.Clear();
            for (int i = 0; i < count; i++)
            {
                _keepFlags.Add(false);
            }
        }

        private void EmitDirectedSpans(List<DirectedSurfaceSpan> destination)
        {
            for (int contourIndex = 0; contourIndex < _workingContours.Count; contourIndex++)
            {
                WorkingContour contour = _workingContours[contourIndex];
                if (contour.Kind == ContourKind.ClosedSolid)
                {
                    EmitClosedContourSpans(contour, contourIndex, destination);
                }
                else
                {
                    EmitOpenChainSpans(contour, contourIndex, destination);
                }
            }

            // Assign dense sequential Ids after all contours have emitted their spans (ADR-002 invariant #1).
            for (int i = 0; i < destination.Count; i++)
            {
                DirectedSurfaceSpan span = destination[i];
                if (span.Id != i)
                {
                    destination[i] = span.WithIndices(i, span.ContourIndex, span.SegmentIndex);
                }
            }
        }

        private void EmitClosedContourSpans(
            WorkingContour contour,
            int contourIndex,
            List<DirectedSurfaceSpan> destination)
        {
            List<Vector2> vertices = contour.Vertices;
            int count = vertices.Count;
            int segmentIndex = 0;

            for (int i = 0; i < count; i++)
            {
                Vector2 start = vertices[i];
                Vector2 end = vertices[(i + 1) % count];
                if (TryBuildSpan(contour, contourIndex, segmentIndex, start, end, contour.Flags, out DirectedSurfaceSpan span))
                {
                    destination.Add(span);
                    segmentIndex++;
                }
            }
        }

        private void EmitOpenChainSpans(
            WorkingContour contour,
            int contourIndex,
            List<DirectedSurfaceSpan> destination)
        {
            List<Vector2> vertices = contour.Vertices;
            SurfaceSpanFlags baseFlags = contour.Flags | SurfaceSpanFlags.IsOpenEdge;
            EdgeSurfacePolicy effectivePolicy = ResolveEffectiveEdgePolicy(contour.EdgePolicy, contour.IsMirrored);
            bool emitForward = effectivePolicy == EdgeSurfacePolicy.BothSides
                || effectivePolicy == EdgeSurfacePolicy.RightSideOnly;
            bool emitReverse = effectivePolicy == EdgeSurfacePolicy.BothSides
                || effectivePolicy == EdgeSurfacePolicy.LeftSideOnly;

            _openContourSpanBuffer.Clear();

            for (int i = 0; i < vertices.Count - 1; i++)
            {
                Vector2 start = vertices[i];
                Vector2 end = vertices[i + 1];

                if (emitForward && TryBuildSpan(contour, contourIndex, 0, start, end, baseFlags, out DirectedSurfaceSpan forwardSpan))
                {
                    _openContourSpanBuffer.Add(forwardSpan);
                }

                if (emitReverse && TryBuildSpan(contour, contourIndex, 0, end, start, baseFlags, out DirectedSurfaceSpan reverseSpan))
                {
                    _openContourSpanBuffer.Add(reverseSpan);
                }
            }

            if (effectivePolicy == EdgeSurfacePolicy.BothSides)
            {
                _openContourSpanBuffer.Sort(OpenSpanComparison);
            }

            for (int i = 0; i < _openContourSpanBuffer.Count; i++)
            {
                DirectedSurfaceSpan span = _openContourSpanBuffer[i];
                destination.Add(span.WithIndices(DirectedSurfaceSpan.InvalidId, contourIndex, i));
            }
        }

        private static bool TryBuildSpan(
            WorkingContour contour,
            int contourIndex,
            int segmentIndex,
            Vector2 start,
            Vector2 end,
            SurfaceSpanFlags baseFlags,
            out DirectedSurfaceSpan span)
        {
            Vector2 delta = end - start;
            float lengthSquared = delta.sqrMagnitude;
            if (lengthSquared <= DirectedSurfaceSpan.MinLengthSquared)
            {
                span = default;
                return false;
            }

            DirectedSurfaceSpan candidate = DirectedSurfaceSpan.Create(
                DirectedSurfaceSpan.InvalidId,
                contour.SourceId,
                contourIndex,
                segmentIndex,
                start,
                end,
                contour.AreaId,
                baseFlags);

            if (!contour.Effector.IsOneWay)
            {
                span = candidate;
                return true;
            }

            if (!PassesOneWayEffector(candidate.OutwardNormal, contour.Effector))
            {
                span = default;
                return false;
            }

            span = new DirectedSurfaceSpan(
                candidate.Id,
                candidate.SourceId,
                candidate.ContourIndex,
                candidate.SegmentIndex,
                candidate.Start,
                candidate.End,
                candidate.OutwardNormal,
                candidate.Length,
                candidate.Bounds,
                candidate.AreaId,
                candidate.Flags | SurfaceSpanFlags.IsOneWayPlatform);
            return true;
        }

        private static bool PassesOneWayEffector(Vector2 outwardNormal, in OneWayEffectorInfo effector)
        {
            Vector2 allowed = effector.AllowedNormalWorld;
            float lengthSquared = allowed.sqrMagnitude;
            if (lengthSquared <= SurfaceOrientationMath.MinVectorLengthSquared)
            {
                return false;
            }

            float inverseLength = 1f / Mathf.Sqrt(lengthSquared);
            Vector2 unitAllowed = new Vector2(allowed.x * inverseLength, allowed.y * inverseLength);
            float dot = Mathf.Clamp(Vector2.Dot(outwardNormal, unitAllowed), -1f, 1f);
            float angleDegrees = Mathf.Acos(dot) * Mathf.Rad2Deg;
            float halfArcDegrees = Mathf.Clamp(effector.SurfaceArcDegrees, 0f, 360f) * 0.5f;
            return angleDegrees <= halfArcDegrees + OneWayAngleToleranceDegrees;
        }

        private static EdgeSurfacePolicy ResolveEffectiveEdgePolicy(EdgeSurfacePolicy policy, bool isMirrored)
        {
            if (!isMirrored || policy == EdgeSurfacePolicy.BothSides)
            {
                return policy;
            }

            // Mirroring flips the handedness of an open chain, swapping its left and right sides (ADR-001).
            return policy == EdgeSurfacePolicy.RightSideOnly
                ? EdgeSurfacePolicy.LeftSideOnly
                : EdgeSurfacePolicy.RightSideOnly;
        }

        private static void MergeCloseVertices(
            ReadOnlySpan<Vector2> source,
            bool isClosed,
            float mergeEpsilon,
            List<Vector2> destination)
        {
            destination.Clear();
            float epsilonSquared = mergeEpsilon * mergeEpsilon;

            for (int i = 0; i < source.Length; i++)
            {
                Vector2 point = CanonicalizeVector(source[i]);
                if (destination.Count == 0
                    || (point - destination[destination.Count - 1]).sqrMagnitude > epsilonSquared)
                {
                    destination.Add(point);
                }
            }

            if (isClosed)
            {
                while (destination.Count > 1
                    && (destination[destination.Count - 1] - destination[0]).sqrMagnitude <= epsilonSquared)
                {
                    destination.RemoveAt(destination.Count - 1);
                }
            }
        }

        private static void RemoveShortEdges(List<Vector2> vertices, bool isClosed, float minEdgeLength)
        {
            float minLengthSquared = minEdgeLength * minEdgeLength;
            int minCount = isClosed ? MinClosedContourVertices : MinOpenChainVertices;

            if (isClosed)
            {
                RemoveShortClosedEdges(vertices, minLengthSquared, minCount);
            }
            else
            {
                RemoveShortOpenEdges(vertices, minLengthSquared);
            }
        }

        private static void RemoveShortClosedEdges(List<Vector2> vertices, float minLengthSquared, int minCount)
        {
            bool removedAny = true;
            while (removedAny && vertices.Count >= minCount)
            {
                removedAny = false;
                for (int i = 0; i < vertices.Count; i++)
                {
                    int nextIndex = (i + 1) % vertices.Count;
                    if ((vertices[nextIndex] - vertices[i]).sqrMagnitude < minLengthSquared)
                    {
                        vertices.RemoveAt(nextIndex);
                        removedAny = true;
                        break;
                    }
                }
            }
        }

        private static void RemoveShortOpenEdges(List<Vector2> vertices, float minLengthSquared)
        {
            int i = 0;
            while (i < vertices.Count - 1 && vertices.Count > MinOpenChainVertices)
            {
                if ((vertices[i + 1] - vertices[i]).sqrMagnitude < minLengthSquared)
                {
                    // Prefer removing interior points so start and end anchors of open chains remain stable.
                    int removeIndex = i + 1 == vertices.Count - 1 ? i : i + 1;
                    vertices.RemoveAt(removeIndex);
                    if (i > 0)
                    {
                        i--;
                    }
                }
                else
                {
                    i++;
                }
            }

            if (vertices.Count == MinOpenChainVertices
                && (vertices[1] - vertices[0]).sqrMagnitude < minLengthSquared)
            {
                vertices.Clear();
            }
        }

        private static bool ValidateCleanedContour(
            List<Vector2> vertices,
            bool isClosed,
            in ContourNormalizationOptions options,
            int sourceId,
            List<GeometryDiagnostic> diagnostics,
            out float signedArea)
        {
            signedArea = 0f;
            int minVertices = isClosed ? MinClosedContourVertices : MinOpenChainVertices;

            if (vertices.Count < minVertices)
            {
                AddDiagnostic(
                    diagnostics,
                    GeometryDiagnosticCode.DegenerateContour,
                    GeometryDiagnosticSeverity.Warning,
                    sourceId,
                    vertices.Count > 0 ? vertices[0] : Vector2.zero,
                    "Contour collapsed below minimum vertex count after cleanup.");
                return false;
            }

            if (!isClosed)
            {
                return true;
            }

            signedArea = ComputeSignedArea(vertices);
            if (Mathf.Abs(signedArea) <= options.MinContourArea)
            {
                // Symmetric figure-8 / bowtie contours cancel out to zero signed area; still
                // surface the self-intersection diagnostic before discarding them as degenerate.
                if (options.DetectSelfIntersections && diagnostics != null)
                {
                    DetectSelfIntersection(vertices, isClosed: true, sourceId, diagnostics);
                }

                AddDiagnostic(
                    diagnostics,
                    GeometryDiagnosticCode.DegenerateContour,
                    GeometryDiagnosticSeverity.Warning,
                    sourceId,
                    vertices[0],
                    "Closed contour area is at or below MinContourArea.");
                return false;
            }

            return true;
        }

        private static int FindCanonicalSimplificationAnchor(List<Vector2> vertices, float maxDeviation)
        {
            int count = vertices.Count;
            float toleranceSquared = maxDeviation * maxDeviation;
            int bestCornerIndex = -1;
            int bestAnyIndex = 0;

            for (int i = 0; i < count; i++)
            {
                Vector2 current = vertices[i];
                if (CompareVector2(current, vertices[bestAnyIndex]) < 0)
                {
                    bestAnyIndex = i;
                }

                Vector2 previous = vertices[(i - 1 + count) % count];
                Vector2 next = vertices[(i + 1) % count];
                float localDeviationSquared = DistancePointToSegmentSquared(current, previous, next);
                if (localDeviationSquared > toleranceSquared)
                {
                    if (bestCornerIndex < 0 || CompareVector2(current, vertices[bestCornerIndex]) < 0)
                    {
                        bestCornerIndex = i;
                    }
                }
            }

            return bestCornerIndex >= 0 ? bestCornerIndex : bestAnyIndex;
        }

        private static int FindFarthestVertexFromOrigin(List<Vector2> vertices)
        {
            Vector2 origin = vertices[0];
            int bestIndex = 1;
            float bestDistanceSquared = -1f;

            for (int i = 1; i < vertices.Count; i++)
            {
                float distanceSquared = (vertices[i] - origin).sqrMagnitude;
                if (IsBetterSplitCandidate(vertices, i, distanceSquared, bestIndex, bestDistanceSquared))
                {
                    bestDistanceSquared = distanceSquared;
                    bestIndex = i;
                }
            }

            return bestIndex;
        }

        private static bool IsBetterSplitCandidate(
            List<Vector2> points,
            int candidateIndex,
            float candidateDistanceSquared,
            int currentBestIndex,
            float currentBestDistanceSquared)
        {
            if (currentBestIndex < 0 || candidateDistanceSquared > currentBestDistanceSquared + DistanceTieEpsilon)
            {
                return true;
            }

            if (Mathf.Abs(candidateDistanceSquared - currentBestDistanceSquared) <= DistanceTieEpsilon)
            {
                return CompareVector2(points[candidateIndex], points[currentBestIndex]) < 0;
            }

            return false;
        }

        private static void RotateToLexMinVertex(List<Vector2> vertices)
        {
            int minIndex = 0;
            for (int i = 1; i < vertices.Count; i++)
            {
                if (CompareVector2(vertices[i], vertices[minIndex]) < 0)
                {
                    minIndex = i;
                }
            }

            RotateListLeft(vertices, minIndex);
        }

        private static void RotateListLeft(List<Vector2> vertices, int offset)
        {
            int count = vertices.Count;
            if (count <= 1)
            {
                return;
            }

            int shift = ((offset % count) + count) % count;
            if (shift == 0)
            {
                return;
            }

            vertices.Reverse(0, shift);
            vertices.Reverse(shift, count - shift);
            vertices.Reverse(0, count);
        }

        private static void CanonicalizeOpenChainDirection(List<Vector2> vertices)
        {
            int left = 0;
            int right = vertices.Count - 1;
            while (left < right)
            {
                int cmp = CompareVector2(vertices[left], vertices[right]);
                if (cmp < 0)
                {
                    return;
                }

                if (cmp > 0)
                {
                    vertices.Reverse();
                    return;
                }

                left++;
                right--;
            }
        }

        private static bool IsContourStrictlyInside(List<Vector2> inner, List<Vector2> outer)
        {
            for (int i = 0; i < inner.Count; i++)
            {
                Vector2 vertex = inner[i];
                if (!IsPointOnPolygonBoundary(vertex, outer, PointOnSegmentEpsilon))
                {
                    return IsPointStrictlyInsidePolygon(vertex, outer);
                }
            }

            for (int i = 0; i < inner.Count; i++)
            {
                Vector2 midpoint = (inner[i] + inner[(i + 1) % inner.Count]) * 0.5f;
                if (!IsPointOnPolygonBoundary(midpoint, outer, PointOnSegmentEpsilon))
                {
                    return IsPointStrictlyInsidePolygon(midpoint, outer);
                }
            }

            return false;
        }

        private static bool IsPointStrictlyInsidePolygon(Vector2 point, List<Vector2> polygon)
        {
            int count = polygon.Count;
            bool isInside = false;
            for (int i = 0, j = count - 1; i < count; j = i++)
            {
                Vector2 a = polygon[j];
                Vector2 b = polygon[i];
                bool crossesHorizontalRay = (a.y > point.y) != (b.y > point.y);
                if (!crossesHorizontalRay)
                {
                    continue;
                }

                float intersectionX = a.x + (((point.y - a.y) * (b.x - a.x)) / (b.y - a.y));
                if (point.x < intersectionX)
                {
                    isInside = !isInside;
                }
            }

            return isInside;
        }

        private static bool IsPointOnPolygonBoundary(Vector2 point, ReadOnlySpan<Vector2> polygon, float epsilon)
        {
            float epsilonSquared = epsilon * epsilon;
            int count = polygon.Length;
            for (int i = 0; i < count; i++)
            {
                if (DistancePointToSegmentSquared(point, polygon[i], polygon[(i + 1) % count]) <= epsilonSquared)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsPointOnPolygonBoundary(Vector2 point, List<Vector2> polygon, float epsilon)
        {
            float epsilonSquared = epsilon * epsilon;
            int count = polygon.Count;
            for (int i = 0; i < count; i++)
            {
                if (DistancePointToSegmentSquared(point, polygon[i], polygon[(i + 1) % count]) <= epsilonSquared)
                {
                    return true;
                }
            }

            return false;
        }

        private static void DetectSelfIntersection(WorkingContour contour, List<GeometryDiagnostic> diagnostics)
        {
            DetectSelfIntersection(
                contour.Vertices,
                contour.Kind == ContourKind.ClosedSolid,
                contour.SourceId,
                diagnostics);
        }

        private static void DetectSelfIntersection(
            List<Vector2> vertices,
            bool isClosed,
            int sourceId,
            List<GeometryDiagnostic> diagnostics)
        {
            int edgeCount = isClosed ? vertices.Count : vertices.Count - 1;

            for (int i = 0; i < edgeCount; i++)
            {
                Vector2 a1 = vertices[i];
                Vector2 a2 = vertices[(i + 1) % vertices.Count];

                for (int j = i + 2; j < edgeCount; j++)
                {
                    if (isClosed && i == 0 && j == edgeCount - 1)
                    {
                        continue;
                    }

                    Vector2 b1 = vertices[j];
                    Vector2 b2 = vertices[(j + 1) % vertices.Count];
                    if (SegmentsIntersect(a1, a2, b1, b2, out Vector2 intersectionPoint))
                    {
                        AddDiagnostic(
                            diagnostics,
                            GeometryDiagnosticCode.SelfIntersection,
                            GeometryDiagnosticSeverity.Warning,
                            sourceId,
                            intersectionPoint,
                            "Contour has self-intersecting non-adjacent edges.");
                        return;
                    }
                }
            }
        }

        private static bool SegmentsIntersect(
            Vector2 a1,
            Vector2 a2,
            Vector2 b1,
            Vector2 b2,
            out Vector2 intersectionPoint)
        {
            intersectionPoint = Vector2.zero;

            if (Mathf.Max(a1.x, a2.x) < Mathf.Min(b1.x, b2.x) - PointOnSegmentEpsilon
                || Mathf.Max(b1.x, b2.x) < Mathf.Min(a1.x, a2.x) - PointOnSegmentEpsilon
                || Mathf.Max(a1.y, a2.y) < Mathf.Min(b1.y, b2.y) - PointOnSegmentEpsilon
                || Mathf.Max(b1.y, b2.y) < Mathf.Min(a1.y, a2.y) - PointOnSegmentEpsilon)
            {
                return false;
            }

            float d1 = Cross(b2 - b1, a1 - b1);
            float d2 = Cross(b2 - b1, a2 - b1);
            float d3 = Cross(a2 - a1, b1 - a1);
            float d4 = Cross(a2 - a1, b2 - a1);

            bool straddlesB = (d1 > IntersectionOrientationEpsilon && d2 < -IntersectionOrientationEpsilon)
                || (d1 < -IntersectionOrientationEpsilon && d2 > IntersectionOrientationEpsilon);
            bool straddlesA = (d3 > IntersectionOrientationEpsilon && d4 < -IntersectionOrientationEpsilon)
                || (d3 < -IntersectionOrientationEpsilon && d4 > IntersectionOrientationEpsilon);

            if (straddlesA && straddlesB)
            {
                float denom = Cross(a2 - a1, b2 - b1);
                float t = Mathf.Abs(denom) > IntersectionOrientationEpsilon
                    ? Cross(b1 - a1, b2 - b1) / denom
                    : 0.5f;
                intersectionPoint = a1 + ((a2 - a1) * Mathf.Clamp01(t));
                return true;
            }

            float epsSq = PointOnSegmentEpsilon * PointOnSegmentEpsilon;
            if (DistancePointToSegmentSquared(a1, b1, b2) <= epsSq)
            {
                intersectionPoint = a1;
                return true;
            }

            if (DistancePointToSegmentSquared(a2, b1, b2) <= epsSq)
            {
                intersectionPoint = a2;
                return true;
            }

            if (DistancePointToSegmentSquared(b1, a1, a2) <= epsSq)
            {
                intersectionPoint = b1;
                return true;
            }

            if (DistancePointToSegmentSquared(b2, a1, a2) <= epsSq)
            {
                intersectionPoint = b2;
                return true;
            }

            return false;
        }

        private static float DistancePointToSegmentSquared(Vector2 point, Vector2 segmentStart, Vector2 segmentEnd)
        {
            Vector2 ab = segmentEnd - segmentStart;
            float abLengthSquared = ab.sqrMagnitude;
            if (abLengthSquared <= DirectedSurfaceSpan.MinLengthSquared)
            {
                return (point - segmentStart).sqrMagnitude;
            }

            float t = Mathf.Clamp01(Vector2.Dot(point - segmentStart, ab) / abLengthSquared);
            Vector2 closest = new Vector2(segmentStart.x + (ab.x * t), segmentStart.y + (ab.y * t));
            return (point - closest).sqrMagnitude;
        }

        private static float Cross(Vector2 a, Vector2 b)
        {
            return (a.x * b.y) - (a.y * b.x);
        }

        private static float ComputeSignedArea(List<Vector2> vertices)
        {
            int count = vertices.Count;
            if (count < MinClosedContourVertices)
            {
                return 0f;
            }

            double doubledArea = 0.0;
            for (int i = 0; i < count; i++)
            {
                Vector2 current = vertices[i];
                Vector2 next = vertices[(i + 1) % count];
                doubledArea += ((double)current.x * next.y) - ((double)next.x * current.y);
            }

            return (float)(doubledArea * 0.5);
        }

        private static Rect ComputeBounds(List<Vector2> vertices)
        {
            if (vertices.Count == 0)
            {
                return Rect.zero;
            }

            float minX = vertices[0].x;
            float minY = vertices[0].y;
            float maxX = minX;
            float maxY = minY;

            for (int i = 1; i < vertices.Count; i++)
            {
                Vector2 point = vertices[i];
                if (point.x < minX)
                {
                    minX = point.x;
                }

                if (point.y < minY)
                {
                    minY = point.y;
                }

                if (point.x > maxX)
                {
                    maxX = point.x;
                }

                if (point.y > maxY)
                {
                    maxY = point.y;
                }
            }

            return Rect.MinMaxRect(minX, minY, maxX, maxY);
        }

        private static bool BoundsContains(Rect outer, Rect inner, float epsilon)
        {
            return inner.xMin >= outer.xMin - epsilon
                && inner.yMin >= outer.yMin - epsilon
                && inner.xMax <= outer.xMax + epsilon
                && inner.yMax <= outer.yMax + epsilon;
        }

        private static bool AreAllVerticesFinite(ReadOnlySpan<Vector2> vertices)
        {
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector2 point = vertices[i];
                if (float.IsNaN(point.x) || float.IsInfinity(point.x)
                    || float.IsNaN(point.y) || float.IsInfinity(point.y))
                {
                    return false;
                }
            }

            return true;
        }

        private static Vector2 CanonicalizeVector(Vector2 value)
        {
            // Normalize -0f to +0f so canonical comparisons and hashes are bitwise reproducible.
            float x = value.x == 0f ? 0f : value.x;
            float y = value.y == 0f ? 0f : value.y;
            return new Vector2(x, y);
        }

        private static Vector2 SanitizePosition(Vector2 value)
        {
            float x = float.IsNaN(value.x) || float.IsInfinity(value.x) ? 0f : value.x;
            float y = float.IsNaN(value.y) || float.IsInfinity(value.y) ? 0f : value.y;
            return new Vector2(x, y);
        }

        private static int CompareVector2(Vector2 a, Vector2 b)
        {
            int cmp = a.x.CompareTo(b.x);
            return cmp != 0 ? cmp : a.y.CompareTo(b.y);
        }

        private static int CompareWorkingContours(WorkingContour a, WorkingContour b)
        {
            // Canonical geometric key from ADR-002 section 3.4; SourceId is the final tie-breaker only.
            int cmp = a.Bounds.xMin.CompareTo(b.Bounds.xMin);
            if (cmp != 0)
            {
                return cmp;
            }

            cmp = a.Bounds.yMin.CompareTo(b.Bounds.yMin);
            if (cmp != 0)
            {
                return cmp;
            }

            cmp = a.Bounds.xMax.CompareTo(b.Bounds.xMax);
            if (cmp != 0)
            {
                return cmp;
            }

            cmp = a.Bounds.yMax.CompareTo(b.Bounds.yMax);
            if (cmp != 0)
            {
                return cmp;
            }

            cmp = a.SignedArea.CompareTo(b.SignedArea);
            if (cmp != 0)
            {
                return cmp;
            }

            cmp = a.Vertices.Count.CompareTo(b.Vertices.Count);
            if (cmp != 0)
            {
                return cmp;
            }

            cmp = CompareVector2(a.Vertices[0], b.Vertices[0]);
            if (cmp != 0)
            {
                return cmp;
            }

            cmp = a.AreaId.CompareTo(b.AreaId);
            if (cmp != 0)
            {
                return cmp;
            }

            cmp = ((ushort)a.Flags).CompareTo((ushort)b.Flags);
            if (cmp != 0)
            {
                return cmp;
            }

            return a.SourceId.CompareTo(b.SourceId);
        }

        private static int CompareOpenSpans(DirectedSurfaceSpan a, DirectedSurfaceSpan b)
        {
            int cmp = CompareVector2(a.Start, b.Start);
            if (cmp != 0)
            {
                return cmp;
            }

            cmp = CompareVector2(a.End, b.End);
            if (cmp != 0)
            {
                return cmp;
            }

            return CompareVector2(a.OutwardNormal, b.OutwardNormal);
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

            return CompareVector2(a.Position, b.Position);
        }

        private static void SortDiagnostics(List<GeometryDiagnostic> diagnostics)
        {
            if (diagnostics != null && diagnostics.Count > 1)
            {
                diagnostics.Sort(DiagnosticComparison);
            }
        }

        private static void AddDiagnostic(
            List<GeometryDiagnostic> diagnostics,
            GeometryDiagnosticCode code,
            GeometryDiagnosticSeverity severity,
            int sourceId,
            Vector2 position,
            string message)
        {
            if (diagnostics == null)
            {
                return;
            }

            diagnostics.Add(new GeometryDiagnostic(code, severity, sourceId, position, message));
        }

        private readonly struct IndexRange
        {
            public int Start { get; }
            public int End { get; }

            public IndexRange(int start, int end)
            {
                Start = start;
                End = end;
            }
        }

        private sealed class WorkingContour
        {
            public readonly List<Vector2> Vertices = new List<Vector2>();
            public int SourceId;
            public byte AreaId;
            public ContourKind Kind;
            public EdgeSurfacePolicy EdgePolicy;
            public bool IsMirrored;
            public SurfaceSpanFlags Flags;
            public OneWayEffectorInfo Effector;
            public bool CancelSharedInternalEdges;
            public float SignedArea;
            public Rect Bounds;
        }
    }
}
