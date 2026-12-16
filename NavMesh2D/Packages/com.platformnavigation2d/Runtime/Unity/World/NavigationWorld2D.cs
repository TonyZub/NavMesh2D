// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Scene runtime facade managing composite dynamic worlds, islands, obstacles, and zero-GC queries.

using System;
using System.Collections.Generic;
using UnityEngine;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Core.Profiles;
using PlatformNavigation2D.Core.Search;
using PlatformNavigation2D.Core.Serialization;
using PlatformNavigation2D.Unity.Components;

namespace PlatformNavigation2D.Unity.World
{
    /// <summary>
    /// Scene runtime service linking active <see cref="NavigationSurface2D"/> components (static and
    /// <see cref="SurfaceMobility.DynamicIsland"/>), <see cref="NavigationObstacle2D"/> blockers,
    /// an optional <see cref="NavigationAreaCatalog2D"/>, per-profile <see cref="DynamicNavigationWorld"/>
    /// instances, and a reusable <see cref="PathQueryContext"/> for zero-GC spatial sampling and A*
    /// pathfinding (see ADR-005 section 3.5 and ADR-007 section 3.5.3).
    /// </summary>
    /// <remarks>
    /// <c>Update</c> is strictly a thin orchestrator that early-exits in <c>O(1)</c> (0 B GC) when the
    /// internal <see cref="PathRequestScheduler"/> has no pending requests. Dynamic updates are batched
    /// lazily at most once per frame via <see cref="EnsureDynamicStateFlushedForCurrentFrame"/> or applied
    /// immediately via <see cref="FlushDynamicUpdates"/>. Static registries reset on
    /// <see cref="RuntimeInitializeLoadType.SubsystemRegistration"/> for disabled domain reload safety.
    /// </remarks>
    [DisallowMultipleComponent]
    [AddComponentMenu("Platform Navigation 2D/Navigation World 2D")]
    public sealed class NavigationWorld2D : MonoBehaviour, IPathWorldResolver
    {
        private static readonly List<NavigationWorld2D> ActiveWorlds = new List<NavigationWorld2D>();
        private static readonly List<NavigationSurface2D> SceneSurfaces = new List<NavigationSurface2D>();
        private static readonly List<NavigationObstacle2D> SceneObstacles = new List<NavigationObstacle2D>();

        [Header("Settings (ADR-008)")]
        [Tooltip("Optional NavigationSettings2D asset configuring Immediate/Scheduled mode, budgets, and defaults.")]
        [SerializeField] private NavigationSettings2D _settings;

        [Header("World Sources")]
        [Tooltip("Optional explicit list of NavigationSurface2D components managed by this world.")]
        [SerializeField] private NavigationSurface2D[] _surfaces = Array.Empty<NavigationSurface2D>();

        [Tooltip("Optional explicit list of NavigationObstacle2D components managed by this world.")]
        [SerializeField] private NavigationObstacle2D[] _obstacles = Array.Empty<NavigationObstacle2D>();

        [Tooltip("Optional shared catalog defining navigation area names and base traversal cost multipliers.")]
        [SerializeField] private NavigationAreaCatalog2D _areaCatalog;

        [Tooltip("Automatically include enabled NavigationSurface2D components from loaded scenes.")]
        [SerializeField] private bool _autoCollectActiveSurfaces = true;

        [Tooltip("Automatically include enabled NavigationObstacle2D components from loaded scenes.")]
        [SerializeField] private bool _autoCollectActiveObstacles = true;

        [Tooltip("Build and cache a runtime SurfaceGraph on demand if a baked variant is missing.")]
        [SerializeField] private bool _allowRuntimeGraphFallback = true;

        [Header("Dynamic Bridges (ADR-007)")]
        [Tooltip("Maximum horizontal docking gap between islands in world units for automatic bridges.")]
        [Min(0f)]
        [SerializeField] private float _bridgeMaxHorizontalGap = DynamicBridgeConfig.DefaultMaxHorizontalGap;

        [Tooltip("Maximum vertical delta classified as a flat Walk bridge between islands.")]
        [Min(0f)]
        [SerializeField] private float _bridgeWalkMaxVerticalDelta = DynamicBridgeConfig.DefaultWalkMaxVerticalDelta;

        [Tooltip("Synthesize one-way automatic Drop bridges from higher islands onto lower islands.")]
        [SerializeField] private bool _bridgeAllowAutoDrop = false;

        [Tooltip("Maximum downward drop height in world units when automatic Drop bridges are enabled.")]
        [Min(0f)]
        [SerializeField] private float _bridgeMaxAutoDropHeight = DynamicBridgeConfig.DefaultMaxAutoDropHeight;

        private readonly SurfacePathfinder _pathfinder = new SurfacePathfinder();
        private readonly SurfaceGraphBuilder _graphBuilder = new SurfaceGraphBuilder();
        private readonly PathQueryContext _queryContext = new PathQueryContext();
        private readonly List<NavigationSurface2D> _resolvedSurfaces = new List<NavigationSurface2D>();
        private readonly List<NavigationObstacle2D> _resolvedObstacles = new List<NavigationObstacle2D>();
        private readonly List<DynamicWorldEntry> _dynamicWorlds = new List<DynamicWorldEntry>();
        private readonly List<SharedBakedGraphEntry> _sharedBakedGraphs = new List<SharedBakedGraphEntry>();
        private readonly List<DirectedSurfaceSpan> _fallbackSpanScratch = new List<DirectedSurfaceSpan>();
        private readonly List<RawOffMeshLink2D> _fallbackLinkScratch = new List<RawOffMeshLink2D>();

        private PathRequestScheduler _scheduler;
        private int _lastFlushedFrame = -1;
        private bool _hasFlushedAtLeastOnce;
        private bool _surfacesDiscoveredInEditMode;
        private bool _obstaclesDiscoveredInEditMode;

        /// <summary>
        /// First currently active <see cref="NavigationWorld2D"/> in loaded scenes, or <c>null</c>.
        /// </summary>
        public static NavigationWorld2D Active => ActiveWorlds.Count > 0 ? ActiveWorlds[0] : null;

        /// <summary>
        /// Optional <see cref="NavigationSettings2D"/> asset controlling scheduler mode, budgets, and defaults
        /// (see ADR-008 section 3.2.3).
        /// </summary>
        public NavigationSettings2D Settings
        {
            get => _settings;
            set => _settings = value;
        }

        /// <summary>
        /// Effective path execution mode (<see cref="PathExecutionMode.Immediate"/> when <see cref="Settings"/>
        /// is unassigned).
        /// </summary>
        public PathExecutionMode EffectiveExecutionMode =>
            _settings != null ? _settings.ExecutionMode : PathExecutionMode.Immediate;

        /// <summary>
        /// Effective maximum number of scheduled pathfinding requests executed per frame.
        /// </summary>
        public int EffectiveMaxRequestsPerFrame => _settings != null
            ? _settings.MaxPathRequestsPerFrame
            : NavigationSettings2D.DefaultMaxPathRequestsPerFrame;

        /// <summary>
        /// Effective soft wall-clock time budget in milliseconds per frame for scheduled path batches.
        /// </summary>
        public double EffectiveMaxBudgetMilliseconds => _settings != null
            ? _settings.MaxPathBudgetMillisecondsPerFrame
            : NavigationSettings2D.DefaultMaxPathBudgetMilliseconds;

        /// <summary>
        /// Current zero-GC telemetry snapshot of the world's <see cref="PathRequestScheduler"/>.
        /// </summary>
        public PathSchedulerTelemetry SchedulerTelemetry =>
            _scheduler != null ? _scheduler.GetTelemetry() : default;

        /// <summary>
        /// Effective area catalog supplying default area names and traversal cost multipliers
        /// (falls back to <see cref="NavigationSettings2D.DefaultAreaCatalog"/> when unset).
        /// </summary>
        public NavigationAreaCatalog2D AreaCatalog
        {
            get => _areaCatalog != null
                ? _areaCatalog
                : (_settings != null ? _settings.DefaultAreaCatalog : null);
            set => _areaCatalog = value;
        }

        /// <summary>
        /// When <c>true</c>, active <see cref="NavigationSurface2D"/> components are registered automatically.
        /// </summary>
        public bool AutoCollectActiveSurfaces
        {
            get => _autoCollectActiveSurfaces;
            set
            {
                if (_autoCollectActiveSurfaces == value)
                {
                    return;
                }

                _autoCollectActiveSurfaces = value;
                RebuildResolvedSurfaceList();
            }
        }

        /// <summary>
        /// When <c>true</c>, active <see cref="NavigationObstacle2D"/> components are registered automatically.
        /// </summary>
        public bool AutoCollectActiveObstacles
        {
            get => _autoCollectActiveObstacles;
            set
            {
                if (_autoCollectActiveObstacles == value)
                {
                    return;
                }

                _autoCollectActiveObstacles = value;
                RebuildResolvedObstacleList();
            }
        }

        /// <summary>
        /// When <c>true</c>, missing baked graph variants are constructed on demand and cached.
        /// </summary>
        public bool AllowRuntimeGraphFallback
        {
            get => _allowRuntimeGraphFallback;
            set => _allowRuntimeGraphFallback = value;
        }

        /// <summary>
        /// Effective <see cref="DynamicBridgeConfig"/> used when constructing per-profile
        /// <see cref="DynamicNavigationWorld"/> instances (delegates to <see cref="Settings"/> when assigned).
        /// </summary>
        public DynamicBridgeConfig BridgeConfig => _settings != null
            ? _settings.ToBridgeConfig()
            : new DynamicBridgeConfig(
                maxHorizontalGap: _bridgeMaxHorizontalGap,
                walkMaxVerticalDelta: _bridgeWalkMaxVerticalDelta,
                maxStepHeightOverride: 0f,
                allowAutoDropBridges: _bridgeAllowAutoDrop,
                maxAutoDropHeight: _bridgeMaxAutoDropHeight);

        /// <summary>
        /// Read-only list of <see cref="NavigationSurface2D"/> components currently attached to this world.
        /// </summary>
        public IReadOnlyList<NavigationSurface2D> RegisteredSurfaces
        {
            get
            {
                EnsureResolvedSurfacesReady();
                return _resolvedSurfaces;
            }
        }

