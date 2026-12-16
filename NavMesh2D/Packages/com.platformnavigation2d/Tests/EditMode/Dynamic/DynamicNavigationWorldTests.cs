// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: EditMode verification suite for M4 DynamicNavigationWorld, obstacles, bridges, and invalidation.

using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEditor.SceneManagement;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Core.Profiles;
using PlatformNavigation2D.Core.Search;
using PlatformNavigation2D.Core.Serialization;
using PlatformNavigation2D.Core.Traversal;
using PlatformNavigation2D.Tests.EditMode.Search;
using PlatformNavigation2D.Unity.Components;
using PlatformNavigation2D.Unity.World;

namespace PlatformNavigation2D.Tests.EditMode.Dynamic
{
    /// <summary>
    /// Comprehensive EditMode tests for ADR-007 M4 Dynamic World: shared local graphs across
    /// multiple rigid <see cref="NavigationIsland"/> instances, dynamic inter-island bridges,
    /// rotation slope filtering, local rebuilds, <see cref="ObstacleBlocker2D"/> zero-GC toggles,
    /// selective invalidation, multi-island Dijkstra oracle equivalence, and <c>Golden_08</c>.
    /// </summary>
    [TestFixture]
    public sealed class DynamicNavigationWorldTests
    {
        private const string Golden08ScenePath = "Assets/Scenes/Golden/Golden_08_DynamicPlatformsAndDoors.unity";
        private const float CostTolerance = 1e-3f;

        private string _initialScenePath;
        private readonly List<UnityEngine.Object> _createdObjects = new List<UnityEngine.Object>();

        [OneTimeSetUp]
        public void OneTimeSetUp()
        {
            _initialScenePath = EditorSceneManager.GetActiveScene().path;
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = _createdObjects.Count - 1; i >= 0; i--)
            {
                if (_createdObjects[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(_createdObjects[i]);
                }
            }

            _createdObjects.Clear();
        }

        [OneTimeTearDown]
        public void OneTimeTearDown()
        {
            if (!string.IsNullOrEmpty(_initialScenePath))
            {
                EditorSceneManager.OpenScene(_initialScenePath, OpenSceneMode.Single);
            }
        }

