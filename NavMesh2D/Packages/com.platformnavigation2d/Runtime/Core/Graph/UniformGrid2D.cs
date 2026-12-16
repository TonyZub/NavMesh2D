// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Flat CSR 2D uniform grid spatial index for zero-GC nearest-surface queries.

using System;
using UnityEngine;
using PlatformNavigation2D.Core.Geometry;

namespace PlatformNavigation2D.Core.Graph
{
    /// <summary>
    /// Flat CSR 2D uniform spatial grid indexing <see cref="WalkableSubspan"/> bounds for strictly
    /// zero-allocation nearest-surface queries (see ADR-005 section 2.2 and 3.3.1).
    /// </summary>
    public sealed class UniformGrid2D
    {
        /// <summary>
        /// Hard upper bound on grid cell count to cap memory usage on sparse or large worlds.
        /// </summary>
        public const int MaxGridCells = 65536;

        /// <summary>
        /// Minimum cell size in world units.
        /// </summary>
        public const float MinCellSize = 0.5f;

        /// <summary>
        /// Maximum default cell size in world units before adaptive scaling for <see cref="MaxGridCells"/>.
        /// </summary>
        public const float MaxCellSize = 16f;

        private const float DistanceTieBreakEpsilon = 1e-6f;

        private readonly int[] _cellOffsets;
        private readonly int[] _subspanIndices;

        /// <summary>
        /// World-space bounding rectangle covered by this grid.
        /// </summary>
        public Rect Bounds { get; }

        /// <summary>
        /// Uniform cell side length in world units.
        /// </summary>
        public float CellSize { get; }

        /// <summary>
        /// Number of horizontal grid columns.
        /// </summary>
        public int Columns { get; }

        /// <summary>
        /// Number of vertical grid rows.
        /// </summary>
        public int Rows { get; }

        /// <summary>
        /// Total number of grid cells (<c>Columns * Rows</c>).
        /// </summary>
        public int CellCount => Columns * Rows;

        /// <summary>
        /// Total number of subspan index entries stored across all cells.
        /// </summary>
        public int EntryCount => _subspanIndices.Length;

        /// <summary>
        /// Estimates the managed memory footprint of this spatial grid in bytes without reflection or GC (ADR-008).
        /// </summary>
        /// <returns>Estimated footprint in bytes.</returns>
        public long EstimateMemoryBytes()
        {
            const long GridObjectHeaderBytes = 64L;
            const long ArrayHeaderBytes = 24L;
            long offsetsBytes = ArrayHeaderBytes + ((long)_cellOffsets.Length * sizeof(int));
            long indicesBytes = ArrayHeaderBytes + ((long)_subspanIndices.Length * sizeof(int));
            return GridObjectHeaderBytes + offsetsBytes + indicesBytes;
        }

        /// <summary>
        /// Initializes a <see cref="UniformGrid2D"/> from precomputed CSR arrays.
        /// </summary>
        /// <param name="bounds">World-space grid bounds.</param>
        /// <param name="cellSize">Cell side length in world units (&gt; 0).</param>
        /// <param name="columns">Grid column count (&gt;= 0).</param>
        /// <param name="rows">Grid row count (&gt;= 0).</param>
        /// <param name="cellOffsets">CSR cell offset array of length <c>columns * rows + 1</c>.</param>
        /// <param name="subspanIndices">Flat array of indexed <see cref="WalkableSubspan"/> ids.</param>
        public UniformGrid2D(
            Rect bounds,
            float cellSize,
            int columns,
            int rows,
            int[] cellOffsets,
            int[] subspanIndices)
        {
            Bounds = bounds;
            CellSize = cellSize > 0f ? cellSize : MinCellSize;
            Columns = columns < 0 ? 0 : columns;
            Rows = rows < 0 ? 0 : rows;
            _cellOffsets = cellOffsets ?? Array.Empty<int>();
            _subspanIndices = subspanIndices ?? Array.Empty<int>();
        }

        /// <summary>
        /// Creates an empty <see cref="UniformGrid2D"/> containing no indexed subspans.
        /// </summary>
        /// <returns>Empty spatial index.</returns>
        public static UniformGrid2D CreateEmpty()
        {
            return new UniformGrid2D(Rect.zero, MinCellSize, 0, 0, new int[] { 0 }, Array.Empty<int>());
        }

