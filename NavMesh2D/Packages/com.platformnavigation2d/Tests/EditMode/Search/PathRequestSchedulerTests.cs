// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: EditMode verification suite for PathRequestScheduler and SurfaceGraph memory estimation (ADR-008).

using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Core.Profiles;
using PlatformNavigation2D.Core.Search;

namespace PlatformNavigation2D.Tests.EditMode.Search
{
    /// <summary>
    /// Verifies <see cref="PathRequestScheduler"/> priority FIFO ordering, <c>O(1)</c> requester coalescence,
    /// instant cancellation, batch budgets, reentrancy safety, 0 B GC steady-state execution over 1000 tickets,
    /// and reflection-free <see cref="SurfaceGraph.GetMemoryEstimate"/> calculations (see ADR-008).
    /// </summary>
    [TestFixture]
    public sealed class PathRequestSchedulerTests
    {
        [Test]
        public void PriorityOrder_HighNormalLow_ExecutesStrictlyByPriorityWithFifoWithinTier()
        {
            SurfaceGraph graph = BuildSimpleFloorGraph(width: 20f, out AgentProfile profile);
            var scheduler = new PathRequestScheduler(initialCapacity: 32, initialQueryNodeCapacity: 32);
            var receiver = new RecordingReceiver();

            // Enqueue mixed tiers so execution order must reorder by priority while preserving FIFO per tier.
            var buffers = new NavigationPathResult[6];
            for (int i = 0; i < buffers.Length; i++)
            {
                buffers[i] = new NavigationPathResult();
            }

            PathRequestTicket low1 = scheduler.Enqueue(1, MakeRequest(-8f, -1f, profile), buffers[0], receiver, PathRequestPriority.Low);
            PathRequestTicket norm1 = scheduler.Enqueue(2, MakeRequest(-8f, 0f, profile), buffers[1], receiver, PathRequestPriority.Normal);
            PathRequestTicket high1 = scheduler.Enqueue(3, MakeRequest(-8f, 1f, profile), buffers[2], receiver, PathRequestPriority.High);
            PathRequestTicket low2 = scheduler.Enqueue(4, MakeRequest(-8f, 2f, profile), buffers[3], receiver, PathRequestPriority.Low);
            PathRequestTicket high2 = scheduler.Enqueue(5, MakeRequest(-8f, 3f, profile), buffers[4], receiver, PathRequestPriority.High);
            PathRequestTicket norm2 = scheduler.Enqueue(6, MakeRequest(-8f, 4f, profile), buffers[5], receiver, PathRequestPriority.Normal);

            Assert.That(scheduler.PendingCount, Is.EqualTo(6));

            int processed = scheduler.ProcessNextBatch(graph, maxRequests: 16);
            Assert.That(processed, Is.EqualTo(6));
            Assert.That(scheduler.PendingCount, Is.EqualTo(0));
            Assert.That(receiver.CompletedTickets.Count, Is.EqualTo(6));

            Assert.That(receiver.CompletedTickets[0], Is.EqualTo(high1));
            Assert.That(receiver.CompletedTickets[1], Is.EqualTo(high2));
            Assert.That(receiver.CompletedTickets[2], Is.EqualTo(norm1));
            Assert.That(receiver.CompletedTickets[3], Is.EqualTo(norm2));
            Assert.That(receiver.CompletedTickets[4], Is.EqualTo(low1));
            Assert.That(receiver.CompletedTickets[5], Is.EqualTo(low2));

            for (int i = 0; i < buffers.Length; i++)
            {
                Assert.That(buffers[i].Status, Is.EqualTo(PathStatus.Complete));
            }
        }

