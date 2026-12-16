// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Pooled zero-GC builder for inter-island dynamic bridges, transit anchor nodes, and dynamic CSR adjacency.

using System;
using System.Collections.Generic;
using UnityEngine;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Core.Profiles;

namespace PlatformNavigation2D.Core.Graph
{
    /// <summary>
    /// Internal pooled builder maintaining inter-island <see cref="DynamicBridgeEdge"/> transitions,
    /// transit anchor nodes on receiving subspans, and a flat CSR outgoing-edge index over global node IDs
    /// (see ADR-007 section 3.2).
    /// </summary>
    internal sealed class DynamicBridgeBuilder
    {
        private const float ToleranceEpsilon = 1e-4f;
        private const float DuplicateNodeDistanceEpsilon = 1e-4f;

        private readonly List<InterIslandBridgeSpec> _persistentSpecs = new List<InterIslandBridgeSpec>(32);
        private readonly List<TransitAnchorData> _transitAnchors = new List<TransitAnchorData>(32);
        private readonly List<DynamicBridgeEdge> _scratchEdges = new List<DynamicBridgeEdge>(64);
        private readonly List<int> _anchorSortIndices = new List<int>(32);
        private readonly List<SubspanChainPoint> _chainBuffer = new List<SubspanChainPoint>(16);
        private readonly List<int> _boundaryNodesScratch = new List<int>(32);

        private int[] _nodeEdgeOffsets = new int[1];
        private DynamicBridgeEdge[] _csrEdges = Array.Empty<DynamicBridgeEdge>();
        private int[] _csrWriteCursors = Array.Empty<int>();
        private int _csrEdgeCount;
        private int _csrNodeCount;
        private bool _hasActiveNonMetricEdges;

        /// <summary>
        /// Number of pooled transit anchor nodes currently allocated beyond <c>BaseNodeCount</c>.
        /// </summary>
        public int TransitAnchorCount => _transitAnchors.Count;

        /// <summary>
        /// Total number of directed dynamic edges (inter-island bridges + transit-anchor subspan stitches).
        /// </summary>
        public int EdgeCount => _csrEdgeCount;

        /// <summary>
        /// Indicates whether any currently unblocked dynamic bridge edge is non-metric.
        /// </summary>
        public bool HasActiveNonMetricEdges => _hasActiveNonMetricEdges;

        /// <summary>
        /// Read-only span over all active CSR dynamic edges (0 B GC).
        /// </summary>
        public ReadOnlySpan<DynamicBridgeEdge> Edges =>
            _csrEdgeCount > 0 ? new ReadOnlySpan<DynamicBridgeEdge>(_csrEdges, 0, _csrEdgeCount) : ReadOnlySpan<DynamicBridgeEdge>.Empty;

        /// <summary>
        /// Returns the <see cref="DynamicBridgeEdge"/> at CSR index <paramref name="index"/>.
        /// </summary>
        public DynamicBridgeEdge GetEdge(int index)
        {
            return _csrEdges[index];
        }

        /// <summary>
        /// Retrieves the contiguous CSR outgoing dynamic-edge slice for <paramref name="globalNodeId"/> (0 B GC).
        /// </summary>
        public void GetNodeEdgeRange(int globalNodeId, out int start, out int count)
        {
            if (globalNodeId < 0 || globalNodeId >= _csrNodeCount)
            {
                start = 0;
                count = 0;
                return;
            }

            start = _nodeEdgeOffsets[globalNodeId];
            count = _nodeEdgeOffsets[globalNodeId + 1] - start;
        }

        /// <summary>
        /// Retrieves metadata for the <paramref name="anchorIndex"/>-th transit anchor node.
        /// </summary>
        public TransitAnchorData GetTransitAnchor(int anchorIndex)
        {
            return _transitAnchors[anchorIndex];
        }

        /// <summary>
        /// Estimates the managed memory footprint of this pooled bridge builder in bytes (0 B GC).
        /// </summary>
        public long EstimateMemoryBytes()
        {
            const long BuilderObjectHeaderBytes = 128L;
            const long ArrayHeaderBytes = 24L;
            const long BridgeEdgeStrideBytes = 48L;
            const long SpecStrideBytes = 64L;
            const long AnchorStrideBytes = 44L;

            long csrBytes = (ArrayHeaderBytes * 3L)
                + ((long)_nodeEdgeOffsets.Length * sizeof(int))
                + ((long)_csrWriteCursors.Length * sizeof(int))
                + ((long)_csrEdges.Length * BridgeEdgeStrideBytes);
            long poolBytes = ((long)_persistentSpecs.Capacity * SpecStrideBytes)
                + ((long)_transitAnchors.Capacity * AnchorStrideBytes)
                + ((long)_scratchEdges.Capacity * BridgeEdgeStrideBytes);

            return BuilderObjectHeaderBytes + csrBytes + poolBytes;
        }

        /// <summary>
        /// Clears all persistent bridge specs, transit anchors, and CSR dynamic edges without releasing pools.
        /// </summary>
        public void Clear()
        {
            _persistentSpecs.Clear();
            _transitAnchors.Clear();
            _scratchEdges.Clear();
            _csrEdgeCount = 0;
            _csrNodeCount = 0;
            _hasActiveNonMetricEdges = false;
            if (_nodeEdgeOffsets.Length > 0)
            {
                _nodeEdgeOffsets[0] = 0;
            }
        }

