// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Reusable zero-GC A* search workspace with generational state and indexed binary min-heap.

using System;
using System.Collections.Generic;
using PlatformNavigation2D.Core.Graph;

namespace PlatformNavigation2D.Core.Search
{
    /// <summary>
    /// Reusable A* query workspace holding generational node arrays and an indexed binary min-heap
    /// for strictly 0 B GC pathfinding queries after warmup (see ADR-005 section 3.4.2).
    /// </summary>
    /// <remarks>
    /// Not thread-safe: allocate one <see cref="PathQueryContext"/> per thread or per sequential scheduler.
    /// </remarks>
    public sealed class PathQueryContext
    {
        private const int MinInitialCapacity = 32;
        private const int VirtualNodeReserve = 2;
        private const float ScoreTieBreakEpsilon = 1e-5f;

        private const byte StateUnseen = 0;
        private const byte StateOpen = 1;
        private const byte StateClosed = 2;

        private float[] _gScore;
        private float[] _fScore;
        private int[] _parentNode;
        private TraversalKind[] _parentTraversal;
        private int[] _parentLinkId;
        private uint[] _nodeGeneration;
        private byte[] _nodeState;
        private int[] _heapNodes;
        private int[] _heapPositions;
        private readonly List<int> _reversePathBuffer;

        private uint _generation;
        private int _heapCount;

        /// <summary>
        /// Maximum number of real graph nodes currently supported without reallocating arrays.
        /// </summary>
        public int NodeCapacity => _gScore.Length - VirtualNodeReserve;

        /// <summary>
        /// Initializes a new <see cref="PathQueryContext"/> with optional preallocated node capacity.
        /// </summary>
        /// <param name="initialNodeCapacity">Initial number of real graph nodes to preallocate for.</param>
        public PathQueryContext(int initialNodeCapacity = MinInitialCapacity)
        {
            int slotCount = Math.Max(initialNodeCapacity + VirtualNodeReserve, MinInitialCapacity);
            _gScore = new float[slotCount];
            _fScore = new float[slotCount];
            _parentNode = new int[slotCount];
            _parentTraversal = new TraversalKind[slotCount];
            _parentLinkId = new int[slotCount];
            _nodeGeneration = new uint[slotCount];
            _nodeState = new byte[slotCount];
            _heapNodes = new int[slotCount];
            _heapPositions = new int[slotCount];
            _reversePathBuffer = new List<int>(64);
        }

        /// <summary>
        /// Ensures internal search arrays can accommodate at least <paramref name="nodeCount"/> real graph nodes
        /// (plus two virtual start/goal slots) without allocations during subsequent queries.
        /// </summary>
        /// <param name="nodeCount">Number of real nodes in the target <see cref="SurfaceGraph"/>.</param>
        public void EnsureCapacity(int nodeCount)
        {
            int requiredSlots = Math.Max(nodeCount, 0) + VirtualNodeReserve;
            if (requiredSlots <= _gScore.Length)
            {
                return;
            }

            int newSize = _gScore.Length * 2;
            while (newSize < requiredSlots)
            {
                newSize *= 2;
            }

            _gScore = new float[newSize];
            _fScore = new float[newSize];
            _parentNode = new int[newSize];
            _parentTraversal = new TraversalKind[newSize];
            _parentLinkId = new int[newSize];
            _nodeGeneration = new uint[newSize];
            _nodeState = new byte[newSize];
            _heapNodes = new int[newSize];
            _heapPositions = new int[newSize];
            _generation = 0;
        }

        internal int HeapCount => _heapCount;

        internal List<int> ReversePathBuffer => _reversePathBuffer;

        internal void BeginQuery(int graphNodeCount)
        {
            EnsureCapacity(graphNodeCount);
            _heapCount = 0;
            _reversePathBuffer.Clear();

            // Incrementing a generation counter resets all node states in O(1) without Array.Clear;
            // only clear _nodeGeneration on uint wraparound (every ~4 billion queries).
            if (_generation == uint.MaxValue)
            {
                Array.Clear(_nodeGeneration, 0, _nodeGeneration.Length);
                _generation = 1;
            }
            else
            {
                _generation++;
            }
        }

        internal bool IsClosed(int nodeId)
        {
            return _nodeGeneration[nodeId] == _generation && _nodeState[nodeId] == StateClosed;
        }

        internal bool IsOpen(int nodeId)
        {
            return _nodeGeneration[nodeId] == _generation && _nodeState[nodeId] == StateOpen;
        }

