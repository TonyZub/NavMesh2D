// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Zero-GC budgeted pathfinding request scheduler with intrusive priority FIFO queues and O(1) coalescence.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Core.Serialization;

namespace PlatformNavigation2D.Core.Search
{
    /// <summary>
    /// Budgeted, strictly zero-GC steady-state pathfinding scheduler maintaining three intrusive doubly-linked
    /// FIFO priority queues (<see cref="PathRequestPriority.High"/>, <see cref="PathRequestPriority.Normal"/>,
    /// <see cref="PathRequestPriority.Low"/>), <c>O(1)</c> in-place coalescence by <c>RequesterId</c>,
    /// <c>O(1)</c> cancellation, and reentrancy-safe batch execution (see ADR-008 section 3.1.2).
    /// </summary>
    public sealed class PathRequestScheduler
    {
        /// <summary>
        /// Default initial slot pool capacity when not specified by the caller (<c>128</c>).
        /// </summary>
        public const int DefaultInitialCapacity = 128;

        private const int MinCapacity = 16;
        private const int PriorityCount = 3;
        private const int NoSlot = -1;

        private const byte StateFree = 0;
        private const byte StatePending = 1;

        private readonly SurfacePathfinder _pathfinder;
        private readonly PathQueryContext _queryContext;
        private readonly Dictionary<int, int> _requesterToSlot;
        private readonly int[] _queueHead;
        private readonly int[] _queueTail;

        private RequestSlot[] _slots;
        private int _freeHead;
        private int _pendingCount;
        private int _processedInLastBatch;
        private long _coalescedCount;
        private long _cancelledCount;
        private long _totalCompletedCount;
        private double _lastBatchDurationMilliseconds;

        /// <summary>
        /// Number of requests currently waiting in the scheduler queues.
        /// </summary>
        public int PendingCount => _pendingCount;

        /// <summary>
        /// Number of requests processed during the most recent <c>ProcessNextBatch</c> call.
        /// </summary>
        public int ProcessedInLastBatch => _processedInLastBatch;

        /// <summary>
        /// Cumulative count of pending requests updated in-place via <c>RequesterId</c> coalescence.
        /// </summary>
        public long CoalescedCount => _coalescedCount;

        /// <summary>
        /// Cumulative count of pending requests cancelled prior to execution.
        /// </summary>
        public long CancelledCount => _cancelledCount;

        /// <summary>
        /// Cumulative count of scheduled requests executed since construction or last telemetry reset.
        /// </summary>
        public long TotalCompletedCount => _totalCompletedCount;

        /// <summary>
        /// Wall-clock duration in milliseconds of the most recent <c>ProcessNextBatch</c> call.
        /// </summary>
        public double LastBatchDurationMilliseconds => _lastBatchDurationMilliseconds;

        /// <summary>
        /// Current preallocated request-slot capacity of the internal pool.
        /// </summary>
        public int Capacity => _slots.Length;

        /// <summary>
        /// Initializes a new <see cref="PathRequestScheduler"/> with preallocated slot pool and query workspace.
        /// </summary>
        /// <param name="initialCapacity">Initial slot pool capacity (clamped &gt;= 16; defaults to <see cref="DefaultInitialCapacity"/>).</param>
        /// <param name="initialQueryNodeCapacity">Initial node capacity for the internal <see cref="PathQueryContext"/>.</param>
        public PathRequestScheduler(
            int initialCapacity = DefaultInitialCapacity,
            int initialQueryNodeCapacity = DefaultInitialCapacity)
        {
            int safeCapacity = initialCapacity < MinCapacity ? MinCapacity : initialCapacity;
            int safeQueryNodes = initialQueryNodeCapacity < MinCapacity ? MinCapacity : initialQueryNodeCapacity;

            _pathfinder = new SurfacePathfinder();
            _queryContext = new PathQueryContext(safeQueryNodes);
            _requesterToSlot = new Dictionary<int, int>(safeCapacity);
            _queueHead = new int[PriorityCount];
            _queueTail = new int[PriorityCount];

            for (int p = 0; p < PriorityCount; p++)
            {
                _queueHead[p] = NoSlot;
                _queueTail[p] = NoSlot;
            }

            _slots = new RequestSlot[safeCapacity];
            InitializeFreeList(0, safeCapacity);
            _freeHead = 0;
        }

