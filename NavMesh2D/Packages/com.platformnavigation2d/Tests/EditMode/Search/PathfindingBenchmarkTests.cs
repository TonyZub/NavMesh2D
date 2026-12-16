// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Reproducible M2 pathfinding benchmark asserting 0 B/query GC allocations and latency quantiles.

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

namespace PlatformNavigation2D.Tests.EditMode.Search
{
    /// <summary>
    /// Reproducible M2 baseline benchmark following <c>docs/qa/BenchmarkMethodology.md</c>:
    /// warmup + 1000 A* pathfinding queries over a multi-level surface graph with a hard
    /// assertion of 0 B steady-state GC allocations per query.
    /// </summary>
    [TestFixture]
    [Category("Benchmark")]
    public sealed class PathfindingBenchmarkTests
    {
        private const int BenchmarkSeed = 20260002;
        private const int PlatformCount = 120;
        private const int WarmupQueries = 100;
        private const int MeasuredQueries = 1000;
        private const long MaxSteadyStateTotalGcBytes = 0L;

        [Test]
        public void Benchmark_M2PathfindingBaseline1000Queries_RecordsQuantilesAndZeroSteadyStateGc()
        {
            var random = new System.Random(BenchmarkSeed);
            SurfaceGraph graph = BuildMultiLevelBenchmarkGraph(random, out AgentProfile profile);

            Assert.That(graph.NodeCount, Is.GreaterThanOrEqualTo(200));
            Assert.That(graph.EdgeCount, Is.GreaterThanOrEqualTo(400));

            PathRequest[] requests = BuildDeterministicQueries(random, graph, profile, MeasuredQueries);
            var pathfinder = new SurfacePathfinder();
            var context = new PathQueryContext();
            var result = new NavigationPathResult(256);

            context.EnsureCapacity(graph.NodeCount);

            // Warmup: stabilize JIT and internal buffers before measuring latency and GC.
            for (int i = 0; i < WarmupQueries; i++)
            {
                pathfinder.FindPath(graph, requests[i % requests.Length], context, result);
            }

            double[] sampleMilliseconds = new double[MeasuredQueries];
            int[] expandedNodesSamples = new int[MeasuredQueries];
            int completeCount = 0;
            double ticksToMilliseconds = 1000.0 / Stopwatch.Frequency;

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            long gcBytesBefore = GC.GetAllocatedBytesForCurrentThread();

            for (int i = 0; i < MeasuredQueries; i++)
            {
                long startTimestamp = Stopwatch.GetTimestamp();
                PathStatus status = pathfinder.FindPath(graph, requests[i], context, result);
                long endTimestamp = Stopwatch.GetTimestamp();

                sampleMilliseconds[i] = (endTimestamp - startTimestamp) * ticksToMilliseconds;
                expandedNodesSamples[i] = result.ExpandedNodes;
                if (status == PathStatus.Complete)
                {
                    completeCount++;
                }
            }

            long gcBytesAfter = GC.GetAllocatedBytesForCurrentThread();
            long totalAllocatedBytes = Math.Max(0L, gcBytesAfter - gcBytesBefore);
            long bytesPerQuery = totalAllocatedBytes / MeasuredQueries;

            Array.Sort(sampleMilliseconds);
            Array.Sort(expandedNodesSamples);

            double p50Ms = GetPercentile(sampleMilliseconds, 0.50);
            double p95Ms = GetPercentile(sampleMilliseconds, 0.95);
            double p99Ms = GetPercentile(sampleMilliseconds, 0.99);
            int expandedP50 = GetIntPercentile(expandedNodesSamples, 0.50);
            int expandedP95 = GetIntPercentile(expandedNodesSamples, 0.95);
            int expandedMax = expandedNodesSamples[expandedNodesSamples.Length - 1];

            string summary = string.Format(
                CultureInfo.InvariantCulture,
                "[M2_BENCHMARK] M2_PathfindingBaseline (seed={0}, nodes={1}, edges={2}, warmup={3}, queries={4}, complete={5}): "
                + "p50={6:F4} ms, p95={7:F4} ms, p99={8:F4} ms, expanded(p50/p95/max)={9}/{10}/{11}, "
                + "totalGC={12} B, gcPerQuery={13} B",
                BenchmarkSeed,
                graph.NodeCount,
                graph.EdgeCount,
                WarmupQueries,
                MeasuredQueries,
                completeCount,
                p50Ms,
                p95Ms,
                p99Ms,
                expandedP50,
                expandedP95,
                expandedMax,
                totalAllocatedBytes,
                bytesPerQuery);

            TestContext.Out.WriteLine(summary);

            Assert.That(completeCount, Is.EqualTo(MeasuredQueries), summary);
            Assert.That(totalAllocatedBytes, Is.LessThanOrEqualTo(MaxSteadyStateTotalGcBytes), summary);
        }

