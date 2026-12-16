// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Renders NavigationLink2D and baked OffMeshLink2D trajectories with shape coding and zero-GC on Repaint.

using System;
using UnityEngine;
using UnityEditor;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Unity.Components;

namespace PlatformNavigation2D.Editor.Debug
{
    /// <summary>
    /// Scene View renderer for <see cref="NavigationLink2D"/> components and baked <see cref="OffMeshLink2D"/>
    /// records using shape-coded curves (parabolic jump arcs, stepped drops, dashed teleports, ladder rungs,
    /// directional chevrons, and disabled crosses) with zero GC allocations during <c>Repaint</c>
    /// (see ADR-006 and Plan Section 12).
    /// </summary>
    public static class SurfaceLinkGizmoRenderer
    {
        private const int CachedLinkLabelCapacity = 256;
        private const float MinLinkDistance = 1e-4f;
        private const float OneWayChevronT = 0.54f;
        private const float BidirectionalForwardT = 0.64f;
        private const float BidirectionalReverseT = 0.36f;
        private const float LadderRungSpacingWorld = 0.45f;
        private const float LadderRungHalfWidth = 0.14f;
        private const float SnapMarkerRadius = 0.11f;
        private const float LinkLabelLift = 0.24f;

        private static readonly Vector3[] SegmentBuffer = new Vector3[2];
        private static readonly Vector3[] ChevronBuffer = new Vector3[3];
        private static readonly Vector3[] DropBuffer = new Vector3[3];
        private static readonly Vector3[] DiamondBuffer = new Vector3[5];
        private static readonly Vector3[] JumpArcBuffer = new Vector3[SurfaceDebugPalette.LinkJumpArcSegments + 1];
        private static readonly string[] LinkIdLabels = new string[CachedLinkLabelCapacity];

        /// <summary>
        /// Draws all baked <see cref="OffMeshLink2D"/> entries stored inside <paramref name="graph"/>.
        /// </summary>
        /// <param name="surface">Owning surface providing Z plane depth.</param>
        /// <param name="graph">Source <see cref="SurfaceGraph"/> containing baked off-mesh links.</param>
        /// <param name="sceneView">Target <see cref="SceneView"/> for distance culling.</param>
        /// <param name="isSelected"><c>true</c> if the owning surface is selected.</param>
        public static void DrawBakedLinks(
            NavigationSurface2D surface,
            SurfaceGraph graph,
            SceneView sceneView,
            bool isSelected)
        {
            if (surface == null || graph == null || sceneView == null || graph.LinkCount == 0)
            {
                return;
            }

            Camera camera = sceneView.camera;
            float planeZ = surface.transform.position.z;
            IslandTransform2D islandTransform = surface.GetCurrentIslandTransform();
            Vector2 antiGravity = ResolveAntiGravity(graph.GravityDirection);
            bool showLabels = SurfaceDebugSettings.ShowSpanIds;
            float maxLabelDistance = SurfaceDebugSettings.MaxLabelDistance;
            Color previousColor = Handles.color;

            ReadOnlySpan<OffMeshLink2D> links = graph.Links;
            for (int i = 0; i < links.Length; i++)
            {
                OffMeshLink2D link = links[i];
                bool isEnabled = graph.IsLinkEnabled(link.Id);
                Vector2 start = islandTransform.LocalToWorldPoint(link.StartSurface.Position);
                Vector2 end = islandTransform.LocalToWorldPoint(link.EndSurface.Position);

                Vector2 labelAnchor = DrawLinkTrajectory(
                    start,
                    end,
                    link.Kind,
                    link.IsBidirectional,
                    isEnabled,
                    antiGravity,
                    planeZ,
                    isSelected);

                if (showLabels
                    && SurfaceSpanGizmoRenderer.ShouldDrawPointLabel(camera, labelAnchor, planeZ, maxLabelDistance))
                {
                    Handles.Label(
                        ToWorld3D(labelAnchor + (antiGravity * LinkLabelLift), planeZ),
                        GetLinkLabelText(link.Id, link.Kind),
                        SurfaceSpanGizmoRenderer.GetSharedLabelStyle());
                }
            }

            Handles.color = previousColor;
        }

