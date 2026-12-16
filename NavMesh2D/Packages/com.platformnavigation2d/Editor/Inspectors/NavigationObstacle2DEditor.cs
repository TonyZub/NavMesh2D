// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Custom Inspector and Scene View box Handles with Undo and PlayMode toggle for NavigationObstacle2D.

using System.Globalization;
using UnityEngine;
using UnityEditor;
using PlatformNavigation2D.Core.Profiles;
using PlatformNavigation2D.Editor.Debug;
using PlatformNavigation2D.Unity.Components;
using PlatformNavigation2D.Unity.World;

namespace PlatformNavigation2D.Editor.Inspectors
{
    /// <summary>
    /// Custom Inspector for <see cref="NavigationObstacle2D"/> providing <see cref="SerializedProperty"/>
    /// editing, interactive Scene View box resize/offset handles with <see cref="Undo"/> support, and a
    /// quick PlayMode/EditMode <c>IsBlocking</c> toggle button (see ADR-007 and Plan Section 12).
    /// </summary>
    [CustomEditor(typeof(NavigationObstacle2D))]
    [CanEditMultipleObjects]
    public sealed class NavigationObstacle2DEditor : UnityEditor.Editor
    {
        private const float ActionButtonHeight = 24f;
        private const float HandleScreenSizeFactor = 0.085f;
        private const float MinManualBoxDimension = 0.05f;
        private const float MinHandleMoveSquared = 1e-8f;
        private const string UndoEditBoxLabel = "Edit NavigationObstacle2D Box";
        private const string UndoToggleBlockingLabel = "Toggle NavigationObstacle2D Blocking";

        private static readonly string[] ExcludedProperties = new string[]
        {
            "m_Script"
        };

        /// <inheritdoc />
        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            DrawScriptHeader();
            DrawObstacleStatusBanner();
            DrawQuickToggleSection();

            EditorGUILayout.Space(4f);
            DrawPropertiesExcluding(serializedObject, ExcludedProperties);

            if (serializedObject.ApplyModifiedProperties())
            {
                NotifyObstacleModifiedOnTargets();
            }
        }

        private void OnSceneGUI()
        {
            NavigationObstacle2D obstacle = target as NavigationObstacle2D;
            if (obstacle == null || !obstacle.gameObject.scene.IsValid())
            {
                return;
            }

            SceneView sceneView = SceneView.currentDrawingSceneView ?? SceneView.lastActiveSceneView;
            NavigationSurface2D primary = NavigationSurfaceSceneDrawer.GetPrimaryInspectedSurface();
            AgentProfile activeProfile = SurfaceDebugSettings.ResolveEffectiveProfile(primary, out _, out _);

            if (sceneView != null)
            {
                SurfaceDynamicGizmoRenderer.DrawObstacle(
                    obstacle,
                    activeProfile.Radius,
                    sceneView,
                    isSelected: true);
            }

            if (!obstacle.UseAttachedColliderBounds)
            {
                DrawManualBoxHandles(obstacle);
            }
        }

        private void DrawScriptHeader()
        {
            using (new EditorGUI.DisabledScope(true))
            {
                SerializedProperty scriptProp = serializedObject.FindProperty("m_Script");
                if (scriptProp != null)
                {
                    EditorGUILayout.PropertyField(scriptProp);
                }
            }
        }

        private void DrawObstacleStatusBanner()
        {
            if (serializedObject.isEditingMultipleObjects)
            {
                EditorGUILayout.HelpBox(
                    "Editing " + targets.Length + " NavigationObstacle2D components.",
                    MessageType.Info);
                return;
            }

            NavigationObstacle2D obstacle = (NavigationObstacle2D)target;
            obstacle.GetWorldObstacleBox(out _, out Vector2 halfExtents, out _);

            string stateText = obstacle.EffectiveIsBlocking ? "BLOCKING (Closed)" : "PASSABLE (Open)";
            string sourceText = obstacle.UseAttachedColliderBounds
                ? "Attached Collider2D Bounds"
                : "Manual Box (Scene View Handles Enabled)";
            string dimensionsText = (halfExtents.x * 2f).ToString("0.00", CultureInfo.InvariantCulture)
                + " x " + (halfExtents.y * 2f).ToString("0.00", CultureInfo.InvariantCulture) + " u";

            MessageType messageType = obstacle.EffectiveIsBlocking ? MessageType.Warning : MessageType.Info;
            EditorGUILayout.HelpBox(
                "State: " + stateText + "  |  Box: " + dimensionsText + "\nGeometry Source: " + sourceText,
                messageType);
        }