        /// <summary>
        /// Builds a deterministic CSR <see cref="UniformGrid2D"/> covering all <paramref name="subspans"/>.
        /// </summary>
        /// <param name="spans">Backing span array.</param>
        /// <param name="subspans">Walkable subspan array to index.</param>
        /// <param name="desiredCellSize">Preferred cell size in world units (clamped and adaptively scaled).</param>
        /// <returns>Constructed <see cref="UniformGrid2D"/>.</returns>
        public static UniformGrid2D Build(
            DirectedSurfaceSpan[] spans,
            WalkableSubspan[] subspans,
            float desiredCellSize)
        {
            if (spans == null || subspans == null || subspans.Length == 0)
            {
                return CreateEmpty();
            }

            Rect bounds = ComputeSubspansBounds(spans, subspans);
            float cellSize = SelectAdaptiveCellSize(bounds, desiredCellSize, out int columns, out int rows);
            int cellCount = columns * rows;

            int[] cellCounts = new int[cellCount];
            for (int i = 0; i < subspans.Length; i++)
            {
                GetSubspanCellRange(
                    spans,
                    subspans[i],
                    bounds,
                    cellSize,
                    columns,
                    rows,
                    out int minCol,
                    out int maxCol,
                    out int minRow,
                    out int maxRow);

                for (int row = minRow; row <= maxRow; row++)
                {
                    int rowOffset = row * columns;
                    for (int col = minCol; col <= maxCol; col++)
                    {
                        cellCounts[rowOffset + col]++;
                    }
                }
            }

            int[] cellOffsets = new int[cellCount + 1];
            int totalEntries = 0;
            for (int c = 0; c < cellCount; c++)
            {
                cellOffsets[c] = totalEntries;
                totalEntries += cellCounts[c];
            }

            cellOffsets[cellCount] = totalEntries;

            int[] writeCursors = new int[cellCount];
            Array.Copy(cellOffsets, writeCursors, cellCount);
            int[] subspanIndices = totalEntries > 0 ? new int[totalEntries] : Array.Empty<int>();

            for (int i = 0; i < subspans.Length; i++)
            {
                GetSubspanCellRange(
                    spans,
                    subspans[i],
                    bounds,
                    cellSize,
                    columns,
                    rows,
                    out int minCol,
                    out int maxCol,
                    out int minRow,
                    out int maxRow);

                for (int row = minRow; row <= maxRow; row++)
                {
                    int rowOffset = row * columns;
                    for (int col = minCol; col <= maxCol; col++)
                    {
                        int cellIndex = rowOffset + col;
                        subspanIndices[writeCursors[cellIndex]++] = i;
                    }
                }
            }

            return new UniformGrid2D(bounds, cellSize, columns, rows, cellOffsets, subspanIndices);
        }

