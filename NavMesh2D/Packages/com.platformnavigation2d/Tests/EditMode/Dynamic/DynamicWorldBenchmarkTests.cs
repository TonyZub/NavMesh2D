// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Reproducible M4 Dynamic World benchmark measuring FlushPendingUpdates latency and GC allocations.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Core.Profiles;
using PlatformNavigation2D.Core.Search;

namespace PlatformNavigation2D.Tests.EditMode.Dynamic
{
    /// <summary>
    /// Reproducible M4 baseline benchmark following <c>docs/qa/BenchmarkMethodology.md</c> and ADR-007:
    /// measures <see cref="DynamicNavigationWorld.FlushPendingUpdates"/> latency (<c>p50/p95/p99</c>)
    /// and GC allocations for idle frames, stationary obstacle toggles, moving island dock/undock,
    /// and steady-state multi-island A* queries.
    /// </summary>
    [TestFixture]
    [Category("Benchmark")]
    public sealed class DynamicWorldBenchmarkTests
    {
        private const int BenchmarkSeed = 20260004;
        private const int WarmupIterations = 100;
        private const int IdleMeasuredFrames = 1000;
        private const int DoorToggleMeasuredSamples = 1000;
        private const int IslandMoveMeasuredSamples = 500;
        private const int MultiIslandQuerySamples = 500;
        private const long ZeroGcBudgetBytes = 0L;

        [Test]
        public void Benchmark_M4DynamicUpdateBaseline_RecordsQuantilesAndEnforcesZeroGcOnIdleAndDoorToggle()
        {
            AgentProfile profile = AgentProfile.DefaultGroundWalker;
            DynamicNavigationWorld world = BuildBenchmarkWorld(
                profile,
                out int movingIslandId,
                out int[] doorIds);

            world.FlushPendingUpdates();

            double ticksToMs = 1000.0 / Stopwatch.Frequency;

            // 1. Idle frames FlushPendingUpdates (must be strictly 0 B GC).
            BenchmarkStats idleStats = MeasureIdleFlush(world, ticksToMs);

            // 2. Stationary ObstacleBlocker2D toggle + FlushPendingUpdates (must be strictly 0 B GC).
            BenchmarkStats doorStats = MeasureStationaryDoorToggle(world, doorIds[0], ticksToMs);

            // 3. Moving DynamicIsland dock/undock + FlushPendingUpdates (bridge rebuild latency + GC tracking).
            BenchmarkStats moveStats = MeasureIslandMoveFlush(world, movingIslandId, ticksToMs);

            // 4. Multi-island A* pathfinding steady-state (must be strictly 0 B GC).
            world.UpdateIslandTransform(movingIslandId, IslandTransform2D.FromPositionRotation(new Vector2(0f, -0.5f), 0f));
            world.SetObstacleBlocking(doorIds[0], false);
            world.FlushPendingUpdates();
            BenchmarkStats queryStats = MeasureMultiIslandQueries(world, profile, ticksToMs);

            string summary = string.Format(
                CultureInfo.InvariantCulture,
                "[M4_BENCHMARK] M4_DynamicUpdateBaseline (seed={0}, islands={1}, baseNodes={2}, totalNodes={3}, bridges={4}):\n"
                + "  IdleFlush (warmup={5}, n={6}): p50={7:F4} ms, p95={8:F4} ms, p99={9:F4} ms, max={10:F4} ms, totalGC={11} B\n"
                + "  DoorToggle (warmup={5}, n={12}): p50={13:F4} ms, p95={14:F4} ms, p99={15:F4} ms, max={16:F4} ms, totalGC={17} B\n"
                + "  IslandMove (warmup={5}, n={18}): p50={19:F4} ms, p95={20:F4} ms, p99={21:F4} ms, max={22:F4} ms, totalGC={23} B\n"
                + "  MultiIslandAStar (warmup={5}, n={24}): p50={25:F4} ms, p95={26:F4} ms, p99={27:F4} ms, max={28:F4} ms, totalGC={29} B",
                BenchmarkSeed,
                world.IslandCount,
                world.BaseNodeCount,
                world.TotalNodeCount,
                world.DynamicBridgeCount,
                WarmupIterations,
                IdleMeasuredFrames,
                idleStats.P50Ms,
                idleStats.P95Ms,
                idleStats.P99Ms,
                idleStats.MaxMs,
                idleStats.TotalGcBytes,
                DoorToggleMeasuredSamples,
                doorStats.P50Ms,
                doorStats.P95Ms,
                doorStats.P99Ms,
                doorStats.MaxMs,
                doorStats.TotalGcBytes,
                IslandMoveMeasuredSamples,
                moveStats.P50Ms,
                moveStats.P95Ms,
                moveStats.P99Ms,
                moveStats.MaxMs,
                moveStats.TotalGcBytes,
                MultiIslandQuerySamples,
                queryStats.P50Ms,
                queryStats.P95Ms,
                queryStats.P99Ms,
                queryStats.MaxMs,
                queryStats.TotalGcBytes);

            TestContext.Out.WriteLine(summary);

            Assert.That(
                idleStats.TotalGcBytes,
                Is.LessThanOrEqualTo(ZeroGcBudgetBytes),
                "Idle FlushPendingUpdates must allocate 0 B GC.\n" + summary);
            Assert.That(
                doorStats.TotalGcBytes,
                Is.LessThanOrEqualTo(ZeroGcBudgetBytes),
                "Stationary door toggle + FlushPendingUpdates must allocate 0 B GC.\n" + summary);
            Assert.That(
                queryStats.TotalGcBytes,
                Is.LessThanOrEqualTo(ZeroGcBudgetBytes),
                "Steady-state multi-island A* must allocate 0 B GC.\n" + summary);
        }

