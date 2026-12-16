// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Pure DTO describing a raw off-mesh traversal link prior to anchor snapping in SurfaceGraphBuilder.

using System;
using UnityEngine;
using PlatformNavigation2D.Core.Profiles;

namespace PlatformNavigation2D.Core.Graph
{
    /// <summary>
    /// Pure value descriptor of a manual or generated off-mesh traversal link decoupled from
    /// Unity's <c>NavigationLink2D</c> component (see ADR-006 section 3.1.2).
    /// </summary>
    public readonly struct RawOffMeshLink2D
    {
        /// <summary>
        /// Default maximum anchor snap radius in world units.
        /// </summary>
        public const float DefaultMaxAnchorSnapDistance = 1.5f;

        /// <summary>
        /// Originating source identifier (in Unity: <c>NavigationLink2D.GetInstanceID()</c>; excluded from bake hashes).
        /// </summary>
        public int SourceId { get; }

        /// <summary>
        /// World-space start anchor position.
        /// </summary>
        public Vector2 StartPosition { get; }

        /// <summary>
        /// World-space end anchor position.
        /// </summary>
        public Vector2 EndPosition { get; }

        /// <summary>
        /// Semantic traversal kind (<see cref="TraversalKind.Jump"/>, <see cref="TraversalKind.Drop"/>,
        /// <see cref="TraversalKind.Climb"/>, <see cref="TraversalKind.Ladder"/>,
        /// <see cref="TraversalKind.RidePlatform"/>, <see cref="TraversalKind.Teleport"/>, <see cref="TraversalKind.Custom"/>).
        /// </summary>
        public TraversalKind Kind { get; }

        /// <summary>
        /// When <c>true</c>, generates symmetric Start &lt;-&gt; End edges; when <c>false</c>, Start -&gt; End one-way only.
        /// </summary>
        public bool IsBidirectional { get; }

        /// <summary>
        /// Navigation area index (<c>0..31</c>, default <c>0</c>) evaluated against runtime <c>AreaMask</c> and <c>AreaCosts</c>.
        /// </summary>
        public byte AreaId { get; }

        /// <summary>
        /// Static cost multiplier (<c>&gt;= 1.0</c> for metric links, default <c>1.0</c>).
        /// </summary>
        public float CostMultiplier { get; }

        /// <summary>
        /// Optional explicit fixed cost (<c>&lt;= 0</c> = derive automatically from Euclidean anchor distance).
        /// </summary>
        public float ExplicitCost { get; }

        /// <summary>
        /// Marks this link as non-metric (automatically true for <see cref="TraversalKind.Teleport"/>
        /// or when <see cref="ExplicitCost"/> is smaller than Euclidean distance).
        /// </summary>
        public bool IsNonMetric { get; }

        /// <summary>
        /// Initial runtime enabled state of this link (can be toggled at runtime via <see cref="SurfaceGraph.SetLinkEnabled"/>).
        /// </summary>
        public bool IsEnabled { get; }

        /// <summary>
        /// Maximum Euclidean distance in world units allowed when snapping anchors onto walkable subspans.
        /// </summary>
        public float MaxAnchorSnapDistance { get; }

        /// <summary>
        /// Maximum permitted agent radius in world units (<c>&lt;= 0</c> = unlimited).
        /// </summary>
        public float MaxAllowedAgentRadius { get; }

        /// <summary>
        /// Maximum permitted agent height in world units (<c>&lt;= 0</c> = unlimited).
        /// </summary>
        public float MaxAllowedAgentHeight { get; }

        /// <summary>
        /// Required <see cref="TraversalCapabilities"/> bitmask evaluated against <see cref="AgentProfile.TraversalCapabilityMask"/>.
        /// </summary>
        public uint RequiredCapabilityMask { get; }

        /// <summary>
        /// Non-negative custom executor identifier for <see cref="TraversalKind.Custom"/> links (default <c>0</c>).
        /// </summary>
        public int ExecutorId { get; }

        /// <summary>
        /// Initializes a new <see cref="RawOffMeshLink2D"/> descriptor.
        /// </summary>
        /// <param name="sourceId">Originating source identifier.</param>
        /// <param name="startPosition">World-space start anchor.</param>
        /// <param name="endPosition">World-space end anchor.</param>
        /// <param name="kind">Semantic traversal kind.</param>
        /// <param name="isBidirectional">Whether the link is bidirectional.</param>
        /// <param name="areaId">Navigation area index in <c>[0, 31]</c>.</param>
        /// <param name="costMultiplier">Static cost multiplier (&gt;= 1 for metric links).</param>
        /// <param name="explicitCost">Explicit fixed cost (&lt;= 0 for automatic metric distance).</param>
        /// <param name="isNonMetric">Whether the link is non-metric.</param>
        /// <param name="isEnabled">Initial enabled state.</param>
        /// <param name="maxAnchorSnapDistance">Maximum anchor snap distance in world units (&gt; 0).</param>
        /// <param name="maxAllowedAgentRadius">Maximum allowed agent radius (&lt;= 0 = unlimited).</param>
        /// <param name="maxAllowedAgentHeight">Maximum allowed agent height (&lt;= 0 = unlimited).</param>
        /// <param name="requiredCapabilityMask">Explicit capability bitmask, or <c>null</c> to derive from <paramref name="kind"/>.</param>
        /// <param name="executorId">Custom executor id (&gt;= 0).</param>
        public RawOffMeshLink2D(
            int sourceId,
            Vector2 startPosition,
            Vector2 endPosition,
            TraversalKind kind = TraversalKind.Jump,
            bool isBidirectional = true,
            byte areaId = 0,
            float costMultiplier = 1f,
            float explicitCost = 0f,
            bool isNonMetric = false,
            bool isEnabled = true,
            float maxAnchorSnapDistance = DefaultMaxAnchorSnapDistance,
            float maxAllowedAgentRadius = 0f,
            float maxAllowedAgentHeight = 0f,
            uint? requiredCapabilityMask = null,
            int executorId = 0)
        {
            SourceId = sourceId;
            StartPosition = startPosition;
            EndPosition = endPosition;
            Kind = kind;
            IsBidirectional = isBidirectional;
            AreaId = areaId;
            CostMultiplier = costMultiplier;
            ExplicitCost = explicitCost;
            IsNonMetric = isNonMetric || kind == TraversalKind.Teleport;
            IsEnabled = isEnabled;
            MaxAnchorSnapDistance = maxAnchorSnapDistance;
            MaxAllowedAgentRadius = maxAllowedAgentRadius;
            MaxAllowedAgentHeight = maxAllowedAgentHeight;
            RequiredCapabilityMask = requiredCapabilityMask ?? GetDefaultCapabilityMask(kind);
            ExecutorId = executorId < 0 ? 0 : executorId;
        }

        /// <summary>
        /// Returns the default <see cref="TraversalCapabilities"/> bitmask associated with <paramref name="kind"/>.
        /// </summary>
        /// <param name="kind">Traversal kind.</param>
        /// <returns>Corresponding capability bitmask.</returns>
        public static uint GetDefaultCapabilityMask(TraversalKind kind)
        {
            switch (kind)
            {
                case TraversalKind.Jump:
                    return (uint)TraversalCapabilities.Jump;
                case TraversalKind.Drop:
                    return (uint)TraversalCapabilities.Drop;
                case TraversalKind.Climb:
                    return (uint)TraversalCapabilities.Climb;
                case TraversalKind.Ladder:
                    return (uint)TraversalCapabilities.Ladder;
                case TraversalKind.RidePlatform:
                    return (uint)TraversalCapabilities.RidePlatform;
                case TraversalKind.Teleport:
                    return (uint)TraversalCapabilities.Teleport;
                default:
                    return (uint)TraversalCapabilities.None;
            }
        }
    }
}