        /// <summary>
        /// Pre-warms the internal <see cref="PathQueryContext"/> so subsequent batches allocate 0 B GC.
        /// </summary>
        /// <param name="maxGraphNodeCount">Expected upper bound on graph/world node count.</param>
        public void Warmup(int maxGraphNodeCount)
        {
            _queryContext.EnsureCapacity(maxGraphNodeCount);
        }

        /// <summary>
        /// Enqueues a path request with zero-GC <see cref="IPathRequestReceiver"/> completion delivery.
        /// If <paramref name="requesterId"/> is non-zero and already has a pending request, updates it in-place in <c>O(1)</c>.
        /// </summary>
        /// <param name="requesterId">Caller-defined owner key used for <c>O(1)</c> coalescence (<c>0</c> disables coalescence).</param>
        /// <param name="request">Pathfinding query request.</param>
        /// <param name="destinationBuffer">Caller-owned reusable result buffer populated on completion.</param>
        /// <param name="receiver">Zero-GC receiver notified when this request completes (may be <c>null</c>).</param>
        /// <param name="priority">Priority queue tier.</param>
        /// <param name="profileHash">Optional structural profile digest (used by <see cref="IPathWorldResolver"/> batches).</param>
        /// <returns>Generational <see cref="PathRequestTicket"/> identifying the queued request.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="destinationBuffer"/> is <c>null</c>.</exception>
        public PathRequestTicket Enqueue(
            int requesterId,
            in PathRequest request,
            NavigationPathResult destinationBuffer,
            IPathRequestReceiver receiver,
            PathRequestPriority priority = PathRequestPriority.Normal,
            BakeHash128 profileHash = default)
        {
            return EnqueueInternal(requesterId, request, destinationBuffer, receiver, null, priority, profileHash);
        }

        /// <summary>
        /// Enqueues a path request with delegate callback delivery.
        /// If <paramref name="requesterId"/> is non-zero and already has a pending request, updates it in-place in <c>O(1)</c>.
        /// </summary>
        /// <param name="requesterId">Caller-defined owner key used for <c>O(1)</c> coalescence (<c>0</c> disables coalescence).</param>
        /// <param name="request">Pathfinding query request.</param>
        /// <param name="destinationBuffer">Caller-owned reusable result buffer populated on completion.</param>
        /// <param name="callback">Delegate invoked when this request completes.</param>
        /// <param name="priority">Priority queue tier.</param>
        /// <param name="profileHash">Optional structural profile digest (used by <see cref="IPathWorldResolver"/> batches).</param>
        /// <returns>Generational <see cref="PathRequestTicket"/> identifying the queued request.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="destinationBuffer"/> is <c>null</c>.</exception>
        public PathRequestTicket Enqueue(
            int requesterId,
            in PathRequest request,
            NavigationPathResult destinationBuffer,
            Action<PathRequestTicket, NavigationPathResult> callback,
            PathRequestPriority priority = PathRequestPriority.Normal,
            BakeHash128 profileHash = default)
        {
            return EnqueueInternal(requesterId, request, destinationBuffer, null, callback, priority, profileHash);
        }

        /// <summary>
        /// Enqueues a path request without a completion callback (caller polls <paramref name="destinationBuffer"/>).
        /// If <paramref name="requesterId"/> is non-zero and already has a pending request, updates it in-place in <c>O(1)</c>.
        /// </summary>
        /// <param name="requesterId">Caller-defined owner key used for <c>O(1)</c> coalescence (<c>0</c> disables coalescence).</param>
        /// <param name="request">Pathfinding query request.</param>
        /// <param name="destinationBuffer">Caller-owned reusable result buffer populated on completion.</param>
        /// <param name="priority">Priority queue tier.</param>
        /// <param name="profileHash">Optional structural profile digest (used by <see cref="IPathWorldResolver"/> batches).</param>
        /// <returns>Generational <see cref="PathRequestTicket"/> identifying the queued request.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="destinationBuffer"/> is <c>null</c>.</exception>
        public PathRequestTicket Enqueue(
            int requesterId,
            in PathRequest request,
            NavigationPathResult destinationBuffer,
            PathRequestPriority priority = PathRequestPriority.Normal,
            BakeHash128 profileHash = default)
        {
            return EnqueueInternal(requesterId, request, destinationBuffer, null, null, priority, profileHash);
        }