        private static BenchmarkStats MeasureIdleFlush(DynamicNavigationWorld world, double ticksToMs)
        {
            for (int i = 0; i < WarmupIterations; i++)
            {
                world.FlushPendingUpdates();
            }

            double[] samples = new double[IdleMeasuredFrames];
            ForceFullGc();
            long gcBefore = GC.GetAllocatedBytesForCurrentThread();

            for (int i = 0; i < IdleMeasuredFrames; i++)
            {
                long t0 = Stopwatch.GetTimestamp();
                bool changed = world.FlushPendingUpdates();
                long t1 = Stopwatch.GetTimestamp();

                Assert.That(changed, Is.False);
                samples[i] = (t1 - t0) * ticksToMs;
            }

            long gcAfter = GC.GetAllocatedBytesForCurrentThread();
            return ComputeStats(samples, Math.Max(0L, gcAfter - gcBefore));
        }

        private static BenchmarkStats MeasureStationaryDoorToggle(
            DynamicNavigationWorld world,
            int doorId,
            double ticksToMs)
        {
            for (int i = 0; i < WarmupIterations; i++)
            {
                world.SetObstacleBlocking(doorId, (i & 1) == 0);
                world.FlushPendingUpdates();
            }

            double[] samples = new double[DoorToggleMeasuredSamples];
            ForceFullGc();
            long gcBefore = GC.GetAllocatedBytesForCurrentThread();

            for (int i = 0; i < DoorToggleMeasuredSamples; i++)
            {
                bool blocking = (i & 1) == 0;
                long t0 = Stopwatch.GetTimestamp();
                world.SetObstacleBlocking(doorId, blocking);
                world.FlushPendingUpdates();
                long t1 = Stopwatch.GetTimestamp();

                samples[i] = (t1 - t0) * ticksToMs;
            }

            long gcAfter = GC.GetAllocatedBytesForCurrentThread();
            return ComputeStats(samples, Math.Max(0L, gcAfter - gcBefore));
        }