        /// <summary>
        /// Read-only list of <see cref="NavigationObstacle2D"/> components currently attached to this world.
        /// </summary>
        public IReadOnlyList<NavigationObstacle2D> RegisteredObstacles
        {
            get
            {
                EnsureResolvedObstaclesReady();
                return _resolvedObstacles;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticRegistries()
        {
            ActiveWorlds.Clear();
            SceneSurfaces.Clear();
            SceneObstacles.Clear();
        }

        private void Awake()
        {
            EnsureSchedulerInitialized();
        }

        private void OnEnable()
        {
            EnsureSchedulerInitialized();
            if (!ActiveWorlds.Contains(this))
            {
                ActiveWorlds.Add(this);
            }

            RebuildResolvedSurfaceList();
            RebuildResolvedObstacleList();
        }

        private void Update()
        {
            ProcessScheduledPathRequests();
        }

        private void OnDisable()
        {
            ActiveWorlds.Remove(this);
            ClearInstanceState();
        }

        private void OnDestroy()
        {
            ActiveWorlds.Remove(this);
            ClearInstanceState();
        }

        private void OnValidate()
        {
            _bridgeMaxHorizontalGap = Mathf.Max(0f, _bridgeMaxHorizontalGap);
            _bridgeWalkMaxVerticalDelta = Mathf.Max(0f, _bridgeWalkMaxVerticalDelta);
            _bridgeMaxAutoDropHeight = Mathf.Max(0f, _bridgeMaxAutoDropHeight);
        }

        /// <summary>
        /// Replaces the explicit inspector surface list and rebuilds the active surface registry.
        /// </summary>
        /// <param name="surfaces">Explicit surface array (may be <c>null</c> or empty).</param>
        public void SetSurfaces(NavigationSurface2D[] surfaces)
        {
            _surfaces = surfaces ?? Array.Empty<NavigationSurface2D>();
            RebuildResolvedSurfaceList();
            InvalidateCache();
        }

        /// <summary>
        /// Replaces the explicit inspector obstacle list and rebuilds the active obstacle registry.
        /// </summary>
        /// <param name="obstacles">Explicit obstacle array (may be <c>null</c> or empty).</param>
        public void SetObstacles(NavigationObstacle2D[] obstacles)
        {
            _obstacles = obstacles ?? Array.Empty<NavigationObstacle2D>();
            RebuildResolvedObstacleList();
            InvalidateCache();
        }

        /// <summary>
        /// Explicitly registers a <see cref="NavigationSurface2D"/> with this world.
        /// </summary>
        /// <param name="surface">Surface component to register (ignored if <c>null</c> or already registered).</param>
        public void RegisterSurface(NavigationSurface2D surface)
        {
            if (surface == null)
            {
                return;
            }

            if (!_resolvedSurfaces.Contains(surface))
            {
                _resolvedSurfaces.Add(surface);
            }

            MarkSurfaceActiveStateInWorlds(surface, isActive: surface.isActiveAndEnabled);
        }

        /// <summary>
        /// Unregisters a <see cref="NavigationSurface2D"/> and marks its island for removal on the next flush.
        /// </summary>
        /// <param name="surface">Surface component to remove.</param>
        public void UnregisterSurface(NavigationSurface2D surface)
        {
            if (surface == null)
            {
                return;
            }

            _resolvedSurfaces.Remove(surface);
            MarkSurfaceForRemovalInWorlds(surface);
        }

        /// <summary>
        /// Explicitly registers a <see cref="NavigationObstacle2D"/> with this world.
        /// </summary>
        /// <param name="obstacle">Obstacle component to register (ignored if <c>null</c>).</param>
        public void RegisterObstacle(NavigationObstacle2D obstacle)
        {
            if (obstacle == null)
            {
                return;
            }

            if (!_resolvedObstacles.Contains(obstacle))
            {
                _resolvedObstacles.Add(obstacle);
            }

            MarkObstacleBlockingDirtyInWorlds(obstacle);
        }

        /// <summary>
        /// Unregisters a <see cref="NavigationObstacle2D"/> and marks it for removal on the next flush.
        /// </summary>
        /// <param name="obstacle">Obstacle component to remove.</param>
        public void UnregisterObstacle(NavigationObstacle2D obstacle)
        {
            if (obstacle == null)
            {
                return;
            }

            _resolvedObstacles.Remove(obstacle);
            MarkObstacleForRemovalInWorlds(obstacle);
        }

        /// <summary>
        /// Clears all cached <see cref="DynamicNavigationWorld"/> and shared baked graph entries so the next
        /// query reloads or rebuilds them from current surfaces and obstacles.
        /// </summary>
        public void InvalidateCache()
        {
            _dynamicWorlds.Clear();
            _sharedBakedGraphs.Clear();
            _hasFlushedAtLeastOnce = false;
            _lastFlushedFrame = -1;
        }

        /// <summary>
        /// Lazily applies pending dynamic island transforms, local rebuilds, and obstacle toggles at most once
        /// per frame (<c>O(1)</c>, 0 B GC on repeat calls within the same frame; see ADR-007 section 3.5.3).
        /// </summary>
        /// <returns><c>true</c> if a flush ran and changed world topology; otherwise <c>false</c>.</returns>
        public bool EnsureDynamicStateFlushedForCurrentFrame()
        {
            if (Application.isPlaying && _hasFlushedAtLeastOnce && _lastFlushedFrame == Time.frameCount)
            {
                return false;
            }

            return FlushDynamicUpdates();
        }

        /// <summary>
        /// Polls all registered <see cref="SurfaceMobility.DynamicIsland"/> surfaces and
        /// <see cref="NavigationObstacle2D"/> blockers and applies all queued changes in a single batch across
        /// every active per-profile <see cref="DynamicNavigationWorld"/> (0 B GC on idle frames and stationary
        /// obstacle toggles; see ADR-007 section 3.5.3).
        /// </summary>
        /// <returns><c>true</c> if any cached world's topology version incremented; otherwise <c>false</c>.</returns>
        public bool FlushDynamicUpdates()
        {
            EnsureResolvedSurfacesReady();
            EnsureResolvedObstaclesReady();
            PollDynamicTransformsOnce();

            bool anyWorldChanged = false;
            for (int i = 0; i < _dynamicWorlds.Count; i++)
            {
                if (FlushDynamicWorldEntry(_dynamicWorlds[i]))
                {
                    anyWorldChanged = true;
                }
            }

            _lastFlushedFrame = Time.frameCount;
            _hasFlushedAtLeastOnce = true;
            return anyWorldChanged;
        }

        /// <summary>
        /// Toggles an off-mesh link's runtime enabled state across all cached <see cref="DynamicNavigationWorld"/>
        /// instances matching <paramref name="linkSourceId"/> in <c>O(1)</c> per island with 0 B GC
        /// (see ADR-006 section 3.3.5 and ADR-007).
        /// </summary>
        /// <param name="linkSourceId">Originating <see cref="NavigationLink2D"/> instance ID.</param>
        /// <param name="enabled">Desired runtime enabled state.</param>
        /// <returns><c>true</c> if at least one cached island updated its link state; otherwise <c>false</c>.</returns>
        public bool SetLinkEnabledBySourceId(int linkSourceId, bool enabled)
        {
            bool changedAny = false;
            for (int i = 0; i < _dynamicWorlds.Count; i++)
            {
                DynamicNavigationWorld dynamicWorld = _dynamicWorlds[i].World;
                if (dynamicWorld.SetLinkEnabledBySourceId(linkSourceId, enabled))
                {
                    dynamicWorld.FlushPendingUpdates();
                    changedAny = true;
                }
            }

            return changedAny;
        }

        /// <summary>
        /// Toggles an off-mesh link's runtime enabled state across all cached <see cref="DynamicNavigationWorld"/>
        /// instances, matching first by <paramref name="linkSourceId"/> and falling back to anchor proximity so
        /// toggles remain valid across Unity restarts and player builds (0 B GC).
        /// </summary>
        /// <param name="linkSourceId">Originating <see cref="NavigationLink2D"/> instance ID.</param>
        /// <param name="worldStart">World-space start anchor position.</param>
        /// <param name="worldEnd">World-space end anchor position.</param>
        /// <param name="kind">Semantic traversal kind of the link.</param>
        /// <param name="maxSnapDistance">Maximum anchor tolerance in world units for fallback matching.</param>
        /// <param name="enabled">Desired runtime enabled state.</param>
        /// <returns><c>true</c> if at least one cached island updated its link state; otherwise <c>false</c>.</returns>
        public bool SetLinkEnabled(
            int linkSourceId,
            Vector2 worldStart,
            Vector2 worldEnd,
            TraversalKind kind,
            float maxSnapDistance,
            bool enabled)
        {
            if (SetLinkEnabledBySourceId(linkSourceId, enabled))
            {
                return true;
            }

            float tolerance = Mathf.Max(maxSnapDistance, 0.25f) + 0.05f;
            float maxDistSq = tolerance * tolerance;
            bool changedAny = false;

            for (int i = 0; i < _dynamicWorlds.Count; i++)
            {
                DynamicNavigationWorld dynamicWorld = _dynamicWorlds[i].World;
                bool worldChanged = false;
                int islandCount = dynamicWorld.IslandCount;

                for (int islandIdx = 0; islandIdx < islandCount; islandIdx++)
                {
                    NavigationIsland island = dynamicWorld.GetIslandAt(islandIdx);
                    SurfaceGraph graph = island.LocalGraph;
                    if (graph == null)
                    {
                        continue;
                    }

                    IslandTransform2D transform2D = island.Transform;
                    int linkCount = graph.LinkCount;
                    for (int linkId = 0; linkId < linkCount; linkId++)
                    {
                        OffMeshLink2D link = graph.GetLink(linkId);
                        if (link.Kind != kind)
                        {
                            continue;
                        }

                        Vector2 linkStartWorld = transform2D.LocalToWorldPoint(link.StartSurface.Position);
                        Vector2 linkEndWorld = transform2D.LocalToWorldPoint(link.EndSurface.Position);
                        if ((linkStartWorld - worldStart).sqrMagnitude <= maxDistSq
                            && (linkEndWorld - worldEnd).sqrMagnitude <= maxDistSq
                            && dynamicWorld.SetIslandLinkEnabled(island.IslandId, linkId, enabled))
                        {
                            worldChanged = true;
                            changedAny = true;
                            break;
                        }
                    }
                }

                if (worldChanged)
                {
                    dynamicWorld.FlushPendingUpdates();
                }
            }

            return changedAny;
        }

        /// <summary>
        /// Returns the current composite world topology version and combined bake revision for
        /// <paramref name="agentType"/> in <c>O(1)</c> with 0 B GC (see ADR-006 / ADR-007).
        /// </summary>
        /// <param name="agentType">
        /// Target agent type asset, or <c>null</c> to use <see cref="AgentProfile.DefaultGroundWalker"/>.
        /// </param>
        /// <param name="topologyVersion">Current <see cref="DynamicNavigationWorld.WorldTopologyVersion"/>.</param>
        /// <param name="bakeRevision">Combined revision across registered baked assets.</param>
        /// <returns><c>true</c> if a matching dynamic world is resolved; otherwise <c>false</c>.</returns>
        public bool TryGetGraphTopologyVersion(
            NavigationAgentType2D agentType,
            out int topologyVersion,
            out int bakeRevision)
        {
            return TryGetWorldTopologyVersion(agentType, out topologyVersion, out bakeRevision);
        }

        /// <summary>
        /// Returns the current composite <see cref="DynamicNavigationWorld.WorldTopologyVersion"/> and combined
        /// bake revision for <paramref name="agentType"/> in <c>O(1)</c> with 0 B GC (see ADR-007 section 3.5.4).
        /// </summary>
        /// <param name="agentType">
        /// Target agent type asset, or <c>null</c> to use <see cref="AgentProfile.DefaultGroundWalker"/>.
        /// </param>
        /// <param name="topologyVersion">Current <see cref="DynamicNavigationWorld.WorldTopologyVersion"/>.</param>
        /// <param name="bakeRevision">Combined revision across registered baked assets.</param>
        /// <returns><c>true</c> if a matching dynamic world is resolved; otherwise <c>false</c>.</returns>
        public bool TryGetWorldTopologyVersion(
            NavigationAgentType2D agentType,
            out int topologyVersion,
            out int bakeRevision)
        {
            AgentProfile profile = ResolveProfile(agentType);
            BakeHash128 profileHash = ResolveProfileHash(agentType, profile);
            return TryGetWorldTopologyVersionInternal(profile, profileHash, out topologyVersion, out bakeRevision);
        }

        /// <summary>
        /// Returns the current composite <see cref="DynamicNavigationWorld.WorldTopologyVersion"/> and combined
        /// bake revision for <paramref name="profile"/> in <c>O(1)</c> with 0 B GC.
        /// </summary>
        /// <param name="profile">Core agent profile.</param>
        /// <param name="topologyVersion">Current <see cref="DynamicNavigationWorld.WorldTopologyVersion"/>.</param>
        /// <param name="bakeRevision">Combined revision across registered baked assets.</param>
        /// <returns><c>true</c> if a matching dynamic world is resolved; otherwise <c>false</c>.</returns>
        public bool TryGetWorldTopologyVersion(
            in AgentProfile profile,
            out int topologyVersion,
            out int bakeRevision)
        {
            BakeHash128 profileHash = profile.ComputeBakeProfileHash();
            return TryGetWorldTopologyVersionInternal(profile, profileHash, out topologyVersion, out bakeRevision);
        }

        /// <summary>
        /// Retrieves the composite <see cref="DynamicNavigationWorld"/> matching <paramref name="agentType"/>
        /// (0 B GC after warmup; see ADR-007 section 3.5.3).
        /// </summary>
        /// <param name="agentType">
        /// Target agent type asset, or <c>null</c> to use <see cref="AgentProfile.DefaultGroundWalker"/>.
        /// </param>
        /// <param name="dynamicWorld">Resolved composite world, or <c>null</c>.</param>
        /// <returns><c>true</c> if a world with at least one island is available; otherwise <c>false</c>.</returns>
        public bool TryGetDynamicWorld(NavigationAgentType2D agentType, out DynamicNavigationWorld dynamicWorld)
        {
            AgentProfile profile = ResolveProfile(agentType);
            BakeHash128 profileHash = ResolveProfileHash(agentType, profile);
            return TryGetDynamicWorldInternal(profile, profileHash, out dynamicWorld);
        }

        /// <summary>
        /// Retrieves the composite <see cref="DynamicNavigationWorld"/> matching <paramref name="profile"/>
        /// (0 B GC after warmup).
        /// </summary>
        /// <param name="profile">Target core agent profile.</param>
        /// <param name="dynamicWorld">Resolved composite world, or <c>null</c>.</param>
        /// <returns><c>true</c> if a world with at least one island is available; otherwise <c>false</c>.</returns>
        public bool TryGetDynamicWorld(in AgentProfile profile, out DynamicNavigationWorld dynamicWorld)
        {
            BakeHash128 profileHash = profile.ComputeBakeProfileHash();
            return TryGetDynamicWorldInternal(profile, profileHash, out dynamicWorld);
        }

        /// <summary>
        /// Resolves the scene <see cref="NavigationSurface2D"/> owning <paramref name="islandId"/> inside
        /// <paramref name="dynamicWorld"/> (0 B GC).
        /// </summary>
        /// <param name="dynamicWorld">Composite world containing the island.</param>
        /// <param name="islandId">Island identifier to map back to a scene surface.</param>
        /// <param name="surface">Owning <see cref="NavigationSurface2D"/> when found; otherwise <c>null</c>.</param>
        /// <returns><c>true</c> if a matching surface is bound; otherwise <c>false</c>.</returns>
        public bool TryGetSurfaceForIsland(
            DynamicNavigationWorld dynamicWorld,
            int islandId,
            out NavigationSurface2D surface)
        {
            if (dynamicWorld != null)
            {
                for (int i = 0; i < _dynamicWorlds.Count; i++)
                {
                    DynamicWorldEntry entry = _dynamicWorlds[i];
                    if (!ReferenceEquals(entry.World, dynamicWorld))
                    {
                        continue;
                    }

                    return TryFindSurfaceForIsland(entry, islandId, out surface);
                }
            }

            surface = null;
            return false;
        }

        /// <summary>
        /// Pre-loads or builds the composite <see cref="DynamicNavigationWorld"/> for all active surfaces and
        /// obstacles, performs an initial dynamic flush, and warms internal query capacity to guarantee 0 B GC
        /// on subsequent queries and obstacle toggles.
        /// </summary>
        /// <param name="agentType">
        /// Optional agent type to warm; when <c>null</c>, warms <see cref="AgentProfile.DefaultGroundWalker"/>.
        /// </param>
        public void Warmup(NavigationAgentType2D agentType = null)
        {
            AgentProfile profile = ResolveProfile(agentType);
            BakeHash128 profileHash = ResolveProfileHash(agentType, profile);
            WarmupInternal(profile, profileHash);
        }

        /// <summary>
        /// Pre-loads or builds the composite <see cref="DynamicNavigationWorld"/> for <paramref name="profile"/>
        /// and warms internal query capacity for 0 B GC steady-state execution.
        /// </summary>
        /// <param name="profile">Core agent profile to warm.</param>
        public void Warmup(in AgentProfile profile)
        {
            BakeHash128 profileHash = profile.ComputeBakeProfileHash();
            WarmupInternal(profile, profileHash);
        }

        /// <summary>
        /// Retrieves the backing <see cref="SurfaceGraph"/> of the primary static (or first active) surface
        /// matching <paramref name="agentType"/>.
        /// </summary>
        /// <param name="agentType">
        /// Target agent type asset, or <c>null</c> to use <see cref="AgentProfile.DefaultGroundWalker"/>.
        /// </param>
        /// <param name="graph">Resolved <see cref="SurfaceGraph"/> when found; otherwise <c>null</c>.</param>
        /// <returns><c>true</c> if a graph is available; otherwise <c>false</c>.</returns>
        public bool TryGetGraph(NavigationAgentType2D agentType, out SurfaceGraph graph)
        {
            AgentProfile profile = ResolveProfile(agentType);
            BakeHash128 profileHash = ResolveProfileHash(agentType, profile);
            return TryGetPrimaryGraphInternal(profile, profileHash, out graph);
        }

        /// <summary>
        /// Retrieves the backing <see cref="SurfaceGraph"/> of the primary static (or first active) surface
        /// matching <paramref name="profile"/>.
        /// </summary>
        /// <param name="profile">Target core agent profile.</param>
        /// <param name="graph">Resolved <see cref="SurfaceGraph"/> when found; otherwise <c>null</c>.</param>
        /// <returns><c>true</c> if a graph is available; otherwise <c>false</c>.</returns>
        public bool TryGetGraph(in AgentProfile profile, out SurfaceGraph graph)
        {
            BakeHash128 profileHash = profile.ComputeBakeProfileHash();
            return TryGetPrimaryGraphInternal(profile, profileHash, out graph);
        }

        /// <summary>
        /// Projects <paramref name="worldPosition"/> onto the nearest walkable, unblocked surface across all
        /// active static and dynamic islands permitted by <paramref name="agentType"/> within
        /// <paramref name="maxDistance"/> (strictly 0 B GC after warmup).
        /// </summary>
        /// <param name="worldPosition">Query position in 2D world coordinates.</param>
        /// <param name="agentType">
        /// Target agent type asset, or <c>null</c> to use <see cref="AgentProfile.DefaultGroundWalker"/>.
        /// </param>
        /// <param name="maxDistance">Maximum Euclidean projection distance in world units (&gt;= 0).</param>
        /// <param name="hit">Closest matching surface sample, or <see cref="SurfaceSample2D.Invalid"/>.</param>
        /// <returns>
        /// <c>true</c> if a walkable surface was found within <paramref name="maxDistance"/>; otherwise <c>false</c>.
        /// </returns>
        public bool TrySamplePosition(
            Vector2 worldPosition,
            NavigationAgentType2D agentType,
            float maxDistance,
            out SurfaceSample2D hit)
        {
            AgentProfile profile = ResolveProfile(agentType);
            BakeHash128 profileHash = ResolveProfileHash(agentType, profile);
            return TrySamplePositionInternal(worldPosition, profile, profileHash, maxDistance, out hit);
        }

        /// <summary>
        /// Projects <paramref name="worldPosition"/> onto the nearest walkable, unblocked surface across all
        /// active static and dynamic islands permitted by <paramref name="profile"/> within
        /// <paramref name="maxDistance"/> (strictly 0 B GC after warmup).
        /// </summary>
        /// <param name="worldPosition">Query position in 2D world coordinates.</param>
        /// <param name="profile">Core agent profile specifying structural graph class and runtime area mask.</param>
        /// <param name="maxDistance">Maximum Euclidean projection distance in world units (&gt;= 0).</param>
        /// <param name="hit">Closest matching surface sample, or <see cref="SurfaceSample2D.Invalid"/>.</param>
        /// <returns>
        /// <c>true</c> if a walkable surface was found within <paramref name="maxDistance"/>; otherwise <c>false</c>.
        /// </returns>
        public bool TrySamplePosition(
            Vector2 worldPosition,
            in AgentProfile profile,
            float maxDistance,
            out SurfaceSample2D hit)
        {
            BakeHash128 profileHash = profile.ComputeBakeProfileHash();
            return TrySamplePositionInternal(worldPosition, profile, profileHash, maxDistance, out hit);
        }

        /// <summary>
        /// Calculates an optimal multi-island 2D surface path from <paramref name="start"/> to
        /// <paramref name="destination"/> for <paramref name="agentType"/> into a reusable
        /// <paramref name="resultBuffer"/> (strictly 0 B GC after warmup).
        /// </summary>
        /// <param name="start">World-space path start position.</param>
        /// <param name="destination">World-space path destination position.</param>
        /// <param name="agentType">
        /// Target agent type asset, or <c>null</c> to use <see cref="AgentProfile.DefaultGroundWalker"/>.
        /// </param>
        /// <param name="resultBuffer">Reusable output path buffer cleared and populated with the query outcome.</param>
        /// <param name="allowPartialPath">
        /// When <c>true</c>, returns a <see cref="PathStatus.Partial"/> path to the closest reachable node
        /// if <paramref name="destination"/> is unreachable.
        /// </param>
        /// <param name="maxProjectionDistance">
        /// Maximum distance in world units for snapping start and destination onto walkable surfaces.
        /// </param>
        /// <returns>
        /// <c>true</c> if <paramref name="resultBuffer"/> contains a <see cref="PathStatus.Complete"/> or
        /// <see cref="PathStatus.Partial"/> path; otherwise <c>false</c>.
        /// </returns>
        /// <exception cref="ArgumentNullException">
        /// Thrown when <paramref name="resultBuffer"/> is <c>null</c>.
        /// </exception>
        public bool TryCalculatePath(
            Vector2 start,
            Vector2 destination,
            NavigationAgentType2D agentType,
            NavigationPathBuffer2D resultBuffer,
            bool allowPartialPath = false,
            float maxProjectionDistance = PathRequest.DefaultMaxProjectionDistance)
        {
            AgentProfile profile = ResolveProfile(agentType);
            BakeHash128 profileHash = ResolveProfileHash(agentType, profile);
            return TryCalculatePathInternal(
                start,
                destination,
                profile,
                profileHash,
                resultBuffer,
                allowPartialPath,
                maxProjectionDistance);
        }

        /// <summary>
        /// Calculates an optimal multi-island 2D surface path from <paramref name="start"/> to
        /// <paramref name="destination"/> for <paramref name="profile"/> into a reusable
        /// <paramref name="resultBuffer"/> (strictly 0 B GC after warmup).
        /// </summary>
        /// <param name="start">World-space path start position.</param>
        /// <param name="destination">World-space path destination position.</param>
        /// <param name="profile">Core agent profile specifying structural graph class, area mask, and costs.</param>
        /// <param name="resultBuffer">Reusable output path buffer cleared and populated with the query outcome.</param>
        /// <param name="allowPartialPath">
        /// When <c>true</c>, returns a <see cref="PathStatus.Partial"/> path to the closest reachable node
        /// if <paramref name="destination"/> is unreachable.
        /// </param>
        /// <param name="maxProjectionDistance">
        /// Maximum distance in world units for snapping start and destination onto walkable surfaces.
        /// </param>
        /// <returns>
        /// <c>true</c> if <paramref name="resultBuffer"/> contains a <see cref="PathStatus.Complete"/> or
        /// <see cref="PathStatus.Partial"/> path; otherwise <c>false</c>.
        /// </returns>
        /// <exception cref="ArgumentNullException">
        /// Thrown when <paramref name="resultBuffer"/> is <c>null</c>.
        /// </exception>
        public bool TryCalculatePath(
            Vector2 start,
            Vector2 destination,
            in AgentProfile profile,
            NavigationPathBuffer2D resultBuffer,
            bool allowPartialPath = false,
            float maxProjectionDistance = PathRequest.DefaultMaxProjectionDistance)
        {
            BakeHash128 profileHash = profile.ComputeBakeProfileHash();
            return TryCalculatePathInternal(
                start,
                destination,
                profile,
                profileHash,
                resultBuffer,
                allowPartialPath,
                maxProjectionDistance);
        }

        internal static void NotifySurfaceEnabled(NavigationSurface2D surface)
        {
            if (surface == null)
            {
                return;
            }

            if (!SceneSurfaces.Contains(surface))
            {
                SceneSurfaces.Add(surface);
            }

            for (int i = 0; i < ActiveWorlds.Count; i++)
            {
                NavigationWorld2D world = ActiveWorlds[i];
                if (world != null && (world._autoCollectActiveSurfaces || world.IsExplicitSurface(surface)))
                {
                    world.RegisterSurface(surface);
                }
            }
        }

        internal static void NotifySurfaceDisabled(NavigationSurface2D surface)
        {
            if (surface == null)
            {
                return;
            }

            SceneSurfaces.Remove(surface);

            for (int i = 0; i < ActiveWorlds.Count; i++)
            {
                NavigationWorld2D world = ActiveWorlds[i];
                if (world == null)
                {
                    continue;
                }

                if (world._autoCollectActiveSurfaces && !world.IsExplicitSurface(surface))
                {
                    world._resolvedSurfaces.Remove(surface);
                }

                // Deactivate the island without discarding its pooled binding so re-enabling is 0 B GC.
                world.MarkSurfaceActiveStateInWorlds(surface, isActive: false);
            }
        }

        internal static void NotifySurfaceDestroyed(NavigationSurface2D surface)
        {
            if (surface == null)
            {
                return;
            }

            SceneSurfaces.Remove(surface);

            for (int i = 0; i < ActiveWorlds.Count; i++)
            {
                NavigationWorld2D world = ActiveWorlds[i];
                if (world != null)
                {
                    world.UnregisterSurface(surface);
                }
            }
        }

        internal static void NotifySurfaceLocalRebuildRequested(NavigationSurface2D surface)
        {
            if (surface == null)
            {
                return;
            }

            for (int i = 0; i < ActiveWorlds.Count; i++)
            {
                NavigationWorld2D world = ActiveWorlds[i];
                if (world != null)
                {
                    world.MarkSurfaceLocalRebuildInWorlds(surface);
                }
            }
        }

        internal static void NotifyObstacleEnabled(NavigationObstacle2D obstacle)
        {
            if (obstacle == null)
            {
                return;
            }

            if (!SceneObstacles.Contains(obstacle))
            {
                SceneObstacles.Add(obstacle);
            }

            for (int i = 0; i < ActiveWorlds.Count; i++)
            {
                NavigationWorld2D world = ActiveWorlds[i];
                if (world != null && (world._autoCollectActiveObstacles || world.IsExplicitObstacle(obstacle)))
                {
                    world.RegisterObstacle(obstacle);
                }
            }
        }

        internal static void NotifyObstacleDisabled(NavigationObstacle2D obstacle)
        {
            if (obstacle == null)
            {
                return;
            }

            SceneObstacles.Remove(obstacle);

            for (int i = 0; i < ActiveWorlds.Count; i++)
            {
                NavigationWorld2D world = ActiveWorlds[i];
                if (world == null)
                {
                    continue;
                }

                if (world._autoCollectActiveObstacles && !world.IsExplicitObstacle(obstacle))
                {
                    world._resolvedObstacles.Remove(obstacle);
                }

                world.MarkObstacleBlockingDirtyInWorlds(obstacle);
            }
        }

        internal static void NotifyObstacleDestroyed(NavigationObstacle2D obstacle)
        {
            if (obstacle == null)
            {
                return;
            }

            SceneObstacles.Remove(obstacle);

            for (int i = 0; i < ActiveWorlds.Count; i++)
            {
                NavigationWorld2D world = ActiveWorlds[i];
                if (world != null)
                {
                    world.UnregisterObstacle(obstacle);
                }
            }
        }

        internal static void NotifyObstacleBlockingChanged(NavigationObstacle2D obstacle)
        {
            if (obstacle == null)
            {
                return;
            }

            for (int i = 0; i < ActiveWorlds.Count; i++)
            {
                NavigationWorld2D world = ActiveWorlds[i];
                if (world != null)
                {
                    world.MarkObstacleBlockingDirtyInWorlds(obstacle);
                }
            }
        }

        internal static void NotifyObstacleGeometryDirty(NavigationObstacle2D obstacle)
        {
            if (obstacle == null)
            {
                return;
            }

            for (int i = 0; i < ActiveWorlds.Count; i++)
            {
                NavigationWorld2D world = ActiveWorlds[i];
                if (world != null)
                {
                    world.MarkObstacleGeometryDirtyInWorlds(obstacle);
                }
            }
        }

        /// <summary>
        /// Enqueues a pathfinding request into this world's budgeted zero-GC <see cref="PathRequestScheduler"/>
        /// with <c>O(1)</c> in-place coalescence by <paramref name="requesterId"/> (see ADR-008 section 3.2.3).
        /// </summary>
        /// <param name="requesterId">Non-zero owner key used for coalescence (<c>0</c> disables coalescence).</param>
        /// <param name="request">Core pathfinding query request.</param>
        /// <param name="profileHash">Structural 128-bit profile digest.</param>
        /// <param name="destinationBuffer">Caller-owned reusable path result buffer populated on completion.</param>
        /// <param name="receiver">Zero-GC receiver notified when the request finishes (may be <c>null</c>).</param>
        /// <param name="priority">Priority queue tier.</param>
        /// <returns>Generational <see cref="PathRequestTicket"/> identifying the queued request.</returns>
        /// <exception cref="ArgumentNullException">
        /// Thrown when <paramref name="destinationBuffer"/> is <c>null</c>.
        /// </exception>
        public PathRequestTicket EnqueuePathRequest(
            int requesterId,
            in PathRequest request,
            BakeHash128 profileHash,
            NavigationPathResult destinationBuffer,
            IPathRequestReceiver receiver,
            PathRequestPriority priority = PathRequestPriority.Normal)
        {
            if (destinationBuffer == null)
            {
                throw new ArgumentNullException(nameof(destinationBuffer));
            }

            EnsureSchedulerInitialized();
            BakeHash128 effectiveHash = profileHash.IsEmpty
                ? request.Profile.ComputeBakeProfileHash()
                : profileHash;

            // Ensure the profile's DynamicNavigationWorld exists so batch resolution is strictly 0 B GC.
            GetOrCreateDynamicWorldEntry(request.Profile, effectiveHash);
            return _scheduler.Enqueue(
                requesterId,
                in request,
                destinationBuffer,
                receiver,
                priority,
                effectiveHash);
        }

        /// <summary>
        /// Enqueues a pathfinding request for <paramref name="agentType"/> into this world's budgeted
        /// zero-GC <see cref="PathRequestScheduler"/>.
        /// </summary>
        /// <param name="requesterId">Non-zero owner key used for <c>O(1)</c> coalescence.</param>
        /// <param name="start">World-space path start position.</param>
        /// <param name="destination">World-space path destination position.</param>
        /// <param name="agentType">
        /// Target agent type asset, or <c>null</c> to use <see cref="AgentProfile.DefaultGroundWalker"/>.
        /// </param>
        /// <param name="resultBuffer">Caller-owned reusable path buffer populated on completion.</param>
        /// <param name="receiver">Zero-GC receiver notified when the request finishes (may be <c>null</c>).</param>
        /// <param name="priority">Priority queue tier.</param>
        /// <param name="allowPartialPath">Whether to return a partial path when destination is unreachable.</param>
        /// <param name="maxProjectionDistance">Maximum surface snap distance in world units.</param>
        /// <returns>Generational <see cref="PathRequestTicket"/> identifying the queued request.</returns>
        /// <exception cref="ArgumentNullException">
        /// Thrown when <paramref name="resultBuffer"/> is <c>null</c>.
        /// </exception>
        public PathRequestTicket EnqueuePathRequest(
            int requesterId,
            Vector2 start,
            Vector2 destination,
            NavigationAgentType2D agentType,
            NavigationPathBuffer2D resultBuffer,
            IPathRequestReceiver receiver,
            PathRequestPriority priority = PathRequestPriority.Normal,
            bool allowPartialPath = false,
            float maxProjectionDistance = PathRequest.DefaultMaxProjectionDistance)
        {
            if (resultBuffer == null)
            {
                throw new ArgumentNullException(nameof(resultBuffer));
            }

            AgentProfile profile = ResolveProfile(agentType);
            BakeHash128 profileHash = ResolveProfileHash(agentType, profile);
            var request = new PathRequest(start, destination, profile, maxProjectionDistance, allowPartialPath);
            return EnqueuePathRequest(
                requesterId,
                in request,
                profileHash,
                resultBuffer.CoreResult,
                receiver,
                priority);
        }

        /// <summary>
        /// Cancels a pending scheduled path request identified by <paramref name="ticket"/> in <c>O(1)</c>
        /// with strictly 0 B GC.
        /// </summary>
        /// <param name="ticket">Ticket returned by <c>EnqueuePathRequest</c>.</param>
        /// <returns><c>true</c> if the request was pending and cancelled; otherwise <c>false</c>.</returns>
        public bool CancelPathRequest(PathRequestTicket ticket)
        {
            return _scheduler != null && _scheduler.CancelRequest(ticket);
        }

        /// <summary>
        /// Cancels any pending scheduled path request owned by <paramref name="requesterId"/> in <c>O(1)</c>
        /// with strictly 0 B GC.
        /// </summary>
        /// <param name="requesterId">Non-zero requester key passed to <c>EnqueuePathRequest</c>.</param>
        /// <returns><c>true</c> if a pending request was found and cancelled; otherwise <c>false</c>.</returns>
        public bool CancelPathRequestsForRequester(int requesterId)
        {
            return _scheduler != null && _scheduler.CancelRequestsForRequester(requesterId);
        }

        /// <summary>
        /// Immediately processes up to <paramref name="maxRequests"/> pending scheduled path requests within
        /// an optional soft wall-clock budget (strictly 0 B GC after warmup).
        /// </summary>
        /// <param name="maxRequests">
        /// Maximum requests to execute, or <c>&lt;= 0</c> to use <see cref="EffectiveMaxRequestsPerFrame"/>.
        /// </param>
        /// <param name="maxMilliseconds">
        /// Soft time budget in milliseconds, or <c>&lt; 0</c> to use <see cref="EffectiveMaxBudgetMilliseconds"/>.
        /// </param>
        /// <returns>Number of path requests executed in this batch.</returns>
        public int ProcessScheduledRequestsNow(int maxRequests = -1, double maxMilliseconds = -1.0)
        {
            if (_scheduler == null || _scheduler.PendingCount == 0)
            {
                return 0;
            }

            EnsureDynamicStateFlushedForCurrentFrame();
            int effectiveMax = maxRequests > 0 ? maxRequests : EffectiveMaxRequestsPerFrame;
            double effectiveBudget = maxMilliseconds >= 0.0 ? maxMilliseconds : EffectiveMaxBudgetMilliseconds;
            return _scheduler.ProcessNextBatch(this, effectiveMax, effectiveBudget);
        }

        /// <summary>
        /// Captures an immutable zero-GC telemetry snapshot of active agents, islands, dynamic bridges,
        /// obstacles, topology version, estimated graph memory, and scheduler queues (see ADR-008 section 3.2.3).
        /// </summary>
        /// <returns>Immutable <see cref="NavigationWorldTelemetrySnapshot"/>.</returns>
        public NavigationWorldTelemetrySnapshot CaptureTelemetrySnapshot()
        {
            int islands = 0;
            int activeIslands = 0;
            int bridges = 0;
            int topologyVersion = 0;
            long estimatedMemoryBytes = 0L;

            for (int i = 0; i < _dynamicWorlds.Count; i++)
            {
                DynamicNavigationWorld world = _dynamicWorlds[i].World;
                if (world == null)
                {
                    continue;
                }

                if (i == 0)
                {
                    islands = world.IslandCount;
                    topologyVersion = world.WorldTopologyVersion;
                    for (int k = 0; k < islands; k++)
                    {
                        if (world.GetIslandAt(k).IsActive)
                        {
                            activeIslands++;
                        }
                    }
                }

                bridges += world.DynamicBridgeCount;
                estimatedMemoryBytes += world.EstimateMemoryBytes();
            }

            int obstacles = _resolvedObstacles.Count;
            int activeObstacles = 0;
            for (int i = 0; i < obstacles; i++)
            {
                NavigationObstacle2D obstacle = _resolvedObstacles[i];
                if (obstacle != null && obstacle.EffectiveIsBlocking)
                {
                    activeObstacles++;
                }
            }

            return new NavigationWorldTelemetrySnapshot(
                executionMode: EffectiveExecutionMode,
                activeAgents: NavigationAgent2D.ActiveAgents.Count,
                islands: islands,
                activeIslands: activeIslands,
                bridges: bridges,
                obstacles: obstacles,
                activeObstacles: activeObstacles,
                cachedProfileWorlds: _dynamicWorlds.Count,
                worldTopologyVersion: topologyVersion,
                estimatedMemoryBytes: estimatedMemoryBytes,
                scheduler: SchedulerTelemetry);
        }

        /// <inheritdoc />
        bool IPathWorldResolver.TryResolveDynamicWorld(BakeHash128 profileHash, out DynamicNavigationWorld world)
        {
            for (int i = 0; i < _dynamicWorlds.Count; i++)
            {
                DynamicWorldEntry entry = _dynamicWorlds[i];
                if (entry.ProfileHash.Equals(profileHash) && entry.World.IslandCount > 0)
                {
                    world = entry.World;
                    return true;
                }
            }

            world = null;
            return false;
        }

        private void ProcessScheduledPathRequests()
        {
            if (_scheduler == null || _scheduler.PendingCount == 0)
            {
                return;
            }

            EnsureDynamicStateFlushedForCurrentFrame();
            _scheduler.ProcessNextBatch(this, EffectiveMaxRequestsPerFrame, EffectiveMaxBudgetMilliseconds);
        }

        private void EnsureSchedulerInitialized()
        {
            if (_scheduler != null)
            {
                return;
            }

            int initialCapacity = _settings != null
                ? _settings.InitialSchedulerCapacity
                : PathRequestScheduler.DefaultInitialCapacity;
            _scheduler = new PathRequestScheduler(initialCapacity);
        }

        private void WarmupInternal(in AgentProfile profile, BakeHash128 profileHash)
        {
            EnsureSchedulerInitialized();
            EnsureResolvedSurfacesReady();
            EnsureResolvedObstaclesReady();
            DynamicWorldEntry entry = GetOrCreateDynamicWorldEntry(profile, profileHash);
            if (entry == null)
            {
                return;
            }

            FlushDynamicUpdates();
            int totalNodes = entry.World.TotalNodeCount;
            if (totalNodes > 0)
            {
                int warmCapacity = totalNodes + 16;
                _queryContext.EnsureCapacity(warmCapacity);
                _scheduler.Warmup(warmCapacity);
            }
        }

        private bool TryGetWorldTopologyVersionInternal(
            in AgentProfile profile,
            BakeHash128 profileHash,
            out int topologyVersion,
            out int bakeRevision)
        {
            DynamicWorldEntry entry = GetOrCreateDynamicWorldEntry(profile, profileHash);
            if (entry == null || entry.World.IslandCount == 0)
            {
                topologyVersion = 0;
                bakeRevision = 0;
                return false;
            }

            topologyVersion = entry.World.WorldTopologyVersion;
            bakeRevision = ComputeCombinedBakeRevision(entry);
            return true;
        }

        private bool TryGetDynamicWorldInternal(
            in AgentProfile profile,
            BakeHash128 profileHash,
            out DynamicNavigationWorld dynamicWorld)
        {
            DynamicWorldEntry entry = GetOrCreateDynamicWorldEntry(profile, profileHash);
            if (entry == null || entry.World.IslandCount == 0)
            {
                dynamicWorld = null;
                return false;
            }

            dynamicWorld = entry.World;
            return true;
        }

        private bool TryGetPrimaryGraphInternal(
            in AgentProfile profile,
            BakeHash128 profileHash,
            out SurfaceGraph graph)
        {
            DynamicWorldEntry entry = GetOrCreateDynamicWorldEntry(profile, profileHash);
            if (entry == null)
            {
                graph = null;
                return false;
            }

            if (entry.World.TryGetIsland(NavigationIsland.StaticIslandId, out NavigationIsland staticIsland)
                && staticIsland.LocalGraph != null)
            {
                graph = staticIsland.LocalGraph;
                return true;
            }

            for (int i = 0; i < entry.World.IslandCount; i++)
            {
                NavigationIsland island = entry.World.GetIslandAt(i);
                if (island != null && island.LocalGraph != null)
                {
                    graph = island.LocalGraph;
                    return true;
                }
            }

            graph = null;
            return false;
        }

        private bool TrySamplePositionInternal(
            Vector2 worldPosition,
            in AgentProfile profile,
            BakeHash128 profileHash,
            float maxDistance,
            out SurfaceSample2D hit)
        {
            EnsureDynamicStateFlushedForCurrentFrame();
            hit = SurfaceSample2D.Invalid;

            DynamicWorldEntry entry = GetOrCreateDynamicWorldEntry(profile, profileHash);
            if (entry == null || entry.World.IslandCount == 0)
            {
                return false;
            }

            if (!entry.World.TryFindNearestSurfacePoint(
                    worldPosition,
                    maxDistance,
                    profile.AreaMask,
                    out WorldSurfacePoint projection))
            {
                return false;
            }

            TryFindSurfaceForIsland(entry, projection.IslandId, out NavigationSurface2D owningSurface);
            SurfacePoint localPoint = projection.LocalPoint;
            var worldPoint = new SurfacePoint(
                localPoint.SpanId,
                localPoint.SubspanId,
                localPoint.ParametricT,
                projection.WorldPosition,
                projection.WorldNormal,
                localPoint.AreaId,
                localPoint.Distance);

            hit = new SurfaceSample2D(worldPoint, owningSurface, projection.IslandId);
            return true;
        }

        private bool TryCalculatePathInternal(
            Vector2 start,
            Vector2 destination,
            in AgentProfile profile,
            BakeHash128 profileHash,
            NavigationPathBuffer2D resultBuffer,
            bool allowPartialPath,
            float maxProjectionDistance)
        {
            if (resultBuffer == null)
            {
                throw new ArgumentNullException(nameof(resultBuffer));
            }

            resultBuffer.Clear();
            EnsureDynamicStateFlushedForCurrentFrame();

            DynamicWorldEntry entry = GetOrCreateDynamicWorldEntry(profile, profileHash);
            if (entry == null || entry.World.IslandCount == 0)
            {
                return false;
            }

            var request = new PathRequest(
                start,
                destination,
                profile,
                maxProjectionDistance,
                allowPartialPath);

            PathStatus status = _pathfinder.FindPath(
                entry.World,
                request,
                _queryContext,
                resultBuffer.CoreResult);

            NavigationSurface2D primarySurface = ResolveStartSurfaceForResult(entry, resultBuffer.CoreResult);
            resultBuffer.SetSurface(primarySurface);
            return status == PathStatus.Complete || status == PathStatus.Partial;
        }

        private DynamicWorldEntry GetOrCreateDynamicWorldEntry(in AgentProfile profile, BakeHash128 profileHash)
        {
            for (int i = 0; i < _dynamicWorlds.Count; i++)
            {
                DynamicWorldEntry existing = _dynamicWorlds[i];
                if (existing.ProfileHash.Equals(profileHash))
                {
                    return existing;
                }
            }

            EnsureResolvedSurfacesReady();
            EnsureResolvedObstaclesReady();
            if (_resolvedSurfaces.Count == 0)
            {
                return null;
            }

            Vector2 gravity = ResolveWorldGravityDirection();
            var dynamicWorld = new DynamicNavigationWorld(profile, gravity, BridgeConfig);
            var entry = new DynamicWorldEntry(profileHash, profile, dynamicWorld);
            _dynamicWorlds.Add(entry);

            SynchronizeAllSurfacesAndObstaclesIntoEntry(entry);
            dynamicWorld.FlushPendingUpdates();
            return entry;
        }

        private void SynchronizeAllSurfacesAndObstaclesIntoEntry(DynamicWorldEntry entry)
        {
            for (int i = 0; i < _resolvedSurfaces.Count; i++)
            {
                NavigationSurface2D surface = _resolvedSurfaces[i];
                if (surface != null)
                {
                    EnsureSurfaceBoundInEntry(entry, surface);
                }
            }

            for (int i = 0; i < _resolvedObstacles.Count; i++)
            {
                NavigationObstacle2D obstacle = _resolvedObstacles[i];
                if (obstacle != null)
                {
                    EnsureObstacleBoundInEntry(entry, obstacle);
                }
            }
        }

        private void PollDynamicTransformsOnce()
        {
            for (int i = 0; i < _resolvedSurfaces.Count; i++)
            {
                NavigationSurface2D surface = _resolvedSurfaces[i];
                if (surface == null || !surface.IsDynamicIsland)
                {
                    continue;
                }

                Transform tr = surface.transform;
                if (!tr.hasChanged)
                {
                    continue;
                }

                tr.hasChanged = false;
                MarkSurfaceTransformDirtyInWorlds(surface);
            }

            for (int i = 0; i < _resolvedObstacles.Count; i++)
            {
                NavigationObstacle2D obstacle = _resolvedObstacles[i];
                if (obstacle == null)
                {
                    continue;
                }

                Transform tr = obstacle.transform;
                if (!tr.hasChanged)
                {
                    continue;
                }

                tr.hasChanged = false;
                MarkObstacleGeometryDirtyInWorlds(obstacle);
            }
        }

        private bool FlushDynamicWorldEntry(DynamicWorldEntry entry)
        {
            // Ensure any newly enabled surfaces/obstacles are bound into this world.
            for (int i = 0; i < _resolvedSurfaces.Count; i++)
            {
                NavigationSurface2D surface = _resolvedSurfaces[i];
                if (surface != null && !ContainsSurfaceBinding(entry, surface))
                {
                    EnsureSurfaceBoundInEntry(entry, surface);
                }
            }

            for (int i = 0; i < _resolvedObstacles.Count; i++)
            {
                NavigationObstacle2D obstacle = _resolvedObstacles[i];
                if (obstacle != null && !ContainsObstacleBinding(entry, obstacle))
                {
                    EnsureObstacleBoundInEntry(entry, obstacle);
                }
            }

            FlushIslandBindings(entry);
            FlushObstacleBindings(entry);
            return entry.World.FlushPendingUpdates();
        }

        private void FlushIslandBindings(DynamicWorldEntry entry)
        {
            List<IslandBinding> islands = entry.Islands;
            for (int i = islands.Count - 1; i >= 0; i--)
            {
                IslandBinding binding = islands[i];
                NavigationSurface2D surface = binding.Surface;
                if (surface == null || binding.MarkedForRemoval)
                {
                    entry.World.UnregisterIsland(binding.IslandId);
                    islands.RemoveAt(i);
                    continue;
                }

                NavigationBakeAsset2D currentAsset = surface.BakedAsset;
                int currentRevision = currentAsset != null ? currentAsset.Revision : 0;
                bool bakeChanged = !ReferenceEquals(binding.BakedAsset, currentAsset)
                    || binding.BakedRevision != currentRevision;

                if (binding.NeedsLocalRebuild || bakeChanged)
                {
                    SurfaceGraph rebuilt = LoadOrBuildSurfaceGraph(
                        surface,
                        currentAsset,
                        entry.Profile,
                        entry.ProfileHash,
                        forceRuntimeRebuild: binding.NeedsLocalRebuild);
                    binding.NeedsLocalRebuild = false;
                    binding.BakedAsset = currentAsset;
                    binding.BakedRevision = currentRevision;

                    if (rebuilt != null)
                    {
                        entry.World.RebuildIsland(binding.IslandId, rebuilt);
                    }
                }

                bool desiredActive = surface.isActiveAndEnabled && binding.DesiredActive;
                if (binding.LastAppliedActive != desiredActive)
                {
                    entry.World.SetIslandActive(binding.IslandId, desiredActive);
                    binding.LastAppliedActive = desiredActive;
                }

                if (binding.TransformDirty && surface.IsDynamicIsland)
                {
                    binding.TransformDirty = false;
                    IslandTransform2D currentTransform = surface.GetCurrentIslandTransform();
                    float posEps = surface.TransformChangeThreshold;
                    float rotEps = surface.RotationChangeThresholdDegrees * Mathf.Deg2Rad;
                    entry.World.UpdateIslandTransform(binding.IslandId, currentTransform, posEps, rotEps);
                }
            }
        }

        private void FlushObstacleBindings(DynamicWorldEntry entry)
        {
            List<ObstacleBinding> obstacles = entry.Obstacles;
            for (int i = obstacles.Count - 1; i >= 0; i--)
            {
                ObstacleBinding binding = obstacles[i];
                NavigationObstacle2D obstacle = binding.Obstacle;
                if (obstacle == null || binding.MarkedForRemoval)
                {
                    entry.World.UnregisterObstacle(binding.ObstacleId);
                    obstacles.RemoveAt(i);
                    continue;
                }

                if (binding.GeometryDirty)
                {
                    binding.GeometryDirty = false;
                    binding.BlockingDirty = false;
                    ObstacleBlocker2D updated = obstacle.ToCoreBlocker(binding.ObstacleId);
                    entry.World.UpdateObstacle(binding.ObstacleId, updated);
                    binding.LastAppliedBlocking = updated.IsBlocking;
                }
                else
                {
                    binding.BlockingDirty = false;
                    bool effectiveBlocking = obstacle.EffectiveIsBlocking;
                    if (binding.LastAppliedBlocking != effectiveBlocking)
                    {
                        entry.World.SetObstacleBlocking(binding.ObstacleId, effectiveBlocking);
                        binding.LastAppliedBlocking = effectiveBlocking;
                    }
                }
            }
        }

        private void EnsureSurfaceBoundInEntry(DynamicWorldEntry entry, NavigationSurface2D surface)
        {
            for (int i = 0; i < entry.Islands.Count; i++)
            {
                if (ReferenceEquals(entry.Islands[i].Surface, surface))
                {
                    entry.Islands[i].DesiredActive = surface.isActiveAndEnabled;
                    entry.Islands[i].MarkedForRemoval = false;
                    return;
                }
            }

            NavigationBakeAsset2D bakedAsset = surface.BakedAsset;
            int bakedRevision = bakedAsset != null ? bakedAsset.Revision : 0;
            SurfaceGraph graph = LoadOrBuildSurfaceGraph(
                surface,
                bakedAsset,
                entry.Profile,
                entry.ProfileHash,
                forceRuntimeRebuild: false);
            if (graph == null)
            {
                return;
            }

            IslandTransform2D initialTransform = surface.GetCurrentIslandTransform();
            if (surface.IsDynamicIsland)
            {
                surface.transform.hasChanged = false;
            }

            int preferredId = surface.Mobility == SurfaceMobility.Static
                && !entry.World.TryGetIsland(NavigationIsland.StaticIslandId, out _)
                ? NavigationIsland.StaticIslandId
                : NavigationIsland.InvalidId;

            bool isActive = surface.isActiveAndEnabled;
            int islandId = entry.World.RegisterIsland(
                graph,
                surface.Mobility,
                initialTransform,
                surface.GetInstanceID(),
                isActive,
                preferredId);

            entry.Islands.Add(new IslandBinding(surface, islandId, bakedAsset, bakedRevision, isActive));
        }

        private void EnsureObstacleBoundInEntry(DynamicWorldEntry entry, NavigationObstacle2D obstacle)
        {
            for (int i = 0; i < entry.Obstacles.Count; i++)
            {
                if (ReferenceEquals(entry.Obstacles[i].Obstacle, obstacle))
                {
                    entry.Obstacles[i].MarkedForRemoval = false;
                    entry.Obstacles[i].BlockingDirty = true;
                    return;
                }
            }

            obstacle.transform.hasChanged = false;
            ObstacleBlocker2D blocker = obstacle.ToCoreBlocker(ObstacleBlocker2D.InvalidId);
            int obstacleId = entry.World.RegisterObstacle(blocker);
            entry.Obstacles.Add(new ObstacleBinding(obstacle, obstacleId, blocker.IsBlocking));
        }

        private SurfaceGraph LoadOrBuildSurfaceGraph(
            NavigationSurface2D surface,
            NavigationBakeAsset2D bakedAsset,
            in AgentProfile profile,
            BakeHash128 profileHash,
            bool forceRuntimeRebuild)
        {
            if (!forceRuntimeRebuild
                && bakedAsset != null
                && bakedAsset.Validate(verifyContentHash: false) == BakeValidationStatus.Valid)
            {
                if (TryGetOrLoadSharedBakedGraph(bakedAsset, profileHash, out SurfaceGraph bakedGraph))
                {
                    return bakedGraph;
                }

                if (_allowRuntimeGraphFallback)
                {
                    BakedSurfaceData data = bakedAsset.Data;
                    data.CopySpansTo(_fallbackSpanScratch);
                    surface.CollectRawLinks(_fallbackLinkScratch);
                    return _graphBuilder.BuildFromLists(
                        _fallbackSpanScratch,
                        _fallbackLinkScratch,
                        profile,
                        data.Header.GravityDirection);
                }

                return null;
            }

            if (!_allowRuntimeGraphFallback && !forceRuntimeRebuild)
            {
                return null;
            }

            surface.ExtractSpans(_fallbackSpanScratch);
            surface.CollectRawLinks(_fallbackLinkScratch);
            return _graphBuilder.BuildFromLists(
                _fallbackSpanScratch,
                _fallbackLinkScratch,
                profile,
                surface.EffectiveGravityDirection);
        }

        private bool TryGetOrLoadSharedBakedGraph(
            NavigationBakeAsset2D bakedAsset,
            BakeHash128 profileHash,
            out SurfaceGraph graph)
        {
            int revision = bakedAsset.Revision;
            for (int i = _sharedBakedGraphs.Count - 1; i >= 0; i--)
            {
                SharedBakedGraphEntry cached = _sharedBakedGraphs[i];
                if (!ReferenceEquals(cached.Asset, bakedAsset) || !cached.ProfileHash.Equals(profileHash))
                {
                    continue;
                }

                if (cached.Revision == revision && cached.Graph != null)
                {
                    graph = cached.Graph;
                    return true;
                }

                _sharedBakedGraphs.RemoveAt(i);
            }

            if (!TryLoadBakedVariant(bakedAsset.Data, profileHash, out graph))
            {
                return false;
            }

            _sharedBakedGraphs.Add(new SharedBakedGraphEntry(bakedAsset, revision, profileHash, graph));
            return true;
        }

        private static bool TryLoadBakedVariant(
            BakedSurfaceData data,
            BakeHash128 profileHash,
            out SurfaceGraph graph)
        {
            IReadOnlyList<BakedGraphVariantData> variants = data.GraphVariants;
            for (int i = 0; i < variants.Count; i++)
            {
                BakedGraphVariantData variant = variants[i];
                if (variant == null || !variant.ProfileHash.Equals(profileHash))
                {
                    continue;
                }

                DirectedSurfaceSpan[] sharedSpans = CreateRuntimeSpansArray(data);
                graph = variant.ToSurfaceGraph(sharedSpans, data.Header.GravityDirection);
                return true;
            }

            graph = null;
            return false;
        }

        private static DirectedSurfaceSpan[] CreateRuntimeSpansArray(BakedSurfaceData data)
        {
            ReadOnlySpan<SerializedSurfaceSpan> serialized = data.GetSpansSpan();
            if (serialized.Length == 0)
            {
                return Array.Empty<DirectedSurfaceSpan>();
            }

            DirectedSurfaceSpan[] spans = new DirectedSurfaceSpan[serialized.Length];
            for (int i = 0; i < serialized.Length; i++)
            {
                spans[i] = serialized[i].ToSpan();
            }

            return spans;
        }

        private Vector2 ResolveWorldGravityDirection()
        {
            for (int i = 0; i < _resolvedSurfaces.Count; i++)
            {
                NavigationSurface2D surface = _resolvedSurfaces[i];
                if (surface != null && surface.Mobility == SurfaceMobility.Static)
                {
                    return surface.EffectiveGravityDirection;
                }
            }

            for (int i = 0; i < _resolvedSurfaces.Count; i++)
            {
                NavigationSurface2D surface = _resolvedSurfaces[i];
                if (surface != null)
                {
                    return surface.EffectiveGravityDirection;
                }
            }

            Vector2 physicsGravity = Physics2D.gravity;
            return physicsGravity.sqrMagnitude > SurfaceOrientationMath.MinVectorLengthSquared
                ? physicsGravity
                : SurfaceOrientationMath.DefaultGravityDirection;
        }

        private AgentProfile ResolveProfile(NavigationAgentType2D agentType)
        {
            NavigationAreaCatalog2D effectiveCatalog = AreaCatalog;
            if (agentType != null)
            {
                return agentType.ToCoreProfile(effectiveCatalog);
            }

            AreaCostTable catalogCosts = effectiveCatalog != null
                ? effectiveCatalog.ToAreaCostTable()
                : AreaCostTable.Default;

            return ReferenceEquals(catalogCosts, AreaCostTable.Default)
                ? AgentProfile.DefaultGroundWalker
                : AgentProfile.DefaultGroundWalker.WithRuntimeAreaSettings(AgentProfile.AllAreasMask, catalogCosts);
        }

        private static BakeHash128 ResolveProfileHash(NavigationAgentType2D agentType, in AgentProfile profile)
        {
            return agentType != null ? agentType.BakeProfileHash : profile.ComputeBakeProfileHash();
        }

        private void EnsureResolvedSurfacesReady()
        {
            if (_resolvedSurfaces.Count > 0 || (!Application.isPlaying && _surfacesDiscoveredInEditMode))
            {
                return;
            }

            RebuildResolvedSurfaceList();
        }

        private void EnsureResolvedObstaclesReady()
        {
            if (_resolvedObstacles.Count > 0 || (!Application.isPlaying && _obstaclesDiscoveredInEditMode))
            {
                return;
            }

            RebuildResolvedObstacleList();
        }

        private void RebuildResolvedSurfaceList()
        {
            _resolvedSurfaces.Clear();

            if (_surfaces != null)
            {
                for (int i = 0; i < _surfaces.Length; i++)
                {
                    NavigationSurface2D surface = _surfaces[i];
                    if (surface != null && !_resolvedSurfaces.Contains(surface))
                    {
                        _resolvedSurfaces.Add(surface);
                    }
                }
            }

            if (_autoCollectActiveSurfaces)
            {
                for (int i = 0; i < SceneSurfaces.Count; i++)
                {
                    NavigationSurface2D surface = SceneSurfaces[i];
                    if (surface != null && !_resolvedSurfaces.Contains(surface))
                    {
                        _resolvedSurfaces.Add(surface);
                    }
                }

                // In EditMode, MonoBehaviour.OnEnable does not run on scene components; discover once.
                if (!Application.isPlaying && SceneSurfaces.Count == 0)
                {
                    _surfacesDiscoveredInEditMode = true;
                    NavigationSurface2D[] found = FindObjectsByType<NavigationSurface2D>(FindObjectsSortMode.None);
                    for (int i = 0; i < found.Length; i++)
                    {
                        NavigationSurface2D surface = found[i];
                        if (surface != null
                            && surface.isActiveAndEnabled
                            && !_resolvedSurfaces.Contains(surface))
                        {
                            _resolvedSurfaces.Add(surface);
                        }
                    }
                }
            }
        }

        private void RebuildResolvedObstacleList()
        {
            _resolvedObstacles.Clear();

            if (_obstacles != null)
            {
                for (int i = 0; i < _obstacles.Length; i++)
                {
                    NavigationObstacle2D obstacle = _obstacles[i];
                    if (obstacle != null && !_resolvedObstacles.Contains(obstacle))
                    {
                        _resolvedObstacles.Add(obstacle);
                    }
                }
            }

            if (_autoCollectActiveObstacles)
            {
                for (int i = 0; i < SceneObstacles.Count; i++)
                {
                    NavigationObstacle2D obstacle = SceneObstacles[i];
                    if (obstacle != null && !_resolvedObstacles.Contains(obstacle))
                    {
                        _resolvedObstacles.Add(obstacle);
                    }
                }

                if (!Application.isPlaying && SceneObstacles.Count == 0)
                {
                    _obstaclesDiscoveredInEditMode = true;
                    NavigationObstacle2D[] found = FindObjectsByType<NavigationObstacle2D>(FindObjectsSortMode.None);
                    for (int i = 0; i < found.Length; i++)
                    {
                        NavigationObstacle2D obstacle = found[i];
                        if (obstacle != null
                            && obstacle.isActiveAndEnabled
                            && !_resolvedObstacles.Contains(obstacle))
                        {
                            _resolvedObstacles.Add(obstacle);
                        }
                    }
                }
            }
        }

        private void MarkSurfaceActiveStateInWorlds(NavigationSurface2D surface, bool isActive)
        {
            for (int w = 0; w < _dynamicWorlds.Count; w++)
            {
                List<IslandBinding> islands = _dynamicWorlds[w].Islands;
                for (int i = 0; i < islands.Count; i++)
                {
                    if (ReferenceEquals(islands[i].Surface, surface))
                    {
                        islands[i].DesiredActive = isActive;
                        break;
                    }
                }
            }
        }

        private void MarkSurfaceForRemovalInWorlds(NavigationSurface2D surface)
        {
            for (int w = 0; w < _dynamicWorlds.Count; w++)
            {
                List<IslandBinding> islands = _dynamicWorlds[w].Islands;
                for (int i = 0; i < islands.Count; i++)
                {
                    if (ReferenceEquals(islands[i].Surface, surface))
                    {
                        islands[i].MarkedForRemoval = true;
                        break;
                    }
                }
            }
        }

        private void MarkSurfaceTransformDirtyInWorlds(NavigationSurface2D surface)
        {
            for (int w = 0; w < _dynamicWorlds.Count; w++)
            {
                List<IslandBinding> islands = _dynamicWorlds[w].Islands;
                for (int i = 0; i < islands.Count; i++)
                {
                    if (ReferenceEquals(islands[i].Surface, surface))
                    {
                        islands[i].TransformDirty = true;
                        break;
                    }
                }
            }
        }

        private void MarkSurfaceLocalRebuildInWorlds(NavigationSurface2D surface)
        {
            for (int w = 0; w < _dynamicWorlds.Count; w++)
            {
                List<IslandBinding> islands = _dynamicWorlds[w].Islands;
                for (int i = 0; i < islands.Count; i++)
                {
                    if (ReferenceEquals(islands[i].Surface, surface))
                    {
                        islands[i].NeedsLocalRebuild = true;
                        break;
                    }
                }
            }
        }

        private void MarkObstacleBlockingDirtyInWorlds(NavigationObstacle2D obstacle)
        {
            for (int w = 0; w < _dynamicWorlds.Count; w++)
            {
                List<ObstacleBinding> obstacles = _dynamicWorlds[w].Obstacles;
                for (int i = 0; i < obstacles.Count; i++)
                {
                    if (ReferenceEquals(obstacles[i].Obstacle, obstacle))
                    {
                        obstacles[i].BlockingDirty = true;
                        break;
                    }
                }
            }
        }

        private void MarkObstacleGeometryDirtyInWorlds(NavigationObstacle2D obstacle)
        {
            for (int w = 0; w < _dynamicWorlds.Count; w++)
            {
                List<ObstacleBinding> obstacles = _dynamicWorlds[w].Obstacles;
                for (int i = 0; i < obstacles.Count; i++)
                {
                    if (ReferenceEquals(obstacles[i].Obstacle, obstacle))
                    {
                        obstacles[i].GeometryDirty = true;
                        break;
                    }
                }
            }
        }

        private void MarkObstacleForRemovalInWorlds(NavigationObstacle2D obstacle)
        {
            for (int w = 0; w < _dynamicWorlds.Count; w++)
            {
                List<ObstacleBinding> obstacles = _dynamicWorlds[w].Obstacles;
                for (int i = 0; i < obstacles.Count; i++)
                {
                    if (ReferenceEquals(obstacles[i].Obstacle, obstacle))
                    {
                        obstacles[i].MarkedForRemoval = true;
                        break;
                    }
                }
            }
        }

        private static bool ContainsSurfaceBinding(DynamicWorldEntry entry, NavigationSurface2D surface)
        {
            List<IslandBinding> islands = entry.Islands;
            for (int i = 0; i < islands.Count; i++)
            {
                if (ReferenceEquals(islands[i].Surface, surface))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool ContainsObstacleBinding(DynamicWorldEntry entry, NavigationObstacle2D obstacle)
        {
            List<ObstacleBinding> obstacles = entry.Obstacles;
            for (int i = 0; i < obstacles.Count; i++)
            {
                if (ReferenceEquals(obstacles[i].Obstacle, obstacle))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool TryFindSurfaceForIsland(
            DynamicWorldEntry entry,
            int islandId,
            out NavigationSurface2D surface)
        {
            List<IslandBinding> islands = entry.Islands;
            for (int i = 0; i < islands.Count; i++)
            {
                if (islands[i].IslandId == islandId)
                {
                    surface = islands[i].Surface;
                    return surface != null;
                }
            }

            surface = null;
            return false;
        }

        private static NavigationSurface2D ResolveStartSurfaceForResult(
            DynamicWorldEntry entry,
            NavigationPathResult result)
        {
            if (result != null && result.WaypointCount > 0)
            {
                int startIslandId = result.Waypoints[0].IslandId;
                if (TryFindSurfaceForIsland(entry, startIslandId, out NavigationSurface2D startSurface))
                {
                    return startSurface;
                }
            }

            return entry.Islands.Count > 0 ? entry.Islands[0].Surface : null;
        }

        private static int ComputeCombinedBakeRevision(DynamicWorldEntry entry)
        {
            int combined = 0;
            List<IslandBinding> islands = entry.Islands;
            for (int i = 0; i < islands.Count; i++)
            {
                NavigationSurface2D surface = islands[i].Surface;
                if (surface != null && surface.BakedAsset != null)
                {
                    combined = unchecked((combined * 31) + surface.BakedAsset.Revision);
                }
            }

            return combined;
        }

        private bool IsExplicitSurface(NavigationSurface2D surface)
        {
            if (_surfaces == null)
            {
                return false;
            }

            for (int i = 0; i < _surfaces.Length; i++)
            {
                if (ReferenceEquals(_surfaces[i], surface))
                {
                    return true;
                }
            }

            return false;
        }

        private bool IsExplicitObstacle(NavigationObstacle2D obstacle)
        {
            if (_obstacles == null)
            {
                return false;
            }

            for (int i = 0; i < _obstacles.Length; i++)
            {
                if (ReferenceEquals(_obstacles[i], obstacle))
                {
                    return true;
                }
            }

            return false;
        }

        private void ClearInstanceState()
        {
            _scheduler?.ClearPending();
            _dynamicWorlds.Clear();
            _sharedBakedGraphs.Clear();
            _resolvedSurfaces.Clear();
            _resolvedObstacles.Clear();
            _fallbackSpanScratch.Clear();
            _fallbackLinkScratch.Clear();
            _hasFlushedAtLeastOnce = false;
            _lastFlushedFrame = -1;
            _surfacesDiscoveredInEditMode = false;
            _obstaclesDiscoveredInEditMode = false;
        }

        private sealed class DynamicWorldEntry
        {
            public BakeHash128 ProfileHash { get; }
            public AgentProfile Profile { get; }
            public DynamicNavigationWorld World { get; }
            public List<IslandBinding> Islands { get; } = new List<IslandBinding>(8);
            public List<ObstacleBinding> Obstacles { get; } = new List<ObstacleBinding>(16);

            public DynamicWorldEntry(
                BakeHash128 profileHash,
                in AgentProfile profile,
                DynamicNavigationWorld world)
            {
                ProfileHash = profileHash;
                Profile = profile;
                World = world;
            }
        }

        private sealed class IslandBinding
        {
            public NavigationSurface2D Surface { get; }
            public int IslandId { get; }
            public NavigationBakeAsset2D BakedAsset { get; set; }
            public int BakedRevision { get; set; }
            public bool DesiredActive { get; set; }
            public bool LastAppliedActive { get; set; }
            public bool TransformDirty { get; set; }
            public bool NeedsLocalRebuild { get; set; }
            public bool MarkedForRemoval { get; set; }

            public IslandBinding(
                NavigationSurface2D surface,
                int islandId,
                NavigationBakeAsset2D bakedAsset,
                int bakedRevision,
                bool isActive)
            {
                Surface = surface;
                IslandId = islandId;
                BakedAsset = bakedAsset;
                BakedRevision = bakedRevision;
                DesiredActive = isActive;
                LastAppliedActive = isActive;
            }
        }

        private sealed class ObstacleBinding
        {
            public NavigationObstacle2D Obstacle { get; }
            public int ObstacleId { get; }
            public bool LastAppliedBlocking { get; set; }
            public bool BlockingDirty { get; set; }
            public bool GeometryDirty { get; set; }
            public bool MarkedForRemoval { get; set; }

            public ObstacleBinding(NavigationObstacle2D obstacle, int obstacleId, bool isBlocking)
            {
                Obstacle = obstacle;
                ObstacleId = obstacleId;
                LastAppliedBlocking = isBlocking;
            }
        }

        private readonly struct SharedBakedGraphEntry
        {
            public NavigationBakeAsset2D Asset { get; }
            public int Revision { get; }
            public BakeHash128 ProfileHash { get; }
            public SurfaceGraph Graph { get; }

            public SharedBakedGraphEntry(
                NavigationBakeAsset2D asset,
                int revision,
                BakeHash128 profileHash,
                SurfaceGraph graph)
            {
                Asset = asset;
                Revision = revision;
                ProfileHash = profileHash;
                Graph = graph;
            }
        }
    }
}
