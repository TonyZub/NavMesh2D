// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Dense CSR surface navigation graph and zero-GC spatial query facade for a single agent profile.

using System;
using UnityEngine;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Core.Profiles;
using PlatformNavigation2D.Core.Serialization;

namespace PlatformNavigation2D.Core.Graph
{
    /// <summary>
    /// Immutable CSR-backed navigation graph for a single structural <see cref="AgentProfile"/>
    /// combining normalized geometry spans, clearance-validated walkable subspans, routing nodes,
    /// directed edges, and a <see cref="UniformGrid2D"/> spatial index (see ADR-002 and ADR-005).
    /// </summary>
    public sealed class SurfaceGraph
    {
        private readonly DirectedSurfaceSpan[] _spans;
        private readonly WalkableSubspan[] _subspans;
        private readonly SurfaceNode[] _nodes;
        private readonly int[] _nodeEdgeOffsets;
        private readonly GraphEdge[] _edges;

        /// <summary>
        /// Structural 128-bit profile hash identifying the agent class this graph was built for.
        /// </summary>
        public BakeHash128 ProfileHash { get; }

        /// <summary>
        /// Normalized world-space gravity direction used to classify surface inclination angles.
        /// </summary>
        public Vector2 GravityDirection { get; }

        /// <summary>
        /// Tight world-space AABB enclosing all walkable subspans in this graph.
        /// </summary>
        public Rect WorldBounds { get; }

        /// <summary>
        /// Indicates whether any edge in this graph is non-metric (for example <see cref="TraversalKind.Teleport"/>),
        /// in which case A* disables Euclidean heuristic scaling to preserve optimality.
        /// </summary>
        public bool HasNonMetricEdges { get; }

        /// <summary>
        /// Flat CSR spatial grid accelerating nearest walkable surface projections.
        /// </summary>
        public UniformGrid2D SpatialIndex { get; }

        /// <summary>
        /// Number of backing geometry spans.
        /// </summary>
        public int SpanCount => _spans.Length;

        /// <summary>
        /// Number of clearance-validated walkable subspans.
        /// </summary>
        public int SubspanCount => _subspans.Length;

        /// <summary>
        /// Number of routing nodes in the CSR graph.
        /// </summary>
        public int NodeCount => _nodes.Length;

        /// <summary>
        /// Number of directed edges in the CSR graph.
        /// </summary>
        public int EdgeCount => _edges.Length;

        /// <summary>
        /// Backing geometry spans array (read-only span view without allocations).
        /// </summary>
        public ReadOnlySpan<DirectedSurfaceSpan> Spans => _spans;

        /// <summary>
        /// Clearance-validated walkable subspans (read-only span view without allocations).
        /// </summary>
        public ReadOnlySpan<WalkableSubspan> Subspans => _subspans;

        /// <summary>
        /// Routing nodes array (read-only span view without allocations).
        /// </summary>
        public ReadOnlySpan<SurfaceNode> Nodes => _nodes;

        /// <summary>
        /// CSR node outgoing-edge offset array of length <c>NodeCount + 1</c>.
        /// </summary>
        public ReadOnlySpan<int> NodeEdgeOffsets => _nodeEdgeOffsets;

        /// <summary>
        /// CSR directed edges array ordered by source <c>FromNodeId</c>.
        /// </summary>
        public ReadOnlySpan<GraphEdge> Edges => _edges;

        /// <summary>
        /// Initializes a new <see cref="SurfaceGraph"/> from precomputed CSR arrays.
        /// </summary>
        /// <param name="profileHash">Structural profile hash key.</param>
        /// <param name="gravityDirection">Normalized global gravity direction.</param>
        /// <param name="worldBounds">Tight world bounds of walkable geometry.</param>
        /// <param name="hasNonMetricEdges">Whether non-metric edges (such as teleports) are present.</param>
        /// <param name="spans">Backing normalized surface spans.</param>
        /// <param name="subspans">Clearance-validated walkable subspans.</param>
        /// <param name="nodes">Routing nodes.</param>
        /// <param name="nodeEdgeOffsets">CSR offsets array of length <c>nodes.Length + 1</c>.</param>
        /// <param name="edges">CSR directed edges array.</param>
        /// <param name="spatialIndex">Prebuilt <see cref="UniformGrid2D"/> spatial index.</param>
        public SurfaceGraph(
            BakeHash128 profileHash,
            Vector2 gravityDirection,
            Rect worldBounds,
            bool hasNonMetricEdges,
            DirectedSurfaceSpan[] spans,
            WalkableSubspan[] subspans,
            SurfaceNode[] nodes,
            int[] nodeEdgeOffsets,
            GraphEdge[] edges,
            UniformGrid2D spatialIndex)
        {
            ProfileHash = profileHash;
            GravityDirection = gravityDirection;
            WorldBounds = worldBounds;
            HasNonMetricEdges = hasNonMetricEdges;
            _spans = spans ?? Array.Empty<DirectedSurfaceSpan>();
            _subspans = subspans ?? Array.Empty<WalkableSubspan>();
            _nodes = nodes ?? Array.Empty<SurfaceNode>();
            _nodeEdgeOffsets = nodeEdgeOffsets ?? new int[] { 0 };
            _edges = edges ?? Array.Empty<GraphEdge>();
            SpatialIndex = spatialIndex ?? UniformGrid2D.CreateEmpty();
        }

