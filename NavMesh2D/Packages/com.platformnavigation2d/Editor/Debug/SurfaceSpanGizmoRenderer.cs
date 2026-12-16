// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Renders DirectedSurfaceSpan contours, shape-coded outward normals, and diagnostics in Scene View.

using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Unity.Components;

namespace PlatformNavigation2D.Editor.Debug
{
    /// <summary>
    /// Scene View renderer for extracted <see cref="DirectedSurfaceSpan"/> contours,
    /// shape-coded outward normals (see ADR-003), traversal direction chevrons, distance-culled
    /// span labels, and <see cref="GeometryDiagnostic"/> markers.
    /// </summary>
    public static class SurfaceSpanGizmoRenderer
    {
        private const int CachedIdLabelCapacity = 512;
        private const float HandleNormalWidthSelected = 2.0f;
        private const float HandleNormalWidthUnselected = 1.4f;
        private const float DiagnosticLineWidth = 2.4f;
        private const int LabelFontSize = 10;
        private const int LabelPaddingHorizontal = 4;
        private const int LabelPaddingVertical = 1;

        private static readonly Vector3[] SegmentBuffer = new Vector3[2];
        private static readonly Vector3[] ChevronBuffer = new Vector3[3];
        private static readonly Vector3[] DiamondBuffer = new Vector3[5];
        private static readonly Vector3[] TriangleBuffer = new Vector3[4];
        private static readonly string[] SolidIdLabels = new string[CachedIdLabelCapacity];
        private static readonly string[] HoleIdLabels = new string[CachedIdLabelCapacity];

        private static GUIStyle _labelStyle;
        private static Texture2D _labelBackgroundTexture;

        /// <summary>
        /// Draws all enabled diagnostic overlays for a single <see cref="NavigationSurface2D"/>
        /// in the active <see cref="SceneView"/>.
        /// </summary>
        /// <param name="surface">Source surface component supplying gravity and plane depth.</param>
        /// <param name="spans">Extracted <see cref="DirectedSurfaceSpan"/> records to visualize.</param>
        /// <param name="diagnostics">Optional diagnostic records emitted during geometry extraction.</param>
        /// <param name="sceneView">Target <see cref="SceneView"/> used for camera distance culling.</param>
        /// <param name="isSelected">
        /// <c>true</c> when the surface (or one of its descendants) is currently selected in the editor.
        /// </param>
        public static void DrawSurface(
            NavigationSurface2D surface,
            IReadOnlyList<DirectedSurfaceSpan> spans,
            IReadOnlyList<GeometryDiagnostic> diagnostics,
            SceneView sceneView,
            bool isSelected)
        {
            if (surface == null || sceneView == null)
            {
                return;
            }

            Camera camera = sceneView.camera;
            float planeZ = surface.transform.position.z;
            Vector2 gravityDirection = surface.EffectiveGravityDirection;
            IslandTransform2D islandTransform = surface.GetCurrentIslandTransform();
            Color previousColor = Handles.color;

            if (spans != null && spans.Count > 0)
            {
                DrawSpans(spans, islandTransform, gravityDirection, planeZ, camera, isSelected);
            }

            if (SurfaceDebugSettings.ShowDiagnostics && diagnostics != null && diagnostics.Count > 0)
            {
                DrawDiagnostics(diagnostics, islandTransform, planeZ, camera, isSelected);
            }

            Handles.color = previousColor;
        }