        [Test]
        public void SharedLocalGraph_TwoDynamicIslandsAtDifferentPoses_TransformsPointsAndIsolatesObstacles()
        {
            AgentProfile profile = AgentProfile.DefaultGroundWalker;
            SurfaceGraph sharedGraph = BuildRectPlatformGraph(width: 6f, height: 1f, profile: profile);

            var world = new DynamicNavigationWorld(profile);
            int islandA = world.RegisterIsland(
                sharedGraph,
                SurfaceMobility.DynamicIsland,
                IslandTransform2D.FromPositionRotation(new Vector2(-10f, 0f), 0f));
            int islandB = world.RegisterIsland(
                sharedGraph,
                SurfaceMobility.DynamicIsland,
                IslandTransform2D.FromPositionRotation(new Vector2(10f, 4f), 0f));
            world.FlushPendingUpdates();

            Assert.That(world.TryGetIsland(islandA, out NavigationIsland navA), Is.True);
            Assert.That(world.TryGetIsland(islandB, out NavigationIsland navB), Is.True);
            Assert.That(ReferenceEquals(navA.LocalGraph, navB.LocalGraph), Is.True, "Both islands must share one immutable local SurfaceGraph.");

            // Verify world-space projections map cleanly to distinct world poses.
            Assert.That(
                world.TryFindNearestSurfacePoint(new Vector2(-10f, 0.55f), 1.0f, AgentProfile.AllAreasMask, out WorldSurfacePoint hitA),
                Is.True);
            Assert.That(hitA.IslandId, Is.EqualTo(islandA));
            Assert.That(hitA.WorldPosition.x, Is.EqualTo(-10f).Within(1e-3f));
            Assert.That(hitA.WorldPosition.y, Is.EqualTo(0.5f).Within(1e-3f));

            Assert.That(
                world.TryFindNearestSurfacePoint(new Vector2(10f, 4.55f), 1.0f, AgentProfile.AllAreasMask, out WorldSurfacePoint hitB),
                Is.True);
            Assert.That(hitB.IslandId, Is.EqualTo(islandB));
            Assert.That(hitB.WorldPosition.x, Is.EqualTo(10f).Within(1e-3f));
            Assert.That(hitB.WorldPosition.y, Is.EqualTo(4.5f).Within(1e-3f));

            // Blocking island A mid-platform must NOT block island B even though both share LocalGraph.
            var doorOnA = new ObstacleBlocker2D(
                obstacleId: 1,
                sourceId: 101,
                center: new Vector2(-10f, 0.85f),
                halfExtents: new Vector2(0.4f, 0.75f),
                isBlocking: true);
            world.RegisterObstacle(doorOnA);
            world.FlushPendingUpdates();

            var pathfinder = new SurfacePathfinder();
            var context = new PathQueryContext();
            var result = new NavigationPathResult();

            PathRequest acrossA = new PathRequest(new Vector2(-12.5f, 0.5f), new Vector2(-7.5f, 0.5f), profile, maxProjectionDistance: 1.5f);
            PathRequest acrossB = new PathRequest(new Vector2(7.5f, 4.5f), new Vector2(12.5f, 4.5f), profile, maxProjectionDistance: 1.5f);

            Assert.That(pathfinder.FindPath(world, acrossA, context, result), Is.EqualTo(PathStatus.Unreachable));
            Assert.That(pathfinder.FindPath(world, acrossB, context, result), Is.EqualTo(PathStatus.Complete));
            Assert.That(result.TotalCost, Is.EqualTo(5f).Within(0.05f));

            // Also verify Unity NavigationSurface2D with DynamicIsland local bake remains non-stale on root movement.
            GameObject root = CreateTracked("MovingPlatformUnit");
            NavigationSurface2D surface = root.AddComponent<NavigationSurface2D>();
            surface.Mobility = SurfaceMobility.DynamicIsland;
            BoxCollider2D box = root.AddComponent<BoxCollider2D>();
            box.size = new Vector2(4f, 1f);

            NavigationBakeAsset2D localBake = ScriptableObject.CreateInstance<NavigationBakeAsset2D>();
            _createdObjects.Add(localBake);
            localBake.SetBakedData(surface.BuildBakedData());
            surface.BakedAsset = localBake;

            Assert.That(surface.IsBakeStale, Is.False);

            root.transform.position = new Vector3(14f, -3f, 0f);
            root.transform.rotation = Quaternion.Euler(0f, 0f, 12f);
            Assert.That(
                surface.IsBakeStale,
                Is.False,
                "DynamicIsland local bake hash must be pose-invariant when root Transform moves or rotates.");
        }

        [Test]
        public void DynamicIsland_DockingAndUndocking_CreatesAndRemovesBridgesWithoutRebake()
        {
            AgentProfile profile = AgentProfile.DefaultGroundWalker;
            SurfaceGraph leftGraph = BuildRectPlatformGraph(width: 6f, height: 1f, profile: profile, centerOffset: new Vector2(-7f, -0.5f));
            SurfaceGraph rightGraph = BuildRectPlatformGraph(width: 6f, height: 1f, profile: profile, centerOffset: new Vector2(7f, -0.5f));
            SurfaceGraph bridgeGraph = BuildRectPlatformGraph(width: 7.4f, height: 1f, profile: profile);

            // Combine left + right into a single static island so moving island must bridge both shores.
            SurfaceGraph staticShores = BuildMultiRectGraph(
                new[]
                {
                    new Rect(-10f, -1f, 6f, 1f),
                    new Rect(4f, -1f, 6f, 1f)
                },
                profile);

            var world = new DynamicNavigationWorld(profile);
            world.SetStaticIsland(staticShores);
            int movingId = world.RegisterIsland(
                bridgeGraph,
                SurfaceMobility.DynamicIsland,
                IslandTransform2D.FromPositionRotation(new Vector2(0f, -6f), 0f));
            world.FlushPendingUpdates();

            var pathfinder = new SurfacePathfinder();
            var context = new PathQueryContext();
            var result = new NavigationPathResult();
            PathRequest crossRequest = new PathRequest(
                new Vector2(-8f, 0f),
                new Vector2(8f, 0f),
                profile,
                maxProjectionDistance: 1.5f);

            // Undocked: no inter-island bridges, unreachable.
            Assert.That(world.DynamicBridgeCount, Is.EqualTo(0));
            Assert.That(pathfinder.FindPath(world, crossRequest, context, result), Is.EqualTo(PathStatus.Unreachable));

            int versionBeforeDock = world.WorldTopologyVersion;

            // Dock moving platform at (0, -0.5): edges at x = -3.7 and +3.7 (0.3 gap to shores at -4.0 and +4.0).
            world.UpdateIslandTransform(movingId, IslandTransform2D.FromPositionRotation(new Vector2(0f, -0.5f), 0f));
            bool flushedDock = world.FlushPendingUpdates();

            Assert.That(flushedDock, Is.True);
            Assert.That(world.WorldTopologyVersion, Is.GreaterThan(versionBeforeDock));
            Assert.That(world.DynamicBridgeCount, Is.GreaterThan(0));

            PathStatus dockedStatus = pathfinder.FindPath(world, crossRequest, context, result);
            DijkstraOracle.Outcome dockedOracle = DijkstraOracle.Solve(world, crossRequest);
            Assert.That(dockedStatus, Is.EqualTo(PathStatus.Complete));
            Assert.That(dockedOracle.Status, Is.EqualTo(PathStatus.Complete));
            Assert.That(result.TotalCost, Is.EqualTo(dockedOracle.OptimalCost).Within(CostTolerance));

            // Undock again: path returns to Unreachable without rebuilding any SurfaceGraph.
            world.UpdateIslandTransform(movingId, IslandTransform2D.FromPositionRotation(new Vector2(0f, -8f), 0f));
            bool flushedUndock = world.FlushPendingUpdates();

            Assert.That(flushedUndock, Is.True);
            Assert.That(world.DynamicBridgeCount, Is.EqualTo(0));
            Assert.That(pathfinder.FindPath(world, crossRequest, context, result), Is.EqualTo(PathStatus.Unreachable));

            // Unused local helper variables check suppressed cleanly by asserting local graphs are valid.
            Assert.That(leftGraph.NodeCount, Is.GreaterThan(0));
            Assert.That(rightGraph.NodeCount, Is.GreaterThan(0));
        }