        /// <summary>
        /// Returns the backing <see cref="DirectedSurfaceSpan"/> at <paramref name="spanId"/>.
        /// </summary>
        /// <param name="spanId">Span index in <c>[0, SpanCount)</c>.</param>
        /// <returns>The span at <paramref name="spanId"/>.</returns>
        public DirectedSurfaceSpan GetSpan(int spanId)
        {
            return _spans[spanId];
        }

        /// <summary>
        /// Returns the <see cref="WalkableSubspan"/> at <paramref name="subspanId"/>.
        /// </summary>
        /// <param name="subspanId">Subspan index in <c>[0, SubspanCount)</c>.</param>
        /// <returns>The walkable subspan at <paramref name="subspanId"/>.</returns>
        public WalkableSubspan GetSubspan(int subspanId)
        {
            return _subspans[subspanId];
        }

        /// <summary>
        /// Returns the <see cref="SurfaceNode"/> at <paramref name="nodeId"/>.
        /// </summary>
        /// <param name="nodeId">Node index in <c>[0, NodeCount)</c>.</param>
        /// <returns>The routing node at <paramref name="nodeId"/>.</returns>
        public SurfaceNode GetNode(int nodeId)
        {
            return _nodes[nodeId];
        }

        /// <summary>
        /// Returns the <see cref="GraphEdge"/> at <paramref name="edgeIndex"/>.
        /// </summary>
        /// <param name="edgeIndex">Edge index in <c>[0, EdgeCount)</c>.</param>
        /// <returns>The directed edge at <paramref name="edgeIndex"/>.</returns>
        public GraphEdge GetEdge(int edgeIndex)
        {
            return _edges[edgeIndex];
        }

        /// <summary>
        /// Retrieves the contiguous slice range of outgoing edges in <see cref="Edges"/> for <paramref name="nodeId"/>.
        /// </summary>
        /// <param name="nodeId">Routing node index in <c>[0, NodeCount)</c>.</param>
        /// <param name="start">Start index in <see cref="Edges"/>.</param>
        /// <param name="count">Number of outgoing edges from <paramref name="nodeId"/>.</param>
        public void GetNodeEdgeRange(int nodeId, out int start, out int count)
        {
            if (nodeId < 0 || nodeId >= _nodes.Length || nodeId + 1 >= _nodeEdgeOffsets.Length)
            {
                start = 0;
                count = 0;
                return;
            }

            start = _nodeEdgeOffsets[nodeId];
            count = _nodeEdgeOffsets[nodeId + 1] - start;
        }

        /// <summary>
        /// Projects <paramref name="queryPoint"/> onto the nearest walkable surface permitted by
        /// <paramref name="areaMask"/> within <paramref name="maxDistance"/> (strictly 0 B GC).
        /// </summary>
        /// <param name="queryPoint">Query point in target graph space.</param>
        /// <param name="maxDistance">Maximum Euclidean projection distance in world units (&gt;= 0).</param>
        /// <param name="areaMask">32-bit navigation area inclusion bitmask.</param>
        /// <param name="projection">Closest matching surface point, or <see cref="SurfacePoint.Invalid"/> when not found.</param>
        /// <returns><c>true</c> if a matching surface was found within <paramref name="maxDistance"/>; otherwise <c>false</c>.</returns>
        public bool TryFindNearestSurfacePoint(
            Vector2 queryPoint,
            float maxDistance,
            int areaMask,
            out SurfacePoint projection)
        {
            return SpatialIndex.TryFindNearestSurfacePoint(
                _spans,
                _subspans,
                queryPoint,
                maxDistance,
                areaMask,
                out projection);
        }

        /// <summary>
        /// Projects <paramref name="queryPoint"/> onto the nearest walkable surface permitted by
        /// <paramref name="profile"/>'s <see cref="AgentProfile.AreaMask"/> within <paramref name="maxDistance"/>
        /// (strictly 0 B GC).
        /// </summary>
        /// <param name="queryPoint">Query point in target graph space.</param>
        /// <param name="maxDistance">Maximum Euclidean projection distance in world units (&gt;= 0).</param>
        /// <param name="profile">Agent profile providing runtime <see cref="AgentProfile.AreaMask"/>.</param>
        /// <param name="projection">Closest matching surface point, or <see cref="SurfacePoint.Invalid"/> when not found.</param>
        /// <returns><c>true</c> if a matching surface was found within <paramref name="maxDistance"/>; otherwise <c>false</c>.</returns>
        public bool TryFindNearestSurfacePoint(
            Vector2 queryPoint,
            float maxDistance,
            in AgentProfile profile,
            out SurfacePoint projection)
        {
            return SpatialIndex.TryFindNearestSurfacePoint(
                _spans,
                _subspans,
                queryPoint,
                maxDistance,
                profile.AreaMask,
                out projection);
        }

        internal DirectedSurfaceSpan[] RawSpans => _spans;

        internal WalkableSubspan[] RawSubspans => _subspans;

        internal SurfaceNode[] RawNodes => _nodes;

        internal int[] RawNodeEdgeOffsets => _nodeEdgeOffsets;

        internal GraphEdge[] RawEdges => _edges;
    }
}
