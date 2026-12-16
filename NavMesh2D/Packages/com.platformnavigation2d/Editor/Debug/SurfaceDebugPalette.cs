// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Defines colorblind-conscious colors and geometric constants for surface debug gizmos.

using UnityEngine;
using PlatformNavigation2D.Core.Geometry;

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

        public static readonly Color FloorColor = new Color(0.18f, 0.90f, 0.54f, 1.0f);
        public static readonly Color WallColor = new Color(1.00f, 0.68f, 0.20f, 1.0f);
        public static readonly Color CeilingColor = new Color(0.86f, 0.42f, 1.00f, 1.0f);
        public static readonly Color HoleAccentColor = new Color(0.30f, 0.92f, 1.00f, 1.0f);
        public static readonly Color OneWayAccentColor = new Color(0.55f, 0.85f, 1.00f, 1.0f);
        public static readonly Color TraversalChevronColor = new Color(0.98f, 0.98f, 0.98f, 0.92f);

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