        [Test]
        public void DynamicIsland_RotationSlopeFiltering_DisablesSteepPlatformAndRestoresWhenLeveled()
        {
            AgentProfile groundWalker = new AgentProfile(
                radius: 0.3f,
                height: 0.9f,
                maxGroundSlopeDegrees: 45f,
                orientationMode: AgentOrientationMode.GroundOnly);

            SurfaceGraph platformGraph = BuildRectPlatformGraph(width: 8f, height: 1f, profile: groundWalker);
            var world = new DynamicNavigationWorld(groundWalker);
            int islandId = world.RegisterIsland(
                platformGraph,
                SurfaceMobility.DynamicIsland,
                IslandTransform2D.FromPositionRotation(new Vector2(0f, 0f), 0f));
            world.FlushPendingUpdates();

            Assert.That(world.TryGetIsland(islandId, out NavigationIsland island), Is.True);
            Assert.That(island.SubspanCount, Is.GreaterThan(0));
            Assert.That(CountRotationValidSubspans(island), Is.GreaterThan(0));

            var pathfinder = new SurfacePathfinder();
            var context = new PathQueryContext();
            var result = new NavigationPathResult();

            PathRequest flatWalk = new PathRequest(
                new Vector2(-3f, 0.5f),
                new Vector2(3f, 0.5f),
                groundWalker,
                maxProjectionDistance: 1.5f);
            Assert.That(pathfinder.FindPath(world, flatWalk, context, result), Is.EqualTo(PathStatus.Complete));

            // Rotate platform by 60 degrees (> 45 deg MaxGroundSlopeDegrees): top floor becomes too steep.
            float steepRadians = 60f * Mathf.Deg2Rad;
            world.UpdateIslandTransform(islandId, IslandTransform2D.FromPositionRotation(Vector2.zero, steepRadians));
            Assert.That(world.FlushPendingUpdates(), Is.True);
            Assert.That(
                CountRotationValidSubspans(island),
                Is.EqualTo(0),
                "A 60-degree tilt must invalidate all GroundOnly floor subspans without rebuilding SurfaceGraph.");

            Vector2 tiltedStart = island.Transform.LocalToWorldPoint(new Vector2(-3f, 0.5f));
            Vector2 tiltedGoal = island.Transform.LocalToWorldPoint(new Vector2(3f, 0.5f));
            PathRequest tiltedWalk = new PathRequest(tiltedStart, tiltedGoal, groundWalker, maxProjectionDistance: 1.5f);
            PathStatus tiltedStatus = pathfinder.FindPath(world, tiltedWalk, context, result);
            Assert.That(tiltedStatus, Is.Not.EqualTo(PathStatus.Complete));

            // Return to 0 degrees: walkable subspans restore immediately without rebaking.
            world.UpdateIslandTransform(islandId, IslandTransform2D.FromPositionRotation(Vector2.zero, 0f));
            Assert.That(world.FlushPendingUpdates(), Is.True);
            Assert.That(CountRotationValidSubspans(island), Is.GreaterThan(0));
            Assert.That(pathfinder.FindPath(world, flatWalk, context, result), Is.EqualTo(PathStatus.Complete));
        }

