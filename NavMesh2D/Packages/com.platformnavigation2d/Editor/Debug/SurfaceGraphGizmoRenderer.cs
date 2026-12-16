// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Renders Walkability, Clearance, and CSR SurfaceGraph Scene View overlays with zero-GC on Repaint.

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Core.Profiles;
using PlatformNavigation2D.Unity.Components;

namespace PlatformNavigation2D.Editor.Debug
{
    /// <summary>
    /// Scene View renderer for profile-aware <see cref="SurfaceGraph"/> diagnostic modes:
    /// <see cref="SurfaceDebugDisplayMode.Walkability"/>, <see cref="SurfaceDebugDisplayMode.Clearance"/>,
    /// and <see cref="SurfaceDebugDisplayMode.Graph"/> (see ADR-005 and Plan Section 12).
    /// </summary>
    public static class SurfaceGraphGizmoRenderer
    {
        private const int CachedNodeLabelCapacity = 512;
        private const int CachedClearanceLabelBuckets = 201;
        private const float ClearanceBucketStep = 0.05f;
        private const float MaxExactClearanceLabel = 10.0f;
        private const float MinGapDrawLength = 0.03f;
        private const float ClearanceSubspanLabelOffset = 0.20f;
        private const float GraphEdgeChevronAnchorT = 0.65f;
        private const float GraphNodeLabelOffset = 0.16f;
        private const float MinStepEdgeLength = 0.01f;
        private const string UnobstructedClearanceLabel = ">10m";

        private static readonly Vector3[] SegmentBuffer = new Vector3[2];
        private static readonly Vector3[] ChevronBuffer = new Vector3[3];
        private static readonly Vector3[] EnvelopeBuffer = new Vector3[4];
        private static readonly Vector3[] DiamondBuffer = new Vector3[5];
        private static readonly List<ParametricRange> SpanSubspanScratch = new List<ParametricRange>(16);
        private static readonly string[] NodeIdLabels = new string[CachedNodeLabelCapacity];
        private static readonly string[] ClearanceLabels = new string[CachedClearanceLabelBuckets];

        /// <summary>
        /// Renders the requested profile-dependent <see cref="SurfaceGraph"/> visualization mode
        /// for <paramref name="surface"/> without mutating the graph or allocating during <c>Repaint</c>.
        /// </summary>
        /// <param name="surface">Owning <see cref="NavigationSurface2D"/> providing plane depth.</param>
        /// <param name="graph">Pre-baked or cached <see cref="SurfaceGraph"/> to visualize.</param>
        /// <param name="profile">Active <see cref="AgentProfile"/> used for walkability and clearance thresholds.</param>
        /// <param name="diagnostics">Optional live geometry diagnostics drawn when enabled.</param>
        /// <param name="mode">Active display mode (<c>Walkability</c>, <c>Clearance</c>, or <c>Graph</c>).</param>
        /// <param name="sceneView">Target <see cref="SceneView"/> for camera distance culling.</param>
        /// <param name="isSelected"><c>true</c> if the surface or one of its children is selected.</param>
        public static void DrawGraphMode(
            NavigationSurface2D surface,
            SurfaceGraph graph,
            in AgentProfile profile,
            IReadOnlyList<GeometryDiagnostic> diagnostics,
            SurfaceDebugDisplayMode mode,
            SceneView sceneView,
            bool isSelected)
        {
            if (surface == null || graph == null || sceneView == null)
            {
                return;
            }

            Camera camera = sceneView.camera;
            float planeZ = surface.transform.position.z;
            IslandTransform2D islandTransform = surface.GetCurrentIslandTransform();
            Color previousColor = Handles.color;

            switch (mode)
            {
                case SurfaceDebugDisplayMode.Walkability:
                    DrawWalkabilityMode(graph, islandTransform, profile, planeZ, isSelected);
                    break;
                case SurfaceDebugDisplayMode.Clearance:
                    DrawClearanceMode(graph, islandTransform, profile, planeZ, camera, isSelected);
                    break;
                case SurfaceDebugDisplayMode.Graph:
                    DrawTopologyGraphMode(graph, islandTransform, planeZ, camera, isSelected);
                    break;
            }

            if (SurfaceDebugSettings.ShowDiagnostics && diagnostics != null && diagnostics.Count > 0)
            {
                SurfaceSpanGizmoRenderer.DrawSurface(surface, null, diagnostics, sceneView, isSelected);
            }

            Handles.color = previousColor;
        }

