// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Pure-C# composite dynamic navigation world managing islands, bridges, obstacles, and batched updates.

using System;
using System.Collections.Generic;
using UnityEngine;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Core.Profiles;

namespace PlatformNavigation2D.Core.Graph
{
    /// <summary>
    /// Composite pure-C# runtime world for a single <see cref="AgentProfile"/>, combining static and
    /// rigid dynamic <see cref="NavigationIsland"/> instances, automatic inter-island <see cref="DynamicBridgeEdge"/>
    /// transitions, <see cref="ObstacleBlocker2D"/> topology blockers, batched updates, and a fixed-size
    /// <see cref="WorldChangeSet"/> for zero-GC selective path invalidation (see ADR-007 section 3.4.1).
    /// </summary>
    public sealed class DynamicNavigationWorld : IIslandTransformProvider
    {
        private const float DistanceTieBreakEpsilon = 1e-5f;

        private readonly List<IslandEntry> _islands = new List<IslandEntry>(8);
        private readonly List<ObstacleEntry> _obstacles = new List<ObstacleEntry>(16);
        private readonly List<int> _dirtyBridgeIslandIds = new List<int>(8);
        private readonly DynamicBridgeBuilder _bridgeBuilder = new DynamicBridgeBuilder();
        private readonly WorldChangeSet _changes;

        private int _nextDynamicIslandId = 1;
        private int _nextObstacleId = 1;
        private int _baseNodeCount;
        private int _worldTopologyVersion = 1;
        private bool _hasPendingUpdates;
        private bool _needsFullBridgeRebuild;
        private bool _needsGlobalNodeReindex;

        /// <summary>
        /// Structural and default runtime <see cref="AgentProfile"/> associated with this world.
        /// </summary>
        public AgentProfile Profile { get; }

        /// <summary>
        /// Normalized world-space gravity direction used for island rotation slope checks and bridge classification.
        /// </summary>
        public Vector2 GravityDirection { get; }

        /// <summary>
        /// Geometric configuration governing automatic inter-island dynamic bridges.
        /// </summary>
        public DynamicBridgeConfig BridgeConfig { get; }

        /// <summary>
        /// Fixed-size ring buffer of recent topology changes for zero-GC selective path invalidation.
        /// </summary>
        public WorldChangeSet Changes => _changes;

        /// <summary>
        /// Maximum number of version increments retained in <see cref="Changes"/> before conservative replan.
        /// </summary>
        public int ChangeHistoryCapacity => _changes.VersionHistoryCapacity;

        /// <summary>
        /// Monotonic topology version incremented once per <see cref="FlushPendingUpdates"/> batch that mutated topology.
        /// </summary>
        public int WorldTopologyVersion => _worldTopologyVersion;

        /// <summary>
        /// Number of currently registered islands (static plus dynamic).
        /// </summary>
        public int IslandCount => _islands.Count;

        /// <summary>
        /// Number of currently registered dynamic obstacles.
        /// </summary>
        public int ObstacleCount => _obstacles.Count;

        /// <summary>
        /// Number of base routing nodes summed across all registered islands.
        /// </summary>
        public int BaseNodeCount => _baseNodeCount;

        /// <summary>
        /// Number of pooled transit anchor nodes currently allocated for mid-subspan bridges.
        /// </summary>
        public int TransitNodeCount => _bridgeBuilder.TransitAnchorCount;

        /// <summary>
        /// Total composite node count (<see cref="BaseNodeCount"/> + <see cref="TransitNodeCount"/>).
        /// </summary>
        public int TotalNodeCount => _baseNodeCount + _bridgeBuilder.TransitAnchorCount;

        /// <summary>
        /// Total number of directed dynamic edges (inter-island bridges plus transit-anchor stitches).
        /// </summary>
        public int DynamicBridgeCount => _bridgeBuilder.EdgeCount;

        /// <summary>
        /// Zero-allocation read-only span over all current dynamic bridge and transit-stitch edges.
        /// </summary>
        public ReadOnlySpan<DynamicBridgeEdge> DynamicBridgeEdges => _bridgeBuilder.Edges;

        /// <summary>
        /// Indicates whether any queued island, obstacle, or link mutations are waiting for <see cref="FlushPendingUpdates"/>.
        /// </summary>
        public bool HasPendingUpdates => _hasPendingUpdates;

