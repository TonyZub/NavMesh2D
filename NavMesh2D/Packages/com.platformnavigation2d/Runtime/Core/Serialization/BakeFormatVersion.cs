// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Defines version constants for the static navigation bake serialization format.

namespace PlatformNavigation2D.Core.Serialization
{
    /// <summary>
    /// Version contract for <see cref="BakedSurfaceData"/> serialization and compatibility checks (see ADR-004).
    /// </summary>
    public static class BakeFormatVersion
    {
        /// <summary>
        /// Current schema version written by newly created static bakes.
        /// </summary>
        public const int Current = 1;

        /// <summary>
        /// Oldest schema version supported by the current validator and runtime loader.
        /// </summary>
        public const int MinSupported = 1;

        /// <summary>
        /// Returns <c>true</c> when <paramref name="version"/> lies within the supported inclusive range
        /// <c>[MinSupported, Current]</c>.
        /// </summary>
        /// <param name="version">Schema version read from serialized bake metadata.</param>
        /// <returns><c>true</c> if supported; otherwise <c>false</c>.</returns>
        public static bool IsSupported(int version)
        {
            return version >= MinSupported && version <= Current;
        }
    }
}
