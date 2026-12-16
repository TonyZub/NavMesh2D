// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Holds aggregated span, graph, link, dynamic island, obstacle, bridge, and agent counts for overlays.

namespace PlatformNavigation2D.Editor.Debug
{
    /// <summary>
    /// Aggregated span, graph topology, link, dynamic world, and diagnostic counts displayed in the overlay.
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

        public int LinkCount { get; }

        public int ActiveAgentCount { get; }

        public int DynamicIslandCount { get; }

        public int ObstacleCount { get; }

        public int BlockingObstacleCount { get; }

        public int DynamicBridgeCount { get; }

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
            int linkCount = 0,
            int activeAgentCount = 0,
            int dynamicIslandCount = 0,
            int obstacleCount = 0,
            int blockingObstacleCount = 0,
            int dynamicBridgeCount = 0,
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
            LinkCount = linkCount;
            ActiveAgentCount = activeAgentCount;
            DynamicIslandCount = dynamicIslandCount;
            ObstacleCount = obstacleCount;
            BlockingObstacleCount = blockingObstacleCount;
            DynamicBridgeCount = dynamicBridgeCount;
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
                LinkCount + other.LinkCount,
                ActiveAgentCount + other.ActiveAgentCount,
                DynamicIslandCount + other.DynamicIslandCount,
                ObstacleCount + other.ObstacleCount,
                BlockingObstacleCount + other.BlockingObstacleCount,
                DynamicBridgeCount + other.DynamicBridgeCount,
                HasBakedGraph || other.HasBakedGraph,
                HasLivePreviewGraph || other.HasLivePreviewGraph);
        }
    }
}
