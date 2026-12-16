// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Renders NavigationObstacle2D OBBs, DynamicIsland bounds, and DynamicBridgeEdges with 0 B GC.

using System;
using UnityEngine;
using UnityEditor;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Unity.Components;

namespace PlatformNavigation2D.Editor.Debug
{
    /// <summary>
    /// Scene View renderer for M4 Dynamic World diagnostics: <see cref="NavigationObstacle2D"/>
    /// blocking/open OBB silhouettes, <see cref="DynamicBridgeEdge"/> inter-island docking bridges,
    /// and <see cref="SurfaceMobility.DynamicIsland"/> world-bounds frames with strictly 0 B GC on
    /// <c>EventType.Repaint</c> (see ADR-007 and Plan Section 12).
    /// </summary>
    public static class SurfaceDynamicGizmoRenderer
    {
        private const float MinBridgeLength = 1e-4f;
        private const float BridgeArrowAnchorT = 0.56f;
        private const int MaxHatchLinesPerSide = 8;
        private const string LabelObstacleBlocked = "BLOCKED";
        private const string LabelObstacleOpen = "OPEN";
        private const string LabelBridgeWalk = "Bridge";
        private const string LabelBridgeStep = "Step Bridge";
        private const string LabelBridgeBlocked = "Bridge [X]";
        private const string LabelDynamicIsland = "DynamicIsland";

        private static readonly Vector3[] SegmentBuffer = new Vector3[2];
        private static readonly Vector3[] ChevronBuffer = new Vector3[3];
        private static readonly Vector3[] DiamondBuffer = new Vector3[5];
        private static readonly Vector3[] ObbLoopBuffer = new Vector3[5];
        private static readonly Vector3[] CornerBuffer = new Vector3[3];

        /// <summary>
        /// Draws a scene <see cref="NavigationObstacle2D"/> using shape-coded blocking (solid OBB +
        /// diagonal hatch + center X) versus open (dashed OBB + center diamond) silhouettes.
        /// </summary>
        /// <param name="obstacle">Obstacle component to visualize.</param>
        /// <param name="agentRadiusForPreview">
        /// Optional active agent profile radius in world units; when &gt; 0 and
        /// <see cref="NavigationObstacle2D.ExpandByAgentRadius"/> is enabled, draws an expanded dashed outline.
        /// </param>
        /// <param name="sceneView">Target <see cref="SceneView"/> for distance culling.</param>
        /// <param name="isSelected"><c>true</c> when the obstacle is selected.</param>
        public static void DrawObstacle(
            NavigationObstacle2D obstacle,
            float agentRadiusForPreview,
            SceneView sceneView,
            bool isSelected)
        {
            if (obstacle == null || sceneView == null)
            {
                return;
            }

            obstacle.GetWorldObstacleBox(out Vector2 center, out Vector2 halfExtents, out float rotationRadians);
            float planeZ = obstacle.transform.position.z;
            bool isBlocking = obstacle.EffectiveIsBlocking;
            float expandedPad = obstacle.ExpandByAgentRadius && agentRadiusForPreview > 0f
                ? agentRadiusForPreview
                : 0f;

            DrawObstacleObb(
                center,
                halfExtents,
                rotationRadians,
                isBlocking,
                expandedPad,
                planeZ,
                sceneView.camera,
                isSelected);
        }