        internal float GetGScore(int nodeId)
        {
            return _gScore[nodeId];
        }

        internal int GetParentNode(int nodeId)
        {
            return _parentNode[nodeId];
        }

        internal TraversalKind GetParentTraversal(int nodeId)
        {
            return _parentTraversal[nodeId];
        }

        internal int GetParentLinkId(int nodeId)
        {
            return _parentLinkId[nodeId];
        }

        internal bool TryRelaxNode(
            int nodeId,
            float candidateG,
            float heuristic,
            int parentNodeId,
            TraversalKind incomingTraversal,
            int incomingLinkId = OffMeshLink2D.InvalidId)
        {
            bool isSeen = _nodeGeneration[nodeId] == _generation;
            if (isSeen)
            {
                byte state = _nodeState[nodeId];
                if (state == StateClosed || candidateG >= _gScore[nodeId] - ScoreTieBreakEpsilon)
                {
                    return false;
                }

                _gScore[nodeId] = candidateG;
                _fScore[nodeId] = candidateG + heuristic;
                _parentNode[nodeId] = parentNodeId;
                _parentTraversal[nodeId] = incomingTraversal;
                _parentLinkId[nodeId] = incomingLinkId;
                SiftUp(_heapPositions[nodeId]);
                return true;
            }

            _nodeGeneration[nodeId] = _generation;
            _nodeState[nodeId] = StateOpen;
            _gScore[nodeId] = candidateG;
            _fScore[nodeId] = candidateG + heuristic;
            _parentNode[nodeId] = parentNodeId;
            _parentTraversal[nodeId] = incomingTraversal;
            _parentLinkId[nodeId] = incomingLinkId;

            int heapIndex = _heapCount++;
            _heapNodes[heapIndex] = nodeId;
            _heapPositions[nodeId] = heapIndex;
            SiftUp(heapIndex);
            return true;
        }

        internal int PopMinAndClose()
        {
            int bestNode = _heapNodes[0];
            _heapPositions[bestNode] = -1;
            _nodeState[bestNode] = StateClosed;

            int lastIndex = --_heapCount;
            if (lastIndex > 0)
            {
                int movedNode = _heapNodes[lastIndex];
                _heapNodes[0] = movedNode;
                _heapPositions[movedNode] = 0;
                SiftDown(0);
            }

            return bestNode;
        }

        private void SiftUp(int index)
        {
            int node = _heapNodes[index];
            while (index > 0)
            {
                int parentIndex = (index - 1) >> 1;
                int parentNode = _heapNodes[parentIndex];
                if (!HasHigherPriority(node, parentNode))
                {
                    break;
                }

                _heapNodes[index] = parentNode;
                _heapPositions[parentNode] = index;
                index = parentIndex;
            }

            _heapNodes[index] = node;
            _heapPositions[node] = index;
        }

        private void SiftDown(int index)
        {
            int node = _heapNodes[index];
            int half = _heapCount >> 1;

            while (index < half)
            {
                int leftChildIndex = (index << 1) + 1;
                int rightChildIndex = leftChildIndex + 1;
                int bestChildIndex = leftChildIndex;
                int bestChildNode = _heapNodes[leftChildIndex];

                if (rightChildIndex < _heapCount)
                {
                    int rightChildNode = _heapNodes[rightChildIndex];
                    if (HasHigherPriority(rightChildNode, bestChildNode))
                    {
                        bestChildIndex = rightChildIndex;
                        bestChildNode = rightChildNode;
                    }
                }

                if (!HasHigherPriority(bestChildNode, node))
                {
                    break;
                }

                _heapNodes[index] = bestChildNode;
                _heapPositions[bestChildNode] = index;
                index = bestChildIndex;
            }

            _heapNodes[index] = node;
            _heapPositions[node] = index;
        }

        private bool HasHigherPriority(int nodeA, int nodeB)
        {
            float fA = _fScore[nodeA];
            float fB = _fScore[nodeB];

            if (fA < fB - ScoreTieBreakEpsilon)
            {
                return true;
            }

            if (fB < fA - ScoreTieBreakEpsilon)
            {
                return false;
            }

            // Tie-break equal fScore toward larger gScore (closer to goal), then smaller nodeId (ADR-005).
            float gA = _gScore[nodeA];
            float gB = _gScore[nodeB];
            if (gA > gB + ScoreTieBreakEpsilon)
            {
                return true;
            }

            if (gB > gA + ScoreTieBreakEpsilon)
            {
                return false;
            }

            return nodeA < nodeB;
        }
    }
}
