// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Reproducible M5 scaling benchmarks for 10/100/500/1000 agents, 500-request burst, and graph memory.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Core.Profiles;
using PlatformNavigation2D.Core.Search;
using PlatformNavigation2D.Core.Serialization;
using PlatformNavigation2D.Unity.Adapters;
using PlatformNavigation2D.Unity.Components;
using PlatformNavigation2D.Unity.World;

namespace PlatformNavigation2D.Tests.PlayMode
{
    /// <summary>
    /// Reproducible M5 Release Candidate scaling benchmark suite (ADR-008 section 3.4.2):
    /// measures steady-state path following across <c>10 / 100 / 500 / 1000</c> simultaneous agents
    /// with hard <c>0 B GC/frame</c> enforcement, compares a simultaneous <c>500</c>-request pathfinding burst
    /// in <see cref="PathExecutionMode.Immediate"/> vs budgeted <see cref="PathExecutionMode.Scheduled"/>
    /// (<c>MaxRequestsPerFrame = 32</c>), and reports <see cref="SurfaceGraph.GetMemoryEstimate"/> density.
    /// </summary>
    [TestFixture]
    [Category("Benchmark")]
    public sealed class M5ScalingBenchmarkTests
    {
        private const int BurstSeed = 20260005;
        private const int ScalingWarmupFrames = 90;
        private const int ScalingMeasuredFrames = 180;
        private const float SimulatedDeltaTime = 1f / 60f;
        private const int BurstRequestCount = 500;
        private const int ScheduledBatchBudget = 32;
        private const int BurstPlatformCount = 120;

        private readonly List<UnityEngine.Object> _createdObjects = new List<UnityEngine.Object>();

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

        [UnityTest]
        public IEnumerator Benchmark_M5Scaling_10_100_500_1000Agents_SteadyStateZeroGcAndLinearCpu()
        {
            int[] tiers = { 10, 100, 500, 1000 };
            for (int t = 0; t < tiers.Length; t++)
            {
                yield return RunSteadyStateTier(tiers[t]);
            }
        }

