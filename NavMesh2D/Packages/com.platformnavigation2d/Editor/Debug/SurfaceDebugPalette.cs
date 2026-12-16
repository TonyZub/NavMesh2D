// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Defines colorblind-conscious colors and geometric constants for surface debug gizmos.

using UnityEngine;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Core.Graph;

namespace PlatformNavigation2D.Editor.Debug
{
    /// <summary>
    /// Centralized palette and geometric sizing constants for Scene View surface diagnostics.
    /// </summary>
    internal static class SurfaceDebugPalette
    {
        public const float SelectedContourWidth = 3.25f;
        public const float UnselectedContourWidth = 1.75f;
        public const float HoleDottedScreenSpaceSize = 4.0f;
        public const float HoleParallelOffsetWorld = 0.03f;
        public const float UnselectedAlphaMultiplier = 0.45f;

        public const float NormalHeadLengthRatio = 0.34f;
        public const float NormalHeadHalfWidthRatio = 0.20f;
        public const float WallTickPositionRatio = 0.55f;
        public const float WallTickHalfWidthRatio = 0.22f;
        public const float CeilingSecondaryChevronRatio = 0.68f;
        public const float CeilingBaseBarHalfWidthRatio = 0.24f;
        public const float HoleDiamondRadiusRatio = 0.16f;

        public const float MinTraversalSpanLength = 0.08f;
        public const float TraversalChevronLengthRatio = 0.22f;
        public const float TraversalChevronMaxLength = 0.22f;
        public const float TraversalChevronHalfWidthRatio = 0.55f;
        public const float TraversalAnchorT = 0.32f;

        public const float LabelNormalOffsetRatio = 1.35f;
        public const float MinLabelScreenSpanPixels = 18.0f;
        public const float ViewportCullingMargin = 0.05f;
        public const float DiagnosticMarkerWorldRadius = 0.22f;
        public const float DiagnosticLabelOffsetY = 0.32f;

        public const float WalkabilitySelectedWidth = 4.0f;
        public const float WalkabilityUnselectedWidth = 2.2f;
        public const float WalkabilityEndTickHalfLength = 0.12f;
        public const float BlockedHatchSpacingWorld = 0.65f;
        public const float BlockedHatchCrossSize = 0.10f;

        public const float ClearanceTightHeightMultiplier = 1.35f;
        public const float ClearanceMaxVisualHeightMultiplier = 2.5f;
        public const float ClearanceCapTickSpacingWorld = 0.90f;
        public const float ClearanceTightDoubleBarOffset = 0.07f;
        public const float ClearanceBlockedOutlineHeightRatio = 0.65f;

        public const float GraphEdgeNormalOffset = 0.09f;
        public const float GraphNodeRadiusSelected = 0.11f;
        public const float GraphNodeRadiusUnselected = 0.08f;
        public const float GraphEdgeWidthSelected = 2.5f;
        public const float GraphEdgeWidthUnselected = 1.5f;
        public const float GraphEdgeArrowLength = 0.18f;
        public const float GraphEdgeArrowHalfWidth = 0.09f;
        public const float GraphStepArcLift = 0.18f;

        public const int LinkJumpArcSegments = 16;
        public const float LinkJumpArcMinHeight = 0.65f;
        public const float LinkJumpArcHeightRatio = 0.28f;
        public const float LinkJumpArcMaxHeight = 2.60f;
        public const float LinkAnchorRadius = 0.14f;
        public const float LinkArrowLength = 0.24f;
        public const float LinkArrowHalfWidth = 0.12f;
        public const float LinkLineWidthSelected = 3.0f;
        public const float LinkLineWidthUnselected = 1.9f;
        public const float LinkDropHorizontalRatio = 0.55f;
        public const float LinkDisabledCrossSize = 0.18f;

        public const float RuntimePathWidthSelected = 3.25f;
        public const float RuntimePathWidthUnselected = 1.85f;
        public const float RuntimeWaypointRadius = 0.09f;
        public const float RuntimeDestinationRadius = 0.20f;
        public const float RuntimeNormalLength = 0.55f;
        public const float RuntimeLabelOffsetY = 0.45f;