        /// <summary>
        /// Returns <c>true</c> if <paramref name="ticket"/> still corresponds to an active pending request (0 B GC).
        /// </summary>
        /// <param name="ticket">Ticket returned by <c>Enqueue</c>.</param>
        /// <returns><c>true</c> while pending; <c>false</c> if completed, cancelled, or invalid.</returns>
        public bool IsPending(PathRequestTicket ticket)
        {
            if (!ticket.IsValid || ticket.SlotIndex >= _slots.Length)
            {
                return false;
            }

            ref RequestSlot slot = ref _slots[ticket.SlotIndex];
            return slot.State == StatePending && slot.Generation == ticket.Generation;
        }

        /// <summary>
        /// Immediately cancels the pending request identified by <paramref name="ticket"/> in <c>O(1)</c> with 0 B GC.
        /// </summary>
        /// <param name="ticket">Ticket returned by <c>Enqueue</c>.</param>
        /// <returns><c>true</c> if the request was pending and cancelled; otherwise <c>false</c>.</returns>
        public bool CancelRequest(PathRequestTicket ticket)
        {
            if (!ticket.IsValid || ticket.SlotIndex >= _slots.Length)
            {
                return false;
            }

            ref RequestSlot slot = ref _slots[ticket.SlotIndex];
            if (slot.State != StatePending || slot.Generation != ticket.Generation)
            {
                return false;
            }

            CancelSlotInternal(ticket.SlotIndex);
            return true;
        }

        /// <summary>
        /// Immediately cancels any pending request owned by <paramref name="requesterId"/> in <c>O(1)</c> with 0 B GC.
        /// </summary>
        /// <param name="requesterId">Non-zero requester key passed to <c>Enqueue</c>.</param>
        /// <returns><c>true</c> if a pending request for <paramref name="requesterId"/> was found and cancelled; otherwise <c>false</c>.</returns>
        public bool CancelRequestsForRequester(int requesterId)
        {
            if (requesterId == 0 || !_requesterToSlot.TryGetValue(requesterId, out int slotIndex))
            {
                return false;
            }

            CancelSlotInternal(slotIndex);
            return true;
        }

        /// <summary>
        /// Cancels every currently pending request across all priority tiers without releasing pool memory (0 B GC).
        /// </summary>
        public void ClearPending()
        {
            for (int p = 0; p < PriorityCount; p++)
            {
                int cursor = _queueHead[p];
                while (cursor != NoSlot)
                {
                    int next = _slots[cursor].NextSlot;
                    ReleaseSlot(cursor);
                    _cancelledCount++;
                    cursor = next;
                }

                _queueHead[p] = NoSlot;
                _queueTail[p] = NoSlot;
            }

            _requesterToSlot.Clear();
            _pendingCount = 0;
        }

        /// <summary>
        /// Processes up to <paramref name="maxRequests"/> pending requests against a composite
        /// <see cref="DynamicNavigationWorld"/> within an optional wall-clock budget (strictly 0 B GC after warmup).
        /// </summary>
        /// <param name="world">Composite dynamic navigation world.</param>
        /// <param name="maxRequests">Maximum number of requests to execute in this batch (&gt;= 1 to make progress).</param>
        /// <param name="maxMilliseconds">Optional soft time budget in milliseconds (<c>&lt;= 0</c> = count limit only).</param>
        /// <returns>Number of requests executed in this batch.</returns>
        public int ProcessNextBatch(
            DynamicNavigationWorld world,
            int maxRequests,
            double maxMilliseconds = 0.0)
        {
            return ProcessBatchCore(world, null, null, BatchTargetKind.DynamicWorld, maxRequests, maxMilliseconds);
        }

        /// <summary>
        /// Processes up to <paramref name="maxRequests"/> pending requests against a single static
        /// <see cref="SurfaceGraph"/> within an optional wall-clock budget (strictly 0 B GC after warmup).
        /// </summary>
        /// <param name="graph">Target single-island <see cref="SurfaceGraph"/>.</param>
        /// <param name="maxRequests">Maximum number of requests to execute in this batch (&gt;= 1 to make progress).</param>
        /// <param name="maxMilliseconds">Optional soft time budget in milliseconds (<c>&lt;= 0</c> = count limit only).</param>
        /// <returns>Number of requests executed in this batch.</returns>
        public int ProcessNextBatch(
            SurfaceGraph graph,
            int maxRequests,
            double maxMilliseconds = 0.0)
        {
            return ProcessBatchCore(null, graph, null, BatchTargetKind.StaticGraph, maxRequests, maxMilliseconds);
        }

