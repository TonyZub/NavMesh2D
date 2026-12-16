// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Provides a compact Scene View overlay to toggle surface geometry debug visualization.

using UnityEngine;
using UnityEditor;
using UnityEditor.Overlays;

namespace PlatformNavigation2D.Editor.Debug
{
    /// <summary>
    /// Compact collapsible Scene View overlay exposing noise-control toggles and distance culling
    /// parameters for <see cref="SurfaceSpanGizmoRenderer"/>.
    /// </summary>
    [Overlay(typeof(SceneView), OverlayId, OverlayTitle, defaultDisplay = false)]
    internal sealed class SurfaceDebugOverlay : IMGUIOverlay
    {
        private const string OverlayId = "platform-navigation-2d-surface-debug";
        private const string OverlayTitle = "Surface Debug";
        private const float PanelWidth = 228f;
        private const float ToggleColumnWidth = 108f;
        private const float SliderLabelWidth = 72f;
        private const float SectionSpacing = 3f;

        /// <inheritdoc />
        public override void OnGUI()
        {
            float previousLabelWidth = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = SliderLabelWidth;

            using (new EditorGUILayout.VerticalScope(GUILayout.Width(PanelWidth)))
            {
                DrawMasterToggle();

                using (new EditorGUI.DisabledScope(!SurfaceDebugSettings.IsEnabled))
                {
                    DrawVisibilityToggles();
                    DrawNumericControls();
                    DrawSummarySection();
                }

                DrawActionButtons();
            }

            EditorGUIUtility.labelWidth = previousLabelWidth;
        }

        private static void DrawMasterToggle()
        {
            SurfaceDebugSettings.IsEnabled = EditorGUILayout.ToggleLeft(
                "Enable Surface Gizmos",
                SurfaceDebugSettings.IsEnabled,
                EditorStyles.boldLabel);
        }

        private static void DrawVisibilityToggles()
        {
            EditorGUILayout.Space(SectionSpacing);

            using (new EditorGUILayout.HorizontalScope())
            {
                SurfaceDebugSettings.ShowContours = EditorGUILayout.ToggleLeft(
                    "Contours",
                    SurfaceDebugSettings.ShowContours,
                    GUILayout.Width(ToggleColumnWidth));
                SurfaceDebugSettings.ShowTraversalDirection = EditorGUILayout.ToggleLeft(
                    "Direction",
                    SurfaceDebugSettings.ShowTraversalDirection,
                    GUILayout.Width(ToggleColumnWidth));
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                SurfaceDebugSettings.ShowOutwardNormals = EditorGUILayout.ToggleLeft(
                    "Normals",
                    SurfaceDebugSettings.ShowOutwardNormals,
                    GUILayout.Width(ToggleColumnWidth));
                SurfaceDebugSettings.ShowSpanIds = EditorGUILayout.ToggleLeft(
                    "Span IDs",
                    SurfaceDebugSettings.ShowSpanIds,
                    GUILayout.Width(ToggleColumnWidth));
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!SurfaceDebugSettings.ShowSpanIds))
                {
                    SurfaceDebugSettings.ShowSurfaceAngles = EditorGUILayout.ToggleLeft(
                        "Angles (\u00B0)",
                        SurfaceDebugSettings.ShowSurfaceAngles,
                        GUILayout.Width(ToggleColumnWidth));
                }

                SurfaceDebugSettings.ShowDiagnostics = EditorGUILayout.ToggleLeft(
                    "Diagnostics",
                    SurfaceDebugSettings.ShowDiagnostics,
                    GUILayout.Width(ToggleColumnWidth));
            }

            SurfaceDebugSettings.ShowUnselectedSurfaces = EditorGUILayout.ToggleLeft(
                "Show Unselected Surfaces",
                SurfaceDebugSettings.ShowUnselectedSurfaces);
        }

        private static void DrawNumericControls()
        {
            EditorGUILayout.Space(SectionSpacing);

            SurfaceDebugSettings.NormalLength = EditorGUILayout.Slider(
                "Normal Len",
                SurfaceDebugSettings.NormalLength,
                SurfaceDebugSettings.MinNormalLength,
                SurfaceDebugSettings.MaxNormalLength);

            using (new EditorGUI.DisabledScope(!SurfaceDebugSettings.ShowSpanIds))
            {
                SurfaceDebugSettings.MaxLabelDistance = EditorGUILayout.Slider(
                    "Label Dist",
                    SurfaceDebugSettings.MaxLabelDistance,
                    SurfaceDebugSettings.MinLabelDistanceLimit,
                    SurfaceDebugSettings.MaxLabelDistanceLimit);
            }
        }

        private static void DrawSummarySection()
        {
            SurfaceDebugSummary summary = NavigationSurfaceSceneDrawer.GetCurrentSummary(
                out int surfaceCount,
                out bool isSelectionScoped);

            EditorGUILayout.Space(SectionSpacing);
            string scopeLabel = isSelectionScoped ? "Selected" : "Scene";
            EditorGUILayout.LabelField(
                scopeLabel + " (" + surfaceCount + "): " + summary.TotalSpans + " spans",
                EditorStyles.miniBoldLabel);

            EditorGUILayout.LabelField(
                "F:" + summary.FloorSpans
                + "  W:" + summary.WallSpans
                + "  C:" + summary.CeilingSpans
                + "  H:" + summary.HoleSpans
                + "  Diag:" + summary.DiagnosticCount,
                EditorStyles.miniLabel);
        }

        private static void DrawActionButtons()
        {
            EditorGUILayout.Space(SectionSpacing);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Refresh", EditorStyles.miniButtonLeft))
                {
                    NavigationSurfaceSceneDrawer.ForceRefreshAll();
                }

                if (GUILayout.Button("Reset", EditorStyles.miniButtonRight))
                {
                    SurfaceDebugSettings.ResetToDefaults();
                }
            }
        }
    }
}