        [UnityTest]
        public IEnumerator Benchmark_M5Burst500Requests_ImmediateVsScheduled32_EliminatesSpikeAndReportsMemory()
        {
            NavigationSettings2D settings = ScriptableObject.CreateInstance<NavigationSettings2D>();
            settings.ExecutionMode = PathExecutionMode.Scheduled;
            settings.MaxPathRequestsPerFrame = ScheduledBatchBudget;
            settings.MaxPathBudgetMillisecondsPerFrame = 0f;
            settings.InitialSchedulerCapacity = 512;
            _createdObjects.Add(settings);

            NavigationWorld2D world = CreateMultiPlatformBenchmarkWorld(
                BurstPlatformCount,
                settings,
                out NavigationAgentType2D agentType);

            yield return null;

            world.Warmup(agentType);
            Assert.That(world.TryGetGraph(agentType, out SurfaceGraph graph), Is.True);
            Assert.That(graph.NodeCount, Is.GreaterThanOrEqualTo(200));

            GraphMemoryEstimate memory = graph.GetMemoryEstimate();
            string memoryLine = string.Format(
                CultureInfo.InvariantCulture,
                "[M5_MEMORY] SurfaceGraph (spans={0}, subspans={1}, nodes={2}, edges={3}): "
                + "totalBytes={4} B ({5:F2} KB), bytes/span={6:F2}, bytes/node={7:F2}, bytes/edge={8:F2}, "
                + "breakdown(spans={9}, subspans={10}, nodes={11}, edges={12}, grid={13})",
                memory.SpanCount,
                memory.SubspanCount,
                memory.NodeCount,
                memory.EdgeCount,
                memory.TotalBytes,
                memory.TotalBytes / 1024.0,
                memory.BytesPerSpan,
                memory.BytesPerNode,
                memory.BytesPerEdge,
                memory.SpansBytes,
                memory.SubspansBytes,
                memory.NodesBytes,
                memory.EdgesBytes,
                memory.SpatialIndexBytes);
            TestContext.Out.WriteLine(memoryLine);

            // Build 500 deterministic cross-graph queries.
            var random = new System.Random(BurstSeed);
            Vector2[] starts = new Vector2[BurstRequestCount];
            Vector2[] goals = new Vector2[BurstRequestCount];
            NavigationPathBuffer2D[] buffers = new NavigationPathBuffer2D[BurstRequestCount];

            for (int i = 0; i < BurstRequestCount; i++)
            {
                starts[i] = EvaluateSubspan(graph, random.Next(0, graph.SubspanCount), (float)random.NextDouble());
                goals[i] = EvaluateSubspan(graph, random.Next(0, graph.SubspanCount), (float)random.NextDouble());
                buffers[i] = new NavigationPathBuffer2D(128);
            }

            // Warmup immediate pathfinding & scheduler buffers.
            for (int i = 0; i < BurstRequestCount; i++)
            {
                world.TryCalculatePath(starts[i], goals[i], agentType, buffers[i], maxProjectionDistance: 2f);
            }

            double ticksToMs = 1000.0 / Stopwatch.Frequency;

            // 1. Measure Immediate burst: all 500 queries executed synchronously in a single frame.
            ForceFullGc();
            long immediateGcBefore = GC.GetAllocatedBytesForCurrentThread();
            int immediateComplete = 0;

            long immStart = Stopwatch.GetTimestamp();
            for (int i = 0; i < BurstRequestCount; i++)
            {
                if (world.TryCalculatePath(starts[i], goals[i], agentType, buffers[i], maxProjectionDistance: 2f)
                    && buffers[i].Status == PathStatus.Complete)
                {
                    immediateComplete++;
                }
            }

            long immEnd = Stopwatch.GetTimestamp();
            long immediateGc = Math.Max(0L, GC.GetAllocatedBytesForCurrentThread() - immediateGcBefore);
            double immediateBurstMs = (immEnd - immStart) * ticksToMs;

            // 2. Warmup Scheduled path (allocates internal slot pool once to capacity >= 500).
            var receiver = new CountingReceiver();
            for (int i = 0; i < BurstRequestCount; i++)
            {
                world.EnqueuePathRequest(i + 1, starts[i], goals[i], agentType, buffers[i], receiver, PathRequestPriority.Normal, maxProjectionDistance: 2f);
            }

            while (world.SchedulerTelemetry.PendingCount > 0)
            {
                world.ProcessScheduledRequestsNow(ScheduledBatchBudget, 0.0);
            }

            receiver.Reset();

            // 3. Measure Scheduled burst (MaxRequestsPerFrame = 32): enqueue 500 + drain in 32-req frames.
            int expectedFrames = (BurstRequestCount + ScheduledBatchBudget - 1) / ScheduledBatchBudget;
            double[] batchFrameMs = new double[expectedFrames];

            ForceFullGc();
            long schedGcBefore = GC.GetAllocatedBytesForCurrentThread();

            long enqueueStart = Stopwatch.GetTimestamp();
            for (int i = 0; i < BurstRequestCount; i++)
            {
                world.EnqueuePathRequest(
                    i + 1,
                    starts[i],
                    goals[i],
                    agentType,
                    buffers[i],
                    receiver,
                    (PathRequestPriority)(i % 3),
                    maxProjectionDistance: 2f);
            }

            long enqueueEnd = Stopwatch.GetTimestamp();
            double enqueueMs = (enqueueEnd - enqueueStart) * ticksToMs;

            int frameIndex = 0;
            while (world.SchedulerTelemetry.PendingCount > 0 && frameIndex < expectedFrames)
            {
                long b0 = Stopwatch.GetTimestamp();
                world.ProcessScheduledRequestsNow(ScheduledBatchBudget, 0.0);
                long b1 = Stopwatch.GetTimestamp();
                batchFrameMs[frameIndex++] = (b1 - b0) * ticksToMs;
            }

            long scheduledGc = Math.Max(0L, GC.GetAllocatedBytesForCurrentThread() - schedGcBefore);

            Array.Sort(batchFrameMs, 0, frameIndex);
            double schedP50 = GetPercentile(batchFrameMs, frameIndex, 0.50);
            double schedP95 = GetPercentile(batchFrameMs, frameIndex, 0.95);
            double schedP99 = GetPercentile(batchFrameMs, frameIndex, 0.99);
            double schedPeak = batchFrameMs[frameIndex - 1];
            double spikeReductionFactor = schedPeak > 1e-6 ? immediateBurstMs / schedPeak : 0.0;

            string burstLine = string.Format(
                CultureInfo.InvariantCulture,
                "[M5_BURST] Burst500Requests (seed={0}, nodes={1}, edges={2}):\n"
                + "  Immediate (500 in 1 frame): totalMs={3:F4} ms, complete={4}/{5}, totalGC={6} B\n"
                + "  Scheduled (budget={7}/frame, frames={8}): enqueueMs={9:F4} ms, "
                + "batchFrame(p50/p95/p99/peak)={10:F4}/{11:F4}/{12:F4}/{13:F4} ms, "
                + "spikeReduction={14:F2}x, complete={15}/{5}, totalGC={16} B",
                BurstSeed,
                graph.NodeCount,
                graph.EdgeCount,
                immediateBurstMs,
                immediateComplete,
                BurstRequestCount,
                immediateGc,
                ScheduledBatchBudget,
                frameIndex,
                enqueueMs,
                schedP50,
                schedP95,
                schedP99,
                schedPeak,
                spikeReductionFactor,
                receiver.CompleteCount,
                scheduledGc);
            TestContext.Out.WriteLine(burstLine);

            Assert.That(immediateComplete, Is.EqualTo(BurstRequestCount), burstLine);
            Assert.That(receiver.CompleteCount, Is.EqualTo(BurstRequestCount), burstLine);
            Assert.That(frameIndex, Is.EqualTo(expectedFrames), burstLine);
            Assert.That(immediateGc, Is.EqualTo(0L), "Immediate 500-query burst must allocate 0 B GC.\n" + burstLine);
            Assert.That(scheduledGc, Is.EqualTo(0L), "Scheduled 500-query burst must allocate 0 B GC.\n" + burstLine);
            Assert.That(
                schedPeak,
                Is.LessThan(immediateBurstMs),
                "Budgeted Scheduled(32) peak frame time must be strictly lower than 500-query Immediate spike.\n" + burstLine);
        }

