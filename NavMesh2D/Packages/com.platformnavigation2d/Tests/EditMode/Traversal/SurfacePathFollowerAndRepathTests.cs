// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Unit tests for SurfacePathFollower (floor/wall/ceiling, failures) and RepathScheduler debounce.

using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Core.Profiles;
using PlatformNavigation2D.Core.Search;
using PlatformNavigation2D.Core.Traversal;

namespace PlatformNavigation2D.Tests.EditMode.Traversal
{
    /// <summary>
    /// Pure EditMode tests covering <see cref="SurfacePathFollower"/> multi-orientation tracking,
    /// failure recovery policies, <see cref="RepathScheduler"/> debouncing, and 0 B GC execution.
    /// </summary>
    [TestFixture]
    public sealed class SurfacePathFollowerAndRepathTests
    {
        private const float DistanceTolerance = 1e-3f;

        [Test]
        public void SurfacePathFollower_FloorWallCeilingLoop_TracksDirectionNormalsAndRemainingDistance()
        {
            // Single 4x4 block walked around by a WallCeilingCrawler (floor -> wall -> ceiling).
            RawBoxSource2D[] boxes =
            {
                new RawBoxSource2D(1, new Vector2(4f, 4f), Vector2.zero, Matrix4x4.identity)
            };

            var extractor = new GeometryExtractor2D();
            var spans = new List<DirectedSurfaceSpan>();
            extractor.Extract(boxes, Array.Empty<RawContourSource2D>(), GeometryExtractionFilter.Default, ContourNormalizationOptions.Default, spans);

            AgentProfile crawler = AgentProfile.DefaultWallCeilingCrawler;
            SurfaceGraph graph = new SurfaceGraphBuilder().BuildFromList(spans, crawler);

            var pathfinder = new SurfacePathfinder();
            var context = new PathQueryContext();
            var pathResult = new NavigationPathResult();

            // Start on top floor (0, 2) -> go around right wall (2, 0) -> end on bottom ceiling (0, -2).
            PathRequest request = new PathRequest(new Vector2(0.5f, 2f), new Vector2(0.5f, -2f), crawler, maxProjectionDistance: 1f);
            Assert.That(pathfinder.FindPath(graph, request, context, pathResult), Is.EqualTo(PathStatus.Complete));

            var follower = new SurfacePathFollower();
            follower.SetPath(pathResult, graph);

            Assert.That(follower.HasActivePath, Is.True);
            Assert.That(follower.RemainingDistance, Is.EqualTo(pathResult.TotalDistance).Within(0.05f));

            Vector2 currentPosition = pathResult.GetWaypoint(0).Position;
            bool observedFloorNormal = false;
            bool observedWallNormal = false;
            bool observedCeilingNormal = false;
            bool arrived = false;

            const float stepSpeed = 4f;
            const float deltaTime = 0.05f;

            for (int tick = 0; tick < 200; tick++)
            {
                SurfaceFollowCommand command = follower.Tick(currentPosition, deltaTime);
                if (command.Kind == SurfaceFollowCommandKind.Arrived)
                {
                    arrived = true;
                    break;
                }

                Assert.That(command.Kind, Is.EqualTo(SurfaceFollowCommandKind.MoveAlongSurface));

                float angle = SurfaceOrientationMath.ComputeSurfaceAngleDegrees(command.DesiredSurfaceNormal);
                if (angle <= 15f)
                {
                    observedFloorNormal = true;
                }
                else if (angle >= 75f && angle <= 105f)
                {
                    observedWallNormal = true;
                }
                else if (angle >= 165f)
                {
                    observedCeilingNormal = true;
                }

                float moveStep = Mathf.Min(stepSpeed * deltaTime, Vector2.Distance(currentPosition, command.TargetPoint));
                currentPosition += command.DesiredDirection * moveStep;
            }

            Assert.That(arrived, Is.True, "Crawler follower should arrive on ceiling within 200 ticks.");
            Assert.That(observedFloorNormal, Is.True);
            Assert.That(observedWallNormal, Is.True);
            Assert.That(observedCeilingNormal, Is.True);
            Assert.That(follower.RemainingDistance, Is.EqualTo(0f).Within(DistanceTolerance));
        }