        /// <summary>
        /// Evaluates whether a <c>Handles.Label</c> for a span should be drawn based on camera
        /// distance culling, viewport visibility, and projected screen-space span length.
        /// </summary>
        /// <param name="camera">Active Scene View camera.</param>
        /// <param name="spanStart">Span start point in world XY coordinates.</param>
        /// <param name="spanEnd">Span end point in world XY coordinates.</param>
        /// <param name="labelPosition">Target world XY position of the text label.</param>
        /// <param name="planeZ">World Z coordinate of the 2D navigation plane.</param>
        /// <param name="maxDistance">Maximum effective camera distance in world units.</param>
        /// <returns><c>true</c> if the label passes all culling checks and should be rendered.</returns>
        public static bool ShouldDrawLabel(
            Camera camera,
            Vector2 spanStart,
            Vector2 spanEnd,
            Vector2 labelPosition,
            float planeZ,
            float maxDistance)
        {
            if (camera == null || maxDistance <= 0f)
            {
                return false;
            }

            float effectiveDistance = ComputeEffectiveViewDistance(camera, labelPosition, planeZ);
            if (effectiveDistance > maxDistance)
            {
                return false;
            }

            Vector3 labelWorld = ToWorld3D(labelPosition, planeZ);
            if (!IsInsideViewport(camera, labelWorld))
            {
                return false;
            }

            Vector3 startScreen = camera.WorldToScreenPoint(ToWorld3D(spanStart, planeZ));
            Vector3 endScreen = camera.WorldToScreenPoint(ToWorld3D(spanEnd, planeZ));
            float screenSpanLength = Vector2.Distance(
                new Vector2(startScreen.x, startScreen.y),
                new Vector2(endScreen.x, endScreen.y));

            return screenSpanLength >= SurfaceDebugPalette.MinLabelScreenSpanPixels;
        }

        /// <summary>
        /// Evaluates whether a point-anchored <c>Handles.Label</c> (such as a graph node or diagnostic tag)
        /// passes camera distance culling and viewport visibility checks.
        /// </summary>
        /// <param name="camera">Active Scene View camera.</param>
        /// <param name="worldPoint">Label anchor point in world XY coordinates.</param>
        /// <param name="planeZ">World Z coordinate of the 2D navigation plane.</param>
        /// <param name="maxDistance">Maximum effective camera distance in world units.</param>
        /// <returns><c>true</c> if the label should be rendered.</returns>
        public static bool ShouldDrawPointLabel(
            Camera camera,
            Vector2 worldPoint,
            float planeZ,
            float maxDistance)
        {
            if (camera == null || maxDistance <= 0f)
            {
                return false;
            }

            if (ComputeEffectiveViewDistance(camera, worldPoint, planeZ) > maxDistance)
            {
                return false;
            }

            return IsInsideViewport(camera, ToWorld3D(worldPoint, planeZ));
        }

        /// <summary>
        /// Computes a 2D- and 3D-compatible effective camera distance in world units for culling.
        /// </summary>
        /// <param name="camera">Active Scene View camera.</param>
        /// <param name="worldPoint">World XY point to measure distance to.</param>
        /// <param name="planeZ">World Z coordinate of the 2D navigation plane.</param>
        /// <returns>
        /// Effective distance in world units. For orthographic 2D cameras, accounts for both zoom
        /// level (<c>orthographicSize * 2</c>) and lateral offset from the camera center.
        /// </returns>
        public static float ComputeEffectiveViewDistance(Camera camera, Vector2 worldPoint, float planeZ)
        {
            if (camera == null)
            {
                return float.PositiveInfinity;
            }

            Vector3 cameraPosition = camera.transform.position;
            if (camera.orthographic)
            {
                // In Unity 2D Scene View the orthographic camera sits at a fixed Z offset while
                // zoom changes orthographicSize; combining view height with XY offset keeps culling
                // responsive when zooming out or panning away from dense geometry.
                float zoomDistance = camera.orthographicSize * 2f;
                float planarDistance = Vector2.Distance(
                    new Vector2(cameraPosition.x, cameraPosition.y),
                    worldPoint);
                return Mathf.Max(zoomDistance, planarDistance);
            }

            return Vector3.Distance(cameraPosition, ToWorld3D(worldPoint, planeZ));
        }