        private static void DrawWalkabilityMode(
            SurfaceGraph graph,
            in IslandTransform2D islandTransform,
            in AgentProfile profile,
            float planeZ,
            bool isSelected)
        {
            ReadOnlySpan<DirectedSurfaceSpan> spans = graph.Spans;
            ReadOnlySpan<WalkableSubspan> subspans = graph.Subspans;
            Vector2 gravity = graph.GravityDirection;
            float walkableWidth = isSelected
                ? SurfaceDebugPalette.WalkabilitySelectedWidth
                : SurfaceDebugPalette.WalkabilityUnselectedWidth;
            bool showNormals = SurfaceDebugSettings.ShowOutwardNormals;
            float normalTickLength = SurfaceDebugSettings.NormalLength * 0.55f;

            for (int i = 0; i < spans.Length; i++)
            {
                DirectedSurfaceSpan span = spans[i];
                if (!span.IsValid)
                {
                    continue;
                }

                Vector2 worldNormal = islandTransform.LocalToWorldDirection(span.OutwardNormal);
                float angle = SurfaceOrientationMath.ComputeSurfaceAngleDegrees(worldNormal, gravity);
                if (!profile.CanStandOnSurfaceAngle(angle))
                {
                    Handles.color = SurfaceDebugPalette.ApplySelectionAlpha(
                        SurfaceDebugPalette.BlockedBySlopeColor,
                        isSelected);
                    Handles.DrawDottedLine(
                        ToWorld3D(islandTransform.LocalToWorldPoint(span.Start), planeZ),
                        ToWorld3D(islandTransform.LocalToWorldPoint(span.End), planeZ),
                        SurfaceDebugPalette.HoleDottedScreenSpaceSize);
                    continue;
                }

                CollectSortedSubspansForSpan(subspans, span.Id, SpanSubspanScratch);
                DrawClearanceBlockedGaps(span, islandTransform, SpanSubspanScratch, planeZ, isSelected, isClearanceMode: false, profile.Height);

                for (int s = 0; s < SpanSubspanScratch.Count; s++)
                {
                    ParametricRange range = SpanSubspanScratch[s];
                    DrawWalkableInterval(span, islandTransform, range, walkableWidth, showNormals, normalTickLength, planeZ, isSelected);
                }
            }
        }

        private static void DrawClearanceMode(
            SurfaceGraph graph,
            in IslandTransform2D islandTransform,
            in AgentProfile profile,
            float planeZ,
            Camera camera,
            bool isSelected)
        {
            ReadOnlySpan<DirectedSurfaceSpan> spans = graph.Spans;
            ReadOnlySpan<WalkableSubspan> subspans = graph.Subspans;
            Vector2 gravity = graph.GravityDirection;
            bool showLabels = SurfaceDebugSettings.ShowSpanIds;
            float maxLabelDistance = SurfaceDebugSettings.MaxLabelDistance;
            float maxVisualHeight = profile.Height * SurfaceDebugPalette.ClearanceMaxVisualHeightMultiplier;
            float tightThreshold = profile.Height * SurfaceDebugPalette.ClearanceTightHeightMultiplier;

            for (int i = 0; i < spans.Length; i++)
            {
                DirectedSurfaceSpan span = spans[i];
                if (!span.IsValid)
                {
                    continue;
                }

                Vector2 worldNormal = islandTransform.LocalToWorldDirection(span.OutwardNormal);
                float angle = SurfaceOrientationMath.ComputeSurfaceAngleDegrees(worldNormal, gravity);
                if (!profile.CanStandOnSurfaceAngle(angle))
                {
                    Handles.color = SurfaceDebugPalette.ApplySelectionAlpha(
                        SurfaceDebugPalette.BlockedBySlopeColor,
                        isSelected);
                    Handles.DrawDottedLine(
                        ToWorld3D(islandTransform.LocalToWorldPoint(span.Start), planeZ),
                        ToWorld3D(islandTransform.LocalToWorldPoint(span.End), planeZ),
                        SurfaceDebugPalette.HoleDottedScreenSpaceSize);
                    continue;
                }

                CollectSortedSubspansForSpan(subspans, span.Id, SpanSubspanScratch);
                DrawClearanceBlockedGaps(span, islandTransform, SpanSubspanScratch, planeZ, isSelected, isClearanceMode: true, profile.Height);

                for (int s = 0; s < SpanSubspanScratch.Count; s++)
                {
                    ParametricRange range = SpanSubspanScratch[s];
                    DrawClearanceEnvelope(
                        span,
                        islandTransform,
                        range,
                        maxVisualHeight,
                        tightThreshold,
                        showLabels,
                        maxLabelDistance,
                        camera,
                        planeZ,
                        isSelected);
                }
            }
        }

