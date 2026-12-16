// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Holds aggregated span orientation and diagnostic counts for Scene View overlays.

namespace PlatformNavigation2D.Editor.Debug
{
    /// <summary>
    /// Aggregated span and diagnostic counts displayed in the Scene View debug overlay.
    /// </summary>
    internal readonly struct SurfaceDebugSummary
    {
        public int TotalSpans { get; }

        public int FloorSpans { get; }

        public int WallSpans { get; }

        public int CeilingSpans { get; }

        public int HoleSpans { get; }

        public int DiagnosticCount { get; }

        public SurfaceDebugSummary(
            int totalSpans,
            int floorSpans,
            int wallSpans,
            int ceilingSpans,
            int holeSpans,
            int diagnosticCount)
        {
            TotalSpans = totalSpans;
            FloorSpans = floorSpans;
            WallSpans = wallSpans;
            CeilingSpans = ceilingSpans;
            HoleSpans = holeSpans;
            DiagnosticCount = diagnosticCount;
        }

        public SurfaceDebugSummary Combine(in SurfaceDebugSummary other)
        {
            return new SurfaceDebugSummary(
                TotalSpans + other.TotalSpans,
                FloorSpans + other.FloorSpans,
                WallSpans + other.WallSpans,
                CeilingSpans + other.CeilingSpans,
                HoleSpans + other.HoleSpans,
                DiagnosticCount + other.DiagnosticCount);
        }
    }
}