        private static void DrawSpans(
            IReadOnlyList<DirectedSurfaceSpan> spans,
            in IslandTransform2D islandTransform,
            Vector2 gravityDirection,
            float planeZ,
            Camera camera,
            bool isSelected)
        {
            bool showContours = SurfaceDebugSettings.ShowContours;
            bool showDirection = SurfaceDebugSettings.ShowTraversalDirection;
            bool showNormals = SurfaceDebugSettings.ShowOutwardNormals;
            bool showIds = SurfaceDebugSettings.ShowSpanIds;
            bool showAngles = SurfaceDebugSettings.ShowSurfaceAngles;
            float normalLength = SurfaceDebugSettings.NormalLength;
            float maxLabelDistance = SurfaceDebugSettings.MaxLabelDistance;
            float maxFloorAngle = SurfaceDebugSettings.MaxFloorAngleDegrees;
            float minCeilingAngle = SurfaceDebugSettings.MinCeilingAngleDegrees;

            for (int i = 0; i < spans.Count; i++)
            {
                DirectedSurfaceSpan span = spans[i];
                if (!span.IsValid)
                {
                    continue;
                }

                Vector2 worldStart = islandTransform.LocalToWorldPoint(span.Start);
                Vector2 worldEnd = islandTransform.LocalToWorldPoint(span.End);
                Vector2 worldNormal = islandTransform.LocalToWorldDirection(span.OutwardNormal);
                Vector2 worldTangent = islandTransform.LocalToWorldDirection(span.Tangent);

                float angleDegrees = SurfaceOrientationMath.ComputeSurfaceAngleDegrees(worldNormal, gravityDirection);
                SurfaceBand band = SurfaceOrientationMath.ClassifySurfaceBand(
                    angleDegrees,
                    maxFloorAngle,
                    minCeilingAngle);

                bool isHole = (span.Flags & SurfaceSpanFlags.IsHoleBoundary) != 0;
                bool isOneWay = (span.Flags & SurfaceSpanFlags.IsOneWayPlatform) != 0;
                Color bandColor = SurfaceDebugPalette.GetBandColor(band, isSelected);

                if (showContours)
                {
                    DrawSpanSegment(worldStart, worldEnd, worldNormal, bandColor, isHole, isOneWay, isSelected, planeZ);
                }

                if (showDirection)
                {
                    DrawTraversalChevron(worldStart, worldEnd, worldTangent, worldNormal, span.Length, isSelected, planeZ);
                }

                if (showNormals)
                {
                    Vector2 worldMid = (worldStart + worldEnd) * 0.5f;
                    DrawOutwardNormal(worldMid, worldNormal, worldTangent, band, bandColor, isHole, normalLength, isSelected, planeZ);
                }

                if (showIds)
                {
                    Vector2 worldMid = (worldStart + worldEnd) * 0.5f;
                    Vector2 labelPos = worldMid + (worldNormal * (normalLength * SurfaceDebugPalette.LabelNormalOffsetRatio));
                    if (ShouldDrawLabel(camera, worldStart, worldEnd, labelPos, planeZ, maxLabelDistance))
                    {
                        DrawSpanLabel(span.Id, angleDegrees, isHole, showAngles, labelPos, planeZ);
                    }
                }
            }
        }

        private static void DrawSpanSegment(
            Vector2 worldStart,
            Vector2 worldEnd,
            Vector2 worldNormal,
            Color bandColor,
            bool isHole,
            bool isOneWay,
            bool isSelected,
            float planeZ)
        {
            float lineWidth = isSelected
                ? SurfaceDebugPalette.SelectedContourWidth
                : SurfaceDebugPalette.UnselectedContourWidth;

            Vector3 start = ToWorld3D(worldStart, planeZ);
            Vector3 end = ToWorld3D(worldEnd, planeZ);

            if (isHole)
            {
                // Distinct dotted pattern + inner accent line distinguishes CW holes from CCW solids
                // without relying solely on color (see ADR-001 and Plan Section 12).
                Handles.color = bandColor;
                Handles.DrawDottedLine(start, end, SurfaceDebugPalette.HoleDottedScreenSpaceSize);

                Vector2 offset = worldNormal * SurfaceDebugPalette.HoleParallelOffsetWorld;
                Handles.color = SurfaceDebugPalette.ApplySelectionAlpha(
                    SurfaceDebugPalette.HoleAccentColor,
                    isSelected);
                DrawLineSegment(
                    ToWorld3D(worldStart + offset, planeZ),
                    ToWorld3D(worldEnd + offset, planeZ),
                    Mathf.Max(1.0f, lineWidth * 0.5f));
                return;
            }

            Handles.color = bandColor;
            DrawLineSegment(start, end, lineWidth);

            if (isOneWay)
            {
                Vector2 offset = worldNormal * (SurfaceDebugPalette.HoleParallelOffsetWorld * 1.5f);
                Handles.color = SurfaceDebugPalette.ApplySelectionAlpha(
                    SurfaceDebugPalette.OneWayAccentColor,
                    isSelected);
                Handles.DrawDottedLine(
                    ToWorld3D(worldStart + offset, planeZ),
                    ToWorld3D(worldEnd + offset, planeZ),
                    SurfaceDebugPalette.HoleDottedScreenSpaceSize);
            }
        }

