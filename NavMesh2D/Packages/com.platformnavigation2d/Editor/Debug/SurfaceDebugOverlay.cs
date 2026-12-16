// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Provides a compact Scene View overlay to switch display modes, agent profiles, and noise controls.

using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.Overlays;
using PlatformNavigation2D.Unity.Components;
using PlatformNavigation2D.Unity.World;

namespace PlatformNavigation2D.Editor.Debug
{
    /// <summary>
    /// Compact collapsible Scene View overlay exposing display mode selection
    /// (<c>Geometry</c>, <c>Walkability</c>, <c>Clearance</c>, <c>Graph</c>, <c>Links</c>, <c>Runtime</c>),
    /// active <see cref="NavigationAgentType2D"/> selection, and noise-control toggles.
    /// </summary>
    [Overlay(typeof(SceneView), OverlayId, OverlayTitle, defaultDisplay = false)]
    internal sealed class SurfaceDebugOverlay : IMGUIOverlay
    {
        private const string OverlayId = "platform-navigation-2d-surface-debug";
        private const string OverlayTitle = "Surface Debug";
        private const float PanelWidth = 248f;
        private const float ToggleColumnWidth = 118f;
        private const float SliderLabelWidth = 72f;
        private const float SectionSpacing = 3f;

        private static readonly string[] TopModeLabels = new string[]
        {
            "Geom",
            "Walk",
            "Clear"
        };

        private static readonly string[] BottomModeLabels = new string[]
        {
            "Graph",
            "Links",
            "Runtime"
        };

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
                    DrawDisplayModeSelector();
                    DrawAgentProfileSection();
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

        private static void DrawDisplayModeSelector()
        {
            EditorGUILayout.Space(SectionSpacing);
            int current = (int)SurfaceDebugSettings.DisplayMode;

            int topCurrent = current < 3 ? current : -1;
            int topSelected = GUILayout.Toolbar(topCurrent, TopModeLabels, EditorStyles.miniButton);
            if (topSelected >= 0 && topSelected != topCurrent)
            {
                SurfaceDebugSettings.DisplayMode = (SurfaceDebugDisplayMode)topSelected;
                return;
            }

            int bottomCurrent = current >= 3 ? current - 3 : -1;
            int bottomSelected = GUILayout.Toolbar(bottomCurrent, BottomModeLabels, EditorStyles.miniButton);
            if (bottomSelected >= 0 && bottomSelected != bottomCurrent)
            {
                SurfaceDebugSettings.DisplayMode = (SurfaceDebugDisplayMode)(bottomSelected + 3);
            }
        }

        private static void DrawAgentProfileSection()
        {
            SurfaceDebugDisplayMode mode = SurfaceDebugSettings.DisplayMode;
            if (mode == SurfaceDebugDisplayMode.Geometry || mode == SurfaceDebugDisplayMode.Runtime)
            {
                return;
            }

            EditorGUILayout.Space(SectionSpacing);
            NavigationAgentType2D selected = (NavigationAgentType2D)EditorGUILayout.ObjectField(
                "Profile",
                SurfaceDebugSettings.ActiveAgentType,
                typeof(NavigationAgentType2D),
                false);
            SurfaceDebugSettings.ActiveAgentType = selected;

            DrawSurfaceProfileQuickButtons();

            SurfaceDebugSettings.PreferBakedGraphs = EditorGUILayout.ToggleLeft(
                "Prefer Baked Graph Variants",
                SurfaceDebugSettings.PreferBakedGraphs);
        }

        private static void DrawSurfaceProfileQuickButtons()
        {
            NavigationSurface2D primary = NavigationSurfaceSceneDrawer.GetPrimaryInspectedSurface();
            if (primary == null)
            {
                return;
            }

            IReadOnlyList<NavigationAgentType2D> surfaceTypes = primary.AgentTypes;
            if (surfaceTypes == null || surfaceTypes.Count == 0)
            {
                return;
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                for (int i = 0; i < surfaceTypes.Count; i++)
                {
                    NavigationAgentType2D agentType = surfaceTypes[i];
                    if (agentType == null)
                    {
                        continue;
                    }

                    bool isActive = ReferenceEquals(SurfaceDebugSettings.ActiveAgentType, agentType);
                    string shortName = ShortenProfileName(agentType.name);
                    if (GUILayout.Toggle(isActive, shortName, EditorStyles.miniButton) && !isActive)
                    {
                        SurfaceDebugSettings.ActiveAgentType = agentType;
                    }
                }
            }
        }

