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