        private static void DrawTraversalChevron(
            Vector2 worldStart,
            Vector2 worldEnd,
            Vector2 worldTangent,
            Vector2 worldNormal,
            float spanLength,
            bool isSelected,
            float planeZ)
        {
            if (spanLength < SurfaceDebugPalette.MinTraversalSpanLength)
            {
                return;
            }

            float chevronLength = Mathf.Min(
                spanLength * SurfaceDebugPalette.TraversalChevronLengthRatio,
                SurfaceDebugPalette.TraversalChevronMaxLength);
            float halfWidth = chevronLength * SurfaceDebugPalette.TraversalChevronHalfWidthRatio;

            Vector2 anchor = Vector2.Lerp(worldStart, worldEnd, SurfaceDebugPalette.TraversalAnchorT);
            Vector2 tip = anchor + (worldTangent * (chevronLength * 0.5f));
            Vector2 tailBase = tip - (worldTangent * chevronLength);

            ChevronBuffer[0] = ToWorld3D(tailBase + (worldNormal * halfWidth), planeZ);
            ChevronBuffer[1] = ToWorld3D(tip, planeZ);
            ChevronBuffer[2] = ToWorld3D(tailBase - (worldNormal * halfWidth), planeZ);

            Handles.color = SurfaceDebugPalette.ApplySelectionAlpha(
                SurfaceDebugPalette.TraversalChevronColor,
                isSelected);
            Handles.DrawAAPolyLine(
                isSelected ? HandleNormalWidthSelected : HandleNormalWidthUnselected,
                ChevronBuffer);
        }

        private static void DrawOutwardNormal(
            Vector2 origin,
            Vector2 normal,
            Vector2 tangent,
            SurfaceBand band,
            Color bandColor,
            bool isHole,
            float normalLength,
            bool isSelected,
            float planeZ)
        {
            float lineWidth = isSelected ? HandleNormalWidthSelected : HandleNormalWidthUnselected;
            Vector2 tip = origin + (normal * normalLength);

            Handles.color = bandColor;
            DrawLineSegment(ToWorld3D(origin, planeZ), ToWorld3D(tip, planeZ), lineWidth);

            // Shape-code surface bands so Floor, Wall, and Ceiling remain unambiguous in grayscale
            // or colorblind viewing (ADR-003, Plan Section 12):
            // Floor = single arrowhead, Wall = arrowhead + mid crossbar tick, Ceiling = double chevron + base bar.
            float headLength = normalLength * SurfaceDebugPalette.NormalHeadLengthRatio;
            float headHalfWidth = normalLength * SurfaceDebugPalette.NormalHeadHalfWidthRatio;
            DrawChevron(tip, normal, tangent, headLength, headHalfWidth, lineWidth, planeZ);

            if (band == SurfaceBand.Wall)
            {
                Vector2 tickCenter = origin + (normal * (normalLength * SurfaceDebugPalette.WallTickPositionRatio));
                float tickHalfWidth = normalLength * SurfaceDebugPalette.WallTickHalfWidthRatio;
                DrawLineSegment(
                    ToWorld3D(tickCenter - (tangent * tickHalfWidth), planeZ),
                    ToWorld3D(tickCenter + (tangent * tickHalfWidth), planeZ),
                    lineWidth);
            }
            else if (band == SurfaceBand.Ceiling)
            {
                Vector2 secondTip = origin + (normal * (normalLength * SurfaceDebugPalette.CeilingSecondaryChevronRatio));
                DrawChevron(secondTip, normal, tangent, headLength * 0.85f, headHalfWidth * 0.9f, lineWidth, planeZ);

                float barHalfWidth = normalLength * SurfaceDebugPalette.CeilingBaseBarHalfWidthRatio;
                DrawLineSegment(
                    ToWorld3D(origin - (tangent * barHalfWidth), planeZ),
                    ToWorld3D(origin + (tangent * barHalfWidth), planeZ),
                    lineWidth);
            }

            if (isHole)
            {
                float diamondRadius = normalLength * SurfaceDebugPalette.HoleDiamondRadiusRatio;
                Handles.color = SurfaceDebugPalette.ApplySelectionAlpha(
                    SurfaceDebugPalette.HoleAccentColor,
                    isSelected);
                DrawDiamond(origin, tangent, normal, diamondRadius, lineWidth, planeZ);
            }
        }