        [Test]
        public void SurfacePathFollower_JumpFailureAndTimeout_TriggersReplanPolicy()
        {
            SurfaceGraph graph = BuildTwoPlatformJumpGraph(out AgentProfile jumper);
            var pathfinder = new SurfacePathfinder();
            var context = new PathQueryContext();
            var pathResult = new NavigationPathResult();

            PathRequest request = new PathRequest(new Vector2(-3f, 0f), new Vector2(3f, 0f), jumper, maxProjectionDistance: 1f);
            Assert.That(pathfinder.FindPath(graph, request, context, pathResult), Is.EqualTo(PathStatus.Complete));

            var follower = new SurfacePathFollower
            {
                FailurePolicy = TraversalFailurePolicy.ReplanImmediately,
                DefaultTraversalTimeoutSeconds = 0.5f,
                MaxConsecutiveFailures = 2
            };
            follower.SetPath(pathResult, graph);

            // Walk to jump takeoff anchor.
            Vector2 pos = pathResult.GetWaypoint(0).Position;
            ActiveTraversalInfo activeJump = ActiveTraversalInfo.None;

            for (int tick = 0; tick < 60; tick++)
            {
                SurfaceFollowCommand cmd = follower.Tick(pos, 0.05f);
                if (cmd.Kind == SurfaceFollowCommandKind.StartTraversal)
                {
                    activeJump = cmd.Traversal;
                    break;
                }

                pos = Vector2.MoveTowards(pos, cmd.TargetPoint, 0.25f);
            }

            Assert.That(activeJump.IsActive, Is.True);
            Assert.That(activeJump.Segment.Kind, Is.EqualTo(TraversalKind.Jump));

            // Report failure -> next tick must emit RequestReplan.
            Assert.That(follower.NotifyTraversalFailed(activeJump.ExecutionToken, out ActiveTraversalInfo failed), Is.True);
            Assert.That(failed.State, Is.EqualTo(TraversalState.Failed));
            Assert.That(follower.NotifyTraversalFailed(activeJump.ExecutionToken, out _), Is.False, "Duplicate fail must be ignored.");

            SurfaceFollowCommand replanCmd = follower.Tick(pos, 0.016f);
            Assert.That(replanCmd.Kind, Is.EqualTo(SurfaceFollowCommandKind.RequestReplan));

            // Reload path, enter jump again, and let timeout expire -> triggers CancelTraversal + RequestReplan.
            follower.SetPath(pathResult, graph);
            pos = activeJump.Segment.StartPosition;
            SurfaceFollowCommand startCmd = follower.Tick(pos, 0.016f);
            if (startCmd.Kind == SurfaceFollowCommandKind.MoveAlongSurface)
            {
                startCmd = follower.Tick(activeJump.Segment.StartPosition, 0.016f);
            }

            Assert.That(startCmd.Kind, Is.EqualTo(SurfaceFollowCommandKind.StartTraversal));

            SurfaceFollowCommand timeoutCmd = follower.Tick(pos, 0.6f);
            Assert.That(timeoutCmd.Kind, Is.EqualTo(SurfaceFollowCommandKind.CancelTraversal));
            Assert.That(timeoutCmd.Traversal.State, Is.EqualTo(TraversalState.TimedOut));

            SurfaceFollowCommand afterTimeoutCmd = follower.Tick(pos, 0.016f);
            Assert.That(afterTimeoutCmd.Kind, Is.EqualTo(SurfaceFollowCommandKind.RequestReplan));
        }

        [Test]
        public void RepathScheduler_FrequentDestinationUpdates_DebouncesAndDefersDuringTraversal()
        {
            RepathPolicy policy = new RepathPolicy(
                minRepathIntervalSeconds: 0.20f,
                destinationChangeThreshold: 0.25f,
                deferDuringActiveTraversal: true,
                maxConsecutiveFailureRetries: 2,
                failureRetryCooldownSeconds: 0.10f);

            var scheduler = new RepathScheduler(policy);

            // First request executes immediately.
            scheduler.RequestDestination(new Vector2(5f, 0f));
            Assert.That(scheduler.ShouldRepathNow(0.016f, hasValidPath: false, isExecutingTraversal: false, out Vector2 target), Is.True);
            Assert.That(target, Is.EqualTo(new Vector2(5f, 0f)));
            scheduler.NotifyRepathCompleted(target, succeeded: true);

            // Small jitter below DestinationChangeThreshold must not schedule repath.
            scheduler.RequestDestination(new Vector2(5.1f, 0f));
            Assert.That(scheduler.ShouldRepathNow(0.50f, hasValidPath: true, isExecutingTraversal: false, out _), Is.False);

            // Large move every frame (0.016s): frame 0 fires immediately after the previous 0.50s idle period,
            // while the remaining 9 frames (0.144s < 0.20s) stay debounced.
            int repathCount = 0;
            for (int frame = 0; frame < 10; frame++)
            {
                scheduler.RequestDestination(new Vector2(6f + frame, 0f));
                if (scheduler.ShouldRepathNow(0.016f, hasValidPath: true, isExecutingTraversal: false, out Vector2 planned))
                {
                    repathCount++;
                    scheduler.NotifyRepathCompleted(planned, succeeded: true);
                }
            }

            Assert.That(repathCount, Is.EqualTo(1), "Only the initial post-idle frame may repath; remaining 9 frames must stay debounced.");

            // While executing traversal, even after debounce expires, repath is deferred.
            Assert.That(scheduler.ShouldRepathNow(0.10f, hasValidPath: true, isExecutingTraversal: true, out _), Is.False);

            // Once traversal finishes, deferred repath fires immediately.
            Assert.That(scheduler.ShouldRepathNow(0.016f, hasValidPath: true, isExecutingTraversal: false, out _), Is.True);
        }