        [Test]
        public void DynamicIsland_LocalRebuildIsland_ReplacesOnlyTargetIslandAndUpdatesConnectivity()
        {
            AgentProfile profile = AgentProfile.DefaultGroundWalker;
            SurfaceGraph shortBridge = BuildRectPlatformGraph(width: 2f, height: 1f, profile: profile);
            SurfaceGraph extendedBridge = BuildRectPlatformGraph(width: 7.4f, height: 1f, profile: profile);
            SurfaceGraph untouchedGraph = BuildRectPlatformGraph(width: 6f, height: 1f, profile: profile);

            SurfaceGraph shores = BuildMultiRectGraph(
                new[]
                {
                    new Rect(-10f, -1f, 6f, 1f),
                    new Rect(4f, -1f, 6f, 1f)
                },
                profile);

            var world = new DynamicNavigationWorld(profile);
            world.SetStaticIsland(shores);
            int targetIslandId = world.RegisterIsland(
                shortBridge,
                SurfaceMobility.DynamicIsland,
                IslandTransform2D.FromPositionRotation(new Vector2(0f, -0.5f), 0f));
            int isolatedIslandId = world.RegisterIsland(
                untouchedGraph,
                SurfaceMobility.DynamicIsland,
                IslandTransform2D.FromPositionRotation(new Vector2(-30f, 0f), 0f));
            world.FlushPendingUpdates();

            Assert.That(world.TryGetIsland(isolatedIslandId, out NavigationIsland isolatedIsland), Is.True);
            SurfaceGraph isolatedGraphBefore = isolatedIsland.LocalGraph;

            var pathfinder = new SurfacePathfinder();
            var context = new PathQueryContext();
            var result = new NavigationPathResult();
            PathRequest crossRequest = new PathRequest(new Vector2(-8f, 0f), new Vector2(8f, 0f), profile, maxProjectionDistance: 1.5f);

            // Short 2-unit island cannot span the 8-unit gap between shores.
            Assert.That(pathfinder.FindPath(world, crossRequest, context, result), Is.EqualTo(PathStatus.Unreachable));

            // Local rebuild swaps only targetIsland's SurfaceGraph to extendedBridge.
            world.RebuildIsland(targetIslandId, extendedBridge);
            Assert.That(world.FlushPendingUpdates(), Is.True);

            Assert.That(ReferenceEquals(isolatedIsland.LocalGraph, isolatedGraphBefore), Is.True);
            Assert.That(world.TryGetIsland(targetIslandId, out NavigationIsland rebuiltIsland), Is.True);
            Assert.That(ReferenceEquals(rebuiltIsland.LocalGraph, extendedBridge), Is.True);

            Assert.That(pathfinder.FindPath(world, crossRequest, context, result), Is.EqualTo(PathStatus.Complete));
        }