        /// <summary>
        /// Finds the nearest point on any walkable subspan permitted by <paramref name="areaMask"/>
        /// within <paramref name="maxDistance"/> of <paramref name="queryPoint"/> with strictly 0 B GC.
        /// </summary>
        /// <param name="spans">Backing span array.</param>
        /// <param name="subspans">Backing subspan array.</param>
        /// <param name="queryPoint">Query point in target graph space.</param>
        /// <param name="maxDistance">Maximum Euclidean search radius in world units (&gt;= 0).</param>
        /// <param name="areaMask">32-bit navigation area inclusion mask.</param>
        /// <param name="projection">Closest matching <see cref="SurfacePoint"/>, or <see cref="SurfacePoint.Invalid"/> when not found.</param>
        /// <returns><c>true</c> if a valid surface point was found within <paramref name="maxDistance"/>; otherwise <c>false</c>.</returns>
        public bool TryFindNearestSurfacePoint(
            DirectedSurfaceSpan[] spans,
            WalkableSubspan[] subspans,
            Vector2 queryPoint,
            float maxDistance,
            int areaMask,
            out SurfacePoint projection)
        {
            projection = SurfacePoint.Invalid;

            if (spans == null || subspans == null || subspans.Length == 0
                || Columns <= 0 || Rows <= 0 || areaMask == 0
                || float.IsNaN(queryPoint.x) || float.IsInfinity(queryPoint.x)
                || float.IsNaN(queryPoint.y) || float.IsInfinity(queryPoint.y)
                || float.IsNaN(maxDistance) || maxDistance < 0f)
            {
                return false;
            }

            float maxDistanceSquared = float.IsInfinity(maxDistance) ? float.MaxValue : maxDistance * maxDistance;
            if (DistancePointToRectSquared(queryPoint, Bounds) > maxDistanceSquared)
            {
                return false;
            }

            int centerCol = ClampColumn(Mathf.FloorToInt((queryPoint.x - Bounds.xMin) / CellSize));
            int centerRow = ClampRow(Mathf.FloorToInt((queryPoint.y - Bounds.yMin) / CellSize));

            bool found = false;
            float bestDistanceSquared = maxDistanceSquared;
            int bestSubspanId = int.MaxValue;
            float bestParametricT = 0f;
            Vector2 bestPosition = Vector2.zero;

            int maxColRing = Mathf.Max(centerCol, (Columns - 1) - centerCol);
            int maxRowRing = Mathf.Max(centerRow, (Rows - 1) - centerRow);
            int maxPossibleRing = Mathf.Max(maxColRing, maxRowRing);

            for (int ring = 0; ring <= maxPossibleRing; ring++)
            {
                float searchRadius = bestDistanceSquared < float.MaxValue
                    ? Mathf.Sqrt(bestDistanceSquared)
                    : float.PositiveInfinity;

                ComputeReachableCellWindow(
                    queryPoint,
                    searchRadius,
                    out int reachMinCol,
                    out int reachMaxCol,
                    out int reachMinRow,
                    out int reachMaxRow);

                if (!RingIntersectsWindow(centerCol, centerRow, ring, reachMinCol, reachMaxCol, reachMinRow, reachMaxRow))
                {
                    if (ring > 0)
                    {
                        break;
                    }

                    continue;
                }

                EvaluateRing(
                    spans,
                    subspans,
                    queryPoint,
                    areaMask,
                    centerCol,
                    centerRow,
                    ring,
                    reachMinCol,
                    reachMaxCol,
                    reachMinRow,
                    reachMaxRow,
                    ref found,
                    ref bestDistanceSquared,
                    ref bestSubspanId,
                    ref bestParametricT,
                    ref bestPosition);
            }

            if (!found)
            {
                return false;
            }

            WalkableSubspan bestSubspan = subspans[bestSubspanId];
            DirectedSurfaceSpan bestSpan = spans[bestSubspan.SpanId];
            projection = new SurfacePoint(
                bestSubspan.SpanId,
                bestSubspan.Id,
                bestParametricT,
                bestPosition,
                bestSpan.OutwardNormal,
                bestSubspan.AreaId,
                Mathf.Sqrt(bestDistanceSquared));
            return true;
        }

        internal int[] RawCellOffsets => _cellOffsets;

        internal int[] RawSubspanIndices => _subspanIndices;

