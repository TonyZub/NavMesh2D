// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: ScriptableObject asset configuring NavigationWorld2D scheduling budgets and dynamic bridge defaults.

using UnityEngine;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Core.Search;

namespace PlatformNavigation2D.Unity.World
{
    /// <summary>
    /// Reusable <see cref="ScriptableObject"/> asset storing <see cref="NavigationWorld2D"/> runtime
    /// execution mode, per-frame <see cref="PathRequestScheduler"/> budgets, dynamic bridge tolerances,
    /// and default <see cref="NavigationAreaCatalog2D"/> (see ADR-008 section 3.2.2).
    /// </summary>
    [CreateAssetMenu(
        fileName = "NavigationSettings2D",
        menuName = "Platform Navigation 2D/Navigation Settings 2D")]
    public sealed class NavigationSettings2D : ScriptableObject
    {
        /// <summary>
        /// Default maximum pathfinding requests executed per frame in <see cref="PathExecutionMode.Scheduled"/>.
        /// </summary>
        public const int DefaultMaxPathRequestsPerFrame = 32;

        /// <summary>
        /// Default soft per-frame pathfinding time budget in milliseconds (<c>0</c> = count limit only).
        /// </summary>
        public const float DefaultMaxPathBudgetMilliseconds = 1.5f;

        /// <summary>
        /// Minimum allowed initial slot capacity for the internal <see cref="PathRequestScheduler"/>.
        /// </summary>
        public const int MinSchedulerCapacity = 16;

        [Header("Pathfinding Scheduler (ADR-008)")]
        [Tooltip("Immediate runs A* synchronously; Scheduled spreads bursts across frames via PathRequestScheduler.")]
        [SerializeField] private PathExecutionMode _executionMode = PathExecutionMode.Immediate;

        [Tooltip("Maximum number of scheduled A* requests processed per frame (clamped >= 1).")]
        [Min(1)]
        [SerializeField] private int _maxPathRequestsPerFrame = DefaultMaxPathRequestsPerFrame;

        [Tooltip("Soft wall-clock budget in milliseconds per frame for scheduled A* batches (0 = count limit only).")]
        [Min(0f)]
        [SerializeField] private float _maxPathBudgetMillisecondsPerFrame = DefaultMaxPathBudgetMilliseconds;

        [Tooltip("Initial preallocated slot capacity for PathRequestScheduler (clamped >= 16).")]
        [Min(MinSchedulerCapacity)]
        [SerializeField] private int _initialSchedulerCapacity = PathRequestScheduler.DefaultInitialCapacity;

        [Header("Dynamic Bridges (ADR-007)")]
        [Tooltip("Maximum horizontal docking gap between islands in world units for automatic bridges.")]
        [Min(0f)]
        [SerializeField] private float _maxHorizontalGap = DynamicBridgeConfig.DefaultMaxHorizontalGap;

        [Tooltip("Maximum vertical offset classified as a flat Walk bridge between islands.")]
        [Min(0f)]
        [SerializeField] private float _walkMaxVerticalDelta = DynamicBridgeConfig.DefaultWalkMaxVerticalDelta;

        [Tooltip("Synthesize one-way automatic Drop bridges from higher islands onto lower islands.")]
        [SerializeField] private bool _allowAutoDropBridges = false;

        [Tooltip("Maximum downward drop height in world units when automatic Drop bridges are enabled.")]
        [Min(0f)]
        [SerializeField] private float _maxAutoDropHeight = DynamicBridgeConfig.DefaultMaxAutoDropHeight;

        [Tooltip("Distance threshold for reusing an existing destination SurfaceNode on bridge links.")]
        [Min(0f)]
        [SerializeField] private float _nodeReuseEpsilon = DynamicBridgeConfig.DefaultNodeReuseEpsilon;

        [Tooltip("Broadphase padding added to island bounds when scanning neighboring islands (<= 0 = auto).")]
        [SerializeField] private float _broadphasePadding = -1f;

        [Header("Default Catalog")]
        [Tooltip("Fallback NavigationAreaCatalog2D used when NavigationWorld2D has no explicit catalog assigned.")]
        [SerializeField] private NavigationAreaCatalog2D _defaultAreaCatalog;

        /// <summary>
        /// Path execution mode (<see cref="PathExecutionMode.Immediate"/> or
        /// <see cref="PathExecutionMode.Scheduled"/>).
        /// </summary>
        public PathExecutionMode ExecutionMode
        {
            get => _executionMode;
            set => _executionMode = value;
        }

        /// <summary>
        /// Maximum number of scheduled pathfinding requests executed per frame (<c>&gt;= 1</c>).
        /// </summary>
        public int MaxPathRequestsPerFrame
        {
            get => _maxPathRequestsPerFrame < 1 ? 1 : _maxPathRequestsPerFrame;
            set => _maxPathRequestsPerFrame = value < 1 ? 1 : value;
        }

        /// <summary>
        /// Soft wall-clock time budget in milliseconds per frame for scheduled path batches (<c>0</c> = disabled).
        /// </summary>
        public float MaxPathBudgetMillisecondsPerFrame
        {
            get => SanitizeNonNegative(_maxPathBudgetMillisecondsPerFrame, DefaultMaxPathBudgetMilliseconds);
            set => _maxPathBudgetMillisecondsPerFrame = SanitizeNonNegative(value, DefaultMaxPathBudgetMilliseconds);
        }

