// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Coordinates Scene View callbacks and geometry/graph/link cache invalidation for debug gizmos.

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Core.Profiles;
using PlatformNavigation2D.Unity.Components;

namespace PlatformNavigation2D.Editor.Debug
{
    /// <summary>
    /// Automatically hooks into <see cref="SceneView.duringSceneGui"/> to render diagnostic
    /// <see cref="DirectedSurfaceSpan"/>, <see cref="SurfaceGraph"/>, <see cref="NavigationLink2D"/>,
    /// and runtime <see cref="NavigationAgent2D"/> gizmos.
    /// </summary>
    [InitializeOnLoad]
    internal static class NavigationSurfaceSceneDrawer
    {
        private static readonly SurfaceDebugGeometryCache GeometryCache = new SurfaceDebugGeometryCache();
        private static readonly List<NavigationSurface2D> SceneSurfaces = new List<NavigationSurface2D>(16);
        private static readonly List<NavigationLink2D> SceneLinks = new List<NavigationLink2D>(32);
        private static readonly HashSet<int> DrawnBakedLinkSourceIds = new HashSet<int>();

        private static bool _isSceneCacheDirty = true;

        public static int GeometryVersion => GeometryCache.Version;

        static NavigationSurfaceSceneDrawer()
        {
            SceneView.duringSceneGui -= HandleSceneGui;
            SceneView.duringSceneGui += HandleSceneGui;

            ObjectChangeEvents.changesPublished -= HandleObjectChanges;
            ObjectChangeEvents.changesPublished += HandleObjectChanges;

            Undo.undoRedoPerformed -= HandleSceneInvalidated;
            Undo.undoRedoPerformed += HandleSceneInvalidated;

            EditorApplication.hierarchyChanged -= HandleHierarchyChanged;
            EditorApplication.hierarchyChanged += HandleHierarchyChanged;

            EditorSceneManager.sceneOpened -= HandleSceneOpened;
            EditorSceneManager.sceneOpened += HandleSceneOpened;

            EditorSceneManager.sceneClosed -= HandleSceneClosed;
            EditorSceneManager.sceneClosed += HandleSceneClosed;

            SurfaceDebugSettings.SettingsChanged -= HandleSettingsChanged;
            SurfaceDebugSettings.SettingsChanged += HandleSettingsChanged;
        }

        public static void ForceRefreshAll()
        {
            _isSceneCacheDirty = true;
            GeometryCache.InvalidateAll();
            SceneView.RepaintAll();
        }

        public static NavigationSurface2D GetPrimaryInspectedSurface()
        {
            EnsureSceneCacheUpToDate();
            NavigationSurface2D firstDrawable = null;

            for (int i = 0; i < SceneSurfaces.Count; i++)
            {
                NavigationSurface2D surface = SceneSurfaces[i];
                if (!IsSurfaceDrawable(surface))
                {
                    continue;
                }

                if (firstDrawable == null)
                {
                    firstDrawable = surface;
                }

                if (IsTransformSelected(surface.transform))
                {
                    return surface;
                }
            }

            return firstDrawable;
        }

        public static bool TryFindNearestSurfacePoint(
            Vector2 worldPoint,
            float maxDistance,
            out SurfacePoint bestProjection)
        {
            EnsureSceneCacheUpToDate();

            bestProjection = SurfacePoint.Invalid;
            float bestDistance = maxDistance;
            bool foundAny = false;
            bool preferBaked = SurfaceDebugSettings.PreferBakedGraphs;

            for (int i = 0; i < SceneSurfaces.Count; i++)
            {
                NavigationSurface2D surface = SceneSurfaces[i];
                if (!IsSurfaceDrawable(surface))
                {
                    continue;
                }

                AgentProfile profile = SurfaceDebugSettings.ResolveEffectiveProfile(surface, out _, out _);
                if (!GeometryCache.TryGetGraph(surface, profile, preferBaked, out SurfaceGraph graph, out _))
                {
                    continue;
                }

                if (graph.TryFindNearestSurfacePoint(worldPoint, bestDistance, AgentProfile.AllAreasMask, out SurfacePoint hit))
                {
                    if (!foundAny || hit.Distance < bestDistance)
                    {
                        bestProjection = hit;
                        bestDistance = hit.Distance;
                        foundAny = true;
                    }
                }
            }

            return foundAny;
        }