        private static void DrawTopologyGraphMode(
            SurfaceGraph graph,
            in IslandTransform2D islandTransform,
            float planeZ,
            Camera camera,
            bool isSelected)
        {
            DrawSubtleBackdropSpans(graph.Spans, islandTransform, planeZ, isSelected);

            ReadOnlySpan<SurfaceNode> nodes = graph.Nodes;
            ReadOnlySpan<GraphEdge> edges = graph.Edges;
            float edgeWidth = isSelected
                ? SurfaceDebugPalette.GraphEdgeWidthSelected
                : SurfaceDebugPalette.GraphEdgeWidthUnselected;

            for (int i = 0; i < edges.Length; i++)
            {
                GraphEdge edge = edges[i];
                if (edge.FromNodeId < 0 || edge.FromNodeId >= nodes.Length
                    || edge.ToNodeId < 0 || edge.ToNodeId >= nodes.Length)
                {
                    continue;
                }

                SurfaceNode fromNode = nodes[edge.FromNodeId];
                SurfaceNode toNode = nodes[edge.ToNodeId];
                DrawGraphEdge(edge, fromNode, toNode, islandTransform, edgeWidth, planeZ, isSelected);
            }

            float nodeRadius = isSelected
                ? SurfaceDebugPalette.GraphNodeRadiusSelected
                : SurfaceDebugPalette.GraphNodeRadiusUnselected;
            bool showNodeIds = SurfaceDebugSettings.ShowSpanIds;
            float maxLabelDistance = SurfaceDebugSettings.MaxLabelDistance;

            Handles.color = SurfaceDebugPalette.ApplySelectionAlpha(
                SurfaceDebugPalette.GraphNodeColor,
                isSelected);

            for (int i = 0; i < nodes.Length; i++)
            {
                SurfaceNode node = nodes[i];
                Vector2 worldPos = islandTransform.LocalToWorldPoint(node.Position);
                Vector2 worldNormal = islandTransform.LocalToWorldDirection(node.OutwardNormal);
                Vector2 shiftedPos = worldPos + (worldNormal * SurfaceDebugPalette.GraphEdgeNormalOffset);
                DrawDiamond(shiftedPos, Vector2.right, Vector2.up, nodeRadius, edgeWidth, planeZ);

                if (showNodeIds)
                {
                    Vector2 labelPos = shiftedPos + (worldNormal * GraphNodeLabelOffset);
                    if (SurfaceSpanGizmoRenderer.ShouldDrawPointLabel(camera, labelPos, planeZ, maxLabelDistance))
                    {
                        Handles.Label(
                            ToWorld3D(labelPos, planeZ),
                            GetNodeLabelText(node.Id),
                            SurfaceSpanGizmoRenderer.GetSharedLabelStyle());
                    }
                }
            }
        }

