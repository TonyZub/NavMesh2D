// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Immutable managed memory breakdown for a baked CSR SurfaceGraph without reflection.

using System;

namespace PlatformNavigation2D.Core.Graph
{
    /// <summary>
    /// Deterministic, reflection-free memory footprint breakdown of a <see cref="SurfaceGraph"/>
    /// computed from compile-time struct sizes and array lengths (see ADR-008 section 3.1.3).
    /// </summary>
    public readonly struct GraphMemoryEstimate : IEquatable<GraphMemoryEstimate>
    {
        /// <summary>
        /// Estimated bytes occupied by the backing <c>DirectedSurfaceSpan[]</c> array.
        /// </summary>
        public long SpansBytes { get; }

        /// <summary>
        /// Estimated bytes occupied by the <c>WalkableSubspan[]</c> array.
        /// </summary>
        public long SubspansBytes { get; }

        /// <summary>
        /// Estimated bytes occupied by the <c>SurfaceNode[]</c> array.
        /// </summary>
        public long NodesBytes { get; }

        /// <summary>
        /// Estimated bytes occupied by the CSR <c>GraphEdge[]</c> and <c>NodeEdgeOffsets</c> arrays.
        /// </summary>
        public long EdgesBytes { get; }

        /// <summary>
        /// Estimated bytes occupied by the <c>OffMeshLink2D[]</c> and runtime link-state arrays.
        /// </summary>
        public long LinksBytes { get; }

        /// <summary>
        /// Estimated bytes occupied by the <see cref="UniformGrid2D"/> spatial index.
        /// </summary>
        public long SpatialIndexBytes { get; }

        /// <summary>
        /// Estimated bytes occupied by graph object headers and container overhead.
        /// </summary>
        public long OverheadBytes { get; }

        /// <summary>
        /// Total estimated managed footprint in bytes across all graph structures.
        /// </summary>
        public long TotalBytes { get; }

        /// <summary>
        /// Number of spans represented in this estimate.
        /// </summary>
        public int SpanCount { get; }

        /// <summary>
        /// Number of walkable subspans represented in this estimate.
        /// </summary>
        public int SubspanCount { get; }

        /// <summary>
        /// Number of routing nodes represented in this estimate.
        /// </summary>
        public int NodeCount { get; }

        /// <summary>
        /// Number of directed edges represented in this estimate.
        /// </summary>
        public int EdgeCount { get; }

        /// <summary>
        /// Number of off-mesh links represented in this estimate.
        /// </summary>
        public int LinkCount { get; }

        /// <summary>
        /// Average total graph bytes amortized per backing span (<c>0</c> if <see cref="SpanCount"/> is <c>0</c>).
        /// </summary>
        public double BytesPerSpan => SpanCount > 0 ? (double)TotalBytes / SpanCount : 0.0;

        /// <summary>
        /// Average total graph bytes amortized per routing node (<c>0</c> if <see cref="NodeCount"/> is <c>0</c>).
        /// </summary>
        public double BytesPerNode => NodeCount > 0 ? (double)TotalBytes / NodeCount : 0.0;

        /// <summary>
        /// Average total graph bytes amortized per directed edge (<c>0</c> if <see cref="EdgeCount"/> is <c>0</c>).
        /// </summary>
        public double BytesPerEdge => EdgeCount > 0 ? (double)TotalBytes / EdgeCount : 0.0;

        /// <summary>
        /// Initializes a new <see cref="GraphMemoryEstimate"/>.
        /// </summary>
        public GraphMemoryEstimate(
            long spansBytes,
            long subspansBytes,
            long nodesBytes,
            long edgesBytes,
            long linksBytes,
            long spatialIndexBytes,
            long overheadBytes,
            int spanCount,
            int subspanCount,
            int nodeCount,
            int edgeCount,
            int linkCount)
        {
            SpansBytes = spansBytes;
            SubspansBytes = subspansBytes;
            NodesBytes = nodesBytes;
            EdgesBytes = edgesBytes;
            LinksBytes = linksBytes;
            SpatialIndexBytes = spatialIndexBytes;
            OverheadBytes = overheadBytes;
            TotalBytes = spansBytes + subspansBytes + nodesBytes + edgesBytes + linksBytes + spatialIndexBytes + overheadBytes;
            SpanCount = spanCount;
            SubspanCount = subspanCount;
            NodeCount = nodeCount;
            EdgeCount = edgeCount;
            LinkCount = linkCount;
        }

        /// <inheritdoc />
        public bool Equals(GraphMemoryEstimate other)
        {
            return SpansBytes == other.SpansBytes
                && SubspansBytes == other.SubspansBytes
                && NodesBytes == other.NodesBytes
                && EdgesBytes == other.EdgesBytes
                && LinksBytes == other.LinksBytes
                && SpatialIndexBytes == other.SpatialIndexBytes
                && OverheadBytes == other.OverheadBytes
                && SpanCount == other.SpanCount
                && SubspanCount == other.SubspanCount
                && NodeCount == other.NodeCount
                && EdgeCount == other.EdgeCount
                && LinkCount == other.LinkCount;
        }

        /// <inheritdoc />
        public override bool Equals(object obj)
        {
            return obj is GraphMemoryEstimate other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.Add(SpansBytes);
            hash.Add(SubspansBytes);
            hash.Add(NodesBytes);
            hash.Add(EdgesBytes);
            hash.Add(LinksBytes);
            hash.Add(SpatialIndexBytes);
            hash.Add(OverheadBytes);
            hash.Add(SpanCount);
            hash.Add(SubspanCount);
            hash.Add(NodeCount);
            hash.Add(EdgeCount);
            hash.Add(LinkCount);
            return hash.ToHashCode();
        }
    }
}
