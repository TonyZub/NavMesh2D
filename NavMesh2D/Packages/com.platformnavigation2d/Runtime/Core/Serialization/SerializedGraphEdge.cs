// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Unity-serializable 1:1 storage representation of GraphEdge.

using System;
using UnityEngine;
using PlatformNavigation2D.Core.Graph;

namespace PlatformNavigation2D.Core.Serialization
{
    /// <summary>
    /// Unity-serializable counterpart of <see cref="GraphEdge"/> stored inside
    /// <see cref="BakedGraphVariantData"/> (see ADR-005 section 3.3.2).
    /// </summary>
    [Serializable]
    public struct SerializedGraphEdge
    {
        [SerializeField] private int _fromNodeId;
        [SerializeField] private int _toNodeId;
        [SerializeField] private int _spanId;
        [SerializeField] private float _baseDistance;
        [SerializeField] private float _costMultiplier;
        [SerializeField] private TraversalKind _kind;
        [SerializeField] private uint _capabilityMask;
        [SerializeField] private byte _areaId;
        [SerializeField] private bool _isOneWay;
        [SerializeField] private bool _isEnabled;
        [SerializeField] private int _linkIndexPlusOne;

        /// <summary>Source node index.</summary>
        public int FromNodeId => _fromNodeId;

        /// <summary>Destination node index.</summary>
        public int ToNodeId => _toNodeId;

        /// <summary>Owning span index or <c>-1</c> for inter-span edges.</summary>
        public int SpanId => _spanId;

        /// <summary>Metric base distance in world units.</summary>
        public float BaseDistance => _baseDistance;

        /// <summary>Static cost multiplier.</summary>
        public float CostMultiplier => _costMultiplier;

        /// <summary>Semantic traversal kind.</summary>
        public TraversalKind Kind => _kind;

        /// <summary>Required agent capability bits.</summary>
        public uint CapabilityMask => _capabilityMask;

        /// <summary>Navigation area index in <c>[0, 31]</c>.</summary>
        public byte AreaId => _areaId;

        /// <summary>Whether the edge is one-way.</summary>
        public bool IsOneWay => _isOneWay;

        /// <summary>Whether the edge is enabled.</summary>
        public bool IsEnabled => _isEnabled;

        /// <summary>
        /// Owning off-mesh link id (<c>0..LinkCount-1</c>) or <see cref="OffMeshLink2D.InvalidId"/> (<c>-1</c>).
        /// Stored as <c>_linkIndexPlusOne</c> so legacy v1 assets with default <c>0</c> deserialize as <c>-1</c> (ADR-006).
        /// </summary>
        public int LinkId => _linkIndexPlusOne > 0 ? _linkIndexPlusOne - 1 : OffMeshLink2D.InvalidId;

        /// <summary>
        /// Projects a runtime <see cref="GraphEdge"/> into a serializable value.
        /// </summary>
        /// <param name="edge">Runtime edge.</param>
        /// <returns>Serializable copy.</returns>
        public static SerializedGraphEdge FromEdge(in GraphEdge edge)
        {
            return new SerializedGraphEdge
            {
                _fromNodeId = edge.FromNodeId,
                _toNodeId = edge.ToNodeId,
                _spanId = edge.SpanId,
                _baseDistance = edge.BaseDistance,
                _costMultiplier = edge.CostMultiplier,
                _kind = edge.Kind,
                _capabilityMask = edge.CapabilityMask,
                _areaId = edge.AreaId,
                _isOneWay = edge.IsOneWay,
                _isEnabled = edge.IsEnabled,
                _linkIndexPlusOne = edge.LinkId >= 0 ? edge.LinkId + 1 : 0
            };
        }

        /// <summary>
        /// Reconstructs a runtime <see cref="GraphEdge"/>.
        /// </summary>
        /// <returns>Immutable runtime <see cref="GraphEdge"/>.</returns>
        public GraphEdge ToEdge()
        {
            return new GraphEdge(
                _fromNodeId,
                _toNodeId,
                _spanId,
                _baseDistance,
                _costMultiplier,
                _kind,
                _capabilityMask,
                _areaId,
                _isOneWay,
                _isEnabled,
                LinkId);
        }
    }
}