        /// <summary>
        /// Incrementally rebuilds bridges incident to <paramref name="dirtyIslandIds"/> and recompiles
        /// transit anchors and the dynamic CSR adjacency index (0 B GC in steady-state).
        /// </summary>
        /// <param name="world">Owning dynamic navigation world.</param>
        /// <param name="dirtyIslandIds">List of island IDs modified in the current flush batch.</param>
        /// <param name="fullRebuild">When <c>true</c>, discards all cached specs and rebuilds all active pairs.</param>
        /// <param name="affectedBounds">Union world-space bounds of bridges removed or added.</param>
        /// <returns><c>true</c> if the dynamic bridge set or anchor topology changed; otherwise <c>false</c>.</returns>
        public bool RebuildForDirtyIslands(
            DynamicNavigationWorld world,
            List<int> dirtyIslandIds,
            bool fullRebuild,
            out Rect affectedBounds)
        {
            affectedBounds = Rect.zero;
            bool hasBounds = false;

            int previousEdgeCount = _csrEdgeCount;
            ulong previousFingerprint = ComputeEdgesFingerprint();

            if (fullRebuild)
            {
                AccumulateAllSpecBounds(world, ref affectedBounds, ref hasBounds);
                _persistentSpecs.Clear();
                RebuildAllActiveIslandPairs(world);
            }
            else if (dirtyIslandIds.Count > 0)
            {
                RemoveSpecsForDirtyIslands(world, dirtyIslandIds, ref affectedBounds, ref hasBounds);
                RebuildDirtyIslandPairs(world, dirtyIslandIds);
            }

            CompileSpecsToCsr(world);
            AccumulateDirtySpecBounds(world, dirtyIslandIds, fullRebuild, ref affectedBounds, ref hasBounds);

            ulong newFingerprint = ComputeEdgesFingerprint();
            return previousEdgeCount != _csrEdgeCount || previousFingerprint != newFingerprint;
        }

        /// <summary>
        /// Refreshes <see cref="DynamicBridgeEdge.IsBlocked"/> flags for dynamic edges whose world segments
        /// overlap <paramref name="obstacleExpandedBounds"/> without rebuilding topology (strictly 0 B GC).
        /// </summary>
        /// <param name="world">Owning dynamic navigation world.</param>
        /// <param name="obstacleExpandedBounds">Inflated world-space AABB of the changed obstacle.</param>
        /// <returns><c>true</c> if at least one bridge edge changed its blocked state.</returns>
        public bool RefreshObstacleBlockingInBounds(DynamicNavigationWorld world, Rect obstacleExpandedBounds)
        {
            bool anyChanged = false;
            bool anyNonMetric = false;

            for (int i = 0; i < _csrEdgeCount; i++)
            {
                DynamicBridgeEdge edge = _csrEdges[i];
                Vector2 worldFrom = world.GetGlobalNodeWorldPosition(edge.FromGlobalNodeId);
                Vector2 worldTo = world.GetGlobalNodeWorldPosition(edge.ToGlobalNodeId);

                if (SegmentBoundsOverlapRect(worldFrom, worldTo, obstacleExpandedBounds))
                {
                    bool blocked = world.IsSegmentBlockedByActiveObstacleForArea(worldFrom, worldTo, edge.AreaId);
                    if (blocked != edge.IsBlocked)
                    {
                        edge = edge.WithBlocked(blocked);
                        _csrEdges[i] = edge;
                        anyChanged = true;
                    }
                }

                if (!edge.IsBlocked && edge.IsNonMetric)
                {
                    anyNonMetric = true;
                }
            }

            _hasActiveNonMetricEdges = anyNonMetric;
            return anyChanged;
        }

        private void RemoveSpecsForDirtyIslands(
            DynamicNavigationWorld world,
            List<int> dirtyIslandIds,
            ref Rect bounds,
            ref bool hasBounds)
        {
            int writeIndex = 0;
            for (int i = 0; i < _persistentSpecs.Count; i++)
            {
                InterIslandBridgeSpec spec = _persistentSpecs[i];
                bool isDirty = ContainsId(dirtyIslandIds, spec.FromIslandId)
                    || ContainsId(dirtyIslandIds, spec.ToIslandId);

                if (isDirty)
                {
                    AccumulateSpecBounds(world, in spec, ref bounds, ref hasBounds);
                    continue;
                }

                _persistentSpecs[writeIndex++] = spec;
            }

            if (writeIndex < _persistentSpecs.Count)
            {
                _persistentSpecs.RemoveRange(writeIndex, _persistentSpecs.Count - writeIndex);
            }
        }

        private void RebuildAllActiveIslandPairs(DynamicNavigationWorld world)
        {
            int islandCount = world.IslandCount;
            float padding = world.BridgeConfig.BroadphasePadding;

            for (int i = 0; i < islandCount; i++)
            {
                NavigationIsland islandA = world.GetIslandAt(i);
                if (!islandA.IsActive || islandA.SubspanCount == 0)
                {
                    continue;
                }

                Rect paddedA = InflateRect(islandA.WorldBounds, padding);
                for (int j = i + 1; j < islandCount; j++)
                {
                    NavigationIsland islandB = world.GetIslandAt(j);
                    if (!islandB.IsActive || islandB.SubspanCount == 0)
                    {
                        continue;
                    }

                    if (!RectOverlapsInclusive(paddedA, islandB.WorldBounds))
                    {
                        continue;
                    }

                    GeneratePairSpecs(world, islandA, islandB);
                }
            }
        }

