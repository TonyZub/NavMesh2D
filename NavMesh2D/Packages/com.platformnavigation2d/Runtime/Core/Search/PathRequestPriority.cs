// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Defines scheduling priority tiers for PathRequestScheduler queues.

namespace PlatformNavigation2D.Core.Search
{
    /// <summary>
    /// Scheduling priority tier used by <see cref="PathRequestScheduler"/> to order queued pathfinding
    /// requests with strict priority precedence and FIFO fairness within each tier (see ADR-008 section 3.1.1).
    /// </summary>
    public enum PathRequestPriority : byte
    {
        /// <summary>
        /// Highest priority tier (for example player-facing or combat-critical agents).
        /// </summary>
        High = 0,

        /// <summary>
        /// Standard priority tier for regular navigation agents.
        /// </summary>
        Normal = 1,

        /// <summary>
        /// Lowest priority tier for distant or background ambient agents.
        /// </summary>
        Low = 2
    }
}
