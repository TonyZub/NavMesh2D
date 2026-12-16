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
        private readonly OffMeshLink2D[] _links;
        private readonly bool[] _linkEnabledStates;
        private readonly bool _hasStaticNonMetricEdges;

        private int _activeNonMetricLinkCount;
        private int _topologyVersion;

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
        /// Indicates whether any active edge in this graph is non-metric (for example an enabled
        /// <see cref="TraversalKind.Teleport"/> link), in which case A* disables Euclidean heuristic scaling.
        /// </summary>
        public bool HasActiveNonMetricEdges => _hasStaticNonMetricEdges || _activeNonMetricLinkCount > 0;

        /// <summary>
        /// Backwards-compatible alias for <see cref="HasActiveNonMetricEdges"/> (see ADR-006 section 3.1.3).
        /// </summary>
        public bool HasNonMetricEdges => HasActiveNonMetricEdges;

        /// <summary>
        /// Monotonic topology version incremented whenever a runtime link state changes via <see cref="SetLinkEnabled"/>.
        /// </summary>
        public int TopologyVersion => _topologyVersion;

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
        /// Number of resolved off-mesh traversal links stored in this graph.
        /// </summary>
        public int LinkCount => _links.Length;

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
        /// Resolved off-mesh traversal links (read-only span view without allocations).
        /// </summary>
        public ReadOnlySpan<OffMeshLink2D> Links => _links;

        /// <summary>
        /// Initializes a new <see cref="SurfaceGraph"/> from precomputed CSR arrays and optional off-mesh links.
        /// </summary>
        /// <param name="profileHash">Structural profile hash key.</param>
        /// <param name="gravityDirection">Normalized global gravity direction.</param>
        /// <param name="worldBounds">Tight world bounds of walkable geometry.</param>
        /// <param name="hasNonMetricEdges">Whether static non-link non-metric edges exist.</param>
        /// <param name="spans">Backing normalized surface spans.</param>
        /// <param name="subspans">Clearance-validated walkable subspans.</param>
        /// <param name="nodes">Routing nodes.</param>
        /// <param name="nodeEdgeOffsets">CSR offsets array of length <c>nodes.Length + 1</c>.</param>
        /// <param name="edges">CSR directed edges array.</param>
        /// <param name="spatialIndex">Prebuilt <see cref="UniformGrid2D"/> spatial index.</param>
        /// <param name="links">Optional array of resolved off-mesh traversal links.</param>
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
            UniformGrid2D spatialIndex,
            OffMeshLink2D[] links = null)
        {
            ProfileHash = profileHash;
            GravityDirection = gravityDirection;
            WorldBounds = worldBounds;
            _hasStaticNonMetricEdges = hasNonMetricEdges;
            _spans = spans ?? Array.Empty<DirectedSurfaceSpan>();
            _subspans = subspans ?? Array.Empty<WalkableSubspan>();
            _nodes = nodes ?? Array.Empty<SurfaceNode>();
            _nodeEdgeOffsets = nodeEdgeOffsets ?? new int[] { 0 };
            _edges = edges ?? Array.Empty<GraphEdge>();
            SpatialIndex = spatialIndex ?? UniformGrid2D.CreateEmpty();
            _links = links ?? Array.Empty<OffMeshLink2D>();
            _linkEnabledStates = _links.Length > 0 ? new bool[_links.Length] : Array.Empty<bool>();
            _activeNonMetricLinkCount = 0;
            _topologyVersion = 1;

            for (int i = 0; i < _links.Length; i++)
            {
                bool enabled = _links[i].DefaultEnabled;
                _linkEnabledStates[i] = enabled;
                if (enabled && _links[i].IsNonMetric)
                {
                    _activeNonMetricLinkCount++;
                }
            }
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
        /// Returns the resolved <see cref="OffMeshLink2D"/> at <paramref name="linkId"/>.
        /// </summary>
        /// <param name="linkId">Link index in <c>[0, LinkCount)</c>.</param>
        /// <returns>The link metadata at <paramref name="linkId"/>.</returns>
        public OffMeshLink2D GetLink(int linkId)
        {
            return _links[linkId];
        }

        /// <summary>
        /// Returns <c>true</c> if the off-mesh link at <paramref name="linkId"/> is currently enabled (0 B GC).
        /// </summary>
        /// <param name="linkId">Link index in <c>[0, LinkCount)</c>.</param>
        /// <returns><c>true</c> when enabled; <c>false</c> when disabled or out of range.</returns>
        public bool IsLinkEnabled(int linkId)
        {
            return linkId >= 0 && linkId < _linkEnabledStates.Length && _linkEnabledStates[linkId];
        }

        /// <summary>
        /// Enables or disables an off-mesh link at runtime in <c>O(1)</c> with 0 B GC, updating
        /// <see cref="HasActiveNonMetricEdges"/> and incrementing <see cref="TopologyVersion"/> on actual change.
        /// </summary>
        /// <param name="linkId">Link index in <c>[0, LinkCount)</c>.</param>
        /// <param name="enabled">Desired enabled state.</param>
        /// <returns><c>true</c> if the link existed and its state changed; otherwise <c>false</c>.</returns>
        public bool SetLinkEnabled(int linkId, bool enabled)
        {
            if (linkId < 0 || linkId >= _linkEnabledStates.Length)
            {
                return false;
            }

            if (_linkEnabledStates[linkId] == enabled)
            {
                return false;
            }

            _linkEnabledStates[linkId] = enabled;

            if (_links[linkId].IsNonMetric)
            {
                _activeNonMetricLinkCount += enabled ? 1 : -1;
                if (_activeNonMetricLinkCount < 0)
                {
                    _activeNonMetricLinkCount = 0;
                }
            }

            _topologyVersion++;
            return true;
        }

        /// <summary>
        /// Finds the first resolved off-mesh link matching <paramref name="sourceId"/> without allocations.
        /// </summary>
        /// <param name="sourceId">Originating source identifier (e.g. <c>NavigationLink2D.GetInstanceID()</c>).</param>
        /// <param name="linkId">Matching link index, or <see cref="OffMeshLink2D.InvalidId"/> if not found.</param>
        /// <returns><c>true</c> if a link with <paramref name="sourceId"/> was found; otherwise <c>false</c>.</returns>
        public bool TryFindLinkBySourceId(int sourceId, out int linkId)
        {
            for (int i = 0; i < _links.Length; i++)
            {
                if (_links[i].SourceId == sourceId)
                {
                    linkId = i;
                    return true;
                }
            }

            linkId = OffMeshLink2D.InvalidId;
            return false;
        }

        /// <summary>
        /// Returns <c>true</c> when <paramref name="edge"/> is enabled both statically and via its owning link state.
        /// </summary>
        /// <param name="edge">Graph edge to check.</param>
        /// <returns><c>true</c> if the edge may be traversed; otherwise <c>false</c>.</returns>
        public bool IsEdgeTraversable(in GraphEdge edge)
        {
            if (!edge.IsEnabled)
            {
                return false;
            }

            int linkId = edge.LinkId;
            return linkId < 0 || (linkId < _linkEnabledStates.Length && _linkEnabledStates[linkId]);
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

        /// <summary>
        /// Returns a detailed reflection-free estimate of the managed memory occupied by this graph (0 B GC, ADR-008).
        /// </summary>
        /// <returns>Structured <see cref="GraphMemoryEstimate"/> breakdown and per-element ratios.</returns>
        public GraphMemoryEstimate GetMemoryEstimate()
        {
            const long ArrayHeaderBytes = 24L;
            const long GraphObjectHeaderBytes = 128L;
            const long SpanStrideBytes = 64L;
            const long SubspanStrideBytes = 32L;
            const long NodeStrideBytes = 36L;
            const long EdgeStrideBytes = 32L;
            const long LinkStrideBytes = 112L;

            long spansBytes = ArrayHeaderBytes + ((long)_spans.Length * SpanStrideBytes);
            long subspansBytes = ArrayHeaderBytes + ((long)_subspans.Length * SubspanStrideBytes);
            long nodesBytes = ArrayHeaderBytes + ((long)_nodes.Length * NodeStrideBytes);
            long edgesBytes = (ArrayHeaderBytes * 2L)
                + ((long)_edges.Length * EdgeStrideBytes)
                + ((long)_nodeEdgeOffsets.Length * sizeof(int));
            long linksBytes = (ArrayHeaderBytes * 2L)
                + ((long)_links.Length * LinkStrideBytes)
                + ((long)_linkEnabledStates.Length * sizeof(byte));
            long spatialIndexBytes = SpatialIndex != null ? SpatialIndex.EstimateMemoryBytes() : 0L;

            return new GraphMemoryEstimate(
                spansBytes,
                subspansBytes,
                nodesBytes,
                edgesBytes,
                linksBytes,
                spatialIndexBytes,
                GraphObjectHeaderBytes,
                _spans.Length,
                _subspans.Length,
                _nodes.Length,
                _edges.Length,
                _links.Length);
        }

        /// <summary>
        /// Estimates the total managed memory footprint of this graph in bytes without reflection or GC (ADR-008).
        /// </summary>
        /// <returns>Total estimated managed bytes.</returns>
        public long EstimateMemoryBytes()
        {
            return GetMemoryEstimate().TotalBytes;
        }

        internal DirectedSurfaceSpan[] RawSpans => _spans;

        internal WalkableSubspan[] RawSubspans => _subspans;

        internal SurfaceNode[] RawNodes => _nodes;

        internal int[] RawNodeEdgeOffsets => _nodeEdgeOffsets;

        internal GraphEdge[] RawEdges => _edges;

        internal OffMeshLink2D[] RawLinks => _links;

        internal bool HasStaticNonMetricEdges => _hasStaticNonMetricEdges;

        /// <summary>
        /// Walks the monotonic intra-subspan Walk chain starting from <c>subspan.StartNodeId</c>
        /// to locate the two nodes immediately bracketing <paramref name="parametricT"/> (0 B GC).
        /// </summary>
        internal void FindBracketingNodesOnSubspan(
            int subspanId,
            float parametricT,
            out int leftNodeId,
            out int rightNodeId)
        {
            WalkableSubspan subspan = _subspans[subspanId];
            leftNodeId = subspan.StartNodeId;
            rightNodeId = subspan.EndNodeId;

            if (leftNodeId == rightNodeId)
            {
                return;
            }

            int current = subspan.StartNodeId;
            int safetySteps = 0;
            int maxSteps = _nodes.Length;

            while (current != subspan.EndNodeId && safetySteps < maxSteps)
            {
                safetySteps++;
                float currentT = _nodes[current].ParametricT;
                int nextOnSubspan = SurfaceNode.InvalidId;
                float bestNextT = float.MaxValue;

                GetNodeEdgeRange(current, out int edgeStart, out int edgeCount);
                for (int i = 0; i < edgeCount; i++)
                {
                    GraphEdge edge = _edges[edgeStart + i];
                    if (edge.Kind != TraversalKind.Walk || edge.SpanId != subspan.SpanId || edge.LinkId >= 0)
                    {
                        continue;
                    }

                    SurfaceNode candidate = _nodes[edge.ToNodeId];
                    if (candidate.SubspanId != subspanId || candidate.ParametricT <= currentT)
                    {
                        continue;
                    }

                    if (candidate.ParametricT < bestNextT)
                    {
                        bestNextT = candidate.ParametricT;
                        nextOnSubspan = candidate.Id;
                    }
                }

                if (nextOnSubspan < 0)
                {
                    break;
                }

                if (parametricT >= currentT && parametricT <= bestNextT)
                {
                    leftNodeId = current;
                    rightNodeId = nextOnSubspan;
                    return;
                }

                current = nextOnSubspan;
            }
        }
    }
}
