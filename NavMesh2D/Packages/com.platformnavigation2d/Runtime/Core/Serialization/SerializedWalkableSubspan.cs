// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Unity-serializable 1:1 storage representation of WalkableSubspan.

using System;
using UnityEngine;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Core.Graph;

namespace PlatformNavigation2D.Core.Serialization
{
    /// <summary>
    /// Unity-serializable counterpart of <see cref="WalkableSubspan"/> stored inside
    /// <see cref="BakedGraphVariantData"/> (see ADR-005 section 3.3.2).
    /// </summary>
    [Serializable]
    public struct SerializedWalkableSubspan
    {
        [SerializeField] private int _id;
        [SerializeField] private int _spanId;
        [SerializeField] private float _startT;
        [SerializeField] private float _endT;
        [SerializeField] private int _startNodeId;
        [SerializeField] private int _endNodeId;
        [SerializeField] private float _measuredClearance;
        [SerializeField] private byte _areaId;
        [SerializeField] private SurfaceSpanFlags _flags;

        /// <summary>Dense subspan identifier.</summary>
        public int Id => _id;

        /// <summary>Owning span identifier.</summary>
        public int SpanId => _spanId;

        /// <summary>Start parametric coordinate in <c>[0, 1]</c>.</summary>
        public float StartT => _startT;

        /// <summary>End parametric coordinate in <c>[StartT, 1]</c>.</summary>
        public float EndT => _endT;

        /// <summary>Start routing node index.</summary>
        public int StartNodeId => _startNodeId;

        /// <summary>End routing node index.</summary>
        public int EndNodeId => _endNodeId;

        /// <summary>Measured vertical clearance in world units.</summary>
        public float MeasuredClearance => _measuredClearance;

        /// <summary>Navigation area index in <c>[0, 31]</c>.</summary>
        public byte AreaId => _areaId;

        /// <summary>Span modifier flags.</summary>
        public SurfaceSpanFlags Flags => _flags;

        /// <summary>
        /// Projects a runtime <see cref="WalkableSubspan"/> into a serializable value.
        /// </summary>
        /// <param name="subspan">Runtime subspan.</param>
        /// <returns>Serializable copy.</returns>
        public static SerializedWalkableSubspan FromSubspan(in WalkableSubspan subspan)
        {
            return new SerializedWalkableSubspan
            {
                _id = subspan.Id,
                _spanId = subspan.SpanId,
                _startT = subspan.StartT,
                _endT = subspan.EndT,
                _startNodeId = subspan.StartNodeId,
                _endNodeId = subspan.EndNodeId,
                _measuredClearance = subspan.MeasuredClearance,
                _areaId = subspan.AreaId,
                _flags = subspan.Flags
            };
        }

        /// <summary>
        /// Reconstructs a runtime <see cref="WalkableSubspan"/>.
        /// </summary>
        /// <returns>Immutable runtime <see cref="WalkableSubspan"/>.</returns>
        public WalkableSubspan ToSubspan()
        {
            return new WalkableSubspan(
                _id,
                _spanId,
                _startT,
                _endT,
                _startNodeId,
                _endNodeId,
                _measuredClearance,
                _areaId,
                _flags);
        }
    }
}
