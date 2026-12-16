// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Immutable telemetry snapshot summarizing PathRequestScheduler queue depth, throughput, and latency.

using System;

namespace PlatformNavigation2D.Core.Search
{
    /// <summary>
    /// Immutable snapshot of <see cref="PathRequestScheduler"/> queue state and lifetime counters
    /// (see ADR-008 section 3.1.1).
    /// </summary>
    public readonly struct PathSchedulerTelemetry : IEquatable<PathSchedulerTelemetry>
    {
        /// <summary>
        /// Number of requests currently waiting in the scheduler queues.
        /// </summary>
        public int PendingCount { get; }

        /// <summary>
        /// Number of requests executed during the most recent <c>ProcessNextBatch</c> call.
        /// </summary>
        public int ProcessedInLastBatch { get; }

        /// <summary>
        /// Cumulative number of requests deduplicated in-place by <c>RequesterId</c>.
        /// </summary>
        public long CoalescedCount { get; }

        /// <summary>
        /// Cumulative number of pending requests cancelled before execution.
        /// </summary>
        public long CancelledCount { get; }

        /// <summary>
        /// Cumulative number of scheduled requests completed since creation or last telemetry reset.
        /// </summary>
        public long TotalCompletedCount { get; }

        /// <summary>
        /// Wall-clock duration in milliseconds of the most recent <c>ProcessNextBatch</c> call.
        /// </summary>
        public double LastBatchDurationMilliseconds { get; }

        /// <summary>
        /// Current preallocated request-slot capacity of the scheduler pool.
        /// </summary>
        public int Capacity { get; }

        /// <summary>
        /// Initializes a new <see cref="PathSchedulerTelemetry"/> snapshot.
        /// </summary>
        public PathSchedulerTelemetry(
            int pendingCount,
            int processedInLastBatch,
            long coalescedCount,
            long cancelledCount,
            long totalCompletedCount,
            double lastBatchDurationMilliseconds,
            int capacity)
        {
            PendingCount = pendingCount;
            ProcessedInLastBatch = processedInLastBatch;
            CoalescedCount = coalescedCount;
            CancelledCount = cancelledCount;
            TotalCompletedCount = totalCompletedCount;
            LastBatchDurationMilliseconds = lastBatchDurationMilliseconds;
            Capacity = capacity;
        }

        /// <inheritdoc />
        public bool Equals(PathSchedulerTelemetry other)
        {
            return PendingCount == other.PendingCount
                && ProcessedInLastBatch == other.ProcessedInLastBatch
                && CoalescedCount == other.CoalescedCount
                && CancelledCount == other.CancelledCount
                && TotalCompletedCount == other.TotalCompletedCount
                && LastBatchDurationMilliseconds.Equals(other.LastBatchDurationMilliseconds)
                && Capacity == other.Capacity;
        }

        /// <inheritdoc />
        public override bool Equals(object obj)
        {
            return obj is PathSchedulerTelemetry other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            return HashCode.Combine(
                PendingCount,
                ProcessedInLastBatch,
                CoalescedCount,
                CancelledCount,
                TotalCompletedCount,
                LastBatchDurationMilliseconds,
                Capacity);
        }
    }
}
