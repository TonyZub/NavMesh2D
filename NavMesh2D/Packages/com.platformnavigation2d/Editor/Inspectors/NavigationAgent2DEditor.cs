// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Custom Inspector for NavigationAgent2D with PlayMode live runtime diagnostics and controls.

using System.Globalization;
using UnityEngine;
using UnityEditor;
using PlatformNavigation2D.Core.Traversal;
using PlatformNavigation2D.Unity.Adapters;
using PlatformNavigation2D.Unity.Components;

namespace PlatformNavigation2D.Editor.Inspectors
{
    /// <summary>
    /// Custom Inspector for <see cref="NavigationAgent2D"/> supporting <see cref="SerializedProperty"/>
    /// configuration editing and a PlayMode <c>Live Runtime Diagnostics</c> panel with interactive
    /// <c>Stop</c>, <c>Resume</c>, <c>Cancel Traversal</c>, and <c>Force Repath</c> controls
    /// (see ADR-006 and Plan Section 12).
    /// </summary>
    [CustomEditor(typeof(NavigationAgent2D))]
    [CanEditMultipleObjects]
    public sealed class NavigationAgent2DEditor : UnityEditor.Editor
    {
        private const double PlayModeRepaintIntervalSeconds = 0.10;
        private const float ControlButtonHeight = 22f;

        private static readonly string[] ExcludedProperties = new string[]
        {
            "m_Script"
        };

        private double _nextRepaintTime;

        private void OnEnable()
        {
            EditorApplication.update += HandleEditorUpdate;
        }

        private void OnDisable()
        {
            EditorApplication.update -= HandleEditorUpdate;
        }

        /// <inheritdoc />
        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            DrawScriptHeader();
            DrawConfigurationWarnings();

            if (EditorApplication.isPlaying && !serializedObject.isEditingMultipleObjects)
            {
                DrawLiveRuntimeDiagnostics((NavigationAgent2D)target);
            }

            EditorGUILayout.Space(4f);
            DrawPropertiesExcluding(serializedObject, ExcludedProperties);

            serializedObject.ApplyModifiedProperties();
        }

        private void HandleEditorUpdate()
        {
            if (!EditorApplication.isPlaying)
            {
                return;
            }

            double now = EditorApplication.timeSinceStartup;
            if (now < _nextRepaintTime)
            {
                return;
            }

            _nextRepaintTime = now + PlayModeRepaintIntervalSeconds;
            Repaint();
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

        private void DrawConfigurationWarnings()
        {
            if (serializedObject.isEditingMultipleObjects)
            {
                return;
            }

            NavigationAgent2D agent = (NavigationAgent2D)target;
            if (agent.AgentType == null)
            {
                EditorGUILayout.HelpBox(
                    "No NavigationAgentType2D assigned; falling back to AgentProfile.DefaultGroundWalker.",
                    MessageType.Info);
            }

            if (agent.GetComponent<IMovementAdapter2D>() == null)
            {
                EditorGUILayout.HelpBox(
                    "No IMovementAdapter2D component found on this GameObject. Add KinematicSurfaceAdapter2D (no Rigidbody2D required) or bind a custom adapter via SetMovementAdapter().",
                    MessageType.Warning);
            }
        }

        private static void DrawLiveRuntimeDiagnostics(NavigationAgent2D agent)
        {
            ActiveTraversalInfo traversal = agent.CurrentTraversal;
            int waypointCount = agent.HasPath ? agent.CurrentPath.WaypointCount : 0;
            int segmentCount = waypointCount > 1 ? waypointCount - 1 : 0;

            EditorGUILayout.Space(2f);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("Live Runtime Diagnostics", EditorStyles.boldLabel);

                EditorGUILayout.LabelField(
                    "Path Status",
                    agent.PathStatus + (agent.IsStopped ? " (Stopped)" : string.Empty));
                EditorGUILayout.LabelField(
                    "Remaining Distance",
                    agent.RemainingDistance.ToString("0.00", CultureInfo.InvariantCulture) + " u");
                EditorGUILayout.LabelField(
                    "Route Geometry",
                    "Segments: " + segmentCount + "  |  Waypoints: " + waypointCount);
                EditorGUILayout.LabelField(
                    "Destination",
                    "(" + agent.Destination.x.ToString("0.00", CultureInfo.InvariantCulture)
                    + ", " + agent.Destination.y.ToString("0.00", CultureInfo.InvariantCulture) + ")");

                EditorGUILayout.Space(2f);
                EditorGUILayout.LabelField("Traversal State", traversal.State.ToString());
                EditorGUILayout.LabelField(
                    "Active Traversal",
                    traversal.IsActive
                        ? traversal.Segment.Kind + "  (Token #" + traversal.ExecutionToken + ", "
                          + traversal.ElapsedSeconds.ToString("0.00", CultureInfo.InvariantCulture) + "s / "
                          + traversal.TimeoutSeconds.ToString("0.00", CultureInfo.InvariantCulture) + "s)"
                        : "None");

                DrawRuntimeControlButtons(agent, traversal);
            }
        }

        private static void DrawRuntimeControlButtons(NavigationAgent2D agent, in ActiveTraversalInfo traversal)
        {
            EditorGUILayout.Space(3f);
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(agent.IsStopped))
                {
                    if (GUILayout.Button("Stop", GUILayout.Height(ControlButtonHeight)))
                    {
                        agent.Stop();
                        SceneView.RepaintAll();
                    }
                }

                using (new EditorGUI.DisabledScope(!agent.IsStopped))
                {
                    if (GUILayout.Button("Resume", GUILayout.Height(ControlButtonHeight)))
                    {
                        agent.Resume();
                        SceneView.RepaintAll();
                    }
                }

                using (new EditorGUI.DisabledScope(!traversal.IsActive))
                {
                    if (GUILayout.Button("Cancel Traversal", GUILayout.Height(ControlButtonHeight)))
                    {
                        agent.CancelTraversal();
                        SceneView.RepaintAll();
                    }
                }

                if (GUILayout.Button("Repath", GUILayout.Height(ControlButtonHeight)))
                {
                    agent.ForceRepath();
                    SceneView.RepaintAll();
                }
            }
        }
    }
}
