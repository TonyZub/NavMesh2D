// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Enumerates validation outcomes for deserialized static navigation bake payloads.

namespace PlatformNavigation2D.Core.Serialization
{
    /// <summary>
    /// Validation status returned by <see cref="BakeDataValidator.Validate"/> (see ADR-004 section 3.2.1).
    /// </summary>
    public enum BakeValidationStatus : byte
    {
        /// <summary>
        /// Bake payload matches the supported schema version, invariants, and content hash.
        /// </summary>
        Valid = 0,

        /// <summary>
        /// No <see cref="BakedSurfaceData"/> instance was supplied (<c>null</c>).
        /// </summary>
        NullData = 1,

        /// <summary>
        /// Stored <see cref="BakedSurfaceHeader.FormatVersion"/> is older than <see cref="BakeFormatVersion.MinSupported"/>.
        /// </summary>
        UnsupportedVersionTooOld = 2,

        /// <summary>
        /// Stored <see cref="BakedSurfaceHeader.FormatVersion"/> is newer than <see cref="BakeFormatVersion.Current"/>.
        /// </summary>
        UnsupportedVersionTooNew = 3,

        /// <summary>
        /// Payload arrays, counts, numeric invariants, or content hash failed verification.
        /// </summary>
        CorruptedData = 4
    }
}