        private void RebuildDirtyIslandPairs(DynamicNavigationWorld world, List<int> dirtyIslandIds)
        {
            int islandCount = world.IslandCount;
            float padding = world.BridgeConfig.BroadphasePadding;

            for (int d = 0; d < dirtyIslandIds.Count; d++)
            {
                if (!world.TryGetIsland(dirtyIslandIds[d], out NavigationIsland islandA)
                    || !islandA.IsActive
                    || islandA.SubspanCount == 0)
                {
                    continue;
                }

                Rect paddedA = InflateRect(islandA.WorldBounds, padding);
                for (int j = 0; j < islandCount; j++)
                {
                    NavigationIsland islandB = world.GetIslandAt(j);
                    if (islandB.IslandId == islandA.IslandId || !islandB.IsActive || islandB.SubspanCount == 0)
                    {
                        continue;
                    }

                    // Process each dirty-dirty pair exactly once in deterministic ID order.
                    if (ContainsId(dirtyIslandIds, islandB.IslandId) && islandB.IslandId < islandA.IslandId)
                    {
                        continue;
                    }

                    if (!RectOverlapsInclusive(paddedA, islandB.WorldBounds))
                    {
                        continue;
                    }

                    GeneratePairSpecs(world, islandA, islandB);
                }
            }
        }

        private void GeneratePairSpecs(
            DynamicNavigationWorld world,
            NavigationIsland islandA,
            NavigationIsland islandB)
        {
            GenerateDirectedSpecs(world, islandA, islandB);
            GenerateDirectedSpecs(world, islandB, islandA);
        }

        private void GenerateDirectedSpecs(
            DynamicNavigationWorld world,
            NavigationIsland fromIsland,
            NavigationIsland toIsland)
        {
            DynamicBridgeConfig config = world.BridgeConfig;
            float maxStepHeight = config.ResolveMaxStepHeight(world.Profile.MaxStepHeight);
            float maxVertical = config.AllowAutoDropBridges
                ? Mathf.Max(maxStepHeight, config.MaxAutoDropHeight)
                : maxStepHeight;
            float maxSearchRadius = Mathf.Sqrt(
                (config.MaxHorizontalGap * config.MaxHorizontalGap) + (maxVertical * maxVertical)) + 0.05f;

            Rect expandedToBounds = InflateRect(toIsland.WorldBounds, maxSearchRadius);
            Vector2 up = -world.GravityDirection;
            Vector2 right = new Vector2(-up.y, up.x);

            CollectValidBoundaryNodes(fromIsland, _boundaryNodesScratch);
            SurfaceNode[] fromNodes = fromIsland.LocalGraph.RawNodes;
            IslandTransform2D fromTransform = fromIsland.Transform;

            for (int i = 0; i < _boundaryNodesScratch.Count; i++)
            {
                int fromLocalNodeId = _boundaryNodesScratch[i];
                SurfaceNode fromNode = fromNodes[fromLocalNodeId];
                Vector2 worldFrom = fromTransform.LocalToWorldPoint(fromNode.Position);

                if (!RectContainsInclusive(expandedToBounds, worldFrom))
                {
                    continue;
                }

                // Ignore obstacles during bridge discovery so a closed dock door keeps the bridge
                // registered with IsBlocked = true and unlocks in 0 B GC when opened.
                if (!toIsland.TryFindNearestSurfacePointWorld(
                        worldFrom,
                        maxSearchRadius,
                        AgentProfile.AllAreasMask,
                        out WorldSurfacePoint hitTo,
                        obstacleWorld: null))
                {
                    continue;
                }

                Vector2 delta = hitTo.WorldPosition - worldFrom;
                float verticalDelta = Vector2.Dot(delta, up);
                float absVertical = Mathf.Abs(verticalDelta);
                float horizontalGap = Mathf.Abs(Vector2.Dot(delta, right));

                if (horizontalGap > config.MaxHorizontalGap + ToleranceEpsilon)
                {
                    continue;
                }

                TraversalKind kind;
                bool isOneWay;
                uint capabilityMask;

                if (absVertical <= config.WalkMaxVerticalDelta + ToleranceEpsilon)
                {
                    kind = TraversalKind.Walk;
                    isOneWay = false;
                    capabilityMask = 0u;
                }
                else if (absVertical <= maxStepHeight + ToleranceEpsilon)
                {
                    kind = TraversalKind.Step;
                    isOneWay = false;
                    capabilityMask = 0u;
                }
                else if (config.AllowAutoDropBridges
                    && verticalDelta < 0f
                    && absVertical <= config.MaxAutoDropHeight + ToleranceEpsilon)
                {
                    kind = TraversalKind.Drop;
                    isOneWay = true;
                    capabilityMask = (uint)TraversalCapabilities.Drop;
                }
                else
                {
                    continue;
                }

                int reusedToLocalNodeId = TryFindReusedLocalNode(
                    toIsland,
                    hitTo.LocalPoint.SubspanId,
                    hitTo.LocalPoint.Position,
                    config.NodeReuseEpsilon);

                var spec = new InterIslandBridgeSpec(
                    fromIsland.IslandId,
                    fromLocalNodeId,
                    fromNode.AreaId,
                    toIsland.IslandId,
                    reusedToLocalNodeId,
                    hitTo.LocalPoint.SpanId,
                    hitTo.LocalPoint.SubspanId,
                    hitTo.LocalPoint.ParametricT,
                    hitTo.LocalPoint.Position,
                    hitTo.LocalPoint.OutwardNormal,
                    hitTo.LocalPoint.AreaId,
                    kind,
                    costMultiplier: 1f,
                    capabilityMask,
                    isOneWay,
                    isNonMetric: false);

                if (!ContainsEquivalentSpec(in spec))
                {
                    _persistentSpecs.Add(spec);
                }
            }
        }