        private static BenchmarkStats MeasureIslandMoveFlush(
            DynamicNavigationWorld world,
            int movingIslandId,
            double ticksToMs)
        {
            IslandTransform2D dockedPose = IslandTransform2D.FromPositionRotation(new Vector2(0f, -0.5f), 0f);
            IslandTransform2D undockedPose = IslandTransform2D.FromPositionRotation(new Vector2(0f, -3.5f), 0f);

            for (int i = 0; i < WarmupIterations; i++)
            {
                world.UpdateIslandTransform(movingIslandId, (i & 1) == 0 ? dockedPose : undockedPose);
                world.FlushPendingUpdates();
            }

            double[] samples = new double[IslandMoveMeasuredSamples];
            ForceFullGc();
            long gcBefore = GC.GetAllocatedBytesForCurrentThread();

            for (int i = 0; i < IslandMoveMeasuredSamples; i++)
            {
                IslandTransform2D pose = (i & 1) == 0 ? dockedPose : undockedPose;
                long t0 = Stopwatch.GetTimestamp();
                world.UpdateIslandTransform(movingIslandId, pose);
                world.FlushPendingUpdates();
                long t1 = Stopwatch.GetTimestamp();

                samples[i] = (t1 - t0) * ticksToMs;
            }

            long gcAfter = GC.GetAllocatedBytesForCurrentThread();
            return ComputeStats(samples, Math.Max(0L, gcAfter - gcBefore));
        }

        private static BenchmarkStats MeasureMultiIslandQueries(
            DynamicNavigationWorld world,
            in AgentProfile profile,
            double ticksToMs)
        {
            var pathfinder = new SurfacePathfinder();
            var context = new PathQueryContext();
            var result = new NavigationPathResult(128);
            context.EnsureCapacity(world.TotalNodeCount + 16);

            var random = new System.Random(BenchmarkSeed);
            Vector2[] startPool =
            {
                new Vector2(-11f, 0f),
                new Vector2(-8f, 0f),
                new Vector2(-5f, 0f)
            };
            Vector2[] goalPool =
            {
                new Vector2(5f, 0f),
                new Vector2(10f, 0f),
                new Vector2(18f, 0f)
            };

            PathRequest[] requests = new PathRequest[MultiIslandQuerySamples];
            for (int i = 0; i < MultiIslandQuerySamples; i++)
            {
                Vector2 start = startPool[random.Next(startPool.Length)];
                Vector2 goal = goalPool[random.Next(goalPool.Length)];
                requests[i] = new PathRequest(start, goal, profile, maxProjectionDistance: 1.5f);
            }

            for (int i = 0; i < WarmupIterations; i++)
            {
                pathfinder.FindPath(world, requests[i % requests.Length], context, result);
            }

            double[] samples = new double[MultiIslandQuerySamples];
            int completeCount = 0;

            ForceFullGc();
            long gcBefore = GC.GetAllocatedBytesForCurrentThread();

            for (int i = 0; i < MultiIslandQuerySamples; i++)
            {
                long t0 = Stopwatch.GetTimestamp();
                PathStatus status = pathfinder.FindPath(world, requests[i], context, result);
                long t1 = Stopwatch.GetTimestamp();

                if (status == PathStatus.Complete)
                {
                    completeCount++;
                }

                samples[i] = (t1 - t0) * ticksToMs;
            }

            long gcAfter = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(completeCount, Is.EqualTo(MultiIslandQuerySamples));
            return ComputeStats(samples, Math.Max(0L, gcAfter - gcBefore));
        }