        internal bool TryFindNearestSurfacePointFiltered(
            DirectedSurfaceSpan[] spans,
            WalkableSubspan[] subspans,
            Vector2 localQueryPoint,
            float maxDistance,
            int areaMask,
            bool[] subspanRotationValid,
            ushort[] subspanBlockCounts,
            in IslandTransform2D islandTransform,
            DynamicNavigationWorld obstacleWorld,
            out SurfacePoint projection)
        {
            projection = SurfacePoint.Invalid;

            if (spans == null || subspans == null || subspans.Length == 0
                || Columns <= 0 || Rows <= 0 || areaMask == 0
                || float.IsNaN(localQueryPoint.x) || float.IsInfinity(localQueryPoint.x)
                || float.IsNaN(localQueryPoint.y) || float.IsInfinity(localQueryPoint.y)
                || float.IsNaN(maxDistance) || maxDistance < 0f)
            {
                return false;
            }

            float maxDistanceSquared = float.IsInfinity(maxDistance) ? float.MaxValue : maxDistance * maxDistance;
            if (DistancePointToRectSquared(localQueryPoint, Bounds) > maxDistanceSquared)
            {
                return false;
            }

            int centerCol = ClampColumn(Mathf.FloorToInt((localQueryPoint.x - Bounds.xMin) / CellSize));
            int centerRow = ClampRow(Mathf.FloorToInt((localQueryPoint.y - Bounds.yMin) / CellSize));

            bool found = false;
            float bestDistanceSquared = maxDistanceSquared;
            int bestSubspanId = int.MaxValue;
            float bestParametricT = 0f;
            Vector2 bestPosition = Vector2.zero;

            int maxColRing = Mathf.Max(centerCol, (Columns - 1) - centerCol);
            int maxRowRing = Mathf.Max(centerRow, (Rows - 1) - centerRow);
            int maxPossibleRing = Mathf.Max(maxColRing, maxRowRing);

            for (int ring = 0; ring <= maxPossibleRing; ring++)
            {
                float searchRadius = bestDistanceSquared < float.MaxValue
                    ? Mathf.Sqrt(bestDistanceSquared)
                    : float.PositiveInfinity;

                ComputeReachableCellWindow(
                    localQueryPoint,
                    searchRadius,
                    out int reachMinCol,
                    out int reachMaxCol,
                    out int reachMinRow,
                    out int reachMaxRow);

                if (!RingIntersectsWindow(centerCol, centerRow, ring, reachMinCol, reachMaxCol, reachMinRow, reachMaxRow))
                {
                    if (ring > 0)
                    {
                        break;
                    }

                    continue;
                }

                EvaluateRingFiltered(
                    spans,
                    subspans,
                    localQueryPoint,
                    areaMask,
                    subspanRotationValid,
                    subspanBlockCounts,
                    islandTransform,
                    obstacleWorld,
                    centerCol,
                    centerRow,
                    ring,
                    reachMinCol,
                    reachMaxCol,
                    reachMinRow,
                    reachMaxRow,
                    ref found,
                    ref bestDistanceSquared,
                    ref bestSubspanId,
                    ref bestParametricT,
                    ref bestPosition);
            }

            if (!found)
            {
                return false;
            }

            WalkableSubspan bestSubspan = subspans[bestSubspanId];
            DirectedSurfaceSpan bestSpan = spans[bestSubspan.SpanId];
            projection = new SurfacePoint(
                bestSubspan.SpanId,
                bestSubspan.Id,
                bestParametricT,
                bestPosition,
                bestSpan.OutwardNormal,
                bestSubspan.AreaId,
                Mathf.Sqrt(bestDistanceSquared));
            return true;
        }