        [Test]
        public void ObstacleBlocker2D_StationaryToggle_TogglesBypassAndAllocatesZeroBytesAfterWarmup()
        {
            AgentProfile jumper = new AgentProfile(
                radius: 0.25f,
                height: 0.85f,
                traversalCapabilityMask: (uint)(TraversalCapabilities.Jump | TraversalCapabilities.Drop));

            // Corridor floor (x: 0..10, y: 0) plus upper bypass platform (x: 2..8, y: 2.5) connected by Jump/Drop links.
            var rawLinks = new List<RawOffMeshLink2D>
            {
                new RawOffMeshLink2D(101, new Vector2(1.5f, 0f), new Vector2(2.5f, 2.5f), TraversalKind.Jump, isBidirectional: false, maxAnchorSnapDistance: 1.0f),
                new RawOffMeshLink2D(102, new Vector2(7.5f, 2.5f), new Vector2(8.5f, 0f), TraversalKind.Drop, isBidirectional: false, maxAnchorSnapDistance: 1.0f)
            };

            SurfaceGraph corridorWithBypass = BuildMultiRectGraph(
                new[]
                {
                    new Rect(0f, -1f, 10f, 1f),
                    new Rect(2f, 2f, 6f, 0.5f)
                },
                jumper,
                rawLinks);

            var world = new DynamicNavigationWorld(jumper);
            world.SetStaticIsland(corridorWithBypass);
            int doorId = world.RegisterObstacle(new ObstacleBlocker2D(
                obstacleId: 10,
                sourceId: 210,
                center: new Vector2(5.0f, 0.65f),
                halfExtents: new Vector2(0.4f, 0.75f),
                isBlocking: false));
            world.FlushPendingUpdates();

            var pathfinder = new SurfacePathfinder();
            var context = new PathQueryContext();
            var result = new NavigationPathResult();
            PathRequest query = new PathRequest(new Vector2(0.5f, 0f), new Vector2(9.5f, 0f), jumper, maxProjectionDistance: 1.5f);

            // Open door -> direct flat walk (cost ~9.0).
            Assert.That(pathfinder.FindPath(world, query, context, result), Is.EqualTo(PathStatus.Complete));
            float openCost = result.TotalCost;
            DijkstraOracle.Outcome openOracle = DijkstraOracle.Solve(world, query);
            Assert.That(openCost, Is.EqualTo(openOracle.OptimalCost).Within(CostTolerance));

            // Closed door -> forces upper bypass via Jump + Drop (strictly longer cost).
            world.SetObstacleBlocking(doorId, true);
            Assert.That(world.FlushPendingUpdates(), Is.True);

            Assert.That(pathfinder.FindPath(world, query, context, result), Is.EqualTo(PathStatus.Complete));
            float bypassCost = result.TotalCost;
            DijkstraOracle.Outcome bypassOracle = DijkstraOracle.Solve(world, query);
            Assert.That(bypassCost, Is.EqualTo(bypassOracle.OptimalCost).Within(CostTolerance));
            Assert.That(bypassCost, Is.GreaterThan(openCost + 1.0f));

            // Warmup stationary toggles, then assert strictly 0 B GC across 200 toggle+flush cycles.
            for (int i = 0; i < 20; i++)
            {
                world.SetObstacleBlocking(doorId, (i & 1) == 0);
                world.FlushPendingUpdates();
            }

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            long gcBefore = GC.GetAllocatedBytesForCurrentThread();

            for (int i = 0; i < 200; i++)
            {
                world.SetObstacleBlocking(doorId, (i & 1) == 0);
                world.FlushPendingUpdates();
            }

            long gcAfter = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(
                Math.Max(0L, gcAfter - gcBefore),
                Is.EqualTo(0L),
                "Stationary ObstacleBlocker2D toggle + FlushPendingUpdates must allocate 0 B GC after warmup.");
        }

