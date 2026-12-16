// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Unity-serializable 1:1 storage representation of DirectedSurfaceSpan.

using System;
using UnityEngine;
using PlatformNavigation2D.Core.Geometry;

namespace PlatformNavigation2D.Core.Serialization
{
    /// <summary>
    /// Unity-serializable counterpart of <see cref="DirectedSurfaceSpan"/> with explicit
    /// <see cref="SerializeField"/> fields for native <c>ScriptableObject</c> and <c>JsonUtility</c>
    /// serialization (see ADR-004 section 2.3 and 3.2.1).
    /// </summary>
    [Serializable]
    public struct SerializedSurfaceSpan : IEquatable<SerializedSurfaceSpan>
    {
        [SerializeField] private int _id;
        [SerializeField] private int _sourceId;
        [SerializeField] private int _contourIndex;
        [SerializeField] private int _segmentIndex;
        [SerializeField] private Vector2 _start;
        [SerializeField] private Vector2 _end;
        [SerializeField] private Vector2 _outwardNormal;
        [SerializeField] private float _length;
        [SerializeField] private Rect _bounds;
        [SerializeField] private byte _areaId;
        [SerializeField] private SurfaceSpanFlags _flags;

        /// <summary>
        /// Deterministic dense span identifier (<c>0..N-1</c>).
        /// </summary>
        public int Id => _id;

        /// <summary>
        /// Originating source identifier captured at bake time for diagnostics.
        /// </summary>
        public int SourceId => _sourceId;

        /// <summary>
        /// Normalized contour index (<c>0..C-1</c>).
        /// </summary>
        public int ContourIndex => _contourIndex;

        /// <summary>
        /// Sequential segment index along the owning contour.
        /// </summary>
        public int SegmentIndex => _segmentIndex;

        /// <summary>
        /// Segment start point in target graph space.
        /// </summary>
        public Vector2 Start => _start;

        /// <summary>
        /// Segment end point in target graph space.
        /// </summary>
        public Vector2 End => _end;

        /// <summary>
        /// Unit outward surface normal pointing into free space.
        /// </summary>
        public Vector2 OutwardNormal => _outwardNormal;

        /// <summary>
        /// Segment length in target graph units.
        /// </summary>
        public float Length => _length;

        /// <summary>
        /// Tight 2D AABB enclosing <see cref="Start"/> and <see cref="End"/>.
        /// </summary>
        public Rect Bounds => _bounds;

        /// <summary>
        /// Navigation area index in <c>[0, 31]</c>.
        /// </summary>
        public byte AreaId => _areaId;

        /// <summary>
        /// Geometric and semantic surface span flags.
        /// </summary>
        public SurfaceSpanFlags Flags => _flags;

        /// <summary>
        /// Initializes a <see cref="SerializedSurfaceSpan"/> from explicit field values.
        /// </summary>
        /// <param name="id">Dense span identifier.</param>
        /// <param name="sourceId">Originating source identifier.</param>
        /// <param name="contourIndex">Owning contour index.</param>
        /// <param name="segmentIndex">Segment index along the contour.</param>
        /// <param name="start">Start point in target graph space.</param>
        /// <param name="end">End point in target graph space.</param>
        /// <param name="outwardNormal">Unit outward normal.</param>
        /// <param name="length">Segment length in target graph units.</param>
        /// <param name="bounds">Tight 2D AABB.</param>
        /// <param name="areaId">Navigation area index in <c>[0, 31]</c>.</param>
        /// <param name="flags">Span modifier flags.</param>
        public SerializedSurfaceSpan(
            int id,
            int sourceId,
            int contourIndex,
            int segmentIndex,
            Vector2 start,
            Vector2 end,
            Vector2 outwardNormal,
            float length,
            Rect bounds,
            byte areaId,
            SurfaceSpanFlags flags)
        {
            _id = id;
            _sourceId = sourceId;
            _contourIndex = contourIndex;
            _segmentIndex = segmentIndex;
            _start = start;
            _end = end;
            _outwardNormal = outwardNormal;
            _length = length;
            _bounds = bounds;
            _areaId = areaId;
            _flags = flags;
        }

        /// <summary>
        /// Creates a <see cref="SerializedSurfaceSpan"/> from a runtime <see cref="DirectedSurfaceSpan"/>.
        /// </summary>
        /// <param name="span">Runtime surface span to project.</param>
        /// <returns>Serializable 1:1 copy of <paramref name="span"/>.</returns>
        public static SerializedSurfaceSpan FromSpan(in DirectedSurfaceSpan span)
        {
            return new SerializedSurfaceSpan(
                span.Id,
                span.SourceId,
                span.ContourIndex,
                span.SegmentIndex,
                span.Start,
                span.End,
                span.OutwardNormal,
                span.Length,
                span.Bounds,
                span.AreaId,
                span.Flags);
        }

        /// <summary>
        /// Converts this serialized record back into an immutable <see cref="DirectedSurfaceSpan"/>.
        /// </summary>
        /// <returns>Reconstructed <see cref="DirectedSurfaceSpan"/>.</returns>
        public DirectedSurfaceSpan ToSpan()
        {
            return new DirectedSurfaceSpan(
                _id,
                _sourceId,
                _contourIndex,
                _segmentIndex,
                _start,
                _end,
                _outwardNormal,
                _length,
                _bounds,
                _areaId,
                _flags);
        }

        /// <inheritdoc />
        public bool Equals(SerializedSurfaceSpan other)
        {
            return _id == other._id
                && _sourceId == other._sourceId
                && _contourIndex == other._contourIndex
                && _segmentIndex == other._segmentIndex
                && _start.Equals(other._start)
                && _end.Equals(other._end)
                && _outwardNormal.Equals(other._outwardNormal)
                && _length.Equals(other._length)
                && _bounds.Equals(other._bounds)
                && _areaId == other._areaId
                && _flags == other._flags;
        }

        /// <inheritdoc />
        public override bool Equals(object obj)
        {
            return obj is SerializedSurfaceSpan other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.Add(_id);
            hash.Add(_sourceId);
            hash.Add(_contourIndex);
            hash.Add(_segmentIndex);
            hash.Add(_start);
            hash.Add(_end);
            hash.Add(_outwardNormal);
            hash.Add(_length);
            hash.Add(_bounds);
            hash.Add(_areaId);
            hash.Add(_flags);
            return hash.ToHashCode();
        }
    }
}