        public static SurfaceDebugSummary GetCurrentSummary(out int surfaceCount, out bool isSelectionScoped)
        {
            EnsureSceneCacheUpToDate();

            SurfaceDebugSummary total = default;
            surfaceCount = 0;
            bool hasSelectedSurface = HasAnySelectedSurface();
            isSelectionScoped = hasSelectedSurface;

            SurfaceDebugDisplayMode mode = SurfaceDebugSettings.DisplayMode;
            bool needGraph = mode != SurfaceDebugDisplayMode.Geometry && mode != SurfaceDebugDisplayMode.Runtime;
            bool preferBaked = SurfaceDebugSettings.PreferBakedGraphs;

            for (int i = 0; i < SceneSurfaces.Count; i++)
            {
                NavigationSurface2D surface = SceneSurfaces[i];
                if (!IsSurfaceDrawable(surface))
                {
                    continue;
                }

                if (hasSelectedSurface && !IsTransformSelected(surface.transform))
                {
                    continue;
                }

                if (!GeometryCache.TryGetGeometry(
                    surface,
                    out IReadOnlyList<DirectedSurfaceSpan> spans,
                    out IReadOnlyList<GeometryDiagnostic> diagnostics))
                {
                    continue;
                }

                SurfaceGraph graph = null;
                bool isFromBaked = false;
                if (needGraph)
                {
                    AgentProfile profile = SurfaceDebugSettings.ResolveEffectiveProfile(surface, out _, out _);
                    GeometryCache.TryGetGraph(surface, profile, preferBaked, out graph, out isFromBaked);
                }

                SurfaceDebugSummary surfaceSummary = SurfaceDebugGeometryCache.ComputeSummary(
                    spans,
                    diagnostics,
                    graph,
                    isFromBaked,
                    surface.EffectiveGravityDirection,
                    SurfaceDebugSettings.MaxFloorAngleDegrees,
                    SurfaceDebugSettings.MinCeilingAngleDegrees);

                total = total.Combine(in surfaceSummary);
                surfaceCount++;
            }

            int sceneLinkCount = CountDrawableSceneLinks();
            int effectiveLinkCount = Math.Max(total.LinkCount, sceneLinkCount);
            int activeAgentCount = NavigationAgent2D.ActiveAgents.Count;

            return new SurfaceDebugSummary(
                total.TotalSpans,
                total.FloorSpans,
                total.WallSpans,
                total.CeilingSpans,
                total.HoleSpans,
                total.DiagnosticCount,
                total.SubspanCount,
                total.NodeCount,
                total.EdgeCount,
                effectiveLinkCount,
                activeAgentCount,
                total.HasBakedGraph,
                total.HasLivePreviewGraph);
        }

        private static void HandleSceneGui(SceneView sceneView)
        {
            Event currentEvent = Event.current;
            if (currentEvent == null || currentEvent.type != EventType.Repaint)
            {
                return;
            }

            if (!SurfaceDebugSettings.IsEnabled || sceneView == null || !sceneView.drawGizmos)
            {
                return;
            }

            EnsureSceneCacheUpToDate();

            SurfaceDebugDisplayMode mode = SurfaceDebugSettings.DisplayMode;
            if (mode == SurfaceDebugDisplayMode.Runtime)
            {
                SurfaceRuntimeGizmoRenderer.DrawActiveAgents(
                    sceneView,
                    SurfaceDebugSettings.ShowOnlySelectedAgentRuntime);
                return;
            }

            if (mode == SurfaceDebugDisplayMode.Links)
            {
                DrawLinksMode(sceneView);
            }
            else
            {
                DrawSurfacesForMode(mode, sceneView);
            }

            // Always show selected agent paths in PlayMode even when inspecting Geometry/Graph/Links.
            if (EditorApplication.isPlaying)
            {
                SurfaceRuntimeGizmoRenderer.DrawActiveAgents(sceneView, onlySelected: true);
            }
        }