        [Test]
        public void Coalescence_SameRequesterIdUpdatedInPlace_PreservesSingleSlotUpdatesPriorityAndTarget()
        {
            SurfaceGraph graph = BuildSimpleFloorGraph(width: 24f, out AgentProfile profile);
            var scheduler = new PathRequestScheduler(initialCapacity: 32, initialQueryNodeCapacity: 32);
            var receiver = new RecordingReceiver();
            var resultBuffer = new NavigationPathResult();
            var fillerBuffer = new NavigationPathResult();

            const int requesterId = 42;
            PathRequestTicket ticketA = scheduler.Enqueue(
                requesterId,
                MakeRequest(-10f, -6f, profile),
                resultBuffer,
                receiver,
                PathRequestPriority.Low);

            PathRequestTicket normalFiller = scheduler.Enqueue(
                99,
                MakeRequest(-10f, -2f, profile),
                fillerBuffer,
                receiver,
                PathRequestPriority.Normal);

            // Second enqueue for requester 42 replaces destination and upgrades priority Low -> High in O(1).
            PathRequestTicket ticketB = scheduler.Enqueue(
                requesterId,
                MakeRequest(-10f, 10f, profile),
                resultBuffer,
                receiver,
                PathRequestPriority.High);

            Assert.That(ticketB, Is.EqualTo(ticketA), "In-place coalescence must preserve the active ticket identity.");
            Assert.That(scheduler.PendingCount, Is.EqualTo(2));
            Assert.That(scheduler.CoalescedCount, Is.EqualTo(1L));

            int processed = scheduler.ProcessNextBatch(graph, maxRequests: 10);
            Assert.That(processed, Is.EqualTo(2));
            Assert.That(receiver.CompletedTickets.Count, Is.EqualTo(2));
            Assert.That(receiver.CompletedTickets[0], Is.EqualTo(ticketA), "Upgraded High priority must run before Normal filler.");
            Assert.That(receiver.CompletedTickets[1], Is.EqualTo(normalFiller));
            Assert.That(resultBuffer.Status, Is.EqualTo(PathStatus.Complete));
            Assert.That(resultBuffer.TotalCost, Is.EqualTo(20f).Within(0.1f), "Coalesced ticket must solve the latest goal (+10).");
        }

        [Test]
        public void Cancellation_ByTicketAndRequester_SkipsExecutionAndRejectsStaleTicket()
        {
            SurfaceGraph graph = BuildSimpleFloorGraph(width: 20f, out AgentProfile profile);
            var scheduler = new PathRequestScheduler(initialCapacity: 32, initialQueryNodeCapacity: 32);
            var receiver = new RecordingReceiver();

            var buf1 = new NavigationPathResult();
            var buf2 = new NavigationPathResult();
            var buf3 = new NavigationPathResult();

            PathRequestTicket t1 = scheduler.Enqueue(101, MakeRequest(-8f, 2f, profile), buf1, receiver);
            PathRequestTicket t2 = scheduler.Enqueue(102, MakeRequest(-8f, 4f, profile), buf2, receiver);
            PathRequestTicket t3 = scheduler.Enqueue(103, MakeRequest(-8f, 6f, profile), buf3, receiver);

            Assert.That(scheduler.IsPending(t1), Is.True);
            Assert.That(scheduler.CancelRequest(t1), Is.True);
            Assert.That(scheduler.IsPending(t1), Is.False);
            Assert.That(scheduler.CancelRequest(t1), Is.False, "Double-cancel of stale ticket must return false.");

            Assert.That(scheduler.CancelRequestsForRequester(102), Is.True);
            Assert.That(scheduler.IsPending(t2), Is.False);
            Assert.That(scheduler.PendingCount, Is.EqualTo(1));
            Assert.That(scheduler.CancelledCount, Is.EqualTo(2L));

            int processed = scheduler.ProcessNextBatch(graph, maxRequests: 10);
            Assert.That(processed, Is.EqualTo(1));
            Assert.That(receiver.CompletedTickets.Count, Is.EqualTo(1));
            Assert.That(receiver.CompletedTickets[0], Is.EqualTo(t3));
            Assert.That(buf3.Status, Is.EqualTo(PathStatus.Complete));
        }