        /// <summary>
        /// Processes up to <paramref name="maxRequests"/> pending requests across multiple agent profiles using
        /// <paramref name="worldResolver"/> under a unified per-frame budget (strictly 0 B GC after warmup).
        /// </summary>
        /// <param name="worldResolver">Profile-hash-to-world resolver (for example <c>NavigationWorld2D</c>).</param>
        /// <param name="maxRequests">Maximum number of requests to execute in this batch (&gt;= 1 to make progress).</param>
        /// <param name="maxMilliseconds">Optional soft time budget in milliseconds (<c>&lt;= 0</c> = count limit only).</param>
        /// <returns>Number of requests executed in this batch.</returns>
        public int ProcessNextBatch(
            IPathWorldResolver worldResolver,
            int maxRequests,
            double maxMilliseconds = 0.0)
        {
            return ProcessBatchCore(null, null, worldResolver, BatchTargetKind.WorldResolver, maxRequests, maxMilliseconds);
        }

        /// <summary>
        /// Returns an immutable telemetry snapshot of the scheduler's current queue and cumulative counters (0 B GC).
        /// </summary>
        /// <returns>Current <see cref="PathSchedulerTelemetry"/> snapshot.</returns>
        public PathSchedulerTelemetry GetTelemetry()
        {
            return new PathSchedulerTelemetry(
                _pendingCount,
                _processedInLastBatch,
                _coalescedCount,
                _cancelledCount,
                _totalCompletedCount,
                _lastBatchDurationMilliseconds,
                _slots.Length);
        }

        /// <summary>
        /// Resets cumulative telemetry counters without modifying currently pending requests.
        /// </summary>
        public void ResetTelemetryCounters()
        {
            _processedInLastBatch = 0;
            _coalescedCount = 0;
            _cancelledCount = 0;
            _totalCompletedCount = 0;
            _lastBatchDurationMilliseconds = 0.0;
        }

        private PathRequestTicket EnqueueInternal(
            int requesterId,
            in PathRequest request,
            NavigationPathResult destinationBuffer,
            IPathRequestReceiver receiver,
            Action<PathRequestTicket, NavigationPathResult> callback,
            PathRequestPriority priority,
            BakeHash128 profileHash)
        {
            if (destinationBuffer == null)
            {
                throw new ArgumentNullException(nameof(destinationBuffer));
            }

            int clampedPriority = ClampPriorityIndex(priority);
            PathRequestPriority normalizedPriority = (PathRequestPriority)clampedPriority;

            if (requesterId != 0 && _requesterToSlot.TryGetValue(requesterId, out int existingSlotIndex))
            {
                ref RequestSlot existing = ref _slots[existingSlotIndex];
                existing.Request = request;
                existing.ProfileHash = profileHash;
                existing.DestinationBuffer = destinationBuffer;
                existing.Receiver = receiver;
                existing.Callback = callback;

                if (existing.Priority != normalizedPriority)
                {
                    UnlinkFromPriorityQueue(existingSlotIndex, (int)existing.Priority);
                    existing.Priority = normalizedPriority;
                    AppendToPriorityQueue(existingSlotIndex, clampedPriority);
                }

                _coalescedCount++;
                return new PathRequestTicket(existingSlotIndex, existing.Generation);
            }

            int slotIndex = AllocateSlot();
            ref RequestSlot slot = ref _slots[slotIndex];
            slot.RequesterId = requesterId;
            slot.Request = request;
            slot.Priority = normalizedPriority;
            slot.ProfileHash = profileHash;
            slot.DestinationBuffer = destinationBuffer;
            slot.Receiver = receiver;
            slot.Callback = callback;
            slot.State = StatePending;

            AppendToPriorityQueue(slotIndex, clampedPriority);
            if (requesterId != 0)
            {
                _requesterToSlot[requesterId] = slotIndex;
            }

            _pendingCount++;
            return new PathRequestTicket(slotIndex, slot.Generation);
        }

