// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Custom Inspector and Scene View anchor Handles with Undo and surface snap preview for NavigationLink2D.

using UnityEngine;
using UnityEditor;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Editor.Debug;
using PlatformNavigation2D.Unity.Components;

namespace PlatformNavigation2D.Editor.Inspectors
{
    /// <summary>
    /// Custom Inspector for <see cref="NavigationLink2D"/> providing <see cref="SerializedProperty"/>
    /// editing, interactive Scene View <c>Start</c>/<c>End</c> anchor handles with full <see cref="Undo"/>
    /// support, surface snap previews, and quick swap/snap utilities (see ADR-006 and Plan Section 12).
    /// </summary>
    [CustomEditor(typeof(NavigationLink2D))]
    [CanEditMultipleObjects]
    public sealed class NavigationLink2DEditor : UnityEditor.Editor
    {
        private const float ActionButtonHeight = 22f;
        private const float HandleScreenSizeFactor = 0.10f;
        private const float HandleLabelLiftFactor = 0.22f;
        private const float MinAnchorMoveSquared = 1e-8f;
        private const string UndoMoveAnchorLabel = "Move NavigationLink2D Anchor";
        private const string UndoSwapAnchorsLabel = "Swap NavigationLink2D Anchors";
        private const string UndoSnapAnchorsLabel = "Snap NavigationLink2D Anchors";

        private static readonly string[] ExcludedProperties = new string[]
        {
            "m_Script"
        };

        /// <inheritdoc />
        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            DrawScriptHeader();
            DrawLinkStatusBanner();
            DrawQuickActions();

            EditorGUILayout.Space(4f);
            DrawPropertiesExcluding(serializedObject, ExcludedProperties);

            if (serializedObject.ApplyModifiedProperties())
            {
                NavigationSurfaceSceneDrawer.ForceRefreshAll();
            }
        }