        private static void DrawSurfacesForMode(SurfaceDebugDisplayMode mode, SceneView sceneView)
        {
            if (SceneSurfaces.Count == 0)
            {
                return;
            }

            bool showUnselected = SurfaceDebugSettings.ShowUnselectedSurfaces;
            bool preferBaked = SurfaceDebugSettings.PreferBakedGraphs;

            for (int i = 0; i < SceneSurfaces.Count; i++)
            {
                NavigationSurface2D surface = SceneSurfaces[i];
                if (!IsSurfaceDrawable(surface))
                {
                    continue;
                }

                bool isSelected = IsTransformSelected(surface.transform);
                if (!isSelected && !showUnselected)
                {
                    continue;
                }

                DrawSurfaceForMode(surface, mode, preferBaked, sceneView, isSelected);
            }
        }

        private static void DrawLinksMode(SceneView sceneView)
        {
            DrawnBakedLinkSourceIds.Clear();
            bool preferBaked = SurfaceDebugSettings.PreferBakedGraphs;
            bool showUnselected = SurfaceDebugSettings.ShowUnselectedSurfaces;
            Vector2 effectiveGravity = SurfaceOrientationMath.DefaultGravityDirection;

            for (int i = 0; i < SceneSurfaces.Count; i++)
            {
                NavigationSurface2D surface = SceneSurfaces[i];
                if (!IsSurfaceDrawable(surface))
                {
                    continue;
                }

                effectiveGravity = surface.EffectiveGravityDirection;
                bool isSelected = IsTransformSelected(surface.transform);
                if (!isSelected && !showUnselected)
                {
                    continue;
                }

                AgentProfile profile = SurfaceDebugSettings.ResolveEffectiveProfile(surface, out _, out _);
                if (!GeometryCache.TryGetGraph(surface, profile, preferBaked, out SurfaceGraph graph, out _))
                {
                    continue;
                }

                SurfaceLinkGizmoRenderer.DrawBakedLinks(surface, graph, sceneView, isSelected);
                ReadOnlySpan<OffMeshLink2D> bakedLinks = graph.Links;
                for (int l = 0; l < bakedLinks.Length; l++)
                {
                    DrawnBakedLinkSourceIds.Add(bakedLinks[l].SourceId);
                }
            }

            for (int i = 0; i < SceneLinks.Count; i++)
            {
                NavigationLink2D link = SceneLinks[i];
                if (link == null || !link.gameObject.scene.IsValid() || !link.gameObject.activeInHierarchy)
                {
                    continue;
                }

                bool isSelected = IsTransformSelected(link.transform);
                if (DrawnBakedLinkSourceIds.Contains(link.GetInstanceID()) && !isSelected)
                {
                    continue;
                }

                if (!isSelected && !showUnselected)
                {
                    continue;
                }

                SurfaceLinkGizmoRenderer.DrawSceneLink(
                    link,
                    effectiveGravity,
                    sceneView,
                    isSelected,
                    drawSnapPreview: true);
            }
        }