        private int ProcessBatchCore(
            DynamicNavigationWorld dynamicWorld,
            SurfaceGraph staticGraph,
            IPathWorldResolver worldResolver,
            BatchTargetKind targetKind,
            int maxRequests,
            double maxMilliseconds)
        {
            if (_pendingCount == 0 || maxRequests <= 0)
            {
                _processedInLastBatch = 0;
                _lastBatchDurationMilliseconds = 0.0;
                return 0;
            }

            long startTicks = Stopwatch.GetTimestamp();
            double tickToMs = 1000.0 / Stopwatch.Frequency;
            bool hasTimeBudget = maxMilliseconds > 0.0 && !double.IsNaN(maxMilliseconds) && !double.IsInfinity(maxMilliseconds);

            int processed = 0;
            while (processed < maxRequests && _pendingCount > 0)
            {
                // Always execute at least 1 request before enforcing maxMilliseconds so heavy frames never starve the queue.
                if (processed >= 1 && hasTimeBudget)
                {
                    double elapsedMs = (Stopwatch.GetTimestamp() - startTicks) * tickToMs;
                    if (elapsedMs >= maxMilliseconds)
                    {
                        break;
                    }
                }

                int slotIndex = PopHighestPrioritySlot();
                if (slotIndex == NoSlot)
                {
                    break;
                }

                // Snapshot fields and release the slot BEFORE running FindPath / callbacks so reentrant
                // Enqueue or Cancel calls from inside completion handlers are completely safe (ADR-008).
                ref RequestSlot slot = ref _slots[slotIndex];
                PathRequestTicket ticket = new PathRequestTicket(slotIndex, slot.Generation);
                int requesterId = slot.RequesterId;
                PathRequest request = slot.Request;
                BakeHash128 profileHash = slot.ProfileHash;
                NavigationPathResult destination = slot.DestinationBuffer;
                IPathRequestReceiver receiver = slot.Receiver;
                Action<PathRequestTicket, NavigationPathResult> callback = slot.Callback;

                if (requesterId != 0)
                {
                    _requesterToSlot.Remove(requesterId);
                }

                _pendingCount--;
                ReleaseSlot(slotIndex);

                ExecuteSingleRequest(
                    targetKind,
                    dynamicWorld,
                    staticGraph,
                    worldResolver,
                    in request,
                    profileHash,
                    destination);

                if (receiver != null)
                {
                    receiver.OnScheduledPathCompleted(ticket, destination);
                }

                if (callback != null)
                {
                    callback(ticket, destination);
                }

                processed++;
                _totalCompletedCount++;
            }

            _processedInLastBatch = processed;
            _lastBatchDurationMilliseconds = (Stopwatch.GetTimestamp() - startTicks) * tickToMs;
            return processed;
        }

        private void ExecuteSingleRequest(
            BatchTargetKind targetKind,
            DynamicNavigationWorld dynamicWorld,
            SurfaceGraph staticGraph,
            IPathWorldResolver worldResolver,
            in PathRequest request,
            BakeHash128 profileHash,
            NavigationPathResult destination)
        {
            if (destination == null)
            {
                return;
            }

            switch (targetKind)
            {
                case BatchTargetKind.DynamicWorld:
                    _pathfinder.FindPath(dynamicWorld, in request, _queryContext, destination);
                    return;

                case BatchTargetKind.StaticGraph:
                    _pathfinder.FindPath(staticGraph, in request, _queryContext, destination);
                    return;

                case BatchTargetKind.WorldResolver:
                    BakeHash128 resolvedHash = profileHash.IsEmpty
                        ? request.Profile.ComputeBakeProfileHash()
                        : profileHash;

                    if (worldResolver != null
                        && worldResolver.TryResolveDynamicWorld(resolvedHash, out DynamicNavigationWorld resolvedWorld))
                    {
                        _pathfinder.FindPath(resolvedWorld, in request, _queryContext, destination);
                    }
                    else
                    {
                        destination.Clear();
                    }

                    return;
            }
        }

