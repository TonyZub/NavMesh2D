// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Serializable per-profile baked CSR SurfaceGraph and UniformGrid2D variant payload.

using System;
using UnityEngine;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Core.Graph;

namespace PlatformNavigation2D.Core.Serialization
{
    /// <summary>
    /// Serializable per-profile baked <see cref="SurfaceGraph"/> CSR payload stored inside
    /// <see cref="BakedSurfaceData.GraphVariants"/> (see ADR-004 section 3.2.1 and ADR-005 section 3.3.2).
    /// </summary>
    [Serializable]
    public sealed class BakedGraphVariantData
    {
        [SerializeField] private BakeHash128 _profileHash;
        [SerializeField] private string _profileName;
        [SerializeField] private Rect _worldBounds;
        [SerializeField] private bool _hasNonMetricEdges;
        [SerializeField] private SerializedWalkableSubspan[] _subspans;
        [SerializeField] private SerializedSurfaceNode[] _nodes;
        [SerializeField] private int[] _nodeEdgeOffsets;
        [SerializeField] private SerializedGraphEdge[] _edges;
        [SerializeField] private SerializedUniformGrid2D _spatialIndex;
        [SerializeField] private SerializedOffMeshLink2D[] _links;

        /// <summary>
        /// Deterministic 128-bit structural hash of the <c>AgentProfile</c> that produced this variant.
        /// </summary>
        public BakeHash128 ProfileHash => _profileHash;

        /// <summary>
        /// Human-readable agent profile name for editor diagnostics.
        /// </summary>
        public string ProfileName => _profileName ?? string.Empty;

        /// <summary>
        /// World-space AABB enclosing all walkable subspans in this variant.
        /// </summary>
        public Rect WorldBounds => _worldBounds;

        /// <summary>
        /// Indicates whether any edge in this variant is non-metric (such as a teleport).
        /// </summary>
        public bool HasNonMetricEdges => _hasNonMetricEdges;

        /// <summary>
        /// Number of serialized walkable subspans.
        /// </summary>
        public int SubspanCount => _subspans != null ? _subspans.Length : 0;

        /// <summary>
        /// Number of serialized routing nodes.
        /// </summary>
        public int NodeCount => _nodes != null ? _nodes.Length : 0;

        /// <summary>
        /// Number of serialized directed CSR edges.
        /// </summary>
        public int EdgeCount => _edges != null ? _edges.Length : 0;

        /// <summary>
        /// Number of serialized off-mesh traversal links.
        /// </summary>
        public int LinkCount => _links != null ? _links.Length : 0;

        /// <summary>
        /// Serialized flat CSR spatial index.
        /// </summary>
        public SerializedUniformGrid2D SpatialIndex => _spatialIndex;

        /// <summary>
        /// Initializes an empty <see cref="BakedGraphVariantData"/> instance for Unity deserialization.
        /// </summary>
        public BakedGraphVariantData()
        {
            _profileHash = BakeHash128.Empty;
            _profileName = string.Empty;
            _worldBounds = Rect.zero;
            _hasNonMetricEdges = false;
            _subspans = Array.Empty<SerializedWalkableSubspan>();
            _nodes = Array.Empty<SerializedSurfaceNode>();
            _nodeEdgeOffsets = new int[] { 0 };
            _edges = Array.Empty<SerializedGraphEdge>();
            _spatialIndex = SerializedUniformGrid2D.FromGrid(UniformGrid2D.CreateEmpty());
            _links = Array.Empty<SerializedOffMeshLink2D>();
        }

        /// <summary>
        /// Initializes a minimal <see cref="BakedGraphVariantData"/> metadata slot for a profile.
        /// </summary>
        /// <param name="profileHash">Deterministic structural profile hash.</param>
        /// <param name="profileName">Human-readable profile name.</param>
        public BakedGraphVariantData(BakeHash128 profileHash, string profileName)
            : this()
        {
            _profileHash = profileHash;
            _profileName = profileName ?? string.Empty;
        }