        private void DrawQuickToggleSection()
        {
            string buttonLabel;
            if (serializedObject.isEditingMultipleObjects)
            {
                buttonLabel = "Toggle IsBlocking (All Selected)";
            }
            else
            {
                NavigationObstacle2D obstacle = (NavigationObstacle2D)target;
                buttonLabel = obstacle.IsBlocking
                    ? "Open / Unblock Obstacle (0 B GC)"
                    : "Close / Block Obstacle (0 B GC)";
            }

            if (GUILayout.Button(buttonLabel, GUILayout.Height(ActionButtonHeight)))
            {
                ToggleBlockingOnTargets();
            }
        }

        private void ToggleBlockingOnTargets()
        {
            if (EditorApplication.isPlaying)
            {
                for (int i = 0; i < targets.Length; i++)
                {
                    NavigationObstacle2D obstacle = targets[i] as NavigationObstacle2D;
                    if (obstacle != null)
                    {
                        obstacle.IsBlocking = !obstacle.IsBlocking;
                    }
                }

                NavigationWorld2D activeWorld = NavigationWorld2D.Active;
                if (activeWorld != null)
                {
                    activeWorld.FlushDynamicUpdates();
                }

                SceneView.RepaintAll();
                Repaint();
                return;
            }

            int undoGroup = Undo.GetCurrentGroup();
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName(UndoToggleBlockingLabel);

            for (int i = 0; i < targets.Length; i++)
            {
                NavigationObstacle2D obstacle = targets[i] as NavigationObstacle2D;
                if (obstacle == null)
                {
                    continue;
                }

                Undo.RecordObject(obstacle, UndoToggleBlockingLabel);
                obstacle.IsBlocking = !obstacle.IsBlocking;
                EditorUtility.SetDirty(obstacle);
                PrefabUtility.RecordPrefabInstancePropertyModifications(obstacle);
            }

            Undo.CollapseUndoOperations(undoGroup);
            NavigationSurfaceSceneDrawer.ForceRefreshAll();
        }

        private void NotifyObstacleModifiedOnTargets()
        {
            for (int i = 0; i < targets.Length; i++)
            {
                NavigationObstacle2D obstacle = targets[i] as NavigationObstacle2D;
                if (obstacle != null)
                {
                    obstacle.MarkGeometryDirty();
                }
            }

            if (EditorApplication.isPlaying && NavigationWorld2D.Active != null)
            {
                NavigationWorld2D.Active.FlushDynamicUpdates();
            }

            NavigationSurfaceSceneDrawer.ForceRefreshAll();
        }