        private static void DrawSpanLabel(
            int spanId,
            float angleDegrees,
            bool isHole,
            bool showAngles,
            Vector2 labelPosition,
            float planeZ)
        {
            string labelText = GetSpanLabelText(spanId, angleDegrees, isHole, showAngles);
            Handles.Label(ToWorld3D(labelPosition, planeZ), labelText, GetLabelStyle());
        }

        private static void DrawDiagnostics(
            IReadOnlyList<GeometryDiagnostic> diagnostics,
            in IslandTransform2D islandTransform,
            float planeZ,
            Camera camera,
            bool isSelected)
        {
            float maxLabelDistance = SurfaceDebugSettings.MaxLabelDistance;
            float radius = SurfaceDebugPalette.DiagnosticMarkerWorldRadius;

            for (int i = 0; i < diagnostics.Count; i++)
            {
                GeometryDiagnostic diagnostic = diagnostics[i];
                Vector2 worldPos = islandTransform.LocalToWorldPoint(diagnostic.Position);
                Color color = SurfaceDebugPalette.GetDiagnosticColor(diagnostic.Severity, isSelected);
                Handles.color = color;

                DrawDiagnosticMarker(worldPos, diagnostic.Severity, radius, planeZ);

                Vector2 labelPos = worldPos + new Vector2(0f, SurfaceDebugPalette.DiagnosticLabelOffsetY);
                if (ComputeEffectiveViewDistance(camera, labelPos, planeZ) <= maxLabelDistance
                    && IsInsideViewport(camera, ToWorld3D(labelPos, planeZ)))
                {
                    Handles.Label(ToWorld3D(labelPos, planeZ), diagnostic.Code.ToString(), GetLabelStyle());
                }
            }
        }

        private static void DrawDiagnosticMarker(
            Vector2 position,
            GeometryDiagnosticSeverity severity,
            float radius,
            float planeZ)
        {
            if (severity == GeometryDiagnosticSeverity.Error)
            {
                DrawLineSegment(
                    ToWorld3D(position + new Vector2(-radius, -radius), planeZ),
                    ToWorld3D(position + new Vector2(radius, radius), planeZ),
                    DiagnosticLineWidth);
                DrawLineSegment(
                    ToWorld3D(position + new Vector2(-radius, radius), planeZ),
                    ToWorld3D(position + new Vector2(radius, -radius), planeZ),
                    DiagnosticLineWidth);
                return;
            }

            if (severity == GeometryDiagnosticSeverity.Warning)
            {
                TriangleBuffer[0] = ToWorld3D(position + new Vector2(0f, radius), planeZ);
                TriangleBuffer[1] = ToWorld3D(position + new Vector2(radius, -radius * 0.75f), planeZ);
                TriangleBuffer[2] = ToWorld3D(position + new Vector2(-radius, -radius * 0.75f), planeZ);
                TriangleBuffer[3] = TriangleBuffer[0];
                Handles.DrawAAPolyLine(DiagnosticLineWidth, TriangleBuffer);
                return;
            }

            DrawDiamond(position, Vector2.right, Vector2.up, radius, DiagnosticLineWidth, planeZ);
        }