        [Test]
        public void BatchBudget_MaxRequestsAndReentrancy_ProcessesIncrementallyWithoutStarvation()
        {
            SurfaceGraph graph = BuildSimpleFloorGraph(width: 20f, out AgentProfile profile);
            var scheduler = new PathRequestScheduler(initialCapacity: 64, initialQueryNodeCapacity: 32);
            var buffers = new NavigationPathResult[50];
            for (int i = 0; i < buffers.Length; i++)
            {
                buffers[i] = new NavigationPathResult();
                scheduler.Enqueue(i + 1, MakeRequest(-8f, -5f + (i * 0.25f), profile), buffers[i]);
            }

            Assert.That(scheduler.PendingCount, Is.EqualTo(50));

            Assert.That(scheduler.ProcessNextBatch(graph, maxRequests: 12), Is.EqualTo(12));
            Assert.That(scheduler.ProcessNextBatch(graph, maxRequests: 12), Is.EqualTo(12));
            Assert.That(scheduler.ProcessNextBatch(graph, maxRequests: 12), Is.EqualTo(12));
            Assert.That(scheduler.ProcessNextBatch(graph, maxRequests: 12), Is.EqualTo(12));
            Assert.That(scheduler.ProcessNextBatch(graph, maxRequests: 12), Is.EqualTo(2));
            Assert.That(scheduler.PendingCount, Is.EqualTo(0));
            Assert.That(scheduler.TotalCompletedCount, Is.EqualTo(50L));

            // Reentrancy check: enqueueing a follow-up request from inside OnScheduledPathCompleted must be safe.
            var reentrantReceiver = new ReentrantReceiver(scheduler, profile);
            scheduler.Enqueue(500, MakeRequest(-8f, 8f, profile), reentrantReceiver.FirstResult, reentrantReceiver);

            // Tiny positive time budget must still execute at least 1 request to guarantee forward progress.
            int firstRun = scheduler.ProcessNextBatch(graph, maxRequests: 10, maxMilliseconds: 0.000001);
            Assert.That(firstRun, Is.GreaterThanOrEqualTo(1));
            int drainRun = scheduler.ProcessNextBatch(graph, maxRequests: 10);
            Assert.That(firstRun + drainRun, Is.EqualTo(2));
            Assert.That(reentrantReceiver.CallbackCount, Is.EqualTo(2));
            Assert.That(reentrantReceiver.SecondResult.Status, Is.EqualTo(PathStatus.Complete));
        }

        [Test]
        public void SteadyState_1000Tickets_DeliversAccuratePathsAndAllocatesZeroBytes()
        {
            SurfaceGraph graph = BuildSimpleFloorGraph(width: 24f, out AgentProfile profile);
            var world = new DynamicNavigationWorld(profile);
            world.SetStaticIsland(graph);
            world.FlushPendingUpdates();

            const int batchSize = 32;
            var scheduler = new PathRequestScheduler(initialCapacity: 64, initialQueryNodeCapacity: world.TotalNodeCount + 16);
            scheduler.Warmup(world.TotalNodeCount + 16);

            var buffers = new NavigationPathResult[batchSize];
            for (int i = 0; i < batchSize; i++)
            {
                buffers[i] = new NavigationPathResult(32);
            }

            var countingReceiver = new CountingZeroGcReceiver();
            PathRequest request = MakeRequest(-10f, 10f, profile);

            // Warmup slots, dictionary entries, and path buffers.
            for (int w = 0; w < 4; w++)
            {
                for (int i = 0; i < batchSize; i++)
                {
                    scheduler.Enqueue(i + 1, request, buffers[i], countingReceiver);
                }

                scheduler.ProcessNextBatch(world, maxRequests: batchSize);
            }

            countingReceiver.Reset();
            scheduler.ResetTelemetryCounters();

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            long gcBefore = GC.GetAllocatedBytesForCurrentThread();

            const int totalTickets = 1000;
            int remaining = totalTickets;
            while (remaining > 0)
            {
                int count = remaining < batchSize ? remaining : batchSize;
                for (int i = 0; i < count; i++)
                {
                    scheduler.Enqueue(i + 1, request, buffers[i], countingReceiver, (PathRequestPriority)(i % 3));
                }

                scheduler.ProcessNextBatch(world, maxRequests: count);
                remaining -= count;
            }

            long gcAfter = GC.GetAllocatedBytesForCurrentThread();
            long totalGcBytes = Math.Max(0L, gcAfter - gcBefore);

            Assert.That(countingReceiver.CompletedCount, Is.EqualTo(totalTickets));
            Assert.That(countingReceiver.CompleteStatusCount, Is.EqualTo(totalTickets));
            Assert.That(scheduler.TotalCompletedCount, Is.EqualTo(totalTickets));
            Assert.That(
                totalGcBytes,
                Is.EqualTo(0L),
                "Steady-state PathRequestScheduler processing 1000 tickets must allocate 0 B GC.");
        }