        private void EvaluateRingFiltered(
            DirectedSurfaceSpan[] spans,
            WalkableSubspan[] subspans,
            Vector2 localQueryPoint,
            int areaMask,
            bool[] subspanRotationValid,
            ushort[] subspanBlockCounts,
            in IslandTransform2D islandTransform,
            DynamicNavigationWorld obstacleWorld,
            int centerCol,
            int centerRow,
            int ring,
            int reachMinCol,
            int reachMaxCol,
            int reachMinRow,
            int reachMaxRow,
            ref bool found,
            ref float bestDistanceSquared,
            ref int bestSubspanId,
            ref float bestParametricT,
            ref Vector2 bestPosition)
        {
            if (ring == 0)
            {
                EvaluateCellFiltered(
                    spans, subspans, localQueryPoint, areaMask,
                    subspanRotationValid, subspanBlockCounts, islandTransform, obstacleWorld,
                    centerCol, centerRow,
                    ref found, ref bestDistanceSquared, ref bestSubspanId, ref bestParametricT, ref bestPosition);
                return;
            }

            int minCol = Mathf.Max(centerCol - ring, reachMinCol);
            int maxCol = Mathf.Min(centerCol + ring, reachMaxCol);
            int topRow = centerRow + ring;
            int bottomRow = centerRow - ring;

            if (bottomRow >= reachMinRow && bottomRow <= reachMaxRow)
            {
                for (int col = minCol; col <= maxCol; col++)
                {
                    EvaluateCellFiltered(
                        spans, subspans, localQueryPoint, areaMask,
                        subspanRotationValid, subspanBlockCounts, islandTransform, obstacleWorld,
                        col, bottomRow,
                        ref found, ref bestDistanceSquared, ref bestSubspanId, ref bestParametricT, ref bestPosition);
                }
            }

            if (topRow >= reachMinRow && topRow <= reachMaxRow)
            {
                for (int col = minCol; col <= maxCol; col++)
                {
                    EvaluateCellFiltered(
                        spans, subspans, localQueryPoint, areaMask,
                        subspanRotationValid, subspanBlockCounts, islandTransform, obstacleWorld,
                        col, topRow,
                        ref found, ref bestDistanceSquared, ref bestSubspanId, ref bestParametricT, ref bestPosition);
                }
            }

            int innerMinRow = Mathf.Max(bottomRow + 1, reachMinRow);
            int innerMaxRow = Mathf.Min(topRow - 1, reachMaxRow);
            int leftCol = centerCol - ring;
            int rightCol = centerCol + ring;

            if (leftCol >= reachMinCol && leftCol <= reachMaxCol)
            {
                for (int row = innerMinRow; row <= innerMaxRow; row++)
                {
                    EvaluateCellFiltered(
                        spans, subspans, localQueryPoint, areaMask,
                        subspanRotationValid, subspanBlockCounts, islandTransform, obstacleWorld,
                        leftCol, row,
                        ref found, ref bestDistanceSquared, ref bestSubspanId, ref bestParametricT, ref bestPosition);
                }
            }

            if (rightCol >= reachMinCol && rightCol <= reachMaxCol)
            {
                for (int row = innerMinRow; row <= innerMaxRow; row++)
                {
                    EvaluateCellFiltered(
                        spans, subspans, localQueryPoint, areaMask,
                        subspanRotationValid, subspanBlockCounts, islandTransform, obstacleWorld,
                        rightCol, row,
                        ref found, ref bestDistanceSquared, ref bestSubspanId, ref bestParametricT, ref bestPosition);
                }
            }
        }

        private void EvaluateCellFiltered(
            DirectedSurfaceSpan[] spans,
            WalkableSubspan[] subspans,
            Vector2 localQueryPoint,
            int areaMask,
            bool[] subspanRotationValid,
            ushort[] subspanBlockCounts,
            in IslandTransform2D islandTransform,
            DynamicNavigationWorld obstacleWorld,
            int col,
            int row,
            ref bool found,
            ref float bestDistanceSquared,
            ref int bestSubspanId,
            ref float bestParametricT,
            ref Vector2 bestPosition)
        {
            int cellIndex = (row * Columns) + col;
            int start = _cellOffsets[cellIndex];
            int end = _cellOffsets[cellIndex + 1];

            for (int i = start; i < end; i++)
            {
                int subspanId = _subspanIndices[i];
                if (subspanRotationValid != null && !subspanRotationValid[subspanId])
                {
                    continue;
                }

                WalkableSubspan subspan = subspans[subspanId];
                if ((areaMask & (1 << subspan.AreaId)) == 0)
                {
                    continue;
                }

                DirectedSurfaceSpan span = spans[subspan.SpanId];
                Vector2 segStart = span.EvaluatePoint(subspan.StartT);
                Vector2 segEnd = span.EvaluatePoint(subspan.EndT);

                float localT = ProjectOntoSegment(localQueryPoint, segStart, segEnd, out Vector2 closestPoint);
                float distanceSquared = (localQueryPoint - closestPoint).sqrMagnitude;

                bool isStrictlyCloser = distanceSquared < bestDistanceSquared - DistanceTieBreakEpsilon;
                bool isTieBetter = found
                    && Mathf.Abs(distanceSquared - bestDistanceSquared) <= DistanceTieBreakEpsilon
                    && subspan.Id < bestSubspanId;
                bool isFirstWithinMax = !found && distanceSquared <= bestDistanceSquared;

                if (!(isStrictlyCloser || isTieBetter || isFirstWithinMax))
                {
                    continue;
                }

                if (obstacleWorld != null
                    && subspanBlockCounts != null
                    && subspanBlockCounts[subspanId] > 0)
                {
                    Vector2 worldPoint = islandTransform.LocalToWorldPoint(closestPoint);
                    if (obstacleWorld.IsPointBlockedByActiveObstacle(worldPoint, subspan.AreaId))
                    {
                        continue;
                    }
                }

                found = true;
                bestDistanceSquared = distanceSquared;
                bestSubspanId = subspan.Id;
                bestParametricT = subspan.StartT + ((subspan.EndT - subspan.StartT) * localT);
                bestPosition = closestPoint;
            }
        }