        /// <summary>
        /// Draws a pure Core <see cref="ObstacleBlocker2D"/> oriented bounding box in the Scene View.
        /// </summary>
        /// <param name="center">World-space OBB center.</param>
        /// <param name="halfExtents">OBB half-extents along local X and Y axes.</param>
        /// <param name="rotationRadians">Counter-clockwise Z rotation in radians.</param>
        /// <param name="isBlocking"><c>true</c> for active blocking door/barrier; <c>false</c> for open/passable.</param>
        /// <param name="expandedRadius">Optional positive agent-radius expansion outline in world units.</param>
        /// <param name="planeZ">World Z coordinate of the 2D navigation plane.</param>
        /// <param name="camera">Active Scene View camera for label distance culling.</param>
        /// <param name="isSelected">Whether full selection contrast is applied.</param>
        public static void DrawObstacleObb(
            Vector2 center,
            Vector2 halfExtents,
            float rotationRadians,
            bool isBlocking,
            float expandedRadius,
            float planeZ,
            Camera camera,
            bool isSelected)
        {
            float cos = Mathf.Cos(rotationRadians);
            float sin = Mathf.Sin(rotationRadians);
            Vector2 axisX = new Vector2(cos, sin);
            Vector2 axisY = new Vector2(-sin, cos);
            float lineWidth = isSelected
                ? SurfaceDebugPalette.ObstacleLineWidthSelected
                : SurfaceDebugPalette.ObstacleLineWidthUnselected;

            Color previousColor = Handles.color;

            if (isBlocking)
            {
                FillObbLoopBuffer(center, axisX, axisY, halfExtents, planeZ);
                Handles.color = SurfaceDebugPalette.ApplySelectionAlpha(
                    SurfaceDebugPalette.ObstacleBlockingColor,
                    isSelected);
                Handles.DrawAAPolyLine(lineWidth, ObbLoopBuffer);

                DrawDiagonalHatch(center, axisX, axisY, halfExtents, lineWidth * 0.65f, planeZ);
                DrawCross(center, axisX, axisY, SurfaceDebugPalette.ObstacleCenterMarkerRadius, lineWidth, planeZ);

                if (expandedRadius > 0f)
                {
                    Vector2 expandedHalf = new Vector2(
                        halfExtents.x + expandedRadius,
                        halfExtents.y + expandedRadius);
                    FillObbLoopBuffer(center, axisX, axisY, expandedHalf, planeZ);
                    Handles.color = SurfaceDebugPalette.ApplySelectionAlpha(
                        SurfaceDebugPalette.ObstacleExpandedColor,
                        isSelected);
                    DrawDottedLoop(ObbLoopBuffer);
                }
            }
            else
            {
                FillObbLoopBuffer(center, axisX, axisY, halfExtents, planeZ);
                Handles.color = SurfaceDebugPalette.ApplySelectionAlpha(
                    SurfaceDebugPalette.ObstacleOpenColor,
                    isSelected);
                DrawDottedLoop(ObbLoopBuffer);
                DrawDiamond(center, axisX, axisY, SurfaceDebugPalette.ObstacleCenterMarkerRadius, lineWidth * 0.85f, planeZ);
            }

            if (SurfaceDebugSettings.ShowSpanIds && camera != null)
            {
                Vector2 labelPos = center + (axisY * (halfExtents.y + SurfaceDebugPalette.ObstacleLabelOffsetY));
                if (SurfaceSpanGizmoRenderer.ShouldDrawPointLabel(
                    camera,
                    labelPos,
                    planeZ,
                    SurfaceDebugSettings.MaxLabelDistance))
                {
                    Handles.Label(
                        ToWorld3D(labelPos, planeZ),
                        isBlocking ? LabelObstacleBlocked : LabelObstacleOpen,
                        SurfaceSpanGizmoRenderer.GetSharedLabelStyle());
                }
            }

            Handles.color = previousColor;
        }

