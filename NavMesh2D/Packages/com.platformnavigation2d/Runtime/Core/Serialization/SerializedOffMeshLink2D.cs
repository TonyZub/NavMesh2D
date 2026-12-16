// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Unity-serializable 1:1 storage representation of OffMeshLink2D.

using System;
using UnityEngine;
using PlatformNavigation2D.Core.Graph;

namespace PlatformNavigation2D.Core.Serialization
{
    /// <summary>
    /// Unity-serializable counterpart of <see cref="OffMeshLink2D"/> stored inside
    /// <see cref="BakedGraphVariantData"/> (see ADR-006 section 3.1.3).
    /// </summary>
    [Serializable]
    public struct SerializedOffMeshLink2D
    {
        [SerializeField] private int _id;
        [SerializeField] private int _sourceId;
        [SerializeField] private int _startNodeId;
        [SerializeField] private int _endNodeId;
        [SerializeField] private int _startSpanId;
        [SerializeField] private int _startSubspanId;
        [SerializeField] private float _startParametricT;
        [SerializeField] private Vector2 _startPosition;
        [SerializeField] private Vector2 _startNormal;
        [SerializeField] private byte _startAreaId;
        [SerializeField] private float _startDistance;
        [SerializeField] private int _endSpanId;
        [SerializeField] private int _endSubspanId;
        [SerializeField] private float _endParametricT;
        [SerializeField] private Vector2 _endPosition;
        [SerializeField] private Vector2 _endNormal;
        [SerializeField] private byte _endAreaId;
        [SerializeField] private float _endDistance;
        [SerializeField] private TraversalKind _kind;
        [SerializeField] private bool _isBidirectional;
        [SerializeField] private byte _areaId;
        [SerializeField] private float _baseDistance;
        [SerializeField] private float _costMultiplier;
        [SerializeField] private bool _isNonMetric;
        [SerializeField] private bool _defaultEnabled;
        [SerializeField] private uint _requiredCapabilityMask;
        [SerializeField] private int _executorId;

        /// <summary>Dense link identifier.</summary>
        public int Id => _id;

        /// <summary>Originating source identifier.</summary>
        public int SourceId => _sourceId;

        /// <summary>Start routing node index.</summary>
        public int StartNodeId => _startNodeId;

        /// <summary>End routing node index.</summary>
        public int EndNodeId => _endNodeId;

        /// <summary>Semantic traversal kind.</summary>
        public TraversalKind Kind => _kind;

        /// <summary>Whether the link is bidirectional.</summary>
        public bool IsBidirectional => _isBidirectional;

        /// <summary>Navigation area index.</summary>
        public byte AreaId => _areaId;

        /// <summary>Base distance or explicit cost.</summary>
        public float BaseDistance => _baseDistance;

        /// <summary>Static cost multiplier.</summary>
        public float CostMultiplier => _costMultiplier;

        /// <summary>Whether the link is non-metric.</summary>
        public bool IsNonMetric => _isNonMetric;

        /// <summary>Default baked enabled state.</summary>
        public bool DefaultEnabled => _defaultEnabled;

        /// <summary>Required agent capability bitmask.</summary>
        public uint RequiredCapabilityMask => _requiredCapabilityMask;

        /// <summary>Custom executor identifier.</summary>
        public int ExecutorId => _executorId;

        /// <summary>Start anchor world position.</summary>
        public Vector2 StartPosition => _startPosition;

        /// <summary>End anchor world position.</summary>
        public Vector2 EndPosition => _endPosition;

        /// <summary>
        /// Projects a runtime <see cref="OffMeshLink2D"/> into a serializable value.
        /// </summary>
        /// <param name="link">Runtime off-mesh link.</param>
        /// <returns>Serializable copy.</returns>
        public static SerializedOffMeshLink2D FromLink(in OffMeshLink2D link)
        {
            return new SerializedOffMeshLink2D
            {
                _id = link.Id,
                _sourceId = link.SourceId,
                _startNodeId = link.StartNodeId,
                _endNodeId = link.EndNodeId,
                _startSpanId = link.StartSurface.SpanId,
                _startSubspanId = link.StartSurface.SubspanId,
                _startParametricT = link.StartSurface.ParametricT,
                _startPosition = link.StartSurface.Position,
                _startNormal = link.StartSurface.OutwardNormal,
                _startAreaId = link.StartSurface.AreaId,
                _startDistance = link.StartSurface.Distance,
                _endSpanId = link.EndSurface.SpanId,
                _endSubspanId = link.EndSurface.SubspanId,
                _endParametricT = link.EndSurface.ParametricT,
                _endPosition = link.EndSurface.Position,
                _endNormal = link.EndSurface.OutwardNormal,
                _endAreaId = link.EndSurface.AreaId,
                _endDistance = link.EndSurface.Distance,
                _kind = link.Kind,
                _isBidirectional = link.IsBidirectional,
                _areaId = link.AreaId,
                _baseDistance = link.BaseDistance,
                _costMultiplier = link.CostMultiplier,
                _isNonMetric = link.IsNonMetric,
                _defaultEnabled = link.DefaultEnabled,
                _requiredCapabilityMask = link.RequiredCapabilityMask,
                _executorId = link.ExecutorId
            };
        }

        /// <summary>
        /// Reconstructs a runtime <see cref="OffMeshLink2D"/>.
        /// </summary>
        /// <returns>Immutable runtime <see cref="OffMeshLink2D"/>.</returns>
        public OffMeshLink2D ToLink()
        {
            var startSurface = new SurfacePoint(
                _startSpanId,
                _startSubspanId,
                _startParametricT,
                _startPosition,
                _startNormal,
                _startAreaId,
                _startDistance);

            var endSurface = new SurfacePoint(
                _endSpanId,
                _endSubspanId,
                _endParametricT,
                _endPosition,
                _endNormal,
                _endAreaId,
                _endDistance);

            return new OffMeshLink2D(
                _id,
                _sourceId,
                _startNodeId,
                _endNodeId,
                startSurface,
                endSurface,
                _kind,
                _isBidirectional,
                _areaId,
                _baseDistance,
                _costMultiplier,
                _isNonMetric,
                _defaultEnabled,
                _requiredCapabilityMask,
                _executorId);
        }
    }
}
