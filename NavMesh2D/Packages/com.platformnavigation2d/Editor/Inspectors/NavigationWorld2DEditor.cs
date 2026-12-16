// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Custom Inspector for NavigationWorld2D with settings overview, PlayMode telemetry, and quick actions.

using System.Globalization;
using UnityEngine;
using UnityEditor;
using PlatformNavigation2D.Core.Search;
using PlatformNavigation2D.Editor.Windows;
using PlatformNavigation2D.Unity.World;

namespace PlatformNavigation2D.Editor.Inspectors
{
    /// <summary>
    /// Custom Inspector for <see cref="NavigationWorld2D"/> displaying effective execution settings,
    /// a shortcut to <see cref="Navigation2DWindow"/>, live PlayMode world/scheduler telemetry, and
    /// <see cref="SerializedProperty"/> editing with Prefab override and Undo support.
    /// </summary>
    [CustomEditor(typeof(NavigationWorld2D))]
    [CanEditMultipleObjects]
    public sealed class NavigationWorld2DEditor : UnityEditor.Editor
    {
        private const float ActionButtonHeight = 24f;
        private const double PlayModeRepaintIntervalSeconds = 0.15;
        private const double BytesPerKilobyte = 1024.0;

        private static readonly string[] ExcludedProperties = new string[]
        {
            "m_Script"
        };

        private double _lastRepaintTime;
        private bool _telemetryFoldout = true;
        private string _lastActionFeedback;

        private void OnEnable()
        {
            EditorApplication.update += OnEditorUpdate;
        }

        private void OnDisable()
        {
            EditorApplication.update -= OnEditorUpdate;
        }

        /// <inheritdoc />
        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            DrawScriptHeader();
            DrawConfigurationSummary();
            DrawQuickWindowActions();

            EditorGUILayout.Space(4f);
            DrawPlayModeTelemetrySection();

            EditorGUILayout.Space(4f);
            DrawPropertiesExcluding(serializedObject, ExcludedProperties);

            serializedObject.ApplyModifiedProperties();
        }