        private static void DrawWalkableInterval(
            in DirectedSurfaceSpan span,
            in IslandTransform2D islandTransform,
            in ParametricRange range,
            float lineWidth,
            bool showNormals,
            float normalTickLength,
            float planeZ,
            bool isSelected)
        {
            Vector2 start = islandTransform.LocalToWorldPoint(span.EvaluatePoint(range.StartT));
            Vector2 end = islandTransform.LocalToWorldPoint(span.EvaluatePoint(range.EndT));
            Vector2 normal = islandTransform.LocalToWorldDirection(span.OutwardNormal);

            Handles.color = SurfaceDebugPalette.ApplySelectionAlpha(
                SurfaceDebugPalette.WalkableSubspanColor,
                isSelected);
            DrawLineSegment(ToWorld3D(start, planeZ), ToWorld3D(end, planeZ), lineWidth);

            // End boundary ticks clearly delineate split subspan intervals without relying solely on color.
            float tick = SurfaceDebugPalette.WalkabilityEndTickHalfLength;
            DrawLineSegment(
                ToWorld3D(start, planeZ),
                ToWorld3D(start + (normal * tick), planeZ),
                lineWidth * 0.75f);
            DrawLineSegment(
                ToWorld3D(end, planeZ),
                ToWorld3D(end + (normal * tick), planeZ),
                lineWidth * 0.75f);

            if (showNormals)
            {
                Vector2 mid = (start + end) * 0.5f;
                DrawLineSegment(
                    ToWorld3D(mid, planeZ),
                    ToWorld3D(mid + (normal * normalTickLength), planeZ),
                    lineWidth * 0.65f);
            }
        }

        private static void DrawClearanceBlockedGaps(
            in DirectedSurfaceSpan span,
            in IslandTransform2D islandTransform,
            List<ParametricRange> sortedSubspans,
            float planeZ,
            bool isSelected,
            bool isClearanceMode,
            float profileHeight)
        {
            float cursor = 0f;
            for (int i = 0; i < sortedSubspans.Count; i++)
            {
                ParametricRange sub = sortedSubspans[i];
                if (sub.StartT > cursor)
                {
                    DrawBlockedGapSegment(span, islandTransform, cursor, sub.StartT, planeZ, isSelected, isClearanceMode, profileHeight);
                }

                if (sub.EndT > cursor)
                {
                    cursor = sub.EndT;
                }
            }

            if (cursor < 1f)
            {
                DrawBlockedGapSegment(span, islandTransform, cursor, 1f, planeZ, isSelected, isClearanceMode, profileHeight);
            }
        }

        private static void DrawBlockedGapSegment(
            in DirectedSurfaceSpan span,
            in IslandTransform2D islandTransform,
            float startT,
            float endT,
            float planeZ,
            bool isSelected,
            bool isClearanceMode,
            float profileHeight)
        {
            float worldLength = (endT - startT) * span.Length;
            if (worldLength < MinGapDrawLength)
            {
                return;
            }

            Vector2 start = islandTransform.LocalToWorldPoint(span.EvaluatePoint(startT));
            Vector2 end = islandTransform.LocalToWorldPoint(span.EvaluatePoint(endT));
            Vector2 normal = islandTransform.LocalToWorldDirection(span.OutwardNormal);
            Vector2 tangent = islandTransform.LocalToWorldDirection(span.Tangent);

            Color baseColor = isClearanceMode
                ? SurfaceDebugPalette.ClearanceBlockedColor
                : SurfaceDebugPalette.BlockedByClearanceColor;
            Handles.color = SurfaceDebugPalette.ApplySelectionAlpha(baseColor, isSelected);

            Handles.DrawDottedLine(
                ToWorld3D(start, planeZ),
                ToWorld3D(end, planeZ),
                SurfaceDebugPalette.HoleDottedScreenSpaceSize);

            if (isClearanceMode)
            {
                float blockedHeight = profileHeight * SurfaceDebugPalette.ClearanceBlockedOutlineHeightRatio;
                DrawEnvelopeOutline(start, end, normal, blockedHeight, 1.8f, planeZ);
            }

            int tickCount = Mathf.Max(1, Mathf.FloorToInt(worldLength / SurfaceDebugPalette.BlockedHatchSpacingWorld));
            float crossHalf = SurfaceDebugPalette.BlockedHatchCrossSize;
            float offsetAlongNormal = isClearanceMode ? crossHalf * 1.6f : crossHalf * 1.1f;

            for (int t = 0; t < tickCount; t++)
            {
                float ratio = (t + 0.5f) / tickCount;
                Vector2 center = Vector2.Lerp(start, end, ratio) + (normal * offsetAlongNormal);
                DrawCross(center, tangent, normal, crossHalf, 1.8f, planeZ);
            }
        }