        [Test]
        public void SelectiveInvalidation_RightSideChange_InvalidatesAffectedAgentOnlyAndHandlesUnreachable()
        {
            AgentProfile profile = AgentProfile.DefaultGroundWalker;
            SurfaceGraph staticGraph = BuildMultiRectGraph(
                new[]
                {
                    new Rect(-30f, -1f, 8f, 1f), // Distant left isolated platform: x in [-30, -22]
                    new Rect(0f, -1f, 10f, 1f)   // Right corridor: x in [0, 10]
                },
                profile);

            var world = new DynamicNavigationWorld(profile);
            world.SetStaticIsland(staticGraph);
            int doorId = world.RegisterObstacle(new ObstacleBlocker2D(
                obstacleId: 7,
                sourceId: 207,
                center: new Vector2(5.0f, 0.65f),
                halfExtents: new Vector2(0.4f, 0.75f),
                isBlocking: false));
            world.FlushPendingUpdates();

            var pathfinder = new SurfacePathfinder();
            var context = new PathQueryContext();
            var rightResult = new NavigationPathResult();
            var leftResult = new NavigationPathResult();

            Vector2 rightGoal = new Vector2(9.5f, 0f);
            Vector2 leftGoal = new Vector2(-22.5f, 0f);

            Assert.That(
                pathfinder.FindPath(world, new PathRequest(new Vector2(0.5f, 0f), rightGoal, profile, maxProjectionDistance: 1.5f), context, rightResult),
                Is.EqualTo(PathStatus.Complete));
            Assert.That(
                pathfinder.FindPath(world, new PathRequest(new Vector2(-29.5f, 0f), leftGoal, profile, maxProjectionDistance: 1.5f), context, leftResult),
                Is.EqualTo(PathStatus.Complete));

            var rightFollower = new SurfacePathFollower();
            var leftFollower = new SurfacePathFollower();
            rightFollower.SetPath(rightResult, world);
            leftFollower.SetPath(leftResult, world);

            int observedVersion = world.WorldTopologyVersion;

            // Closing the right-side door must invalidate ONLY rightFollower, NOT leftFollower.
            world.SetObstacleBlocking(doorId, true);
            Assert.That(world.FlushPendingUpdates(), Is.True);

            Assert.That(
                rightFollower.IsRemainingPathAffected(world, observedVersion, PathStatus.Complete, rightGoal),
                Is.True,
                "Agent whose remaining path crosses the closed door must be invalidated.");
            Assert.That(
                leftFollower.IsRemainingPathAffected(world, observedVersion, PathStatus.Complete, leftGoal),
                Is.False,
                "Distant isolated agent must NOT be invalidated by a right-side door change.");

            // Opening the door must notify an Unreachable agent so it retries and resumes.
            int versionWhileClosed = world.WorldTopologyVersion;
            world.SetObstacleBlocking(doorId, false);
            Assert.That(world.FlushPendingUpdates(), Is.True);

            Assert.That(
                rightFollower.IsRemainingPathAffected(world, versionWhileClosed, PathStatus.Unreachable, rightGoal),
                Is.True,
                "An Unreachable agent must be notified when an ObstacleOpened change occurs.");

            // Ring-buffer overflow beyond ChangeHistoryCapacity falls back conservatively to true.
            int staleVersion = world.WorldTopologyVersion;
            int overflowSteps = world.ChangeHistoryCapacity + 4;
            for (int i = 0; i < overflowSteps; i++)
            {
                world.SetObstacleBlocking(doorId, (i & 1) == 0);
                world.FlushPendingUpdates();
            }

            Assert.That(
                leftFollower.IsRemainingPathAffected(world, staleVersion, PathStatus.Complete, leftGoal),
                Is.True,
                "ChangeSet history overflow must fall back conservatively to invalidation.");
        }