        public const float ObstacleLineWidthSelected = 3.0f;
        public const float ObstacleLineWidthUnselected = 2.0f;
        public const float ObstacleHatchStepWorld = 0.45f;
        public const float ObstacleCenterMarkerRadius = 0.16f;
        public const float ObstacleLabelOffsetY = 0.24f;
        public const float DynamicBridgeLineWidth = 2.8f;
        public const float DynamicBridgeArcLift = 0.22f;
        public const float DynamicBridgeArrowLength = 0.20f;
        public const float DynamicBridgeArrowHalfWidth = 0.10f;
        public const float IslandBoundsPadding = 0.12f;
        public const float IslandBoundsCornerLength = 0.25f;

        public static readonly Color FloorColor = new Color(0.18f, 0.90f, 0.54f, 1.0f);
        public static readonly Color WallColor = new Color(1.00f, 0.68f, 0.20f, 1.0f);
        public static readonly Color CeilingColor = new Color(0.86f, 0.42f, 1.00f, 1.0f);
        public static readonly Color HoleAccentColor = new Color(0.30f, 0.92f, 1.00f, 1.0f);
        public static readonly Color OneWayAccentColor = new Color(0.55f, 0.85f, 1.00f, 1.0f);
        public static readonly Color TraversalChevronColor = new Color(0.98f, 0.98f, 0.98f, 0.92f);

        public static readonly Color WalkableSubspanColor = new Color(0.14f, 0.94f, 0.54f, 1.0f);
        public static readonly Color BlockedBySlopeColor = new Color(0.48f, 0.54f, 0.62f, 0.72f);
        public static readonly Color BlockedByClearanceColor = new Color(1.00f, 0.30f, 0.30f, 0.96f);

        public static readonly Color ClearanceComfortColor = new Color(0.18f, 0.90f, 0.78f, 0.92f);
        public static readonly Color ClearanceTightColor = new Color(1.00f, 0.72f, 0.16f, 0.98f);
        public static readonly Color ClearanceBlockedColor = new Color(1.00f, 0.28f, 0.32f, 0.95f);

        public static readonly Color GraphNodeColor = new Color(0.98f, 0.99f, 1.00f, 1.0f);
        public static readonly Color GraphWalkEdgeColor = new Color(0.24f, 0.76f, 1.00f, 0.96f);
        public static readonly Color GraphStepEdgeColor = new Color(1.00f, 0.84f, 0.18f, 1.0f);
        public static readonly Color GraphOneWayEdgeColor = new Color(0.96f, 0.44f, 0.72f, 1.0f);
        public static readonly Color GraphDisabledEdgeColor = new Color(0.45f, 0.50f, 0.56f, 0.65f);

        public static readonly Color LinkJumpColor = new Color(0.14f, 0.84f, 0.96f, 1.0f);
        public static readonly Color LinkDropColor = new Color(1.00f, 0.58f, 0.22f, 1.0f);
        public static readonly Color LinkTeleportColor = new Color(0.76f, 0.50f, 1.00f, 1.0f);
        public static readonly Color LinkClimbColor = new Color(0.64f, 0.92f, 0.22f, 1.0f);
        public static readonly Color LinkCustomColor = new Color(0.96f, 0.46f, 0.74f, 1.0f);
        public static readonly Color LinkDisabledColor = new Color(0.48f, 0.52f, 0.58f, 0.72f);
        public static readonly Color LinkSnapValidColor = new Color(0.22f, 0.88f, 0.58f, 0.95f);
        public static readonly Color LinkSnapInvalidColor = new Color(1.00f, 0.34f, 0.34f, 0.95f);

        public static readonly Color RuntimePathColor = new Color(0.99f, 0.88f, 0.28f, 1.0f);
        public static readonly Color RuntimeDestinationColor = new Color(1.00f, 0.44f, 0.54f, 1.0f);
        public static readonly Color RuntimeActiveTraversalColor = new Color(0.22f, 0.78f, 1.00f, 1.0f);
        public static readonly Color RuntimeNormalColor = new Color(0.30f, 0.92f, 0.50f, 1.0f);