        private static SurfaceGraph BuildMultiLevelBenchmarkGraph(System.Random random, out AgentProfile profile)
        {
            // Create a connected multi-level terrace of 120 stepped platforms (240+ routing nodes)
            // using the real GeometryExtractor2D + SurfaceGraphBuilder pipeline.
            AreaCostTable costs = AreaCostTable.Default
                .WithAreaCost(1, 2.0f)
                .WithAreaCost(2, 3.5f);

            profile = new AgentProfile(
                radius: 0.30f,
                height: 0.85f,
                maxGroundSlopeDegrees: 45f,
                orientationMode: AgentOrientationMode.GroundOnly,
                attachmentMode: SurfaceAttachmentMode.GravityBound,
                maxStepHeight: 0.40f,
                areaCosts: costs);

            RawBoxSource2D[] boxes = new RawBoxSource2D[PlatformCount];
            float currentX = 0f;
            float currentY = 0f;

            for (int i = 0; i < PlatformCount; i++)
            {
                float width = 2.5f + (float)(random.NextDouble() * 1.5);
                float stepDeltaY = (float)((random.NextDouble() * 0.56) - 0.28);
                currentY = Mathf.Clamp(currentY + stepDeltaY, -4f, 4f);
                byte areaId = (byte)(i % 3);

                Vector3 center = new Vector3(currentX + (width * 0.5f), currentY - 0.25f, 0f);
                boxes[i] = new RawBoxSource2D(
                    sourceId: 5000 + i,
                    size: new Vector2(width, 0.5f),
                    offset: Vector2.zero,
                    localToWorld: Matrix4x4.Translate(center),
                    areaId: areaId);

                currentX += width + 0.05f;
            }

            var extractor = new GeometryExtractor2D();
            var spans = new List<DirectedSurfaceSpan>(PlatformCount * 4);
            extractor.Extract(
                boxes,
                Array.Empty<RawContourSource2D>(),
                GeometryExtractionFilter.Default,
                ContourNormalizationOptions.Default,
                spans);

            var builder = new SurfaceGraphBuilder();
            return builder.BuildFromList(spans, profile);
        }

        private static PathRequest[] BuildDeterministicQueries(
            System.Random random,
            SurfaceGraph graph,
            in AgentProfile profile,
            int count)
        {
            PathRequest[] requests = new PathRequest[count];
            int subspanCount = graph.SubspanCount;

            for (int i = 0; i < count; i++)
            {
                int startIdx = random.Next(0, subspanCount);
                int goalIdx = random.Next(0, subspanCount);

                Vector2 start = EvaluateSubspan(graph, startIdx, (float)random.NextDouble());
                Vector2 goal = EvaluateSubspan(graph, goalIdx, (float)random.NextDouble());

                requests[i] = new PathRequest(start, goal, profile, maxProjectionDistance: 2f);
            }

            return requests;
        }

        private static Vector2 EvaluateSubspan(SurfaceGraph graph, int subspanId, float fraction)
        {
            WalkableSubspan subspan = graph.GetSubspan(subspanId);
            DirectedSurfaceSpan span = graph.GetSpan(subspan.SpanId);
            return span.EvaluatePoint(Mathf.Lerp(subspan.StartT, subspan.EndT, fraction));
        }

        private static double GetPercentile(double[] sortedValues, double percentile)
        {
            int index = (int)Math.Ceiling(percentile * sortedValues.Length) - 1;
            int clampedIndex = Math.Max(0, Math.Min(sortedValues.Length - 1, index));
            return sortedValues[clampedIndex];
        }

        private static int GetIntPercentile(int[] sortedValues, double percentile)
        {
            int index = (int)Math.Ceiling(percentile * sortedValues.Length) - 1;
            int clampedIndex = Math.Max(0, Math.Min(sortedValues.Length - 1, index));
            return sortedValues[clampedIndex];
        }
    }
}