        private void CompileSpecsToCsr(DynamicNavigationWorld world)
        {
            _transitAnchors.Clear();
            _scratchEdges.Clear();

            int baseNodeCount = world.BaseNodeCount;
            float reuseEpsilonSquared = world.BridgeConfig.NodeReuseEpsilon * world.BridgeConfig.NodeReuseEpsilon;

            for (int i = 0; i < _persistentSpecs.Count; i++)
            {
                InterIslandBridgeSpec spec = _persistentSpecs[i];
                if (!world.TryGetIsland(spec.FromIslandId, out NavigationIsland fromIsland) || !fromIsland.IsActive
                    || !world.TryGetIsland(spec.ToIslandId, out NavigationIsland toIsland) || !toIsland.IsActive)
                {
                    continue;
                }

                int fromGlobal = fromIsland.GlobalNodeOffset + spec.FromLocalNodeId;
                Vector2 worldFrom = fromIsland.Transform.LocalToWorldPoint(
                    fromIsland.LocalGraph.RawNodes[spec.FromLocalNodeId].Position);

                int toGlobal;
                int toLocalNodeId;
                Vector2 worldTo;

                if (spec.ToLocalNodeId >= 0)
                {
                    toLocalNodeId = spec.ToLocalNodeId;
                    toGlobal = toIsland.GlobalNodeOffset + toLocalNodeId;
                    worldTo = toIsland.Transform.LocalToWorldPoint(
                        toIsland.LocalGraph.RawNodes[toLocalNodeId].Position);
                }
                else
                {
                    toLocalNodeId = SurfaceNode.InvalidId;
                    int anchorIndex = FindOrAddTransitAnchor(
                        spec.ToIslandId,
                        spec.ToSpanId,
                        spec.ToSubspanId,
                        spec.ToParametricT,
                        spec.ToLocalPosition,
                        spec.ToLocalNormal,
                        spec.ToAreaId,
                        reuseEpsilonSquared);
                    toGlobal = baseNodeCount + anchorIndex;
                    worldTo = toIsland.Transform.LocalToWorldPoint(_transitAnchors[anchorIndex].LocalPosition);
                }

                float distance = Vector2.Distance(worldFrom, worldTo);
                bool forwardBlocked = world.IsSegmentBlockedByActiveObstacleForArea(worldFrom, worldTo, spec.ToAreaId);

                _scratchEdges.Add(new DynamicBridgeEdge(
                    _scratchEdges.Count,
                    spec.FromIslandId,
                    spec.FromLocalNodeId,
                    fromGlobal,
                    spec.ToIslandId,
                    toLocalNodeId,
                    toGlobal,
                    spec.Kind,
                    distance,
                    spec.CostMultiplier,
                    spec.ToAreaId,
                    spec.CapabilityMask,
                    spec.IsOneWay,
                    spec.IsNonMetric,
                    forwardBlocked));

                if (!spec.IsOneWay)
                {
                    bool reverseBlocked = world.IsSegmentBlockedByActiveObstacleForArea(worldTo, worldFrom, spec.FromAreaId);
                    _scratchEdges.Add(new DynamicBridgeEdge(
                        _scratchEdges.Count,
                        spec.ToIslandId,
                        toLocalNodeId,
                        toGlobal,
                        spec.FromIslandId,
                        spec.FromLocalNodeId,
                        fromGlobal,
                        spec.Kind,
                        distance,
                        spec.CostMultiplier,
                        spec.FromAreaId,
                        spec.CapabilityMask,
                        false,
                        spec.IsNonMetric,
                        reverseBlocked));
                }
            }

            EmitTransitAnchorStitchEdges(world, baseNodeCount);
            BuildCsrAdjacency(baseNodeCount + _transitAnchors.Count);
        }

        private void EmitTransitAnchorStitchEdges(DynamicNavigationWorld world, int baseNodeCount)
        {
            int anchorCount = _transitAnchors.Count;
            if (anchorCount == 0)
            {
                return;
            }

            _anchorSortIndices.Clear();
            for (int i = 0; i < anchorCount; i++)
            {
                _anchorSortIndices.Add(i);
            }

            SortAnchorIndicesBySubspanAndT();

            int cursor = 0;
            while (cursor < anchorCount)
            {
                TransitAnchorData first = _transitAnchors[_anchorSortIndices[cursor]];
                int groupEnd = cursor + 1;
                while (groupEnd < anchorCount)
                {
                    TransitAnchorData next = _transitAnchors[_anchorSortIndices[groupEnd]];
                    if (next.IslandId != first.IslandId || next.SubspanId != first.SubspanId)
                    {
                        break;
                    }

                    groupEnd++;
                }

                if (world.TryGetIsland(first.IslandId, out NavigationIsland island) && island.IsActive)
                {
                    StitchSubspanAnchorGroup(world, island, first.SubspanId, baseNodeCount, cursor, groupEnd);
                }

                cursor = groupEnd;
            }
        }