        public static readonly Color DynamicIslandBoundsColor = new Color(0.22f, 0.78f, 1.00f, 0.80f);
        public static readonly Color ObstacleBlockingColor = new Color(1.00f, 0.26f, 0.26f, 0.96f);
        public static readonly Color ObstacleExpandedColor = new Color(1.00f, 0.54f, 0.20f, 0.55f);
        public static readonly Color ObstacleOpenColor = new Color(0.30f, 0.86f, 0.52f, 0.78f);
        public static readonly Color DynamicBridgeWalkColor = new Color(0.18f, 0.88f, 0.78f, 0.98f);
        public static readonly Color DynamicBridgeStepColor = new Color(1.00f, 0.84f, 0.20f, 0.98f);
        public static readonly Color DynamicBridgeBlockedColor = new Color(1.00f, 0.36f, 0.46f, 0.82f);

        public static readonly Color DiagnosticErrorColor = new Color(1.00f, 0.28f, 0.28f, 1.0f);
        public static readonly Color DiagnosticWarningColor = new Color(1.00f, 0.82f, 0.20f, 1.0f);
        public static readonly Color DiagnosticInfoColor = new Color(0.40f, 0.82f, 1.00f, 1.0f);

        public static readonly Color LabelTextColor = new Color(0.97f, 0.98f, 1.00f, 1.0f);
        public static readonly Color LabelBackgroundColor = new Color(0.08f, 0.10f, 0.13f, 0.80f);

        public static Color GetBandColor(SurfaceBand band, bool isSelected)
        {
            Color baseColor;
            switch (band)
            {
                case SurfaceBand.Floor:
                    baseColor = FloorColor;
                    break;
                case SurfaceBand.Wall:
                    baseColor = WallColor;
                    break;
                default:
                    baseColor = CeilingColor;
                    break;
            }

            return ApplySelectionAlpha(baseColor, isSelected);
        }

        public static Color GetDiagnosticColor(GeometryDiagnosticSeverity severity, bool isSelected)
        {
            Color baseColor;
            switch (severity)
            {
                case GeometryDiagnosticSeverity.Error:
                    baseColor = DiagnosticErrorColor;
                    break;
                case GeometryDiagnosticSeverity.Warning:
                    baseColor = DiagnosticWarningColor;
                    break;
                default:
                    baseColor = DiagnosticInfoColor;
                    break;
            }

            return ApplySelectionAlpha(baseColor, isSelected);
        }

        public static Color GetGraphEdgeColor(in GraphEdge edge, bool isSelected)
        {
            Color baseColor;
            if (!edge.IsEnabled)
            {
                baseColor = GraphDisabledEdgeColor;
            }
            else if (edge.Kind == TraversalKind.Step)
            {
                baseColor = GraphStepEdgeColor;
            }
            else if (edge.IsOneWay)
            {
                baseColor = GraphOneWayEdgeColor;
            }
            else
            {
                baseColor = GraphWalkEdgeColor;
            }

            return ApplySelectionAlpha(baseColor, isSelected);
        }

        public static Color GetLinkColor(TraversalKind kind, bool isEnabled, bool isSelected)
        {
            if (!isEnabled)
            {
                return ApplySelectionAlpha(LinkDisabledColor, isSelected);
            }

            Color baseColor;
            switch (kind)
            {
                case TraversalKind.Jump:
                    baseColor = LinkJumpColor;
                    break;
                case TraversalKind.Drop:
                    baseColor = LinkDropColor;
                    break;
                case TraversalKind.Teleport:
                    baseColor = LinkTeleportColor;
                    break;
                case TraversalKind.Climb:
                case TraversalKind.Ladder:
                case TraversalKind.RidePlatform:
                    baseColor = LinkClimbColor;
                    break;
                default:
                    baseColor = LinkCustomColor;
                    break;
            }

            return ApplySelectionAlpha(baseColor, isSelected);
        }

        public static Color ApplySelectionAlpha(Color color, bool isSelected)
        {
            if (isSelected)
            {
                return color;
            }

            return new Color(color.r, color.g, color.b, color.a * UnselectedAlphaMultiplier);
        }
    }
}