        /// <summary>
        /// Draws all inter-island <see cref="DynamicBridgeEdge"/> connections currently active inside
        /// <paramref name="dynamicWorld"/> without GC allocations.
        /// </summary>
        /// <param name="dynamicWorld">Composite dynamic world supplying bridge edges and global node coordinates.</param>
        /// <param name="planeZ">World Z coordinate of the 2D navigation plane.</param>
        /// <param name="sceneView">Target <see cref="SceneView"/> for label distance culling.</param>
        /// <param name="isSelected">Whether full contrast is applied.</param>
        /// <returns>Number of inter-island bridge edges rendered.</returns>
        public static int DrawDynamicBridges(
            DynamicNavigationWorld dynamicWorld,
            float planeZ,
            SceneView sceneView,
            bool isSelected)
        {
            if (dynamicWorld == null || sceneView == null || dynamicWorld.DynamicBridgeCount == 0)
            {
                return 0;
            }

            Camera camera = sceneView.camera;
            Vector2 antiGravity = dynamicWorld.GravityDirection.sqrMagnitude > SurfaceOrientationMath.MinVectorLengthSquared
                ? -dynamicWorld.GravityDirection.normalized
                : Vector2.up;
            bool showLabels = SurfaceDebugSettings.ShowSpanIds;
            float maxLabelDistance = SurfaceDebugSettings.MaxLabelDistance;
            Color previousColor = Handles.color;

            ReadOnlySpan<DynamicBridgeEdge> bridges = dynamicWorld.DynamicBridgeEdges;
            int interIslandCount = 0;

            for (int i = 0; i < bridges.Length; i++)
            {
                DynamicBridgeEdge bridge = bridges[i];
                if (!bridge.IsInterIsland)
                {
                    continue;
                }

                interIslandCount++;
                Vector2 from = dynamicWorld.GetGlobalNodeWorldPosition(bridge.FromGlobalNodeId);
                Vector2 to = dynamicWorld.GetGlobalNodeWorldPosition(bridge.ToGlobalNodeId);
                DrawSingleBridge(bridge, from, to, antiGravity, planeZ, camera, showLabels, maxLabelDistance, isSelected);
            }

            Handles.color = previousColor;
            return interIslandCount;
        }

        /// <summary>
        /// Draws a corner-bracketed dashed world-space frame around a <see cref="SurfaceMobility.DynamicIsland"/>
        /// so moving platforms are visually distinct from static world geometry.
        /// </summary>
        /// <param name="surface">Dynamic island surface component.</param>
        /// <param name="localBounds">Tight island-local bounding box of spans.</param>
        /// <param name="sceneView">Target <see cref="SceneView"/> for distance culling.</param>
        /// <param name="isSelected"><c>true</c> if the island is selected.</param>
        public static void DrawIslandBoundsFrame(
            NavigationSurface2D surface,
            Rect localBounds,
            SceneView sceneView,
            bool isSelected)
        {
            if (surface == null || sceneView == null || (localBounds.width <= 0f && localBounds.height <= 0f))
            {
                return;
            }

            IslandTransform2D islandTransform = surface.GetCurrentIslandTransform();
            Rect worldBounds = islandTransform.TransformBounds(localBounds);
            float pad = SurfaceDebugPalette.IslandBoundsPadding;
            float minX = worldBounds.xMin - pad;
            float minY = worldBounds.yMin - pad;
            float maxX = worldBounds.xMax + pad;
            float maxY = worldBounds.yMax + pad;
            float planeZ = surface.transform.position.z;

            Color previousColor = Handles.color;
            Handles.color = SurfaceDebugPalette.ApplySelectionAlpha(
                SurfaceDebugPalette.DynamicIslandBoundsColor,
                isSelected);

            ObbLoopBuffer[0] = new Vector3(minX, minY, planeZ);
            ObbLoopBuffer[1] = new Vector3(maxX, minY, planeZ);
            ObbLoopBuffer[2] = new Vector3(maxX, maxY, planeZ);
            ObbLoopBuffer[3] = new Vector3(minX, maxY, planeZ);
            ObbLoopBuffer[4] = ObbLoopBuffer[0];
            DrawDottedLoop(ObbLoopBuffer);

            float corner = Mathf.Min(
                SurfaceDebugPalette.IslandBoundsCornerLength,
                Mathf.Min(maxX - minX, maxY - minY) * 0.35f);
            float cornerWidth = isSelected ? 2.6f : 1.6f;

            DrawCornerBracket(minX, minY, corner, corner, cornerWidth, planeZ);
            DrawCornerBracket(maxX, minY, -corner, corner, cornerWidth, planeZ);
            DrawCornerBracket(maxX, maxY, -corner, -corner, cornerWidth, planeZ);
            DrawCornerBracket(minX, maxY, corner, -corner, cornerWidth, planeZ);

            if (SurfaceDebugSettings.ShowSpanIds)
            {
                Vector2 labelPos = new Vector2((minX + maxX) * 0.5f, maxY + 0.22f);
                if (SurfaceSpanGizmoRenderer.ShouldDrawPointLabel(
                    sceneView.camera,
                    labelPos,
                    planeZ,
                    SurfaceDebugSettings.MaxLabelDistance))
                {
                    Handles.Label(
                        ToWorld3D(labelPos, planeZ),
                        LabelDynamicIsland,
                        SurfaceSpanGizmoRenderer.GetSharedLabelStyle());
                }
            }

            Handles.color = previousColor;
        }