        /// <summary>
        /// Indicates whether any active island or active dynamic bridge exposes a non-metric edge (such as an enabled teleport link).
        /// </summary>
        public bool HasActiveNonMetricEdges
        {
            get
            {
                if (_bridgeBuilder.HasActiveNonMetricEdges)
                {
                    return true;
                }

                for (int i = 0; i < _islands.Count; i++)
                {
                    if (_islands[i].Island.HasActiveNonMetricEdges)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        /// <summary>
        /// Initializes a new <see cref="DynamicNavigationWorld"/> for a single <see cref="AgentProfile"/>.
        /// </summary>
        /// <param name="profile">Agent profile governing radius, step height, and surface slope checks.</param>
        /// <param name="gravityDirection">World-space gravity direction (defaults to <see cref="SurfaceOrientationMath.DefaultGravityDirection"/>).</param>
        /// <param name="bridgeConfig">Optional dynamic bridge configuration (defaults to <see cref="DynamicBridgeConfig.Default"/>).</param>
        /// <param name="changeHistoryCapacity">Maximum version span retained in <see cref="Changes"/> (defaults to <c>16</c>).</param>
        public DynamicNavigationWorld(
            in AgentProfile profile,
            Vector2? gravityDirection = null,
            DynamicBridgeConfig? bridgeConfig = null,
            int changeHistoryCapacity = WorldChangeSet.DefaultVersionHistoryCapacity)
        {
            Profile = profile;
            GravityDirection = NormalizeGravityOrDefault(
                gravityDirection ?? SurfaceOrientationMath.DefaultGravityDirection);
            BridgeConfig = bridgeConfig ?? DynamicBridgeConfig.Default;
            _changes = new WorldChangeSet(changeHistoryCapacity);
        }

        /// <summary>
        /// Registers or replaces the primary static navigation island (<see cref="NavigationIsland.StaticIslandId"/> = <c>0</c>).
        /// </summary>
        /// <param name="staticGraph">Baked static world-space <see cref="SurfaceGraph"/>.</param>
        /// <param name="sourceId">Originating component or object source identifier.</param>
        /// <param name="isActive">Initial activation state.</param>
        /// <returns><see cref="NavigationIsland.StaticIslandId"/> (<c>0</c>).</returns>
        public int SetStaticIsland(SurfaceGraph staticGraph, int sourceId = 0, bool isActive = true)
        {
            if (staticGraph == null)
            {
                throw new ArgumentNullException(nameof(staticGraph));
            }

            if (TryFindIslandIndex(NavigationIsland.StaticIslandId, out int existingIndex))
            {
                IslandEntry entry = _islands[existingIndex];
                entry.PendingRebuildGraph = staticGraph;
                entry.HasPendingRebuild = true;
                if (entry.PendingActive != isActive)
                {
                    entry.PendingActive = isActive;
                    entry.HasPendingActiveChange = true;
                }

                _needsGlobalNodeReindex = true;
                _hasPendingUpdates = true;
                return NavigationIsland.StaticIslandId;
            }

            return RegisterIsland(
                staticGraph,
                SurfaceMobility.Static,
                IslandTransform2D.Identity,
                sourceId,
                isActive,
                NavigationIsland.StaticIslandId);
        }

        /// <summary>
        /// Registers a static or dynamic <see cref="NavigationIsland"/> in this world. Changes take effect on
        /// <see cref="FlushPendingUpdates"/>.
        /// </summary>
        /// <param name="localGraph">Immutable backing <see cref="SurfaceGraph"/> (may be shared across prefab instances).</param>
        /// <param name="mobility">Static or rigid dynamic island mobility mode.</param>
        /// <param name="transform">Initial rigid 2D transform (ignored/Identity for <see cref="SurfaceMobility.Static"/>).</param>
        /// <param name="sourceId">Originating source identifier (e.g. Unity <c>GetInstanceID()</c>).</param>
        /// <param name="isActive">Initial active state.</param>
        /// <param name="preferredIslandId">Optional explicit non-negative island ID, or <see cref="NavigationIsland.InvalidId"/> to auto-assign.</param>
        /// <returns>Assigned unique <see cref="NavigationIsland.IslandId"/>.</returns>
        public int RegisterIsland(
            SurfaceGraph localGraph,
            SurfaceMobility mobility,
            in IslandTransform2D transform,
            int sourceId = 0,
            bool isActive = true,
            int preferredIslandId = NavigationIsland.InvalidId)
        {
            if (localGraph == null)
            {
                throw new ArgumentNullException(nameof(localGraph));
            }

            int assignedId = AllocateIslandId(mobility, preferredIslandId);
            var island = new NavigationIsland(
                assignedId,
                sourceId,
                mobility,
                localGraph,
                transform,
                isActive: false);

            island.UpdateRotationValidity(Profile, GravityDirection);

            var entry = new IslandEntry(island)
            {
                IsNewlyRegistered = true,
                PendingActive = isActive,
                HasPendingActiveChange = isActive,
                PendingTransform = island.Transform
            };

            _islands.Add(entry);
            _needsGlobalNodeReindex = true;
            _hasPendingUpdates = true;
            return assignedId;
        }

        /// <summary>
        /// Queues a rigid 2D transform update for a dynamic island if displacement exceeds tolerances (0 B GC).
        /// </summary>
        /// <param name="islandId">Target dynamic island identifier.</param>
        /// <param name="newTransform">New world-space rigid 2D transform.</param>
        /// <param name="positionEpsilon">Minimum Euclidean translation delta to trigger an update.</param>
        /// <param name="rotationRadiansEpsilon">Minimum angular delta in radians to trigger an update.</param>
        /// <returns><c>true</c> if the transform changed beyond thresholds and was queued; otherwise <c>false</c>.</returns>
        public bool UpdateIslandTransform(
            int islandId,
            in IslandTransform2D newTransform,
            float positionEpsilon = IslandTransform2D.DefaultPositionEpsilon,
            float rotationRadiansEpsilon = IslandTransform2D.DefaultRotationRadiansEpsilon)
        {
            if (!TryFindIslandIndex(islandId, out int index))
            {
                return false;
            }

            IslandEntry entry = _islands[index];
            if (entry.IsMarkedForRemoval || entry.Island.Mobility == SurfaceMobility.Static)
            {
                return false;
            }

            IslandTransform2D reference = entry.HasPendingTransform ? entry.PendingTransform : entry.Island.Transform;
            if (reference.ApproximatelyEquals(newTransform, positionEpsilon, rotationRadiansEpsilon))
            {
                return false;
            }

            entry.PendingTransform = newTransform;
            entry.HasPendingTransform = true;
            _hasPendingUpdates = true;
            return true;
        }

        /// <summary>
        /// Queues an activation or deactivation state change for an island without geometry rebake (0 B GC).
        /// </summary>
        /// <param name="islandId">Target island identifier.</param>
        /// <param name="isActive">Desired active state.</param>
        /// <returns><c>true</c> if the target state differs from current/pending state; otherwise <c>false</c>.</returns>
        public bool SetIslandActive(int islandId, bool isActive)
        {
            if (!TryFindIslandIndex(islandId, out int index))
            {
                return false;
            }

            IslandEntry entry = _islands[index];
            if (entry.IsMarkedForRemoval)
            {
                return false;
            }

            bool currentTarget = entry.HasPendingActiveChange ? entry.PendingActive : entry.Island.IsActive;
            if (currentTarget == isActive)
            {
                return false;
            }

            entry.PendingActive = isActive;
            entry.HasPendingActiveChange = true;
            _hasPendingUpdates = true;
            return true;
        }

        /// <summary>
        /// Queues a local <see cref="SurfaceGraph"/> replacement for exactly one island without rebuilding any other island.
        /// </summary>
        /// <param name="islandId">Target island identifier.</param>
        /// <param name="newLocalGraph">Freshly built local (or static) <see cref="SurfaceGraph"/>.</param>
        /// <returns><c>true</c> if the island exists and the rebuild was queued; otherwise <c>false</c>.</returns>
        public bool RebuildIsland(int islandId, SurfaceGraph newLocalGraph)
        {
            if (newLocalGraph == null)
            {
                throw new ArgumentNullException(nameof(newLocalGraph));
            }

            if (!TryFindIslandIndex(islandId, out int index))
            {
                return false;
            }

            IslandEntry entry = _islands[index];
            if (entry.IsMarkedForRemoval)
            {
                return false;
            }

            entry.PendingRebuildGraph = newLocalGraph;
            entry.HasPendingRebuild = true;
            _needsGlobalNodeReindex = true;
            _hasPendingUpdates = true;
            return true;
        }

        /// <summary>
        /// Queues removal of a registered island; applied on the next <see cref="FlushPendingUpdates"/>.
        /// </summary>
        /// <param name="islandId">Island identifier to remove.</param>
        /// <returns><c>true</c> if the island existed and was marked for removal; otherwise <c>false</c>.</returns>
        public bool UnregisterIsland(int islandId)
        {
            if (!TryFindIslandIndex(islandId, out int index))
            {
                return false;
            }

            IslandEntry entry = _islands[index];
            if (entry.IsMarkedForRemoval)
            {
                return false;
            }

            entry.IsMarkedForRemoval = true;
            _needsGlobalNodeReindex = true;
            _hasPendingUpdates = true;
            return true;
        }

        /// <summary>
        /// Enables or disables an off-mesh link on a specific island instance without mutating shared prefab graphs (0 B GC).
        /// </summary>
        /// <param name="islandId">Owning island identifier.</param>
        /// <param name="linkId">Local link index on that island.</param>
        /// <param name="enabled">Desired enabled state.</param>
        /// <returns><c>true</c> if the link existed and changed state; otherwise <c>false</c>.</returns>
        public bool SetIslandLinkEnabled(int islandId, int linkId, bool enabled)
        {
            if (!TryFindIslandIndex(islandId, out int index))
            {
                return false;
            }

            IslandEntry entry = _islands[index];
            if (entry.IsMarkedForRemoval || !entry.Island.SetLinkEnabledInternal(linkId, enabled))
            {
                return false;
            }

            entry.HasPendingLinkToggle = true;
            _hasPendingUpdates = true;
            return true;
        }

        /// <summary>
        /// Enables or disables all off-mesh links matching <paramref name="linkSourceId"/> across registered islands (0 B GC).
        /// </summary>
        /// <param name="linkSourceId">Originating <see cref="OffMeshLink2D.SourceId"/>.</param>
        /// <param name="enabled">Desired enabled state.</param>
        /// <returns><c>true</c> if at least one matching link changed state; otherwise <c>false</c>.</returns>
        public bool SetLinkEnabledBySourceId(int linkSourceId, bool enabled)
        {
            bool anyChanged = false;
            for (int i = 0; i < _islands.Count; i++)
            {
                IslandEntry entry = _islands[i];
                if (entry.IsMarkedForRemoval || entry.Island.LocalGraph == null)
                {
                    continue;
                }

                if (entry.Island.LocalGraph.TryFindLinkBySourceId(linkSourceId, out int linkId)
                    && entry.Island.SetLinkEnabledInternal(linkId, enabled))
                {
                    entry.HasPendingLinkToggle = true;
                    _hasPendingUpdates = true;
                    anyChanged = true;
                }
            }

            return anyChanged;
        }

        /// <summary>
        /// Registers a dynamic obstacle (such as a door or temporary blocker) in this world.
        /// Applied on the next <see cref="FlushPendingUpdates"/>.
        /// </summary>
        /// <param name="obstacle">Obstacle descriptor (<see cref="ObstacleBlocker2D.ObstacleId"/> is assigned automatically if invalid).</param>
        /// <returns>Assigned unique <see cref="ObstacleBlocker2D.ObstacleId"/>.</returns>
        public int RegisterObstacle(in ObstacleBlocker2D obstacle)
        {
            int assignedId = AllocateObstacleId(obstacle.ObstacleId);
            ObstacleBlocker2D stamped = obstacle.WithObstacleId(assignedId);

            var entry = new ObstacleEntry(stamped)
            {
                PendingDescriptor = stamped,
                PendingBlocking = stamped.IsBlocking,
                NeedsGeometryRecompute = true,
                HasPendingToggle = stamped.IsBlocking,
                IsNewlyRegistered = true
            };

            _obstacles.Add(entry);
            _hasPendingUpdates = true;
            return assignedId;
        }

        /// <summary>
        /// Queues a geometry, pose, area-mask, or blocking-state update for an existing obstacle (0 B GC).
        /// </summary>
        /// <param name="obstacleId">Registered obstacle identifier.</param>
        /// <param name="updatedObstacle">New obstacle descriptor.</param>
        /// <returns><c>true</c> if the obstacle changed and was queued; otherwise <c>false</c>.</returns>
        public bool UpdateObstacle(int obstacleId, in ObstacleBlocker2D updatedObstacle)
        {
            if (!TryFindObstacleIndex(obstacleId, out int index))
            {
                return false;
            }

            ObstacleEntry entry = _obstacles[index];
            if (entry.IsMarkedForRemoval)
            {
                return false;
            }

            ObstacleBlocker2D stamped = updatedObstacle.WithObstacleId(obstacleId);
            ObstacleBlocker2D reference = entry.HasPendingGeometryUpdate ? entry.PendingDescriptor : entry.Current;
            bool geometryUnchanged = reference.HasEquivalentGeometry(stamped);
            bool currentTargetBlocking = entry.HasPendingToggle ? entry.PendingBlocking : entry.Current.IsBlocking;

            if (geometryUnchanged && currentTargetBlocking == stamped.IsBlocking)
            {
                return false;
            }

            if (!geometryUnchanged)
            {
                entry.PendingDescriptor = stamped;
                entry.HasPendingGeometryUpdate = true;
                entry.NeedsGeometryRecompute = true;
            }

            if (currentTargetBlocking != stamped.IsBlocking)
            {
                entry.PendingBlocking = stamped.IsBlocking;
                entry.HasPendingToggle = true;
            }

            _hasPendingUpdates = true;
            return true;
        }

        /// <summary>
        /// Toggles an existing obstacle's blocking state in <c>O(1)</c> with strictly 0 B GC.
        /// On a stationary door, <see cref="FlushPendingUpdates"/> updates cached edge/subspan counters with 0 B GC.
        /// </summary>
        /// <param name="obstacleId">Registered obstacle identifier.</param>
        /// <param name="isBlocking">Desired blocking state.</param>
        /// <returns><c>true</c> if the blocking state changed and was queued; otherwise <c>false</c>.</returns>
        public bool SetObstacleBlocking(int obstacleId, bool isBlocking)
        {
            if (!TryFindObstacleIndex(obstacleId, out int index))
            {
                return false;
            }

            ObstacleEntry entry = _obstacles[index];
            if (entry.IsMarkedForRemoval)
            {
                return false;
            }

            bool currentTarget = entry.HasPendingToggle ? entry.PendingBlocking : entry.Current.IsBlocking;
            if (currentTarget == isBlocking)
            {
                return false;
            }

            entry.PendingBlocking = isBlocking;
            entry.HasPendingToggle = true;
            _hasPendingUpdates = true;
            return true;
        }

        /// <summary>
        /// Queues removal of a registered obstacle; applied on the next <see cref="FlushPendingUpdates"/>.
        /// </summary>
        /// <param name="obstacleId">Registered obstacle identifier.</param>
        /// <returns><c>true</c> if the obstacle existed and was marked for removal; otherwise <c>false</c>.</returns>
        public bool UnregisterObstacle(int obstacleId)
        {
            if (!TryFindObstacleIndex(obstacleId, out int index))
            {
                return false;
            }

            ObstacleEntry entry = _obstacles[index];
            if (entry.IsMarkedForRemoval)
            {
                return false;
            }

            entry.IsMarkedForRemoval = true;
            _hasPendingUpdates = true;
            return true;
        }

        /// <summary>
        /// Applies all queued island transforms, activations, rebuilds, link toggles, obstacle updates, and
        /// incremental bridge rebuilds in a single batch (0 B GC on idle frames and stationary obstacle toggles).
        /// </summary>
        /// <returns><c>true</c> if world topology changed and <see cref="WorldTopologyVersion"/> incremented; otherwise <c>false</c>.</returns>
        public bool FlushPendingUpdates()
        {
            if (!_hasPendingUpdates)
            {
                return false;
            }

            _hasPendingUpdates = false;
            _dirtyBridgeIslandIds.Clear();

            int candidateVersion = _worldTopologyVersion + 1;
            bool anyTopologyChanged = false;
            bool needFullBridgeRebuild = _needsFullBridgeRebuild;
            _needsFullBridgeRebuild = false;

            anyTopologyChanged |= ProcessPendingIslandChanges(candidateVersion, ref needFullBridgeRebuild);

            if (_needsGlobalNodeReindex)
            {
                ReindexGlobalNodeOffsets();
                _needsGlobalNodeReindex = false;
                needFullBridgeRebuild = true;
            }

            anyTopologyChanged |= ProcessPendingObstacleChanges(candidateVersion);

            if (needFullBridgeRebuild || _dirtyBridgeIslandIds.Count > 0)
            {
                bool bridgesChanged = _bridgeBuilder.RebuildForDirtyIslands(
                    this,
                    _dirtyBridgeIslandIds,
                    needFullBridgeRebuild,
                    out Rect bridgeBounds);

                if (bridgesChanged)
                {
                    anyTopologyChanged = true;
                    _changes.RecordChange(new WorldChangeRecord(
                        candidateVersion,
                        WorldChangeFlags.BridgesChanged,
                        NavigationIsland.InvalidId,
                        ObstacleBlocker2D.InvalidId,
                        bridgeBounds));
                }
            }

            if (anyTopologyChanged)
            {
                _worldTopologyVersion = candidateVersion;
            }

            return anyTopologyChanged;
        }

        /// <summary>
        /// Returns the registered <see cref="NavigationIsland"/> at index <paramref name="index"/> (0 B GC).
        /// </summary>
        public NavigationIsland GetIslandAt(int index)
        {
            return _islands[index].Island;
        }

        /// <summary>
        /// Looks up a registered <see cref="NavigationIsland"/> by its <see cref="NavigationIsland.IslandId"/> (0 B GC).
        /// </summary>
        public bool TryGetIsland(int islandId, out NavigationIsland island)
        {
            if (TryFindIslandIndex(islandId, out int index))
            {
                island = _islands[index].Island;
                return true;
            }

            island = null;
            return false;
        }

        /// <summary>
        /// Looks up a registered <see cref="NavigationIsland"/> by its <see cref="NavigationIsland.SourceId"/> (0 B GC).
        /// </summary>
        public bool TryGetIslandBySourceId(int sourceId, out NavigationIsland island)
        {
            for (int i = 0; i < _islands.Count; i++)
            {
                NavigationIsland candidate = _islands[i].Island;
                if (candidate.SourceId == sourceId)
                {
                    island = candidate;
                    return true;
                }
            }

            island = null;
            return false;
        }

        /// <summary>
        /// Returns <c>true</c> if an island with <paramref name="islandId"/> exists and is currently active (0 B GC).
        /// </summary>
        public bool IsIslandActive(int islandId)
        {
            return TryFindIslandIndex(islandId, out int index) && _islands[index].Island.IsActive;
        }

        /// <inheritdoc />
        public bool TryGetIslandTransform(int islandId, out IslandTransform2D transform)
        {
            if (TryFindIslandIndex(islandId, out int index))
            {
                NavigationIsland island = _islands[index].Island;
                if (island.IsActive)
                {
                    transform = island.Transform;
                    return true;
                }
            }

            transform = IslandTransform2D.Identity;
            return false;
        }

        /// <summary>
        /// Returns the registered <see cref="ObstacleBlocker2D"/> at index <paramref name="index"/> (0 B GC).
        /// </summary>
        public ObstacleBlocker2D GetObstacleAt(int index)
        {
            return _obstacles[index].Current;
        }

        /// <summary>
        /// Looks up a registered <see cref="ObstacleBlocker2D"/> by its <see cref="ObstacleBlocker2D.ObstacleId"/> (0 B GC).
        /// </summary>
        public bool TryGetObstacle(int obstacleId, out ObstacleBlocker2D obstacle)
        {
            if (TryFindObstacleIndex(obstacleId, out int index))
            {
                obstacle = _obstacles[index].Current;
                return true;
            }

            obstacle = default;
            return false;
        }

        /// <summary>
        /// Projects <paramref name="worldQuery"/> onto the nearest walkable, unblocked surface across all
        /// active islands permitted by <paramref name="areaMask"/> within <paramref name="maxDistance"/> (0 B GC).
        /// </summary>
        public bool TryFindNearestSurfacePoint(
            Vector2 worldQuery,
            float maxDistance,
            int areaMask,
            out WorldSurfacePoint projection)
        {
            projection = WorldSurfacePoint.Invalid;

            if (_islands.Count == 0 || areaMask == 0
                || float.IsNaN(worldQuery.x) || float.IsInfinity(worldQuery.x)
                || float.IsNaN(worldQuery.y) || float.IsInfinity(worldQuery.y)
                || float.IsNaN(maxDistance) || maxDistance < 0f)
            {
                return false;
            }

            bool found = false;
            float bestDistance = maxDistance;
            int bestIslandId = int.MaxValue;
            WorldSurfacePoint bestHit = WorldSurfacePoint.Invalid;

            for (int i = 0; i < _islands.Count; i++)
            {
                NavigationIsland island = _islands[i].Island;
                if (!island.IsActive || island.SubspanCount == 0)
                {
                    continue;
                }

                float searchLimit = found ? bestDistance + DistanceTieBreakEpsilon : maxDistance;
                if (!float.IsInfinity(searchLimit)
                    && DistancePointToRectSquared(worldQuery, island.WorldBounds) > searchLimit * searchLimit)
                {
                    continue;
                }

                if (!island.TryFindNearestSurfacePointWorld(
                        worldQuery,
                        searchLimit,
                        areaMask,
                        out WorldSurfacePoint candidate,
                        obstacleWorld: this))
                {
                    continue;
                }

                bool isStrictlyCloser = !found || candidate.Distance < bestDistance - DistanceTieBreakEpsilon;
                bool isTieBetter = found
                    && Mathf.Abs(candidate.Distance - bestDistance) <= DistanceTieBreakEpsilon
                    && (candidate.IslandId < bestIslandId
                        || (candidate.IslandId == bestIslandId
                            && candidate.LocalPoint.SubspanId < bestHit.LocalPoint.SubspanId));

                if (isStrictlyCloser || isTieBetter)
                {
                    found = true;
                    bestDistance = candidate.Distance;
                    bestIslandId = candidate.IslandId;
                    bestHit = candidate;
                }
            }

            if (!found)
            {
                return false;
            }

            projection = bestHit;
            return true;
        }

        /// <summary>
        /// Projects <paramref name="worldQuery"/> onto the nearest walkable surface permitted by
        /// <paramref name="profile"/>'s <see cref="AgentProfile.AreaMask"/> (0 B GC).
        /// </summary>
        public bool TryFindNearestSurfacePoint(
            Vector2 worldQuery,
            float maxDistance,
            in AgentProfile profile,
            out WorldSurfacePoint projection)
        {
            return TryFindNearestSurfacePoint(worldQuery, maxDistance, profile.AreaMask, out projection);
        }

        /// <summary>
        /// Returns <c>true</c> if <paramref name="worldPoint"/> lies inside any active blocking obstacle
        /// affecting navigation area <paramref name="areaId"/> (0 B GC).
        /// </summary>
        public bool IsPointBlockedByActiveObstacle(Vector2 worldPoint, byte areaId)
        {
            for (int i = 0; i < _obstacles.Count; i++)
            {
                ObstacleEntry entry = _obstacles[i];
                if (!entry.IsApplied)
                {
                    continue;
                }

                ObstacleBlocker2D obstacle = entry.Current;
                if (!obstacle.AffectsArea(areaId))
                {
                    continue;
                }

                if (!RectContainsInclusive(entry.ExpandedBounds, worldPoint))
                {
                    continue;
                }

                float inflate = obstacle.ExpandByAgentRadius ? Profile.Radius : 0f;
                if (obstacle.ContainsPoint(worldPoint, inflate))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Returns <c>true</c> if segment <c>[worldA, worldB]</c> intersects any active blocking obstacle
        /// whose <see cref="ObstacleBlocker2D.AffectedAreaMask"/> overlaps <paramref name="areaMask"/> (0 B GC).
        /// </summary>
        public bool IsSegmentBlockedByActiveObstacle(Vector2 worldA, Vector2 worldB, int areaMask)
        {
            if (areaMask == 0 || _obstacles.Count == 0)
            {
                return false;
            }

            float segMinX = worldA.x < worldB.x ? worldA.x : worldB.x;
            float segMaxX = worldA.x > worldB.x ? worldA.x : worldB.x;
            float segMinY = worldA.y < worldB.y ? worldA.y : worldB.y;
            float segMaxY = worldA.y > worldB.y ? worldA.y : worldB.y;

            for (int i = 0; i < _obstacles.Count; i++)
            {
                ObstacleEntry entry = _obstacles[i];
                if (!entry.IsApplied)
                {
                    continue;
                }

                ObstacleBlocker2D obstacle = entry.Current;
                if ((obstacle.AffectedAreaMask & areaMask) == 0)
                {
                    continue;
                }

                Rect bounds = entry.ExpandedBounds;
                if (segMaxX < bounds.xMin || segMinX > bounds.xMax || segMaxY < bounds.yMin || segMinY > bounds.yMax)
                {
                    continue;
                }

                float inflate = obstacle.ExpandByAgentRadius ? Profile.Radius : 0f;
                if (obstacle.IntersectsSegment(worldA, worldB, inflate))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Returns <c>true</c> if segment <c>[worldA, worldB]</c> intersects any active blocking obstacle
        /// affecting navigation area <paramref name="areaId"/> (0 B GC).
        /// </summary>
        public bool IsSegmentBlockedByActiveObstacleForArea(Vector2 worldA, Vector2 worldB, byte areaId)
        {
            if (areaId >= AreaCostTable.AreaCount)
            {
                return false;
            }

            return IsSegmentBlockedByActiveObstacle(worldA, worldB, 1 << areaId);
        }

        /// <summary>
        /// Resolves the current world-space position of any composite global node (<c>0..TotalNodeCount-1</c>) (0 B GC).
        /// </summary>
        public Vector2 GetGlobalNodeWorldPosition(int globalNodeId)
        {
            if (globalNodeId < 0)
            {
                return Vector2.zero;
            }

            if (globalNodeId < _baseNodeCount)
            {
                if (TryResolveBaseNode(globalNodeId, out NavigationIsland island, out int localNodeId))
                {
                    return island.Transform.LocalToWorldPoint(island.LocalGraph.RawNodes[localNodeId].Position);
                }

                return Vector2.zero;
            }

            int anchorIndex = globalNodeId - _baseNodeCount;
            if (anchorIndex >= 0 && anchorIndex < _bridgeBuilder.TransitAnchorCount)
            {
                DynamicBridgeBuilder.TransitAnchorData anchor = _bridgeBuilder.GetTransitAnchor(anchorIndex);
                if (TryGetIsland(anchor.IslandId, out NavigationIsland island))
                {
                    return island.Transform.LocalToWorldPoint(anchor.LocalPosition);
                }
            }

            return Vector2.zero;
        }

        /// <summary>
        /// Resolves the current world-space outward normal of any composite global node (<c>0..TotalNodeCount-1</c>) (0 B GC).
        /// </summary>
        public Vector2 GetGlobalNodeWorldNormal(int globalNodeId)
        {
            if (globalNodeId < 0)
            {
                return Vector2.up;
            }

            if (globalNodeId < _baseNodeCount)
            {
                if (TryResolveBaseNode(globalNodeId, out NavigationIsland island, out int localNodeId))
                {
                    return island.Transform.LocalToWorldDirection(island.LocalGraph.RawNodes[localNodeId].OutwardNormal);
                }

                return Vector2.up;
            }

            int anchorIndex = globalNodeId - _baseNodeCount;
            if (anchorIndex >= 0 && anchorIndex < _bridgeBuilder.TransitAnchorCount)
            {
                DynamicBridgeBuilder.TransitAnchorData anchor = _bridgeBuilder.GetTransitAnchor(anchorIndex);
                if (TryGetIsland(anchor.IslandId, out NavigationIsland island))
                {
                    return island.Transform.LocalToWorldDirection(anchor.LocalNormal);
                }
            }

            return Vector2.up;
        }

        /// <summary>
        /// Resolves island membership, local topology coordinates, and area metadata for any composite global node (0 B GC).
        /// </summary>
        public bool TryGetGlobalNodeInfo(
            int globalNodeId,
            out int islandId,
            out int localNodeId,
            out int spanId,
            out int subspanId,
            out float parametricT,
            out Vector2 localPosition,
            out Vector2 localNormal,
            out byte areaId)
        {
            if (globalNodeId >= 0 && globalNodeId < _baseNodeCount
                && TryResolveBaseNode(globalNodeId, out NavigationIsland island, out int resolvedLocal))
            {
                SurfaceNode node = island.LocalGraph.RawNodes[resolvedLocal];
                islandId = island.IslandId;
                localNodeId = resolvedLocal;
                spanId = node.SpanId;
                subspanId = node.SubspanId;
                parametricT = node.ParametricT;
                localPosition = node.Position;
                localNormal = node.OutwardNormal;
                areaId = node.AreaId;
                return true;
            }

            int anchorIndex = globalNodeId - _baseNodeCount;
            if (anchorIndex >= 0 && anchorIndex < _bridgeBuilder.TransitAnchorCount)
            {
                DynamicBridgeBuilder.TransitAnchorData anchor = _bridgeBuilder.GetTransitAnchor(anchorIndex);
                islandId = anchor.IslandId;
                localNodeId = SurfaceNode.InvalidId;
                spanId = anchor.SpanId;
                subspanId = anchor.SubspanId;
                parametricT = anchor.ParametricT;
                localPosition = anchor.LocalPosition;
                localNormal = anchor.LocalNormal;
                areaId = anchor.AreaId;
                return true;
            }

            islandId = NavigationIsland.InvalidId;
            localNodeId = SurfaceNode.InvalidId;
            spanId = DirectedSurfaceSpan.InvalidId;
            subspanId = WalkableSubspan.InvalidId;
            parametricT = 0f;
            localPosition = Vector2.zero;
            localNormal = Vector2.up;
            areaId = 0;
            return false;
        }

        /// <summary>
        /// Resolves a base global node (<c>0..BaseNodeCount-1</c>) to its owning <see cref="NavigationIsland"/> and local node ID (0 B GC).
        /// </summary>
        public bool TryResolveBaseNode(int globalNodeId, out NavigationIsland island, out int localNodeId)
        {
            if (globalNodeId < 0 || globalNodeId >= _baseNodeCount)
            {
                island = null;
                localNodeId = SurfaceNode.InvalidId;
                return false;
            }

            for (int i = 0; i < _islands.Count; i++)
            {
                NavigationIsland candidate = _islands[i].Island;
                int offset = candidate.GlobalNodeOffset;
                int count = candidate.NodeCount;
                if (globalNodeId >= offset && globalNodeId < offset + count)
                {
                    island = candidate;
                    localNodeId = globalNodeId - offset;
                    return true;
                }
            }

            island = null;
            localNodeId = SurfaceNode.InvalidId;
            return false;
        }

        /// <summary>
        /// Finds the two composite global nodes immediately bracketing <paramref name="parametricT"/> on
        /// <paramref name="subspanId"/> of <paramref name="islandId"/>, including any transit anchors on that subspan (0 B GC).
        /// </summary>
        public void FindBracketingGlobalNodesOnSubspan(
            int islandId,
            int subspanId,
            float parametricT,
            out int leftGlobalNodeId,
            out int rightGlobalNodeId)
        {
            if (!TryGetIsland(islandId, out NavigationIsland island)
                || island.LocalGraph == null
                || subspanId < 0
                || subspanId >= island.SubspanCount)
            {
                leftGlobalNodeId = SurfaceNode.InvalidId;
                rightGlobalNodeId = SurfaceNode.InvalidId;
                return;
            }

            SurfaceGraph graph = island.LocalGraph;
            graph.FindBracketingNodesOnSubspan(subspanId, parametricT, out int leftLocal, out int rightLocal);

            int offset = island.GlobalNodeOffset;
            leftGlobalNodeId = offset + leftLocal;
            rightGlobalNodeId = offset + rightLocal;

            SurfaceNode[] nodes = graph.RawNodes;
            float leftT = nodes[leftLocal].ParametricT;
            float rightT = nodes[rightLocal].ParametricT;

            int anchorCount = _bridgeBuilder.TransitAnchorCount;
            for (int i = 0; i < anchorCount; i++)
            {
                DynamicBridgeBuilder.TransitAnchorData anchor = _bridgeBuilder.GetTransitAnchor(i);
                if (anchor.IslandId != islandId || anchor.SubspanId != subspanId)
                {
                    continue;
                }

                float anchorT = anchor.ParametricT;
                if (anchorT <= parametricT && anchorT > leftT)
                {
                    leftT = anchorT;
                    leftGlobalNodeId = _baseNodeCount + i;
                }

                if (anchorT >= parametricT && anchorT < rightT)
                {
                    rightT = anchorT;
                    rightGlobalNodeId = _baseNodeCount + i;
                }
            }
        }

        /// <summary>
        /// Retrieves the contiguous slice of outgoing dynamic bridge/stitch edges for <paramref name="globalNodeId"/> (0 B GC).
        /// </summary>
        public void GetDynamicBridgeEdgeRange(int globalNodeId, out int start, out int count)
        {
            _bridgeBuilder.GetNodeEdgeRange(globalNodeId, out start, out count);
        }

        /// <summary>
        /// Returns the <see cref="DynamicBridgeEdge"/> at <paramref name="index"/> in <see cref="DynamicBridgeEdges"/>.
        /// </summary>
        public DynamicBridgeEdge GetDynamicBridgeEdge(int index)
        {
            return _bridgeBuilder.GetEdge(index);
        }

        /// <summary>
        /// Estimates the total managed memory footprint of this composite world in bytes without reflection or GC,
        /// deduplicating shared prefab <see cref="SurfaceGraph"/> instances (see ADR-008 section 3.1.3).
        /// </summary>
        /// <returns>Total estimated managed bytes across unique graphs, islands, bridges, obstacles, and change history.</returns>
        public long EstimateMemoryBytes()
        {
            const long WorldObjectHeaderBytes = 160L;
            const long ChangeRecordStrideBytes = 32L;
            const long ObstacleEntryBaseBytes = 160L;
            const long ItemRefStrideBytes = 8L;

            long total = WorldObjectHeaderBytes
                + ((long)_changes.RecordCapacity * ChangeRecordStrideBytes)
                + _bridgeBuilder.EstimateMemoryBytes();

            for (int i = 0; i < _islands.Count; i++)
            {
                NavigationIsland island = _islands[i].Island;
                total += island.EstimatePerInstanceMemoryBytes();

                SurfaceGraph graph = island.LocalGraph;
                if (graph == null)
                {
                    continue;
                }

                // Count each shared SurfaceGraph asset once across prefab instances (0 B GC).
                bool alreadyCounted = false;
                for (int prev = 0; prev < i; prev++)
                {
                    if (ReferenceEquals(_islands[prev].Island.LocalGraph, graph))
                    {
                        alreadyCounted = true;
                        break;
                    }
                }

                if (!alreadyCounted)
                {
                    total += graph.EstimateMemoryBytes();
                }
            }

            for (int i = 0; i < _obstacles.Count; i++)
            {
                ObstacleEntry entry = _obstacles[i];
                total += ObstacleEntryBaseBytes
                    + ((long)entry.AffectedEdges.Capacity * ItemRefStrideBytes)
                    + ((long)entry.AffectedSubspans.Capacity * ItemRefStrideBytes);
            }

            return total;
        }

        private bool ProcessPendingIslandChanges(int candidateVersion, ref bool needFullBridgeRebuild)
        {
            bool anyChanged = false;

            for (int i = _islands.Count - 1; i >= 0; i--)
            {
                IslandEntry entry = _islands[i];
                NavigationIsland island = entry.Island;

                if (entry.IsMarkedForRemoval)
                {
                    Rect oldBounds = island.WorldBounds;
                    RemoveIslandReferencesFromObstacles(island.IslandId);
                    _islands.RemoveAt(i);
                    needFullBridgeRebuild = true;
                    anyChanged = true;

                    _changes.RecordChange(new WorldChangeRecord(
                        candidateVersion,
                        WorldChangeFlags.IslandDeactivated,
                        island.IslandId,
                        ObstacleBlocker2D.InvalidId,
                        oldBounds));
                    continue;
                }

                WorldChangeFlags islandFlags = WorldChangeFlags.None;
                Rect oldBoundsBefore = island.WorldBounds;
                bool geometryOrPoseChanged = false;

                if (entry.HasPendingRebuild)
                {
                    island.ReplaceLocalGraphInternal(entry.PendingRebuildGraph, Profile, GravityDirection);
                    entry.PendingRebuildGraph = null;
                    entry.HasPendingRebuild = false;
                    islandFlags |= WorldChangeFlags.IslandRebuilt;
                    geometryOrPoseChanged = true;

                    // Rebuilt island starts with zeroed block counts; drop old refs for this island without decrementing.
                    RemoveIslandReferencesFromObstacles(island.IslandId);
                }

                if (entry.HasPendingTransform)
                {
                    island.SetTransformInternal(entry.PendingTransform, Profile, GravityDirection);
                    entry.HasPendingTransform = false;
                    islandFlags |= WorldChangeFlags.IslandTransformChanged;
                    geometryOrPoseChanged = true;
                }

                if (entry.HasPendingActiveChange)
                {
                    bool wasActive = island.IsActive;
                    island.SetActiveInternal(entry.PendingActive);
                    entry.HasPendingActiveChange = false;

                    if (wasActive != island.IsActive)
                    {
                        islandFlags |= island.IsActive
                            ? WorldChangeFlags.IslandActivated
                            : WorldChangeFlags.IslandDeactivated;
                        geometryOrPoseChanged = true;
                    }
                }
                else if (entry.IsNewlyRegistered)
                {
                    entry.IsNewlyRegistered = false;
                    if (island.IsActive)
                    {
                        islandFlags |= WorldChangeFlags.IslandActivated;
                        geometryOrPoseChanged = true;
                    }
                }

                entry.IsNewlyRegistered = false;

                if (entry.HasPendingLinkToggle)
                {
                    entry.HasPendingLinkToggle = false;
                    islandFlags |= WorldChangeFlags.LinkToggled;
                }

                if (islandFlags != WorldChangeFlags.None)
                {
                    anyChanged = true;
                    Rect unionBounds = EncapsulateNonEmpty(oldBoundsBefore, island.WorldBounds);

                    if (geometryOrPoseChanged)
                    {
                        AddUniqueId(_dirtyBridgeIslandIds, island.IslandId);
                        MarkObstaclesInBoundsForRecompute(unionBounds, island.IslandId);
                    }

                    _changes.RecordChange(new WorldChangeRecord(
                        candidateVersion,
                        islandFlags,
                        island.IslandId,
                        ObstacleBlocker2D.InvalidId,
                        unionBounds));
                }
            }

            return anyChanged;
        }

        private bool ProcessPendingObstacleChanges(int candidateVersion)
        {
            bool anyChanged = false;

            for (int i = _obstacles.Count - 1; i >= 0; i--)
            {
                ObstacleEntry entry = _obstacles[i];

                if (entry.IsMarkedForRemoval)
                {
                    Rect oldBounds = entry.ExpandedBounds;
                    bool wasApplied = entry.IsApplied;
                    if (wasApplied)
                    {
                        UnapplyObstacleCounts(entry);
                    }

                    _obstacles.RemoveAt(i);
                    if (wasApplied)
                    {
                        _bridgeBuilder.RefreshObstacleBlockingInBounds(this, oldBounds);
                        anyChanged = true;
                        _changes.RecordChange(new WorldChangeRecord(
                            candidateVersion,
                            WorldChangeFlags.ObstacleOpened,
                            NavigationIsland.InvalidId,
                            entry.Current.ObstacleId,
                            oldBounds));
                    }

                    continue;
                }

                if (entry.NeedsGeometryRecompute)
                {
                    anyChanged |= FlushObstacleWithGeometryRecompute(entry, candidateVersion);
                    continue;
                }

                if (entry.HasPendingToggle)
                {
                    anyChanged |= FlushStationaryObstacleToggle(entry, candidateVersion);
                }
            }

            return anyChanged;
        }

        private bool FlushStationaryObstacleToggle(ObstacleEntry entry, int candidateVersion)
        {
            entry.HasPendingToggle = false;
            bool desiredBlocking = entry.PendingBlocking;
            if (entry.Current.IsBlocking == desiredBlocking && entry.IsApplied == desiredBlocking)
            {
                return false;
            }

            entry.Current = entry.Current.WithBlocking(desiredBlocking);
            if (desiredBlocking)
            {
                ApplyObstacleCounts(entry);
            }
            else
            {
                UnapplyObstacleCounts(entry);
            }

            _bridgeBuilder.RefreshObstacleBlockingInBounds(this, entry.ExpandedBounds);

            _changes.RecordChange(new WorldChangeRecord(
                candidateVersion,
                desiredBlocking ? WorldChangeFlags.ObstacleClosed : WorldChangeFlags.ObstacleOpened,
                NavigationIsland.InvalidId,
                entry.Current.ObstacleId,
                entry.ExpandedBounds));
            return true;
        }

        private bool FlushObstacleWithGeometryRecompute(ObstacleEntry entry, int candidateVersion)
        {
            Rect oldBounds = entry.ExpandedBounds;
            bool wasApplied = entry.IsApplied;
            bool wasNewlyRegistered = entry.IsNewlyRegistered;
            bool wasExplicitGeometryUpdate = entry.HasPendingGeometryUpdate;
            bool wasExplicitToggle = entry.HasPendingToggle;

            if (wasApplied)
            {
                UnapplyObstacleCounts(entry);
            }

            if (entry.HasPendingGeometryUpdate)
            {
                entry.Current = entry.PendingDescriptor;
                entry.HasPendingGeometryUpdate = false;
            }

            if (entry.HasPendingToggle)
            {
                entry.Current = entry.Current.WithBlocking(entry.PendingBlocking);
                entry.HasPendingToggle = false;
            }

            entry.IsNewlyRegistered = false;
            entry.NeedsGeometryRecompute = false;

            float inflate = entry.Current.ExpandByAgentRadius ? Profile.Radius : 0f;
            entry.ExpandedBounds = entry.Current.GetExpandedWorldBounds(inflate);

            RecomputeObstacleAffectedTopology(entry, inflate);

            bool shouldApply = entry.Current.IsBlocking;
            if (shouldApply)
            {
                ApplyObstacleCounts(entry);
            }

            Rect unionBounds = EncapsulateNonEmpty(oldBounds, entry.ExpandedBounds);
            _bridgeBuilder.RefreshObstacleBlockingInBounds(this, unionBounds);

            if (!wasNewlyRegistered && !wasExplicitGeometryUpdate && !wasExplicitToggle)
            {
                // Recomputed passively due to an island move/rebuild (already recorded by island change).
                return false;
            }

            if (!wasApplied && !shouldApply)
            {
                return false;
            }

            WorldChangeFlags flags = WorldChangeFlags.None;
            if (wasApplied && !shouldApply)
            {
                flags = WorldChangeFlags.ObstacleOpened;
            }
            else if (!wasApplied && shouldApply)
            {
                flags = WorldChangeFlags.ObstacleClosed;
            }
            else
            {
                flags = WorldChangeFlags.ObstacleClosed | WorldChangeFlags.ObstacleOpened;
            }

            _changes.RecordChange(new WorldChangeRecord(
                candidateVersion,
                flags,
                NavigationIsland.InvalidId,
                entry.Current.ObstacleId,
                unionBounds));
            return true;
        }

        private void RecomputeObstacleAffectedTopology(ObstacleEntry entry, float inflateRadius)
        {
            entry.AffectedEdges.Clear();
            entry.AffectedSubspans.Clear();

            ObstacleBlocker2D obstacle = entry.Current;
            Rect obstacleBounds = entry.ExpandedBounds;

            for (int i = 0; i < _islands.Count; i++)
            {
                NavigationIsland island = _islands[i].Island;
                if (!island.IsActive || island.SubspanCount == 0)
                {
                    continue;
                }

                if (!RectOverlapsInclusive(obstacleBounds, island.WorldBounds))
                {
                    continue;
                }

                SurfaceGraph graph = island.LocalGraph;
                IslandTransform2D transform = island.Transform;
                DirectedSurfaceSpan[] spans = graph.RawSpans;
                WalkableSubspan[] subspans = graph.RawSubspans;
                SurfaceNode[] nodes = graph.RawNodes;
                GraphEdge[] edges = graph.RawEdges;

                for (int s = 0; s < subspans.Length; s++)
                {
                    WalkableSubspan subspan = subspans[s];
                    if (!obstacle.AffectsArea(subspan.AreaId))
                    {
                        continue;
                    }

                    DirectedSurfaceSpan span = spans[subspan.SpanId];
                    Vector2 worldStart = transform.LocalToWorldPoint(span.EvaluatePoint(subspan.StartT));
                    Vector2 worldEnd = transform.LocalToWorldPoint(span.EvaluatePoint(subspan.EndT));

                    if (obstacle.IntersectsSegment(worldStart, worldEnd, inflateRadius))
                    {
                        entry.AffectedSubspans.Add(new IslandItemRef(island.IslandId, s));
                    }
                }

                for (int e = 0; e < edges.Length; e++)
                {
                    GraphEdge edge = edges[e];
                    if (!obstacle.AffectsArea(edge.AreaId))
                    {
                        continue;
                    }

                    Vector2 worldFrom = transform.LocalToWorldPoint(nodes[edge.FromNodeId].Position);
                    Vector2 worldTo = transform.LocalToWorldPoint(nodes[edge.ToNodeId].Position);

                    if (obstacle.IntersectsSegment(worldFrom, worldTo, inflateRadius))
                    {
                        entry.AffectedEdges.Add(new IslandItemRef(island.IslandId, e));
                    }
                }
            }
        }

        private void ApplyObstacleCounts(ObstacleEntry entry)
        {
            if (entry.IsApplied)
            {
                return;
            }

            List<IslandItemRef> affectedEdges = entry.AffectedEdges;
            for (int i = 0; i < affectedEdges.Count; i++)
            {
                IslandItemRef item = affectedEdges[i];
                if (TryGetIsland(item.IslandId, out NavigationIsland island))
                {
                    island.IncrementEdgeBlock(item.ItemIndex);
                }
            }

            List<IslandItemRef> affectedSubspans = entry.AffectedSubspans;
            for (int i = 0; i < affectedSubspans.Count; i++)
            {
                IslandItemRef item = affectedSubspans[i];
                if (TryGetIsland(item.IslandId, out NavigationIsland island))
                {
                    island.IncrementSubspanBlock(item.ItemIndex);
                }
            }

            entry.IsApplied = true;
        }

        private void UnapplyObstacleCounts(ObstacleEntry entry)
        {
            if (!entry.IsApplied)
            {
                return;
            }

            List<IslandItemRef> affectedEdges = entry.AffectedEdges;
            for (int i = 0; i < affectedEdges.Count; i++)
            {
                IslandItemRef item = affectedEdges[i];
                if (TryGetIsland(item.IslandId, out NavigationIsland island))
                {
                    island.DecrementEdgeBlock(item.ItemIndex);
                }
            }

            List<IslandItemRef> affectedSubspans = entry.AffectedSubspans;
            for (int i = 0; i < affectedSubspans.Count; i++)
            {
                IslandItemRef item = affectedSubspans[i];
                if (TryGetIsland(item.IslandId, out NavigationIsland island))
                {
                    island.DecrementSubspanBlock(item.ItemIndex);
                }
            }

            entry.IsApplied = false;
        }

        private void RemoveIslandReferencesFromObstacles(int islandId)
        {
            for (int i = 0; i < _obstacles.Count; i++)
            {
                ObstacleEntry entry = _obstacles[i];
                bool removedAny = RemoveIslandRefsFromList(entry.AffectedEdges, islandId)
                    | RemoveIslandRefsFromList(entry.AffectedSubspans, islandId);
                if (removedAny)
                {
                    entry.NeedsGeometryRecompute = true;
                }
            }
        }

        private void MarkObstaclesInBoundsForRecompute(Rect bounds, int islandId)
        {
            for (int i = 0; i < _obstacles.Count; i++)
            {
                ObstacleEntry entry = _obstacles[i];
                if (entry.NeedsGeometryRecompute)
                {
                    continue;
                }

                if (RectOverlapsInclusive(entry.ExpandedBounds, bounds)
                    || ContainsIslandRef(entry.AffectedEdges, islandId)
                    || ContainsIslandRef(entry.AffectedSubspans, islandId))
                {
                    entry.NeedsGeometryRecompute = true;
                }
            }
        }

        private void ReindexGlobalNodeOffsets()
        {
            int offset = 0;
            for (int i = 0; i < _islands.Count; i++)
            {
                NavigationIsland island = _islands[i].Island;
                island.SetGlobalNodeOffset(offset);
                offset += island.NodeCount;
            }

            _baseNodeCount = offset;
        }

        private int AllocateIslandId(SurfaceMobility mobility, int preferredIslandId)
        {
            if (preferredIslandId >= 0)
            {
                if (TryFindIslandIndex(preferredIslandId, out _))
                {
                    throw new ArgumentException("IslandId " + preferredIslandId + " is already registered.", nameof(preferredIslandId));
                }

                if (preferredIslandId >= _nextDynamicIslandId)
                {
                    _nextDynamicIslandId = preferredIslandId + 1;
                }

                return preferredIslandId;
            }

            if (mobility == SurfaceMobility.Static && !TryFindIslandIndex(NavigationIsland.StaticIslandId, out _))
            {
                return NavigationIsland.StaticIslandId;
            }

            while (TryFindIslandIndex(_nextDynamicIslandId, out _))
            {
                _nextDynamicIslandId++;
            }

            return _nextDynamicIslandId++;
        }

        private int AllocateObstacleId(int preferredObstacleId)
        {
            if (preferredObstacleId >= 0)
            {
                if (TryFindObstacleIndex(preferredObstacleId, out _))
                {
                    throw new ArgumentException("ObstacleId " + preferredObstacleId + " is already registered.", nameof(preferredObstacleId));
                }

                if (preferredObstacleId >= _nextObstacleId)
                {
                    _nextObstacleId = preferredObstacleId + 1;
                }

                return preferredObstacleId;
            }

            while (TryFindObstacleIndex(_nextObstacleId, out _))
            {
                _nextObstacleId++;
            }

            return _nextObstacleId++;
        }

        private bool TryFindIslandIndex(int islandId, out int index)
        {
            for (int i = 0; i < _islands.Count; i++)
            {
                if (_islands[i].Island.IslandId == islandId)
                {
                    index = i;
                    return true;
                }
            }

            index = -1;
            return false;
        }

        private bool TryFindObstacleIndex(int obstacleId, out int index)
        {
            for (int i = 0; i < _obstacles.Count; i++)
            {
                if (_obstacles[i].Current.ObstacleId == obstacleId)
                {
                    index = i;
                    return true;
                }
            }

            index = -1;
            return false;
        }

        private static bool RemoveIslandRefsFromList(List<IslandItemRef> list, int islandId)
        {
            int writeIndex = 0;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].IslandId != islandId)
                {
                    list[writeIndex++] = list[i];
                }
            }

            if (writeIndex == list.Count)
            {
                return false;
            }

            list.RemoveRange(writeIndex, list.Count - writeIndex);
            return true;
        }

        private static bool ContainsIslandRef(List<IslandItemRef> list, int islandId)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].IslandId == islandId)
                {
                    return true;
                }
            }

            return false;
        }

