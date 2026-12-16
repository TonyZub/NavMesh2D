// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Unity-serializable 1:1 storage representation of SurfaceNode.

using System;
using UnityEngine;
using PlatformNavigation2D.Core.Graph;

namespace PlatformNavigation2D.Core.Serialization
{
    /// <summary>
    /// Unity-serializable counterpart of <see cref="SurfaceNode"/> stored inside
    /// <see cref="BakedGraphVariantData"/> (see ADR-005 section 3.3.2).
    /// </summary>
    [Serializable]
    public struct SerializedSurfaceNode
    {
        [SerializeField] private int _id;
        [SerializeField] private int _spanId;
        [SerializeField] private int _subspanId;
        [SerializeField] private float _parametricT;
        [SerializeField] private Vector2 _position;
        [SerializeField] private Vector2 _outwardNormal;
        [SerializeField] private byte _areaId;

        /// <summary>Dense node index.</summary>
        public int Id => _id;

        /// <summary>Owning span index.</summary>
        public int SpanId => _spanId;

        /// <summary>Owning walkable subspan index.</summary>
        public int SubspanId => _subspanId;

        /// <summary>Parametric coordinate along the owning span.</summary>
        public float ParametricT => _parametricT;

        /// <summary>World-space node position.</summary>
        public Vector2 Position => _position;

        /// <summary>Unit outward surface normal.</summary>
        public Vector2 OutwardNormal => _outwardNormal;

        /// <summary>Navigation area index in <c>[0, 31]</c>.</summary>
        public byte AreaId => _areaId;

        /// <summary>
        /// Projects a runtime <see cref="SurfaceNode"/> into a serializable value.
        /// </summary>
        /// <param name="node">Runtime node.</param>
        /// <returns>Serializable copy.</returns>
        public static SerializedSurfaceNode FromNode(in SurfaceNode node)
        {
            return new SerializedSurfaceNode
            {
                _id = node.Id,
                _spanId = node.SpanId,
                _subspanId = node.SubspanId,
                _parametricT = node.ParametricT,
                _position = node.Position,
                _outwardNormal = node.OutwardNormal,
                _areaId = node.AreaId
            };
        }

        /// <summary>
        /// Reconstructs a runtime <see cref="SurfaceNode"/>.
        /// </summary>
        /// <returns>Immutable runtime <see cref="SurfaceNode"/>.</returns>
        public SurfaceNode ToNode()
        {
            return new SurfaceNode(
                _id,
                _spanId,
                _subspanId,
                _parametricT,
                _position,
                _outwardNormal,
                _areaId);
        }
    }
}