        private static void DrawSingleBridge(
            in DynamicBridgeEdge bridge,
            Vector2 from,
            Vector2 to,
            Vector2 antiGravity,
            float planeZ,
            Camera camera,
            bool showLabels,
            float maxLabelDistance,
            bool isSelected)
        {
            Vector2 delta = to - from;
            float distance = delta.magnitude;
            if (distance <= MinBridgeLength)
            {
                return;
            }

            float width = isSelected
                ? SurfaceDebugPalette.DynamicBridgeLineWidth
                : SurfaceDebugPalette.DynamicBridgeLineWidth * 0.72f;
            Vector2 apex = ((from + to) * 0.5f) + (antiGravity * SurfaceDebugPalette.DynamicBridgeArcLift);

            if (bridge.IsBlocked)
            {
                Handles.color = SurfaceDebugPalette.ApplySelectionAlpha(
                    SurfaceDebugPalette.DynamicBridgeBlockedColor,
                    isSelected);
                Handles.DrawDottedLine(
                    ToWorld3D(from, planeZ),
                    ToWorld3D(to, planeZ),
                    SurfaceDebugPalette.HoleDottedScreenSpaceSize);
                DrawCross((from + to) * 0.5f, Vector2.right, Vector2.up, 0.14f, width, planeZ);
            }
            else
            {
                Color color = bridge.Kind == TraversalKind.Step
                    ? SurfaceDebugPalette.DynamicBridgeStepColor
                    : SurfaceDebugPalette.DynamicBridgeWalkColor;
                Handles.color = SurfaceDebugPalette.ApplySelectionAlpha(color, isSelected);

                ChevronBuffer[0] = ToWorld3D(from, planeZ);
                ChevronBuffer[1] = ToWorld3D(apex, planeZ);
                ChevronBuffer[2] = ToWorld3D(to, planeZ);
                Handles.DrawAAPolyLine(width, ChevronBuffer);

                DrawDiamond(from, Vector2.right, Vector2.up, 0.09f, width * 0.85f, planeZ);
                DrawDiamond(to, Vector2.right, Vector2.up, 0.09f, width * 0.85f, planeZ);

                Vector2 dir = (to - apex).normalized;
                if (dir.sqrMagnitude > MinBridgeLength)
                {
                    Vector2 perp = new Vector2(-dir.y, dir.x);
                    Vector2 tip = Vector2.Lerp(apex, to, BridgeArrowAnchorT);
                    DrawArrowChevron(
                        tip,
                        dir,
                        perp,
                        SurfaceDebugPalette.DynamicBridgeArrowLength,
                        SurfaceDebugPalette.DynamicBridgeArrowHalfWidth,
                        width,
                        planeZ);
                }
            }

            if (showLabels && camera != null)
            {
                Vector2 labelPos = apex + (antiGravity * 0.18f);
                if (SurfaceSpanGizmoRenderer.ShouldDrawPointLabel(camera, labelPos, planeZ, maxLabelDistance))
                {
                    string label = bridge.IsBlocked
                        ? LabelBridgeBlocked
                        : (bridge.Kind == TraversalKind.Step ? LabelBridgeStep : LabelBridgeWalk);
                    Handles.Label(
                        ToWorld3D(labelPos, planeZ),
                        label,
                        SurfaceSpanGizmoRenderer.GetSharedLabelStyle());
                }
            }
        }

