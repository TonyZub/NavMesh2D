// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Scene runtime facade managing surface graphs, pooled A* contexts, and zero-GC path queries.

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
    /// Scene runtime service linking active <see cref="NavigationSurface2D"/> components, an optional
    /// <see cref="NavigationAreaCatalog2D"/>, cached per-profile <see cref="SurfaceGraph"/> instances,
    /// and a reusable <see cref="PathQueryContext"/> for zero-GC spatial sampling and A* pathfinding
    /// (see ADR-005 section 3.5).
    /// </summary>
    /// <remarks>
    /// Intentionally defines no per-frame <c>Update</c> loop and resets static registries on
    /// <see cref="RuntimeInitializeLoadType.SubsystemRegistration"/> for safe execution when
    /// Unity Enter Play Mode Options disable domain reload.
    /// </remarks>
    [DisallowMultipleComponent]
    [AddComponentMenu("Platform Navigation 2D/Navigation World 2D")]
    public sealed class NavigationWorld2D : MonoBehaviour
    {
        private static readonly List<NavigationWorld2D> ActiveWorlds = new List<NavigationWorld2D>();
        private static readonly List<NavigationSurface2D> SceneSurfaces = new List<NavigationSurface2D>();

        [Header("World Sources")]
        [Tooltip("Optional explicit list of NavigationSurface2D components managed by this world.")]
        [SerializeField] private NavigationSurface2D[] _surfaces = Array.Empty<NavigationSurface2D>();

        [Tooltip("Optional shared catalog defining navigation area names and base traversal cost multipliers.")]
        [SerializeField] private NavigationAreaCatalog2D _areaCatalog;

        [Tooltip("Automatically include enabled NavigationSurface2D components from loaded scenes.")]
        [SerializeField] private bool _autoCollectActiveSurfaces = true;

        [Tooltip("Build and cache a runtime SurfaceGraph on demand if a baked variant is missing.")]
        [SerializeField] private bool _allowRuntimeGraphFallback = true;

        private readonly SurfacePathfinder _pathfinder = new SurfacePathfinder();
        private readonly SurfaceGraphBuilder _graphBuilder = new SurfaceGraphBuilder();
        private readonly PathQueryContext _queryContext = new PathQueryContext();
        private readonly List<NavigationSurface2D> _resolvedSurfaces = new List<NavigationSurface2D>();
        private readonly List<SurfaceGraphCacheEntry> _graphCache = new List<SurfaceGraphCacheEntry>();
        private readonly List<DirectedSurfaceSpan> _fallbackSpanScratch = new List<DirectedSurfaceSpan>();
        private readonly List<RawOffMeshLink2D> _fallbackLinkScratch = new List<RawOffMeshLink2D>();

        /// <summary>
        /// First currently active <see cref="NavigationWorld2D"/> in loaded scenes, or <c>null</c>.
        /// </summary>
        public static NavigationWorld2D Active => ActiveWorlds.Count > 0 ? ActiveWorlds[0] : null;

        /// <summary>
        /// Optional area catalog supplying default area names and traversal cost multipliers.
        /// </summary>
        public NavigationAreaCatalog2D AreaCatalog
        {
            get => _areaCatalog;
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
        /// When <c>true</c>, missing baked graph variants are constructed on demand and cached.
        /// </summary>
        public bool AllowRuntimeGraphFallback
        {
            get => _allowRuntimeGraphFallback;
            set => _allowRuntimeGraphFallback = value;
        }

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

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticRegistries()
        {
            ActiveWorlds.Clear();
            SceneSurfaces.Clear();
        }

        private void OnEnable()
        {
            if (!ActiveWorlds.Contains(this))
            {
                ActiveWorlds.Add(this);
            }

            RebuildResolvedSurfaceList();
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
        }

        /// <summary>
        /// Unregisters a <see cref="NavigationSurface2D"/> and drops its cached graphs from this world.
        /// </summary>
        /// <param name="surface">Surface component to remove.</param>
        public void UnregisterSurface(NavigationSurface2D surface)
        {
            if (surface == null)
            {
                return;
            }

            _resolvedSurfaces.Remove(surface);
            RemoveCachedGraphsForSurface(surface);
        }

        /// <summary>
        /// Clears all cached <see cref="SurfaceGraph"/> entries so the next query reloads or rebuilds them.
        /// </summary>
        public void InvalidateCache()
        {
            _graphCache.Clear();
        }

        /// <summary>
        /// Toggles an off-mesh link's runtime enabled state across all cached <see cref="SurfaceGraph"/>
        /// variants matching <paramref name="linkSourceId"/> in <c>O(1)</c> per graph with 0 B GC
        /// (see ADR-006 section 3.3.5).
        /// </summary>
        /// <param name="linkSourceId">Originating <see cref="NavigationLink2D"/> instance ID.</param>
        /// <param name="enabled">Desired runtime enabled state.</param>
        /// <returns><c>true</c> if at least one cached graph updated its link state; otherwise <c>false</c>.</returns>
        public bool SetLinkEnabledBySourceId(int linkSourceId, bool enabled)
        {
            bool changedAny = false;
            for (int i = 0; i < _graphCache.Count; i++)
            {
                SurfaceGraph graph = _graphCache[i].Graph;
                if (graph != null
                    && graph.TryFindLinkBySourceId(linkSourceId, out int linkId)
                    && graph.SetLinkEnabled(linkId, enabled))
                {
                    changedAny = true;
                }
            }

            return changedAny;
        }

        /// <summary>
        /// Toggles an off-mesh link's runtime enabled state across all cached <see cref="SurfaceGraph"/>
        /// variants, matching first by <paramref name="linkSourceId"/> and falling back to anchor proximity
        /// so toggles remain valid across Unity restarts and player builds (0 B GC).
        /// </summary>
        /// <param name="linkSourceId">Originating <see cref="NavigationLink2D"/> instance ID.</param>
        /// <param name="worldStart">World-space start anchor position.</param>
        /// <param name="worldEnd">World-space end anchor position.</param>
        /// <param name="kind">Semantic traversal kind of the link.</param>
        /// <param name="maxSnapDistance">Maximum anchor tolerance in world units for fallback matching.</param>
        /// <param name="enabled">Desired runtime enabled state.</param>
        /// <returns><c>true</c> if at least one cached graph updated its link state; otherwise <c>false</c>.</returns>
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

            for (int i = 0; i < _graphCache.Count; i++)
            {
                SurfaceGraph graph = _graphCache[i].Graph;
                if (graph == null)
                {
                    continue;
                }

                int linkCount = graph.LinkCount;
                for (int linkId = 0; linkId < linkCount; linkId++)
                {
                    OffMeshLink2D link = graph.GetLink(linkId);
                    if (link.Kind != kind)
                    {
                        continue;
                    }

                    if ((link.StartSurface.Position - worldStart).sqrMagnitude <= maxDistSq
                        && (link.EndSurface.Position - worldEnd).sqrMagnitude <= maxDistSq
                        && graph.SetLinkEnabled(linkId, enabled))
                    {
                        changedAny = true;
                        break;
                    }
                }
            }

            return changedAny;
        }

        /// <summary>
        /// Returns the current graph topology version and bake asset revision for <paramref name="agentType"/>
        /// in <c>O(1)</c> with 0 B GC so agents can detect stale paths (see ADR-006 section 3.3.5).
        /// </summary>
        /// <param name="agentType">
        /// Target agent type asset, or <c>null</c> to use <see cref="AgentProfile.DefaultGroundWalker"/>.
        /// </param>
        /// <param name="topologyVersion">Current <see cref="SurfaceGraph.TopologyVersion"/>.</param>
        /// <param name="bakeRevision">
        /// Current <see cref="NavigationBakeAsset2D.Revision"/> (or <c>0</c> if unbaked).
        /// </param>
        /// <returns><c>true</c> if a matching graph is resolved; otherwise <c>false</c>.</returns>
        public bool TryGetGraphTopologyVersion(
            NavigationAgentType2D agentType,
            out int topologyVersion,
            out int bakeRevision)
        {
            AgentProfile profile = ResolveProfile(agentType);
            BakeHash128 profileHash = ResolveProfileHash(agentType, profile);
            EnsureResolvedSurfacesReady();

            for (int i = 0; i < _resolvedSurfaces.Count; i++)
            {
                NavigationSurface2D surface = _resolvedSurfaces[i];
                if (surface == null)
                {
                    continue;
                }

                if (TryResolveSurfaceGraph(surface, profile, profileHash, out SurfaceGraph graph))
                {
                    topologyVersion = graph.TopologyVersion;
                    bakeRevision = surface.BakedAsset != null ? surface.BakedAsset.Revision : 0;
                    return true;
                }
            }

            topologyVersion = 0;
            bakeRevision = 0;
            return false;
        }

        /// <summary>
        /// Pre-loads or builds cached graphs for all active surfaces and warms the internal
        /// <see cref="PathQueryContext"/> capacity to guarantee 0 B GC on subsequent queries.
        /// </summary>
        /// <param name="agentType">
        /// Optional agent type to warm; when <c>null</c>, warms <see cref="AgentProfile.DefaultGroundWalker"/>.
        /// </param>
        public void Warmup(NavigationAgentType2D agentType = null)
        {
            AgentProfile profile = ResolveProfile(agentType);
            Warmup(profile);
        }

        /// <summary>
        /// Pre-loads or builds cached graphs for all active surfaces for <paramref name="profile"/>
        /// and warms the internal <see cref="PathQueryContext"/> capacity.
        /// </summary>
        /// <param name="profile">Core agent profile to warm.</param>
        public void Warmup(in AgentProfile profile)
        {
            EnsureResolvedSurfacesReady();
            BakeHash128 profileHash = profile.ComputeBakeProfileHash();
            int maxNodes = 0;

            for (int i = 0; i < _resolvedSurfaces.Count; i++)
            {
                NavigationSurface2D surface = _resolvedSurfaces[i];
                if (surface == null)
                {
                    continue;
                }

                if (TryResolveSurfaceGraph(surface, profile, profileHash, out SurfaceGraph graph)
                    && graph.NodeCount > maxNodes)
                {
                    maxNodes = graph.NodeCount;
                }
            }

            if (maxNodes > 0)
            {
                _queryContext.EnsureCapacity(maxNodes);
            }
        }

        /// <summary>
        /// Retrieves the cached or baked <see cref="SurfaceGraph"/> matching <paramref name="agentType"/>
        /// from the first registered active surface.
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
            return TryGetGraphInternal(profile, profileHash, out graph);
        }

        /// <summary>
        /// Retrieves the cached or baked <see cref="SurfaceGraph"/> matching <paramref name="profile"/>
        /// from the first registered active surface.
        /// </summary>
        /// <param name="profile">Target core agent profile.</param>
        /// <param name="graph">Resolved <see cref="SurfaceGraph"/> when found; otherwise <c>null</c>.</param>
        /// <returns><c>true</c> if a graph is available; otherwise <c>false</c>.</returns>
        public bool TryGetGraph(in AgentProfile profile, out SurfaceGraph graph)
        {
            BakeHash128 profileHash = profile.ComputeBakeProfileHash();
            return TryGetGraphInternal(profile, profileHash, out graph);
        }

        /// <summary>
        /// Projects <paramref name="worldPosition"/> onto the nearest walkable surface permitted by
        /// <paramref name="agentType"/> within <paramref name="maxDistance"/> (strictly 0 B GC after warmup).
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
        /// Projects <paramref name="worldPosition"/> onto the nearest walkable surface permitted by
        /// <paramref name="profile"/> within <paramref name="maxDistance"/> (strictly 0 B GC after warmup).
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
        /// Calculates an optimal 2D surface path from <paramref name="start"/> to <paramref name="destination"/>
        /// for <paramref name="agentType"/> into a reusable <paramref name="resultBuffer"/>
        /// (strictly 0 B GC after warmup).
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
        /// Calculates an optimal 2D surface path from <paramref name="start"/> to <paramref name="destination"/>
        /// for <paramref name="profile"/> into a reusable <paramref name="resultBuffer"/>
        /// (strictly 0 B GC after warmup).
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
                if (world != null && world._autoCollectActiveSurfaces)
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
                if (world != null && world._autoCollectActiveSurfaces && !world.IsExplicitSurface(surface))
                {
                    world.UnregisterSurface(surface);
                }
            }
        }

        private bool TryGetGraphInternal(
            in AgentProfile profile,
            BakeHash128 profileHash,
            out SurfaceGraph graph)
        {
            EnsureResolvedSurfacesReady();

            for (int i = 0; i < _resolvedSurfaces.Count; i++)
            {
                NavigationSurface2D surface = _resolvedSurfaces[i];
                if (surface == null)
                {
                    continue;
                }

                if (TryResolveSurfaceGraph(surface, profile, profileHash, out graph))
                {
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
            EnsureResolvedSurfacesReady();
            hit = SurfaceSample2D.Invalid;
            float bestDistance = maxDistance;
            bool found = false;

            for (int i = 0; i < _resolvedSurfaces.Count; i++)
            {
                NavigationSurface2D surface = _resolvedSurfaces[i];
                if (surface == null)
                {
                    continue;
                }

                if (!TryResolveSurfaceGraph(surface, profile, profileHash, out SurfaceGraph graph))
                {
                    continue;
                }

                if (!graph.TryFindNearestSurfacePoint(
                    worldPosition,
                    bestDistance,
                    profile.AreaMask,
                    out SurfacePoint candidate))
                {
                    continue;
                }

                if (!found || candidate.Distance < bestDistance)
                {
                    bestDistance = candidate.Distance;
                    hit = new SurfaceSample2D(candidate, surface);
                    found = true;
                }
            }

            return found;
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
            EnsureResolvedSurfacesReady();

            if (!TrySelectTargetSurfaceAndGraph(
                start,
                profile,
                profileHash,
                maxProjectionDistance,
                out NavigationSurface2D targetSurface,
                out SurfaceGraph targetGraph))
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
                targetGraph,
                request,
                _queryContext,
                resultBuffer.CoreResult);

            resultBuffer.SetSurface(targetSurface);
            return status == PathStatus.Complete || status == PathStatus.Partial;
        }

        private bool TrySelectTargetSurfaceAndGraph(
            Vector2 start,
            in AgentProfile profile,
            BakeHash128 profileHash,
            float maxProjectionDistance,
            out NavigationSurface2D selectedSurface,
            out SurfaceGraph selectedGraph)
        {
            selectedSurface = null;
            selectedGraph = null;

            int surfaceCount = _resolvedSurfaces.Count;
            if (surfaceCount == 0)
            {
                return false;
            }

            // Fast path for the common single-surface scene without redundant spatial projection.
            if (surfaceCount == 1)
            {
                NavigationSurface2D single = _resolvedSurfaces[0];
                if (single != null && TryResolveSurfaceGraph(single, profile, profileHash, out SurfaceGraph graph))
                {
                    selectedSurface = single;
                    selectedGraph = graph;
                    return true;
                }

                return false;
            }

            float bestDistance = maxProjectionDistance;
            NavigationSurface2D fallbackSurface = null;
            SurfaceGraph fallbackGraph = null;

            for (int i = 0; i < surfaceCount; i++)
            {
                NavigationSurface2D surface = _resolvedSurfaces[i];
                if (surface == null)
                {
                    continue;
                }

                if (!TryResolveSurfaceGraph(surface, profile, profileHash, out SurfaceGraph graph))
                {
                    continue;
                }

                if (fallbackSurface == null)
                {
                    fallbackSurface = surface;
                    fallbackGraph = graph;
                }

                if (graph.TryFindNearestSurfacePoint(start, bestDistance, profile.AreaMask, out SurfacePoint hit)
                    && (selectedSurface == null || hit.Distance < bestDistance))
                {
                    bestDistance = hit.Distance;
                    selectedSurface = surface;
                    selectedGraph = graph;
                }
            }

            if (selectedSurface != null)
            {
                return true;
            }

            selectedSurface = fallbackSurface;
            selectedGraph = fallbackGraph;
            return selectedSurface != null;
        }

        private bool TryResolveSurfaceGraph(
            NavigationSurface2D surface,
            in AgentProfile profile,
            BakeHash128 profileHash,
            out SurfaceGraph graph)
        {
            NavigationBakeAsset2D bakedAsset = surface.BakedAsset;
            int bakedRevision = bakedAsset != null ? bakedAsset.Revision : 0;

            for (int i = 0; i < _graphCache.Count; i++)
            {
                SurfaceGraphCacheEntry entry = _graphCache[i];
                if (!ReferenceEquals(entry.Surface, surface) || !entry.ProfileHash.Equals(profileHash))
                {
                    continue;
                }

                if (ReferenceEquals(entry.BakedAsset, bakedAsset) && entry.BakedRevision == bakedRevision)
                {
                    graph = entry.Graph;
                    return graph != null;
                }

                _graphCache.RemoveAt(i);
                break;
            }

            graph = LoadOrBuildSurfaceGraph(surface, bakedAsset, profile, profileHash);
            if (graph == null)
            {
                return false;
            }

            _graphCache.Add(new SurfaceGraphCacheEntry(surface, bakedAsset, bakedRevision, profileHash, graph));
            return true;
        }

        private SurfaceGraph LoadOrBuildSurfaceGraph(
            NavigationSurface2D surface,
            NavigationBakeAsset2D bakedAsset,
            in AgentProfile profile,
            BakeHash128 profileHash)
        {
            if (bakedAsset != null && bakedAsset.Validate(verifyContentHash: false) == BakeValidationStatus.Valid)
            {
                BakedSurfaceData data = bakedAsset.Data;
                if (TryLoadBakedVariant(data, profileHash, out SurfaceGraph bakedGraph))
                {
                    return bakedGraph;
                }

                if (_allowRuntimeGraphFallback)
                {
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

            if (!_allowRuntimeGraphFallback)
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

        private AgentProfile ResolveProfile(NavigationAgentType2D agentType)
        {
            if (agentType != null)
            {
                return agentType.ToCoreProfile(_areaCatalog);
            }

            AreaCostTable catalogCosts = _areaCatalog != null
                ? _areaCatalog.ToAreaCostTable()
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
            if (_resolvedSurfaces.Count > 0)
            {
                return;
            }

            RebuildResolvedSurfaceList();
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

                // In EditMode, MonoBehaviour.OnEnable does not run on NavigationSurface2D, so
                // SceneSurfaces is empty; discover active scene surfaces once outside PlayMode.
                if (!Application.isPlaying && SceneSurfaces.Count == 0)
                {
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

        private void RemoveCachedGraphsForSurface(NavigationSurface2D surface)
        {
            for (int i = _graphCache.Count - 1; i >= 0; i--)
            {
                if (ReferenceEquals(_graphCache[i].Surface, surface))
                {
                    _graphCache.RemoveAt(i);
                }
            }
        }

        private void ClearInstanceState()
        {
            _graphCache.Clear();
            _resolvedSurfaces.Clear();
            _fallbackSpanScratch.Clear();
            _fallbackLinkScratch.Clear();
        }

        private readonly struct SurfaceGraphCacheEntry
        {
            public NavigationSurface2D Surface { get; }
            public NavigationBakeAsset2D BakedAsset { get; }
            public int BakedRevision { get; }
            public BakeHash128 ProfileHash { get; }
            public SurfaceGraph Graph { get; }

            public SurfaceGraphCacheEntry(
                NavigationSurface2D surface,
                NavigationBakeAsset2D bakedAsset,
                int bakedRevision,
                BakeHash128 profileHash,
                SurfaceGraph graph)
            {
                Surface = surface;
                BakedAsset = bakedAsset;
                BakedRevision = bakedRevision;
                ProfileHash = profileHash;
                Graph = graph;
            }
        }
    }
}