        /// <summary>
        /// Initial preallocated request-slot capacity of <see cref="PathRequestScheduler"/> (<c>&gt;= 16</c>).
        /// </summary>
        public int InitialSchedulerCapacity
        {
            get => _initialSchedulerCapacity < MinSchedulerCapacity ? MinSchedulerCapacity : _initialSchedulerCapacity;
            set => _initialSchedulerCapacity = value < MinSchedulerCapacity ? MinSchedulerCapacity : value;
        }

        /// <summary>
        /// Maximum horizontal docking gap in world units for automatic inter-island bridges.
        /// </summary>
        public float MaxHorizontalGap
        {
            get => SanitizeNonNegative(_maxHorizontalGap, DynamicBridgeConfig.DefaultMaxHorizontalGap);
            set => _maxHorizontalGap = SanitizeNonNegative(value, DynamicBridgeConfig.DefaultMaxHorizontalGap);
        }

        /// <summary>
        /// Maximum vertical difference classified as a flat <see cref="TraversalKind.Walk"/> bridge.
        /// </summary>
        public float WalkMaxVerticalDelta
        {
            get => SanitizeNonNegative(_walkMaxVerticalDelta, DynamicBridgeConfig.DefaultWalkMaxVerticalDelta);
            set => _walkMaxVerticalDelta = SanitizeNonNegative(value, DynamicBridgeConfig.DefaultWalkMaxVerticalDelta);
        }

        /// <summary>
        /// Enables one-way automatic <see cref="TraversalKind.Drop"/> bridges between islands.
        /// </summary>
        public bool AllowAutoDropBridges
        {
            get => _allowAutoDropBridges;
            set => _allowAutoDropBridges = value;
        }

        /// <summary>
        /// Maximum downward drop height in world units when <see cref="AllowAutoDropBridges"/> is enabled.
        /// </summary>
        public float MaxAutoDropHeight
        {
            get => SanitizeNonNegative(_maxAutoDropHeight, DynamicBridgeConfig.DefaultMaxAutoDropHeight);
            set => _maxAutoDropHeight = SanitizeNonNegative(value, DynamicBridgeConfig.DefaultMaxAutoDropHeight);
        }

        /// <summary>
        /// Distance threshold for snapping dynamic bridges onto existing destination nodes.
        /// </summary>
        public float NodeReuseEpsilon
        {
            get => SanitizeNonNegative(_nodeReuseEpsilon, DynamicBridgeConfig.DefaultNodeReuseEpsilon);
            set => _nodeReuseEpsilon = SanitizeNonNegative(value, DynamicBridgeConfig.DefaultNodeReuseEpsilon);
        }

        /// <summary>
        /// Broadphase island-bounds padding in world units (<c>&lt;= 0</c> derives automatically from gap).
        /// </summary>
        public float BroadphasePadding
        {
            get => float.IsNaN(_broadphasePadding) || float.IsInfinity(_broadphasePadding) ? -1f : _broadphasePadding;
            set => _broadphasePadding = float.IsNaN(value) || float.IsInfinity(value) ? -1f : value;
        }

        /// <summary>
        /// Optional default <see cref="NavigationAreaCatalog2D"/> used when a world has no explicit catalog.
        /// </summary>
        public NavigationAreaCatalog2D DefaultAreaCatalog
        {
            get => _defaultAreaCatalog;
            set => _defaultAreaCatalog = value;
        }

        private void OnValidate()
        {
            _maxPathRequestsPerFrame = _maxPathRequestsPerFrame < 1 ? 1 : _maxPathRequestsPerFrame;
            _maxPathBudgetMillisecondsPerFrame = SanitizeNonNegative(
                _maxPathBudgetMillisecondsPerFrame,
                DefaultMaxPathBudgetMilliseconds);
            _initialSchedulerCapacity = _initialSchedulerCapacity < MinSchedulerCapacity
                ? MinSchedulerCapacity
                : _initialSchedulerCapacity;
            _maxHorizontalGap = SanitizeNonNegative(_maxHorizontalGap, DynamicBridgeConfig.DefaultMaxHorizontalGap);
            _walkMaxVerticalDelta = SanitizeNonNegative(
                _walkMaxVerticalDelta,
                DynamicBridgeConfig.DefaultWalkMaxVerticalDelta);
            _maxAutoDropHeight = SanitizeNonNegative(_maxAutoDropHeight, DynamicBridgeConfig.DefaultMaxAutoDropHeight);
            _nodeReuseEpsilon = SanitizeNonNegative(_nodeReuseEpsilon, DynamicBridgeConfig.DefaultNodeReuseEpsilon);

            if (float.IsNaN(_broadphasePadding) || float.IsInfinity(_broadphasePadding))
            {
                _broadphasePadding = -1f;
            }
        }

        /// <summary>
        /// Builds an immutable <see cref="DynamicBridgeConfig"/> matching this settings asset (0 B GC).
        /// </summary>
        /// <returns>Validated <see cref="DynamicBridgeConfig"/>.</returns>
        public DynamicBridgeConfig ToBridgeConfig()
        {
            return new DynamicBridgeConfig(
                maxHorizontalGap: MaxHorizontalGap,
                walkMaxVerticalDelta: WalkMaxVerticalDelta,
                maxStepHeightOverride: 0f,
                allowAutoDropBridges: _allowAutoDropBridges,
                maxAutoDropHeight: MaxAutoDropHeight,
                nodeReuseEpsilon: NodeReuseEpsilon,
                broadphasePadding: BroadphasePadding);
        }

        private static float SanitizeNonNegative(float value, float fallback)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return fallback;
            }

            return value < 0f ? 0f : value;
        }
    }
}