        private void EvaluateRing(
            DirectedSurfaceSpan[] spans,
            WalkableSubspan[] subspans,
            Vector2 queryPoint,
            int areaMask,
            int centerCol,
            int centerRow,
            int ring,
            int reachMinCol,
            int reachMaxCol,
            int reachMinRow,
            int reachMaxRow,
            ref bool found,
            ref float bestDistanceSquared,
            ref int bestSubspanId,
            ref float bestParametricT,
            ref Vector2 bestPosition)
        {
            if (ring == 0)
            {
                EvaluateCell(
                    spans,
                    subspans,
                    queryPoint,
                    areaMask,
                    centerCol,
                    centerRow,
                    ref found,
                    ref bestDistanceSquared,
                    ref bestSubspanId,
                    ref bestParametricT,
                    ref bestPosition);
                return;
            }

            int minCol = Mathf.Max(centerCol - ring, reachMinCol);
            int maxCol = Mathf.Min(centerCol + ring, reachMaxCol);
            int topRow = centerRow + ring;
            int bottomRow = centerRow - ring;

            if (bottomRow >= reachMinRow && bottomRow <= reachMaxRow)
            {
                for (int col = minCol; col <= maxCol; col++)
                {
                    EvaluateCell(
                        spans, subspans, queryPoint, areaMask, col, bottomRow,
                        ref found, ref bestDistanceSquared, ref bestSubspanId, ref bestParametricT, ref bestPosition);
                }
            }

            if (topRow >= reachMinRow && topRow <= reachMaxRow)
            {
                for (int col = minCol; col <= maxCol; col++)
                {
                    EvaluateCell(
                        spans, subspans, queryPoint, areaMask, col, topRow,
                        ref found, ref bestDistanceSquared, ref bestSubspanId, ref bestParametricT, ref bestPosition);
                }
            }

            int innerMinRow = Mathf.Max(bottomRow + 1, reachMinRow);
            int innerMaxRow = Mathf.Min(topRow - 1, reachMaxRow);
            int leftCol = centerCol - ring;
            int rightCol = centerCol + ring;

            if (leftCol >= reachMinCol && leftCol <= reachMaxCol)
            {
                for (int row = innerMinRow; row <= innerMaxRow; row++)
                {
                    EvaluateCell(
                        spans, subspans, queryPoint, areaMask, leftCol, row,
                        ref found, ref bestDistanceSquared, ref bestSubspanId, ref bestParametricT, ref bestPosition);
                }
            }

            if (rightCol >= reachMinCol && rightCol <= reachMaxCol)
            {
                for (int row = innerMinRow; row <= innerMaxRow; row++)
                {
                    EvaluateCell(
                        spans, subspans, queryPoint, areaMask, rightCol, row,
                        ref found, ref bestDistanceSquared, ref bestSubspanId, ref bestParametricT, ref bestPosition);
                }
            }
        }