        private void StitchSubspanAnchorGroup(
            DynamicNavigationWorld world,
            NavigationIsland island,
            int subspanId,
            int baseNodeCount,
            int groupStart,
            int groupEnd)
        {
            _chainBuffer.Clear();
            SurfaceGraph graph = island.LocalGraph;
            WalkableSubspan subspan = graph.RawSubspans[subspanId];
            SurfaceNode[] nodes = graph.RawNodes;

            CollectBaseNodesAlongSubspan(island, subspan, _chainBuffer);

            for (int i = groupStart; i < groupEnd; i++)
            {
                int anchorIndex = _anchorSortIndices[i];
                TransitAnchorData anchor = _transitAnchors[anchorIndex];
                _chainBuffer.Add(new SubspanChainPoint(
                    baseNodeCount + anchorIndex,
                    SurfaceNode.InvalidId,
                    anchor.ParametricT,
                    anchor.LocalPosition,
                    isTransitAnchor: true));
            }

            SortChainPointsByT(_chainBuffer);

            IslandTransform2D transform = island.Transform;
            byte areaId = subspan.AreaId;

            for (int i = 0; i < _chainBuffer.Count - 1; i++)
            {
                SubspanChainPoint left = _chainBuffer[i];
                SubspanChainPoint right = _chainBuffer[i + 1];

                // Two adjacent base nodes are already linked by the static CSR Walk edges.
                if (!left.IsTransitAnchor && !right.IsTransitAnchor)
                {
                    continue;
                }

                Vector2 worldLeft = transform.LocalToWorldPoint(left.LocalPosition);
                Vector2 worldRight = transform.LocalToWorldPoint(right.LocalPosition);
                float distance = Vector2.Distance(worldLeft, worldRight);
                bool isBlocked = world.IsSegmentBlockedByActiveObstacleForArea(worldLeft, worldRight, areaId);

                _scratchEdges.Add(new DynamicBridgeEdge(
                    _scratchEdges.Count,
                    island.IslandId,
                    left.LocalNodeId,
                    left.GlobalNodeId,
                    island.IslandId,
                    right.LocalNodeId,
                    right.GlobalNodeId,
                    TraversalKind.Walk,
                    distance,
                    costMultiplier: 1f,
                    areaId,
                    capabilityMask: 0u,
                    isOneWay: false,
                    isNonMetric: false,
                    isBlocked));

                _scratchEdges.Add(new DynamicBridgeEdge(
                    _scratchEdges.Count,
                    island.IslandId,
                    right.LocalNodeId,
                    right.GlobalNodeId,
                    island.IslandId,
                    left.LocalNodeId,
                    left.GlobalNodeId,
                    TraversalKind.Walk,
                    distance,
                    costMultiplier: 1f,
                    areaId,
                    capabilityMask: 0u,
                    isOneWay: false,
                    isNonMetric: false,
                    isBlocked));
            }
        }

        private void BuildCsrAdjacency(int totalNodeCount)
        {
            _csrNodeCount = totalNodeCount;
            _csrEdgeCount = _scratchEdges.Count;
            _hasActiveNonMetricEdges = false;

            EnsureOffsetCapacity(totalNodeCount + 1);
            Array.Clear(_nodeEdgeOffsets, 0, totalNodeCount + 1);

            for (int i = 0; i < _csrEdgeCount; i++)
            {
                int fromGlobal = _scratchEdges[i].FromGlobalNodeId;
                if (fromGlobal >= 0 && fromGlobal < totalNodeCount)
                {
                    _nodeEdgeOffsets[fromGlobal + 1]++;
                }
            }

            int runningOffset = 0;
            for (int n = 0; n < totalNodeCount; n++)
            {
                int count = _nodeEdgeOffsets[n + 1];
                _nodeEdgeOffsets[n] = runningOffset;
                runningOffset += count;
            }

            _nodeEdgeOffsets[totalNodeCount] = runningOffset;

            EnsureEdgeCapacity(_csrEdgeCount);
            EnsureCursorCapacity(totalNodeCount);
            Array.Copy(_nodeEdgeOffsets, _csrWriteCursors, totalNodeCount);

            for (int i = 0; i < _csrEdgeCount; i++)
            {
                DynamicBridgeEdge edge = _scratchEdges[i];
                int fromGlobal = edge.FromGlobalNodeId;
                if (fromGlobal < 0 || fromGlobal >= totalNodeCount)
                {
                    continue;
                }

                int slot = _csrWriteCursors[fromGlobal]++;
                _csrEdges[slot] = new DynamicBridgeEdge(
                    slot,
                    edge.FromIslandId,
                    edge.FromLocalNodeId,
                    edge.FromGlobalNodeId,
                    edge.ToIslandId,
                    edge.ToLocalNodeId,
                    edge.ToGlobalNodeId,
                    edge.Kind,
                    edge.BaseDistance,
                    edge.CostMultiplier,
                    edge.AreaId,
                    edge.CapabilityMask,
                    edge.IsOneWay,
                    edge.IsNonMetric,
                    edge.IsBlocked);

                if (!edge.IsBlocked && edge.IsNonMetric)
                {
                    _hasActiveNonMetricEdges = true;
                }
            }
        }

