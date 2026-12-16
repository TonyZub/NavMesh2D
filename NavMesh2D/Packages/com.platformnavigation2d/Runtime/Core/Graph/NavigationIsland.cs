// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Runtime instance of a static or rigid dynamic navigation island with per-instance blocking state.

using System;
using UnityEngine;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Core.Profiles;

namespace PlatformNavigation2D.Core.Graph
{
    /// <summary>
    /// Runtime navigation island wrapping a potentially shared immutable <see cref="SurfaceGraph"/> together
    /// with per-instance <see cref="IslandTransform2D"/>, activation flag, obstacle block counters, and
    /// gravity-relative slope validity under rotation (see ADR-007 section 3.1.3).
    /// </summary>
    public sealed class NavigationIsland
    {
        /// <summary>
        /// Canonical island identifier for the primary static navigation surface (<c>0</c>).
        /// </summary>
        public const int StaticIslandId = 0;

        /// <summary>
        /// Sentinel identifier representing an invalid or absent navigation island (<c>-1</c>).
        /// </summary>
        public const int InvalidId = -1;

        /// <summary>
        /// Rotation threshold in radians (~1 deg) above which subspan inclination validity is re-evaluated
        /// against world gravity without rebuilding the local CSR graph (ADR-007 section 3.1.3).
        /// </summary>
        public const float RotationOverrideThresholdRadians = 0.0175f;

        private SurfaceGraph _localGraph;
        private IslandTransform2D _transform;
        private Rect _worldBounds;
        private bool _isActive;
        private int _globalNodeOffset;

        private ushort[] _edgeBlockCounts;
        private ushort[] _subspanBlockCounts;
        private bool[] _subspanRotationValid;
        private bool _hasRotationOverride;

        private bool[] _linkEnabledOverrides;
        private bool _hasLinkOverrides;
        private int _overrideActiveNonMetricLinkCount;

        /// <summary>
        /// Unique island identifier within its owning <see cref="DynamicNavigationWorld"/>.
        /// </summary>
        public int IslandId { get; }

        /// <summary>
        /// Originating component or object source identifier (for example <c>NavigationSurface2D.GetInstanceID()</c>).
        /// </summary>
        public int SourceId { get; }

        /// <summary>
        /// Coordinate space and runtime mobility mode of this island.
        /// </summary>
        public SurfaceMobility Mobility { get; }

        /// <summary>
        /// Immutable local-space (or world-space for <see cref="SurfaceMobility.Static"/>) <see cref="SurfaceGraph"/>,
        /// safely shareable across multiple prefab instances.
        /// </summary>
        public SurfaceGraph LocalGraph => _localGraph;

        /// <summary>
        /// Current rigid 2D transform mapping island-local coordinates to world space.
        /// </summary>
        public IslandTransform2D Transform => _transform;

        /// <summary>
        /// Current tight world-space bounding box of this island's walkable geometry.
        /// </summary>
        public Rect WorldBounds => _worldBounds;

        /// <summary>
        /// Indicates whether this island is currently active and eligible for queries and pathfinding.
        /// </summary>
        public bool IsActive => _isActive;

        /// <summary>
        /// Starting global node index assigned to this island inside <see cref="DynamicNavigationWorld"/>.
        /// </summary>
        public int GlobalNodeOffset => _globalNodeOffset;

        /// <summary>
        /// Number of local routing nodes in <see cref="LocalGraph"/>.
        /// </summary>
        public int NodeCount => _localGraph != null ? _localGraph.NodeCount : 0;

        /// <summary>
        /// Number of local directed edges in <see cref="LocalGraph"/>.
        /// </summary>
        public int EdgeCount => _localGraph != null ? _localGraph.EdgeCount : 0;

        /// <summary>
        /// Number of local walkable subspans in <see cref="LocalGraph"/>.
        /// </summary>
        public int SubspanCount => _localGraph != null ? _localGraph.SubspanCount : 0;

        /// <summary>
        /// Indicates whether per-subspan rotation angle filtering is currently active due to island tilt.
        /// </summary>
        public bool HasRotationOverride => _hasRotationOverride;

        /// <summary>
        /// Indicates whether this island currently exposes any active non-metric edge (such as an enabled teleport link).
        /// </summary>
        public bool HasActiveNonMetricEdges
        {
            get
            {
                if (!_isActive || _localGraph == null)
                {
                    return false;
                }

                if (!_hasLinkOverrides)
                {
                    return _localGraph.HasActiveNonMetricEdges;
                }

                return _localGraph.HasStaticNonMetricEdges || _overrideActiveNonMetricLinkCount > 0;
            }
        }