        [Test]
        public void SurfaceGraphMemoryEstimate_ReturnsConsistentBreakdownAndWorldAggregate()
        {
            SurfaceGraph graph = BuildSimpleFloorGraph(width: 20f, out AgentProfile profile);
            GraphMemoryEstimate estimate = graph.GetMemoryEstimate();

            Assert.That(estimate.TotalBytes, Is.GreaterThan(0L));
            Assert.That(graph.EstimateMemoryBytes(), Is.EqualTo(estimate.TotalBytes));
            Assert.That(estimate.SpanCount, Is.EqualTo(graph.SpanCount));
            Assert.That(estimate.NodeCount, Is.EqualTo(graph.NodeCount));
            Assert.That(estimate.EdgeCount, Is.EqualTo(graph.EdgeCount));
            Assert.That(estimate.BytesPerSpan, Is.GreaterThan(0.0));
            Assert.That(estimate.BytesPerNode, Is.GreaterThan(0.0));
            Assert.That(estimate.BytesPerEdge, Is.GreaterThan(0.0));

            var world = new DynamicNavigationWorld(profile);
            world.SetStaticIsland(graph);
            world.FlushPendingUpdates();

            Assert.That(world.EstimateMemoryBytes(), Is.GreaterThanOrEqualTo(estimate.TotalBytes));
        }

        private static PathRequest MakeRequest(float startX, float goalX, in AgentProfile profile)
        {
            return new PathRequest(
                new Vector2(startX, 0.5f),
                new Vector2(goalX, 0.5f),
                profile,
                maxProjectionDistance: 1.5f);
        }

        private static SurfaceGraph BuildSimpleFloorGraph(float width, out AgentProfile profile)
        {
            profile = AgentProfile.DefaultGroundWalker;
            RawBoxSource2D[] boxes =
            {
                new RawBoxSource2D(
                    sourceId: 1,
                    size: new Vector2(width, 1f),
                    offset: Vector2.zero,
                    localToWorld: Matrix4x4.identity,
                    areaId: 0)
            };

            var spans = new List<DirectedSurfaceSpan>(8);
            new GeometryExtractor2D().Extract(
                boxes,
                Array.Empty<RawContourSource2D>(),
                GeometryExtractionFilter.Default,
                ContourNormalizationOptions.Default,
                spans);

            return new SurfaceGraphBuilder().BuildFromList(spans, profile);
        }

        private sealed class RecordingReceiver : IPathRequestReceiver
        {
            public readonly List<PathRequestTicket> CompletedTickets = new List<PathRequestTicket>(16);

            public void OnScheduledPathCompleted(PathRequestTicket ticket, NavigationPathResult result)
            {
                CompletedTickets.Add(ticket);
            }
        }

        private sealed class CountingZeroGcReceiver : IPathRequestReceiver
        {
            public int CompletedCount { get; private set; }
            public int CompleteStatusCount { get; private set; }

            public void Reset()
            {
                CompletedCount = 0;
                CompleteStatusCount = 0;
            }

            public void OnScheduledPathCompleted(PathRequestTicket ticket, NavigationPathResult result)
            {
                CompletedCount++;
                if (result != null && result.Status == PathStatus.Complete)
                {
                    CompleteStatusCount++;
                }
            }
        }

        private sealed class ReentrantReceiver : IPathRequestReceiver
        {
            private readonly PathRequestScheduler _scheduler;
            private readonly AgentProfile _profile;

            public readonly NavigationPathResult FirstResult = new NavigationPathResult();
            public readonly NavigationPathResult SecondResult = new NavigationPathResult();
            public int CallbackCount { get; private set; }

            public ReentrantReceiver(PathRequestScheduler scheduler, in AgentProfile profile)
            {
                _scheduler = scheduler;
                _profile = profile;
            }

            public void OnScheduledPathCompleted(PathRequestTicket ticket, NavigationPathResult result)
            {
                CallbackCount++;
                if (CallbackCount == 1)
                {
                    _scheduler.Enqueue(501, MakeRequest(8f, -8f, _profile), SecondResult, this, PathRequestPriority.High);
                }
            }
        }
    }
}