        /// <summary>
        /// Draws a scene <see cref="NavigationLink2D"/> component including its anchors and optional snap preview.
        /// </summary>
        /// <param name="link">Scene link component to draw.</param>
        /// <param name="gravityDirection">World-space gravity direction used for arc orientation.</param>
        /// <param name="sceneView">Target <see cref="SceneView"/> for distance culling.</param>
        /// <param name="isSelected"><c>true</c> if the link (or its child anchor) is selected.</param>
        /// <param name="drawSnapPreview">When <c>true</c>, draws nearest surface projection lines for both anchors.</param>
        public static void DrawSceneLink(
            NavigationLink2D link,
            Vector2 gravityDirection,
            SceneView sceneView,
            bool isSelected,
            bool drawSnapPreview)
        {
            if (link == null || sceneView == null)
            {
                return;
            }

            Camera camera = sceneView.camera;
            float planeZ = link.transform.position.z;
            Vector2 antiGravity = ResolveAntiGravity(gravityDirection);
            Vector2 start = link.WorldStart;
            Vector2 end = link.WorldEnd;
            bool isEnabled = link.LinkEnabled && link.isActiveAndEnabled;
            Color previousColor = Handles.color;

            Vector2 labelAnchor = DrawLinkTrajectory(
                start,
                end,
                link.TraversalKind,
                link.IsBidirectional,
                isEnabled,
                antiGravity,
                planeZ,
                isSelected);

            if (drawSnapPreview && SurfaceDebugSettings.ShowLinkSnapPreview)
            {
                DrawAnchorSnapPreview(start, link.MaxAnchorSnapDistance, planeZ, isSelected);
                DrawAnchorSnapPreview(end, link.MaxAnchorSnapDistance, planeZ, isSelected);
            }

            if (SurfaceDebugSettings.ShowSpanIds
                && SurfaceSpanGizmoRenderer.ShouldDrawPointLabel(camera, labelAnchor, planeZ, SurfaceDebugSettings.MaxLabelDistance))
            {
                string tag = GetTraversalKindShortLabel(link.TraversalKind);
                Handles.Label(
                    ToWorld3D(labelAnchor + (antiGravity * LinkLabelLift), planeZ),
                    tag,
                    SurfaceSpanGizmoRenderer.GetSharedLabelStyle());
            }

            Handles.color = previousColor;
        }

        /// <summary>
        /// Draws a shape-coded link trajectory between <paramref name="start"/> and <paramref name="end"/>
        /// and returns the representative world XY midpoint/apex for label placement.
        /// </summary>
        /// <param name="start">Start anchor in world XY space.</param>
        /// <param name="end">End anchor in world XY space.</param>
        /// <param name="kind">Semantic traversal kind selecting geometric silhouette.</param>
        /// <param name="isBidirectional"><c>true</c> for two-way chevrons; <c>false</c> for one-way.</param>
        /// <param name="isEnabled">Whether the link is currently enabled.</param>
        /// <param name="antiGravity">Unit world-space anti-gravity vector.</param>
        /// <param name="planeZ">World Z depth of the 2D navigation plane.</param>
        /// <param name="isSelected">Whether full selection contrast is applied.</param>
        /// <returns>Representative anchor point on the curve for optional labels.</returns>
        public static Vector2 DrawLinkTrajectory(
            Vector2 start,
            Vector2 end,
            TraversalKind kind,
            bool isBidirectional,
            bool isEnabled,
            Vector2 antiGravity,
            float planeZ,
            bool isSelected)
        {
            float lineWidth = isSelected
                ? SurfaceDebugPalette.LinkLineWidthSelected
                : SurfaceDebugPalette.LinkLineWidthUnselected;
            Color color = SurfaceDebugPalette.GetLinkColor(kind, isEnabled, isSelected);
            Handles.color = color;

            DrawAnchorDiamond(start, SurfaceDebugPalette.LinkAnchorRadius, lineWidth, planeZ);
            DrawAnchorDiamond(end, SurfaceDebugPalette.LinkAnchorRadius, lineWidth, planeZ);

            Vector2 midpoint = (start + end) * 0.5f;
            float distance = Vector2.Distance(start, end);
            if (distance <= MinLinkDistance)
            {
                return midpoint;
            }

            if (!isEnabled)
            {
                Handles.DrawDottedLine(
                    ToWorld3D(start, planeZ),
                    ToWorld3D(end, planeZ),
                    SurfaceDebugPalette.HoleDottedScreenSpaceSize);
                DrawCross(midpoint, Vector2.right, Vector2.up, SurfaceDebugPalette.LinkDisabledCrossSize, lineWidth, planeZ);
                return midpoint;
            }

            switch (kind)
            {
                case TraversalKind.Jump:
                    return DrawJumpArc(start, end, antiGravity, isBidirectional, lineWidth, planeZ);
                case TraversalKind.Drop:
                    return DrawDropStep(start, end, antiGravity, isBidirectional, lineWidth, planeZ);
                case TraversalKind.Teleport:
                    return DrawTeleportDashed(start, end, isBidirectional, lineWidth, planeZ);
                case TraversalKind.Climb:
                case TraversalKind.Ladder:
                    return DrawLadderLink(start, end, isBidirectional, lineWidth, planeZ);
                default:
                    return DrawDirectLink(start, end, isBidirectional, lineWidth, planeZ);
            }
        }