        /// <summary>
        /// Initializes a new <see cref="NavigationIsland"/> instance.
        /// </summary>
        /// <param name="islandId">Unique non-negative island identifier.</param>
        /// <param name="sourceId">Originating source identifier.</param>
        /// <param name="mobility">Static or dynamic island mobility mode.</param>
        /// <param name="localGraph">Backing immutable <see cref="SurfaceGraph"/> (must not be <c>null</c>).</param>
        /// <param name="transform">Initial rigid 2D transform (forced to Identity for <see cref="SurfaceMobility.Static"/>).</param>
        /// <param name="isActive">Initial activation state.</param>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="islandId"/> is negative.</exception>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="localGraph"/> is <c>null</c>.</exception>
        public NavigationIsland(
            int islandId,
            int sourceId,
            SurfaceMobility mobility,
            SurfaceGraph localGraph,
            in IslandTransform2D transform,
            bool isActive = true)
        {
            if (islandId < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(islandId), islandId, "IslandId must be non-negative.");
            }

            if (localGraph == null)
            {
                throw new ArgumentNullException(nameof(localGraph));
            }

            IslandId = islandId;
            SourceId = sourceId;
            Mobility = mobility;
            _localGraph = localGraph;
            _transform = mobility == SurfaceMobility.Static ? IslandTransform2D.Identity : transform;
            _isActive = isActive;
            _globalNodeOffset = 0;

            AllocatePerInstanceState(localGraph);
            UpdateWorldBounds();
        }

        /// <summary>
        /// Returns <c>true</c> if local edge <paramref name="edgeIndex"/> is currently blocked by at least one active obstacle.
        /// </summary>
        /// <param name="edgeIndex">Local CSR edge index in <c>[0, EdgeCount)</c>.</param>
        /// <returns><c>true</c> when blocked; otherwise <c>false</c>.</returns>
        public bool IsLocalEdgeBlocked(int edgeIndex)
        {
            return edgeIndex >= 0 && edgeIndex < _edgeBlockCounts.Length && _edgeBlockCounts[edgeIndex] > 0;
        }

        /// <summary>
        /// Returns the number of active obstacles currently overlapping local subspan <paramref name="subspanId"/>.
        /// </summary>
        /// <param name="subspanId">Local subspan index in <c>[0, SubspanCount)</c>.</param>
        /// <returns>Active obstacle overlap count (<c>0</c> if unobstructed).</returns>
        public int GetSubspanBlockCount(int subspanId)
        {
            return subspanId >= 0 && subspanId < _subspanBlockCounts.Length ? _subspanBlockCounts[subspanId] : 0;
        }

        /// <summary>
        /// Returns <c>true</c> if local subspan <paramref name="subspanId"/> remains walkable under the island's current rotation.
        /// </summary>
        /// <param name="subspanId">Local subspan index in <c>[0, SubspanCount)</c>.</param>
        /// <returns><c>true</c> when valid; otherwise <c>false</c>.</returns>
        public bool IsSubspanRotationValid(int subspanId)
        {
            if (subspanId < 0 || subspanId >= _subspanRotationValid.Length)
            {
                return false;
            }

            return !_hasRotationOverride || _subspanRotationValid[subspanId];
        }