        private static void DrawClearanceEnvelope(
            in DirectedSurfaceSpan span,
            in IslandTransform2D islandTransform,
            in ParametricRange range,
            float maxVisualHeight,
            float tightThreshold,
            bool showLabels,
            float maxLabelDistance,
            Camera camera,
            float planeZ,
            bool isSelected)
        {
            Vector2 start = islandTransform.LocalToWorldPoint(span.EvaluatePoint(range.StartT));
            Vector2 end = islandTransform.LocalToWorldPoint(span.EvaluatePoint(range.EndT));
            Vector2 normal = islandTransform.LocalToWorldDirection(span.OutwardNormal);
            float visualHeight = Mathf.Min(range.MeasuredClearance, maxVisualHeight);
            bool isTight = range.MeasuredClearance < tightThreshold;

            Color color = isTight
                ? SurfaceDebugPalette.ClearanceTightColor
                : SurfaceDebugPalette.ClearanceComfortColor;
            Handles.color = SurfaceDebugPalette.ApplySelectionAlpha(color, isSelected);

            float lineWidth = isSelected ? 2.6f : 1.5f;
            DrawLineSegment(ToWorld3D(start, planeZ), ToWorld3D(end, planeZ), lineWidth);
            DrawEnvelopeOutline(start, end, normal, visualHeight, lineWidth * 0.75f, planeZ);

            if (isTight && visualHeight > SurfaceDebugPalette.ClearanceTightDoubleBarOffset * 2f)
            {
                // Double cap bar gives tight clearance regions a distinct silhouette independent of color.
                float innerHeight = visualHeight - SurfaceDebugPalette.ClearanceTightDoubleBarOffset;
                DrawLineSegment(
                    ToWorld3D(start + (normal * innerHeight), planeZ),
                    ToWorld3D(end + (normal * innerHeight), planeZ),
                    lineWidth * 0.65f);
            }

            if (showLabels)
            {
                Vector2 labelPos = ((start + end) * 0.5f)
                    + (normal * (visualHeight + ClearanceSubspanLabelOffset));
                if (SurfaceSpanGizmoRenderer.ShouldDrawLabel(camera, start, end, labelPos, planeZ, maxLabelDistance))
                {
                    Handles.Label(
                        ToWorld3D(labelPos, planeZ),
                        GetClearanceLabelText(range.MeasuredClearance),
                        SurfaceSpanGizmoRenderer.GetSharedLabelStyle());
                }
            }
        }

        private static void DrawSubtleBackdropSpans(
            ReadOnlySpan<DirectedSurfaceSpan> spans,
            in IslandTransform2D islandTransform,
            float planeZ,
            bool isSelected)
        {
            Handles.color = SurfaceDebugPalette.ApplySelectionAlpha(
                SurfaceDebugPalette.BlockedBySlopeColor,
                isSelected);

            for (int i = 0; i < spans.Length; i++)
            {
                DirectedSurfaceSpan span = spans[i];
                if (!span.IsValid)
                {
                    continue;
                }

                Handles.DrawDottedLine(
                    ToWorld3D(islandTransform.LocalToWorldPoint(span.Start), planeZ),
                    ToWorld3D(islandTransform.LocalToWorldPoint(span.End), planeZ),
                    SurfaceDebugPalette.HoleDottedScreenSpaceSize);
            }
        }

