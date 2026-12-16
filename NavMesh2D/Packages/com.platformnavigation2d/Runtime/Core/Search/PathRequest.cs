// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Immutable query parameters describing a 2D surface pathfinding request.

using UnityEngine;
using PlatformNavigation2D.Core.Profiles;

namespace PlatformNavigation2D.Core.Search
{
    /// <summary>
    /// Immutable input specification for <see cref="SurfacePathfinder.FindPath"/> (see ADR-005 section 3.4.1).
    /// </summary>
    public readonly struct PathRequest
    {
        /// <summary>
        /// Default maximum Euclidean distance in world units for projecting start and goal onto walkable surfaces.
        /// </summary>
        public const float DefaultMaxProjectionDistance = 5f;

        /// <summary>
        /// World-space query start position.
        /// </summary>
        public Vector2 Start { get; }

        /// <summary>
        /// World-space query goal position.
        /// </summary>
        public Vector2 Goal { get; }

        /// <summary>
        /// Agent profile supplying runtime area cost multipliers and capability metadata.
        /// </summary>
        public AgentProfile Profile { get; }

        /// <summary>
        /// 32-bit navigation area inclusion bitmask applied during surface projection and A* traversal.
        /// </summary>
        public int AreaMask { get; }

        /// <summary>
        /// Maximum Euclidean distance in world units allowed when snapping <see cref="Start"/> and <see cref="Goal"/>
        /// onto walkable surfaces.
        /// </summary>
        public float MaxProjectionDistance { get; }

        /// <summary>
        /// When <c>true</c>, returns <see cref="PathStatus.Partial"/> to the closest reachable node if the goal
        /// cannot be reached.
        /// </summary>
        public bool AllowPartialPath { get; }

        /// <summary>
        /// Optional upper limit on expanded A* nodes (<c>0</c> = unlimited).
        /// </summary>
        public int MaxExpandedNodes { get; }

        /// <summary>
        /// Initializes a <see cref="PathRequest"/> using <paramref name="profile"/>'s <see cref="AgentProfile.AreaMask"/>.
        /// </summary>
        /// <param name="start">World-space start position.</param>
        /// <param name="goal">World-space goal position.</param>
        /// <param name="profile">Agent profile used for area mask and area cost evaluation.</param>
        /// <param name="maxProjectionDistance">Maximum surface projection radius in world units.</param>
        /// <param name="allowPartialPath">Whether to return a partial path when the goal is unreachable.</param>
        /// <param name="maxExpandedNodes">Maximum expanded nodes budget (<c>0</c> = unlimited).</param>
        public PathRequest(
            Vector2 start,
            Vector2 goal,
            in AgentProfile profile,
            float maxProjectionDistance = DefaultMaxProjectionDistance,
            bool allowPartialPath = false,
            int maxExpandedNodes = 0)
            : this(start, goal, profile, profile.AreaMask, maxProjectionDistance, allowPartialPath, maxExpandedNodes)
        {
        }

        /// <summary>
        /// Initializes a <see cref="PathRequest"/> with an explicit runtime <paramref name="areaMask"/> override.
        /// </summary>
        /// <param name="start">World-space start position.</param>
        /// <param name="goal">World-space goal position.</param>
        /// <param name="profile">Agent profile providing runtime area cost multipliers.</param>
        /// <param name="areaMask">Explicit 32-bit navigation area mask for this query.</param>
        /// <param name="maxProjectionDistance">Maximum surface projection radius in world units.</param>
        /// <param name="allowPartialPath">Whether to return a partial path when the goal is unreachable.</param>
        /// <param name="maxExpandedNodes">Maximum expanded nodes budget (<c>0</c> = unlimited).</param>
        public PathRequest(
            Vector2 start,
            Vector2 goal,
            in AgentProfile profile,
            int areaMask,
            float maxProjectionDistance = DefaultMaxProjectionDistance,
            bool allowPartialPath = false,
            int maxExpandedNodes = 0)
        {
            Start = start;
            Goal = goal;
            Profile = profile;
            AreaMask = areaMask;
            MaxProjectionDistance = maxProjectionDistance;
            AllowPartialPath = allowPartialPath;
            MaxExpandedNodes = maxExpandedNodes < 0 ? 0 : maxExpandedNodes;
        }
    }
}