        private int FindOrAddTransitAnchor(
            int islandId,
            int spanId,
            int subspanId,
            float parametricT,
            Vector2 localPosition,
            Vector2 localNormal,
            byte areaId,
            float reuseEpsilonSquared)
        {
            for (int i = 0; i < _transitAnchors.Count; i++)
            {
                TransitAnchorData existing = _transitAnchors[i];
                if (existing.IslandId == islandId
                    && existing.SubspanId == subspanId
                    && (existing.LocalPosition - localPosition).sqrMagnitude <= reuseEpsilonSquared)
                {
                    return i;
                }
            }

            int index = _transitAnchors.Count;
            _transitAnchors.Add(new TransitAnchorData(
                islandId,
                spanId,
                subspanId,
                parametricT,
                localPosition,
                localNormal,
                areaId));
            return index;
        }

        private bool ContainsEquivalentSpec(in InterIslandBridgeSpec candidate)
        {
            for (int i = 0; i < _persistentSpecs.Count; i++)
            {
                InterIslandBridgeSpec existing = _persistentSpecs[i];
                bool sameForward = existing.FromIslandId == candidate.FromIslandId
                    && existing.FromLocalNodeId == candidate.FromLocalNodeId
                    && existing.ToIslandId == candidate.ToIslandId
                    && existing.ToSubspanId == candidate.ToSubspanId
                    && existing.Kind == candidate.Kind
                    && ((existing.ToLocalNodeId >= 0 && existing.ToLocalNodeId == candidate.ToLocalNodeId)
                        || (existing.ToLocalNodeId < 0 && candidate.ToLocalNodeId < 0
                            && (existing.ToLocalPosition - candidate.ToLocalPosition).sqrMagnitude <= DuplicateNodeDistanceEpsilon));

                if (sameForward)
                {
                    return true;
                }

                // Avoid duplicate opposite-direction bidirectional specs between the exact same two local nodes.
                bool sameReverseBidirectional = !existing.IsOneWay && !candidate.IsOneWay
                    && existing.Kind == candidate.Kind
                    && existing.ToLocalNodeId >= 0 && candidate.ToLocalNodeId >= 0
                    && existing.FromIslandId == candidate.ToIslandId
                    && existing.FromLocalNodeId == candidate.ToLocalNodeId
                    && existing.ToIslandId == candidate.FromIslandId
                    && existing.ToLocalNodeId == candidate.FromLocalNodeId;

                if (sameReverseBidirectional)
                {
                    return true;
                }
            }

            return false;
        }

        private void SortAnchorIndicesBySubspanAndT()
        {
            for (int i = 1; i < _anchorSortIndices.Count; i++)
            {
                int key = _anchorSortIndices[i];
                TransitAnchorData keyData = _transitAnchors[key];
                int j = i - 1;

                while (j >= 0 && CompareAnchors(_transitAnchors[_anchorSortIndices[j]], keyData) > 0)
                {
                    _anchorSortIndices[j + 1] = _anchorSortIndices[j];
                    j--;
                }

                _anchorSortIndices[j + 1] = key;
            }
        }

        private static int CompareAnchors(in TransitAnchorData a, in TransitAnchorData b)
        {
            int cmp = a.IslandId.CompareTo(b.IslandId);
            if (cmp != 0)
            {
                return cmp;
            }

            cmp = a.SubspanId.CompareTo(b.SubspanId);
            if (cmp != 0)
            {
                return cmp;
            }

            return a.ParametricT.CompareTo(b.ParametricT);
        }

        private static void CollectBaseNodesAlongSubspan(
            NavigationIsland island,
            in WalkableSubspan subspan,
            List<SubspanChainPoint> destination)
        {
            SurfaceGraph graph = island.LocalGraph;
            SurfaceNode[] nodes = graph.RawNodes;
            GraphEdge[] edges = graph.RawEdges;
            int offset = island.GlobalNodeOffset;

            int current = subspan.StartNodeId;
            int safety = 0;
            int maxSteps = nodes.Length;

            while (current >= 0 && safety <= maxSteps)
            {
                safety++;
                SurfaceNode node = nodes[current];
                destination.Add(new SubspanChainPoint(
                    offset + current,
                    current,
                    node.ParametricT,
                    node.Position,
                    isTransitAnchor: false));

                if (current == subspan.EndNodeId)
                {
                    break;
                }

                int nextNodeId = SurfaceNode.InvalidId;
                float bestNextT = float.MaxValue;
                graph.GetNodeEdgeRange(current, out int edgeStart, out int edgeCount);

                for (int i = 0; i < edgeCount; i++)
                {
                    GraphEdge edge = edges[edgeStart + i];
                    if (edge.Kind != TraversalKind.Walk || edge.SpanId != subspan.SpanId || edge.LinkId >= 0)
                    {
                        continue;
                    }

                    SurfaceNode candidate = nodes[edge.ToNodeId];
                    if (candidate.SubspanId != subspan.Id || candidate.ParametricT <= node.ParametricT)
                    {
                        continue;
                    }

                    if (candidate.ParametricT < bestNextT)
                    {
                        bestNextT = candidate.ParametricT;
                        nextNodeId = candidate.Id;
                    }
                }

                if (nextNodeId < 0)
                {
                    if (subspan.EndNodeId != current)
                    {
                        SurfaceNode endNode = nodes[subspan.EndNodeId];
                        destination.Add(new SubspanChainPoint(
                            offset + subspan.EndNodeId,
                            subspan.EndNodeId,
                            endNode.ParametricT,
                            endNode.Position,
                            isTransitAnchor: false));
                    }

                    break;
                }

                current = nextNodeId;
            }
        }