        private static void DrawDiagonalHatch(
            Vector2 center,
            Vector2 axisX,
            Vector2 axisY,
            Vector2 halfExtents,
            float width,
            float planeZ)
        {
            float hx = halfExtents.x;
            float hy = halfExtents.y;
            if (hx <= 1e-4f || hy <= 1e-4f)
            {
                return;
            }

            float step = SurfaceDebugPalette.ObstacleHatchStepWorld;
            float span = hx + hy;
            int lineCount = Mathf.Clamp(Mathf.FloorToInt((span * 2f) / step), 1, MaxHatchLinesPerSide * 2);
            float actualStep = (span * 2f) / (lineCount + 1);

            for (int i = 1; i <= lineCount; i++)
            {
                // Line x - y = c clipped to [-hx, hx] x [-hy, hy].
                float c = -span + (i * actualStep);
                float minX = Mathf.Max(-hx, c - hy);
                float maxX = Mathf.Min(hx, c + hy);
                if (maxX <= minX + 1e-3f)
                {
                    continue;
                }

                float y0 = minX - c;
                float y1 = maxX - c;
                Vector2 p0 = center + (axisX * minX) + (axisY * y0);
                Vector2 p1 = center + (axisX * maxX) + (axisY * y1);
                DrawLineSegment(ToWorld3D(p0, planeZ), ToWorld3D(p1, planeZ), width);
            }
        }

        private static void FillObbLoopBuffer(
            Vector2 center,
            Vector2 axisX,
            Vector2 axisY,
            Vector2 halfExtents,
            float planeZ)
        {
            Vector2 ex = axisX * halfExtents.x;
            Vector2 ey = axisY * halfExtents.y;
            ObbLoopBuffer[0] = ToWorld3D(center - ex - ey, planeZ);
            ObbLoopBuffer[1] = ToWorld3D(center + ex - ey, planeZ);
            ObbLoopBuffer[2] = ToWorld3D(center + ex + ey, planeZ);
            ObbLoopBuffer[3] = ToWorld3D(center - ex + ey, planeZ);
            ObbLoopBuffer[4] = ObbLoopBuffer[0];
        }

        private static void DrawDottedLoop(Vector3[] loop5)
        {
            float size = SurfaceDebugPalette.HoleDottedScreenSpaceSize;
            Handles.DrawDottedLine(loop5[0], loop5[1], size);
            Handles.DrawDottedLine(loop5[1], loop5[2], size);
            Handles.DrawDottedLine(loop5[2], loop5[3], size);
            Handles.DrawDottedLine(loop5[3], loop5[4], size);
        }

        private static void DrawCornerBracket(
            float x,
            float y,
            float dx,
            float dy,
            float width,
            float planeZ)
        {
            CornerBuffer[0] = new Vector3(x + dx, y, planeZ);
            CornerBuffer[1] = new Vector3(x, y, planeZ);
            CornerBuffer[2] = new Vector3(x, y + dy, planeZ);
            Handles.DrawAAPolyLine(width, CornerBuffer);
        }

        private static void DrawArrowChevron(
            Vector2 tip,
            Vector2 direction,
            Vector2 perpendicular,
            float length,
            float halfWidth,
            float width,
            float planeZ)
        {
            Vector2 wingBase = tip - (direction * length);
            ChevronBuffer[0] = ToWorld3D(wingBase + (perpendicular * halfWidth), planeZ);
            ChevronBuffer[1] = ToWorld3D(tip, planeZ);
            ChevronBuffer[2] = ToWorld3D(wingBase - (perpendicular * halfWidth), planeZ);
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

        private static void DrawCross(
            Vector2 center,
            Vector2 axisA,
            Vector2 axisB,
            float halfSize,
            float width,
            float planeZ)
        {
            Vector2 d1 = (axisA + axisB) * halfSize;
            Vector2 d2 = (axisA - axisB) * halfSize;
            DrawLineSegment(ToWorld3D(center - d1, planeZ), ToWorld3D(center + d1, planeZ), width);
            DrawLineSegment(ToWorld3D(center - d2, planeZ), ToWorld3D(center + d2, planeZ), width);
        }

        private static void DrawLineSegment(Vector3 start, Vector3 end, float width)
        {
            SegmentBuffer[0] = start;
            SegmentBuffer[1] = end;
            Handles.DrawAAPolyLine(width, SegmentBuffer);
        }

        private static Vector3 ToWorld3D(Vector2 point, float planeZ)
        {
            return new Vector3(point.x, point.y, planeZ);
        }
    }
}