        /// <summary>
        /// Returns <c>true</c> if local edge <paramref name="edgeIndex"/> is active, unblocked by obstacles,
        /// enabled by its owning off-mesh link, and valid under the island's current rotation (0 B GC).
        /// </summary>
        /// <param name="edgeIndex">Local CSR edge index in <c>[0, EdgeCount)</c>.</param>
        /// <returns><c>true</c> when traversable; otherwise <c>false</c>.</returns>
        public bool IsLocalEdgeTraversable(int edgeIndex)
        {
            if (!_isActive || _localGraph == null || edgeIndex < 0 || edgeIndex >= _edgeBlockCounts.Length)
            {
                return false;
            }

            if (_edgeBlockCounts[edgeIndex] > 0)
            {
                return false;
            }

            GraphEdge edge = _localGraph.RawEdges[edgeIndex];
            if (!edge.IsEnabled)
            {
                return false;
            }

            int linkId = edge.LinkId;
            if (linkId >= 0 && !IsLinkEnabled(linkId))
            {
                return false;
            }

            if (_hasRotationOverride)
            {
                SurfaceNode[] nodes = _localGraph.RawNodes;
                int fromSubspan = nodes[edge.FromNodeId].SubspanId;
                int toSubspan = nodes[edge.ToNodeId].SubspanId;
                if (!_subspanRotationValid[fromSubspan] || !_subspanRotationValid[toSubspan])
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Returns <c>true</c> when off-mesh link <paramref name="linkId"/> on this island instance is enabled (0 B GC).
        /// </summary>
        /// <param name="linkId">Local link index in <c>[0, LocalGraph.LinkCount)</c>.</param>
        /// <returns><c>true</c> when enabled; otherwise <c>false</c>.</returns>
        public bool IsLinkEnabled(int linkId)
        {
            if (_localGraph == null || linkId < 0 || linkId >= _localGraph.LinkCount)
            {
                return false;
            }

            return _hasLinkOverrides ? _linkEnabledOverrides[linkId] : _localGraph.IsLinkEnabled(linkId);
        }

        /// <summary>
        /// Projects <paramref name="worldQuery"/> onto the nearest walkable surface of this island permitted
        /// by <paramref name="areaMask"/> within <paramref name="maxDistance"/>, honoring island rotation
        /// validity and optionally rejecting points inside active obstacles (strictly 0 B GC).
        /// </summary>
        /// <param name="worldQuery">Query point in world space.</param>
        /// <param name="maxDistance">Maximum Euclidean projection distance in world units (&gt;= 0).</param>
        /// <param name="areaMask">32-bit navigation area inclusion mask.</param>
        /// <param name="projection">World-space projection result, or <see cref="WorldSurfacePoint.Invalid"/>.</param>
        /// <param name="obstacleWorld">Optional owning world used to reject points inside active obstacles.</param>
        /// <returns><c>true</c> if a valid surface point was found within <paramref name="maxDistance"/>; otherwise <c>false</c>.</returns>
        public bool TryFindNearestSurfacePointWorld(
            Vector2 worldQuery,
            float maxDistance,
            int areaMask,
            out WorldSurfacePoint projection,
            DynamicNavigationWorld obstacleWorld = null)
        {
            projection = WorldSurfacePoint.Invalid;

            if (!_isActive || _localGraph == null || _localGraph.SubspanCount == 0
                || areaMask == 0 || float.IsNaN(maxDistance) || maxDistance < 0f)
            {
                return false;
            }

            Vector2 localQuery = _transform.WorldToLocalPoint(worldQuery);
            bool[] rotationFilter = _hasRotationOverride ? _subspanRotationValid : null;

            bool found = _localGraph.SpatialIndex.TryFindNearestSurfacePointFiltered(
                _localGraph.RawSpans,
                _localGraph.RawSubspans,
                localQuery,
                maxDistance,
                areaMask,
                rotationFilter,
                _subspanBlockCounts,
                _transform,
                obstacleWorld,
                out SurfacePoint localHit);

            if (!found)
            {
                return false;
            }

            Vector2 worldPosition = _transform.LocalToWorldPoint(localHit.Position);
            Vector2 worldNormal = _transform.LocalToWorldDirection(localHit.OutwardNormal);
            projection = new WorldSurfacePoint(IslandId, localHit, worldPosition, worldNormal);
            return true;
        }

        internal long EstimatePerInstanceMemoryBytes()
        {
            const long IslandObjectHeaderBytes = 128L;
            const long ArrayHeaderBytes = 24L;
            return IslandObjectHeaderBytes
                + (ArrayHeaderBytes * 4L)
                + ((long)_edgeBlockCounts.Length * sizeof(ushort))
                + ((long)_subspanBlockCounts.Length * sizeof(ushort))
                + ((long)_subspanRotationValid.Length * sizeof(byte))
                + ((long)_linkEnabledOverrides.Length * sizeof(byte));
        }

        internal void SetGlobalNodeOffset(int offset)
        {
            _globalNodeOffset = offset;
        }

        internal void SetActiveInternal(bool isActive)
        {
            _isActive = isActive;
        }

        internal void SetTransformInternal(
            in IslandTransform2D transform,
            in AgentProfile profile,
            Vector2 worldGravityDirection)
        {
            _transform = Mobility == SurfaceMobility.Static ? IslandTransform2D.Identity : transform;
            UpdateWorldBounds();
            UpdateRotationValidity(profile, worldGravityDirection);
        }

        internal void ReplaceLocalGraphInternal(
            SurfaceGraph newLocalGraph,
            in AgentProfile profile,
            Vector2 worldGravityDirection)
        {
            if (newLocalGraph == null)
            {
                throw new ArgumentNullException(nameof(newLocalGraph));
            }

            _localGraph = newLocalGraph;
            AllocatePerInstanceState(newLocalGraph);
            UpdateWorldBounds();
            UpdateRotationValidity(profile, worldGravityDirection);
        }

        internal bool SetLinkEnabledInternal(int linkId, bool enabled)
        {
            if (_localGraph == null || linkId < 0 || linkId >= _localGraph.LinkCount)
            {
                return false;
            }

            if (!_hasLinkOverrides)
            {
                SyncLinkOverridesFromGraph();
                _hasLinkOverrides = true;
            }

            if (_linkEnabledOverrides[linkId] == enabled)
            {
                return false;
            }

            _linkEnabledOverrides[linkId] = enabled;
            if (_localGraph.RawLinks[linkId].IsNonMetric)
            {
                _overrideActiveNonMetricLinkCount += enabled ? 1 : -1;
                if (_overrideActiveNonMetricLinkCount < 0)
                {
                    _overrideActiveNonMetricLinkCount = 0;
                }
            }

            return true;
        }

        internal void IncrementEdgeBlock(int edgeIndex)
        {
            if (edgeIndex >= 0 && edgeIndex < _edgeBlockCounts.Length && _edgeBlockCounts[edgeIndex] < ushort.MaxValue)
            {
                _edgeBlockCounts[edgeIndex]++;
            }
        }

        internal void DecrementEdgeBlock(int edgeIndex)
        {
            if (edgeIndex >= 0 && edgeIndex < _edgeBlockCounts.Length && _edgeBlockCounts[edgeIndex] > 0)
            {
                _edgeBlockCounts[edgeIndex]--;
            }
        }

        internal void IncrementSubspanBlock(int subspanId)
        {
            if (subspanId >= 0 && subspanId < _subspanBlockCounts.Length && _subspanBlockCounts[subspanId] < ushort.MaxValue)
            {
                _subspanBlockCounts[subspanId]++;
            }
        }

        internal void DecrementSubspanBlock(int subspanId)
        {
            if (subspanId >= 0 && subspanId < _subspanBlockCounts.Length && _subspanBlockCounts[subspanId] > 0)
            {
                _subspanBlockCounts[subspanId]--;
            }
        }

        internal void ClearAllObstacleBlockCounts()
        {
            Array.Clear(_edgeBlockCounts, 0, _edgeBlockCounts.Length);
            Array.Clear(_subspanBlockCounts, 0, _subspanBlockCounts.Length);
        }

        internal void UpdateRotationValidity(in AgentProfile profile, Vector2 worldGravityDirection)
        {
            int subspanCount = _subspanRotationValid.Length;
            if (subspanCount == 0)
            {
                _hasRotationOverride = false;
                return;
            }

            if (Mathf.Abs(_transform.RotationRadians) <= RotationOverrideThresholdRadians)
            {
                if (_hasRotationOverride)
                {
                    for (int i = 0; i < subspanCount; i++)
                    {
                        _subspanRotationValid[i] = true;
                    }

                    _hasRotationOverride = false;
                }

                return;
            }

            _hasRotationOverride = true;
            Vector2 localGravity = _transform.WorldToLocalDirection(worldGravityDirection);
            DirectedSurfaceSpan[] spans = _localGraph.RawSpans;
            WalkableSubspan[] subspans = _localGraph.RawSubspans;

            for (int i = 0; i < subspanCount; i++)
            {
                Vector2 localNormal = spans[subspans[i].SpanId].OutwardNormal;
                float angleDegrees = SurfaceOrientationMath.ComputeSurfaceAngleDegrees(localNormal, localGravity);
                _subspanRotationValid[i] = profile.CanStandOnSurfaceAngle(angleDegrees);
            }
        }

        private void AllocatePerInstanceState(SurfaceGraph graph)
        {
            _edgeBlockCounts = graph.EdgeCount > 0 ? new ushort[graph.EdgeCount] : Array.Empty<ushort>();
            _subspanBlockCounts = graph.SubspanCount > 0 ? new ushort[graph.SubspanCount] : Array.Empty<ushort>();
            _subspanRotationValid = graph.SubspanCount > 0 ? new bool[graph.SubspanCount] : Array.Empty<bool>();

            for (int i = 0; i < _subspanRotationValid.Length; i++)
            {
                _subspanRotationValid[i] = true;
            }

            _hasRotationOverride = false;
            _linkEnabledOverrides = graph.LinkCount > 0 ? new bool[graph.LinkCount] : Array.Empty<bool>();
            _hasLinkOverrides = false;
            _overrideActiveNonMetricLinkCount = 0;
        }

        private void SyncLinkOverridesFromGraph()
        {
            int linkCount = _localGraph.LinkCount;
            _overrideActiveNonMetricLinkCount = 0;
            for (int i = 0; i < linkCount; i++)
            {
                bool enabled = _localGraph.IsLinkEnabled(i);
                _linkEnabledOverrides[i] = enabled;
                if (enabled && _localGraph.RawLinks[i].IsNonMetric)
                {
                    _overrideActiveNonMetricLinkCount++;
                }
            }
        }

        private void UpdateWorldBounds()
        {
            if (_localGraph == null || _localGraph.SubspanCount == 0)
            {
                _worldBounds = Rect.zero;
                return;
            }

            _worldBounds = _transform.TransformBounds(_localGraph.WorldBounds);
        }
    }
}