        private static void SortChainPointsByT(List<SubspanChainPoint> points)
        {
            for (int i = 1; i < points.Count; i++)
            {
                SubspanChainPoint key = points[i];
                int j = i - 1;
                while (j >= 0 && points[j].ParametricT > key.ParametricT)
                {
                    points[j + 1] = points[j];
                    j--;
                }

                points[j + 1] = key;
            }
        }

        private static void CollectValidBoundaryNodes(NavigationIsland island, List<int> destination)
        {
            destination.Clear();
            SurfaceGraph graph = island.LocalGraph;
            WalkableSubspan[] subspans = graph.RawSubspans;

            for (int s = 0; s < subspans.Length; s++)
            {
                if (!island.IsSubspanRotationValid(s))
                {
                    continue;
                }

                WalkableSubspan subspan = subspans[s];
                AddUniqueNodeId(destination, subspan.StartNodeId);
                if (subspan.EndNodeId != subspan.StartNodeId)
                {
                    AddUniqueNodeId(destination, subspan.EndNodeId);
                }
            }
        }

        private static void AddUniqueNodeId(List<int> list, int nodeId)
        {
            if (nodeId < 0)
            {
                return;
            }

            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == nodeId)
                {
                    return;
                }
            }

            list.Add(nodeId);
        }

        private static int TryFindReusedLocalNode(
            NavigationIsland island,
            int subspanId,
            Vector2 localPoint,
            float reuseEpsilon)
        {
            float epsilonSquared = reuseEpsilon * reuseEpsilon;
            SurfaceGraph graph = island.LocalGraph;
            WalkableSubspan subspan = graph.RawSubspans[subspanId];
            SurfaceNode[] nodes = graph.RawNodes;

            int bestNodeId = SurfaceNode.InvalidId;
            float bestDistSq = epsilonSquared;

            int startId = subspan.StartNodeId;
            float startDistSq = (nodes[startId].Position - localPoint).sqrMagnitude;
            if (startDistSq <= bestDistSq)
            {
                bestDistSq = startDistSq;
                bestNodeId = startId;
            }

            int endId = subspan.EndNodeId;
            if (endId != startId)
            {
                float endDistSq = (nodes[endId].Position - localPoint).sqrMagnitude;
                if (endDistSq < bestDistSq)
                {
                    bestNodeId = endId;
                }
            }

            return bestNodeId;
        }

        private ulong ComputeEdgesFingerprint()
        {
            ulong hash = 14695981039346656037UL;
            for (int i = 0; i < _csrEdgeCount; i++)
            {
                DynamicBridgeEdge e = _csrEdges[i];
                hash = MixHash(hash, (ulong)(uint)e.FromGlobalNodeId);
                hash = MixHash(hash, (ulong)(uint)e.ToGlobalNodeId);
                hash = MixHash(hash, (ulong)(uint)e.Kind);
                hash = MixHash(hash, (ulong)(uint)BitConverter.SingleToInt32Bits(e.BaseDistance));
                hash = MixHash(hash, e.IsBlocked ? 1UL : 0UL);
            }

            return hash;
        }

        private static ulong MixHash(ulong hash, ulong value)
        {
            hash ^= value;
            hash *= 1099511628211UL;
            return hash;
        }

        private void AccumulateAllSpecBounds(DynamicNavigationWorld world, ref Rect bounds, ref bool hasBounds)
        {
            for (int i = 0; i < _persistentSpecs.Count; i++)
            {
                InterIslandBridgeSpec spec = _persistentSpecs[i];
                AccumulateSpecBounds(world, in spec, ref bounds, ref hasBounds);
            }
        }

        private void AccumulateDirtySpecBounds(
            DynamicNavigationWorld world,
            List<int> dirtyIslandIds,
            bool fullRebuild,
            ref Rect bounds,
            ref bool hasBounds)
        {
            for (int i = 0; i < _persistentSpecs.Count; i++)
            {
                InterIslandBridgeSpec spec = _persistentSpecs[i];
                if (!fullRebuild
                    && !ContainsId(dirtyIslandIds, spec.FromIslandId)
                    && !ContainsId(dirtyIslandIds, spec.ToIslandId))
                {
                    continue;
                }

                AccumulateSpecBounds(world, in spec, ref bounds, ref hasBounds);
            }
        }

        private static void AccumulateSpecBounds(
            DynamicNavigationWorld world,
            in InterIslandBridgeSpec spec,
            ref Rect bounds,
            ref bool hasBounds)
        {
            if (world.TryGetIsland(spec.FromIslandId, out NavigationIsland fromIsland))
            {
                EncapsulateRect(ref bounds, ref hasBounds, fromIsland.WorldBounds);
            }

            if (world.TryGetIsland(spec.ToIslandId, out NavigationIsland toIsland))
            {
                EncapsulateRect(ref bounds, ref hasBounds, toIsland.WorldBounds);
            }
        }

        private void EnsureOffsetCapacity(int requiredLength)
        {
            if (_nodeEdgeOffsets.Length >= requiredLength)
            {
                return;
            }

            int nextSize = _nodeEdgeOffsets.Length > 0 ? _nodeEdgeOffsets.Length : 16;
            while (nextSize < requiredLength)
            {
                nextSize *= 2;
            }

            _nodeEdgeOffsets = new int[nextSize];
        }

        private void EnsureCursorCapacity(int requiredLength)
        {
            if (_csrWriteCursors.Length >= requiredLength)
            {
                return;
            }

            int nextSize = _csrWriteCursors.Length > 0 ? _csrWriteCursors.Length : 16;
            while (nextSize < requiredLength)
            {
                nextSize *= 2;
            }

            _csrWriteCursors = new int[nextSize];
        }

        private void EnsureEdgeCapacity(int requiredLength)
        {
            if (_csrEdges.Length >= requiredLength)
            {
                return;
            }

            int nextSize = _csrEdges.Length > 0 ? _csrEdges.Length : 32;
            while (nextSize < requiredLength)
            {
                nextSize *= 2;
            }

            _csrEdges = new DynamicBridgeEdge[nextSize];
        }

        private static bool ContainsId(List<int> ids, int id)
        {
            for (int i = 0; i < ids.Count; i++)
            {
                if (ids[i] == id)
                {
                    return true;
                }
            }

            return false;
        }

        private static Rect InflateRect(Rect rect, float padding)
        {
            return Rect.MinMaxRect(
                rect.xMin - padding,
                rect.yMin - padding,
                rect.xMax + padding,
                rect.yMax + padding);
        }

        private static void EncapsulateRect(ref Rect target, ref bool hasBounds, Rect addition)
        {
            if (!hasBounds)
            {
                target = addition;
                hasBounds = true;
                return;
            }

            target = Rect.MinMaxRect(
                Mathf.Min(target.xMin, addition.xMin),
                Mathf.Min(target.yMin, addition.yMin),
                Mathf.Max(target.xMax, addition.xMax),
                Mathf.Max(target.yMax, addition.yMax));
        }

        private static bool SegmentBoundsOverlapRect(Vector2 a, Vector2 b, Rect rect)
        {
            float minX = a.x < b.x ? a.x : b.x;
            float maxX = a.x > b.x ? a.x : b.x;
            float minY = a.y < b.y ? a.y : b.y;
            float maxY = a.y > b.y ? a.y : b.y;
            return maxX >= rect.xMin && minX <= rect.xMax && maxY >= rect.yMin && minY <= rect.yMax;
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

        internal readonly struct TransitAnchorData
        {
            public int IslandId { get; }
            public int SpanId { get; }
            public int SubspanId { get; }
            public float ParametricT { get; }
            public Vector2 LocalPosition { get; }
            public Vector2 LocalNormal { get; }
            public byte AreaId { get; }

            public TransitAnchorData(
                int islandId,
                int spanId,
                int subspanId,
                float parametricT,
                Vector2 localPosition,
                Vector2 localNormal,
                byte areaId)
            {
                IslandId = islandId;
                SpanId = spanId;
                SubspanId = subspanId;
                ParametricT = parametricT;
                LocalPosition = localPosition;
                LocalNormal = localNormal;
                AreaId = areaId;
            }
        }

        private readonly struct InterIslandBridgeSpec
        {
            public int FromIslandId { get; }
            public int FromLocalNodeId { get; }
            public byte FromAreaId { get; }
            public int ToIslandId { get; }
            public int ToLocalNodeId { get; }
            public int ToSpanId { get; }
            public int ToSubspanId { get; }
            public float ToParametricT { get; }
            public Vector2 ToLocalPosition { get; }
            public Vector2 ToLocalNormal { get; }
            public byte ToAreaId { get; }
            public TraversalKind Kind { get; }
            public float CostMultiplier { get; }
            public uint CapabilityMask { get; }
            public bool IsOneWay { get; }
            public bool IsNonMetric { get; }

            public InterIslandBridgeSpec(
                int fromIslandId,
                int fromLocalNodeId,
                byte fromAreaId,
                int toIslandId,
                int toLocalNodeId,
                int toSpanId,
                int toSubspanId,
                float toParametricT,
                Vector2 toLocalPosition,
                Vector2 toLocalNormal,
                byte toAreaId,
                TraversalKind kind,
                float costMultiplier,
                uint capabilityMask,
                bool isOneWay,
                bool isNonMetric)
            {
                FromIslandId = fromIslandId;
                FromLocalNodeId = fromLocalNodeId;
                FromAreaId = fromAreaId;
                ToIslandId = toIslandId;
                ToLocalNodeId = toLocalNodeId;
                ToSpanId = toSpanId;
                ToSubspanId = toSubspanId;
                ToParametricT = toParametricT;
                ToLocalPosition = toLocalPosition;
                ToLocalNormal = toLocalNormal;
                ToAreaId = toAreaId;
                Kind = kind;
                CostMultiplier = costMultiplier;
                CapabilityMask = capabilityMask;
                IsOneWay = isOneWay;
                IsNonMetric = isNonMetric;
            }
        }

        private readonly struct SubspanChainPoint
        {
            public int GlobalNodeId { get; }
            public int LocalNodeId { get; }
            public float ParametricT { get; }
            public Vector2 LocalPosition { get; }
            public bool IsTransitAnchor { get; }

            public SubspanChainPoint(
                int globalNodeId,
                int localNodeId,
                float parametricT,
                Vector2 localPosition,
                bool isTransitAnchor)
            {
                GlobalNodeId = globalNodeId;
                LocalNodeId = localNodeId;
                ParametricT = parametricT;
                LocalPosition = localPosition;
                IsTransitAnchor = isTransitAnchor;
            }
        }
    }
}