        private void EvaluateCell(
            DirectedSurfaceSpan[] spans,
            WalkableSubspan[] subspans,
            Vector2 queryPoint,
            int areaMask,
            int col,
            int row,
            ref bool found,
            ref float bestDistanceSquared,
            ref int bestSubspanId,
            ref float bestParametricT,
            ref Vector2 bestPosition)
        {
            int cellIndex = (row * Columns) + col;
            int start = _cellOffsets[cellIndex];
            int end = _cellOffsets[cellIndex + 1];

            for (int i = start; i < end; i++)
            {
                int subspanId = _subspanIndices[i];
                WalkableSubspan subspan = subspans[subspanId];

                if ((areaMask & (1 << subspan.AreaId)) == 0)
                {
                    continue;
                }

                DirectedSurfaceSpan span = spans[subspan.SpanId];
                Vector2 segStart = span.EvaluatePoint(subspan.StartT);
                Vector2 segEnd = span.EvaluatePoint(subspan.EndT);

                float localT = ProjectOntoSegment(queryPoint, segStart, segEnd, out Vector2 closestPoint);
                float distanceSquared = (queryPoint - closestPoint).sqrMagnitude;

                bool isStrictlyCloser = distanceSquared < bestDistanceSquared - DistanceTieBreakEpsilon;
                bool isTieBetter = found
                    && Mathf.Abs(distanceSquared - bestDistanceSquared) <= DistanceTieBreakEpsilon
                    && subspan.Id < bestSubspanId;
                bool isFirstWithinMax = !found && distanceSquared <= bestDistanceSquared;

                if (isStrictlyCloser || isTieBetter || isFirstWithinMax)
                {
                    found = true;
                    bestDistanceSquared = distanceSquared;
                    bestSubspanId = subspan.Id;
                    bestParametricT = subspan.StartT + ((subspan.EndT - subspan.StartT) * localT);
                    bestPosition = closestPoint;
                }
            }
        }

        private void ComputeReachableCellWindow(
            Vector2 queryPoint,
            float radius,
            out int minCol,
            out int maxCol,
            out int minRow,
            out int maxRow)
        {
            if (float.IsInfinity(radius))
            {
                minCol = 0;
                maxCol = Columns - 1;
                minRow = 0;
                maxRow = Rows - 1;
                return;
            }

            minCol = ClampColumn(Mathf.FloorToInt((queryPoint.x - radius - Bounds.xMin) / CellSize));
            maxCol = ClampColumn(Mathf.FloorToInt((queryPoint.x + radius - Bounds.xMin) / CellSize));
            minRow = ClampRow(Mathf.FloorToInt((queryPoint.y - radius - Bounds.yMin) / CellSize));
            maxRow = ClampRow(Mathf.FloorToInt((queryPoint.y + radius - Bounds.yMin) / CellSize));
        }

        private int ClampColumn(int col)
        {
            if (col < 0)
            {
                return 0;
            }

            return col >= Columns ? Columns - 1 : col;
        }

        private int ClampRow(int row)
        {
            if (row < 0)
            {
                return 0;
            }

            return row >= Rows ? Rows - 1 : row;
        }

        private static bool RingIntersectsWindow(
            int centerCol,
            int centerRow,
            int ring,
            int reachMinCol,
            int reachMaxCol,
            int reachMinRow,
            int reachMaxRow)
        {
            int ringMinCol = centerCol - ring;
            int ringMaxCol = centerCol + ring;
            int ringMinRow = centerRow - ring;
            int ringMaxRow = centerRow + ring;

            // Entire ring lies outside the reachable window when the window is strictly inside
            // the ring interior, or completely disjoint from it.
            if (ringMaxCol < reachMinCol || ringMinCol > reachMaxCol
                || ringMaxRow < reachMinRow || ringMinRow > reachMaxRow)
            {
                return false;
            }

            bool windowStrictlyInsideRing = ring > 0
                && reachMinCol > ringMinCol && reachMaxCol < ringMaxCol
                && reachMinRow > ringMinRow && reachMaxRow < ringMaxRow;

            return !windowStrictlyInsideRing;
        }

        private static Rect ComputeSubspansBounds(DirectedSurfaceSpan[] spans, WalkableSubspan[] subspans)
        {
            Vector2 firstPoint = spans[subspans[0].SpanId].EvaluatePoint(subspans[0].StartT);
            float minX = firstPoint.x;
            float minY = firstPoint.y;
            float maxX = firstPoint.x;
            float maxY = firstPoint.y;

            for (int i = 0; i < subspans.Length; i++)
            {
                WalkableSubspan subspan = subspans[i];
                DirectedSurfaceSpan span = spans[subspan.SpanId];
                Vector2 a = span.EvaluatePoint(subspan.StartT);
                Vector2 b = span.EvaluatePoint(subspan.EndT);

                if (a.x < minX) minX = a.x;
                if (a.y < minY) minY = a.y;
                if (a.x > maxX) maxX = a.x;
                if (a.y > maxY) maxY = a.y;

                if (b.x < minX) minX = b.x;
                if (b.y < minY) minY = b.y;
                if (b.x > maxX) maxX = b.x;
                if (b.y > maxY) maxY = b.y;
            }

            const float BoundsPadding = 0.01f;
            return Rect.MinMaxRect(
                minX - BoundsPadding,
                minY - BoundsPadding,
                maxX + BoundsPadding,
                maxY + BoundsPadding);
        }