        [Test]
        public void RepathScheduler_AfterFailedPlanWithNoValidPath_StrictlyEnforcesMinRepathIntervalAndHonorsForceRepath()
        {
            RepathPolicy policy = new RepathPolicy(
                minRepathIntervalSeconds: 0.25f,
                destinationChangeThreshold: 0.25f,
                deferDuringActiveTraversal: true);

            var scheduler = new RepathScheduler(policy);

            // 1. Very first request (!_hasLastPlanned) executes immediately without waiting MinRepathIntervalSeconds.
            scheduler.RequestDestination(new Vector2(2f, 4f));
            Assert.That(
                scheduler.ShouldRepathNow(0.016f, hasValidPath: false, isExecutingTraversal: false, out Vector2 firstTarget),
                Is.True,
                "Initial request before any completed plan must execute immediately.");
            Assert.That(firstTarget, Is.EqualTo(new Vector2(2f, 4f)));
            scheduler.NotifyRepathCompleted(firstTarget, succeeded: false);

            // 2. Subsequent non-forced updates on every frame while hasValidPath == false (Unreachable/InvalidGoal)
            //    must strictly obey MinRepathIntervalSeconds (0.25s) and not spam A* every frame (Sprint 8 #54).
            int earlyRepaths = 0;
            for (int frame = 1; frame <= 14; frame++)
            {
                // 14 * 0.016s = 0.224s < 0.25s
                scheduler.RequestDestination(new Vector2(2f + frame, 4f));
                if (scheduler.ShouldRepathNow(0.016f, hasValidPath: false, isExecutingTraversal: false, out Vector2 planned))
                {
                    earlyRepaths++;
                    scheduler.NotifyRepathCompleted(planned, succeeded: false);
                }
            }

            Assert.That(
                earlyRepaths,
                Is.EqualTo(0),
                "Non-forced repaths while hasValidPath == false must remain debounced within MinRepathIntervalSeconds.");

            // 3. Once elapsed time crosses MinRepathIntervalSeconds (>= 0.25s), exactly one repath fires.
            scheduler.RequestDestination(new Vector2(25f, 4f));
            Assert.That(
                scheduler.ShouldRepathNow(0.04f, hasValidPath: false, isExecutingTraversal: false, out Vector2 debouncedTarget),
                Is.True,
                "Pending destination change must fire once MinRepathIntervalSeconds elapses.");
            Assert.That(debouncedTarget, Is.EqualTo(new Vector2(25f, 4f)));
            scheduler.NotifyRepathCompleted(debouncedTarget, succeeded: false);

            // 4. Immediately after that failure, another non-forced move is again debounced,
            //    while explicit ForceRepath() executes immediately without delay.
            scheduler.RequestDestination(new Vector2(30f, 4f));
            Assert.That(
                scheduler.ShouldRepathNow(0.016f, hasValidPath: false, isExecutingTraversal: false, out _),
                Is.False,
                "Cooldown timer must reset after failed repath.");

            scheduler.ForceRepath();
            Assert.That(
                scheduler.ShouldRepathNow(0.016f, hasValidPath: false, isExecutingTraversal: false, out Vector2 forcedTarget),
                Is.True,
                "Explicit ForceRepath() must bypass MinRepathIntervalSeconds immediately.");
            Assert.That(forcedTarget, Is.EqualTo(new Vector2(30f, 4f)));
        }

