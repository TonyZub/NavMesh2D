// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Unity-serializable flat CSR storage representation of UniformGrid2D.

using System;
using UnityEngine;
using PlatformNavigation2D.Core.Graph;

namespace PlatformNavigation2D.Core.Serialization
{
    /// <summary>
    /// Unity-serializable flat CSR counterpart of <see cref="UniformGrid2D"/> stored inside
    /// <see cref="BakedGraphVariantData"/> (see ADR-005 section 3.3.2).
    /// </summary>
    [Serializable]
    public struct SerializedUniformGrid2D
    {
        [SerializeField] private Rect _bounds;
        [SerializeField] private float _cellSize;
        [SerializeField] private int _columns;
        [SerializeField] private int _rows;
        [SerializeField] private int[] _cellOffsets;
        [SerializeField] private int[] _subspanIndices;

        /// <summary>Grid world bounds.</summary>
        public Rect Bounds => _bounds;

        /// <summary>Uniform cell side length in world units.</summary>
        public float CellSize => _cellSize;

        /// <summary>Number of grid columns.</summary>
        public int Columns => _columns;

        /// <summary>Number of grid rows.</summary>
        public int Rows => _rows;

        /// <summary>CSR cell offset array.</summary>
        public int[] CellOffsets => _cellOffsets ?? Array.Empty<int>();

        /// <summary>Flat subspan indices array.</summary>
        public int[] SubspanIndices => _subspanIndices ?? Array.Empty<int>();

        /// <summary>
        /// Projects a runtime <see cref="UniformGrid2D"/> into a serializable value.
        /// </summary>
        /// <param name="grid">Runtime spatial grid (may be <c>null</c>).</param>
        /// <returns>Serializable copy of <paramref name="grid"/>.</returns>
        public static SerializedUniformGrid2D FromGrid(UniformGrid2D grid)
        {
            if (grid == null)
            {
                return FromGrid(UniformGrid2D.CreateEmpty());
            }

            int[] offsets = grid.RawCellOffsets;
            int[] indices = grid.RawSubspanIndices;

            return new SerializedUniformGrid2D
            {
                _bounds = grid.Bounds,
                _cellSize = grid.CellSize,
                _columns = grid.Columns,
                _rows = grid.Rows,
                _cellOffsets = offsets.Length > 0 ? (int[])offsets.Clone() : new int[] { 0 },
                _subspanIndices = indices.Length > 0 ? (int[])indices.Clone() : Array.Empty<int>()
            };
        }

        /// <summary>
        /// Reconstructs a runtime <see cref="UniformGrid2D"/> without rebuilding spatial buckets.
        /// </summary>
        /// <returns>Reconstructed <see cref="UniformGrid2D"/>.</returns>
        public UniformGrid2D ToGrid()
        {
            if (_columns <= 0 || _rows <= 0 || _cellOffsets == null || _cellOffsets.Length != (_columns * _rows) + 1)
            {
                return UniformGrid2D.CreateEmpty();
            }

            return new UniformGrid2D(
                _bounds,
                _cellSize,
                _columns,
                _rows,
                (int[])_cellOffsets.Clone(),
                _subspanIndices != null && _subspanIndices.Length > 0
                    ? (int[])_subspanIndices.Clone()
                    : Array.Empty<int>());
        }
    }
}