        private static void DrawChevron(
            Vector2 tip,
            Vector2 direction,
            Vector2 perpendicular,
            float length,
            float halfWidth,
            float lineWidth,
            float planeZ)
        {
            Vector2 wingBase = tip - (direction * length);
            ChevronBuffer[0] = ToWorld3D(wingBase + (perpendicular * halfWidth), planeZ);
            ChevronBuffer[1] = ToWorld3D(tip, planeZ);
            ChevronBuffer[2] = ToWorld3D(wingBase - (perpendicular * halfWidth), planeZ);
            Handles.DrawAAPolyLine(lineWidth, ChevronBuffer);
        }

        private static void DrawDiamond(
            Vector2 center,
            Vector2 axisA,
            Vector2 axisB,
            float radius,
            float lineWidth,
            float planeZ)
        {
            DiamondBuffer[0] = ToWorld3D(center + (axisB * radius), planeZ);
            DiamondBuffer[1] = ToWorld3D(center + (axisA * radius), planeZ);
            DiamondBuffer[2] = ToWorld3D(center - (axisB * radius), planeZ);
            DiamondBuffer[3] = ToWorld3D(center - (axisA * radius), planeZ);
            DiamondBuffer[4] = DiamondBuffer[0];
            Handles.DrawAAPolyLine(lineWidth, DiamondBuffer);
        }

        private static void DrawLineSegment(Vector3 start, Vector3 end, float width)
        {
            SegmentBuffer[0] = start;
            SegmentBuffer[1] = end;
            Handles.DrawAAPolyLine(width, SegmentBuffer);
        }

        private static string GetSpanLabelText(int spanId, float angleDegrees, bool isHole, bool showAngles)
        {
            if (showAngles)
            {
                int roundedAngle = Mathf.RoundToInt(angleDegrees);
                return isHole
                    ? "#" + spanId + " [H] " + roundedAngle + "\u00B0"
                    : "#" + spanId + " " + roundedAngle + "\u00B0";
            }

            if (spanId >= 0 && spanId < CachedIdLabelCapacity)
            {
                string[] cache = isHole ? HoleIdLabels : SolidIdLabels;
                string cached = cache[spanId];
                if (cached == null)
                {
                    cached = isHole ? "#" + spanId + " [H]" : "#" + spanId;
                    cache[spanId] = cached;
                }

                return cached;
            }

            return isHole ? "#" + spanId + " [H]" : "#" + spanId;
        }

        private static bool IsInsideViewport(Camera camera, Vector3 worldPoint)
        {
            Vector3 viewportPoint = camera.WorldToViewportPoint(worldPoint);
            float margin = SurfaceDebugPalette.ViewportCullingMargin;
            return viewportPoint.z >= 0f
                && viewportPoint.x >= -margin
                && viewportPoint.x <= 1f + margin
                && viewportPoint.y >= -margin
                && viewportPoint.y <= 1f + margin;
        }

        internal static GUIStyle GetSharedLabelStyle()
        {
            return GetLabelStyle();
        }

        private static GUIStyle GetLabelStyle()
        {
            if (_labelStyle == null || _labelBackgroundTexture == null)
            {
                _labelBackgroundTexture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                _labelBackgroundTexture.hideFlags = HideFlags.HideAndDontSave;
                _labelBackgroundTexture.SetPixel(0, 0, SurfaceDebugPalette.LabelBackgroundColor);
                _labelBackgroundTexture.Apply();

                _labelStyle = new GUIStyle(EditorStyles.miniLabel);
                _labelStyle.fontSize = LabelFontSize;
                _labelStyle.fontStyle = FontStyle.Bold;
                _labelStyle.alignment = TextAnchor.MiddleCenter;
                _labelStyle.padding = new RectOffset(
                    LabelPaddingHorizontal,
                    LabelPaddingHorizontal,
                    LabelPaddingVertical,
                    LabelPaddingVertical);
                _labelStyle.normal.textColor = SurfaceDebugPalette.LabelTextColor;
                _labelStyle.normal.background = _labelBackgroundTexture;
            }

            return _labelStyle;
        }

        private static Vector3 ToWorld3D(Vector2 point, float planeZ)
        {
            return new Vector3(point.x, point.y, planeZ);
        }
    }
}