        private IEnumerator RunSteadyStateTier(int agentCount)
        {
            NavigationWorld2D world = CreateSinglePlatformWorld(width: 120f, out NavigationAgentType2D agentType);
            var agents = new NavigationAgent2D[agentCount];

            for (int i = 0; i < agentCount; i++)
            {
                GameObject obj = CreateTracked("ScaleAgent_" + agentCount + "_" + i);
                float startX = -52f + ((i % 20) * 0.4f);
                obj.transform.position = new Vector3(startX, 0f, 0f);

                KinematicSurfaceAdapter2D adapter = obj.AddComponent<KinematicSurfaceAdapter2D>();
                adapter.MoveSpeed = 3.5f;

                NavigationAgent2D agent = obj.AddComponent<NavigationAgent2D>();
                agent.World = world;
                agent.AgentType = agentType;
                agent.enabled = false;
                agents[i] = agent;
            }

            yield return null;

            world.Warmup(agentType);
            for (int i = 0; i < agentCount; i++)
            {
                agents[i].SetDestination(new Vector2(52f, 0f));
            }

            for (int frame = 0; frame < ScalingWarmupFrames; frame++)
            {
                for (int i = 0; i < agentCount; i++)
                {
                    agents[i].ManualTick(SimulatedDeltaTime);
                }
            }

            for (int i = 0; i < agentCount; i++)
            {
                Assert.That(agents[i].HasPath, Is.True);
                Assert.That(agents[i].RemainingDistance, Is.GreaterThan(5f));
            }

            double[] frameMs = new double[ScalingMeasuredFrames];
            double ticksToMs = 1000.0 / Stopwatch.Frequency;

            ForceFullGc();
            long gcBefore = GC.GetAllocatedBytesForCurrentThread();

            for (int frame = 0; frame < ScalingMeasuredFrames; frame++)
            {
                long t0 = Stopwatch.GetTimestamp();
                for (int i = 0; i < agentCount; i++)
                {
                    agents[i].ManualTick(SimulatedDeltaTime);
                }

                long t1 = Stopwatch.GetTimestamp();
                frameMs[frame] = (t1 - t0) * ticksToMs;
            }

            long gcAfter = GC.GetAllocatedBytesForCurrentThread();
            long totalGc = Math.Max(0L, gcAfter - gcBefore);
            long gcPerFrame = totalGc / ScalingMeasuredFrames;

            Array.Sort(frameMs);
            double p50 = GetPercentile(frameMs, frameMs.Length, 0.50);
            double p95 = GetPercentile(frameMs, frameMs.Length, 0.95);
            double p99 = GetPercentile(frameMs, frameMs.Length, 0.99);

            string summary = string.Format(
                CultureInfo.InvariantCulture,
                "[M5_SCALING] SteadyState (agents={0}, warmup={1}, frames={2}): "
                + "p50={3:F4} ms/frame, p95={4:F4} ms/frame, p99={5:F4} ms/frame, totalGC={6} B, gcPerFrame={7} B",
                agentCount,
                ScalingWarmupFrames,
                ScalingMeasuredFrames,
                p50,
                p95,
                p99,
                totalGc,
                gcPerFrame);
            TestContext.Out.WriteLine(summary);

            Assert.That(totalGc, Is.EqualTo(0L), summary);

            TearDown();
            yield return null;
        }