        private static void DrawVisibilityToggles()
        {
            EditorGUILayout.Space(SectionSpacing);
            SurfaceDebugDisplayMode mode = SurfaceDebugSettings.DisplayMode;

            if (mode == SurfaceDebugDisplayMode.Runtime)
            {
                SurfaceDebugSettings.ShowOnlySelectedAgentRuntime = EditorGUILayout.ToggleLeft(
                    "Selected Agent Only",
                    SurfaceDebugSettings.ShowOnlySelectedAgentRuntime);
                SurfaceDebugSettings.ShowSpanIds = EditorGUILayout.ToggleLeft(
                    "Status Labels",
                    SurfaceDebugSettings.ShowSpanIds);
                DrawDynamicOverlayToggles();
                return;
            }

            if (mode == SurfaceDebugDisplayMode.Links)
            {
                SurfaceDebugSettings.ShowLinkSnapPreview = EditorGUILayout.ToggleLeft(
                    "Anchor Snap Preview",
                    SurfaceDebugSettings.ShowLinkSnapPreview);
                SurfaceDebugSettings.ShowSpanIds = EditorGUILayout.ToggleLeft(
                    "Link Labels",
                    SurfaceDebugSettings.ShowSpanIds);
                SurfaceDebugSettings.ShowUnselectedSurfaces = EditorGUILayout.ToggleLeft(
                    "Show Unselected Links",
                    SurfaceDebugSettings.ShowUnselectedSurfaces);
                DrawDynamicOverlayToggles();
                return;
            }

            bool isGeometryMode = mode == SurfaceDebugDisplayMode.Geometry;

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!isGeometryMode))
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
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                SurfaceDebugSettings.ShowOutwardNormals = EditorGUILayout.ToggleLeft(
                    "Normals",
                    SurfaceDebugSettings.ShowOutwardNormals,
                    GUILayout.Width(ToggleColumnWidth));
                SurfaceDebugSettings.ShowSpanIds = EditorGUILayout.ToggleLeft(
                    isGeometryMode ? "Span IDs" : "Labels",
                    SurfaceDebugSettings.ShowSpanIds,
                    GUILayout.Width(ToggleColumnWidth));
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!isGeometryMode || !SurfaceDebugSettings.ShowSpanIds))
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
            DrawDynamicOverlayToggles();
        }

        private static void DrawDynamicOverlayToggles()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                SurfaceDebugSettings.ShowObstacles = EditorGUILayout.ToggleLeft(
                    "Obstacles",
                    SurfaceDebugSettings.ShowObstacles,
                    GUILayout.Width(ToggleColumnWidth));
                SurfaceDebugSettings.ShowDynamicBridges = EditorGUILayout.ToggleLeft(
                    "Bridges",
                    SurfaceDebugSettings.ShowDynamicBridges,
                    GUILayout.Width(ToggleColumnWidth));
            }
        }

        private static void DrawNumericControls()
        {
            EditorGUILayout.Space(SectionSpacing);
            SurfaceDebugDisplayMode mode = SurfaceDebugSettings.DisplayMode;

            if (mode == SurfaceDebugDisplayMode.Geometry || mode == SurfaceDebugDisplayMode.Walkability)
            {
                SurfaceDebugSettings.NormalLength = EditorGUILayout.Slider(
                    "Normal Len",
                    SurfaceDebugSettings.NormalLength,
                    SurfaceDebugSettings.MinNormalLength,
                    SurfaceDebugSettings.MaxNormalLength);
            }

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
            SurfaceDebugDisplayMode mode = SurfaceDebugSettings.DisplayMode;

            if (mode == SurfaceDebugDisplayMode.Runtime)
            {
                EditorGUILayout.LabelField(
                    "Agents: " + summary.ActiveAgentCount
                    + "  |  Obs: " + summary.BlockingObstacleCount + "/" + summary.ObstacleCount
                    + "  |  Br: " + summary.DynamicBridgeCount,
                    EditorStyles.miniBoldLabel);
                return;
            }

            if (mode == SurfaceDebugDisplayMode.Links)
            {
                EditorGUILayout.LabelField(
                    "Links: " + summary.LinkCount
                    + "  |  Bridges: " + summary.DynamicBridgeCount
                    + "  |  Islands: " + summary.DynamicIslandCount,
                    EditorStyles.miniBoldLabel);
                return;
            }

            string scopeLabel = isSelectionScoped ? "Selected" : "Scene";
            EditorGUILayout.LabelField(
                scopeLabel + " (" + surfaceCount + ", Dyn:" + summary.DynamicIslandCount + "): "
                + summary.TotalSpans + " spans",
                EditorStyles.miniBoldLabel);

            if (mode == SurfaceDebugDisplayMode.Geometry)
            {
                EditorGUILayout.LabelField(
                    "F:" + summary.FloorSpans
                    + "  W:" + summary.WallSpans
                    + "  C:" + summary.CeilingSpans
                    + "  H:" + summary.HoleSpans
                    + "  Obs:" + summary.BlockingObstacleCount + "/" + summary.ObstacleCount,
                    EditorStyles.miniLabel);
                return;
            }

            string sourceTag = ResolveGraphSourceLabel(summary);
            EditorGUILayout.LabelField(
                "Sub:" + summary.SubspanCount
                + "  N:" + summary.NodeCount
                + "  E:" + summary.EdgeCount
                + "  Br:" + summary.DynamicBridgeCount
                + "  [" + sourceTag + "]",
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

        private static string ResolveGraphSourceLabel(in SurfaceDebugSummary summary)
        {
            if (summary.HasBakedGraph && summary.HasLivePreviewGraph)
            {
                return "Mixed";
            }

            if (summary.HasBakedGraph)
            {
                return "Baked";
            }

            if (summary.HasLivePreviewGraph)
            {
                return "Live";
            }

            return "None";
        }

        private static string ShortenProfileName(string rawName)
        {
            if (string.IsNullOrEmpty(rawName))
            {
                return "Agent";
            }

            const string prefix = "Agent_";
            string trimmed = rawName.StartsWith(prefix, System.StringComparison.Ordinal)
                ? rawName.Substring(prefix.Length)
                : rawName;

            return trimmed.Length > 10 ? trimmed.Substring(0, 10) : trimmed;
        }
    }
}
