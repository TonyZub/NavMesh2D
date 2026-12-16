// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Zero-GC profile-to-DynamicNavigationWorld resolver for multi-profile PathRequestScheduler batches.

using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Core.Serialization;

namespace PlatformNavigation2D.Core.Search
{
    /// <summary>
    /// Resolves a structural agent profile hash to its corresponding <see cref="DynamicNavigationWorld"/>
    /// so a single <see cref="PathRequestScheduler"/> can enforce a unified per-frame budget across
    /// multiple agent profiles (see ADR-008 section 3.1.1).
    /// </summary>
    public interface IPathWorldResolver
    {
        /// <summary>
        /// Attempts to look up the active <see cref="DynamicNavigationWorld"/> matching
        /// <paramref name="profileHash"/> without heap allocations (0 B GC).
        /// </summary>
        /// <param name="profileHash">Structural 128-bit profile digest.</param>
        /// <param name="world">Resolved composite world when available; otherwise <c>null</c>.</param>
        /// <returns><c>true</c> if a world exists for <paramref name="profileHash"/>; otherwise <c>false</c>.</returns>
        bool TryResolveDynamicWorld(BakeHash128 profileHash, out DynamicNavigationWorld world);
    }
}