        [Test]
        public void RepathScheduler_RequestDebouncedRepath_EnforcesIntervalAndSurvivesStationaryDestinationRequests()
        {
            var policy = new RepathPolicy(
                minRepathIntervalSeconds: 0.25f,
                destinationChangeThreshold: 0.25f,
                deferDuringActiveTraversal: true,
                maxConsecutiveFailureRetries: 3,
                failureRetryCooldownSeconds: 0.25f);
            var scheduler = new RepathScheduler(in policy);

            // Initial unreachable plan completes at t = 0.
            var stationaryGoal = new Vector2(12f, 4f);
            scheduler.RequestDestination(stationaryGoal);
            Assert.That(scheduler.ShouldRepathNow(0.016f, hasValidPath: false, isExecutingTraversal: false, out _), Is.True);
            scheduler.NotifyRepathCompleted(stationaryGoal, succeeded: false);

            // Repeated RequestDebouncedRepath (e.g. moving-platform BridgesChanged) + stationary SetDestination
            // calls must NOT bypass MinRepathIntervalSeconds, yet must keep the pending trigger alive.
            for (int frame = 0; frame < 14; frame++)
            {
                scheduler.RequestDebouncedRepath();
                scheduler.RequestDestination(stationaryGoal);
                Assert.That(
                    scheduler.ShouldRepathNow(0.016f, hasValidPath: false, isExecutingTraversal: false, out _),
                    Is.False,
                    "RequestDebouncedRepath must respect MinRepathIntervalSeconds (frame " + frame + ").");
            }

            // Once the full 0.25 s interval elapses (14 * 0.016 = 0.224 s; +0.032 s = 0.256 s),
            // the pending unblock check fires cleanly even though the destination never moved.
            scheduler.RequestDestination(stationaryGoal);
            Assert.That(
                scheduler.ShouldRepathNow(0.032f, hasValidPath: false, isExecutingTraversal: false, out Vector2 retryTarget),
                Is.True,
                "Debounced unblock trigger must survive stationary RequestDestination calls and fire after MinRepathIntervalSeconds.");
            Assert.That(retryTarget, Is.EqualTo(stationaryGoal));
        }

        [Test]
        public void SurfacePathFollowerAndScheduler_SteadyStateTicks_AllocateZeroBytesGc()
        {
            SurfaceGraph graph = BuildTwoPlatformJumpGraph(out AgentProfile jumper);
            var pathfinder = new SurfacePathfinder();
            var context = new PathQueryContext();
            var pathResult = new NavigationPathResult();

            PathRequest request = new PathRequest(new Vector2(-4f, 0f), new Vector2(-1.5f, 0f), jumper, maxProjectionDistance: 1f);
            Assert.That(pathfinder.FindPath(graph, request, context, pathResult), Is.EqualTo(PathStatus.Complete));

            var follower = new SurfacePathFollower();
            var scheduler = new RepathScheduler(RepathPolicy.Default);
            follower.SetPath(pathResult, graph);
            scheduler.RequestDestination(new Vector2(-1.5f, 0f));
            scheduler.NotifyRepathCompleted(new Vector2(-1.5f, 0f), succeeded: true);

            // Warmup
            for (int i = 0; i < 20; i++)
            {
                scheduler.ShouldRepathNow(0.016f, true, false, out _);
                follower.Tick(new Vector2(-3.5f, 0f), 0.016f);
            }

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 500; i++)
            {
                scheduler.ShouldRepathNow(0.016f, true, false, out _);
                follower.Tick(new Vector2(-3.5f, 0f), 0.016f);
            }

            long allocated = Math.Max(0L, GC.GetAllocatedBytesForCurrentThread() - before);
            Assert.That(allocated, Is.EqualTo(0L), "Core.Traversal steady-state ticks must allocate 0 B GC.");
        }

        private static SurfaceGraph BuildTwoPlatformJumpGraph(out AgentProfile jumper)
        {
            RawBoxSource2D[] boxes =
            {
                new RawBoxSource2D(1, new Vector2(4f, 1f), Vector2.zero, Matrix4x4.Translate(new Vector3(-3f, -0.5f, 0f))),
                new RawBoxSource2D(2, new Vector2(4f, 1f), Vector2.zero, Matrix4x4.Translate(new Vector3(3f, -0.5f, 0f)))
            };

            RawOffMeshLink2D[] links =
            {
                new RawOffMeshLink2D(10, new Vector2(-1.2f, 0f), new Vector2(1.2f, 0f), TraversalKind.Jump, isBidirectional: true)
            };

            var extractor = new GeometryExtractor2D();
            var spans = new List<DirectedSurfaceSpan>();
            extractor.Extract(boxes, Array.Empty<RawContourSource2D>(), GeometryExtractionFilter.Default, ContourNormalizationOptions.Default, spans);

            jumper = new AgentProfile(
                radius: 0.25f,
                height: 0.80f,
                traversalCapabilityMask: (uint)(TraversalCapabilities.Jump | TraversalCapabilities.Drop));

            return new SurfaceGraphBuilder().BuildFromLists(spans, links, jumper, SurfaceOrientationMath.DefaultGravityDirection);
        }
    }
}
