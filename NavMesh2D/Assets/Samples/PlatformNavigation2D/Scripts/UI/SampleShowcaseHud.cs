// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d (Samples)
// Purpose: Self-contained showcase HUD displaying NPC navigation statuses and interactive toggles.

using System;
using UnityEngine;
using PlatformNavigation2D.Core.Traversal;
using PlatformNavigation2D.Unity.Components;
using PlatformNavigation2D.Samples.AI;
using PlatformNavigation2D.Samples.Player;
using PlatformNavigation2D.Samples.World;

namespace PlatformNavigation2D.Samples.UI
{
    /// <summary>
    /// Lightweight OnGUI showcase overlay showing controls, live status for all four NPC archetypes,
    /// and interactive buttons to toggle the demo link, AI mode, and path visualization.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SampleShowcaseHud : MonoBehaviour
    {
        private const float PanelWidth = 420f;
        private const float PanelMargin = 12f;

        [Tooltip("Showcase player controller exposing interactive toggles.")]
        [SerializeField] private SamplePlayerController2D _player;

        [Tooltip("Toggleable jump bridge link displayed in the HUD.")]
        [SerializeField] private NavigationLink2D _toggleableLink;

        [Tooltip("Optional dynamic door obstacle toggled from the HUD or F key.")]
        [SerializeField] private SampleDoorController2D _doorController;

        [Tooltip("Optional moving platform shuttle whose docking state is displayed live.")]
        [SerializeField] private SampleMovingPlatform2D _movingPlatform;

        [Tooltip("Four showcase NPC brains whose status is rendered live.")]
        [SerializeField] private SampleNpcBrain2D[] _npcBrains = Array.Empty<SampleNpcBrain2D>();

        [Tooltip("Runtime path line visualizer toggled from the HUD.")]
        [SerializeField] private SampleRuntimePathVisualizer2D _pathVisualizer;

        /// <summary>
        /// Binds showcase scene references displayed and controlled by this HUD.
        /// </summary>
        /// <param name="player">Player controller instance.</param>
        /// <param name="toggleableLink">Runtime-toggleable navigation link.</param>
        /// <param name="npcBrains">Showcase NPC brains.</param>
        /// <param name="pathVisualizer">Runtime path visualizer.</param>
        /// <param name="doorController">Optional dynamic door controller.</param>
        /// <param name="movingPlatform">Optional moving platform shuttle.</param>
        public void Configure(
            SamplePlayerController2D player,
            NavigationLink2D toggleableLink,
            SampleNpcBrain2D[] npcBrains,
            SampleRuntimePathVisualizer2D pathVisualizer,
            SampleDoorController2D doorController = null,
            SampleMovingPlatform2D movingPlatform = null)
        {
            _player = player;
            _toggleableLink = toggleableLink;
            _npcBrains = npcBrains ?? Array.Empty<SampleNpcBrain2D>();
            _pathVisualizer = pathVisualizer;
            _doorController = doorController;
            _movingPlatform = movingPlatform;
        }

        private void OnGUI()
        {
            float height = 165f + (_npcBrains.Length * 42f);
            var areaRect = new Rect(PanelMargin, PanelMargin, PanelWidth, height);

            GUILayout.BeginArea(areaRect, GUI.skin.box);
            DrawHeaderAndControls();
            DrawNpcStatusRows();
            GUILayout.EndArea();
        }

        private void DrawHeaderAndControls()
        {
            GUILayout.Label("<b>Platform Navigation 2D — Interactive Showcase</b>");
            GUILayout.Label("Move: A/D | Jump: Space | Link: E | Door: F | AI: Tab | Paths: V");

            GUILayout.BeginHorizontal();

            bool linkEnabled = _toggleableLink != null && _toggleableLink.LinkEnabled;
            if (GUILayout.Button(linkEnabled ? "Link: ON" : "Link: OFF") && _player != null)
            {
                _player.ToggleBridgeLink();
            }

            if (_doorController != null)
            {
                if (GUILayout.Button(_doorController.IsClosed ? "Door: CLOSED" : "Door: OPEN") && _player != null)
                {
                    _player.ToggleDoor();
                }
            }

            if (GUILayout.Button("Patrol / Chase") && _player != null)
            {
                _player.ToggleNpcBehaviorMode();
            }

            if (GUILayout.Button(_pathVisualizer != null && _pathVisualizer.IsVisible ? "Paths: ON" : "Paths: OFF")
                && _pathVisualizer != null)
            {
                _pathVisualizer.IsVisible = !_pathVisualizer.IsVisible;
            }

            GUILayout.EndHorizontal();

            if (_movingPlatform != null)
            {
                GUILayout.Label("Dynamic Platform: " + _movingPlatform.DockStatusLabel);
            }

            GUILayout.Space(4f);
        }

        private void DrawNpcStatusRows()
        {
            for (int i = 0; i < _npcBrains.Length; i++)
            {
                SampleNpcBrain2D brain = _npcBrains[i];
                if (brain == null)
                {
                    continue;
                }

                NavigationAgent2D agent = brain.Agent;
                ActiveTraversalInfo traversal = agent.CurrentTraversal;
                string traversalText = traversal.IsActive
                    ? traversal.State + " (" + traversal.Segment.Kind + ")"
                    : "Surface";

                GUILayout.Label(
                    brain.DisplayName
                    + " [" + brain.Mode + "] — "
                    + agent.PathStatus
                    + " | " + traversalText
                    + " | Rem: " + agent.RemainingDistance.ToString("F1") + "m");
            }
        }
    }
}
