// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Zero-GC callback receiver interface for completed PathRequestScheduler requests.

namespace PlatformNavigation2D.Core.Search
{
    /// <summary>
    /// Zero-allocation completion delivery contract implemented by agents or callers enqueuing
    /// requests into <see cref="PathRequestScheduler"/> without closure or delegate allocations
    /// (see ADR-008 section 3.1.1).
    /// </summary>
    public interface IPathRequestReceiver
    {
        /// <summary>
        /// Invoked immediately after the scheduled path request identified by <paramref name="ticket"/>
        /// finishes computing into <paramref name="result"/>.
        /// </summary>
        /// <param name="ticket">Ticket returned when the request was enqueued.</param>
        /// <param name="result">Caller-owned result buffer populated with the calculated path.</param>
        void OnScheduledPathCompleted(PathRequestTicket ticket, NavigationPathResult result);
    }
}