        /// <summary>
        /// Draws a snap preview line from an anchor to the nearest walkable surface within
        /// <paramref name="maxSnapDistance"/> (green dot when resolved, red cross when unresolved).
        /// </summary>
        /// <param name="anchorWorld">Raw link anchor in world XY space.</param>
        /// <param name="maxSnapDistance">Maximum snap distance in world units.</param>
        /// <param name="planeZ">World Z coordinate of the 2D navigation plane.</param>
        /// <param name="isSelected">Whether full selection contrast is applied.</param>
        public static void DrawAnchorSnapPreview(
            Vector2 anchorWorld,
            float maxSnapDistance,
            float planeZ,
            bool isSelected)
        {
            if (NavigationSurfaceSceneDrawer.TryFindNearestSurfacePoint(
                anchorWorld,
                maxSnapDistance,
                out SurfacePoint snapped))
            {
                Handles.color = SurfaceDebugPalette.ApplySelectionAlpha(
                    SurfaceDebugPalette.LinkSnapValidColor,
                    isSelected);
                Handles.DrawDottedLine(
                    ToWorld3D(anchorWorld, planeZ),
                    ToWorld3D(snapped.Position, planeZ),
                    SurfaceDebugPalette.HoleDottedScreenSpaceSize);
                DrawAnchorDiamond(snapped.Position, SnapMarkerRadius, 1.8f, planeZ);
                return;
            }

            Handles.color = SurfaceDebugPalette.ApplySelectionAlpha(
                SurfaceDebugPalette.LinkSnapInvalidColor,
                isSelected);
            DrawCross(anchorWorld, Vector2.right, Vector2.up, SnapMarkerRadius * 1.35f, 2.2f, planeZ);
        }

        private static Vector2 DrawJumpArc(
            Vector2 start,
            Vector2 end,
            Vector2 antiGravity,
            bool isBidirectional,
            float lineWidth,
            float planeZ)
        {
            float distance = Vector2.Distance(start, end);
            float arcLift = Mathf.Clamp(
                distance * SurfaceDebugPalette.LinkJumpArcHeightRatio,
                SurfaceDebugPalette.LinkJumpArcMinHeight,
                SurfaceDebugPalette.LinkJumpArcMaxHeight);

            int segments = SurfaceDebugPalette.LinkJumpArcSegments;
            for (int i = 0; i <= segments; i++)
            {
                float t = (float)i / segments;
                Vector2 point = EvaluateParabolicArc(start, end, antiGravity, arcLift, t);
                JumpArcBuffer[i] = ToWorld3D(point, planeZ);
            }

            Handles.DrawAAPolyLine(lineWidth, JumpArcBuffer);

            if (isBidirectional)
            {
                DrawArcChevron(start, end, antiGravity, arcLift, BidirectionalForwardT, forward: true, lineWidth, planeZ);
                DrawArcChevron(start, end, antiGravity, arcLift, BidirectionalReverseT, forward: false, lineWidth, planeZ);
            }
            else
            {
                DrawArcChevron(start, end, antiGravity, arcLift, OneWayChevronT, forward: true, lineWidth, planeZ);
            }

            return EvaluateParabolicArc(start, end, antiGravity, arcLift, 0.5f);
        }