        private static DynamicNavigationWorld BuildBenchmarkWorld(
            in AgentProfile profile,
            out int movingIslandId,
            out int[] doorIds)
        {
            SurfaceGraph staticGraph = BuildMultiRectGraph(
                new[]
                {
                    new Rect(-14f, -1f, 10f, 1f), // Left shore: x in [-14, -4]
                    new Rect(4f, -1f, 10f, 1f),   // Right corridor: x in [4, 14]
                    new Rect(18f, -1f, 6f, 1f),   // Far outpost: x in [18, 24]
                    new Rect(-32f, -1f, 10f, 1f)  // Distant isolated platform
                },
                profile);

            SurfaceGraph movingPlatformGraph = BuildSingleRectGraph(7.4f, 1f, profile);
            SurfaceGraph bridgeGraph = BuildSingleRectGraph(3.4f, 1f, profile);
            SurfaceGraph auxIslandGraph = BuildSingleRectGraph(5.0f, 1f, profile);

            var world = new DynamicNavigationWorld(profile);
            world.SetStaticIsland(staticGraph);

            movingIslandId = world.RegisterIsland(
                movingPlatformGraph,
                SurfaceMobility.DynamicIsland,
                IslandTransform2D.FromPositionRotation(new Vector2(0f, -0.5f), 0f));
            world.RegisterIsland(
                bridgeGraph,
                SurfaceMobility.DynamicIsland,
                IslandTransform2D.FromPositionRotation(new Vector2(16f, -0.5f), 0f));
            world.RegisterIsland(
                auxIslandGraph,
                SurfaceMobility.DynamicIsland,
                IslandTransform2D.FromPositionRotation(new Vector2(-27f, 4f), 0f));
            world.RegisterIsland(
                auxIslandGraph,
                SurfaceMobility.DynamicIsland,
                IslandTransform2D.FromPositionRotation(new Vector2(9f, 5f), 0f));

            doorIds = new int[4];
            doorIds[0] = world.RegisterObstacle(new ObstacleBlocker2D(1, 501, new Vector2(9.0f, 0.8f), new Vector2(0.4f, 0.9f), isBlocking: false));
            doorIds[1] = world.RegisterObstacle(new ObstacleBlocker2D(2, 502, new Vector2(-9.0f, 0.8f), new Vector2(0.4f, 0.9f), isBlocking: false));
            doorIds[2] = world.RegisterObstacle(new ObstacleBlocker2D(3, 503, new Vector2(21.0f, 0.8f), new Vector2(0.4f, 0.9f), isBlocking: false));
            doorIds[3] = world.RegisterObstacle(new ObstacleBlocker2D(4, 504, new Vector2(-27.0f, 0.8f), new Vector2(0.4f, 0.9f), isBlocking: false));

            return world;
        }

        private static SurfaceGraph BuildSingleRectGraph(float width, float height, in AgentProfile profile)
        {
            return BuildMultiRectGraph(
                new[] { new Rect(-width * 0.5f, -height * 0.5f, width, height) },
                profile);
        }

        private static SurfaceGraph BuildMultiRectGraph(Rect[] rects, in AgentProfile profile)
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

            return new SurfaceGraphBuilder().BuildFromList(spans, profile, SurfaceOrientationMath.DefaultGravityDirection);
        }

        private static void ForceFullGc()
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }

        private static BenchmarkStats ComputeStats(double[] samples, long totalGcBytes)
        {
            Array.Sort(samples);
            return new BenchmarkStats(
                GetPercentile(samples, 0.50),
                GetPercentile(samples, 0.95),
                GetPercentile(samples, 0.99),
                samples[samples.Length - 1],
                totalGcBytes);
        }

        private static double GetPercentile(double[] sortedValues, double percentile)
        {
            int index = (int)Math.Ceiling(percentile * sortedValues.Length) - 1;
            index = Math.Max(0, Math.Min(sortedValues.Length - 1, index));
            return sortedValues[index];
        }

        private readonly struct BenchmarkStats
        {
            public double P50Ms { get; }
            public double P95Ms { get; }
            public double P99Ms { get; }
            public double MaxMs { get; }
            public long TotalGcBytes { get; }

            public BenchmarkStats(double p50Ms, double p95Ms, double p99Ms, double maxMs, long totalGcBytes)
            {
                P50Ms = p50Ms;
                P95Ms = p95Ms;
                P99Ms = p99Ms;
                MaxMs = maxMs;
                TotalGcBytes = totalGcBytes;
            }
        }
    }
}
