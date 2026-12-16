// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Coordinates Scene View callbacks and geometry cache invalidation for NavigationSurface2D gizmos.

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Unity.Components;

namespace PlatformNavigation2D.Editor.Debug
{
    /// <summary>
    /// Automatically hooks into <see cref="SceneView.duringSceneGui"/> to render diagnostic
    /// <see cref="DirectedSurfaceSpan"/> gizmos for active or selected <see cref="NavigationSurface2D"/> roots.
    /// </summary>
    [InitializeOnLoad]
    internal static class NavigationSurfaceSceneDrawer
    {
        private static readonly SurfaceDebugGeometryCache GeometryCache = new SurfaceDebugGeometryCache();
        private static readonly List<NavigationSurface2D> SceneSurfaces = new List<NavigationSurface2D>(16);

        private static bool _isSurfaceListDirty = true;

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
            _isSurfaceListDirty = true;
            GeometryCache.InvalidateAll();
            SceneView.RepaintAll();
        }

        public static SurfaceDebugSummary GetCurrentSummary(out int surfaceCount, out bool isSelectionScoped)
        {
            EnsureSurfaceListUpToDate();

            SurfaceDebugSummary total = default;
            surfaceCount = 0;
            isSelectionScoped = false;

            bool hasSelectedSurface = HasAnySelectedSurface();
            isSelectionScoped = hasSelectedSurface;

            for (int i = 0; i < SceneSurfaces.Count; i++)
            {
                NavigationSurface2D surface = SceneSurfaces[i];
                if (!IsSurfaceDrawable(surface))
                {
                    continue;
                }

                if (hasSelectedSurface && !IsSurfaceSelected(surface))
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

                SurfaceDebugSummary surfaceSummary = SurfaceDebugGeometryCache.ComputeSummary(
                    spans,
                    diagnostics,
                    surface.EffectiveGravityDirection,
                    SurfaceDebugSettings.MaxFloorAngleDegrees,
                    SurfaceDebugSettings.MinCeilingAngleDegrees);

                total = total.Combine(in surfaceSummary);
                surfaceCount++;
            }

            return total;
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

            EnsureSurfaceListUpToDate();
            if (SceneSurfaces.Count == 0)
            {
                return;
            }

            bool showUnselected = SurfaceDebugSettings.ShowUnselectedSurfaces;
            for (int i = 0; i < SceneSurfaces.Count; i++)
            {
                NavigationSurface2D surface = SceneSurfaces[i];
                if (!IsSurfaceDrawable(surface))
                {
                    continue;
                }

                bool isSelected = IsSurfaceSelected(surface);
                if (!isSelected && !showUnselected)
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

                SurfaceSpanGizmoRenderer.DrawSurface(surface, spans, diagnostics, sceneView, isSelected);
            }
        }

        private static void HandleObjectChanges(ref ObjectChangeEventStream stream)
        {
            _isSurfaceListDirty = true;
            GeometryCache.InvalidateAll();
        }

        private static void HandleHierarchyChanged()
        {
            _isSurfaceListDirty = true;
            GeometryCache.InvalidateAll();
        }

        private static void HandleSceneInvalidated()
        {
            _isSurfaceListDirty = true;
            GeometryCache.InvalidateAll();
            SceneView.RepaintAll();
        }

        private static void HandleSceneOpened(Scene scene, OpenSceneMode mode)
        {
            _isSurfaceListDirty = true;
            GeometryCache.Clear();
            SceneView.RepaintAll();
        }

        private static void HandleSceneClosed(Scene scene)
        {
            _isSurfaceListDirty = true;
            GeometryCache.Clear();
        }

        private static void HandleSettingsChanged()
        {
            SceneView.RepaintAll();
        }

        private static void EnsureSurfaceListUpToDate()
        {
            if (!_isSurfaceListDirty)
            {
                return;
            }

            _isSurfaceListDirty = false;
            SceneSurfaces.Clear();

            NavigationSurface2D[] found = UnityEngine.Object.FindObjectsByType<NavigationSurface2D>(
                FindObjectsInactive.Exclude,
                FindObjectsSortMode.None);

            for (int i = 0; i < found.Length; i++)
            {
                SceneSurfaces.Add(found[i]);
            }

            GeometryCache.PruneDestroyed();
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
                if (IsSurfaceDrawable(surface) && IsSurfaceSelected(surface))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsSurfaceSelected(NavigationSurface2D surface)
        {
            Transform[] selectedTransforms = Selection.transforms;
            if (selectedTransforms == null || selectedTransforms.Length == 0)
            {
                return false;
            }

            Transform surfaceTransform = surface.transform;
            for (int i = 0; i < selectedTransforms.Length; i++)
            {
                Transform selected = selectedTransforms[i];
                if (selected == surfaceTransform || selected.IsChildOf(surfaceTransform))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