        private void CancelSlotInternal(int slotIndex)
        {
            ref RequestSlot slot = ref _slots[slotIndex];
            UnlinkFromPriorityQueue(slotIndex, (int)slot.Priority);

            if (slot.RequesterId != 0)
            {
                _requesterToSlot.Remove(slot.RequesterId);
            }

            _pendingCount--;
            _cancelledCount++;
            ReleaseSlot(slotIndex);
        }

        private int PopHighestPrioritySlot()
        {
            for (int p = 0; p < PriorityCount; p++)
            {
                int head = _queueHead[p];
                if (head != NoSlot)
                {
                    UnlinkFromPriorityQueue(head, p);
                    return head;
                }
            }

            return NoSlot;
        }

        private void AppendToPriorityQueue(int slotIndex, int priorityIndex)
        {
            int tail = _queueTail[priorityIndex];
            _slots[slotIndex].PrevSlot = tail;
            _slots[slotIndex].NextSlot = NoSlot;

            if (tail != NoSlot)
            {
                _slots[tail].NextSlot = slotIndex;
            }
            else
            {
                _queueHead[priorityIndex] = slotIndex;
            }

            _queueTail[priorityIndex] = slotIndex;
        }

        private void UnlinkFromPriorityQueue(int slotIndex, int priorityIndex)
        {
            int prev = _slots[slotIndex].PrevSlot;
            int next = _slots[slotIndex].NextSlot;

            if (prev != NoSlot)
            {
                _slots[prev].NextSlot = next;
            }
            else
            {
                _queueHead[priorityIndex] = next;
            }

            if (next != NoSlot)
            {
                _slots[next].PrevSlot = prev;
            }
            else
            {
                _queueTail[priorityIndex] = prev;
            }

            _slots[slotIndex].PrevSlot = NoSlot;
            _slots[slotIndex].NextSlot = NoSlot;
        }

        private int AllocateSlot()
        {
            if (_freeHead == NoSlot)
            {
                GrowSlotPool();
            }

            int slotIndex = _freeHead;
            _freeHead = _slots[slotIndex].NextSlot;
            _slots[slotIndex].PrevSlot = NoSlot;
            _slots[slotIndex].NextSlot = NoSlot;
            return slotIndex;
        }

        private void ReleaseSlot(int slotIndex)
        {
            ref RequestSlot slot = ref _slots[slotIndex];
            slot.State = StateFree;
            slot.RequesterId = 0;
            slot.DestinationBuffer = null;
            slot.Receiver = null;
            slot.Callback = null;
            slot.PrevSlot = NoSlot;
            slot.Generation = NextNonZeroGeneration(slot.Generation);
            slot.NextSlot = _freeHead;
            _freeHead = slotIndex;
        }

        private void GrowSlotPool()
        {
            int oldLength = _slots.Length;
            int newLength = oldLength * 2;
            RequestSlot[] expanded = new RequestSlot[newLength];
            Array.Copy(_slots, expanded, oldLength);
            _slots = expanded;

            InitializeFreeList(oldLength, newLength);
            _freeHead = oldLength;
        }

        private void InitializeFreeList(int startIndex, int endExclusive)
        {
            for (int i = startIndex; i < endExclusive; i++)
            {
                _slots[i].Generation = 1u;
                _slots[i].State = StateFree;
                _slots[i].PrevSlot = NoSlot;
                _slots[i].NextSlot = (i + 1) < endExclusive ? i + 1 : NoSlot;
            }
        }

        private static uint NextNonZeroGeneration(uint current)
        {
            uint next = current + 1u;
            return next == 0u ? 1u : next;
        }

        private static int ClampPriorityIndex(PathRequestPriority priority)
        {
            int raw = (int)priority;
            if (raw < 0)
            {
                return 0;
            }

            return raw >= PriorityCount ? PriorityCount - 1 : raw;
        }

        private enum BatchTargetKind : byte
        {
            DynamicWorld = 0,
            StaticGraph = 1,
            WorldResolver = 2
        }

        private struct RequestSlot
        {
            public int RequesterId;
            public PathRequest Request;
            public PathRequestPriority Priority;
            public BakeHash128 ProfileHash;
            public NavigationPathResult DestinationBuffer;
            public IPathRequestReceiver Receiver;
            public Action<PathRequestTicket, NavigationPathResult> Callback;
            public uint Generation;
            public byte State;
            public int PrevSlot;
            public int NextSlot;
        }
    }
}