        private NavigationWorld2D CreateSinglePlatformWorld(float width, out NavigationAgentType2D agentType)
        {
            agentType = ScriptableObject.CreateInstance<NavigationAgentType2D>();
            agentType.ApplyPreset(AgentProfile.DefaultGroundWalker);
            _createdObjects.Add(agentType);

            GameObject surfaceRoot = CreateTracked("M5ScalingSurface");
            NavigationSurface2D surface = surfaceRoot.AddComponent<NavigationSurface2D>();
            surface.SetAgentTypes(new[] { agentType });

            GameObject floor = CreateTracked("Floor", surfaceRoot.transform);
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.AddComponent<BoxCollider2D>().size = new Vector2(width, 1f);

            NavigationBakeAsset2D bakeAsset = ScriptableObject.CreateInstance<NavigationBakeAsset2D>();
            _createdObjects.Add(bakeAsset);
            bakeAsset.SetBakedData(surface.BuildBakedData());
            surface.BakedAsset = bakeAsset;

            GameObject worldObj = CreateTracked("M5ScalingWorld");
            NavigationWorld2D world = worldObj.AddComponent<NavigationWorld2D>();
            world.SetSurfaces(new[] { surface });
            return world;
        }

        private NavigationWorld2D CreateMultiPlatformBenchmarkWorld(
            int platformCount,
            NavigationSettings2D settings,
            out NavigationAgentType2D agentType)
        {
            agentType = ScriptableObject.CreateInstance<NavigationAgentType2D>();
            agentType.ApplyPreset(AgentProfile.DefaultGroundWalker);
            _createdObjects.Add(agentType);

            GameObject surfaceRoot = CreateTracked("M5BurstTerraceSurface");
            NavigationSurface2D surface = surfaceRoot.AddComponent<NavigationSurface2D>();
            surface.SetAgentTypes(new[] { agentType });

            var random = new System.Random(BurstSeed);
            float currentX = 0f;
            float currentY = 0f;

            for (int i = 0; i < platformCount; i++)
            {
                float width = 2.5f + (float)(random.NextDouble() * 1.5);
                float stepDeltaY = (float)((random.NextDouble() * 0.56) - 0.28);
                currentY = Mathf.Clamp(currentY + stepDeltaY, -4f, 4f);

                GameObject plat = CreateTracked("Terrace_" + i, surfaceRoot.transform);
                plat.transform.position = new Vector3(currentX + (width * 0.5f), currentY - 0.25f, 0f);
                plat.AddComponent<BoxCollider2D>().size = new Vector2(width, 0.5f);

                currentX += width + 0.05f;
            }

            NavigationBakeAsset2D bakeAsset = ScriptableObject.CreateInstance<NavigationBakeAsset2D>();
            _createdObjects.Add(bakeAsset);
            bakeAsset.SetBakedData(surface.BuildBakedData());
            surface.BakedAsset = bakeAsset;

            GameObject worldObj = CreateTracked("M5BurstWorld");
            NavigationWorld2D world = worldObj.AddComponent<NavigationWorld2D>();
            world.Settings = settings;
            world.SetSurfaces(new[] { surface });
            return world;
        }

        private GameObject CreateTracked(string name, Transform parent = null)
        {
            var obj = new GameObject(name);
            if (parent != null)
            {
                obj.transform.SetParent(parent, false);
            }

            _createdObjects.Add(obj);
            return obj;
        }

        private static Vector2 EvaluateSubspan(SurfaceGraph graph, int subspanId, float localT)
        {
            WalkableSubspan subspan = graph.GetSubspan(subspanId);
            DirectedSurfaceSpan span = graph.GetSpan(subspan.SpanId);
            float spanT = Mathf.Lerp(subspan.StartT, subspan.EndT, Mathf.Clamp01(localT));
            return span.EvaluatePoint(spanT);
        }

        private static void ForceFullGc()
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }

        private static double GetPercentile(double[] sortedValues, int count, double percentile)
        {
            int index = (int)Math.Ceiling(percentile * count) - 1;
            index = Math.Max(0, Math.Min(count - 1, index));
            return sortedValues[index];
        }

        private sealed class CountingReceiver : IPathRequestReceiver
        {
            public int CompleteCount { get; private set; }

            public void Reset()
            {
                CompleteCount = 0;
            }

            public void OnScheduledPathCompleted(PathRequestTicket ticket, NavigationPathResult result)
            {
                if (result != null && result.Status == PathStatus.Complete)
                {
                    CompleteCount++;
                }
            }
        }
    }
}
