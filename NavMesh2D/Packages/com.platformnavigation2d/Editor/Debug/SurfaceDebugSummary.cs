// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Holds aggregated span orientation, graph topology, and diagnostic counts for Scene View overlays.

namespace PlatformNavigation2D.Editor.Debug
{
    /// <summary>
    /// Aggregated span, graph topology, and diagnostic counts displayed in the Scene View debug overlay.
    /// </summary>
    internal readonly struct SurfaceDebugSummary
    {
        public int TotalSpans { get; }

        public int FloorSpans { get; }

        public int WallSpans { get; }

        public int CeilingSpans { get; }

        public int HoleSpans { get; }

        public int DiagnosticCount { get; }

        public int SubspanCount { get; }

        public int NodeCount { get; }

        public int EdgeCount { get; }

        public bool HasBakedGraph { get; }

        public bool HasLivePreviewGraph { get; }

        public SurfaceDebugSummary(
            int totalSpans,
            int floorSpans,
            int wallSpans,
            int ceilingSpans,
            int holeSpans,
            int diagnosticCount,
            int subspanCount = 0,
            int nodeCount = 0,
            int edgeCount = 0,
            bool hasBakedGraph = false,
            bool hasLivePreviewGraph = false)
        {
            TotalSpans = totalSpans;
            FloorSpans = floorSpans;
            WallSpans = wallSpans;
            CeilingSpans = ceilingSpans;
            HoleSpans = holeSpans;
            DiagnosticCount = diagnosticCount;
            SubspanCount = subspanCount;
            NodeCount = nodeCount;
            EdgeCount = edgeCount;
            HasBakedGraph = hasBakedGraph;
            HasLivePreviewGraph = hasLivePreviewGraph;
        }

        public SurfaceDebugSummary Combine(in SurfaceDebugSummary other)
        {
            return new SurfaceDebugSummary(
                TotalSpans + other.TotalSpans,
                FloorSpans + other.FloorSpans,
                WallSpans + other.WallSpans,
                CeilingSpans + other.CeilingSpans,
                HoleSpans + other.HoleSpans,
                DiagnosticCount + other.DiagnosticCount,
                SubspanCount + other.SubspanCount,
                NodeCount + other.NodeCount,
                EdgeCount + other.EdgeCount,
                HasBakedGraph || other.HasBakedGraph,
                HasLivePreviewGraph || other.HasLivePreviewGraph);
        }
    }
}