        [Test]
        public void MultiIslandAStar_DeterministicAndSeededFuzz_MatchesCompositeDijkstraOracle100Percent()
        {
            AgentProfile jumper = new AgentProfile(
                radius: 0.25f,
                height: 0.85f,
                traversalCapabilityMask: (uint)(TraversalCapabilities.Jump | TraversalCapabilities.Drop | TraversalCapabilities.Teleport));

            // 1. Deterministic test with non-metric Teleport link (HasActiveNonMetricEdges == true) + dynamic islands + door.
            var rawLinks = new List<RawOffMeshLink2D>
            {
                new RawOffMeshLink2D(301, new Vector2(-8f, 0f), new Vector2(8f, 0f), TraversalKind.Teleport, isBidirectional: true, costMultiplier: 0.1f, maxAnchorSnapDistance: 1.0f),
                new RawOffMeshLink2D(302, new Vector2(5f, 0f), new Vector2(5.5f, 2.5f), TraversalKind.Jump, isBidirectional: true, maxAnchorSnapDistance: 1.0f)
            };

            SurfaceGraph staticWorld = BuildMultiRectGraph(
                new[]
                {
                    new Rect(-12f, -1f, 8f, 1f), // x in [-12, -4]
                    new Rect(4f, -1f, 8f, 1f),   // x in [4, 12]
                    new Rect(5f, 2f, 5f, 0.5f)   // x in [5, 10], y = 2.5
                },
                jumper,
                rawLinks);

            SurfaceGraph movingPlatformGraph = BuildRectPlatformGraph(width: 7.4f, height: 1f, profile: jumper);
            SurfaceGraph outpostGraph = BuildRectPlatformGraph(width: 4.4f, height: 1f, profile: jumper);

            var world = new DynamicNavigationWorld(jumper);
            world.SetStaticIsland(staticWorld);
            int bridgeId = world.RegisterIsland(
                movingPlatformGraph,
                SurfaceMobility.DynamicIsland,
                IslandTransform2D.FromPositionRotation(new Vector2(0f, -0.5f), 0f));
            int outpostBridgeId = world.RegisterIsland(
                outpostGraph,
                SurfaceMobility.DynamicIsland,
                IslandTransform2D.FromPositionRotation(new Vector2(14.5f, -0.5f), 0f));
            int doorId = world.RegisterObstacle(new ObstacleBlocker2D(
                obstacleId: 1,
                sourceId: 401,
                center: new Vector2(8.0f, 0.65f),
                halfExtents: new Vector2(0.4f, 0.75f),
                isBlocking: false));
            world.FlushPendingUpdates();

            Assert.That(
                world.HasActiveNonMetricEdges,
                Is.True,
                "Teleport link with costMultiplier 0.1 must flag HasActiveNonMetricEdges so A* degrades to optimal Dijkstra.");

            var pathfinder = new SurfacePathfinder();
            var context = new PathQueryContext();
            var result = new NavigationPathResult();

            // 2. Seeded fuzz across 80 randomized state/query combinations: door open/closed, island docked/undocked/deactivated.
            var random = new System.Random(20260701);
            Vector2[] candidatePoints =
            {
                new Vector2(-11f, 0f),
                new Vector2(-8f, 0f),
                new Vector2(-5f, 0f),
                new Vector2(-2f, 0f),
                new Vector2(0f, 0f),
                new Vector2(2f, 0f),
                new Vector2(4.5f, 0f),
                new Vector2(6.5f, 0f),
                new Vector2(9.5f, 0f),
                new Vector2(11.5f, 0f),
                new Vector2(7.5f, 2.5f),
                new Vector2(14.5f, 0f)
            };

            int completeMatches = 0;
            int unreachableMatches = 0;

            for (int iter = 0; iter < 80; iter++)
            {
                // Mutate world topology every 8 queries.
                if (iter % 8 == 0)
                {
                    bool dockCenter = (iter / 8) % 2 == 0;
                    bool doorClosed = (iter / 16) % 2 == 1;
                    bool outpostActive = (iter / 24) % 2 == 0;

                    world.UpdateIslandTransform(
                        bridgeId,
                        IslandTransform2D.FromPositionRotation(
                            dockCenter ? new Vector2(0f, -0.5f) : new Vector2(0f, -6f),
                            0f));
                    world.SetObstacleBlocking(doorId, doorClosed);
                    world.SetIslandActive(outpostBridgeId, outpostActive);
                    world.FlushPendingUpdates();
                }

                Vector2 start = candidatePoints[random.Next(candidatePoints.Length)];
                Vector2 goal = candidatePoints[random.Next(candidatePoints.Length)];
                PathRequest request = new PathRequest(start, goal, jumper, maxProjectionDistance: 1.5f);

                DijkstraOracle.Outcome oracle = DijkstraOracle.Solve(world, request);
                PathStatus actualStatus = pathfinder.FindPath(world, request, context, result);

                Assert.That(
                    actualStatus,
                    Is.EqualTo(oracle.Status),
                    "Status mismatch at fuzz iter=" + iter + " start=" + start + " goal=" + goal);

                if (actualStatus == PathStatus.Complete)
                {
                    completeMatches++;
                    Assert.That(
                        result.TotalCost,
                        Is.EqualTo(oracle.OptimalCost).Within(CostTolerance),
                        "Cost mismatch at fuzz iter=" + iter + " start=" + start + " goal=" + goal);
                }
                else if (actualStatus == PathStatus.Unreachable)
                {
                    unreachableMatches++;
                }
            }

            Assert.That(completeMatches, Is.GreaterThan(20), "Fuzz suite must cover sufficient Complete paths.");
            Assert.That(unreachableMatches, Is.GreaterThan(0), "Fuzz suite must cover Unreachable dynamic states.");
        }