        private static Vector2 DrawDropStep(
            Vector2 start,
            Vector2 end,
            Vector2 antiGravity,
            bool isBidirectional,
            float lineWidth,
            float planeZ)
        {
            Vector2 delta = end - start;
            float verticalProj = Vector2.Dot(delta, antiGravity);
            Vector2 horizontalDelta = delta - (antiGravity * verticalProj);

            // Corner bends horizontally away from the ledge before dropping straight along gravity.
            Vector2 corner = start + (horizontalDelta * SurfaceDebugPalette.LinkDropHorizontalRatio);
            if (verticalProj > 0f)
            {
                corner = end - (horizontalDelta * (1f - SurfaceDebugPalette.LinkDropHorizontalRatio));
            }

            DropBuffer[0] = ToWorld3D(start, planeZ);
            DropBuffer[1] = ToWorld3D(corner, planeZ);
            DropBuffer[2] = ToWorld3D(end, planeZ);
            Handles.DrawAAPolyLine(lineWidth, DropBuffer);

            DrawSegmentDirectionChevrons(corner, end, isBidirectional, lineWidth, planeZ);
            return corner;
        }

        private static Vector2 DrawTeleportDashed(
            Vector2 start,
            Vector2 end,
            bool isBidirectional,
            float lineWidth,
            float planeZ)
        {
            Handles.DrawDottedLine(
                ToWorld3D(start, planeZ),
                ToWorld3D(end, planeZ),
                SurfaceDebugPalette.HoleDottedScreenSpaceSize);

            // Concentric outer diamonds visually distinguish teleports without relying on color alone.
            float outerRadius = SurfaceDebugPalette.LinkAnchorRadius * 1.65f;
            DrawAnchorDiamond(start, outerRadius, lineWidth * 0.8f, planeZ);
            DrawAnchorDiamond(end, outerRadius, lineWidth * 0.8f, planeZ);

            DrawSegmentDirectionChevrons(start, end, isBidirectional, lineWidth, planeZ);
            return (start + end) * 0.5f;
        }

        private static Vector2 DrawLadderLink(
            Vector2 start,
            Vector2 end,
            bool isBidirectional,
            float lineWidth,
            float planeZ)
        {
            DrawLineSegment(ToWorld3D(start, planeZ), ToWorld3D(end, planeZ), lineWidth);

            Vector2 delta = end - start;
            float length = delta.magnitude;
            if (length > MinLinkDistance)
            {
                Vector2 dir = delta / length;
                Vector2 perp = new Vector2(-dir.y, dir.x);
                int rungs = Mathf.Clamp(Mathf.FloorToInt(length / LadderRungSpacingWorld), 1, 16);

                for (int i = 1; i <= rungs; i++)
                {
                    float t = (float)i / (rungs + 1);
                    Vector2 center = Vector2.Lerp(start, end, t);
                    DrawLineSegment(
                        ToWorld3D(center - (perp * LadderRungHalfWidth), planeZ),
                        ToWorld3D(center + (perp * LadderRungHalfWidth), planeZ),
                        lineWidth * 0.75f);
                }
            }

            DrawSegmentDirectionChevrons(start, end, isBidirectional, lineWidth, planeZ);
            return (start + end) * 0.5f;
        }

        private static Vector2 DrawDirectLink(
            Vector2 start,
            Vector2 end,
            bool isBidirectional,
            float lineWidth,
            float planeZ)
        {
            DrawLineSegment(ToWorld3D(start, planeZ), ToWorld3D(end, planeZ), lineWidth);
            DrawSegmentDirectionChevrons(start, end, isBidirectional, lineWidth, planeZ);
            return (start + end) * 0.5f;
        }

        private static void DrawArcChevron(
            Vector2 start,
            Vector2 end,
            Vector2 antiGravity,
            float arcLift,
            float t,
            bool forward,
            float lineWidth,
            float planeZ)
        {
            const float step = 0.03f;
            float tPrev = Mathf.Clamp01(t - step);
            float tNext = Mathf.Clamp01(t + step);
            Vector2 pPrev = EvaluateParabolicArc(start, end, antiGravity, arcLift, tPrev);
            Vector2 pNext = EvaluateParabolicArc(start, end, antiGravity, arcLift, tNext);
            Vector2 dir = forward ? (pNext - pPrev) : (pPrev - pNext);
            float len = dir.magnitude;
            if (len <= MinLinkDistance)
            {
                return;
            }

            dir /= len;
            Vector2 perp = new Vector2(-dir.y, dir.x);
            Vector2 tip = EvaluateParabolicArc(start, end, antiGravity, arcLift, t);
            DrawChevron(
                tip,
                dir,
                perp,
                SurfaceDebugPalette.LinkArrowLength,
                SurfaceDebugPalette.LinkArrowHalfWidth,
                lineWidth,
                planeZ);
        }

