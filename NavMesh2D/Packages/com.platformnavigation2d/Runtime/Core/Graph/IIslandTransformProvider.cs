// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Zero-GC lookup interface resolving current world transforms of active navigation islands.

namespace PlatformNavigation2D.Core.Graph
{
    /// <summary>
    /// Lightweight lookup contract implemented by <see cref="DynamicNavigationWorld"/> so path
    /// followers resolve live island transforms without coupling to Unity objects (see ADR-007 section 3.4.2).
    /// </summary>
    public interface IIslandTransformProvider
    {
        /// <summary>
        /// Attempts to retrieve the current rigid 2D transform of an active navigation island (0 B GC).
        /// </summary>
        /// <param name="islandId">Target island identifier (<see cref="NavigationIsland.StaticIslandId"/> for static world).</param>
        /// <param name="transform">Current island transform when found and active; otherwise <see cref="IslandTransform2D.Identity"/>.</param>
        /// <returns><c>true</c> if the island exists and is active; otherwise <c>false</c>.</returns>
        bool TryGetIslandTransform(int islandId, out IslandTransform2D transform);
    }
}