        /// <summary>
        /// Serializes a runtime <see cref="SurfaceGraph"/> into a <see cref="BakedGraphVariantData"/> payload.
        /// </summary>
        /// <param name="profileName">Human-readable profile name for editor display.</param>
        /// <param name="graph">Runtime <see cref="SurfaceGraph"/> to serialize.</param>
        /// <returns>Serializable <see cref="BakedGraphVariantData"/> snapshot.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="graph"/> is <c>null</c>.</exception>
        public static BakedGraphVariantData FromSurfaceGraph(string profileName, SurfaceGraph graph)
        {
            if (graph == null)
            {
                throw new ArgumentNullException(nameof(graph));
            }

            WalkableSubspan[] rawSubspans = graph.RawSubspans;
            SurfaceNode[] rawNodes = graph.RawNodes;
            int[] rawOffsets = graph.RawNodeEdgeOffsets;
            GraphEdge[] rawEdges = graph.RawEdges;
            OffMeshLink2D[] rawLinks = graph.RawLinks;

            SerializedWalkableSubspan[] subspans = rawSubspans.Length > 0
                ? new SerializedWalkableSubspan[rawSubspans.Length]
                : Array.Empty<SerializedWalkableSubspan>();
            for (int i = 0; i < rawSubspans.Length; i++)
            {
                subspans[i] = SerializedWalkableSubspan.FromSubspan(rawSubspans[i]);
            }

            SerializedSurfaceNode[] nodes = rawNodes.Length > 0
                ? new SerializedSurfaceNode[rawNodes.Length]
                : Array.Empty<SerializedSurfaceNode>();
            for (int i = 0; i < rawNodes.Length; i++)
            {
                nodes[i] = SerializedSurfaceNode.FromNode(rawNodes[i]);
            }

            SerializedGraphEdge[] edges = rawEdges.Length > 0
                ? new SerializedGraphEdge[rawEdges.Length]
                : Array.Empty<SerializedGraphEdge>();
            for (int i = 0; i < rawEdges.Length; i++)
            {
                edges[i] = SerializedGraphEdge.FromEdge(rawEdges[i]);
            }

            SerializedOffMeshLink2D[] links = rawLinks.Length > 0
                ? new SerializedOffMeshLink2D[rawLinks.Length]
                : Array.Empty<SerializedOffMeshLink2D>();
            for (int i = 0; i < rawLinks.Length; i++)
            {
                links[i] = SerializedOffMeshLink2D.FromLink(rawLinks[i]);
            }

            return new BakedGraphVariantData
            {
                _profileHash = graph.ProfileHash,
                _profileName = profileName ?? string.Empty,
                _worldBounds = graph.WorldBounds,
                _hasNonMetricEdges = graph.HasStaticNonMetricEdges,
                _subspans = subspans,
                _nodes = nodes,
                _nodeEdgeOffsets = rawOffsets.Length > 0 ? (int[])rawOffsets.Clone() : new int[] { 0 },
                _edges = edges,
                _spatialIndex = SerializedUniformGrid2D.FromGrid(graph.SpatialIndex),
                _links = links
            };
        }

        /// <summary>
        /// Reconstructs a runtime <see cref="SurfaceGraph"/> from this serialized variant without
        /// recomputing geometry clearance or spatial buckets (see ADR-005 section 3.3.2).
        /// </summary>
        /// <param name="sharedSpans">Backing normalized spans array shared by the parent <see cref="BakedSurfaceData"/>.</param>
        /// <param name="gravityDirection">Normalized world-space gravity direction from the parent bake header.</param>
        /// <returns>Reconstructed runtime <see cref="SurfaceGraph"/>.</returns>
        public SurfaceGraph ToSurfaceGraph(DirectedSurfaceSpan[] sharedSpans, Vector2 gravityDirection)
        {
            DirectedSurfaceSpan[] spans = sharedSpans ?? Array.Empty<DirectedSurfaceSpan>();

            WalkableSubspan[] subspans = _subspans != null && _subspans.Length > 0
                ? new WalkableSubspan[_subspans.Length]
                : Array.Empty<WalkableSubspan>();
            for (int i = 0; i < subspans.Length; i++)
            {
                subspans[i] = _subspans[i].ToSubspan();
            }

            SurfaceNode[] nodes = _nodes != null && _nodes.Length > 0
                ? new SurfaceNode[_nodes.Length]
                : Array.Empty<SurfaceNode>();
            for (int i = 0; i < nodes.Length; i++)
            {
                nodes[i] = _nodes[i].ToNode();
            }

            int[] offsets = _nodeEdgeOffsets != null && _nodeEdgeOffsets.Length == nodes.Length + 1
                ? (int[])_nodeEdgeOffsets.Clone()
                : new int[nodes.Length + 1];

            GraphEdge[] edges = _edges != null && _edges.Length > 0
                ? new GraphEdge[_edges.Length]
                : Array.Empty<GraphEdge>();
            for (int i = 0; i < edges.Length; i++)
            {
                edges[i] = _edges[i].ToEdge();
            }

            OffMeshLink2D[] links = _links != null && _links.Length > 0
                ? new OffMeshLink2D[_links.Length]
                : Array.Empty<OffMeshLink2D>();
            for (int i = 0; i < links.Length; i++)
            {
                links[i] = _links[i].ToLink();
            }

            UniformGrid2D spatialIndex = _spatialIndex.ToGrid();
            return new SurfaceGraph(
                _profileHash,
                gravityDirection,
                _worldBounds,
                _hasNonMetricEdges,
                spans,
                subspans,
                nodes,
                offsets,
                edges,
                spatialIndex,
                links);
        }

        internal SerializedWalkableSubspan[] RawSubspans => _subspans;

        internal SerializedSurfaceNode[] RawNodes => _nodes;

        internal int[] RawNodeEdgeOffsets => _nodeEdgeOffsets;

        internal SerializedGraphEdge[] RawEdges => _edges;

        internal SerializedOffMeshLink2D[] RawLinks => _links;
    }
}