        private void OnEditorUpdate()
        {
            if (!EditorApplication.isPlaying)
            {
                return;
            }

            double now = EditorApplication.timeSinceStartup;
            if (now - _lastRepaintTime < PlayModeRepaintIntervalSeconds)
            {
                return;
            }

            _lastRepaintTime = now;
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

        private void DrawConfigurationSummary()
        {
            if (serializedObject.isEditingMultipleObjects)
            {
                EditorGUILayout.HelpBox(
                    "Editing " + targets.Length + " NavigationWorld2D components.",
                    MessageType.Info);
                return;
            }

            NavigationWorld2D world = (NavigationWorld2D)target;
            string modeLabel = world.EffectiveExecutionMode.ToString();
            string settingsLabel = world.Settings != null
                ? world.Settings.name
                : "Default (no NavigationSettings2D assigned)";
            string budgetLabel = world.EffectiveMaxRequestsPerFrame.ToString(CultureInfo.InvariantCulture)
                + " req/frame, "
                + world.EffectiveMaxBudgetMilliseconds.ToString("0.00", CultureInfo.InvariantCulture)
                + " ms";

            string message =
                "Execution Mode: " + modeLabel
                + "  |  Scheduler Budget: " + budgetLabel
                + "\nSettings Asset: " + settingsLabel;

            EditorGUILayout.HelpBox(message, MessageType.Info);
        }

        private void DrawQuickWindowActions()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Open Navigation 2D Window", GUILayout.Height(ActionButtonHeight)))
                {
                    Navigation2DWindow.OpenWindow();
                }

                if (GUILayout.Button("Open Telemetry Tab", GUILayout.Height(ActionButtonHeight)))
                {
                    Navigation2DWindow window = Navigation2DWindow.OpenWindow();
                    window.SelectedTab = 3;
                    window.Repaint();
                }
            }
        }

        private void DrawPlayModeTelemetrySection()
        {
            if (serializedObject.isEditingMultipleObjects)
            {
                return;
            }

            _telemetryFoldout = EditorGUILayout.Foldout(
                _telemetryFoldout,
                "Runtime Telemetry & Controls",
                true,
                EditorStyles.foldoutHeader);

            if (!_telemetryFoldout)
            {
                return;
            }

            NavigationWorld2D world = (NavigationWorld2D)target;
            if (!EditorApplication.isPlaying)
            {
                EditorGUILayout.HelpBox(
                    "Enter Play Mode to inspect live islands, dynamic bridges, obstacles, memory footprint, and PathRequestScheduler queue metrics.",
                    MessageType.None);
                return;
            }

            NavigationWorldTelemetrySnapshot snapshot = world.CaptureTelemetrySnapshot();
            PathSchedulerTelemetry scheduler = snapshot.Scheduler;

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                DrawWorldTelemetryRows(snapshot);
                EditorGUILayout.Space(4f);
                DrawSchedulerTelemetryRows(scheduler);
                EditorGUILayout.Space(6f);
                DrawPlayModeActionButtons(world);

                if (!string.IsNullOrEmpty(_lastActionFeedback))
                {
                    EditorGUILayout.Space(2f);
                    EditorGUILayout.LabelField(_lastActionFeedback, EditorStyles.miniLabel);
                }
            }
        }

        private static void DrawWorldTelemetryRows(in NavigationWorldTelemetrySnapshot snapshot)
        {
            EditorGUILayout.LabelField("World Snapshot", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("Execution Mode", snapshot.ExecutionMode.ToString());
            EditorGUILayout.LabelField(
                "Active Agents",
                snapshot.ActiveAgents.ToString(CultureInfo.InvariantCulture));
            EditorGUILayout.LabelField(
                "Islands (Active / Total)",
                snapshot.ActiveIslands.ToString(CultureInfo.InvariantCulture)
                + " / " + snapshot.Islands.ToString(CultureInfo.InvariantCulture));
            EditorGUILayout.LabelField(
                "Dynamic Bridges",
                snapshot.Bridges.ToString(CultureInfo.InvariantCulture));
            EditorGUILayout.LabelField(
                "Obstacles (Blocking / Total)",
                snapshot.ActiveObstacles.ToString(CultureInfo.InvariantCulture)
                + " / " + snapshot.Obstacles.ToString(CultureInfo.InvariantCulture));
            EditorGUILayout.LabelField(
                "Cached Profile Worlds",
                snapshot.CachedProfileWorlds.ToString(CultureInfo.InvariantCulture));
            EditorGUILayout.LabelField(
                "World Topology Version",
                snapshot.WorldTopologyVersion.ToString(CultureInfo.InvariantCulture));

            double memoryKilobytes = snapshot.EstimatedMemoryBytes / BytesPerKilobyte;
            EditorGUILayout.LabelField(
                "Estimated Graph Memory",
                memoryKilobytes.ToString("0.00", CultureInfo.InvariantCulture) + " KB");
        }

        private static void DrawSchedulerTelemetryRows(in PathSchedulerTelemetry scheduler)
        {
            EditorGUILayout.LabelField("Path Request Scheduler", EditorStyles.boldLabel);
            EditorGUILayout.LabelField(
                "Pending / Capacity",
                scheduler.PendingCount.ToString(CultureInfo.InvariantCulture)
                + " / " + scheduler.Capacity.ToString(CultureInfo.InvariantCulture));
            EditorGUILayout.LabelField(
                "Processed Last Batch",
                scheduler.ProcessedInLastBatch.ToString(CultureInfo.InvariantCulture)
                + " (" + scheduler.LastBatchDurationMilliseconds.ToString("0.000", CultureInfo.InvariantCulture) + " ms)");
            EditorGUILayout.LabelField(
                "Coalesced / Cancelled",
                scheduler.CoalescedCount.ToString(CultureInfo.InvariantCulture)
                + " / " + scheduler.CancelledCount.ToString(CultureInfo.InvariantCulture));
            EditorGUILayout.LabelField(
                "Total Completed",
                scheduler.TotalCompletedCount.ToString(CultureInfo.InvariantCulture));
        }

        private void DrawPlayModeActionButtons(NavigationWorld2D world)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Flush Dynamic Updates", GUILayout.Height(ActionButtonHeight)))
                {
                    bool changed = world.FlushDynamicUpdates();
                    _lastActionFeedback = changed
                        ? "Dynamic updates flushed (topology updated)."
                        : "Dynamic updates flushed (no pending dirty islands/obstacles).";
                    SceneView.RepaintAll();
                    Repaint();
                }

                if (GUILayout.Button("Process Queue Now", GUILayout.Height(ActionButtonHeight)))
                {
                    int processed = world.ProcessScheduledRequestsNow();
                    _lastActionFeedback = "Processed "
                        + processed.ToString(CultureInfo.InvariantCulture)
                        + " scheduled request(s).";
                    SceneView.RepaintAll();
                    Repaint();
                }
            }
        }
    }
}