        private static void DrawSurfaceForMode(
            NavigationSurface2D surface,
            SurfaceDebugDisplayMode mode,
            bool preferBaked,
            SceneView sceneView,
            bool isSelected)
        {
            if (mode == SurfaceDebugDisplayMode.Geometry)
            {
                if (!GeometryCache.TryGetGeometry(
                    surface,
                    out IReadOnlyList<DirectedSurfaceSpan> spans,
                    out IReadOnlyList<GeometryDiagnostic> diagnostics))
                {
                    return;
                }

                SurfaceSpanGizmoRenderer.DrawSurface(surface, spans, diagnostics, sceneView, isSelected);
                return;
            }

            AgentProfile profile = SurfaceDebugSettings.ResolveEffectiveProfile(surface, out _, out _);
            if (!GeometryCache.TryGetGraph(surface, profile, preferBaked, out SurfaceGraph graph, out _))
            {
                return;
            }

            IReadOnlyList<GeometryDiagnostic> liveDiagnostics = null;
            if (SurfaceDebugSettings.ShowDiagnostics
                && GeometryCache.TryGetGeometry(surface, out _, out IReadOnlyList<GeometryDiagnostic> cachedDiags))
            {
                liveDiagnostics = cachedDiags;
            }

            SurfaceGraphGizmoRenderer.DrawGraphMode(
                surface,
                graph,
                profile,
                liveDiagnostics,
                mode,
                sceneView,
                isSelected);
        }

        private static void HandleObjectChanges(ref ObjectChangeEventStream stream)
        {
            _isSceneCacheDirty = true;
            GeometryCache.InvalidateAll();
        }

        private static void HandleHierarchyChanged()
        {
            _isSceneCacheDirty = true;
            GeometryCache.InvalidateAll();
        }

        private static void HandleSceneInvalidated()
        {
            _isSceneCacheDirty = true;
            GeometryCache.InvalidateAll();
            SceneView.RepaintAll();
        }

        private static void HandleSceneOpened(Scene scene, OpenSceneMode mode)
        {
            _isSceneCacheDirty = true;
            GeometryCache.Clear();
            SceneView.RepaintAll();
        }

        private static void HandleSceneClosed(Scene scene)
        {
            _isSceneCacheDirty = true;
            GeometryCache.Clear();
        }

        private static void HandleSettingsChanged()
        {
            SceneView.RepaintAll();
        }

        private static void EnsureSceneCacheUpToDate()
        {
            if (!_isSceneCacheDirty)
            {
                return;
            }

            _isSceneCacheDirty = false;
            SceneSurfaces.Clear();
            SceneLinks.Clear();

            NavigationSurface2D[] foundSurfaces = UnityEngine.Object.FindObjectsByType<NavigationSurface2D>(
                FindObjectsInactive.Exclude,
                FindObjectsSortMode.None);
            for (int i = 0; i < foundSurfaces.Length; i++)
            {
                SceneSurfaces.Add(foundSurfaces[i]);
            }

            NavigationLink2D[] foundLinks = UnityEngine.Object.FindObjectsByType<NavigationLink2D>(
                FindObjectsInactive.Exclude,
                FindObjectsSortMode.None);
            for (int i = 0; i < foundLinks.Length; i++)
            {
                SceneLinks.Add(foundLinks[i]);
            }

            GeometryCache.PruneDestroyed();
        }

        private static int CountDrawableSceneLinks()
        {
            int count = 0;
            for (int i = 0; i < SceneLinks.Count; i++)
            {
                NavigationLink2D link = SceneLinks[i];
                if (link != null && link.gameObject.scene.IsValid() && link.gameObject.activeInHierarchy)
                {
                    count++;
                }
            }

            return count;
        }

        private static bool IsSurfaceDrawable(NavigationSurface2D surface)
        {
            return surface != null && surface.isActiveAndEnabled && surface.gameObject.scene.IsValid();
        }

        private static bool HasAnySelectedSurface()
        {
            for (int i = 0; i < SceneSurfaces.Count; i++)
            {
                NavigationSurface2D surface = SceneSurfaces[i];
                if (IsSurfaceDrawable(surface) && IsTransformSelected(surface.transform))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsTransformSelected(Transform targetTransform)
        {
            Transform[] selectedTransforms = Selection.transforms;
            if (selectedTransforms == null || selectedTransforms.Length == 0 || targetTransform == null)
            {
                return false;
            }

            for (int i = 0; i < selectedTransforms.Length; i++)
            {
                Transform selected = selectedTransforms[i];
                if (selected == targetTransform || selected.IsChildOf(targetTransform))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