        private static void DrawSegmentDirectionChevrons(
            Vector2 start,
            Vector2 end,
            bool isBidirectional,
            float lineWidth,
            float planeZ)
        {
            Vector2 delta = end - start;
            float len = delta.magnitude;
            if (len <= MinLinkDistance)
            {
                return;
            }

            Vector2 dir = delta / len;
            Vector2 perp = new Vector2(-dir.y, dir.x);
            float arrowLen = Mathf.Min(SurfaceDebugPalette.LinkArrowLength, len * 0.35f);
            float arrowHalfWidth = arrowLen * 0.5f;

            if (isBidirectional)
            {
                DrawChevron(Vector2.Lerp(start, end, BidirectionalForwardT), dir, perp, arrowLen, arrowHalfWidth, lineWidth, planeZ);
                DrawChevron(Vector2.Lerp(start, end, BidirectionalReverseT), -dir, perp, arrowLen, arrowHalfWidth, lineWidth, planeZ);
            }
            else
            {
                DrawChevron(Vector2.Lerp(start, end, OneWayChevronT), dir, perp, arrowLen, arrowHalfWidth, lineWidth, planeZ);
            }
        }

        private static Vector2 EvaluateParabolicArc(
            Vector2 start,
            Vector2 end,
            Vector2 antiGravity,
            float arcLift,
            float t)
        {
            Vector2 linear = Vector2.Lerp(start, end, t);
            float parabola = 4f * t * (1f - t);
            return linear + (antiGravity * (arcLift * parabola));
        }

        private static Vector2 ResolveAntiGravity(Vector2 gravityDirection)
        {
            if (gravityDirection.sqrMagnitude <= SurfaceOrientationMath.MinVectorLengthSquared)
            {
                return Vector2.up;
            }

            return -gravityDirection.normalized;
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
            Vector2 wingBase = tip - (direction * length);
            ChevronBuffer[0] = ToWorld3D(wingBase + (perpendicular * halfWidth), planeZ);
            ChevronBuffer[1] = ToWorld3D(tip, planeZ);
            ChevronBuffer[2] = ToWorld3D(wingBase - (perpendicular * halfWidth), planeZ);
            Handles.DrawAAPolyLine(width, ChevronBuffer);
        }

        private static void DrawAnchorDiamond(Vector2 center, float radius, float width, float planeZ)
        {
            DiamondBuffer[0] = ToWorld3D(center + new Vector2(0f, radius), planeZ);
            DiamondBuffer[1] = ToWorld3D(center + new Vector2(radius, 0f), planeZ);
            DiamondBuffer[2] = ToWorld3D(center + new Vector2(0f, -radius), planeZ);
            DiamondBuffer[3] = ToWorld3D(center + new Vector2(-radius, 0f), planeZ);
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

        private static string GetLinkLabelText(int linkId, TraversalKind kind)
        {
            if (linkId >= 0 && linkId < CachedLinkLabelCapacity)
            {
                string cached = LinkIdLabels[linkId];
                if (cached == null)
                {
                    cached = "L" + linkId + " " + GetTraversalKindShortLabel(kind);
                    LinkIdLabels[linkId] = cached;
                }

                return cached;
            }

            return GetTraversalKindShortLabel(kind);
        }

        private static string GetTraversalKindShortLabel(TraversalKind kind)
        {
            switch (kind)
            {
                case TraversalKind.Jump:
                    return "Jump";
                case TraversalKind.Drop:
                    return "Drop";
                case TraversalKind.Climb:
                    return "Climb";
                case TraversalKind.Ladder:
                    return "Ladder";
                case TraversalKind.RidePlatform:
                    return "Ride";
                case TraversalKind.Teleport:
                    return "Teleport";
                case TraversalKind.Custom:
                    return "Custom";
                default:
                    return "Link";
            }
        }

        private static Vector3 ToWorld3D(Vector2 point, float planeZ)
        {
            return new Vector3(point.x, point.y, planeZ);
        }
    }
}
