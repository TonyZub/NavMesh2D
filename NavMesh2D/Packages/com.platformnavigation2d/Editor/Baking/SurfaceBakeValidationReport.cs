// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Stores structured validation and statistics results for a NavigationSurface2D static bake.

using PlatformNavigation2D.Core.Serialization;

namespace PlatformNavigation2D.Editor.Baking
{
    /// <summary>
    /// Immutable snapshot of static bake validity, staleness, counts, and geometry diagnostics
    /// produced by <see cref="NavigationSurfaceBakeUtility.Validate"/>.
    /// </summary>
    public readonly struct SurfaceBakeValidationReport
    {
        /// <summary>
        /// Indicates whether the surface currently references a non-null <c>NavigationBakeAsset2D</c>.
        /// </summary>
        public bool HasBakedAsset { get; }

        /// <summary>
        /// Validation status reported by <see cref="BakeDataValidator"/> (with content hash check).
        /// </summary>
        public BakeValidationStatus AssetStatus { get; }

        /// <summary>
        /// Indicates whether the baked asset is missing, invalid, or out of sync with live scene geometry or profiles.
        /// </summary>
        public bool IsBakeStale { get; }

        /// <summary>
        /// Indicates whether gravity fell back to <c>(0, -1)</c> because configured or <c>Physics2D.gravity</c> was zero (see ADR-003).
        /// </summary>
        public bool UsesZeroGravityFallback { get; }

        /// <summary>
        /// Bake format version stored in the asset header, or <c>0</c> if unavailable.
        /// </summary>
        public int FormatVersion { get; }

        /// <summary>
        /// Number of spans currently extracted from live scene colliders.
        /// </summary>
        public int LiveSpanCount { get; }

        /// <summary>
        /// Number of spans stored in the baked asset.
        /// </summary>
        public int BakedSpanCount { get; }

        /// <summary>
        /// Number of recorded geometry sources in the baked asset header.
        /// </summary>
        public int SourceCount { get; }

        /// <summary>
        /// Number of normalized contours recorded in the baked asset header.
        /// </summary>
        public int ContourCount { get; }

        /// <summary>
        /// Number of baked per-profile <c>SurfaceGraph</c> variants stored in the asset.
        /// </summary>
        public int ProfileVariantCount { get; }

        /// <summary>
        /// Sum of walkable subspans across all baked profile variants.
        /// </summary>
        public int TotalSubspans { get; }

        /// <summary>
        /// Sum of routing nodes across all baked profile variants.
        /// </summary>
        public int TotalNodes { get; }

        /// <summary>
        /// Sum of directed CSR edges across all baked profile variants.
        /// </summary>
        public int TotalEdges { get; }

        /// <summary>
        /// Number of error-level geometry diagnostics found during live validation.
        /// </summary>
        public int ErrorCount { get; }

        /// <summary>
        /// Number of warning-level geometry diagnostics found during live validation.
        /// </summary>
        public int WarningCount { get; }

        /// <summary>
        /// Number of info-level geometry diagnostics found during live validation.
        /// </summary>
        public int InfoCount { get; }

        /// <summary>
        /// Deterministic 128-bit input hash computed from live colliders, settings, and agent types.
        /// </summary>
        public BakeHash128 LiveSourceHash { get; }

        /// <summary>
        /// Deterministic 128-bit input hash stored in the baked asset header.
        /// </summary>
        public BakeHash128 BakedSourceHash { get; }

        /// <summary>
        /// Deterministic 128-bit content integrity hash stored in the baked asset header.
        /// </summary>
        public BakeHash128 BakedContentHash { get; }

        /// <summary>
        /// Initializes a new <see cref="SurfaceBakeValidationReport"/>.
        /// </summary>
        public SurfaceBakeValidationReport(
            bool hasBakedAsset,
            BakeValidationStatus assetStatus,
            bool isBakeStale,
            bool usesZeroGravityFallback,
            int formatVersion,
            int liveSpanCount,
            int bakedSpanCount,
            int sourceCount,
            int contourCount,
            int profileVariantCount,
            int totalSubspans,
            int totalNodes,
            int totalEdges,
            int errorCount,
            int warningCount,
            int infoCount,
            BakeHash128 liveSourceHash,
            BakeHash128 bakedSourceHash,
            BakeHash128 bakedContentHash)
        {
            HasBakedAsset = hasBakedAsset;
            AssetStatus = assetStatus;
            IsBakeStale = isBakeStale;
            UsesZeroGravityFallback = usesZeroGravityFallback;
            FormatVersion = formatVersion;
            LiveSpanCount = liveSpanCount;
            BakedSpanCount = bakedSpanCount;
            SourceCount = sourceCount;
            ContourCount = contourCount;
            ProfileVariantCount = profileVariantCount;
            TotalSubspans = totalSubspans;
            TotalNodes = totalNodes;
            TotalEdges = totalEdges;
            ErrorCount = errorCount;
            WarningCount = warningCount;
            InfoCount = infoCount;
            LiveSourceHash = liveSourceHash;
            BakedSourceHash = bakedSourceHash;
            BakedContentHash = bakedContentHash;
        }
    }
}