        private void OnSceneGUI()
        {
            NavigationLink2D link = target as NavigationLink2D;
            if (link == null || !link.gameObject.scene.IsValid())
            {
                return;
            }

            float planeZ = link.transform.position.z;
            Vector2 gravity = ResolveSceneGravity();
            Vector2 antiGravity = gravity.sqrMagnitude > SurfaceOrientationMath.MinVectorLengthSquared
                ? -gravity.normalized
                : Vector2.up;

            Vector2 worldStart = link.WorldStart;
            Vector2 worldEnd = link.WorldEnd;
            bool isEnabled = link.LinkEnabled && link.isActiveAndEnabled;

            Color previousColor = Handles.color;

            SurfaceLinkGizmoRenderer.DrawLinkTrajectory(
                worldStart,
                worldEnd,
                link.TraversalKind,
                link.IsBidirectional,
                isEnabled,
                antiGravity,
                planeZ,
                isSelected: true);

            if (SurfaceDebugSettings.ShowLinkSnapPreview)
            {
                SurfaceLinkGizmoRenderer.DrawAnchorSnapPreview(
                    worldStart,
                    link.MaxAnchorSnapDistance,
                    planeZ,
                    isSelected: true);
                SurfaceLinkGizmoRenderer.DrawAnchorSnapPreview(
                    worldEnd,
                    link.MaxAnchorSnapDistance,
                    planeZ,
                    isSelected: true);
            }

            DrawAnchorMoveHandle(link, isStart: true, worldStart, antiGravity, planeZ);
            DrawAnchorMoveHandle(link, isStart: false, worldEnd, antiGravity, planeZ);

            Handles.color = previousColor;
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

        private void DrawLinkStatusBanner()
        {
            if (serializedObject.isEditingMultipleObjects)
            {
                EditorGUILayout.HelpBox(
                    "Editing " + targets.Length + " NavigationLink2D components.",
                    MessageType.Info);
                return;
            }

            NavigationLink2D link = (NavigationLink2D)target;
            bool startSnapped = NavigationSurfaceSceneDrawer.TryFindNearestSurfacePoint(
                link.WorldStart,
                link.MaxAnchorSnapDistance,
                out _);
            bool endSnapped = NavigationSurfaceSceneDrawer.TryFindNearestSurfacePoint(
                link.WorldEnd,
                link.MaxAnchorSnapDistance,
                out _);

            string directionText = link.IsBidirectional ? "Bidirectional (Start <-> End)" : "One-Way (Start -> End)";
            string stateText = link.LinkEnabled ? "Enabled" : "Disabled";
            string metricText = link.IsNonMetric ? " | Non-Metric" : string.Empty;

            if (!startSnapped || !endSnapped)
            {
                string missing = !startSnapped && !endSnapped
                    ? "Start & End anchors"
                    : (!startSnapped ? "Start anchor" : "End anchor");

                EditorGUILayout.HelpBox(
                    link.TraversalKind + " | " + directionText + " | " + stateText + metricText
                    + "\n" + missing + " outside MaxAnchorSnapDistance ("
                    + link.MaxAnchorSnapDistance.ToString("0.00") + "u) of any walkable surface.",
                    MessageType.Warning);
                return;
            }

            EditorGUILayout.HelpBox(
                link.TraversalKind + " | " + directionText + " | " + stateText + metricText
                + "\nBoth anchors snap cleanly onto walkable surfaces.",
                MessageType.Info);
        }

        private void DrawQuickActions()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Swap Start / End", GUILayout.Height(ActionButtonHeight)))
                {
                    SwapAnchorsOnTargets();
                }

                if (GUILayout.Button("Snap Anchors To Surface", GUILayout.Height(ActionButtonHeight)))
                {
                    SnapAnchorsOnTargets();
                }
            }
        }

        private void SwapAnchorsOnTargets()
        {
            int undoGroup = Undo.GetCurrentGroup();
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName(UndoSwapAnchorsLabel);

            for (int i = 0; i < targets.Length; i++)
            {
                NavigationLink2D link = targets[i] as NavigationLink2D;
                if (link == null)
                {
                    continue;
                }

                SerializedObject single = new SerializedObject(link);
                SerializedProperty startOffset = single.FindProperty("_startOffset");
                SerializedProperty endOffset = single.FindProperty("_endOffset");
                SerializedProperty startTransform = single.FindProperty("_startAnchorTransform");
                SerializedProperty endTransform = single.FindProperty("_endAnchorTransform");

                if (startOffset != null && endOffset != null)
                {
                    Vector2 tempOffset = startOffset.vector2Value;
                    startOffset.vector2Value = endOffset.vector2Value;
                    endOffset.vector2Value = tempOffset;
                }

                if (startTransform != null && endTransform != null)
                {
                    Object tempTransform = startTransform.objectReferenceValue;
                    startTransform.objectReferenceValue = endTransform.objectReferenceValue;
                    endTransform.objectReferenceValue = tempTransform;
                }

                single.ApplyModifiedProperties();
                EditorUtility.SetDirty(link);
                PrefabUtility.RecordPrefabInstancePropertyModifications(link);
            }

            Undo.CollapseUndoOperations(undoGroup);
            NavigationSurfaceSceneDrawer.ForceRefreshAll();
        }

        private void SnapAnchorsOnTargets()
        {
            int undoGroup = Undo.GetCurrentGroup();
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName(UndoSnapAnchorsLabel);

            for (int i = 0; i < targets.Length; i++)
            {
                NavigationLink2D link = targets[i] as NavigationLink2D;
                if (link == null)
                {
                    continue;
                }

                float planeZ = link.transform.position.z;
                if (NavigationSurfaceSceneDrawer.TryFindNearestSurfacePoint(
                    link.WorldStart,
                    link.MaxAnchorSnapDistance,
                    out SurfacePoint startHit))
                {
                    ApplyAnchorWorldPosition(link, isStart: true, startHit.Position, planeZ, UndoSnapAnchorsLabel);
                }

                if (NavigationSurfaceSceneDrawer.TryFindNearestSurfacePoint(
                    link.WorldEnd,
                    link.MaxAnchorSnapDistance,
                    out SurfacePoint endHit))
                {
                    ApplyAnchorWorldPosition(link, isStart: false, endHit.Position, planeZ, UndoSnapAnchorsLabel);
                }
            }

            Undo.CollapseUndoOperations(undoGroup);
            NavigationSurfaceSceneDrawer.ForceRefreshAll();
        }

        private static void DrawAnchorMoveHandle(
            NavigationLink2D link,
            bool isStart,
            Vector2 currentWorld,
            Vector2 antiGravity,
            float planeZ)
        {
            Vector3 currentPos3D = new Vector3(currentWorld.x, currentWorld.y, planeZ);
            float handleSize = HandleUtility.GetHandleSize(currentPos3D) * HandleScreenSizeFactor;

            Handles.color = isStart
                ? SurfaceDebugPalette.LinkSnapValidColor
                : SurfaceDebugPalette.LinkDropColor;

            EditorGUI.BeginChangeCheck();
            Vector3 moved = Handles.FreeMoveHandle(
                currentPos3D,
                handleSize,
                Vector3.zero,
                Handles.CircleHandleCap);

            if (EditorGUI.EndChangeCheck())
            {
                Vector2 moved2D = new Vector2(moved.x, moved.y);
                if ((moved2D - currentWorld).sqrMagnitude > MinAnchorMoveSquared)
                {
                    ApplyAnchorWorldPosition(link, isStart, moved2D, planeZ, UndoMoveAnchorLabel);
                    NavigationSurfaceSceneDrawer.ForceRefreshAll();
                }
            }

            Vector3 labelPos = currentPos3D
                + new Vector3(antiGravity.x, antiGravity.y, 0f) * (handleSize * (1f + HandleLabelLiftFactor) * 2.5f);
            Handles.Label(labelPos, isStart ? "Start" : "End", SurfaceSpanGizmoRenderer.GetSharedLabelStyle());
        }

        private static void ApplyAnchorWorldPosition(
            NavigationLink2D link,
            bool isStart,
            Vector2 worldPosition,
            float planeZ,
            string undoLabel)
        {
            SerializedObject single = new SerializedObject(link);
            SerializedProperty anchorTransformProp = single.FindProperty(
                isStart ? "_startAnchorTransform" : "_endAnchorTransform");
            Transform anchorTransform = anchorTransformProp != null
                ? anchorTransformProp.objectReferenceValue as Transform
                : null;

            if (anchorTransform != null)
            {
                Undo.RecordObject(anchorTransform, undoLabel);
                anchorTransform.position = new Vector3(worldPosition.x, worldPosition.y, anchorTransform.position.z);
                EditorUtility.SetDirty(anchorTransform);
                PrefabUtility.RecordPrefabInstancePropertyModifications(anchorTransform);
                return;
            }

            Undo.RecordObject(link, undoLabel);
            Vector3 local3D = link.transform.InverseTransformPoint(new Vector3(worldPosition.x, worldPosition.y, planeZ));
            Vector2 local2D = new Vector2(local3D.x, local3D.y);

            if (isStart)
            {
                link.StartOffset = local2D;
            }
            else
            {
                link.EndOffset = local2D;
            }

            EditorUtility.SetDirty(link);
            PrefabUtility.RecordPrefabInstancePropertyModifications(link);
        }

        private static Vector2 ResolveSceneGravity()
        {
            NavigationSurface2D primary = NavigationSurfaceSceneDrawer.GetPrimaryInspectedSurface();
            if (primary != null)
            {
                return primary.EffectiveGravityDirection;
            }

            return Physics2D.gravity.sqrMagnitude > SurfaceOrientationMath.MinVectorLengthSquared
                ? Physics2D.gravity
                : SurfaceOrientationMath.DefaultGravityDirection;
        }
    }
}
