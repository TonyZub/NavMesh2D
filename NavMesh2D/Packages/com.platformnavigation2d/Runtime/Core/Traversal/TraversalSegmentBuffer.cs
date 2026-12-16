// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Reusable zero-GC buffer storing TraversalSegment entries and O(1) suffix remaining distances.

using System;
using System.Collections.Generic;

namespace PlatformNavigation2D.Core.Traversal
{
    /// <summary>
    /// Reusable buffer storing ordered <see cref="TraversalSegment"/> records together with precomputed
    /// suffix lengths for <c>O(1)</c>, zero-GC <c>RemainingDistance</c> queries (see ADR-006 section 3.2.1).
    /// </summary>
    public sealed class TraversalSegmentBuffer
    {
        private const int DefaultInitialCapacity = 64;

        private readonly List<TraversalSegment> _segments;
        private float[] _remainingFromSegmentEnd;
        private float _totalLength;

        /// <summary>
        /// Read-only list of segments currently stored in this buffer.
        /// </summary>
        public IReadOnlyList<TraversalSegment> Segments => _segments;

        /// <summary>
        /// Number of segments currently stored in this buffer.
        /// </summary>
        public int Count => _segments.Count;

        /// <summary>
        /// Total Euclidean length in world units across all stored segments.
        /// </summary>
        public float TotalLength => _totalLength;

        /// <summary>
        /// Initializes a new <see cref="TraversalSegmentBuffer"/> with preallocated capacity.
        /// </summary>
        /// <param name="initialCapacity">Initial segment capacity to avoid steady-state reallocations.</param>
        public TraversalSegmentBuffer(int initialCapacity = DefaultInitialCapacity)
        {
            int capacity = initialCapacity > 0 ? initialCapacity : DefaultInitialCapacity;
            _segments = new List<TraversalSegment>(capacity);
            _remainingFromSegmentEnd = new float[capacity];
        }

        /// <summary>
        /// Clears all stored segments without releasing backing capacity.
        /// </summary>
        public void Clear()
        {
            _segments.Clear();
            _totalLength = 0f;
        }

        /// <summary>
        /// Returns the segment at <paramref name="index"/> without interface dispatch overhead.
        /// </summary>
        /// <param name="index">Zero-based segment index.</param>
        /// <returns>The <see cref="TraversalSegment"/> at <paramref name="index"/>.</returns>
        public TraversalSegment GetSegment(int index)
        {
            return _segments[index];
        }

        /// <summary>
        /// Returns the precomputed Euclidean length remaining after the end of segment <paramref name="index"/> in <c>O(1)</c>.
        /// </summary>
        /// <param name="index">Zero-based segment index.</param>
        /// <returns>Sum of lengths of segments strictly after <paramref name="index"/>, or <c>0</c> for the last segment.</returns>
        public float GetRemainingDistanceAfterSegment(int index)
        {
            if (index < 0 || index >= _segments.Count)
            {
                return 0f;
            }

            return _remainingFromSegmentEnd[index];
        }

        internal void AddSegment(in TraversalSegment segment)
        {
            _segments.Add(segment);
        }

        internal void FinalizeSuffixDistances()
        {
            int count = _segments.Count;
            if (count == 0)
            {
                _totalLength = 0f;
                return;
            }

            if (_remainingFromSegmentEnd.Length < count)
            {
                int newCapacity = _remainingFromSegmentEnd.Length * 2;
                while (newCapacity < count)
                {
                    newCapacity *= 2;
                }

                _remainingFromSegmentEnd = new float[newCapacity];
            }

            float suffix = 0f;
            for (int i = count - 1; i >= 0; i--)
            {
                _remainingFromSegmentEnd[i] = suffix;
                suffix += _segments[i].Length;
            }

            _totalLength = suffix;
        }
    }
}