        private static void DrawGraphEdge(
            in GraphEdge edge,
            in SurfaceNode fromNode,
            in SurfaceNode toNode,
            in IslandTransform2D islandTransform,
            float edgeWidth,
            float planeZ,
            bool isSelected)
        {
            Vector2 fromPos = islandTransform.LocalToWorldPoint(fromNode.Position);
            Vector2 fromNormal = islandTransform.LocalToWorldDirection(fromNode.OutwardNormal);
            Vector2 toPos = islandTransform.LocalToWorldPoint(toNode.Position);
            Vector2 toNormal = islandTransform.LocalToWorldDirection(toNode.OutwardNormal);

            Vector2 start = fromPos + (fromNormal * SurfaceDebugPalette.GraphEdgeNormalOffset);
            Vector2 end = toPos + (toNormal * SurfaceDebugPalette.GraphEdgeNormalOffset);
            Vector2 delta = end - start;
            float distance = delta.magnitude;
            if (distance <= MinStepEdgeLength)
            {
                return;
            }

            Vector2 direction = delta / distance;
            Vector2 perpendicular = new Vector2(-direction.y, direction.x);

            Handles.color = SurfaceDebugPalette.GetGraphEdgeColor(edge, isSelected);

            if (!edge.IsEnabled)
            {
                Handles.DrawDottedLine(
                    ToWorld3D(start, planeZ),
                    ToWorld3D(end, planeZ),
                    SurfaceDebugPalette.HoleDottedScreenSpaceSize);
                return;
            }

            if (edge.Kind == TraversalKind.Step)
            {
                Vector2 lift = (fromNormal + toNormal).normalized;
                if (lift.sqrMagnitude <= 1e-4f)
                {
                    lift = Vector2.up;
                }

                Vector2 mid = ((start + end) * 0.5f) + (lift * SurfaceDebugPalette.GraphStepArcLift);
                ChevronBuffer[0] = ToWorld3D(start, planeZ);
                ChevronBuffer[1] = ToWorld3D(mid, planeZ);
                ChevronBuffer[2] = ToWorld3D(end, planeZ);
                Handles.DrawAAPolyLine(edgeWidth * 1.15f, ChevronBuffer);

                Vector2 stepDir = (end - mid).normalized;
                Vector2 stepPerp = new Vector2(-stepDir.y, stepDir.x);
                DrawChevron(
                    mid + (stepDir * (SurfaceDebugPalette.GraphEdgeArrowLength * 0.5f)),
                    stepDir,
                    stepPerp,
                    SurfaceDebugPalette.GraphEdgeArrowLength,
                    SurfaceDebugPalette.GraphEdgeArrowHalfWidth,
                    edgeWidth,
                    planeZ);
                return;
            }

            DrawLineSegment(ToWorld3D(start, planeZ), ToWorld3D(end, planeZ), edgeWidth);

            float arrowLength = Mathf.Min(SurfaceDebugPalette.GraphEdgeArrowLength, distance * 0.35f);
            float arrowHalfWidth = arrowLength * 0.5f;
            Vector2 arrowTip = Vector2.Lerp(start, end, GraphEdgeChevronAnchorT);
            DrawChevron(arrowTip, direction, perpendicular, arrowLength, arrowHalfWidth, edgeWidth, planeZ);
        }

        private static void CollectSortedSubspansForSpan(
            ReadOnlySpan<WalkableSubspan> subspans,
            int spanId,
            List<ParametricRange> destination)
        {
            destination.Clear();
            for (int i = 0; i < subspans.Length; i++)
            {
                WalkableSubspan sub = subspans[i];
                if (sub.SpanId == spanId)
                {
                    destination.Add(new ParametricRange(sub.StartT, sub.EndT, sub.MeasuredClearance));
                }
            }

            // Insertion sort avoids delegate/IComparer allocations while sorting typically 1..4 intervals.
            for (int i = 1; i < destination.Count; i++)
            {
                ParametricRange key = destination[i];
                int j = i - 1;
                while (j >= 0 && destination[j].StartT > key.StartT)
                {
                    destination[j + 1] = destination[j];
                    j--;
                }

                destination[j + 1] = key;
            }
        }