        private static void AddUniqueId(List<int> list, int id)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == id)
                {
                    return;
                }
            }

            list.Add(id);
        }

        private static Rect EncapsulateNonEmpty(Rect a, Rect b)
        {
            bool aEmpty = a.width <= 0f && a.height <= 0f && a.x == 0f && a.y == 0f;
            bool bEmpty = b.width <= 0f && b.height <= 0f && b.x == 0f && b.y == 0f;
            if (aEmpty)
            {
                return b;
            }

            if (bEmpty)
            {
                return a;
            }

            return Rect.MinMaxRect(
                Mathf.Min(a.xMin, b.xMin),
                Mathf.Min(a.yMin, b.yMin),
                Mathf.Max(a.xMax, b.xMax),
                Mathf.Max(a.yMax, b.yMax));
        }

        private static bool RectContainsInclusive(Rect rect, Vector2 point)
        {
            return point.x >= rect.xMin && point.x <= rect.xMax
                && point.y >= rect.yMin && point.y <= rect.yMax;
        }

        private static bool RectOverlapsInclusive(Rect a, Rect b)
        {
            return a.xMax >= b.xMin && a.xMin <= b.xMax
                && a.yMax >= b.yMin && a.yMin <= b.yMax;
        }

        private static float DistancePointToRectSquared(Vector2 point, Rect rect)
        {
            float dx = 0f;
            if (point.x < rect.xMin)
            {
                dx = rect.xMin - point.x;
            }
            else if (point.x > rect.xMax)
            {
                dx = point.x - rect.xMax;
            }

            float dy = 0f;
            if (point.y < rect.yMin)
            {
                dy = rect.yMin - point.y;
            }
            else if (point.y > rect.yMax)
            {
                dy = point.y - rect.yMax;
            }

            return (dx * dx) + (dy * dy);
        }

        private static Vector2 NormalizeGravityOrDefault(Vector2 gravityDirection)
        {
            if (float.IsNaN(gravityDirection.x) || float.IsInfinity(gravityDirection.x)
                || float.IsNaN(gravityDirection.y) || float.IsInfinity(gravityDirection.y))
            {
                return SurfaceOrientationMath.DefaultGravityDirection;
            }

            float lengthSquared = gravityDirection.sqrMagnitude;
            if (lengthSquared <= SurfaceOrientationMath.MinVectorLengthSquared)
            {
                return SurfaceOrientationMath.DefaultGravityDirection;
            }

            return gravityDirection / Mathf.Sqrt(lengthSquared);
        }

        private sealed class IslandEntry
        {
            public NavigationIsland Island { get; }
            public bool IsNewlyRegistered;
            public bool IsMarkedForRemoval;
            public bool HasPendingTransform;
            public IslandTransform2D PendingTransform;
            public bool HasPendingActiveChange;
            public bool PendingActive;
            public bool HasPendingRebuild;
            public SurfaceGraph PendingRebuildGraph;
            public bool HasPendingLinkToggle;

            public IslandEntry(NavigationIsland island)
            {
                Island = island;
                PendingTransform = island.Transform;
                PendingActive = island.IsActive;
            }
        }

        private sealed class ObstacleEntry
        {
            public ObstacleBlocker2D Current;
            public ObstacleBlocker2D PendingDescriptor;
            public Rect ExpandedBounds;
            public bool IsApplied;
            public bool IsNewlyRegistered;
            public bool IsMarkedForRemoval;
            public bool NeedsGeometryRecompute;
            public bool HasPendingGeometryUpdate;
            public bool HasPendingToggle;
            public bool PendingBlocking;
            public readonly List<IslandItemRef> AffectedEdges = new List<IslandItemRef>(8);
            public readonly List<IslandItemRef> AffectedSubspans = new List<IslandItemRef>(4);

            public ObstacleEntry(in ObstacleBlocker2D obstacle)
            {
                Current = obstacle;
                PendingDescriptor = obstacle;
                ExpandedBounds = obstacle.WorldBounds;
                PendingBlocking = obstacle.IsBlocking;
            }
        }

        private readonly struct IslandItemRef
        {
            public int IslandId { get; }
            public int ItemIndex { get; }

            public IslandItemRef(int islandId, int itemIndex)
            {
                IslandId = islandId;
                ItemIndex = itemIndex;
            }
        }
    }
}