        private static void DrawManualBoxHandles(NavigationObstacle2D obstacle)
        {
            Transform tr = obstacle.transform;
            Vector2 size = obstacle.Size;
            Vector2 offset = obstacle.Offset;
            float halfX = size.x * 0.5f;
            float halfY = size.y * 0.5f;
            Color previousColor = Handles.color;

            // Center offset handle
            Vector3 worldCenter = tr.TransformPoint(new Vector3(offset.x, offset.y, 0f));
            float centerHandleSize = HandleUtility.GetHandleSize(worldCenter) * HandleScreenSizeFactor;
            Handles.color = SurfaceDebugPalette.DynamicIslandBoundsColor;
            EditorGUI.BeginChangeCheck();
            Vector3 movedCenter = Handles.FreeMoveHandle(
                worldCenter,
                centerHandleSize,
                Vector3.zero,
                Handles.CircleHandleCap);
            if (EditorGUI.EndChangeCheck())
            {
                Vector3 localCenter = tr.InverseTransformPoint(movedCenter);
                Vector2 newOffset = new Vector2(localCenter.x, localCenter.y);
                if ((newOffset - offset).sqrMagnitude > MinHandleMoveSquared)
                {
                    ApplyBoxEdit(obstacle, size, newOffset);
                    Handles.color = previousColor;
                    return;
                }
            }

            // Four side resize handles (+X, -X, +Y, -Y)
            Handles.color = obstacle.EffectiveIsBlocking
                ? SurfaceDebugPalette.ObstacleBlockingColor
                : SurfaceDebugPalette.ObstacleOpenColor;

            TryDrawEdgeResizeHandle(obstacle, size, offset, axis: 0, sign: 1f, new Vector2(offset.x + halfX, offset.y));
            TryDrawEdgeResizeHandle(obstacle, size, offset, axis: 0, sign: -1f, new Vector2(offset.x - halfX, offset.y));
            TryDrawEdgeResizeHandle(obstacle, size, offset, axis: 1, sign: 1f, new Vector2(offset.x, offset.y + halfY));
            TryDrawEdgeResizeHandle(obstacle, size, offset, axis: 1, sign: -1f, new Vector2(offset.x, offset.y - halfY));

            Handles.color = previousColor;
        }

        private static void TryDrawEdgeResizeHandle(
            NavigationObstacle2D obstacle,
            Vector2 currentSize,
            Vector2 currentOffset,
            int axis,
            float sign,
            Vector2 localEdgePoint)
        {
            Transform tr = obstacle.transform;
            Vector3 worldEdge = tr.TransformPoint(new Vector3(localEdgePoint.x, localEdgePoint.y, 0f));
            float handleSize = HandleUtility.GetHandleSize(worldEdge) * HandleScreenSizeFactor;

            EditorGUI.BeginChangeCheck();
            Vector3 movedWorld = Handles.FreeMoveHandle(
                worldEdge,
                handleSize,
                Vector3.zero,
                Handles.DotHandleCap);

            if (!EditorGUI.EndChangeCheck())
            {
                return;
            }

            Vector3 movedLocal = tr.InverseTransformPoint(movedWorld);
            float minCoord = axis == 0
                ? currentOffset.x - (currentSize.x * 0.5f)
                : currentOffset.y - (currentSize.y * 0.5f);
            float maxCoord = axis == 0
                ? currentOffset.x + (currentSize.x * 0.5f)
                : currentOffset.y + (currentSize.y * 0.5f);

            float draggedCoord = axis == 0 ? movedLocal.x : movedLocal.y;
            if (sign > 0f)
            {
                maxCoord = Mathf.Max(minCoord + MinManualBoxDimension, draggedCoord);
            }
            else
            {
                minCoord = Mathf.Min(maxCoord - MinManualBoxDimension, draggedCoord);
            }

            float newLength = maxCoord - minCoord;
            float newCenter = (minCoord + maxCoord) * 0.5f;

            Vector2 newSize = axis == 0
                ? new Vector2(newLength, currentSize.y)
                : new Vector2(currentSize.x, newLength);
            Vector2 newOffset = axis == 0
                ? new Vector2(newCenter, currentOffset.y)
                : new Vector2(currentOffset.x, newCenter);

            if ((newSize - currentSize).sqrMagnitude > MinHandleMoveSquared
                || (newOffset - currentOffset).sqrMagnitude > MinHandleMoveSquared)
            {
                ApplyBoxEdit(obstacle, newSize, newOffset);
            }
        }

        private static void ApplyBoxEdit(NavigationObstacle2D obstacle, Vector2 newSize, Vector2 newOffset)
        {
            Undo.RecordObject(obstacle, UndoEditBoxLabel);
            obstacle.Size = newSize;
            obstacle.Offset = newOffset;
            EditorUtility.SetDirty(obstacle);
            PrefabUtility.RecordPrefabInstancePropertyModifications(obstacle);
            NavigationSurfaceSceneDrawer.ForceRefreshAll();
        }
    }
}