        private static void DrawEnvelopeOutline(
            Vector2 start,
            Vector2 end,
            Vector2 normal,
            float height,
            float width,
            float planeZ)
        {
            Vector2 topStart = start + (normal * height);
            Vector2 topEnd = end + (normal * height);
            EnvelopeBuffer[0] = ToWorld3D(start, planeZ);
            EnvelopeBuffer[1] = ToWorld3D(topStart, planeZ);
            EnvelopeBuffer[2] = ToWorld3D(topEnd, planeZ);
            EnvelopeBuffer[3] = ToWorld3D(end, planeZ);
            Handles.DrawAAPolyLine(width, EnvelopeBuffer);
        }

        private static void DrawCross(
            Vector2 center,
            Vector2 axisA,
            Vector2 axisB,
            float halfSize,
            float width,
            float planeZ)
        {
            Vector2 diag1 = (axisA + axisB) * halfSize;
            Vector2 diag2 = (axisA - axisB) * halfSize;
            DrawLineSegment(ToWorld3D(center - diag1, planeZ), ToWorld3D(center + diag1, planeZ), width);
            DrawLineSegment(ToWorld3D(center - diag2, planeZ), ToWorld3D(center + diag2, planeZ), width);
        }

        private static void DrawChevron(
            Vector2 tip,
            Vector2 direction,
            Vector2 perpendicular,
            float length,
            float halfWidth,
            float width,
            float planeZ)
        {
            Vector2 basePoint = tip - (direction * length);
            ChevronBuffer[0] = ToWorld3D(basePoint + (perpendicular * halfWidth), planeZ);
            ChevronBuffer[1] = ToWorld3D(tip, planeZ);
            ChevronBuffer[2] = ToWorld3D(basePoint - (perpendicular * halfWidth), planeZ);
            Handles.DrawAAPolyLine(width, ChevronBuffer);
        }

        private static void DrawDiamond(
            Vector2 center,
            Vector2 axisA,
            Vector2 axisB,
            float radius,
            float width,
            float planeZ)
        {
            DiamondBuffer[0] = ToWorld3D(center + (axisB * radius), planeZ);
            DiamondBuffer[1] = ToWorld3D(center + (axisA * radius), planeZ);
            DiamondBuffer[2] = ToWorld3D(center - (axisB * radius), planeZ);
            DiamondBuffer[3] = ToWorld3D(center - (axisA * radius), planeZ);
            DiamondBuffer[4] = DiamondBuffer[0];
            Handles.DrawAAPolyLine(width, DiamondBuffer);
        }

        private static void DrawLineSegment(Vector3 start, Vector3 end, float width)
        {
            SegmentBuffer[0] = start;
            SegmentBuffer[1] = end;
            Handles.DrawAAPolyLine(width, SegmentBuffer);
        }

        private static string GetNodeLabelText(int nodeId)
        {
            if (nodeId >= 0 && nodeId < CachedNodeLabelCapacity)
            {
                string cached = NodeIdLabels[nodeId];
                if (cached == null)
                {
                    cached = "N" + nodeId;
                    NodeIdLabels[nodeId] = cached;
                }

                return cached;
            }

            return "N" + nodeId;
        }

        private static string GetClearanceLabelText(float measuredClearance)
        {
            if (measuredClearance >= MaxExactClearanceLabel)
            {
                return UnobstructedClearanceLabel;
            }

            int bucket = Mathf.Clamp(
                Mathf.RoundToInt(measuredClearance / ClearanceBucketStep),
                0,
                CachedClearanceLabelBuckets - 1);

            string cached = ClearanceLabels[bucket];
            if (cached == null)
            {
                float quantized = bucket * ClearanceBucketStep;
                cached = quantized.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + "m";
                ClearanceLabels[bucket] = cached;
            }

            return cached;
        }

        private static Vector3 ToWorld3D(Vector2 point, float planeZ)
        {
            return new Vector3(point.x, point.y, planeZ);
        }

        private readonly struct ParametricRange
        {
            public readonly float StartT;
            public readonly float EndT;
            public readonly float MeasuredClearance;

            public ParametricRange(float startT, float endT, float measuredClearance)
            {
                StartT = startT;
                EndT = endT;
                MeasuredClearance = measuredClearance;
            }
        }
    }
}