        [Test]
        public void Golden08Scene_EditModeValidation_HasStaticDynamicIslandsSharedBakeAndObstacle()
        {
            EditorSceneManager.OpenScene(Golden08ScenePath, OpenSceneMode.Single);

            NavigationWorld2D world = UnityEngine.Object.FindFirstObjectByType<NavigationWorld2D>();
            Assert.That(world, Is.Not.Null, "Golden_08 must contain NavigationWorld2D.");

            GameObject movingObj = GameObject.Find("MovingPlatform");
            GameObject sharedObj = GameObject.Find("MovingPlatform_SharedInstance");
            GameObject bridgeObj = GameObject.Find("RetractableBridge");
            GameObject doorObj = GameObject.Find("Door_CorridorGate");

            Assert.That(movingObj, Is.Not.Null, "Golden_08 must contain MovingPlatform.");
            Assert.That(sharedObj, Is.Not.Null, "Golden_08 must contain MovingPlatform_SharedInstance.");
            Assert.That(bridgeObj, Is.Not.Null, "Golden_08 must contain RetractableBridge.");
            Assert.That(doorObj, Is.Not.Null, "Golden_08 must contain Door_CorridorGate.");

            NavigationSurface2D movingSurface = movingObj.GetComponent<NavigationSurface2D>();
            NavigationSurface2D sharedSurface = sharedObj.GetComponent<NavigationSurface2D>();
            NavigationSurface2D bridgeSurface = bridgeObj.GetComponent<NavigationSurface2D>();
            NavigationObstacle2D doorObstacle = doorObj.GetComponent<NavigationObstacle2D>();

            Assert.That(movingSurface, Is.Not.Null);
            Assert.That(sharedSurface, Is.Not.Null);
            Assert.That(bridgeSurface, Is.Not.Null);
            Assert.That(doorObstacle, Is.Not.Null);

            Assert.That(movingSurface.Mobility, Is.EqualTo(SurfaceMobility.DynamicIsland));
            Assert.That(sharedSurface.Mobility, Is.EqualTo(SurfaceMobility.DynamicIsland));
            Assert.That(bridgeSurface.Mobility, Is.EqualTo(SurfaceMobility.DynamicIsland));

            Assert.That(movingSurface.HasValidBake, Is.True, "MovingPlatform must link a valid local bake asset.");
            Assert.That(sharedSurface.HasValidBake, Is.True, "MovingPlatform_SharedInstance must link a valid local bake asset.");
            Assert.That(
                ReferenceEquals(movingSurface.BakedAsset, sharedSurface.BakedAsset),
                Is.True,
                "MovingPlatform and MovingPlatform_SharedInstance must share one local NavigationBakeAsset2D.");
        }

        private GameObject CreateTracked(string name)
        {
            var obj = new GameObject(name);
            _createdObjects.Add(obj);
            return obj;
        }

        private static int CountRotationValidSubspans(NavigationIsland island)
        {
            int valid = 0;
            for (int i = 0; i < island.SubspanCount; i++)
            {
                if (island.IsSubspanRotationValid(i))
                {
                    valid++;
                }
            }

            return valid;
        }

        private static SurfaceGraph BuildRectPlatformGraph(
            float width,
            float height,
            in AgentProfile profile,
            Vector2 centerOffset = default)
        {
            Rect rect = new Rect(
                centerOffset.x - (width * 0.5f),
                centerOffset.y - (height * 0.5f),
                width,
                height);
            return BuildMultiRectGraph(new[] { rect }, profile);
        }

        private static SurfaceGraph BuildMultiRectGraph(
            Rect[] rects,
            in AgentProfile profile,
            List<RawOffMeshLink2D> rawLinks = null)
        {
            RawBoxSource2D[] boxes = new RawBoxSource2D[rects.Length];
            for (int i = 0; i < rects.Length; i++)
            {
                Rect r = rects[i];
                boxes[i] = new RawBoxSource2D(
                    sourceId: i + 1,
                    size: new Vector2(r.width, r.height),
                    offset: Vector2.zero,
                    localToWorld: Matrix4x4.Translate(new Vector3(r.center.x, r.center.y, 0f)),
                    areaId: 0);
            }

            var spans = new List<DirectedSurfaceSpan>(rects.Length * 4);
            var extractor = new GeometryExtractor2D();
            extractor.Extract(
                boxes,
                Array.Empty<RawContourSource2D>(),
                GeometryExtractionFilter.Default,
                ContourNormalizationOptions.Default,
                spans);

            var builder = new SurfaceGraphBuilder();
            if (rawLinks != null && rawLinks.Count > 0)
            {
                return builder.BuildFromLists(spans, rawLinks, profile, SurfaceOrientationMath.DefaultGravityDirection);
            }

            return builder.BuildFromList(spans, profile, SurfaceOrientationMath.DefaultGravityDirection);
        }
    }
}