        private static float SelectAdaptiveCellSize(
            Rect bounds,
            float desiredCellSize,
            out int columns,
            out int rows)
        {
            float cellSize = Mathf.Clamp(desiredCellSize, MinCellSize, MaxCellSize);
            float width = Mathf.Max(bounds.width, cellSize);
            float height = Mathf.Max(bounds.height, cellSize);

            columns = Mathf.Max(1, Mathf.CeilToInt(width / cellSize));
            rows = Mathf.Max(1, Mathf.CeilToInt(height / cellSize));

            // Adaptively enlarge cellSize so total cell count never exceeds MaxGridCells (ADR-005).
            while ((long)columns * rows > MaxGridCells)
            {
                cellSize *= 2f;
                columns = Mathf.Max(1, Mathf.CeilToInt(width / cellSize));
                rows = Mathf.Max(1, Mathf.CeilToInt(height / cellSize));
            }

            return cellSize;
        }

        private static void GetSubspanCellRange(
            DirectedSurfaceSpan[] spans,
            in WalkableSubspan subspan,
            Rect bounds,
            float cellSize,
            int columns,
            int rows,
            out int minCol,
            out int maxCol,
            out int minRow,
            out int maxRow)
        {
            DirectedSurfaceSpan span = spans[subspan.SpanId];
            Vector2 a = span.EvaluatePoint(subspan.StartT);
            Vector2 b = span.EvaluatePoint(subspan.EndT);

            float xMin = Mathf.Min(a.x, b.x);
            float xMax = Mathf.Max(a.x, b.x);
            float yMin = Mathf.Min(a.y, b.y);
            float yMax = Mathf.Max(a.y, b.y);

            minCol = Mathf.Clamp(Mathf.FloorToInt((xMin - bounds.xMin) / cellSize), 0, columns - 1);
            maxCol = Mathf.Clamp(Mathf.FloorToInt((xMax - bounds.xMin) / cellSize), 0, columns - 1);
            minRow = Mathf.Clamp(Mathf.FloorToInt((yMin - bounds.yMin) / cellSize), 0, rows - 1);
            maxRow = Mathf.Clamp(Mathf.FloorToInt((yMax - bounds.yMin) / cellSize), 0, rows - 1);
        }

        private static float ProjectOntoSegment(
            Vector2 point,
            Vector2 segmentStart,
            Vector2 segmentEnd,
            out Vector2 closestPoint)
        {
            Vector2 ab = segmentEnd - segmentStart;
            float lengthSquared = ab.sqrMagnitude;
            if (lengthSquared <= DirectedSurfaceSpan.MinLengthSquared)
            {
                closestPoint = segmentStart;
                return 0f;
            }

            float t = Mathf.Clamp01(Vector2.Dot(point - segmentStart, ab) / lengthSquared);
            closestPoint = new Vector2(segmentStart.x + (ab.x * t), segmentStart.y + (ab.y * t));
            return t;
        }

        private static float DistancePointToRectSquared(Vector2 point, Rect rect)
        {
            float dx = 0f;
            if (point.x < rect.xMin)
            {
                dx = rect.xMin - point.x;
            }
            else if (point.x > rect.xMax)
            {
                dx = point.x - rect.xMax;
            }

            float dy = 0f;
            if (point.y < rect.yMin)
            {
                dy = rect.yMin - point.y;
            }
            else if (point.y > rect.yMax)
            {
                dy = point.y - rect.yMax;
            }

            return (dx * dx) + (dy * dy);
        }
    }
}
